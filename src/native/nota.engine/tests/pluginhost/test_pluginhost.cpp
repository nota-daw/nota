// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Format-agnostic pluginhost tests: host construction and catalog wiring.

#include "fixtures/FakeCatalog.h"

#include "nota/dsp/Device.h"
#include "nota/pluginhost/PluginHostModule.h"

#include <cstdint>
#include <memory>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

TEST_CASE("Pluginhost: Host with null and fake catalog") {
    SECTION("Null catalog") {
        auto hostNoCat = nota::pluginhost::createPluginHost(nullptr);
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
        nota::dsp::PluginDescriptor fxOnly;
        fxOnly.identifier = "VST3-FakeFx-0-1";
        fxOnly.name = "FakeFx";
        fxOnly.formatName = "VST3";
        fxOnly.fileOrIdentifier = "/nonexistent/FakeFx.vst3";
        fxOnly.isInstrument = false;
        fakeCatalog->addEntry(fxOnly);

        auto host = nota::pluginhost::createPluginHost(fakeCatalog);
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
        auto host = nota::pluginhost::createPluginHost(std::make_shared<nota::test::FakeCatalog>());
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
}

} // namespace
