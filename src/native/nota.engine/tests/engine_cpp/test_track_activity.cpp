// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Deactivated tracks (#545, specs/153): silence, latency, solo, groups, undo, and hosted plug-ins
// that leave memory while their track is off.

#include "nota/engine/NotaEngine.h"
#include "nota/pluginhost/PluginHostBackendRegistry.h"

#include <array>
#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <memory>
#include <system_error>
#include <thread>
#include <vector>

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

// Last: on Linux it brings in Xlib, whose macros (None, Status…) break headers read after it.
#include "fixtures/MockClapHostBackend.h"

namespace {

constexpr int32_t kFrames = 4096;
constexpr double kRate = 48000.0;

// What a constant track adds to a side of the master: a centred pan is 3 dB down.
constexpr float kCentre = 0.70710678f;

nota::Engine::Track constantTrack(nota::Engine& eng, float level, double startBeat = 0.0) {
    auto track = eng.tracks().addAudio();
    const std::vector<float> audio(48000 * 2, level);
    REQUIRE(track.pasteAudioFrames(audio.data(), 48000, startBeat, "DC") == 0);
    return track;
}

// The last frame of a block played from the start: past any latency these tests make.
float playedLevel(nota::Engine& eng) {
    eng.transport().stop();
    eng.transport().seekBeats(0.0);
    eng.transport().play();
    std::vector<float> out(static_cast<size_t>(kFrames) * 2, 0.0f);
    eng.diagnostics().renderOffline(out.data(), kFrames, kRate);
    eng.transport().stop();
    return out[out.size() - 2];
}

struct PluginCatalogDir {
    std::filesystem::path dir = std::filesystem::temp_directory_path() / "nota_track_activity_test";
    std::shared_ptr<nota::pluginhost::IPluginHostBackend> originalBackend;

    PluginCatalogDir() {
        std::error_code ec;
        std::filesystem::remove_all(dir, ec);
        std::filesystem::create_directories(dir, ec);
        std::ofstream(dir / "plugins.xml", std::ios::binary)
            << "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<KNOWNPLUGINS>\n"
               "  <PLUGIN name=\"MockSynth\" format=\"CLAP\" category=\"Synth\" manufacturer=\"Nota\" "
               "version=\"1.0\" file=\"MockSynth.clap\" uniqueId=\"1111\" isInstrument=\"1\" "
               "numInputs=\"0\" numOutputs=\"2\" isShell=\"0\" uid=\"1111\"/>\n"
               "  <PLUGIN name=\"MockFx\" format=\"CLAP\" category=\"Effect\" manufacturer=\"Nota\" "
               "version=\"1.0\" file=\"MockFx.clap\" uniqueId=\"2222\" isInstrument=\"0\" "
               "numInputs=\"2\" numOutputs=\"2\" isShell=\"0\" uid=\"2222\"/>\n</KNOWNPLUGINS>\n";
        setDir(dir.string().c_str());
        nota::pluginhost::registerBuiltinHostBackends();
        auto& registry = nota::pluginhost::PluginHostBackendRegistry::instance();
        originalBackend = registry.find("CLAP");
        registry.registerBackend(std::make_shared<nota::test::MockClapHostBackend>());
    }
    ~PluginCatalogDir() {
        nota::pluginhost::PluginHostBackendRegistry::instance().registerBackend(originalBackend);
        setDir(nullptr);
        std::error_code ec;
        std::filesystem::remove_all(dir, ec);
    }
    PluginCatalogDir(const PluginCatalogDir&) = delete;
    PluginCatalogDir& operator=(const PluginCatalogDir&) = delete;

  private:
    static void setDir(const char* value) {
#if defined(_WIN32)
        _putenv_s("NOTA_DATA_DIR", value ? value : "");
#else
        if (value) setenv("NOTA_DATA_DIR", value, 1);
        else
            unsetenv("NOTA_DATA_DIR");
#endif
    }
};

int32_t loadState(const nota::Engine::Device& d) {
    return d.pluginLoadState(nullptr, nullptr);
}
constexpr int32_t kUnloaded = 5;

} // namespace

