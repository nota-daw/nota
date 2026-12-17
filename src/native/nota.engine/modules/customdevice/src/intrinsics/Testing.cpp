// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Test-only intrinsics: listed and accepted only with NOTA_CUSTOM_TEST_INTRINSICS=1, so the
// smoke test can make a device miss a block on purpose (T082). Never part of a user program.

#include "intrinsics/IntrinsicRegistry.h"

#include <chrono>

namespace nota::customdevice {

namespace {

void spin(const double* in, double* out, double*, const IntrinsicContext&) noexcept {
    const auto until = std::chrono::steady_clock::now() + std::chrono::duration<double, std::milli>(in[0]);
    while (std::chrono::steady_clock::now() < until) {}
    out[0] = 0.0;
}

} // namespace

void registerTesting(IntrinsicRegistry& r) {
    r.add("testing", "spin", {{"ms"}}, 1, 0, 1, spin, "Busy-wait for ms milliseconds (tests only).", Rate::Any, true);
}

} // namespace nota::customdevice
