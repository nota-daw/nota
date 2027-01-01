// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A modulator's fields by number, the range of each, and which a cable can move (specs/170).

#pragma once

#include <array>
#include <cstdint>
#include <optional>

namespace nota::detail {

struct Modulator;

// Field selector for the generic modulator get/set (keeps the C ABI small). Numbers are saved and
// used by cables: append only.
enum class ModField : int32_t {
    Waveform = 0,
    TempoSync = 1,
    RateHz = 2, // also names Rate, in either unit, as a cable's target
    RateSyncBeats = 3,
    Depth = 4,
    Phase = 5,
    Attack = 6,
    Release = 7, // env follower + ADSR (ms)
    Decay = 8,
    Sustain = 9, // ADSR
    InputA = 10,
    InputB = 11,
    MathOffset = 12, // Math (op = Waveform field; gain = Depth field)
    // Scope view settings (specs/047): read by the UI only; the engine just stores them.
    ScopeWindowMs = 13,    // 50..8000 ms
    ScopeSync = 14,        // 1 = the window is ScopeWindowBeats at the tempo
    ScopeWindowBeats = 15, // 0.25..32 beats
    ScopeZoom = 16,        // 1, 2, 4 or 8
    ScopeTrigger = 17,     // 0 free · 1 rising edge through 0
    ScopeHeight = 18,      // trace height in the node, 76..320 px
    // The cycle of LFO, Random and Steps (specs/170); units and values as in ModulatorSettings.
    RateUnit = 19,
    PhaseUnit = 20,
    PhaseBeats = 21,
    PhaseMs = 22,
    Retrigger = 23,
    Min = 24,
    Max = 25,
    SlideAfter = 26,
    SlideAfterUnit = 27,
    SlideBefore = 28,
    SlideBeforeUnit = 29,
    StepCount = 30,
    StepMode = 31,
    GateLength = 32,
    WavePosition = 33,
    Seed = 34,
    WarpAmount = 40, // 40..55: one for each warp
};
inline constexpr int32_t kFirstCycleField = 19, kModFieldCount = 56;
inline constexpr float kSlideMaxBeats = 4.0f, kSlideMaxMs = 2000.0f;

struct CycleFieldSpec {
    float initial, min, max;
    bool whole;
};
CycleFieldSpec cycleField(int32_t field);

struct ModulationRange {
    float min = 0.0f, max = 1.0f;
};
// The range a cable into the field works in; nothing when the field takes no cable. Rate's is the
// log scale of rateToShare, so one cable acts alike at any speed and in either unit.
std::optional<ModulationRange> modulationRange(const Modulator& mod, int32_t field);

float rateToShare(bool synced, float rate);
float shareToRate(bool synced, float share);

} // namespace nota::detail
