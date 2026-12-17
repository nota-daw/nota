// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Verifier — proves a parsed program safe to run on the audio thread before any memory is
// given to it (contracts/device-program.md § Verification): every operand in range, every
// jump forward and inside its block, every loop bounded, every call to a known intrinsic
// with the right shape, entry points fitting the kind, and the static cost and memory under
// the caps. A program that passes can run with no bounds checks and always terminates.

#pragma once

#include "program/Format.h"

namespace nota::customdevice {

struct VerifiedLayout {
    uint32_t siteSlots = 0;    // f64 slots for intrinsic call-site state, after device state
    uint32_t maxRegisters = 0; // the largest register file any entry needs
    int64_t bufferSamples = 0; // f32 samples for every buffer and table, all channels
    int64_t costPerSample = 0; // the process entry's bound
};

/// The samples a buffer needs at `sampleRate`.
int64_t bufferLength(const BufferDef& b, double sampleRate) noexcept;

/// Verify `img` for `sampleRate`. False with `error` (and its code offset) when it is refused.
bool verifyProgram(const ProgramImage& img, double sampleRate, VerifiedLayout& layout, LoadError& error);

} // namespace nota::customdevice
