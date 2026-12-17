// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Dynamics helpers (research R16): an envelope follower and sample-and-hold.

#include "intrinsics/IntrinsicRegistry.h"

#include <cmath>

namespace nota::customdevice {

namespace {

double coefficient(double ms, double sr) noexcept {
    return std::exp(-1000.0 / ((ms > 0.01 ? ms : 0.01) * sr));
}

void envelopeFollower(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    const double a = std::fabs(in[0]);
    const double k = a > s[0] ? coefficient(in[1], c.sampleRate) : coefficient(in[2], c.sampleRate);
    s[0] = a + k * (s[0] - a);
    out[0] = s[0];
}
void sampleAndHold(const double* in, double* out, double* s, const IntrinsicContext&) noexcept {
    if (in[1] > 0.5 && s[1] <= 0.5) s[0] = in[0];
    s[1] = in[1];
    out[0] = s[0];
}

} // namespace

void registerDynamics(IntrinsicRegistry& r) {
    r.add("dynamics", "envelopeFollower", {{"x"}, {"attackMs", 5.0, true}, {"releaseMs", 100.0, true}}, 1, 1, 6,
        envelopeFollower, "The level of x, rising over attackMs and falling over releaseMs.");
    r.add("dynamics", "sampleAndHold", {{"x"}, {"trigger"}}, 1, 2, 3, sampleAndHold,
        "Hold x each time trigger rises above 0.5.");
}

} // namespace nota::customdevice
