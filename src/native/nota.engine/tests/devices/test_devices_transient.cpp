// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Transient (specs/151): the success criteria SC-001…SC-007 on synthetic hits at 48 kHz.

#include "nota/devices/DeviceIds.h"
#include "nota/devices/Register.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/DeviceRegistry.h"
#include "nota/math/Constants.h"

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

using nota::dsp::Device;
using nota::dsp::DeviceRegistry;

// contracts/parameters.md
enum : int32_t {
    pAttack = 0,
    pSustain,
    pSpeed,
    pRelease,
    pFocus,
    pSplit,
    pKeyHp,
    pKeySlope,
    pListen,
    pGain,
    pClip,
    pDryWet,
    pView,
    pRise,
    pLookahead,
    kParams
};

constexpr double kSr = 48000.0;
constexpr int32_t kBlock = 256;
constexpr double kPi = nota::math::pi<double>;
constexpr int32_t kPeriod = 24000; // one hit every 500 ms

std::shared_ptr<Device> makeTransient() {
    nota::devices::registerBuiltinDevices();
    auto d = DeviceRegistry::createChainEffect(static_cast<int32_t>(nota::devices::AudioEffectKind::Transient));
    REQUIRE(d != nullptr);
    d->setSampleRate(kSr, kBlock);
    return d;
}

// Identical decaying tone bursts, stereo interleaved.
std::vector<float> hits(int32_t count, float amp, double hz = 180.0, double tau = 0.08) {
    std::vector<float> v(static_cast<std::size_t>(count * kPeriod) * 2u, 0.0f);
    for (int32_t h = 0; h < count; ++h)
        for (int32_t i = 0; i < kPeriod; ++i) {
            const double t = i / kSr;
            const auto s = static_cast<float>(amp * std::sin(2.0 * kPi * hz * t) * std::exp(-t / tau));
            const auto at = static_cast<std::size_t>(h * kPeriod + i) * 2u;
            v[at] = s;
            v[at + 1] = s;
        }
    return v;
}

std::vector<float> render(Device& d, std::vector<float> buf, const std::vector<float>* key = nullptr) {
    const auto frames = static_cast<int32_t>(buf.size() / 2);
    for (int32_t at = 0; at < frames; at += kBlock) {
        const int32_t n = std::min(kBlock, frames - at);
        if (key) d.feedSidechain(key->data() + static_cast<std::size_t>(at) * 2u, n);
        d.process(buf.data() + static_cast<std::size_t>(at) * 2u, n);
    }
    return buf;
}

float peakDb(const std::vector<float>& v, int32_t from, int32_t to) {
    float p = 0.0f;
    for (int32_t i = from; i < to; ++i) p = std::max(p, std::fabs(v[static_cast<std::size_t>(i) * 2u]));
    return 20.0f * std::log10(std::max(p, 1e-12f));
}

float rmsDb(const std::vector<float>& v, int32_t from, int32_t to) {
    double s = 0.0;
    for (int32_t i = from; i < to; ++i) {
        const double x = v[static_cast<std::size_t>(i) * 2u];
        s += x * x;
    }
    return static_cast<float>(10.0 * std::log10(std::max(s / (to - from), 1e-24)));
}

constexpr int32_t ms(double m) {
    return static_cast<int32_t>(m * kSr / 1000.0);
}

// Peak over the first 10 ms of hit 3, and RMS 195…205 ms after its onset.
struct Shape {
    float peak, tail;
};
Shape shapeOf(const std::vector<float>& v) {
    const int32_t onset = 3 * kPeriod;
    return {peakDb(v, onset, onset + ms(10)), rmsDb(v, onset + ms(195), onset + ms(205))};
}

Shape gainOf(float attack, float sustain, float amp) {
    auto d = makeTransient();
    d->setParam(pAttack, attack);
    d->setParam(pSustain, sustain);
    const auto in = hits(5, amp);
    const auto out = render(*d, in);
    const Shape a = shapeOf(in), b = shapeOf(out);
    return {b.peak - a.peak, b.tail - a.tail};
}

float maxAbsDiff(const std::vector<float>& a, const std::vector<float>& b) {
    float m = 0.0f;
    for (std::size_t i = 0; i < a.size(); ++i) m = std::max(m, std::fabs(a[i] - b[i]));
    return m;
}

