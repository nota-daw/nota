// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The cycle LFO, Random and Steps share (specs/170): where they are in it, and what they give there.

#pragma once

#include "automation/Modulation.h"

#include <cstdint>

namespace nota::detail {

struct CycleStep {
    double beat = 0.0, time = 0.0; // the song position
    double seconds = 0.0;          // since the last step
    double beatsPerSecond = 2.0;
    int32_t notes = 0;     // note-ons the track has seen
    bool jumped = false;   // the transport started, moved or wrapped
    bool started = false;  // it started or moved, and did not just wrap
    bool offline = false;  // an export or freeze
    bool settling = false; // read again at the same place: nothing moves on
};

// Work out one control step and leave it in the modulator's state.
void runCycle(const Modulator& mod, const CycleStep& step);

// The output for a position in the song, for a modulator no render has run yet.
float cycleAt(const Modulator& mod, const CycleStep& step);

// Phase as a share of a full turn, whatever unit it is set in.
float phaseTurn(const Modulator& mod, double beatsPerSecond);

// Sets Phase from a share of a turn, and the time it stands for when it is kept as one.
void setPhaseTurn(const Modulator& mod, float share, double beatsPerSecond);

// How many cycles the graph shows at once: one, or several where each has a value of its own.
double previewCycles(const Modulator& mod);

// The raw value (-1..1) at a place in the cycle, as the graph draws it. Steps between its pulses are 0.
float previewAt(const Modulator& mod, double place, int32_t warps, double beatsPerSecond, LfoSmoothed& smoothed);

// A random value, -1..1, that stays the same for a seed and a step.
float randomAt(int32_t seed, int64_t step);

} // namespace nota::detail
