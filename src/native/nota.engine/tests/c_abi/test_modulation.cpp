// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Modulation foundation and cycle modulators through the C ABI (specs/170).

#include "nota/nota_engine.h"

#include <nota/math/Constants.h>

#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <functional>
#include <memory>
#include <vector>

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

namespace {

using Catch::Matchers::WithinAbs;

constexpr double kRate = 48000.0;
constexpr int32_t kStep = 64; // one control step
enum Kind : int32_t { Lfo = 0, Adsr = 3, Macro = 4, Math = 5, Random = 7, Steps = 8 };
enum Field : int32_t {
    Wave = 0,
    Sync = 1,
    Hz = 2,
    Beats = 3,
    Amount = 4,
    Phase = 5,
    Retrigger = 23,
    Min = 24,
    Max = 25,
    SlideAfter = 26,
    SlideBefore = 28,
    StepMode = 31,
    Warp0 = 40
};

struct Rig {
    std::unique_ptr<NotaEngine, decltype(&nota_engine_destroy)> owner{nota_engine_create(), nota_engine_destroy};
    NotaEngine* e = owner.get();
    int32_t track = nota_engine_add_volt_synth_track(e);
    int32_t device = nota_track_add_builtin_device(e, track, 3); // Delay
    std::array<float, 2 * kStep> out{};

    int32_t add(int32_t kind) const { return nota_track_add_modulator(e, track, kind); }
    void set(int32_t mod, int32_t field, float v) const { nota_track_modulator_set(e, track, mod, field, v); }
    float value(int32_t mod) const { return nota_track_modulator_value(e, track, mod); }
    float live(int32_t mod, int32_t field) const { return nota_track_modulator_live(e, track, mod, field); }
    int32_t macro(float v) const {
        const int32_t m = add(Macro);
        set(m, Amount, v);
        return m;
    }
    NotaCvRoute route(int32_t mod, int32_t kind, int32_t dev, int32_t param, float depth, int32_t mode = 0) const {
        NotaCvRoute r{};
        r.source_mod = mod;
        r.source_chain = r.target_chain = -1;
        r.target_kind = kind;
        r.target_track = track;
        r.target_device = dev;
        r.target_param = param;
        r.depth = depth;
        r.mode = mode;
        return r;
    }
    // The cable's index, or a negative refusal.
    int32_t cable(int32_t mod, int32_t kind, int32_t dev, int32_t param, float depth, int32_t mode = 0) const {
        const auto r = route(mod, kind, dev, param, depth, mode);
        return nota_routing_set_cv(e, track, 0, &r);
    }
    NotaCvRouteInfo info(int32_t index) const {
        NotaCvRouteInfo i{};
        REQUIRE(nota_routing_cv_info(e, track, index, &i) == 1);
        return i;
    }
    int32_t cables() const { return nota_track_cv_link_count(e, track); }
    NotaCvTargetState target(int32_t kind, int32_t dev, int32_t param) const {
        const auto r = route(0, kind, dev, param, 0.0f);
        NotaCvTargetState s{};
        nota_routing_cv_target(e, track, &r, &s);
        return s;
    }
    void play() const {
        nota_transport_seek(e, 0.0);
        nota_transport_play(e);
    }
    void step() { REQUIRE(nota_engine_render_offline_at(e, out.data(), kStep, kRate) == NOTA_OK); }
    std::vector<float> record(int32_t steps, const std::function<float()>& read) {
        std::vector<float> values;
        play();
        for (int32_t i = 0; i < steps; ++i) {
            step();
            values.push_back(read());
        }
        nota_transport_stop(e);
        return values;
    }
    std::vector<float> record(int32_t mod, int32_t steps) {
        return record(steps, [&] { return value(mod); });
    }
};

float largestStep(const std::vector<float>& v) {
    float most = 0.0f;
    for (size_t i = 1; i < v.size(); ++i) most = std::max(most, std::fabs(v[i] - v[i - 1]));
    return most;
}

} // namespace