TEST_CASE("Track activity: an off track is silent and keeps its settings") {
    nota::Engine eng;
    auto a = constantTrack(eng, 0.25f);
    auto b = constantTrack(eng, 0.5f);
    CHECK_THAT(playedLevel(eng), Catch::Matchers::WithinAbs(0.75f * kCentre, 1e-4f));

    a.setMute(true);
    a.setMute(false);
    REQUIRE(a.setActive(false));
    CHECK(a.active() == 0);
    CHECK(a.isOff());
    CHECK_THAT(playedLevel(eng), Catch::Matchers::WithinAbs(0.5f * kCentre, 1e-4f));

    // Its solo is kept, and gates nobody while it is off.
    a.setSolo(true);
    CHECK_THAT(playedLevel(eng), Catch::Matchers::WithinAbs(0.5f * kCentre, 1e-4f));
    CHECK(a.info()->soloed == 1);
    REQUIRE(a.setActive(true));
    CHECK_THAT(playedLevel(eng), Catch::Matchers::WithinAbs(0.25f * kCentre, 1e-4f));
    a.setSolo(false);

    // Independent of mute.
    b.setMute(true);
    REQUIRE(b.setActive(false));
    REQUIRE(b.setActive(true));
    CHECK(b.info()->muted == 1);

    // Cue is one of the reasons a silent track still renders: not an off one.
    a.setCue(true);
    REQUIRE(a.setActive(false));
    CHECK(playedLevel(eng) == 0.0f);
}

TEST_CASE("Track activity: an off track adds no latency") {
    nota::Engine eng;
    constantTrack(eng, 0.25f, 0.25);
    auto slow = eng.tracks().addAudio();
    REQUIRE(slow.devices().add("ceiling") == 0);
    const auto firstSound = [&] {
        std::vector<float> out(static_cast<size_t>(kFrames) * 4, 0.0f);
        eng.transport().seekBeats(16.0); // past the clip: empties the delay lines
        eng.transport().play();
        eng.diagnostics().renderOffline(out.data(), kFrames, kRate);
        eng.transport().stop();
        eng.transport().seekBeats(0.0);
        eng.transport().play();
        eng.diagnostics().renderOffline(out.data(), kFrames * 2, kRate);
        eng.transport().stop();
        for (int32_t i = 0; i < kFrames * 2; ++i)
            if (std::fabs(out[static_cast<size_t>(i) * 2]) > 1e-4f) return i;
        return kFrames * 2;
    };
    firstSound(); // prepares the devices at the render rate
    slow.refreshDelayCompensation();
    const int32_t latency = slow.latencySamples();
    REQUIRE(latency > 0);
    const int32_t delayed = firstSound();
    REQUIRE(slow.setActive(false));
    CHECK(slow.latencySamples() == 0);
    CHECK(firstSound() == delayed - latency);
    REQUIRE(slow.setActive(true));
    CHECK(slow.latencySamples() == latency);
    CHECK(firstSound() == delayed);
}

TEST_CASE("Track activity: a group switches everything in it and members keep their own state") {
    nota::Engine eng;
    auto a = constantTrack(eng, 0.25f);
    auto b = constantTrack(eng, 0.5f);
    auto inner = eng.tracks().addGroup();
    auto outer = eng.tracks().addGroup();
    REQUIRE(inner.setGroup(outer.id()));
    REQUIRE(a.setGroup(inner.id()));
    REQUIRE(b.setActive(false));
    REQUIRE(b.setGroup(inner.id()));
    CHECK_THAT(playedLevel(eng), Catch::Matchers::WithinAbs(0.25f * kCentre, 1e-4f));

    REQUIRE(outer.setActive(false));
    CHECK((a.isOff() && b.isOff() && inner.isOff() && outer.isOff()));
    CHECK((a.active() == 1 && b.active() == 0 && inner.active() == 1));
    CHECK(playedLevel(eng) == 0.0f);

    // Out of the group it sounds; back in, it is off again.
    REQUIRE(a.setGroup(-1));
    CHECK(!a.isOff());
    CHECK_THAT(playedLevel(eng), Catch::Matchers::WithinAbs(0.25f * kCentre, 1e-4f));
    REQUIRE(a.setGroup(inner.id()));
    CHECK(a.isOff());

    REQUIRE(outer.setActive(true));
    CHECK((!a.isOff() && b.isOff()));
    CHECK_THAT(playedLevel(eng), Catch::Matchers::WithinAbs(0.25f * kCentre, 1e-4f));
}

