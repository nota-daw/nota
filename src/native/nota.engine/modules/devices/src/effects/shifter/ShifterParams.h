// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Project and automation slots are append-only. Pitch and Hz settings survive mode changes.
#pragma once
#include <array>
#include <cmath>
#include <cstdint>
#include <cstddef>

namespace nota::devices::shifter {
enum Param : int32_t {
    Mode,
    Coarse,
    Fine,
    Frequency,
    FineHz,
    Wide,
    Window,
    Delay,
    DelaySync,
    Time,
    Division,
    Feedback,
    Tone,
    Wave,
    Sync,
    Rate,
    Beat,
    Depth,
    DepthHz,
    Duty,
    SpinMode,
    Phase,
    Spin,
    Width,
    Offset,
    Envelope,
    Attack,
    Release,
    EnvAmount,
    EnvHz,
    Drive,
    Gain,
    Wet,
    Midi,
    Glide,
    Bend,
    View,
    Count
};
struct Slot {
    const char* name;
    float initial;
};
inline constexpr std::array<Slot, Count> slots{{{"Mode", 0}, {"Coarse", .5f}, {"Fine", .5f}, {"Frequency", .5f},
    {"Fine Hz", .5f}, {"Wide", 0}, {"Window", .4f}, {"Delay", 0}, {"Delay sync", 0}, {"Time", .7264f},
    {"Division", .5f}, {"Feedback", .3f}, {"Tone", 1}, {"Waveform", 0}, {"Sync", 0}, {"Rate", .5f}, {"Beat", .5f},
    {"LFO amount", 0}, {"LFO Hz", 0}, {"Duty", .5f}, {"Spin mode", 0}, {"Phase", .5f}, {"Spin", .1f}, {"Width", .5f},
    {"Offset", 0}, {"Envelope", 0}, {"Attack", .4445f}, {"Release", .5752575f}, {"Env amount", .5f}, {"Env Hz", .5f},
    {"Drive", 0}, {"Gain", .2f}, {"Dry/Wet", 1}, {"MIDI", 0}, {"Glide", 0}, {"PB", 2.f / 24}, {"View", 0}}};
using Values = std::array<float, Count>;
inline float bipolar(float v) {
    return 2 * v - 1;
}
inline float signedSquare(float v) {
    const float x = bipolar(v);
    return x * std::abs(x);
}
inline double beats(float v) {
    constexpr std::array<double, 13> divisions{.125, 1. / 6, .25, 1. / 3, .375, .5, 1., 1.5, 2., 2.5, 3., 3.5, 4.};
    return divisions[static_cast<std::size_t>(std::lround(12 * v))];
}
} // namespace nota::devices::shifter
