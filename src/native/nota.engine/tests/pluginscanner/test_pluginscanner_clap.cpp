// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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

#ifdef NOTA_TEST_CLAP_DIR
TEST_CASE("CLAP worker keeps siblings and selects a deterministic copy through XML and relocation") {
    namespace fs = std::filesystem;
    namespace scan = nota::pluginscanner;
    scan::registerBuiltinFormatBackends();
    auto& registry = scan::PluginFormatRegistry::instance();
    const auto backend = registry.find("CLAP");
    REQUIRE(backend);
    const auto tmp = nota::test::makeTempDir("nota-clap-worker");
    const auto src = fs::path(NOTA_TEST_CLAP_DIR) / "nota-clap-probe.clap";
    const auto dir = tmp / "plugins";
    fs::create_directories(dir);
    for (auto name : {"B", "A", "nota-worker-crash"})
        fs::copy(src, dir / (std::string(name) + ".clap"), fs::copy_options::recursive);
    auto cat = scan::createCatalog(&registry, tmp.string());
    auto scanner = scan::createScanner(cat, &registry, NOTA_TEST_SCANWORKER);
    REQUIRE(scanner->scanDirectory(dir.string()) == 2);
    CHECK(cat->failedCount() == 1);
    REQUIRE(scanner->scanDirectory(dir.string()) == 2);
    auto saved = scan::createCatalog(&registry, tmp.string());
    saved->loadOnce();
    REQUIRE(saved->count() == 2);
    nota::dsp::PluginDescriptor d;
    REQUIRE(saved->descriptorOfId("CLAP:org.nota.probe.synth", d));
    CHECK(d.isInstrument);
    CHECK(d.numInputChannels == 0);
    CHECK(d.numOutputChannels == 2);
    CHECK(fs::path(d.fileOrIdentifier).filename() == "A.clap");
    REQUIRE(saved->descriptorOfId("CLAP:org.nota.probe.gain", d));
    CHECK_FALSE(d.isInstrument);
    CHECK(d.numInputChannels == 2);
    CHECK(d.numOutputChannels == 2);
    fs::remove_all(dir / "A.clap");
    REQUIRE(scanner->scanDirectory(dir.string()) == 2);
    REQUIRE(cat->descriptorOfId("CLAP:org.nota.probe.gain", d));
    CHECK(fs::path(d.fileOrIdentifier).filename() == "B.clap");

    SECTION("root order overrides alphabetical path order") {
        const auto root1 = tmp / "root1";
        const auto root2 = tmp / "root2";
        fs::create_directories(root1);
        fs::create_directories(root2);
        fs::copy(src, root1 / "Z.clap", fs::copy_options::recursive);
        fs::copy(src, root2 / "A.clap", fs::copy_options::recursive);
        scan::PluginFormatRegistry clapOnly;
        clapOnly.registerBackend(backend);
        auto prioCat = scan::createCatalog(&clapOnly, (tmp / "prio").string());
        prioCat->loadScanPathsOnce();
        while (prioCat->scanPathCountFor("CLAP") > 0) prioCat->removeScanPathFor("CLAP", 0);
        prioCat->addScanPathFor("CLAP", root1.string());
        prioCat->addScanPathFor("CLAP", root2.string());
        auto prioScanner = scan::createScanner(prioCat, &clapOnly, NOTA_TEST_SCANWORKER);
        REQUIRE(prioScanner->scan(true) == 2);
        nota::dsp::PluginDescriptor winner;
        REQUIRE(prioCat->descriptorOfId("CLAP:org.nota.probe.synth", winner));
        CHECK(fs::path(winner.fileOrIdentifier).filename() == "Z.clap");
    }

    SECTION("unicode product IDs survive XML persistence and updated bundles retire removed siblings") {
        const auto extDir = tmp / "ext";
        fs::create_directories(extDir);
        fs::copy(src, extDir / "nota-unicode-id.clap", fs::copy_options::recursive);
        auto extCat = scan::createCatalog(&registry, (tmp / "ext-cat").string());
        auto extScanner = scan::createScanner(extCat, &registry, NOTA_TEST_SCANWORKER);
        REQUIRE(extScanner->scanDirectory(extDir.string()) == 1);
        auto reloaded = scan::createCatalog(&registry, (tmp / "ext-cat").string());
        reloaded->loadOnce();
        nota::dsp::PluginDescriptor uni;
        REQUIRE(reloaded->descriptorOfId("CLAP:org.nota.probe.caf\xc3\xa9+fx/1", uni));
        CHECK(uni.name == "Nota CLAP Caf\xc3\xa9");

        // Replacing a two-product bundle's product set retires dropped siblings atomically,
        // and batch reconciliation preserves a surviving copy even when it finishes before the preferred copy.
        const auto updDir = tmp / "upd";
        fs::create_directories(updDir);
        const auto dual = updDir / "A.clap";
        const auto backup = updDir / "B.clap";
        fs::copy(src, dual, fs::copy_options::recursive);
        fs::copy(src, backup, fs::copy_options::recursive);
        auto updCat = scan::createCatalog(&registry, (tmp / "upd-cat").string());
        auto updScanner = scan::createScanner(updCat, &registry, NOTA_TEST_SCANWORKER);
        REQUIRE(updScanner->scanDirectory(updDir.string()) == 2);
        nota::dsp::PluginDescriptor synthA, gainA;
        REQUIRE(updCat->descriptorOfId("CLAP:org.nota.probe.synth", synthA));
        REQUIRE(updCat->descriptorOfId("CLAP:org.nota.probe.gain", gainA));
        nota::dsp::PluginDescriptor synthB = synthA;
        nota::dsp::PluginDescriptor gainB = gainA;
        synthB.fileOrIdentifier = backup.string();
        gainB.fileOrIdentifier = backup.string();
        // B finishes first with both products; preferred A finishes second with gain retired.
        updCat->reconcileClapProducts({
            {backup.string(), {synthB, gainB}, synthA.scanStampMs + 1000},
            {synthA.fileOrIdentifier, {synthA}, synthA.scanStampMs + 1000},
        });
        nota::dsp::PluginDescriptor winnerSynth, winnerGain;
        REQUIRE(updCat->descriptorOfId("CLAP:org.nota.probe.synth", winnerSynth));
        REQUIRE(updCat->descriptorOfId("CLAP:org.nota.probe.gain", winnerGain));
        CHECK(fs::path(winnerSynth.fileOrIdentifier).filename() == "A.clap");
        CHECK(fs::path(winnerGain.fileOrIdentifier).filename() == "B.clap");
    }

    fs::remove_all(tmp);
}
#endif
