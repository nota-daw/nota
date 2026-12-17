// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Smoothing (research R16): one-pole low-passes that keep their value per call site.

#include <nota/math/Constants.h>
#include "intrinsics/IntrinsicRegistry.h"

#include <cmath>

namespace nota::customdevice {

namespace {

void onePole(const double* in, double* out, double* s, const IntrinsicContext& ctx) noexcept {
    const double hz = in[1] > 0.0 ? in[1] : 0.0;
    const double a = std::exp(-nota::math::tau<double> * hz / ctx.sampleRate);
    s[0] = in[0] + a * (s[0] - in[0]);
    out[0] = s[0];
}
void smooth(const double* in, double* out, double* s, const IntrinsicContext& ctx) noexcept {
    // s[0] the value, s[1] the ms the coefficient in s[2] was made for (exp only when it changes).
    const double ms = in[1] > 0.01 ? in[1] : 0.01;
    if (ms != s[1]) {
        s[1] = ms;
        s[2] = std::exp(-1000.0 / (ms * ctx.sampleRate));
    }
    s[0] = in[0] + s[2] * (s[0] - in[0]);
    out[0] = s[0];
}

} // namespace

void registerSmoothing(IntrinsicRegistry& r) {
    r.add("smoothing", "onePole", {{"x"}, {"hz"}}, 1, 1, 4, onePole, "A one-pole low-pass at hz.");
    r.add("smoothing", "smooth", {{"x"}, {"ms", 20.0, true}}, 1, 3, 4, smooth,
        "Glide to x over about ms milliseconds: a click-free value.");
}

} // namespace nota::customdevice
