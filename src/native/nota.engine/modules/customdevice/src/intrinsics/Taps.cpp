// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Scope and meter taps (research R16): a value sent to a tap the card reads (tap_read).
// They pass their input through, so a tap can sit inside an expression.

#include "intrinsics/IntrinsicRegistry.h"

namespace nota::customdevice {

namespace {

void tap(const double* in, double* out, double*, const IntrinsicContext& c) noexcept {
    if (c.tapWrite != nullptr) c.tapWrite(c.tapUser, static_cast<int32_t>(in[1]), static_cast<float>(in[0]));
    out[0] = in[0];
}

} // namespace

void registerTaps(IntrinsicRegistry& r) {
    r.add("taps", "scope", {{"x"}, {"tap", 0.0, true}}, 1, 0, 2, tap, "Show x on the card's scope; returns x.");
    r.add(
        "taps", "meter", {{"x"}, {"tap", 1.0, true}}, 1, 0, 2, tap, "Show the level of x on a card meter; returns x.");
}

} // namespace nota::customdevice
