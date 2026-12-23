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
#include <nota/math/Constants.h>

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

// Level of one frequency in the left channel.
double levelAt(const std::vector<float>& buf, double hz) {
    double re = 0.0, im = 0.0;
    const size_t frames = buf.size() / 2;
    for (size_t i = 0; i < frames; ++i) {
        const double w = 2.0 * nota::math::pi<double> * hz * static_cast<double>(i) / 48000.0;
        re += buf[i * 2] * std::cos(w);
        im += buf[i * 2] * std::sin(w);
    }
    return std::sqrt(re * re + im * im) / static_cast<double>(std::max<size_t>(1, frames));
}

// Which of the two keys these tests play is sounding: 36 (65.4 Hz) or 43 (98 Hz); 0 = neither.
int soundingKey(const std::vector<float>& buf) {
    const double low = levelAt(buf, 65.406), high = levelAt(buf, 97.999);
    if (std::max(low, high) < 1e-4) return 0;
    if (low > high * 3.0) return 36;
    return high > low * 3.0 ? 43 : 0;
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
    Params(*fresh).set("release", 0.7f); // about 100 ms from the sustain: the repeat lands inside it
    fresh->noteOn(36, 0.9f);
    auto first = render(*fresh, 8); // ~85 ms: attacked, decaying
    const double firstRms = segRms(first, 0, 8 * kBlock);
    REQUIRE(firstRms > 0.01);

    fresh->noteOff(36);
    auto released = render(*fresh, 4);                               // the release runs a little
    REQUIRE(segRms(released, 0, 4 * kBlock) > 0.0);                  // still sounding when the next note lands
    const double softRms = segRms(released, 2 * kBlock, 4 * kBlock); // near the end of the release

    // The repeat: no key is down (the key-up already arrived), so this is a fresh attack.
    fresh->noteOn(36, 0.9f);
    auto repeat = render(*fresh, 8);
    const double repeatRms = segRms(repeat, 0, 8 * kBlock);
    // The attack lifts the envelope from wherever the release left it back to full: the
    // repeat is as loud as the first note's window, not the decayed level the voice was
    // releasing at (before the fix it stayed there — the growl).
    REQUIRE(softRms > 1e-4);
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
    // Two synths play key 1 down to its sustain. One gets key 2 over the held key, the other
    // after key 1 was let go. Only the second attacks again, so it is clearly louder.
    auto legato = makeMonoAurora();
    auto again = makeMonoAurora();
    legato->noteOn(36, 0.9f);
    again->noteOn(36, 0.9f);
    (void)render(*legato, 200);
    (void)render(*again, 200);

    legato->noteOn(43, 0.9f);
    again->noteOff(36);
    again->noteOn(43, 0.9f);
    const auto slid = render(*legato, 4);
    const auto struck = render(*again, 4);
    const double slidRms = segRms(slid, 0, 4 * kBlock), struckRms = segRms(struck, 0, 4 * kBlock);
    CAPTURE(slidRms, struckRms);
    CHECK(slidRms > struckRms * 0.05);
    CHECK(slidRms < struckRms * 0.6);
    CHECK(soundingKey(render(*legato, 48)) == 43);

    // Key 1 up with key 2 still down: key 2 keeps sounding. The last key up releases.
    legato->noteOff(36);
    CHECK(soundingKey(render(*legato, 48)) == 43);
    legato->noteOff(43);
    const auto tail = render(*legato, 200);
    CHECK(segRms(tail, 180 * kBlock, 200 * kBlock) < 1e-4);
}

TEST_CASE("Devices: Aurora mono fallback through held keys (#1386)") {
    // The top key up: the voice returns to the pitch of the key still held.
    auto inst = makeMonoAurora();
    inst->noteOn(36, 0.9f);
    inst->noteOn(43, 0.9f);
    CHECK(soundingKey(render(*inst, 48)) == 43);
    inst->noteOff(43);
    CHECK(soundingKey(render(*inst, 48)) == 36);
    inst->noteOff(36);
    const auto tail = render(*inst, 200);
    CHECK(segRms(tail, 180 * kBlock, 200 * kBlock) < 1e-4);
}

TEST_CASE("Devices: Aurora mono counts every press of a key (#1386)") {
    // 36, 43, 36 again: the first key-up of 36 ends its older press, the newer one is still down.
    auto inst = makeMonoAurora();
    inst->noteOn(36, 0.9f);
    inst->noteOn(43, 0.9f);
    inst->noteOn(36, 0.9f);
    inst->noteOff(36);
    CHECK(soundingKey(render(*inst, 48)) == 36);
    inst->noteOff(43);
    CHECK(soundingKey(render(*inst, 48)) == 36);
    inst->noteOff(36);
    const auto tail = render(*inst, 200);
    CHECK(segRms(tail, 180 * kBlock, 200 * kBlock) < 1e-4);
}

TEST_CASE("Devices: Aurora mono releases what poly left sounding (#1386)") {
    // Two poly voices are down when the patch turns mono. Key 43 is struck again and let go
    // while 36 is still held: its poly voice must go with it, not sound on for ever.
    auto inst = makeMonoAurora();
    Params(*inst).set("mono", 0.0f);
    inst->noteOn(36, 0.9f);
    inst->noteOn(43, 0.9f);
    (void)render(*inst, 8);
    Params(*inst).set("mono", 1.0f);
    inst->noteOn(43, 0.9f);
    inst->noteOn(36, 0.9f);
    (void)render(*inst, 8);

    inst->noteOff(43);
    (void)render(*inst, 100);
    CHECK(soundingKey(render(*inst, 48)) == 36);
    inst->noteOff(36);
    const auto tail = render(*inst, 200);
    CHECK(segRms(tail, 180 * kBlock, 200 * kBlock) < 1e-4);
}
