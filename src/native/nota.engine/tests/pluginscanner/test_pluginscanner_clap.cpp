// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Tests for the CLAP plugin format: mock backend registration and discovery.

#include "fixtures/MockClapBackend.h"
#include "fixtures/TempDir.h"

#include "nota/core/ConfigFile.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/pluginscanner/PluginFormatRegistry.h"
#include "nota/pluginscanner/PluginScannerModule.h"

#include <cstdint>
#include <filesystem>
#include <memory>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

TEST_CASE("Pluginscanner: CLAP mock registry and discovery") {
    const auto tmp = nota::test::makeTempDir("nota-test-pluginscanner-reg");
    const std::string clapBundle = (tmp / "MockSynth.clap").string();
    auto mock = std::make_shared<nota::test::MockClapBackend>(tmp, std::vector<std::string>{clapBundle});

    nota::pluginscanner::PluginFormatRegistry registry;
    registry.registerBackend(mock);

    const auto found = registry.find("CLAP");
    REQUIRE(found != nullptr);

    SECTION("Registry") {
        CHECK(found->descriptor().kind == nota::dsp::PluginFormatKind::Clap);
        CHECK(found->candidateDisplayName(clapBundle) == "MockSynth");
        CHECK(registry.orderedBackends().size() == 1);
        CHECK(registry.listFormats().size() == 1);
        CHECK(registry.unregisterBackend("CLAP"));
        CHECK(registry.find("CLAP") == nullptr);
    }

    SECTION("Discovery") {
        std::vector<nota::dsp::PluginDescriptor> probed;
        CHECK(found->probeInWorker(clapBundle, probed));
        REQUIRE(probed.size() == 1);
        CHECK(probed[0].format == nota::dsp::PluginFormatKind::Clap);
        CHECK(probed[0].identifier == "CLAP-MockSynth-deadbeef-1234");
    }

    std::filesystem::remove_all(tmp);
}

