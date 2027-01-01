// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Format-agnostic pluginhost tests: host construction and catalog wiring.

#include "nota/dsp/Device.h"     // IWYU pragma: keep (complete returned device)
#include "nota/dsp/Instrument.h" // IWYU pragma: keep (complete returned instrument)
#include "nota/plugins/PluginDescriptor.h"
#include "fixtures/FakeCatalog.h"

#include "nota/plugins/PluginCatalogImpl.h"
#include "nota/plugins/PluginHostBackendRegistry.h"
#include "nota/plugins/PluginHostImpl.h"
#include "nota/plugins/PluginSystem.h"

#include <cstdint>
#include <filesystem>
#include <memory>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>

#if defined(__APPLE__)
#include <AudioToolbox/AudioToolbox.h>
#include <CoreFoundation/CFString.h>
#include <atomic>
#endif

namespace {

#if defined(__APPLE__)
TEST_CASE("Audio Unit binary preload never calls the component factory") {
    // A process-local AU that records attempts to instantiate it, even failed ones.
    static std::atomic<bool> opened{false};
    const AudioComponentDescription desc{kAudioUnitType_MusicDevice, 'NtPr', 'Nota', 0, 0};
    const auto component = AudioComponentRegister(
        &desc, CFSTR("Nota: Preload Probe"), 1, [](const AudioComponentDescription*) -> AudioComponentPlugInInterface* {
            opened = true;
            return nullptr;
        });
    REQUIRE(component != nullptr);
    nota::plugins::registerBuiltinHostBackends();
    const auto backend = nota::plugins::PluginHostBackendRegistry::instance().find("AudioUnit");
    REQUIRE(backend != nullptr);
    nota::plugins::PluginDescriptor plugin;
    plugin.formatName = "AudioUnit";
    plugin.fileOrIdentifier = "AudioUnit:Synths/aumu,NtPr,Nota";
    plugin.isInstrument = true;
    std::string error;
    CHECK(backend->preloadBinary(plugin, error));
    CHECK_FALSE(opened.load());
}
#endif

TEST_CASE("Pluginhost: Host with null and fake catalog") {
    SECTION("Null catalog") {
        auto hostNoCat = nota::plugins::createPluginHost(nullptr);
        REQUIRE(hostNoCat != nullptr);
        CHECK(hostNoCat->catalog() == nullptr);
        CHECK(hostNoCat->createInstrument(0, 48000.0, 512) == nullptr);
        CHECK(hostNoCat->createEffect(0, 48000.0, 512) == nullptr);
        CHECK(hostNoCat->createInstrumentById("missing", 48000.0, 512) == nullptr);
        CHECK(hostNoCat->createEffectById("missing", 48000.0, 512) == nullptr);
        CHECK(hostNoCat->pendingPluginLoads() == 0);
        const auto serviced = hostNoCat->servicePluginLoads();
        CHECK(serviced.changed == 0);
        CHECK(serviced.attached == 0);
        hostNoCat->setAudioWorkgroup(nullptr);
        hostNoCat->setPluginAutoloadScope(true);
        hostNoCat->setPluginAutoloadScope(false);
        CHECK(hostNoCat->takeFrozenPluginNotice().empty());
        hostNoCat->pumpMessageThreadIfNeeded();
    }

    SECTION("Fake catalog") {
        auto fakeCatalog = std::make_shared<nota::test::FakeCatalog>();
        nota::plugins::PluginDescriptor fxOnly;
        fxOnly.identifier = "VST3-FakeFx-0-1";
        fxOnly.name = "FakeFx";
        fxOnly.formatName = "VST3";
        fxOnly.fileOrIdentifier = "/nonexistent/FakeFx.vst3";
        fxOnly.isInstrument = false;
        fakeCatalog->addEntry(fxOnly);

        auto host = nota::plugins::createPluginHost(fakeCatalog);
        REQUIRE(host != nullptr);
        CHECK(host->catalog() == fakeCatalog);
        // Asking for an instrument on an effect-only entry must cleanly reject without GUI/plugin instantiation.
        CHECK(host->createInstrument(0, 48000.0, 512) == nullptr);
        CHECK(host->createInstrumentById(fxOnly.identifier, 48000.0, 512) == nullptr);
        // Unknown indices / ids return null cleanly.
        CHECK(host->createEffect(99, 48000.0, 512) == nullptr);
        CHECK(host->createEffectById("unknown-id", 48000.0, 512) == nullptr);
    }

    SECTION("An effect that isn't installed keeps its place and state") {
        auto host = nota::plugins::createPluginHost(std::make_shared<nota::test::FakeCatalog>());
        REQUIRE(host != nullptr);
        CHECK(host->createMissingEffect("", "Gone", 48000.0, 512) == nullptr);
        const auto gone = host->createMissingEffect("VST3-Gone-0-1", "Gone", 48000.0, 512);
        REQUIRE(gone != nullptr);
        const uint8_t state[] = {1, 2, 3};
        gone->setState(state, 3);
        const auto copy = gone->clone();
        REQUIRE(copy != nullptr);
        for (const auto& d : {gone, copy}) {
            CHECK(d->pluginLoadState() == 4);
            CHECK(d->pluginIdentifier() == "VST3-Gone-0-1");
            CHECK(d->getState() == std::vector<uint8_t>{1, 2, 3});
        }
    }

    SECTION("An instrument that isn't installed keeps its place and state (#1572)") {
        auto host = nota::plugins::createPluginHost(std::make_shared<nota::test::FakeCatalog>());
        REQUIRE(host != nullptr);
        CHECK(host->createMissingInstrument("", "Gone", 48000.0, 512) == nullptr);
        const auto gone = host->createMissingInstrument("VST3-Gone-Synth-0-1", "", 48000.0, 512);
        REQUIRE(gone != nullptr);
        CHECK(std::string(gone->displayName()) == "Gone-Synth");
        const uint8_t state[] = {1, 2, 3};
        gone->setState(state, 3);
        const auto copy = gone->clone();
        REQUIRE(copy != nullptr);
        for (const auto& d : {gone, copy}) {
            CHECK(d->pluginLoadState() == 4);
            CHECK(d->pluginIdentifier() == "VST3-Gone-Synth-0-1");
            CHECK(d->getState() == std::vector<uint8_t>{1, 2, 3});
        }
    }
}

TEST_CASE("PluginSystem: isolated instances own independent catalog and registries") {
    const auto baseDir = std::filesystem::temp_directory_path() / "nota_plugin_system_isolation_test";
    const auto dirA = baseDir / "a";
    const auto dirB = baseDir / "b";
    std::error_code ec;
    std::filesystem::remove_all(baseDir, ec);
    std::filesystem::create_directories(dirA, ec);
    std::filesystem::create_directories(dirB, ec);

    nota::plugins::PluginSystem sysA(nota::plugins::PluginSystemOptions{
        .supportDirOverride = dirA.string(),
        .autoLoadCatalog = false,
        .registerBuiltinHostBackends = false,
    });
    nota::plugins::PluginSystem sysB(nota::plugins::PluginSystemOptions{
        .supportDirOverride = dirB.string(),
        .autoLoadCatalog = false,
        .registerBuiltinHostBackends = true,
    });

    CHECK(&sysA.catalog() != &sysB.catalog());
    CHECK(&sysA.formatRegistry() != &sysB.formatRegistry());
    CHECK(&sysA.hostBackendRegistry() != &sysB.hostBackendRegistry());
    CHECK(&sysA.catalog() != &nota::plugins::PluginSystem::defaultInstance().catalog());

    nota::plugins::PluginDescriptor desc;
    desc.identifier = "CLAP-IsolatedA-0";
    desc.name = "IsolatedA";
    desc.formatName = "CLAP";
    desc.fileOrIdentifier = "/nonexistent/IsolatedA.clap";
    sysA.catalogPtr()->addDescriptor(desc);

    CHECK(sysA.catalog().count() == 1);
    CHECK(sysB.catalog().count() == 0);
    CHECK(sysA.hostFormats().empty());
    CHECK_FALSE(sysB.hostFormats().empty());
    nota::plugins::registerBuiltinFormatBackends(sysB.formatRegistry());
    CHECK(sysA.formatRegistry().listFormats().empty());
    CHECK_FALSE(sysB.formatRegistry().listFormats().empty());
    CHECK(sysA.hostPtr()->catalog() == sysA.catalogPtr());
    CHECK(sysB.hostPtr()->catalog() == sysB.catalogPtr());
    CHECK(&sysA.hostPtr()->backendRegistry() == &sysA.hostBackendRegistry());
    CHECK(&sysB.hostPtr()->backendRegistry() == &sysB.hostBackendRegistry());

    std::filesystem::remove_all(baseDir, ec);
}

TEST_CASE("PluginSystem: retained host, catalog, and devices survive PluginSystem destruction") {
    const auto dir = std::filesystem::temp_directory_path() / "nota_plugin_system_lifetime_test";
    std::error_code ec;
    std::filesystem::remove_all(dir, ec);
    std::filesystem::create_directories(dir, ec);

    std::shared_ptr<nota::dsp::IPluginHost> retainedHost;
    std::shared_ptr<nota::plugins::PluginCatalogImpl> retainedCatalog;
    std::shared_ptr<nota::dsp::Device> retainedDevice;
    {
        nota::plugins::PluginSystem local(nota::plugins::PluginSystemOptions{
            .supportDirOverride = dir.string(),
            .autoLoadCatalog = false,
            .registerBuiltinHostBackends = true,
        });
        nota::plugins::registerBuiltinFormatBackends(local.formatRegistry());
        retainedCatalog = local.catalogPtr();
        retainedHost = local.pluginHost();
        retainedDevice = retainedHost->createMissingEffect("CLAP:org.nota.missing", "Missing", 48000.0, 512);
    }

    REQUIRE(retainedHost != nullptr);
    REQUIRE(retainedCatalog != nullptr);
    REQUIRE(retainedDevice != nullptr);

    // Local PluginSystem is destroyed; registries must remain alive for retained owners.
    const auto serviced = retainedHost->servicePluginLoads();
    CHECK(serviced.attached == 0);
    retainedHost->setAudioWorkgroup(nullptr);
    CHECK_FALSE(retainedCatalog->supportedFormats().empty());
    CHECK_FALSE(retainedCatalog->defaultScanPathsFor("CLAP").empty());
    const auto cloned = retainedDevice->clone();
    REQUIRE(cloned != nullptr);
    CHECK(cloned->pluginIdentifier() == "CLAP:org.nota.missing");

    // Even after dropping the host, a retained device still keeps its registry alive on clone().
    retainedHost.reset();
    const auto clonedAfterHostDrop = retainedDevice->clone();
    REQUIRE(clonedAfterHostDrop != nullptr);
    CHECK(clonedAfterHostDrop->pluginIdentifier() == "CLAP:org.nota.missing");

    std::filesystem::remove_all(dir, ec);
}

} // namespace