std::vector<float> tone(double hz, float amp, int32_t frames) {
    std::vector<float> v(static_cast<std::size_t>(frames) * 2u);
    for (int32_t i = 0; i < frames; ++i) {
        const auto s = static_cast<float>(amp * std::sin(2.0 * kPi * hz * i / kSr));
        v[static_cast<std::size_t>(i) * 2u] = v[static_cast<std::size_t>(i) * 2u + 1u] = s;
    }
    return v;
}

TEST_CASE("Transient: parameters") {
    auto d = makeTransient();
    REQUIRE(d->paramCount() == kParams);
    CHECK(d->builtinKind() == 31);
    CHECK(d->latencySamples() == 0);
    CHECK(d->acceptsSidechain());
    CHECK(d->getParam(pDryWet) == 100.0f);
    CHECK(d->getParam(pKeySlope) == 1.0f);
    d->setParam(pAttack, 500.0f);
    CHECK(d->getParam(pAttack) == 100.0f);
    d->setParam(pFocus, 1.4f);
    CHECK(d->getParam(pFocus) == 1.0f);
    d->setParam(pSpeed, std::nanf(""));
    CHECK(d->getParam(pSpeed) == 10.0f);
    CHECK(d->getParam(pRise) == 0.0f);
    CHECK(d->getParam(pLookahead) == 0.0f);
    d->setParam(pRise, 99.0f);
    CHECK(d->getParam(pRise) == 20.0f);
}

TEST_CASE("Transient: SC-001 attack lifts the hit, sustain lowers the tail") {
    const Shape atk = gainOf(50.0f, 0.0f, 0.5f);
    CHECK(atk.peak >= 3.0f);
    CHECK(std::fabs(atk.tail) < 0.5f);

    const Shape sus = gainOf(0.0f, -50.0f, 0.5f);
    CHECK(sus.tail <= -3.0f);
    CHECK(std::fabs(sus.peak) < 0.5f);
}

TEST_CASE("Transient: SC-002 the same change at levels 20 dB apart") {
    const Shape aLoud = gainOf(50.0f, 0.0f, 0.5f), aQuiet = gainOf(50.0f, 0.0f, 0.05f);
    CHECK(std::fabs(aLoud.peak - aQuiet.peak) < 0.5f);
    const Shape sLoud = gainOf(0.0f, -50.0f, 0.5f), sQuiet = gainOf(0.0f, -50.0f, 0.05f);
    CHECK(std::fabs(sLoud.tail - sQuiet.tail) < 0.5f);
}

TEST_CASE("Transient: SC-003 neutral settings and Dry/wet 0 return the input") {
    const auto in = hits(3, 0.5f);
    auto neutral = makeTransient();
    CHECK(maxAbsDiff(render(*neutral, in), in) < 1e-5f);

    auto dry = makeTransient();
    dry->setParam(pAttack, 100.0f);
    dry->setParam(pSustain, -100.0f);
    dry->setParam(pDryWet, 0.0f);
    CHECK(maxAbsDiff(render(*dry, in), in) < 1e-5f);
}

TEST_CASE("Transient: SC-004 Clip keeps every sample at or below full scale") {
    auto d = makeTransient();
    d->setParam(pAttack, 100.0f);
    d->setParam(pGain, 18.0f);
    d->setParam(pClip, 1.0f);
    const auto out = render(*d, hits(4, 0.891f)); // −1 dBFS
    float worst = 0.0f;
    for (float v : out) {
        REQUIRE(std::isfinite(v));
        worst = std::max(worst, std::fabs(v));
    }
    CHECK(worst <= 1.0f);
}

TEST_CASE("Transient: SC-005 no latency, the hit stays where it was") {
    auto d = makeTransient();
    d->setParam(pAttack, 50.0f);
    CHECK(d->latencySamples() == 0);
    const auto in = hits(1, 0.5f);
    const auto out = render(*d, in);
    // The first non-zero output sample is the first non-zero input sample.
    std::size_t firstIn = 0, firstOut = 0;
    while (firstIn < in.size() && in[firstIn] == 0.0f) firstIn += 2;
    while (firstOut < out.size() && out[firstOut] == 0.0f) firstOut += 2;
    CHECK(firstIn == firstOut);
    // An impulse comes out on the same sample.
    auto n = makeTransient();
    std::vector<float> imp(static_cast<std::size_t>(kBlock) * 4u, 0.0f);
    imp[200u * 2u] = imp[200u * 2u + 1u] = 0.5f;
    const auto o = render(*n, imp);
    CHECK(std::fabs(o[200u * 2u] - 0.5f) < 1e-5f);
    CHECK(maxAbsDiff(o, imp) < 1e-5f);
}

