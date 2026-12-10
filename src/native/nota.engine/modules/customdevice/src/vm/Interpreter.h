// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Interpreter — runs one entry point of a verified program (research R14): a register
// machine over f64 with a switch the compiler turns into a jump table. The verifier has
// already bounded every operand, jump and loop, so the loop below checks nothing but a
// backstop budget; when the budget runs out the entry stops and reports where (fault 5).

#pragma once

#include "intrinsics/IntrinsicRegistry.h"
#include "program/Format.h"

#include <cstdint>

namespace nota::customdevice {

class LoadedProgram;

/// What one call sees: inputs, outputs, parameter values, the transport.
struct Frame {
    const double* params = nullptr; // display value per slot (the target, not smoothed)
    double in[4] = {0, 0, 0, 0};    // left, right, sidechain left, sidechain right
    double out[2] = {0, 0};
    double globals[static_cast<int>(Global::Count)] = {};
    IntrinsicContext intrinsics;
};

/// Run `entry` once. Each executed instruction takes one from `budget`; false, with the
/// instruction's offset in `faultAt`, when it runs out.
bool runEntry(LoadedProgram& program, const EntryDef& entry, Frame& frame, int64_t& budget, int32_t& faultAt) noexcept;

} // namespace nota::customdevice
