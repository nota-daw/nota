// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Drives the LV2 scan and host backends against the probe bundle, without JUCE.

#include "nota/plugins/PluginDescriptor.h"
#include "Lv2TestWindow.h"
#include "backends/lv2/Lv2HostBackend.h"
#include "discovery/FileFormatDiscovery.h"
#include "nota/pluginscanner/OutOfProcessScanner.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/IPluginHostBackend.h"
#include "nota/plugins/PluginHostBackendRegistry.h"
#include "nota/plugins/IPluginFormatBackend.h"
#include "nota/plugins/PluginFormatRegistry.h"

#include <array>
#include <chrono>
#include <iterator>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <memory>
#include <string>
#include <string_view>
#include <thread>
#include <utility>
#include <vector>

#include <catch2/catch_approx.hpp>
#include <catch2/catch_test_macros.hpp>

// Minimal definitions so the two backends link without the JUCE-bearing shared modules.
namespace nota::plugins {
IHostedPluginListener::~IHostedPluginListener() = default;
IHostedPluginInstance::~IHostedPluginInstance() = default;
IPluginHostBackend::~IPluginHostBackend() = default;
void PluginHostBackendRegistry::registerBackend(std::shared_ptr<IPluginHostBackend> backend) {
    backends_.push_back(std::move(backend));
}
std::shared_ptr<IPluginHostBackend> PluginHostBackendRegistry::find(std::string_view id) const {
    for (const auto& b : backends_)
        if (b && b->descriptor().id == id) return b;
    return {};
}
} // namespace nota::plugins

namespace nota::plugins {
IPluginFormatBackend::~IPluginFormatBackend() = default;
PluginFormatRegistry::PluginFormatRegistry() = default;
PluginFormatRegistry::~PluginFormatRegistry() = default;
void PluginFormatRegistry::registerBackend(std::shared_ptr<IPluginFormatBackend> backend) {
    backends_.push_back(std::move(backend));
}
std::shared_ptr<IPluginFormatBackend> PluginFormatRegistry::find(std::string_view id) const {
    for (const auto& b : backends_)
        if (b && b->descriptor().id == id) return b;
    return {};
}
} // namespace nota::plugins

namespace {
using namespace nota;

std::vector<plugins::PluginDescriptor> scan() {
    plugins::PluginFormatRegistry registry;
    plugins::detail::registerLv2FormatBackend(registry);
    const auto backend = registry.find("LV2");
    const auto candidates = backend->discoverCandidates({NOTA_TEST_LV2_DIR}, "");
    REQUIRE(candidates.size() == 1);
    const pluginscanner::OutOfProcessScanner worker(NOTA_TEST_SCANWORKER);
    const auto found = worker.scanDescriptions("LV2", candidates.front());
    REQUIRE(found.size() == 2);
    return found;
}

std::unique_ptr<plugins::IHostedPluginInstance> create(const std::string& id) {
    static plugins::PluginHostBackendRegistry registry;
    static const bool once = (plugins::detail::registerLv2HostBackend(registry), true);
    (void)once;
    for (const auto& d : scan()) {
        if (d.identifier != id) continue;
        std::string error;
        auto instance = registry.find("LV2")->createInstance(d, 48000.0, 64, &error);
        INFO(error);
        REQUIRE(instance);
        return instance;
    }
    FAIL("not scanned: " << id);
    return {};
}

// Runs one 64-frame block of constant input and returns the left channel.
std::array<float, 64> run(plugins::IHostedPluginInstance& plugin, const dsp::HostedMidiEvent* midi = nullptr,
    int32_t count = 0, const dsp::TransportInfo* time = nullptr) {
    std::array<float, 64> left{}, right{};
    left.fill(1.0f);
    right.fill(1.0f);
    float* channels[2] = {left.data(), right.data()};
    plugin.process(channels, 2, 64, midi, count, time);
    return left;
}

} // namespace

TEST_CASE("LV2 scan lists an effect and an instrument once each") {
    const auto found = scan();
    REQUIRE(found.size() == 2);
    for (const auto& d : found) {
        CHECK(d.formatName == "LV2");
        CHECK(d.hasSharedContainer);
        CHECK(d.isInstrument == (d.identifier == "LV2:urn:nota:probe:synth"));
    }
}