TEST_CASE("Transient: silence and noise floor get no gain change") {
    auto d = makeTransient();
    d->setParam(pSustain, 100.0f);
    d->setParam(pAttack, 100.0f);
    std::vector<float> silent(static_cast<std::size_t>(kSr) * 2u, 0.0f);
    const auto out = render(*d, silent);
    for (float v : out) CHECK(v == 0.0f);

    // Hiss at −80 dBFS between hits is not pumped up.
    std::vector<float> hiss(static_cast<std::size_t>(kSr) * 2u);
    uint32_t seed = 1;
    for (auto& v : hiss) {
        seed = seed * 1664525u + 1013904223u;
        v = 1e-4f * (static_cast<float>(seed >> 8) / 8388608.0f - 1.0f);
    }
    auto e = makeTransient();
    e->setParam(pSustain, 100.0f);
    e->setParam(pAttack, 100.0f);
    const auto pumped = render(*e, hiss);
    const auto frames = static_cast<int32_t>(hiss.size() / 2);
    CHECK(std::fabs(rmsDb(pumped, frames / 2, frames) - rmsDb(hiss, frames / 2, frames)) < 0.5f);
}

// ---- US2: telemetry (contracts/telemetry.md) --------------------------------------------

constexpr int32_t kScope = 10, kEnvN = 2048, kKeyN = 2048;
constexpr int32_t kScopeLen = kScope + 4 * kEnvN + kKeyN;

TEST_CASE("Transient: telemetry rings follow the shaping") {
    auto d = makeTransient();
    d->setParam(pAttack, 60.0f);
    d->setParam(pSustain, -60.0f);
    render(*d, hits(4, 0.5f));
    std::vector<float> s(static_cast<std::size_t>(kScopeLen) + 16u, -999.0f);
    REQUIRE(d->scopeRead(s.data(), static_cast<int32_t>(s.size())) == kScopeLen);
    float atkMax = 0.0f, susMin = 0.0f, inMax = 0.0f;
    for (int32_t k = 0; k < kScopeLen; ++k) REQUIRE(std::isfinite(s[static_cast<std::size_t>(k)]));
    for (int32_t k = 0; k < kEnvN; ++k) {
        inMax = std::max(inMax, s[static_cast<std::size_t>(kScope + k)]);
        atkMax = std::max(atkMax, s[static_cast<std::size_t>(kScope + 2 * kEnvN + k)]);
        susMin = std::min(susMin, s[static_cast<std::size_t>(kScope + 3 * kEnvN + k)]);
    }
    CHECK(inMax > 0.4f);   // the input max ring saw the hits
    CHECK(atkMax > 3.0f);  // Attack + lifts the onsets
    CHECK(susMin < -3.0f); // Sustain − lowers the tails
    CHECK(s[6] == static_cast<float>(kSr));
    CHECK(s[8] == 1.0f);
    // A short buffer gets the scalars only.
    std::vector<float> few(static_cast<std::size_t>(kScope));
    CHECK(d->scopeRead(few.data(), kScope) == kScope);
}

TEST_CASE("Transient: asleep, the rings let go of the last hit") {
    auto d = makeTransient();
    d->setParam(pAttack, 60.0f);
    render(*d, hits(1, 0.5f));
    render(*d, std::vector<float>(static_cast<std::size_t>(kSr) * 2u * 2u, 0.0f)); // 2 s of silence
    REQUIRE(d->isIdle());
    std::vector<float> s(static_cast<std::size_t>(kScopeLen));
    REQUIRE(d->scopeRead(s.data(), kScopeLen) == kScopeLen);
    float inMax = 0.0f, atkMax = 0.0f;
    for (int32_t k = 0; k < kEnvN; ++k) {
        inMax = std::max(inMax, s[static_cast<std::size_t>(kScope + k)]);
        atkMax = std::max(atkMax, s[static_cast<std::size_t>(kScope + 2 * kEnvN + k)]);
    }
    CHECK(inMax == 0.0f);  // the card shows "No input", not the old hit
    CHECK(atkMax == 0.0f); // and Most boost no longer counts it
}

// ---- US3: Focus and the key -------------------------------------------------------------

