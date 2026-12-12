// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Oscillators (research R16): each call site keeps its phase. Saw and square are
// band-limited with polyBLEP; sine, triangle and the LFO are exact; noise is a seeded
// xorshift so a render is the same every time.

#include <nota/math/Constants.h>
#include "intrinsics/IntrinsicRegistry.h"
#include "vm/Interpreter.h"

#include <cmath>
#include <cstdint>

namespace nota::customdevice {

namespace {

double advance(double* phase, double hz, double sr) noexcept {
    const double p = *phase;
    double next = p + (std::isfinite(hz) ? hz : 0.0) / sr;
    if (next >= 1.0 || next < 0.0) next -= std::floor(next);
    *phase = next;
    return p;
}

// sin(2π·p) for a phase p in [0, 1): fold to a quarter turn, then an odd Taylor polynomial to
// z^13 (|z| ≤ π/2, error below 1e-9) — several times cheaper than std::sin per sample.
double sinTurn(double p) noexcept {
    double x = p >= 0.5 ? p - 1.0 : p; // [-0.5, 0.5)
    if (x > 0.25) x = 0.5 - x;
    else if (x < -0.25)
        x = -0.5 - x;
    const double z = nota::math::tau<double> * x, z2 = z * z;
    return z * (1.0 + z2 * (-1.0 / 6 +
                               z2 * (1.0 / 120 + z2 * (-1.0 / 5040 +
                                                          z2 * (1.0 / 362880 + z2 * (-1.0 / 39916800 +
                                                                                        z2 * (1.0 / 6227020800.0)))))));
}

double blep(double t, double dt) noexcept {
    if (dt <= 0.0) return 0.0;
    if (t < dt) {
        t /= dt;
        return t + t - t * t - 1.0;
    }
    if (t > 1.0 - dt) {
        t = (t - 1.0) / dt;
        return t * t + t + t + 1.0;
    }
    return 0.0;
}

void phasor(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    out[0] = advance(s, in[0], c.sampleRate);
}
void sine(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    out[0] = sinTurn(advance(s, in[0], c.sampleRate));
}
void saw(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    const double dt = std::fabs(in[0]) / c.sampleRate;
    const double p = advance(s, in[0], c.sampleRate);
    out[0] = 2.0 * p - 1.0 - blep(p, dt);
}
void square(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    const double dt = std::fabs(in[0]) / c.sampleRate;
    const double w = in[1] < 0.01 ? 0.01 : in[1] > 0.99 ? 0.99 : in[1];
    const double p = advance(s, in[0], c.sampleRate);
    double q = p < w ? 1.0 : -1.0;
    q += blep(p, dt);
    double p2 = p - w;
    p2 -= std::floor(p2);
    q -= blep(p2, dt);
    out[0] = q;
}
void tri(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    const double p = advance(s, in[0], c.sampleRate);
    out[0] = 4.0 * std::fabs(p - 0.5) - 1.0;
}
void noise(const double*, double* out, double* s, const IntrinsicContext&) noexcept {
    auto x = static_cast<uint32_t>(s[0]);
    if (x == 0) x = 22222u;
    x ^= x << 13;
    x ^= x >> 17;
    x ^= x << 5;
    s[0] = static_cast<double>(x);
    out[0] = static_cast<double>(x) / 2147483647.5 - 1.0;
}
void lfo(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    const double p = advance(s, in[0], c.sampleRate);
    switch (static_cast<int>(in[1])) {
    case 1: out[0] = 4.0 * std::fabs(p - 0.5) - 1.0; break;
    case 2: out[0] = 2.0 * p - 1.0; break;
    case 3: out[0] = p < 0.5 ? 1.0 : -1.0; break;
    default: out[0] = sinTurn(p); break;
    }
}

// Preserve the scalar phase recurrence. Separating it from the sine polynomial lets the
// compiler vectorise the common sine case without changing the phase at chunk boundaries.
void lfoChunk(const double* in, double* out, double* state, const IntrinsicContext& ctx, int32_t n) noexcept {
    const double* shape = in + kChunk;
    bool sineOnly = true;
    for (int32_t i = 0; i < n; ++i) sineOnly &= shape[i] == 0.0;
    if (!sineOnly) {
        for (int32_t i = 0; i < n; ++i) {
            const double args[] = {in[i], shape[i]};
            lfo(args, out + i, state, ctx);
        }
        return;
    }
    double phases[kChunk];
    double phase = *state;
    for (int32_t i = 0; i < n; ++i) phases[i] = advance(&phase, in[i], ctx.sampleRate);
    *state = phase;
    for (int32_t i = 0; i < n; ++i) out[i] = sinTurn(phases[i]);
}

} // namespace

void registerOscillators(IntrinsicRegistry& r) {
    r.add("oscillators", "phasor", {{"hz"}}, 1, 1, 3, phasor, "A ramp from 0 to 1, hz times a second.");
    r.add("oscillators", "sine", {{"hz"}}, 1, 1, 4, sine, "A sine wave, −1 to 1.");
    r.add("oscillators", "saw", {{"hz"}}, 1, 1, 5, saw, "A band-limited saw wave, −1 to 1.");
    r.add("oscillators", "square", {{"hz"}, {"width", 0.5, true}}, 1, 1, 6, square,
        "A band-limited pulse wave; width 0.5 is square.");
    r.add("oscillators", "tri", {{"hz"}}, 1, 1, 4, tri, "A triangle wave, −1 to 1.");
    r.add("oscillators", "noise", {}, 1, 1, 3, noise, "White noise, −1 to 1, the same every render.");
    r.add("oscillators", "lfo", {{"hz"}, {"shape", 0.0, true}}, 1, 1, 5, lfo,
        "A low-frequency wave, −1 to 1; shape 0 sine, 1 triangle, 2 saw, 3 square.", Rate::Any, false, lfoChunk);
}

} // namespace nota::customdevice