TEST_CASE("Modulation: sources on one target add up in any order", "[modulation]") {
    for (const int32_t count : {2, 4, 8}) {
        std::array<double, 2> result{};
        for (size_t order = 0; order < result.size(); ++order) {
            Rig rig;
            REQUIRE(nota_device_set_param(rig.e, rig.track, rig.device, 1, 0.5f) == NOTA_OK);
            double expected = 0.0;
            for (int32_t n = 0; n < count; ++n) {
                const int32_t i = order ? count - 1 - n : n;
                const float value = 0.1f + 0.1f * static_cast<float>(i), depth = i % 2 ? -0.11f : 0.13f;
                REQUIRE(rig.cable(rig.macro(value), 0, rig.device, 1, depth) >= 0);
                expected += static_cast<double>(value) * depth;
            }
            const float base = rig.target(0, rig.device, 1).base;
            rig.play();
            rig.step();
            result[order] = rig.target(0, rig.device, 1).live;
            CHECK_THAT(result[order], WithinAbs(base + expected, 1e-4));
            CHECK(rig.target(0, rig.device, 1).sources == count);
        }
        CHECK(result[0] == result[1]);
    }
}

TEST_CASE("Modulation: a modulator's field takes cables and a chain settles at once", "[modulation]") {
    Rig rig;
    const int32_t a = rig.macro(0.5f), b = rig.macro(0.2f), c = rig.macro(0.1f);
    REQUIRE(rig.cable(a, 3, b, Amount, 0.6f) >= 0); // b: 0.2 + 0.3
    REQUIRE(rig.cable(b, 3, c, Amount, 0.4f) >= 0); // c: 0.1 + 0.2
    rig.play();
    rig.step();
    CHECK_THAT(rig.live(b, Amount), WithinAbs(0.5, 1e-5));
    CHECK_THAT(rig.value(c), WithinAbs(0.3, 1e-5));
    CHECK_THAT(nota_track_modulator_get(rig.e, rig.track, b, Amount), WithinAbs(0.2, 1e-6)); // its own stays

    SECTION("fields that are choices refuse a cable") {
        const int32_t lfo = rig.add(Lfo);
        for (const int32_t field : {0, 1, 19, 20, 23, 30, 31, 34, int32_t{Warp0}})
            CHECK(rig.cable(a, 3, lfo, field, 0.5f) < 0);
        for (const int32_t field : {2, 4, 5, 24, 25, 33}) CHECK(rig.cable(a, 3, lfo, field, 0.5f) >= 0);
    }
    SECTION("removing a modulator takes the cables into it, and undo brings them back") {
        REQUIRE(rig.cables() == 2);
        REQUIRE(nota_track_remove_modulator(rig.e, rig.track, c) == NOTA_OK);
        CHECK(rig.cables() == 1);
        REQUIRE(nota_engine_undo(rig.e) == NOTA_OK);
        CHECK(rig.cables() == 2);
    }
    SECTION("with the cables gone the field is its own again") {
        const auto r = rig.route(0, 3, b, Amount, 0.0f);
        CHECK(nota_routing_clear_cv_target(rig.e, rig.track, &r) == 1);
        rig.step();
        CHECK_THAT(rig.live(b, Amount), WithinAbs(0.2, 1e-6));
    }
}

TEST_CASE("Modulation: a cable's depth can be modulated", "[modulation]") {
    Rig rig;
    const int32_t source = rig.macro(1.0f), hand = rig.macro(0.5f);
    const int32_t main = rig.cable(source, 0, rig.device, 1, 0.1f);
    const int32_t number = rig.info(main).number;
    REQUIRE(number > 0);
    REQUIRE(rig.cable(hand, 4, number, 0, 0.2f) >= 0); // 0.1 + 0.2 * 0.5 * (1 - -1)
    rig.play();
    rig.step();
    NotaCvLive live{};
    REQUIRE(nota_routing_cv_live(rig.e, rig.track, rig.info(main).identity, &live) == 1);
    CHECK_THAT(live.depth, WithinAbs(0.3, 1e-5));
    CHECK_THAT(live.source, WithinAbs(1.0, 1e-6));
    CHECK(live.low == 0.0f);
    CHECK(live.high == 1.0f);
    CHECK_THAT(rig.target(0, rig.device, 1).live - rig.target(0, rig.device, 1).base, WithinAbs(0.3, 1e-4));

    SECTION("never by the cable itself") {
        const auto r = rig.route(source, 4, number, 0, 0.5f);
        CHECK(nota_routing_set_cv(rig.e, rig.track, rig.info(main).identity, &r) < 0);
    }
    SECTION("a deleted cable takes those into it, one step") {
        REQUIRE(nota_routing_remove_cv(rig.e, rig.track, rig.info(main).identity) == 1);
        CHECK(rig.cables() == 0);
        REQUIRE(nota_engine_undo(rig.e) == NOTA_OK);
        CHECK(rig.cables() == 2);
        CHECK(rig.info(0).number == number);
    }
}

