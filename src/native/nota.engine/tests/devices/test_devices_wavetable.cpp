// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Aurora (kind 5) mono voice mode (#1386): mono plays one voice, a note struck over a
// key that is still held is legato (no new attack), and a note struck with no key down — a
// repeated note whose previous note's key-up already arrived — attacks afresh even while the
// voice is still releasing. The growl report: a Sub Bass line where each note's key-up landed
// just before the next note-on kept inheriting the half-decayed envelope, so every note after
// the first came out soft and ragged.

#include "fixtures/BuiltinDevices.h"

#include <nota/devices/DeviceIds.h>
#include <nota/dsp/DeviceRegistry.h>
#include <nota/dsp/Instrument.h>

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

using nota::dsp::DeviceRegistry;
using nota::dsp::Instrument;

constexpr int kWavetable = 5;
constexpr int kBlock = 512;

struct Params {
    Instrument& inst;
    explicit Params(Instrument& i) : inst(i) {}
    int of(const char* id) const {
        for (int32_t k = 0; k < inst.pluginParamCount(); ++k)
            if (inst.pluginParamId(k) == id) return k;
        return -1;
    }
    void set(const char* id, float v) {
        const int k = of(id);
        REQUIRE(k >= 0);
        inst.pluginParamSet(k, v);
    }
};

double segRms(const std::vector<float>& buf, size_t from, size_t to) {
    double s = 0.0;
    for (size_t i = from * 2; i < to * 2 && i < buf.size(); ++i) s += static_cast<double>(buf[i]) * buf[i];
    return std::sqrt(s / static_cast<double>(std::max<size_t>(1, (to - from) * 2)));
}

double peakOf(const std::vector<float>& buf) {
    double p = 0.0;
    for (float v : buf) p = std::max(p, std::abs(static_cast<double>(v)));
    return p;
}

// One note of a Sub Bass-like mono patch: fast decay into a low sustain, so a note that
// skips its attack starts clearly quieter than one that attacks afresh.
std::shared_ptr<Instrument> makeMonoAurora() {
    REQUIRE(nota::test::ensureBuiltinDevicesRegistered());
    auto inst = DeviceRegistry::createInstrument(kWavetable);
    REQUIRE(inst != nullptr);
    inst->setSampleRate(48000.0);
    Params p(*inst);
    p.set("mono", 1.0f);
    p.set("attack", 0.0f);
    p.set("decay", 0.3f);
    p.set("sustain", 0.25f);
    p.set("release", 0.18f);
    p.set("cutoff", 0.5f);
    p.set("resonance", 0.2f);
    p.set("unison", 0.0f);
    return inst;
}

std::vector<float> render(Instrument& inst, int blocks) {
    std::vector<float> out(static_cast<size_t>(blocks) * kBlock * 2, 0.0f);
    for (int b = 0; b < blocks; ++b) inst.render(out.data() + static_cast<size_t>(b) * kBlock * 2, kBlock);
    return out;
}

} // namespace

