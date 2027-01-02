// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A full undo history: one user action costs one old step, however many edits it holds, and the
// marks a take and a Session pass keep into the history move with it.

#include "nota/engine/NotaEngine.h"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>
#include <catch2/generators/catch_generators.hpp>
#include <catch2/matchers/catch_matchers.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

namespace {

using Catch::Matchers::WithinAbs;
using nota::engine::MixTargetKind;
using nota::engine::MixTargetSpec;

constexpr int32_t kDepth = 128; // EngineRuntime::kMaxUndoDepth

void gesture(nota::Engine& eng, nota::Engine::Track& track, float volume) {
    const MixTargetSpec target{MixTargetKind::TrackVolume, track.id(), -1, -1};
    const int32_t handle = eng.history().beginMixGesture(&target, 1);
    REQUIRE(handle > 0);
    track.setVolume(volume);
    eng.history().endMixGesture(handle);
}

// `steps` single edits of the master volume: 0.5 and 0.6 in turn.
void fill(nota::Engine& eng, int32_t steps) {
    eng.mixer().setMasterVolume(0.6f);
    eng.history().clear();
    const MixTargetSpec target{MixTargetKind::MasterVolume, -1, -1, -1};
    for (int32_t i = 0; i < steps; ++i) {
        const int32_t handle = eng.history().beginMixGesture(&target, 1);
        eng.mixer().setMasterVolume(i % 2 == 0 ? 0.5f : 0.6f);
        eng.history().endMixGesture(handle);
    }
}

int32_t undoAll(nota::Engine& eng) {
    int32_t steps = 0;
    while (eng.history().undo()) ++steps;
    return steps;
}

float volumeOf(const nota::Engine::Track& track) {
    return track.info()->volume;
}

std::vector<nota::Engine::Track> addTracks(nota::Engine& eng, int32_t count) {
    std::vector<nota::Engine::Track> tracks;
    for (int32_t i = 0; i < count; ++i) {
        tracks.push_back(eng.tracks().addAudio());
        tracks.back().setVolume(0.8f);
    }
    return tracks;
}

void render(nota::Engine& eng, double beats) { // 120 BPM
    std::vector<float> out(512);
    for (int32_t left = static_cast<int32_t>(beats * 24000.0); left > 0; left -= 256)
        eng.diagnostics().renderOffline(out.data(), 256, 48000.0);
}

} // namespace