// Power of one frequency over [from, to) of the left channel (Goertzel), in dB.
float toneDb(const std::vector<float>& v, double hz, int32_t from, int32_t to) {
    const double w = 2.0 * kPi * hz / kSr, c = 2.0 * std::cos(w);
    double s1 = 0.0, s2 = 0.0;
    for (int32_t i = from; i < to; ++i) {
        const double s0 = v[static_cast<std::size_t>(i) * 2u] + c * s1 - s2;
        s2 = s1;
        s1 = s0;
    }
    const double p = s1 * s1 + s2 * s2 - c * s1 * s2;
    return static_cast<float>(10.0 * std::log10(std::max(p, 1e-30)));
}

// Low hits (70 Hz) under a steady 3 kHz tone.
std::vector<float> lowHitsUnderTone() {
    auto v = hits(4, 0.4f, 70.0, 0.12);
    for (std::size_t i = 0; i < v.size() / 2; ++i) {
        const auto t = static_cast<double>(i) / kSr;
        const auto s = static_cast<float>(0.1 * std::sin(2.0 * kPi * 3000.0 * t));
        v[i * 2] += s;
        v[i * 2 + 1] += s;
    }
    return v;
}

TEST_CASE("Transient: SC-003 neutral settings keep every frequency in Focus Low and High") {
    // The split sums back to an allpass: the level of every frequency stays, within 0.1 dB.
    const int32_t n = static_cast<int32_t>(kSr / 2);
    for (float focus : {1.0f, 2.0f})
        for (double hz : {40.0, 150.0, 400.0, 1000.0, 4000.0, 12000.0}) {
            auto d = makeTransient();
            d->setParam(pFocus, focus);
            d->setParam(pSplit, 400.0f);
            const auto in = tone(hz, 0.5f, n);
            CHECK(std::fabs(rmsDb(render(*d, in), n / 2, n) - rmsDb(in, n / 2, n)) < 0.1f);
        }
}

TEST_CASE("Transient: SC-006 Focus Low leaves the highs alone") {
    const auto in = lowHitsUnderTone();
    auto d = makeTransient();
    d->setParam(pFocus, 1.0f);
    d->setParam(pSplit, 150.0f);
    d->setParam(pAttack, 100.0f);
    const auto out = render(*d, in);
    const int32_t onset = 2 * kPeriod;
    // Over the first 20 ms of a hit, where the boost is largest.
    CHECK(std::fabs(toneDb(out, 3000.0, onset, onset + ms(20)) - toneDb(in, 3000.0, onset, onset + ms(20))) < 0.5f);
    // The low band arrives a few ms later (the split is an allpass), so compare the hit's peak.
    CHECK(peakDb(out, onset, onset + ms(15)) - peakDb(in, onset, onset + ms(15)) > 1.0f);

    // Focus High: the lows are left alone instead.
    auto h = makeTransient();
    h->setParam(pFocus, 2.0f);
    h->setParam(pSplit, 1000.0f);
    h->setParam(pAttack, 100.0f);
    const auto high = render(*h, in);
    CHECK(std::fabs(toneDb(high, 70.0, onset, onset + ms(20)) - toneDb(in, 70.0, onset, onset + ms(20))) < 0.5f);
}

// A 50 Hz tone burst that swells in over 20 ms (no click above the high-pass).
std::vector<float> subBursts() {
    std::vector<float> v(static_cast<std::size_t>(4 * kPeriod) * 2u, 0.0f);
    for (int32_t h = 0; h < 4; ++h)
        for (int32_t i = 0; i < kPeriod; ++i) {
            const double t = i / kSr;
            const double swell = t < 0.02 ? 0.5 - 0.5 * std::cos(kPi * t / 0.02) : 1.0;
            const auto s = static_cast<float>(0.5 * swell * std::exp(-t / 0.15) * std::sin(2.0 * kPi * 50.0 * t));
            const auto at = static_cast<std::size_t>(h * kPeriod + i) * 2u;
            v[at] = v[at + 1] = s;
        }
    return v;
}

TEST_CASE("Transient: SC-007 the key high-pass stops a sub from triggering") {
    const auto in = subBursts();
    auto open = makeTransient();
    open->setParam(pAttack, 100.0f);
    open->setParam(pSustain, 100.0f);
    const Shape a = shapeOf(in), unfiltered = shapeOf(render(*open, in));
    CHECK(unfiltered.tail - a.tail > 0.5f); // without the high-pass the burst is shaped

    auto d = makeTransient();
    d->setParam(pAttack, 100.0f);
    d->setParam(pSustain, 100.0f);
    d->setParam(pKeyHp, 200.0f);
    const Shape b = shapeOf(render(*d, in));
    CHECK(std::fabs(b.peak - a.peak) < 0.5f);
    CHECK(std::fabs(b.tail - a.tail) < 0.5f);
}