TEST_CASE("Track activity: a set is one undo step and copies carry the state") {
    nota::Engine eng;
    auto a = constantTrack(eng, 0.25f);
    auto b = constantTrack(eng, 0.5f);
    const std::array<int32_t, 2> both{a.id(), b.id()};
    const uint64_t before = eng.history().editCount();
    REQUIRE(eng.tracks().setActive(both.data(), 2, false));
    CHECK(eng.history().editCount() == before + 1);
    REQUIRE(eng.tracks().setActive(both.data(), 2, false)); // nothing to change, no step
    CHECK(eng.history().editCount() == before + 1);
    CHECK(playedLevel(eng) == 0.0f);

    CHECK(eng.history().undo());
    CHECK((!a.isOff() && !b.isOff()));
    CHECK_THAT(playedLevel(eng), Catch::Matchers::WithinAbs(0.75f * kCentre, 1e-4f));
    CHECK(eng.history().redo());
    CHECK((a.isOff() && b.isOff()));
    CHECK(playedLevel(eng) == 0.0f);

    const int32_t copy = eng.tracks().duplicate(a.id());
    REQUIRE(copy >= 0);
    CHECK(eng.tracks().byId(copy).isOff());

    auto ret = eng.tracks().addReturn();
    CHECK(!ret.setActive(false)); // returns and the Master stay on
    CHECK(!eng.tracks().master().setActive(false));
    const std::array<int32_t, 2> mixed{b.id(), ret.id()};
    CHECK(!eng.tracks().setActive(mixed.data(), 2, true));
    CHECK(b.active() == 0);
}

TEST_CASE("Track activity: notes stop with the track") {
    nota::Engine eng;
    auto synth = eng.tracks().addInstrument("volt");
    auto clip = synth.clip(synth.addMidiClip(0.0, 8.0));
    nota::engine::NoteData note{};
    note.pitch = 60;
    note.lengthBeats = 8.0;
    note.velocity = 0.9f;
    REQUIRE(clip.setNotes(&note, 1));
    auto receiver = eng.tracks().addInstrument("volt");
    receiver.setMidiSource(synth.id());

    eng.transport().seekBeats(0.0);
    eng.transport().play();
    std::vector<float> out(static_cast<size_t>(kFrames) * 2, 0.0f);
    eng.diagnostics().renderOffline(out.data(), kFrames, kRate);
    CHECK(synth.soundingNotes()[0] != 0);
    CHECK(receiver.devices().instrument().heldNotes(nullptr, 0) >= 0);

    REQUIRE(synth.setActive(false)); // while its note is down
    for (int i = 0; i < 40; ++i) eng.diagnostics().renderOffline(out.data(), kFrames, kRate);
    CHECK(synth.soundingNotes()[0] == 0);
    CHECK(std::fabs(out[out.size() - 2]) < 1e-4f); // the routed copy was let go too
    synth.noteOn(64, 1.0f);                        // nor does it hear the keyboard
    eng.diagnostics().renderOffline(out.data(), kFrames, kRate);
    CHECK(synth.soundingNotes()[1] == 0);
    CHECK(std::fabs(out[out.size() - 2]) < 1e-4f);
    eng.transport().stop();
}