TEST_CASE("Undo group: costs a full history one step") {
    nota::Engine eng;
    auto tracks = addTracks(eng, 16);
    fill(eng, 200);
    auto history = eng.history();

    SECTION("16 gestures") {
        history.beginGroup();
        for (auto& t : tracks) gesture(eng, t, 0.3f);
        history.endGroup();
        REQUIRE(history.undo());
        for (auto& t : tracks) CHECK_THAT(volumeOf(t), WithinAbs(0.8f, 1e-6f));
        REQUIRE(history.redo());
        for (auto& t : tracks) CHECK_THAT(volumeOf(t), WithinAbs(0.3f, 1e-6f));
        CHECK(undoAll(eng) == kDepth);
    }
    SECTION("more gestures than the history holds") {
        history.beginGroup();
        for (int32_t i = 0; i < 2 * kDepth; ++i) gesture(eng, tracks[0], i % 2 == 0 ? 0.3f : 0.4f);
        history.endGroup();
        REQUIRE(history.undo());
        CHECK_THAT(volumeOf(tracks[0]), WithinAbs(0.8f, 1e-6f));
        CHECK(undoAll(eng) == kDepth - 1);
    }
    SECTION("gestures around graph edits") {
        const int32_t count = eng.tracks().count();
        history.beginGroup();
        gesture(eng, tracks[0], 0.3f);
        gesture(eng, tracks[1], 0.3f);
        eng.tracks().addAudio();
        gesture(eng, tracks[2], 0.3f);
        eng.tracks().addAudio();
        history.endGroup();
        REQUIRE(history.undo());
        CHECK(eng.tracks().count() == count);
        for (int32_t i = 0; i < 3; ++i) CHECK_THAT(volumeOf(tracks[static_cast<size_t>(i)]), WithinAbs(0.8f, 1e-6f));
        REQUIRE(history.redo());
        CHECK(eng.tracks().count() == count + 2);
        for (int32_t i = 0; i < 3; ++i) CHECK_THAT(volumeOf(tracks[static_cast<size_t>(i)]), WithinAbs(0.3f, 1e-6f));
        CHECK(undoAll(eng) == kDepth);
    }
    SECTION("nested groups") {
        history.beginGroup();
        gesture(eng, tracks[0], 0.3f);
        history.beginGroup();
        gesture(eng, tracks[1], 0.3f);
        gesture(eng, tracks[2], 0.3f);
        history.endGroup();
        gesture(eng, tracks[3], 0.3f);
        history.endGroup();
        REQUIRE(history.undo());
        for (auto& t : tracks) CHECK_THAT(volumeOf(t), WithinAbs(0.8f, 1e-6f));
        CHECK(undoAll(eng) == kDepth - 1);
    }
    SECTION("saved device states") {
        const int32_t at = tracks[0].devices().add("eq");
        REQUIRE(at >= 0);
        fill(eng, 200);
        auto eq = tracks[0].devices().device(at);
        history.beginGroup();
        for (int32_t band = 0; band < 8; ++band) REQUIRE(eq.setEqBandText(band, "Band", "note"));
        history.endGroup();
        REQUIRE(history.undo());
        for (int32_t band = 0; band < 8; ++band) CHECK(eq.eqBandText(band, 0).empty());
        CHECK(undoAll(eng) == kDepth - 1);
    }
    SECTION("a group that changes nothing costs nothing") {
        history.beginGroup();
        gesture(eng, tracks[0], 0.8f);
        history.endGroup();
        CHECK(undoAll(eng) == kDepth);
    }
}

TEST_CASE("Undo group: a cancelled one leaves a full history alone") {
    nota::Engine eng;
    auto tracks = addTracks(eng, 16);
    fill(eng, 200);
    const int32_t count = eng.tracks().count();
    eng.history().beginGroup();
    for (auto& t : tracks) gesture(eng, t, 0.3f);
    eng.tracks().addAudio();
    CHECK(eng.history().cancelGroup());
    CHECK(eng.tracks().count() == count);
    for (auto& t : tracks) CHECK_THAT(volumeOf(t), WithinAbs(0.8f, 1e-6f));
    CHECK(!eng.history().canRedo());
    CHECK(undoAll(eng) == kDepth);
}