TEST_CASE("LV2 worker and host both reject an incompatible copy of an installed bundle") {
    namespace fs = std::filesystem;
    const auto good = scan();
    auto gain = good[0].isInstrument ? good[1] : good[0];
    const auto path =
        fs::temp_directory_path() /
        ("nota-incompatible-" + std::to_string(std::chrono::steady_clock::now().time_since_epoch().count()) + ".lv2");
    fs::copy(gain.fileOrIdentifier, path, fs::copy_options::recursive);
    gain.fileOrIdentifier = path.string();
    const auto ttl = path / "probe.ttl";
    std::ifstream input(ttl);
    std::string text((std::istreambuf_iterator<char>(input)), {});
    input.close();
    SECTION("unsupported required feature") {
        text += "\n<urn:nota:probe:gain> lv2:requiredFeature <urn:nota:unsupported> .\n";
    }
    SECTION("unsupported mandatory port") {
        const auto pos = text.find("lv2:AudioPort");
        REQUIRE(pos != std::string::npos);
        text.replace(pos, std::string_view("lv2:AudioPort").size(), "<urn:nota:unknownPort>");
    }
    std::ofstream(ttl) << text;
    const pluginscanner::OutOfProcessScanner worker(NOTA_TEST_SCANWORKER);
    const auto found = worker.scanDescriptions("LV2", gain.fileOrIdentifier);
    REQUIRE(found.size() == 1);
    CHECK(found.front().isInstrument);
    plugins::PluginHostBackendRegistry host;
    plugins::detail::registerLv2HostBackend(host);
    std::string error;
    CHECK_FALSE(host.find("LV2")->createInstance(gain, 48000.0, 64, &error));
    CHECK(error.find("Unsupported or missing LV2 plug-in") != std::string::npos);
    fs::remove_all(path);
}

TEST_CASE("LV2 effect processes, reports latency and tempo, and runs its worker") {
    auto plugin = create("LV2:urn:nota:probe:gain");
    REQUIRE(plugin->paramCount() == 4);
    CHECK(plugin->paramId(0) == "gain");
    CHECK(plugin->paramGet(0) == Catch::Approx(0.5f));
    plugin->paramSet(0, 0.25f);

    dsp::TransportInfo time;
    time.bpm = 97.0;
    time.isPlaying = true;
    CHECK(run(*plugin, nullptr, 0, &time)[10] == Catch::Approx(0.5f));
    CHECK(plugin->latencySamples() == 16);

    // The worker answers on its own thread; the reply lands after a later run.
    for (int i = 0; i < 100; ++i) {
        std::this_thread::sleep_for(std::chrono::milliseconds(2));
        run(*plugin);
    }
    std::vector<uint8_t> state;
    REQUIRE(plugin->tryGetState(state));
    const std::string text(state.begin(), state.end());
    INFO(text);
    CHECK(text.find("urn:nota:probe#stored") != std::string::npos);
    CHECK(text.find("42") != std::string::npos);

    auto copy = create("LV2:urn:nota:probe:gain");
    REQUIRE(copy->restoreState(state.data(), static_cast<int32_t>(state.size())));
    CHECK(copy->paramGet(0) == Catch::Approx(0.25f));
    CHECK(run(*copy)[10] == Catch::Approx(0.5f));

    REQUIRE(plugin->prepare(96000.0, 64)); // re-instantiates, keeping the settings
    CHECK(run(*plugin)[10] == Catch::Approx(0.5f));

    const std::string junk = "not turtle";
    CHECK_FALSE(copy->restoreState(reinterpret_cast<const uint8_t*>(junk.data()), static_cast<int32_t>(junk.size())));
}

TEST_CASE("LV2 plug-in starts with the default state its bundle carries") {
    const auto state = create("LV2:urn:nota:probe:gain")->getState(); // the probe saves what it was given
    const std::string text(state.begin(), state.end());
    INFO(text);
    CHECK(text.find("555") != std::string::npos);
}

TEST_CASE("LV2 control ports start at the values of the bundle's default state") {
    auto plugin = create("LV2:urn:nota:probe:synth");
    const int32_t level = plugin->paramIndexOfId("level"), tone = plugin->paramIndexOfId("tone");
    REQUIRE(level >= 0);
    REQUIRE(tone >= 0);
    CHECK(plugin->paramGet(level) == Catch::Approx(0.75f));
    CHECK(plugin->paramText(tone) == "1.2e+04"); // no value of its own: the port's default, at this rate

    // A new rate makes the instance anew; what was set since stays.
    plugin->paramSet(level, 0.5f);
    REQUIRE(plugin->prepare(96000.0, 64));
    CHECK(plugin->paramGet(level) == Catch::Approx(0.5f));
}

TEST_CASE("LV2 sample-rate controls follow the rate the plug-in runs at") {
    auto plugin = create("LV2:urn:nota:probe:gain");
    const int32_t cutoff = plugin->paramIndexOfId("cutoff");
    REQUIRE(cutoff >= 0);
    // The probe saves the value it was given in its last run.
    const auto heard = [&](const char* wanted) {
        run(*plugin);
        const auto state = plugin->getState();
        const std::string text(state.begin(), state.end());
        INFO(text);
        CHECK(text.find(wanted) != std::string::npos);
    };
    CHECK(plugin->paramGet(cutoff) == Catch::Approx(0.5f));
    CHECK(plugin->paramText(cutoff) == "1.2e+04");
    heard("12000");
    REQUIRE(plugin->prepare(96000.0, 64));
    CHECK(plugin->paramGet(cutoff) == Catch::Approx(0.5f));
    CHECK(plugin->paramText(cutoff) == "2.4e+04");
    heard("24000");
}

