// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Tests for the pluginscanner module itself: wire codec, catalog, scanner state and
// per-format scan path isolation (format-specific behaviour lives in the per-format files).

#include "fixtures/TempDir.h"

#include "nota/dsp/PluginContracts.h"
#include "nota/pluginscanner/IPluginFormatBackend.h"
#include "nota/pluginscanner/PluginFormatRegistry.h"
#include "nota/pluginscanner/PluginScannerModule.h"
#include "nota/pluginscanner/wire/ScanWireCodec.h"

#include <cstdint>
#include <filesystem>
#include <fstream>
#include <memory>
#include <string>
#include <utility>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

// A file-based format that finds nothing and remembers which folders it was asked to search.
class RecordingBackend final : public nota::pluginscanner::IPluginFormatBackend {
  public:
    RecordingBackend(nota::dsp::PluginFormatKind kind, std::string id) : kind_(kind), id_(std::move(id)) {}

    nota::dsp::PluginFormatDescriptor descriptor() const override { return {kind_, id_, id_, true, true}; }
    std::vector<std::string> defaultSearchPaths() const override { return {}; }
    std::vector<std::string> discoverCandidates(
        const std::vector<std::string>&, const std::string& onlyDir) const override {
        asked.push_back(onlyDir);
        return {};
    }
    bool candidateExists(const std::string&) const override { return true; }
    int64_t candidateTimestampMs(const std::string&) const override { return 0; }
    std::string candidateDisplayName(const std::string& candidateId) const override { return candidateId; }
    bool probeInWorker(const std::string&, std::vector<nota::dsp::PluginDescriptor>&) const override { return true; }

    mutable std::vector<std::string> asked;

  private:
    nota::dsp::PluginFormatKind kind_;
    std::string id_;
};

TEST_CASE("Pluginscanner: A single-folder scan asks only the formats that own the folder") {
    const auto tmp = nota::test::makeTempDir("nota-test-pluginscanner-onlydir");
    const auto lv2Dir = tmp / "plugins" / "LV2";
    const auto vst2Dir = tmp / "plugins" / "VST2";
    const auto elsewhere = tmp / "elsewhere";
    for (const auto& dir : {lv2Dir / "synth", vst2Dir, elsewhere}) std::filesystem::create_directories(dir);
    const auto worker = tmp / "worker";
    std::ofstream(worker) << "never started: nothing is found";

    auto lv2 = std::make_shared<RecordingBackend>(nota::dsp::PluginFormatKind::Lv2, "LV2");
    auto vst2 = std::make_shared<RecordingBackend>(nota::dsp::PluginFormatKind::Vst2, "VST2");
    nota::pluginscanner::PluginFormatRegistry registry;
    registry.registerBackend(lv2);
    registry.registerBackend(vst2);
    auto cat = nota::pluginscanner::createCatalog(&registry, tmp.string());
    REQUIRE(cat != nullptr);
    cat->loadScanPathsOnce();
    REQUIRE(cat->addScanPathFor("LV2", lv2Dir.string()));
    REQUIRE(cat->addScanPathFor("VST2", vst2Dir.string()));
    auto scanner = nota::pluginscanner::createScanner(cat, &registry, worker.string());
    REQUIRE(scanner != nullptr);

    SECTION("A format's own folder") {
        CHECK(scanner->scanEx(worker.string(), lv2Dir.string().c_str(), 0) >= 0);
        CHECK(lv2->asked.size() == 1);
        CHECK(vst2->asked.empty());
    }
    SECTION("A folder inside it") {
        CHECK(scanner->scanEx(worker.string(), (lv2Dir / "synth").string().c_str(), 0) >= 0);
        CHECK(lv2->asked.size() == 1);
        CHECK(vst2->asked.empty());
    }
    SECTION("A folder no format owns") {
        CHECK(scanner->scanEx(worker.string(), elsewhere.string().c_str(), 0) >= 0);
        CHECK(lv2->asked.size() == 1);
        CHECK(vst2->asked.size() == 1);
    }
    SECTION("Every folder") {
        CHECK(scanner->scanEx(worker.string(), nullptr, 0) >= 0);
        CHECK(lv2->asked.size() == 1);
        CHECK(vst2->asked.size() == 1);
    }

    std::filesystem::remove_all(tmp);
}