// Edits a gesture makes on the way are part of its step, also when they push old steps out.
TEST_CASE("Pad gestures: two held at once undo one by one, wherever the pad sits") {
    nota::Engine eng;
    auto track = eng.tracks().addDrumRack();
    auto rack = track.devices().instrument().asRack();
    REQUIRE(rack.isValid());
    REQUIRE(rack.addChain(6) == 0);
    REQUIRE(rack.addChain(6) == 1);
    auto pad = rack.chain(1);
    pad.setVolume(0.5f);
    pad.setPan(0.0f);
    pad.setTune(0);
    const float synth = pad.instrumentParamGet(0);
    const float turned = synth < 0.5f ? 0.75f : 0.25f;
    eng.history().clear();

    // The controls of nota_engine.h: gain -2, pan -3, tune -4; the instrument's own from 0.
    const auto hold = [&](int32_t control) {
        const MixTargetSpec target{MixTargetKind::PadParam, track.id(), 1, control};
        return eng.history().beginMixGesture(&target, 1);
    };
    const int32_t gain = hold(-2), pan = hold(-3), tune = hold(-4), own = hold(0);
    REQUIRE((gain > 0 && pan > 0 && tune > 0 && own > 0));
    CHECK(hold(-9) == 0);
    pad.setVolume(0.8f);
    pad.setPan(-0.4f);
    pad.setTune(7);
    pad.instrumentParamSet(0, turned);
    eng.history().endMixGesture(gain);
    eng.history().endMixGesture(pan);
    eng.history().endMixGesture(tune);
    eng.history().endMixGesture(own);

    CHECK(eng.history().undo());
    CHECK_THAT(pad.instrumentParamGet(0), WithinAbs(synth, 1e-4));
    CHECK(pad.tune() == 7);
    CHECK(eng.history().undo());
    CHECK(pad.tune() == 0);
    CHECK_THAT(pad.pan(), WithinAbs(-0.4, 1e-5));
    CHECK(eng.history().undo());
    CHECK_THAT(pad.pan(), WithinAbs(0.0, 1e-5));
    CHECK_THAT(pad.volume(), WithinAbs(0.8, 1e-5));
    CHECK(eng.history().undo());
    CHECK_THAT(pad.volume(), WithinAbs(0.5, 1e-5));
    CHECK_FALSE(eng.history().undo());

    // The first pad goes: the step is still the second one's, and an undo brings both back.
    const int32_t again = hold(-2);
    pad.setVolume(0.9f);
    eng.history().endMixGesture(again);
    REQUIRE(rack.removeChain(0));
    CHECK_THAT(rack.chain(0).volume(), WithinAbs(0.9, 1e-5));
    CHECK(eng.history().undo());
    CHECK(eng.history().undo());
    CHECK_THAT(rack.chain(1).volume(), WithinAbs(0.5, 1e-5));
}

TEST_CASE("Full history: a gesture is one step with the graph edits made in it") {
    const int32_t steps = GENERATE(10, 200);
    CAPTURE(steps);
    nota::Engine eng;
    auto tracks = addTracks(eng, 1);
    fill(eng, steps);
    const int32_t count = eng.tracks().count();
    const MixTargetSpec target{MixTargetKind::TrackVolume, tracks[0].id(), -1, -1};
    const int32_t handle = eng.history().beginMixGesture(&target, 1);
    for (int32_t i = 0; i < 3; ++i) eng.tracks().addAudio();
    tracks[0].setVolume(0.3f);
    eng.history().endMixGesture(handle);
    REQUIRE(eng.history().undo());
    CHECK(eng.tracks().count() == count);
    CHECK_THAT(volumeOf(tracks[0]), WithinAbs(0.8f, 1e-6f));
    CHECK(undoAll(eng) == std::min(steps, kDepth - 1));
}

TEST_CASE("Full history: the limit waits for open gestures and applies when the last one ends") {
    nota::Engine eng;
    auto tracks = addTracks(eng, 2);
    fill(eng, 200);
    const int32_t count = eng.tracks().count();
    auto history = eng.history();
    const auto open = [&](size_t i) {
        const MixTargetSpec target{MixTargetKind::TrackVolume, tracks[i].id(), -1, -1};
        const int32_t handle = history.beginMixGesture(&target, 1);
        REQUIRE(handle > 0);
        return handle;
    };

    SECTION("a gesture that moves nothing leaves its graph edits as steps of their own") {
        const int32_t handle = open(0);
        for (int32_t i = 0; i < 3; ++i) eng.tracks().addAudio();
        history.endMixGesture(handle);
        CHECK(undoAll(eng) == kDepth);
        CHECK(eng.tracks().count() == count);
    }
    SECTION("a gesture whose end never comes does not let the history grow for good") {
        open(0);
        for (int32_t i = 0; i < 3 * kDepth; ++i) eng.tracks().addAudio();
        CHECK(undoAll(eng) == 2 * kDepth);
    }
    SECTION("two gestures at once") {
        const int32_t outer = open(0);
        eng.tracks().addAudio();
        const int32_t inner = open(1);
        eng.tracks().addAudio();
        tracks[1].setVolume(0.3f);
        history.endMixGesture(inner);
        eng.tracks().addAudio();
        tracks[0].setVolume(0.3f);
        history.endMixGesture(outer);
        REQUIRE(history.undo());
        CHECK(eng.tracks().count() == count);
        for (auto& t : tracks) CHECK_THAT(volumeOf(t), WithinAbs(0.8f, 1e-6f));
        CHECK(undoAll(eng) == kDepth - 1);
    }
    SECTION("a group inside a gesture") {
        const int32_t handle = open(0);
        history.beginGroup();
        gesture(eng, tracks[1], 0.3f);
        eng.tracks().addAudio();
        history.endGroup();
        eng.tracks().addAudio();
        tracks[0].setVolume(0.3f);
        history.endMixGesture(handle);
        REQUIRE(history.undo());
        CHECK(eng.tracks().count() == count);
        for (auto& t : tracks) CHECK_THAT(volumeOf(t), WithinAbs(0.8f, 1e-6f));
        CHECK(undoAll(eng) == kDepth - 1);
    }
}