TEST_CASE("Devices: Aurora mono repeated notes attack afresh (#1386)") {
    // A repeated note: the new note-on lands while the old note's voice is still releasing
    // (its key-up arrived a moment ago, the release has not finished). The note must attack
    // afresh — full envelope — not inherit the releasing voice's state.
    auto fresh = makeMonoAurora();
    REQUIRE(fresh != nullptr);
    fresh->noteOn(36, 0.9f);
    auto first = render(*fresh, 8);                       // ~85 ms: attacked, decaying
    const double firstRms = segRms(first, 0, 8 * kBlock);
    REQUIRE(firstRms > 0.01);

    fresh->noteOff(36);
    auto released = render(*fresh, 4);                    // the release runs a little
    REQUIRE(segRms(released, 0, 4 * kBlock) > 0.0);       // still sounding when the next note lands
    const double softRms = segRms(released, 2 * kBlock, 4 * kBlock); // near the end of the release

    // The repeat: no key is down (the key-up already arrived), so this is a fresh attack.
    fresh->noteOn(36, 0.9f);
    auto repeat = render(*fresh, 8);
    const double repeatRms = segRms(repeat, 0, 8 * kBlock);
    // The attack lifts the envelope from wherever the release left it back to full: the
    // repeat is as loud as the first note's window, not the decayed level the voice was
    // releasing at (before the fix it stayed there — the growl).
    CHECK(repeatRms > softRms);
    CHECK(repeatRms > firstRms * 0.5);

    // Same line from the same position repeats the same notes: two fresh engines fed the
    // same line must render identically (the report's repeatability check).
    auto lineA = makeMonoAurora();
    auto lineB = makeMonoAurora();
    REQUIRE(lineA != nullptr);
    REQUIRE(lineB != nullptr);
    auto line = [](Instrument& inst) {
        std::vector<float> buf;
        for (int n = 0; n < 4; ++n) {
            inst.noteOn(36, 0.9f);
            auto part = render(inst, 6);
            inst.noteOff(36);
            auto gap = render(inst, 2); // a short gap, then the next note (a repeat line)
            buf.insert(buf.end(), part.begin(), part.end());
            buf.insert(buf.end(), gap.begin(), gap.end());
        }
        inst.noteOff(36);
        auto tail = render(inst, 8);
        buf.insert(buf.end(), tail.begin(), tail.end());
        return buf;
    };
    const auto ra = line(*lineA);
    const auto rb = line(*lineB);
    REQUIRE(ra.size() == rb.size());
    double worst = 0.0;
    for (size_t i = 0; i < ra.size(); ++i) worst = std::max(worst, static_cast<double>(std::abs(ra[i] - rb[i])));
    CHECK(worst < 1e-9);
}

TEST_CASE("Devices: Aurora mono legato over a held key (#1386)") {
    // Key 1 down and sounding, key 2 struck over it: a key is still held, so key 2 is
    // legato — the voice keeps its envelope and slides to the new pitch, no new attack.
    auto inst = makeMonoAurora();
    REQUIRE(inst != nullptr);
    inst->noteOn(36, 0.9f);
    auto first = render(*inst, 8);
    REQUIRE(segRms(first, 0, 8 * kBlock) > 0.01);

    inst->noteOn(43, 0.9f); // overlap while key 1 is down: legato
    auto slid = render(*inst, 8);
    // Legato keeps the envelope: no attack spike, the level stays around where it was.
    const double slidRms = segRms(slid, 0, 8 * kBlock);
    CHECK(slidRms > 0.001);
    CHECK(slidRms < segRms(first, 0, 8 * kBlock) * 2.0);

    // Lifting key 1 (a key still down) keeps sounding; lifting the last key releases.
    inst->noteOff(36);
    auto stillHeld = render(*inst, 8);
    CHECK(peakOf(stillHeld) > 0.001);

    inst->noteOff(43);
    auto tail = render(*inst, 40); // ~430 ms: past the 0.18 release
    CHECK(segRms(tail, 20 * kBlock, 40 * kBlock) < 1e-4);
}

TEST_CASE("Devices: Aurora mono fallback through held keys (#1386)") {
    // Two keys down, the top one released: the voice slides back to the key still held —
    // one phrase, no new attack — and only the last key-up releases it.
    auto inst = makeMonoAurora();
    REQUIRE(inst != nullptr);
    inst->noteOn(36, 0.9f);
    inst->noteOn(43, 0.9f); // over the held key: legato
    (void)render(*inst, 4);

    inst->noteOff(43);
    auto back = render(*inst, 8);
    CHECK(segRms(back, 0, 8 * kBlock) > 0.001); // still sounding on the held key

    inst->noteOff(36);
    auto tail = render(*inst, 40);
    CHECK(segRms(tail, 20 * kBlock, 40 * kBlock) < 1e-4);
}