TEST_CASE("Modulation: a loop stays in range and repeats", "[modulation]") {
    Rig rig;
    const int32_t a = rig.add(Lfo), b = rig.add(Lfo);
    rig.set(a, Hz, 3.0f);
    rig.set(b, Hz, 7.0f);
    REQUIRE(rig.cable(a, 3, b, Hz, 0.8f) >= 0);
    REQUIRE(rig.cable(b, 3, a, Hz, -0.9f) >= 0);
    REQUIRE(rig.cable(a, 3, a, Phase, 1.0f) >= 0); // the shortest loop
    REQUIRE(rig.cable(b, 0, rig.device, 1, 1.0f) >= 0);
    const auto first = rig.record(3000, [&] { return rig.target(0, rig.device, 1).live + rig.value(a); });
    const auto second = rig.record(3000, [&] { return rig.target(0, rig.device, 1).live + rig.value(a); });
    CHECK(first == second);
    CHECK(std::all_of(first.begin(), first.end(), [](float v) { return std::isfinite(v) && v >= -1.0f && v <= 2.0f; }));
    CHECK(largestStep(first) > 0.0f);
}

TEST_CASE("Modulation: an LFO on Song plays as it did before it had a cycle", "[modulation]") {
    for (const bool sync : {false, true})
        for (int32_t wave = 0; wave < 4; ++wave) {
            Rig rig;
            const int32_t lfo = rig.add(Lfo);
            rig.set(lfo, Wave, static_cast<float>(wave));
            rig.set(lfo, Sync, sync ? 1.0f : 0.0f);
            rig.set(lfo, Hz, 2.7f);
            rig.set(lfo, Beats, 0.75f);
            rig.set(lfo, Phase, 0.3f);
            rig.set(lfo, Amount, 0.6f);
            REQUIRE(rig.cable(lfo, 0, rig.device, 1, 0.1f) >= 0);
            const auto got = rig.record(lfo, 1500);
            const double beatsPerSecond = nota_transport_bpm(rig.e) / 60.0;
            double worst = 0.0;
            for (size_t i = 0; i < got.size(); ++i) {
                const double time = static_cast<double>(i * kStep) / kRate;
                double p =
                    (sync ? time * beatsPerSecond / static_cast<double>(0.75f) : time * static_cast<double>(2.7f)) +
                    static_cast<double>(0.3f);
                p -= std::floor(p);
                if (wave >= 2 && (p < 1e-6 || p > 1 - 1e-6 || std::fabs(p - 0.5) < 1e-6)) continue;
                const double w = wave == 0   ? std::sin(p * nota::math::tau<double>)
                                 : wave == 1 ? 1.0 - 4.0 * std::fabs(p - 0.5)
                                 : wave == 2 ? 2.0 * p - 1.0
                                 : p < 0.5   ? 1.0
                                             : -1.0;
                worst = std::max(worst, std::fabs(w * 0.6 - static_cast<double>(got[i])));
            }
            CHECK(worst < 1e-5);
        }
}