// The same with room in the history and without: a take's own steps start where it started.
TEST_CASE("Full history: a retried take leaves no step behind") {
    const int32_t steps = GENERATE(10, 200);
    CAPTURE(steps);
    nota::Engine eng;
    auto mixed = addTracks(eng, 2);
    auto track = eng.tracks().addInstrument("volt");
    track.setArmed(true);
    render(eng, 0.1);
    fill(eng, steps);
    const float master = eng.mixer().masterVolume();

    eng.recorder().setRecording(true);
    REQUIRE(eng.recorder().isRecording());
    render(eng, 1.0);
    eng.history().beginGroup();
    gesture(eng, mixed[0], 0.3f);
    gesture(eng, mixed[1], 0.3f);
    eng.history().endGroup();
    gesture(eng, mixed[0], 0.2f);
    REQUIRE(eng.recorder().retryTake() > 0);
    render(eng, 1.0);
    eng.recorder().setRecording(false);
    eng.recorder().poll();

    REQUIRE(eng.history().undo()); // the take that was kept
    CHECK_THAT(volumeOf(mixed[0]), WithinAbs(0.2f, 1e-6f));
    REQUIRE(eng.history().undo());
    CHECK_THAT(volumeOf(mixed[0]), WithinAbs(0.3f, 1e-6f));
    REQUIRE(eng.history().undo());
    CHECK_THAT(volumeOf(mixed[0]), WithinAbs(0.8f, 1e-6f));
    CHECK_THAT(eng.mixer().masterVolume(), WithinAbs(master, 1e-6f));
    REQUIRE(eng.history().undo()); // straight on to the edit before the take
    CHECK(std::abs(eng.mixer().masterVolume() - master) > 0.05f);
}

TEST_CASE("Full history: a recorded Session performance is one step with the edits made in it") {
    const int32_t steps = GENERATE(10, 200);
    CAPTURE(steps);
    nota::Engine eng;
    auto mixed = addTracks(eng, 1);
    auto track = eng.tracks().addInstrument("volt");
    const int32_t scene = eng.session().addScene();
    auto slot = eng.session().slot(track.id(), scene);
    REQUIRE(slot.addMidiClip(4.0));
    eng.session().setLaunchQuant(0.0);
    fill(eng, steps);
    const float master = eng.mixer().masterVolume();

    eng.transport().play();
    slot.launch();
    render(eng, 0.5);
    eng.recorder().setRecording(true);
    REQUIRE(eng.recorder().isRecording());
    render(eng, 2.0);
    gesture(eng, mixed[0], 0.3f);
    gesture(eng, mixed[0], 0.2f);
    render(eng, 1.0);
    eng.recorder().setRecording(false);
    eng.recorder().poll();
    REQUIRE(track.info()->clipCount > 0);

    REQUIRE(eng.history().undo());
    CHECK(track.info()->clipCount == 0);
    CHECK_THAT(volumeOf(mixed[0]), WithinAbs(0.8f, 1e-6f));
    REQUIRE(eng.history().undo());
    CHECK(std::abs(eng.mixer().masterVolume() - master) > 0.05f);
}