TEST_CASE("Pluginscanner: Scan wire codec round-trip with noisy output") {
    nota::dsp::PluginDescriptor vst3;
    vst3.identifier = "VST3-Test Gain & EQ-aabbccdd-2a";
    vst3.name = "Test Gain & EQ";
    vst3.descriptiveName = "Test Gain & EQ \"Pro\"";
    vst3.formatName = "VST3";
    vst3.format = nota::dsp::PluginFormatKind::Vst3;
    vst3.category = "Fx|Dynamics";
    vst3.manufacturerName = "Nota & Co";
    vst3.version = "2.1";
    vst3.fileOrIdentifier = "/Library/Audio/Plug-Ins/VST3/TestGain.vst3";
    vst3.uniqueId = 0x2a;
    vst3.isInstrument = false;
    vst3.numInputChannels = 2;
    vst3.numOutputChannels = 2;
    vst3.serializedXml =
        "<PLUGIN name=\"Test Gain &amp; EQ\" format=\"VST3\" category=\"Fx|Dynamics\" "
        "manufacturer=\"Nota &amp; Co\" version=\"2.1\" file=\"/Library/Audio/Plug-Ins/VST3/TestGain.vst3\" "
        "uniqueId=\"2a\" isInstrument=\"0\" numInputs=\"2\" numOutputs=\"2\" isShell=\"0\" uid=\"0\" "
        "fileTime=\"18c4a00\" infoUpdateTime=\"18c4a01\" hasARAExtension=\"0\"/>";

    nota::dsp::PluginDescriptor clap;
    clap.identifier = "CLAP-Surge-custom-99";
    clap.name = "Surge";
    clap.descriptiveName = "Surge XT";
    clap.formatName = "CLAP";
    clap.format = nota::dsp::PluginFormatKind::Clap;
    clap.category = "Instrument|Synth";
    clap.manufacturerName = "Surge Synth Team";
    clap.version = "1.3.0";
    clap.fileOrIdentifier = "/tmp/Surge XT.clap";
    clap.uniqueId = 0x99;
    clap.isInstrument = true;
    clap.numOutputChannels = 2;

    const std::string framed = "noisy stdout line 1\nnoisy stdout line 2\n" +
                               nota::pluginscanner::encodeScanResults({vst3, clap}) + "\ntrailer\n";
    std::vector<nota::dsp::PluginDescriptor> decoded;
    CHECK(nota::pluginscanner::decodeScanResults(framed, decoded));
    REQUIRE(decoded.size() == 2);
    CHECK(decoded[0].name == vst3.name);
    CHECK(decoded[0].serializedXml == vst3.serializedXml);
    CHECK(decoded[1].identifier == clap.identifier);
    CHECK(decoded[1].format == nota::dsp::PluginFormatKind::Clap);
    CHECK(decoded[1].isInstrument);
}

TEST_CASE("Pluginscanner: Builtin format registration and scanner state") {
    SECTION("Builtin format registration") {
        nota::pluginscanner::registerBuiltinFormatBackends();
        const auto formats = nota::pluginscanner::PluginFormatRegistry::instance().listFormats();
        bool hasVst3 = false;
        bool hasVst2 = false;
        for (const auto& f : formats) {
            if (f.id == "VST3" && f.kind == nota::dsp::PluginFormatKind::Vst3 && f.isFileBased) hasVst3 = true;
            if (f.id == "VST2" && f.kind == nota::dsp::PluginFormatKind::Vst2 && f.isFileBased) hasVst2 = true;
        }
        CHECK(hasVst3);
        CHECK(hasVst2);
    }

    SECTION("Scanner state") {
        const auto tmp = nota::test::makeTempDir("nota-test-pluginscanner-state");
        nota::pluginscanner::PluginFormatRegistry emptyReg;
        auto cat = nota::pluginscanner::createCatalog(&emptyReg, tmp.string());
        REQUIRE(cat != nullptr);
        auto scanner = nota::pluginscanner::createScanner(cat, &emptyReg, "/nonexistent/worker");
        REQUIRE(scanner != nullptr);
        CHECK(!scanner->isScanning());
        CHECK(scanner->scanEx("", nullptr, 0) == -1);
        CHECK(scanner->scan(false) == -2); // missing worker binary
        std::filesystem::remove_all(tmp);
    }
}

TEST_CASE("Pluginscanner: Per-format scan path isolation") {
    const auto tmp = nota::test::makeTempDir("nota-test-pluginscanner-isolation");
    nota::pluginscanner::registerBuiltinFormatBackends();
    auto cat = nota::pluginscanner::createCatalog(&nota::pluginscanner::PluginFormatRegistry::instance(), tmp.string());
    REQUIRE(cat != nullptr);

    const std::string customVst3 = (tmp / "custom-vst3").string();
    const std::string customVst2 = (tmp / "custom-vst2").string();
    std::filesystem::create_directories(customVst3);
    std::filesystem::create_directories(customVst2);

    cat->loadScanPathsOnce();
    const int32_t vst3Before = cat->scanPathCountFor("VST3");
    const int32_t vst2Before = cat->scanPathCountFor("VST2");

    CHECK(cat->addScanPathFor("VST2", customVst2));
    CHECK(cat->scanPathCountFor("VST2") == vst2Before + 1);
    CHECK(cat->scanPathCountFor("VST3") == vst3Before); // VST3 untouched
    CHECK(std::filesystem::exists(tmp / "scanpaths-vst2.txt"));

    CHECK(cat->addScanPathFor("VST3", customVst3));
    CHECK(cat->scanPathCountFor("VST3") == vst3Before + 1);
    CHECK(std::filesystem::exists(tmp / "scanpaths.txt"));

    std::filesystem::remove_all(tmp);
}

} // namespace