TEST_CASE("LV2 enumerations only take the values of their scale points") {
    auto plugin = create("LV2:urn:nota:probe:gain");
    const int32_t mode = plugin->paramIndexOfId("mode"), shape = plugin->paramIndexOfId("shape");
    REQUIRE(mode >= 0);
    REQUIRE(shape >= 0);
    for (const auto& [at, text] : {std::pair{0.1f, "0"}, {0.3f, "2"}, {0.5f, "2"}, {0.7f, "2"}, {0.8f, "4"}}) {
        plugin->paramSet(mode, at);
        CHECK(plugin->paramText(mode) == text);
    }
    CHECK(plugin->paramText(shape) == "0.25");
    for (const auto& [at, text] : {std::pair{0.05f, "0"}, {0.3f, "0.25"}, {0.9f, "1"}}) {
        plugin->paramSet(shape, at);
        CHECK(plugin->paramText(shape) == text);
    }
}

TEST_CASE("LV2 scan stamps a bundle with its newest file") {
    plugins::PluginFormatRegistry registry;
    plugins::detail::registerLv2FormatBackend(registry);
    const auto backend = registry.find("LV2");
    const auto bundle = backend->discoverCandidates({NOTA_TEST_LV2_DIR}, "").front();
    CHECK(backend->candidateTimestampMs(bundle) != 0);

    // A file that changes in a subfolder counts too, though the subfolder's own stamp stays.
    namespace fs = std::filesystem;
    const auto copy = fs::temp_directory_path() /
                      ("nota-lv2-stamp-" + std::to_string(std::chrono::steady_clock::now().time_since_epoch().count()));
    fs::create_directories(copy / "presets");
    const auto nested = copy / "presets" / "one.ttl";
    std::ofstream(nested) << "# preset";
    const auto before = backend->candidateTimestampMs(copy.string());
    fs::last_write_time(nested, fs::last_write_time(nested) + std::chrono::hours(1));
    CHECK(backend->candidateTimestampMs(copy.string()) > before);
    fs::remove_all(copy);
}

TEST_CASE("LV2 tempo is counted in the beats of the time signature") {
    auto plugin = create("LV2:urn:nota:probe:gain");
    dsp::TransportInfo time;
    time.bpm = 97.0; // quarter notes
    time.tsNum = 6;
    time.tsDenom = 8;
    run(*plugin, nullptr, 0, &time);
    const auto state = plugin->getState(); // the probe saves the tempo it was given
    const std::string text(state.begin(), state.end());
    INFO(text);
    CHECK(text.find("194") != std::string::npos);
}

TEST_CASE("LV2 instrument releases its notes after a block with too many events") {
    auto plugin = create("LV2:urn:nota:probe:synth");
    std::vector<dsp::HostedMidiEvent> events(8000, {8, 3, {0xb0, 1, 1, 0}});
    events.front() = {8, 3, {0x90, 60, 100, 0}};
    events.back() = {40, 3, {0x80, 60, 0, 0}};
    CHECK(run(*plugin, events.data(), 4096)[63] == 0.5f);               // the note is held
    CHECK(run(*plugin, events.data() + 8000 - 4096, 4096)[63] == 0.0f); // a full block arrives whole
    CHECK(run(*plugin, events.data(), 8000)[63] == 0.5f);               // too many: the release is lost
    CHECK(run(*plugin)[63] == 0.0f);
}

TEST_CASE("LV2 instrument starts and stops notes at their offsets") {
    auto plugin = create("LV2:urn:nota:probe:synth");
    const dsp::HostedMidiEvent notes[2] = {{8, 3, {0x90, 60, 100, 0}}, {40, 3, {0x80, 60, 0, 0}}};
    const auto out = run(*plugin, notes, 2);
    CHECK(out[7] == 0.0f);
    CHECK(out[8] == 0.5f);
    CHECK(out[39] == 0.5f);
    CHECK(out[40] == 0.0f);
}

TEST_CASE("LV2 native editor embeds, reports its size and relays edits") {
    Lv2TestWindow parent;
    if (!parent.handle()) SKIP("no display");
    auto plugin = create("LV2:urn:nota:probe:gain");
    REQUIRE(plugin->hasEditor());
    for (int i = 0; i < 10; ++i) {
        REQUIRE(plugin->attachNativeEditor(parent.handle(), {}));
        plugin->idleEditor();
        CHECK(parent.childCount() == 1);
        int32_t width = 0, height = 0;
        REQUIRE(plugin->preferredEditorSize(width, height));
        CHECK(width == 320);
        CHECK(height == 200);
        CHECK(plugin->paramGet(0) == Catch::Approx(0.75f));
        run(*plugin);
        const auto state = plugin->getState();
        CHECK(std::string(state.begin(), state.end()).find("77") != std::string::npos); // both atoms arrived
        // A rate change replaces the instance the editor points into; the editor follows it.
        REQUIRE(plugin->prepare(i % 2 ? 48000.0 : 96000.0, 64));
        plugin->idleEditor();
        plugin->detachNativeEditor();
        CHECK(parent.childCount() == 0);
    }
}
