// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Smoothing (research R16): one-pole low-passes that keep their value per call site.

#include "intrinsics/IntrinsicRegistry.h"

#include <cmath>

namespace nota::customdevice {

namespace {

constexpr double kTau = 6.283185307179586;

void onePole(const double* in, double* out, double* s, const IntrinsicContext& ctx) noexcept {
    const double hz = in[1] > 0.0 ? in[1] : 0.0;
    const double a = std::exp(-kTau * hz / ctx.sampleRate);
    s[0] = in[0] + a * (s[0] - in[0]);
    out[0] = s[0];
}
void smooth(const double* in, double* out, double* s, const IntrinsicContext& ctx) noexcept {
    const double ms = in[1] > 0.01 ? in[1] : 0.01;
    const double a = std::exp(-1000.0 / (ms * ctx.sampleRate));
    s[0] = in[0] + a * (s[0] - in[0]);
    out[0] = s[0];
}

} // namespace

void registerSmoothing(IntrinsicRegistry& r) {
    r.add("smoothing", "onePole", {{"x"}, {"hz"}}, 1, 1, 4, onePole, "A one-pole low-pass at hz.");
    r.add("smoothing", "smooth", {{"x"}, {"ms", 20.0, true}}, 1, 1, 4, smooth,
        "Glide to x over about ms milliseconds: a click-free value.");
}

} // namespace nota::customdevice
