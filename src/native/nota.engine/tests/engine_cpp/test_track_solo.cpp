// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Solo safe, and whether what M and S show is what is heard (#370, specs/156).

#include "nota/engine/NotaEngine.h"

#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <random>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

using Mix = nota::engine::TrackMixInfo;

constexpr int32_t kFrames = 1024;

nota::Engine::Track constantTrack(nota::Engine& eng) {
    auto track = eng.tracks().addAudio();
    const std::vector<float> audio(48000 * 2, 0.1f);
    REQUIRE(track.pasteAudioFrames(audio.data(), 48000, 0.0, "DC") == 0);
    return track;
}

float playedLevel(nota::Engine& eng) {
    eng.transport().stop();
    eng.transport().seekBeats(0.0);
    eng.transport().play();
    std::vector<float> out(static_cast<size_t>(kFrames) * 2, 0.0f);
    eng.diagnostics().renderOffline(out.data(), kFrames, 48000.0);
    eng.transport().stop();
    return out[out.size() - 2];
}

uint32_t flagsOf(nota::Engine& eng, int32_t id) {
    std::array<Mix, 32> mix{};
    const int32_t n = eng.tracks().readMix(mix.data(), static_cast<int32_t>(mix.size()));
    for (int32_t i = 0; i < n; ++i)
        if (mix[static_cast<size_t>(i)].trackId == id) return mix[static_cast<size_t>(i)].flags;
    FAIL("no such track");
    return 0;
}

bool differs(float a, float b) {
    return std::abs(a - b) > 1e-4f;
}

// Every combination it is given: a track's clips count as heard when switching its clip off
// changes the mix, and a track as silenced by solo when muting it changes nothing.
void checkAgainstTheMix(
    nota::Engine& eng, std::vector<nota::Engine::Track>& leaves, std::vector<nota::Engine::Track>& all, uint32_t seed) {
    std::mt19937 random(seed);
    for (int round = 0; round < 60; ++round) {
        for (auto& t : all) {
            t.setMute(random() % 5 == 0);
            t.setSolo(random() % 4 == 0);
            t.setSoloSafe(random() % 4 == 0);
        }
        const float level = playedLevel(eng);
        for (size_t i = 0; i < leaves.size(); ++i) {
            INFO("round " << round << ", track " << i);
            const uint32_t flags = flagsOf(eng, leaves[i].id());
            auto clip = leaves[i].clip(0);
            REQUIRE(clip.setActive(false));
            CHECK(((flags & Mix::kClipsUnheard) == 0) == differs(level, playedLevel(eng)));
            REQUIRE(clip.setActive(true));
        }
        // Solo's part alone: with no mutes, muting a track is heard unless a solo silences it.
        for (auto& t : all) t.setMute(false);
        const float unmuted = playedLevel(eng);
        for (size_t i = 0; i < all.size(); ++i) {
            INFO("round " << round << ", strip " << i);
            const bool silenced = (flagsOf(eng, all[i].id()) & Mix::kSoloSilenced) != 0;
            all[i].setMute(true);
            CHECK(silenced == !differs(unmuted, playedLevel(eng)));
            all[i].setMute(false);
        }
    }
}

} // namespace

TEST_CASE("What M and S show is what the mix lets through, over groups", "[solo][mute]") {
    nota::Engine eng;
    auto a = constantTrack(eng), b = constantTrack(eng), c = constantTrack(eng), d = constantTrack(eng);
    auto inner = eng.tracks().addGroup(), outer = eng.tracks().addGroup();
    REQUIRE(a.setGroup(inner.id()));
    REQUIRE(b.setGroup(inner.id()));
    REQUIRE(inner.setGroup(outer.id()));
    REQUIRE(c.setGroup(outer.id()));
    std::vector leaves{a, b, c, d};
    std::vector all{a, b, c, d, inner, outer};
    checkAgainstTheMix(eng, leaves, all, 370);
}

TEST_CASE("What M and S show is what the mix lets through, over tracks routed into tracks", "[solo][mute]") {
    nota::Engine eng;
    auto a = constantTrack(eng), b = constantTrack(eng), bus = constantTrack(eng), d = constantTrack(eng);
    auto group = eng.tracks().addGroup();
    REQUIRE(d.setGroup(group.id()));
    REQUIRE(eng.midiRouting().setMainOutput(a.id(), bus.id()) == nota::engine::MainOutputResult::Ok);
    REQUIRE(eng.midiRouting().setMainOutput(b.id(), a.id()) == nota::engine::MainOutputResult::Ok);
    std::vector leaves{a, b, bus, d};
    std::vector all{a, b, bus, d, group};
    checkAgainstTheMix(eng, leaves, all, 156);

    for (auto& t : all) {
        t.setSolo(false);
        t.setSoloSafe(false);
    }
    // Into a muted track: not heard, unless a send carries it out past that track.
    auto echo = eng.tracks().addReturn();
    bus.setMute(true);
    CHECK(flagsOf(eng, a.id()) == Mix::kClipsUnheard);
    a.setSend(0, 1.0f);
    CHECK(flagsOf(eng, a.id()) == 0);
    echo.setMute(true);
    CHECK(flagsOf(eng, a.id()) == Mix::kClipsUnheard);
    bus.setMute(false);
    b.setSolo(true);
    // The bus carries the soloed track, so only its own clips are unheard.
    CHECK(flagsOf(eng, bus.id()) == Mix::kClipsUnheard);
    CHECK(flagsOf(eng, d.id()) == (Mix::kClipsUnheard | Mix::kSoloSilenced));
}