TEST_CASE("Transient: Listen plays the filtered key") {
    const int32_t n = static_cast<int32_t>(kSr / 2);
    auto d = makeTransient();
    d->setParam(pListen, 1.0f);
    d->setParam(pKeyHp, 1000.0f);
    const auto low = tone(60.0, 0.5f, n), high = tone(6000.0, 0.5f, n);
    CHECK(rmsDb(render(*d, low), n / 2, n) < rmsDb(low, n / 2, n) - 40.0f);
    auto e = makeTransient();
    e->setParam(pListen, 1.0f);
    e->setParam(pKeyHp, 1000.0f);
    CHECK(std::fabs(rmsDb(render(*e, high), n / 2, n) - rmsDb(high, n / 2, n)) < 1.0f);
}

TEST_CASE("Transient: a sidechain key drives the gain, and its loss falls back to the input") {
    const int32_t n = 3 * kPeriod;
    const auto steady = tone(1000.0, 0.25f, n);
    const auto key = hits(3, 0.5f);

    // Own input: a steady tone has no transients to shape.
    auto self = makeTransient();
    self->setParam(pAttack, 100.0f);
    const auto alone = render(*self, steady);
    CHECK(std::fabs(peakDb(alone, kPeriod, n) - peakDb(steady, kPeriod, n)) < 0.5f);

    // Keyed by the hits: the tone jumps at every hit.
    auto keyed = makeTransient();
    keyed->setParam(pAttack, 100.0f);
    const auto out = render(*keyed, steady, &key);
    CHECK(peakDb(out, kPeriod, kPeriod + ms(10)) - peakDb(steady, kPeriod, kPeriod + ms(10)) > 3.0f);

    // The key stops arriving: back to the tone's own (flat) shape.
    std::vector<float> after = steady;
    const auto frames = static_cast<int32_t>(after.size() / 2);
    for (int32_t at = 0; at < frames; at += kBlock) {
        const int32_t m = std::min(kBlock, frames - at);
        keyed->feedSidechain(nullptr, m);
        keyed->process(after.data() + static_cast<std::size_t>(at) * 2u, m);
    }
    CHECK(std::fabs(peakDb(after, kPeriod, n) - peakDb(steady, kPeriod, n)) < 0.5f);
}

// A square burst from onset on: |x| is the same on every sample, so |out| / |in| is the gain.
std::vector<float> squareBurst(int32_t onset, int32_t frames, float amp) {
    std::vector<float> v(static_cast<std::size_t>(frames) * 2u, 0.0f);
    for (int32_t i = onset; i < frames; ++i) {
        const float s = ((i - onset) / 240) % 2 == 0 ? amp : -amp; // 100 Hz
        v[static_cast<std::size_t>(i) * 2u] = v[static_cast<std::size_t>(i) * 2u + 1u] = s;
    }
    return v;
}

float gainDb(const std::vector<float>& out, int32_t outFrame, float amp) {
    return 20.0f * std::log10(std::max(std::fabs(out[static_cast<std::size_t>(outFrame) * 2u]), 1e-9f) / amp);
}

struct GainPeak {
    int32_t at = 0;
    float db = 0.0f;
};

GainPeak gainPeak(const std::vector<float>& out, int32_t from, int32_t to, float amp) {
    GainPeak p{from, gainDb(out, from, amp)};
    for (int32_t i = from + 1; i < to; ++i)
        if (const float g = gainDb(out, i, amp); g > p.db) p = {i, g};
    return p;
}

constexpr int32_t kOnset = 4800, kBurstFrames = 9600, kLook = 960; // 20 ms at 48 kHz
constexpr float kAmp = 0.25f;

std::shared_ptr<Device> punchy(float rise, bool lookahead) {
    auto d = makeTransient();
    d->setParam(pAttack, 100.0f);
    d->setParam(pRise, rise);
    d->setParam(pLookahead, lookahead ? 1.0f : 0.0f);
    return d;
}