TEST_CASE("Pluginscanner: Catalog migration cleanup and scan paths") {
    const auto tmp = nota::test::makeTempDir("nota-test-pluginscanner-cat");
    const std::string clapBundle = (tmp / "MockClap.clap").string();
    const std::string legacyFile = "/nonexistent/legacy.vst3";

    // Write legacy JUCE KNOWNPLUGINS XML with arbitrary metadata to verify lossless preservation.
    const std::string legacyXml =
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n\n"
        "<KNOWNPLUGINS>\n"
        "  <PLUGIN name=\"LegacySynth\" format=\"VST3\" category=\"Instrument|Synth\" manufacturer=\"LegacyCo\" "
        "version=\"1.0\" file=\"" +
        legacyFile +
        "\" uniqueId=\"42\" isInstrument=\"1\" numInputs=\"0\" numOutputs=\"2\" isShell=\"0\" "
        "uid=\"0\" fileTime=\"1234\" infoUpdateTime=\"5678\" hasARAExtension=\"1\"/>\n"
        "  <PLUGIN name=\"MockClap\" format=\"CLAP\" category=\"Synth\" manufacturer=\"MockAudio\" version=\"1.0\" "
        "file=\"" +
        clapBundle +
        "\" uniqueId=\"1234\" isInstrument=\"1\" numInputs=\"0\" numOutputs=\"2\" isShell=\"0\" uid=\"0\" "
        "notaId=\"CLAP-MockClap-deadbeef-1234\"/>\n"
        "</KNOWNPLUGINS>\n";

    SECTION("Legacy XML migration") {
        CHECK(nota::core::cfgfile::writeFileAtomic((tmp / "plugins.xml").string(), legacyXml));

        auto mockClap = std::make_shared<nota::test::MockClapBackend>(tmp, std::vector<std::string>{clapBundle});
        nota::pluginscanner::PluginFormatRegistry registry;
        registry.registerBackend(mockClap);

        auto catalog = nota::pluginscanner::createCatalog(&registry, tmp.string());
        REQUIRE(catalog != nullptr);
        catalog->loadOnce();
        CHECK(catalog->count() == 2);

        // Check legacy ID generation and lookup fallback across hash changes.
        const std::string legacyId = catalog->idAt(0);
        CHECK(legacyId.starts_with("VST3-LegacySynth-"));
        CHECK(legacyId.ends_with("-42"));
        CHECK(catalog->indexOfId(legacyId.c_str()) == 0);
        CHECK(catalog->indexOfId("VST3-LegacySynth-deadbeef-42") == 0);
        CHECK(catalog->indexOfId("CLAP-MockClap-deadbeef-1234") == 1);

        nota::dsp::PluginDescriptor outLegacy;
        CHECK(catalog->descriptorAt(0, outLegacy));
        CHECK(outLegacy.serializedXml.find("hasARAExtension=\"1\"") != std::string::npos);
    }

    SECTION("Scan path backfill") {
        auto mockClap = std::make_shared<nota::test::MockClapBackend>(tmp, std::vector<std::string>{clapBundle});
        nota::pluginscanner::PluginFormatRegistry registry;
        registry.registerBackend(mockClap);

        auto catalog = nota::pluginscanner::createCatalog(&registry, tmp.string());
        REQUIRE(catalog != nullptr);

        // Backfill default scan paths from mock CLAP backend.
        catalog->loadScanPathsOnce();
        CHECK(catalog->scanPathCountFor("CLAP") == 1);
        CHECK(catalog->scanPathAtFor("CLAP", 0) == tmp.string());
    }

    SECTION("Missing cleanup") {
        CHECK(nota::core::cfgfile::writeFileAtomic((tmp / "plugins.xml").string(), legacyXml));

        auto mockClap = std::make_shared<nota::test::MockClapBackend>(tmp, std::vector<std::string>{clapBundle});
        nota::pluginscanner::PluginFormatRegistry registry;
        registry.registerBackend(mockClap);

        auto catalog = nota::pluginscanner::createCatalog(&registry, tmp.string());
        REQUIRE(catalog != nullptr);
        catalog->loadOnce();
        REQUIRE(catalog->count() == 2);
        const std::string legacyId = catalog->idAt(0);

        // Simulate bundle deletion on disk for the mock backend and run backend-agnostic cleanup.
        mockClap->setExisting({});
        catalog->removeMissingByBackends();
        // Legacy VST3 has no registered backend in this test registry -> untouched;
        // MockClap reported missing -> removed.
        CHECK(catalog->count() == 1);
        CHECK(catalog->idAt(0) == legacyId);
    }

    SECTION("Failed tracking and reload") {
        CHECK(nota::core::cfgfile::writeFileAtomic((tmp / "plugins.xml").string(), legacyXml));

        auto mockClap = std::make_shared<nota::test::MockClapBackend>(tmp, std::vector<std::string>{clapBundle});
        nota::pluginscanner::PluginFormatRegistry registry;
        registry.registerBackend(mockClap);

        auto catalog = nota::pluginscanner::createCatalog(&registry, tmp.string());
        REQUIRE(catalog != nullptr);
        catalog->loadOnce();
        mockClap->setExisting({});
        catalog->removeMissingByBackends();
        REQUIRE(catalog->count() == 1);

        // Failed tracking and save/reload round-trip.
        catalog->markFailed("CLAP", clapBundle);
        CHECK(catalog->failedCount() == 1);
        catalog->save();
        catalog->saveFailed();

        auto reloaded = nota::pluginscanner::createCatalog(&registry, tmp.string());
        REQUIRE(reloaded != nullptr);
        reloaded->loadOnce();
        reloaded->loadFailedOnce();
        CHECK(reloaded->count() == 1);
        CHECK(reloaded->failedCount() == 1);
        nota::dsp::PluginDescriptor reloadedLegacy;
        CHECK(reloaded->descriptorAt(0, reloadedLegacy));
        CHECK(reloadedLegacy.serializedXml.find("fileTime=\"1234\"") != std::string::npos);
    }

    std::filesystem::remove_all(tmp);
}

} // namespace