TEST_CASE("Solo safe keeps a track in the mix and silences nothing", "[solo]") {
    nota::Engine eng;
    auto a = constantTrack(eng), b = constantTrack(eng), c = constantTrack(eng);
    const float all = playedLevel(eng);
    REQUIRE(b.setSoloSafe(true));
    CHECK_FALSE(differs(all, playedLevel(eng)));
    a.setSolo(true);
    CHECK_FALSE(differs(all * 2 / 3, playedLevel(eng)));
    CHECK(flagsOf(eng, b.id()) == Mix::kSoloSafe);
    CHECK(flagsOf(eng, c.id()) == (Mix::kSoloSilenced | Mix::kClipsUnheard));

    // Mute wins over solo safe.
    b.setMute(true);
    CHECK_FALSE(differs(all / 3, playedLevel(eng)));
    b.setMute(false);

    // A track that is off neither solos nor carries a mark.
    REQUIRE(a.setActive(false));
    CHECK(flagsOf(eng, a.id()) == Mix::kSoloed);
    CHECK(flagsOf(eng, c.id()) == 0);
    REQUIRE(a.setActive(true));

    const int32_t copy = eng.tracks().duplicate(b.id());
    REQUIRE(copy > 0);
    CHECK(eng.tracks().byId(copy).soloSafe());
    // An edit makes a new version of the track; solo safe stays on it.
    REQUIRE(b.clip(0).setActive(false));
    CHECK(b.soloSafe());
    CHECK_FALSE(eng.tracks().addReturn().setSoloSafe(true));
}

TEST_CASE("Undo and redo leave solo safe as the user set it", "[solo]") {
    nota::Engine eng;
    auto a = constantTrack(eng), b = constantTrack(eng);
    REQUIRE(a.clip(0).setActive(false));
    REQUIRE(a.setSoloSafe(true));
    REQUIRE(eng.history().undo());
    CHECK(a.soloSafe());
    CHECK_FALSE(b.soloSafe());
    REQUIRE(a.setSoloSafe(false));
    REQUIRE(eng.history().redo());
    CHECK_FALSE(a.soloSafe());

    // Past a change of the returns too, where send levels stay with their own snapshot.
    eng.history().beginGroup();
    REQUIRE(a.clip(0).setActive(true));
    eng.tracks().addReturn();
    eng.history().endGroup();
    REQUIRE(a.setSoloSafe(true));
    REQUIRE(eng.history().undo());
    CHECK(a.soloSafe());
}

TEST_CASE("Clips with no way to the mix are unheard, and a negative send is a way", "[solo][mute]") {
    nota::Engine eng;
    auto a = constantTrack(eng), bus = constantTrack(eng);
    eng.tracks().addReturn();
    REQUIRE(eng.midiRouting().setMainOutput(a.id(), bus.id()) == nota::engine::MainOutputResult::Ok);
    bus.setMute(true);
    a.setSend(0, -0.5f);
    CHECK(differs(playedLevel(eng), 0.0f));
    CHECK(flagsOf(eng, a.id()) == 0);
    a.setSend(0, 0.0f);
    bus.setMute(false);
    CHECK(flagsOf(eng, a.id()) == 0);

    constexpr int32_t kNoOutput = -1;
    REQUIRE(eng.midiRouting().setMainOutput(bus.id(), kNoOutput) == nota::engine::MainOutputResult::Ok);
    CHECK_FALSE(differs(playedLevel(eng), 0.0f));
    CHECK(flagsOf(eng, bus.id()) == Mix::kClipsUnheard);
    CHECK(flagsOf(eng, a.id()) == Mix::kClipsUnheard);
}

TEST_CASE("Clips played on an external synth are heard whatever the audio output", "[solo][mute]") {
    nota::Engine eng;
    auto other = constantTrack(eng);
    const int32_t synth = eng.midiRouting().addExternalMidiTrack();
    constexpr int32_t kNoOutput = -1;
    REQUIRE(eng.midiRouting().setMainOutput(synth, kNoOutput) == nota::engine::MainOutputResult::Ok);
    CHECK(flagsOf(eng, synth) == Mix::kClipsUnheard); // no MIDI output picked yet
    REQUIRE(eng.midiRouting().setExternalMidi(synth, "test:synth", 1, "Synth", ""));
    CHECK(flagsOf(eng, synth) == 0);

    // Mute and solo do stop the notes.
    eng.tracks().byId(synth).setMute(true);
    CHECK(flagsOf(eng, synth) == (Mix::kMuted | Mix::kClipsUnheard));
    eng.tracks().byId(synth).setMute(false);
    other.setSolo(true);
    CHECK(flagsOf(eng, synth) == (Mix::kSoloSilenced | Mix::kClipsUnheard));
}
