// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Nota Transient parameters (specs/151 contracts/parameters.md). The order is the saved
// layout and the automation index: append only. Values are in their own units.
#pragma once
#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::devices::transient {
enum Param : int32_t {
    Attack,    // −100…100 %
    Sustain,   // −100…100 %
    Speed,     // 1…50 ms: how long an onset counts as attack
    Release,   // 20…1000 ms: how long the detector remembers a level
    Focus,     // 0 Full, 1 Low, 2 High
    Split,     // 60…8000 Hz, Focus Low / High only
    KeyHp,     // 20…2000 Hz, 20 = off
    KeySlope,  // 0 = 12 dB/oct, 1 = 24 dB/oct
    Listen,    // output the filtered key
    Gain,      // −18…18 dB
    Clip,      // soft clip after Gain
    DryWet,    // 0…100 %
    View,      // card size, not sound: 0 = L, 1 = S
    Rise,      // 0…20 ms: how long the attack gain takes to come in (research R10)
    Lookahead, // delay the sound kLookaheadMs and start the attack ramp early by Rise
    Count
};

struct Spec {
    const char* name;
    float min;
    float max;
    float initial;
    int32_t steps; // 0 = continuous, else the number of discrete values
};

inline constexpr std::array<Spec, Count> specs{{
    {"Attack", -100.0f, 100.0f, 0.0f, 0},
    {"Sustain", -100.0f, 100.0f, 0.0f, 0},
    {"Speed", 1.0f, 50.0f, 10.0f, 0},
    {"Release", 20.0f, 1000.0f, 150.0f, 0},
    {"Focus", 0.0f, 2.0f, 0.0f, 3},
    {"Split", 60.0f, 8000.0f, 250.0f, 0},
    {"Key HP", 20.0f, 2000.0f, 20.0f, 0},
    {"Key Slope", 0.0f, 1.0f, 1.0f, 2},
    {"Listen", 0.0f, 1.0f, 0.0f, 2},
    {"Gain", -18.0f, 18.0f, 0.0f, 0},
    {"Clip", 0.0f, 1.0f, 0.0f, 2},
    {"Dry/Wet", 0.0f, 100.0f, 100.0f, 0},
    {"View", 0.0f, 1.0f, 0.0f, 2},
    {"Rise", 0.0f, 20.0f, 0.0f, 0},
    {"Lookahead", 0.0f, 1.0f, 0.0f, 2},
}};

enum class FocusMode : int32_t { Full = 0, Low = 1, High = 2 };

inline constexpr float kKeyHpOff = 20.5f;    // at or below this the key high-pass is bypassed
inline constexpr float kLookaheadMs = 20.0f; // the Lookahead delay: covers the whole Rise range

inline const Spec& spec(int32_t i) {
    return specs[static_cast<std::size_t>(i)];
}

// Clamps to the range, rounds a discrete parameter, and puts a non-finite value back to
// the default.
inline float sanitize(int32_t i, float v) {
    const Spec& s = spec(i);
    if (!std::isfinite(v)) return s.initial;
    const float c = std::clamp(v, s.min, s.max);
    return s.steps > 0 ? std::round(c) : c;
}

inline FocusMode focusOf(float v) {
    return static_cast<FocusMode>(std::clamp(static_cast<int32_t>(std::lround(v)), 0, 2));
}

inline bool isOn(float v) {
    return v >= 0.5f;
}
} // namespace nota::devices::transient