TEST_CASE("Modulation: changing the rate never makes the output jump", "[modulation]") {
    for (const float mode : {0.0f, 1.0f, 3.0f}) {
        Rig rig;
        const int32_t lfo = rig.add(Lfo);
        rig.set(lfo, Retrigger, mode);
        rig.set(lfo, Hz, 1.0f);
        rig.play();
        std::vector<float> values;
        for (int32_t i = 0; i < 3000; ++i) {
            if (i % 250 == 200) rig.set(lfo, Hz, i % 500 == 200 ? 4.0f : 0.5f);
            if (i == 1700) rig.set(lfo, Sync, 1.0f);
            rig.step();
            values.push_back(rig.value(lfo));
        }
        // A sine at 4 Hz moves at most 2 pi 4 * 64 / 48000 a step.
        CHECK(largestStep(values) < 0.04f);
    }
}

TEST_CASE("Modulation: a note starts the cycle again", "[modulation]") {
    constexpr int32_t note = 400, after = 100;
    for (const int32_t mode : {0, 1, 2}) {
        Rig rig;
        const int32_t lfo = rig.add(Lfo);
        rig.set(lfo, Sync, 0.0f);
        rig.set(lfo, Hz, 1.0f);
        rig.set(lfo, Retrigger, static_cast<float>(mode));
        const auto run = [&](bool played) {
            int32_t at = 0;
            auto values = rig.record(note + after, [&] {
                if (++at == note && played) nota_track_note_on(rig.e, rig.track, 60, 0.8f);
                return rig.value(lfo);
            });
            nota_track_note_off(rig.e, rig.track, 60);
            return values;
        };
        const auto free = run(false);
        const auto played = run(true);
        CHECK(std::equal(free.begin(), free.begin() + note, played.begin()));
        if (mode == 0) CHECK(free == played);
        if (mode == 1) CHECK_THAT(played.back(), WithinAbs(free[after - 1], 0.02));
        if (mode == 2) {
            CHECK(std::fabs(played.back() - free[after - 1]) > 0.02f);
            CHECK(played == run(true));
        }
    }
}

TEST_CASE("Modulation: Random repeats, holds its values and glides", "[modulation]") {
    Rig rig;
    const int32_t random = rig.add(Random);
    rig.set(random, Sync, 0.0f);
    rig.set(random, Hz, 10.0f); // 75 control steps each
    const auto held = rig.record(random, 1500);
    CHECK(held == rig.record(random, 1500));
    int32_t changes = 0;
    for (size_t i = 1; i < held.size(); ++i) changes += held[i] != held[i - 1];
    CHECK(changes == 19);

    rig.set(random, SlideAfter, 0.25f);
    rig.set(random, SlideBefore, 0.15f);
    const auto slid = rig.record(random, 1500);
    CHECK(largestStep(slid) < 2.0f / 75.0f / 0.4f + 1e-3f);
    CHECK_THAT(slid[75 * 3 + 40], WithinAbs(held[75 * 3 + 40], 1e-6)); // the middle of a step keeps its value
    rig.set(random, SlideAfter, 1.0f);
    rig.set(random, SlideBefore, 1.0f);
    CHECK(largestStep(rig.record(random, 1500)) < 2.0f / 75.0f + 1e-3f);

    rig.set(random, Min, 0.25f);
    rig.set(random, Max, 0.5f);
    for (const float v : rig.record(random, 300)) {
        CHECK(v >= 0.25f - 1e-6f);
        CHECK(v <= 0.5f + 1e-6f);
    }
}

TEST_CASE("Modulation: Steps holds, gates and triggers", "[modulation]") {
    Rig rig;
    const int32_t steps = rig.add(Steps);
    rig.set(steps, Sync, 0.0f);
    rig.set(steps, Hz, 10.0f);
    NotaModulatorShape shape{};
    REQUIRE(nota_track_modulator_shape(rig.e, rig.track, steps, &shape) == 1);
    for (size_t i = 0; i < 16; ++i) shape.steps[i] = 0.25f + static_cast<float>(i) / 32.0f;
    REQUIRE(nota_track_modulator_set_shape(rig.e, rig.track, steps, &shape, nullptr) == 1);
    const auto hold = rig.record(steps, 75 * 17);
    for (size_t i = 0; i < 17; ++i) CHECK_THAT(hold[i * 75 + 30], WithinAbs(shape.steps[i % 16], 1e-5));
    rig.set(steps, StepMode, 1.0f); // half open
    const auto gate = rig.record(steps, 75 * 2);
    CHECK(gate[30] > 0.0f);
    CHECK(gate[45] == 0.0f);
    rig.set(steps, StepMode, 2.0f);
    const auto trigger = rig.record(steps, 75);
    CHECK(trigger[2] > 0.0f);
    CHECK(trigger[5] == 0.0f);
}