TEST_CASE("Track activity: hosted plug-ins leave memory and come back as they were") {
    using nota::test::MockClapInstance;
    const PluginCatalogDir catalog;
    nota::Engine eng;
    auto diag = eng.diagnostics();
    MockClapInstance::alive = MockClapInstance::created = 0;

    auto track = eng.tracks().addPluginInstrument(0);
    REQUIRE(track.isValid());
    REQUIRE(track.devices().addPlugin(1) == 0);
    REQUIRE(diag.waitPluginLoads(5000) == 0);
    REQUIRE(MockClapInstance::alive == 2);
    auto synth = track.devices().instrument();
    auto fx = track.devices().device(0);
    fx.pluginParameter(0).set(0.8f);
    synth.pluginParameter(0).set(0.3f);
    const int32_t latency = track.latencySamples();
    CHECK(latency > 0);

    SECTION("unloaded although undo still holds the devices, and reloaded with their settings") {
        REQUIRE(track.setActive(false));
        CHECK(diag.servicePluginLoads() >= 2);
        CHECK(MockClapInstance::alive == 0);
        CHECK((loadState(synth) == kUnloaded && loadState(fx) == kUnloaded));
        CHECK(diag.waitPluginLoads(0) == 0); // nothing is waiting to load

        std::vector<uint8_t> state(64);
        CHECK(fx.pluginGetState(state.data(), 64) > 0); // a save while it is off keeps them

        CHECK(track.loadingPlugins() == 0);
        REQUIRE(track.setActive(true));
        REQUIRE(diag.waitPluginLoads(5000) == 0);
        CHECK(MockClapInstance::alive == 2);
        CHECK_THAT(fx.pluginParameter(0).get(), Catch::Matchers::WithinAbs(0.8f, 1e-6f));
        CHECK_THAT(synth.pluginParameter(0).get(), Catch::Matchers::WithinAbs(0.3f, 1e-6f));
        CHECK(track.latencySamples() == latency);
    }
    SECTION("not while a render is still inside one, though no device runs") {
        std::vector<float> out(512 * 2, 0.0f);
        diag.renderOffline(out.data(), 512);
        MockClapInstance::stalling = false;
        MockClapInstance::stall = true;
        std::thread callback([&] { eng.audio().renderDeviceBlock(out.data(), 512); });
        while (!MockClapInstance::stalling) std::this_thread::yield();
        const bool off = track.setActive(false);
        diag.servicePluginLoads();
        const int32_t during = MockClapInstance::alive;
        MockClapInstance::stall = false;
        callback.join();
        CHECK((off && during == 2));
        diag.servicePluginLoads();
        CHECK(MockClapInstance::alive == 0);
    }
    SECTION("off and on before the next service keeps the same instances") {
        REQUIRE(track.setActive(false));
        REQUIRE(track.setActive(true));
        diag.servicePluginLoads();
        CHECK((MockClapInstance::alive == 2 && MockClapInstance::created == 2));
    }
    SECTION("undo and redo move them as well") {
        REQUIRE(track.setActive(false));
        diag.servicePluginLoads();
        REQUIRE(eng.history().undo());
        REQUIRE(diag.waitPluginLoads(5000) == 0);
        CHECK(MockClapInstance::alive == 2);
        REQUIRE(eng.history().redo());
        diag.servicePluginLoads();
        CHECK(MockClapInstance::alive == 0);
    }
    SECTION("one added to, or copied with, a track that is off isn't loaded") {
        REQUIRE(track.setActive(false));
        diag.servicePluginLoads();
        MockClapInstance::created = 0;
        REQUIRE(track.devices().addPlugin(1) == 1);
        const int32_t copy = eng.tracks().duplicate(track.id());
        REQUIRE(copy >= 0);
        CHECK(diag.waitPluginLoads(200) == 0);
        CHECK(MockClapInstance::created == 0);
        CHECK(loadState(track.devices().device(1)) == kUnloaded);

        auto twin = eng.tracks().byId(copy);
        REQUIRE(twin.setActive(true));
        REQUIRE(diag.waitPluginLoads(5000) == 0);
        CHECK(MockClapInstance::alive == 3); // the copy's three, none of the original's
        CHECK_THAT(twin.devices().device(0).pluginParameter(0).get(), Catch::Matchers::WithinAbs(0.8f, 1e-6f));
    }
    SECTION("switched off while loading") {
        REQUIRE(track.devices().addPlugin(1) == 1);
        diag.servicePluginLoads(); // handed to the loader
        REQUIRE(track.setActive(false));
        CHECK(diag.waitPluginLoads(500) == 0);
        CHECK(MockClapInstance::alive == 0);
        REQUIRE(track.setActive(true));
        REQUIRE(diag.waitPluginLoads(5000) == 0);
        CHECK(MockClapInstance::alive == 3);
    }
}