TEST_CASE("Transient: SC-010 Rise 0 is the shaping from before Rise existed") {
    auto a = makeTransient();
    auto b = makeTransient();
    for (auto* d : {a.get(), b.get()}) {
        d->setParam(pAttack, 60.0f);
        d->setParam(pSustain, -40.0f);
    }
    b->setParam(pRise, 7.0f);
    b->setParam(pRise, 0.0f);
    const auto in = hits(3, 0.5f);
    CHECK(maxAbsDiff(render(*a, in), render(*b, in)) == 0.0f);
}

TEST_CASE("Transient: SC-010 a longer Rise brings the boost in later") {
    const auto in = squareBurst(kOnset, kBurstFrames, kAmp);
    auto instant = punchy(0.0f, false);
    auto slow = punchy(10.0f, false);
    const auto o0 = render(*instant, in), o10 = render(*slow, in);
    const auto p0 = gainPeak(o0, kOnset, kOnset + 2400, kAmp), p10 = gainPeak(o10, kOnset, kOnset + 2400, kAmp);
    INFO("peak at " << p0.at - kOnset << " / " << p10.at - kOnset << " samples, " << p0.db << " / " << p10.db << " dB");
    CHECK(p10.at - p0.at >= 96); // at least 2 ms later
    CHECK(p10.db > 3.0f);        // and it still boosts the hit
    CHECK(gainDb(o10, kOnset, kAmp) < 0.5f);
}

TEST_CASE("Transient: SC-005 Lookahead reports 20 ms and delays the sound by exactly that") {
    auto d = makeTransient();
    CHECK(d->latencySamples() == 0);
    d->setParam(pLookahead, 1.0f);
    CHECK(d->latencySamples() == kLook);
    const auto in = hits(1, 0.5f);
    const auto out = render(*d, in);
    float diff = 0.0f;
    for (std::size_t i = 0; i < out.size(); ++i) {
        const float want =
            i < static_cast<std::size_t>(kLook) * 2u ? 0.0f : in[i - static_cast<std::size_t>(kLook) * 2u];
        diff = std::max(diff, std::fabs(out[i] - want));
    }
    CHECK(diff == 0.0f);
    d->setParam(pLookahead, 0.0f);
    CHECK(d->latencySamples() == 0);
}

TEST_CASE("Transient: Lookahead with Rise 0 is the same shaping, 20 ms later") {
    auto now = makeTransient();
    auto late = makeTransient();
    for (auto* d : {now.get(), late.get()}) {
        d->setParam(pAttack, 60.0f);
        d->setParam(pSustain, -40.0f);
    }
    late->setParam(pLookahead, 1.0f);
    const auto in = hits(2, 0.5f);
    const auto a = render(*now, in), b = render(*late, in);
    float diff = 0.0f;
    for (std::size_t i = static_cast<std::size_t>(kLook) * 2u; i < b.size(); ++i)
        diff = std::max(diff, std::fabs(b[i] - a[i - static_cast<std::size_t>(kLook) * 2u]));
    CHECK(diff == 0.0f);
}

TEST_CASE("Transient: SC-010 Lookahead has the Rise ramp in on the hit's first sample") {
    const auto in = squareBurst(kOnset, kBurstFrames + kLook, kAmp);
    auto ahead = punchy(10.0f, true);
    auto off = punchy(10.0f, false);
    const auto oa = render(*ahead, in), oo = render(*off, in);
    const auto pa = gainPeak(oa, kOnset + kLook, kOnset + kLook + 2400, kAmp);
    const auto po = gainPeak(oo, kOnset, kOnset + 2400, kAmp);
    const float firstAhead = gainDb(oa, kOnset + kLook, kAmp), firstOff = gainDb(oo, kOnset, kAmp);
    INFO("first sample " << firstAhead << " of " << pa.db << " dB with Lookahead, " << firstOff << " of " << po.db
                         << " dB without");
    CHECK(firstAhead >= 0.9f * pa.db);
    CHECK(firstOff < 0.1f * po.db);
    // The ramp starts before the hit: the sound right before it is silence, so look at the gain
    // the pre-ramp applies to a quiet bed under the hits instead.
    auto bed = squareBurst(0, kBurstFrames + kLook, kAmp * 0.01f);
    for (std::size_t i = static_cast<std::size_t>(kOnset) * 2u; i < bed.size(); ++i) bed[i] = in[i];
    auto withBed = punchy(10.0f, true);
    const auto ob = render(*withBed, bed);
    CHECK(gainDb(ob, kOnset + kLook - 240, kAmp * 0.01f) > 3.0f); // 5 ms before the hit: already rising
}
} // namespace