TEST_CASE("Modulation: warps apply in order and keep their cables", "[modulation]") {
    Rig rig;
    const int32_t lfo = rig.add(Lfo), hand = rig.macro(0.5f);
    const auto preview = [&](int32_t warps) {
        std::vector<float> v(256);
        REQUIRE(nota_track_modulator_preview(rig.e, rig.track, lfo, warps, v.data(), 256) == 256);
        return v;
    };
    const auto plain = preview(-1);
    NotaModulatorShape shape{};
    REQUIRE(nota_track_modulator_shape(rig.e, rig.track, lfo, &shape) == 1);
    shape.warp_count = NOTA_MOD_WARPS;
    for (int32_t i = 0; i < NOTA_MOD_WARPS; ++i) shape.warps[i] = i % 7;
    REQUIRE(nota_track_modulator_set_shape(rig.e, rig.track, lfo, &shape, nullptr) == 1);
    const auto idle = preview(-1);
    for (size_t i = 1; i < idle.size(); ++i) CHECK_THAT(idle[i], WithinAbs(plain[i], 1e-3)); // at 0 none does anything

    for (int32_t i = 0; i < NOTA_MOD_WARPS; ++i) rig.set(lfo, Warp0 + i, 0.5f);
    const auto all = preview(-1);
    CHECK(all != plain);
    CHECK(std::all_of(all.begin(), all.end(), [](float v) { return std::isfinite(v) && std::fabs(v) <= 1.0001f; }));
    CHECK(preview(0) == plain);

    // Swap the first two and drop the third: a cable into the second follows it, one into the third goes.
    REQUIRE(rig.cable(hand, 3, lfo, Warp0 + 1, 0.2f) >= 0);
    REQUIRE(rig.cable(hand, 3, lfo, Warp0 + 2, 0.2f) >= 0);
    REQUIRE(nota_track_modulator_shape(rig.e, rig.track, lfo, &shape) == 1);
    std::swap(shape.warps[0], shape.warps[1]);
    shape.warp_count = 2;
    const std::array<int32_t, 2> from{1, 0};
    REQUIRE(nota_track_modulator_set_shape(rig.e, rig.track, lfo, &shape, from.data()) == 1);
    REQUIRE(rig.cables() == 1);
    CHECK(rig.info(0).route.target_param == Warp0);
    REQUIRE(nota_engine_undo(rig.e) == NOTA_OK);
    CHECK(rig.cables() == 2);
    CHECK(preview(-1) == all);
}

TEST_CASE("Modulation: an LFO plays a wavetable", "[modulation]") {
    Rig rig;
    const int32_t lfo = rig.add(Lfo);
    REQUIRE(nota_track_modulator_set_table(rig.e, rig.track, lfo, nullptr, 1, nullptr) == 1);
    rig.set(lfo, Wave, 6.0f);
    NotaAuroraTableInfo info{};
    CHECK(nota_track_modulator_table_info(rig.e, rig.track, lfo, &info) == 1);
    CHECK(info.frames == 16);
    std::vector<float> first(128), last(128);
    nota_track_modulator_preview(rig.e, rig.track, lfo, -1, first.data(), 128);
    rig.set(lfo, 33, 1.0f);
    nota_track_modulator_preview(rig.e, rig.track, lfo, -1, last.data(), 128);
    CHECK(first != last);
    CHECK(nota_track_modulator_set_table(rig.e, rig.track, lfo, nullptr, 9, nullptr) == 0);
}

