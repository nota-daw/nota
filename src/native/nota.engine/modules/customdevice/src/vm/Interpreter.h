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

/// Where `send` puts an event record (MIDI programs). Real-time safe; never allocates.
using EventSink = void (*)(void* user, const double* record) noexcept;

/// What one call sees: inputs, outputs, parameter values, the transport, and for a MIDI
/// program the event it handles and where its sends go.
struct Frame {
    const double* params = nullptr; // display value per slot (the target, not smoothed)
    double in[4] = {0, 0, 0, 0};    // left, right, sidechain left, sidechain right
    double out[2] = {0, 0};
    double globals[static_cast<int>(Global::Count)] = {};
    double event[kEventFields] = {};
    EventSink send = nullptr;
    void* sendUser = nullptr;
    double* siteState = nullptr; // an instrument voice's own call-site state; null: the program's
    double* voice = nullptr;     // an instrument voice's state (ldv / stv)
    IntrinsicContext intrinsics;
};

/// Samples one chunk call covers (research R22: dispatch paid once per chunk, not per sample).
inline constexpr int32_t kChunk = 32;

/// What a chunk call sees: kChunk samples of every per-sample input, one value of the rest.
struct ChunkFrame {
    int32_t n = 0;                    // samples in this chunk, 1..kChunk
    const double* params = nullptr;   // display value per slot (the target, not smoothed)
    const double* smoothed = nullptr; // per slot: kChunk smoothed values (slot * kChunk + i)
    const double* in[4] = {};         // kChunk samples each: left, right, sidechain left, right
    double* out[2] = {};              // kChunk samples each
    const double* beat = nullptr;     // kChunk values: the playhead at each sample
    double globals[static_cast<int>(Global::Count)] = {};
    double event[kEventFields] = {}; // an instrument voice's note, the same for the whole chunk
    double* siteState = nullptr;     // an instrument voice's own call-site state; null: the program's
    const double* voice = nullptr;   // an instrument voice's state (read only in a chunk)
    IntrinsicContext intrinsics;
};

/// Whether `entry` can run a chunk at a time: nothing in it carries from one sample to the
/// next except through call-site state (no state stores, buffers, jumps or sends).
bool chunkable(const ProgramImage& image, const EntryDef& entry) noexcept;

/// Run `entry` for the chunk's n samples, each register holding kChunk values. Same budget
/// rule as runEntry, charged once per chunk.
bool runEntryChunk(
    LoadedProgram& program, const EntryDef& entry, ChunkFrame& frame, int64_t& budget, int32_t& faultAt) noexcept;

/// Run `entry` once. Each straight run of instructions takes its length from `budget`;
/// false, with the instruction's offset in `faultAt`, when it runs out.
bool runEntry(LoadedProgram& program, const EntryDef& entry, Frame& frame, int64_t& budget, int32_t& faultAt) noexcept;

} // namespace nota::customdevice
