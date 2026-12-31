// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Tests for the pluginscanner module itself: wire codec, catalog, scanner state and
// per-format scan path isolation (format-specific behaviour lives in the per-format files).

#include "nota/plugins/PluginCatalogImpl.h"
#include "nota/plugins/PluginDescriptor.h"
#include "fixtures/TempDir.h"

#include "nota/plugins/IPluginFormatBackend.h"
#include "nota/plugins/PluginFormatRegistry.h"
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
class RecordingBackend final : public nota::plugins::IPluginFormatBackend {
  public:
    RecordingBackend(nota::plugins::PluginFormatKind kind, std::string id) : kind_(kind), id_(std::move(id)) {}

    nota::plugins::PluginFormatDescriptor descriptor() const override { return {kind_, id_, id_, true, true}; }
    std::vector<std::string> defaultSearchPaths() const override { return {}; }
    std::vector<std::string> discoverCandidates(
        const std::vector<std::string>&, const std::string& onlyDir) const override {
        asked.push_back(onlyDir);
        return {};
    }
    bool candidateExists(const std::string&) const override { return true; }
    int64_t candidateTimestampMs(const std::string&) const override { return 0; }
    std::string candidateDisplayName(const std::string& candidateId) const override { return candidateId; }

    mutable std::vector<std::string> asked;

  private:
    nota::plugins::PluginFormatKind kind_;
    std::string id_;
};

TEST_CASE("Pluginscanner: A scan for one format asks only that format, whatever the scan paths") {
    const auto tmp = nota::test::makeTempDir("nota-test-pluginscanner-onlyformat");
    const auto lv2Dir = tmp / "plugins" / "LV2";
    std::filesystem::create_directories(lv2Dir);
    const auto worker = tmp / "worker";
    std::ofstream(worker) << "never started: nothing is found";

    auto lv2 = std::make_shared<RecordingBackend>(nota::plugins::PluginFormatKind::Lv2, "LV2");
    auto vst2 = std::make_shared<RecordingBackend>(nota::plugins::PluginFormatKind::Vst2, "VST2");
    nota::plugins::PluginFormatRegistry registry;
    registry.registerBackend(lv2);
    registry.registerBackend(vst2);
    auto cat = nota::pluginscanner::createCatalog(&registry, tmp.string());
    REQUIRE(cat != nullptr);
    cat->loadScanPathsOnce();
    // LV2's own folder is not a scan path, and VST2 searches the folder above it.
    REQUIRE(cat->addScanPathFor("VST2", (tmp / "plugins").string()));
    auto scanner = nota::pluginscanner::createScanner(cat, &registry, worker.string());
    REQUIRE(scanner != nullptr);

    SECTION("One format in one folder") {
        CHECK(scanner->scanEx(worker.string(), lv2Dir.string().c_str(), 0, "LV2") >= 0);
        CHECK(lv2->asked == std::vector<std::string>{lv2Dir.string()});
        CHECK(vst2->asked.empty());
    }
    SECTION("Every format in one folder") {
        CHECK(scanner->scanEx(worker.string(), lv2Dir.string().c_str(), 0) >= 0);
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
    nota::plugins::PluginDescriptor vst3;
    vst3.identifier = "VST3-Test Gain & EQ-aabbccdd-2a";
    vst3.name = "Test Gain & EQ";
    vst3.descriptiveName = "Test Gain & EQ \"Pro\"";
    vst3.formatName = "VST3";
    vst3.format = nota::plugins::PluginFormatKind::Vst3;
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

    nota::plugins::PluginDescriptor clap;
    clap.identifier = "CLAP-Surge-custom-99";
    clap.name = "Surge";
    clap.descriptiveName = "Surge XT";
    clap.formatName = "CLAP";
    clap.format = nota::plugins::PluginFormatKind::Clap;
    clap.category = "Instrument|Synth";
    clap.manufacturerName = "Surge Synth Team";
    clap.version = "1.3.0";
    clap.fileOrIdentifier = "/tmp/Surge XT.clap";
    clap.uniqueId = 0x99;
    clap.isInstrument = true;
    clap.numOutputChannels = 2;

    const std::string framed = "noisy stdout line 1\nnoisy stdout line 2\n" +
                               nota::pluginscanner::encodeScanResults({vst3, clap}) + "\ntrailer\n";
    std::vector<nota::plugins::PluginDescriptor> decoded;
    CHECK(nota::pluginscanner::decodeScanResults(framed, decoded));
    REQUIRE(decoded.size() == 2);
    CHECK(decoded[0].name == vst3.name);
    CHECK(decoded[0].serializedXml == vst3.serializedXml);
    CHECK(decoded[1].identifier == clap.identifier);
    CHECK(decoded[1].format == nota::plugins::PluginFormatKind::Clap);
    CHECK(decoded[1].isInstrument);
}

TEST_CASE("Pluginscanner: Builtin format registration and scanner state") {
    SECTION("Builtin format registration") {
        nota::pluginscanner::registerBuiltinFormatBackends();
        const auto formats = nota::plugins::PluginFormatRegistry::instance().listFormats();
        bool hasVst3 = false;
        bool hasVst2 = false;
        for (const auto& f : formats) {
            if (f.id == "VST3" && f.kind == nota::plugins::PluginFormatKind::Vst3 && f.isFileBased) hasVst3 = true;
            if (f.id == "VST2" && f.kind == nota::plugins::PluginFormatKind::Vst2 && f.isFileBased) hasVst2 = true;
        }
        CHECK(hasVst3);
        CHECK(hasVst2);
    }

    SECTION("Scanner state") {
        const auto tmp = nota::test::makeTempDir("nota-test-pluginscanner-state");
        nota::plugins::PluginFormatRegistry emptyReg;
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
    auto cat = nota::pluginscanner::createCatalog(&nota::plugins::PluginFormatRegistry::instance(), tmp.string());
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

TEST_CASE("Catalogue reads legacy UIDs lazily but requires exact LV2 and CLAP product IDs") {
    const auto tmp = nota::test::makeTempDir("nota-legacy-catalogue");
    std::ofstream(tmp / "plugins.xml") << R"(<KNOWNPLUGINS>
        <PLUGIN name="Gain" format="VST3" file="/new/Gain.vst3" uniqueId="42" uid="42"/>
        </KNOWNPLUGINS>)";
    nota::plugins::PluginFormatRegistry registry;
    nota::plugins::PluginCatalogImpl catalog(&registry, tmp.string(), true);
    nota::plugins::PluginDescriptor desc;
    REQUIRE(catalog.descriptorAt(0, desc));
    const auto suffix = desc.identifier.substr(desc.identifier.rfind('-'));
    CHECK(catalog.indexOfId(("VST3-Gain-previous" + suffix).c_str()) == 0);
    CHECK(catalog.indexOfId(("LV2:VST3-Gain-previous" + suffix).c_str()) == -1);
    CHECK(catalog.indexOfId(("CLAP:VST3-Gain-previous" + suffix).c_str()) == -1);
    std::filesystem::remove_all(tmp);
}