TEST_CASE("Modulation: replacing a modulator keeps its cables", "[modulation]") {
    Rig rig;
    const int32_t lfo = rig.add(Lfo), hand = rig.macro(0.5f);
    rig.set(lfo, Sync, 1.0f);
    rig.set(lfo, Beats, 2.0f);
    rig.set(lfo, Min, -0.5f);
    for (int32_t p = 0; p < 5; ++p) {
        REQUIRE(rig.cable(lfo, 0, rig.device, p, 0.3f) >= 0);
        REQUIRE(rig.cable(lfo, 3, hand, Amount, 0.3f) >= 0);
        REQUIRE(rig.cable(hand, 3, lfo, std::array{2, 4, 5, 24, 25}[static_cast<size_t>(p)], 0.1f) >= 0);
    }
    const int32_t before = rig.cables();
    REQUIRE(nota_track_replace_modulator(rig.e, rig.track, lfo, Steps) == 0);
    CHECK(rig.cables() == before);
    CHECK(nota_track_modulator_kind(rig.e, rig.track, lfo) == Steps);
    CHECK(nota_track_modulator_get(rig.e, rig.track, lfo, Beats) == 2.0f);
    CHECK(nota_track_modulator_get(rig.e, rig.track, lfo, Min) == -0.5f);
    CHECK(nota_track_replace_modulator(rig.e, rig.track, lfo, Macro) == 4); // Macro only has its value
    REQUIRE(nota_engine_undo(rig.e) == NOTA_OK);
    REQUIRE(nota_engine_undo(rig.e) == NOTA_OK);
    CHECK(nota_track_modulator_kind(rig.e, rig.track, lfo) == Lfo);
    CHECK(rig.cables() == before);
    CHECK(nota_track_replace_modulator(rig.e, rig.track, lfo, Math) == -1);
}

TEST_CASE("Modulation: a curve shapes what a cable passes on", "[modulation]") {
    Rig rig;
    const int32_t hand = rig.macro(0.5f);
    const uint64_t id = rig.info(rig.cable(hand, 0, rig.device, 1, 0.4f)).identity;
    const auto change = [&] {
        rig.play();
        rig.step();
        const auto s = rig.target(0, rig.device, 1);
        return s.live - s.base;
    };
    REQUIRE(nota_device_set_param(rig.e, rig.track, rig.device, 1, 0.1f) == NOTA_OK);
    const float linear = change();
    const std::array<float, 4> expected{1.0f, 0.25f, 1.75f, 1.0f};
    for (int32_t kind = 0; kind < 4; ++kind) {
        const NotaCvCurve curve{.kind = kind};
        REQUIRE(nota_routing_set_cv_curve(rig.e, rig.track, id, &curve) == 1);
        CHECK_THAT(change(), WithinAbs(linear * expected[static_cast<size_t>(kind)], 1e-4));
    }
    NotaCvCurve drawn{.kind = 4, .point_count = 3, .x = {0, 0.5f, 1}, .y = {0, 1, 0}};
    REQUIRE(nota_routing_set_cv_curve(rig.e, rig.track, id, &drawn) == 1);
    CHECK_THAT(change(), WithinAbs(linear * 2.0f, 1e-4));
    REQUIRE(nota_engine_undo(rig.e) == NOTA_OK);
    REQUIRE(nota_routing_cv_curve(rig.e, rig.track, id, &drawn) == 1);
    CHECK(drawn.kind == 3);
}

TEST_CASE("Modulation: a duplicated track has modulation of its own", "[modulation]") {
    Rig rig;
    const int32_t lfo = rig.add(Lfo), hand = rig.macro(0.5f);
    const int32_t main = rig.cable(lfo, 0, rig.device, 1, 0.2f);
    REQUIRE(rig.cable(hand, 4, rig.info(main).number, 0, 0.5f) >= 0);
    const int32_t copy = nota_engine_duplicate_track(rig.e, rig.track);
    REQUIRE(copy > 0);
    CHECK(nota_track_modulator_count(rig.e, copy) == 2);
    CHECK(nota_track_cv_link_count(rig.e, copy) == 2);
    CHECK(nota_routing_cv_id(rig.e, copy, 0) != nota_routing_cv_id(rig.e, rig.track, 0));
    NotaCvRoute r = rig.route(0, 0, rig.device, 1, 0.0f);
    r.target_track = copy;
    NotaCvTargetState state{};
    REQUIRE(nota_routing_cv_target(rig.e, copy, &r, &state) == 1);
    CHECK(state.sources == 1);
}
