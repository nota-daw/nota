// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Filters (research R16): the topology-preserving state-variable filter (Zavalishin /
// Cytomic) behind lowpass, highpass, bandpass and svf; a four-pole TPT ladder with a tanh
// input stage; a transposed direct-form II biquad; a first-order allpass. State is plain f64
// per call site, so a program instance holds it with no objects to construct.

#include <nota/math/Constants.h>
#include "intrinsics/IntrinsicRegistry.h"

#include <algorithm>
#include <cmath>

namespace nota::customdevice {

namespace {

struct Svf {
    double lp, bp, hp;
};

Svf svfTick(double x, double hz, double q, double* s, double sr) noexcept {
    const double fc = std::clamp(hz, 10.0, 0.49 * sr);
    const double g = std::tan(nota::math::pi<double> * fc / sr);
    const double k = 1.0 / std::max(q, 0.05);
    const double a1 = 1.0 / (1.0 + g * (g + k));
    const double a2 = g * a1;
    const double a3 = g * a2;
    const double v3 = x - s[1];
    const double v1 = a1 * s[0] + a2 * v3;
    const double v2 = s[1] + a2 * s[0] + a3 * v3;
    s[0] = 2.0 * v1 - s[0];
    s[1] = 2.0 * v2 - s[1];
    return {v2, v1, x - k * v1 - v2};
}

void lowpass(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    out[0] = svfTick(in[0], in[1], in[2], s, c.sampleRate).lp;
}
void highpass(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    out[0] = svfTick(in[0], in[1], in[2], s, c.sampleRate).hp;
}
void bandpass(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    out[0] = svfTick(in[0], in[1], in[2], s, c.sampleRate).bp;
}
void svf(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    const Svf y = svfTick(in[0], in[1], in[2], s, c.sampleRate);
    out[0] = y.lp;
    out[1] = y.bp;
    out[2] = y.hp;
}

void ladder(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    const double fc = std::clamp(in[1], 10.0, 0.45 * c.sampleRate);
    const double g = std::tan(nota::math::pi<double> * fc / c.sampleRate);
    const double G = g / (1.0 + g);
    const double k = 4.0 * std::clamp(in[2], 0.0, 1.0);
    const double sigma = (G * G * G * s[0] + G * G * s[1] + G * s[2] + s[3]) / (1.0 + g);
    double u = std::tanh((in[0] - k * sigma) / (1.0 + k * G * G * G * G));
    for (int i = 0; i < 4; ++i) {
        const double v = (u - s[i]) * G;
        const double y = v + s[i];
        s[i] = y + v;
        u = y;
    }
    out[0] = u;
}

void biquad(const double* in, double* out, double* s, const IntrinsicContext&) noexcept {
    const double x = in[0];
    const double y = in[1] * x + s[0];
    s[0] = in[2] * x - in[4] * y + s[1];
    s[1] = in[3] * x - in[5] * y;
    out[0] = y;
}

void allpass(const double* in, double* out, double* s, const IntrinsicContext&) noexcept {
    const double c = std::clamp(in[1], -0.999, 0.999);
    const double y = -c * in[0] + s[0];
    s[0] = in[0] + c * y;
    out[0] = y;
}

} // namespace

void registerFilters(IntrinsicRegistry& r) {
    r.add("filters", "lowpass", {{"x"}, {"hz"}, {"q", 0.7071, true}}, 1, 2, 8, lowpass, "A 12 dB/oct low-pass.");
    r.add("filters", "highpass", {{"x"}, {"hz"}, {"q", 0.7071, true}}, 1, 2, 8, highpass, "A 12 dB/oct high-pass.");
    r.add("filters", "bandpass", {{"x"}, {"hz"}, {"q", 0.7071, true}}, 1, 2, 8, bandpass, "A band-pass around hz.");
    r.add("filters", "svf", {{"x"}, {"hz"}, {"q", 0.7071, true}}, 3, 2, 8, svf,
        "A state-variable filter: [low-pass, band-pass, high-pass].");
    r.add("filters", "ladder", {{"x"}, {"hz"}, {"resonance", 0.0, true}}, 1, 4, 16, ladder,
        "A 24 dB/oct ladder low-pass; resonance 0–1.");
    r.add("filters", "biquad", {{"x"}, {"b0"}, {"b1"}, {"b2"}, {"a1"}, {"a2"}}, 1, 2, 6, biquad,
        "A biquad with your own coefficients (a0 = 1).");
    r.add("filters", "allpass", {{"x"}, {"coefficient"}}, 1, 1, 4, allpass, "A first-order allpass.");
}

} // namespace nota::customdevice
