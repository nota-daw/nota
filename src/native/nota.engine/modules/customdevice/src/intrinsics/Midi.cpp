// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MIDI helpers (specs/127 step 5, T112): seeded random numbers, scale quantising, chord notes
// and counters. Tempo conversions (beats() in a script) are instructions over the transport
// values, not intrinsics: a kernel does not see the tempo.

#include "intrinsics/IntrinsicRegistry.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>

namespace nota::customdevice {

namespace {

// Semitone steps of each scale, from the root; a scale with fewer than 7 notes repeats its top.
constexpr std::array<std::array<int, 7>, 8> kScales{{
    {0, 2, 4, 5, 7, 9, 11},   // major
    {0, 2, 3, 5, 7, 8, 10},   // minor
    {0, 2, 3, 5, 7, 9, 10},   // dorian
    {0, 2, 4, 5, 7, 9, 10},   // mixolydian
    {0, 2, 4, 7, 9, 9, 9},    // major pentatonic
    {0, 3, 5, 7, 10, 10, 10}, // minor pentatonic
    {0, 2, 3, 5, 7, 8, 11},   // harmonic minor
    {0, 0, 0, 0, 0, 0, 0},    // chromatic (every note)
}};

// Intervals of each chord, from its root.
constexpr std::array<std::array<int, 4>, 8> kChords{{
    {0, 4, 7, 12},   // major
    {0, 3, 7, 12},   // minor
    {0, 5, 7, 12},   // sus4
    {0, 4, 7, 11},   // major 7
    {0, 3, 7, 10},   // minor 7
    {0, 4, 7, 10},   // dominant 7
    {0, 12, 24, 36}, // octaves
    {0, 7, 12, 19},  // fifths
}};

// A script value as a whole number within ±limit (not finite: 0), so the integer arithmetic
// that follows cannot overflow, whatever the script passes.
int boundedInt(double v, double limit) noexcept {
    return std::isfinite(v) ? static_cast<int>(std::lround(std::clamp(v, -limit, limit))) : 0;
}

int clampIndex(double v, int n) noexcept {
    const int i = boundedInt(v, static_cast<double>(n));
    return i < 0 ? 0 : i >= n ? n - 1 : i;
}

int wrap12(int x) noexcept {
    const int m = x % 12;
    return m < 0 ? m + 12 : m;
}

// A uniform number in [0, 1) from a seeded xorshift kept in the call site's state. State 0 is
// "not started": the first call seeds it, so a device gives the same sequence after a reset.
void random(const double* in, double* out, double* state, const IntrinsicContext&) noexcept {
    auto s = static_cast<uint32_t>(state[0]);
    if (s == 0) {
        const double seed = std::isfinite(in[0]) ? std::fabs(in[0]) : 0.0;
        s = static_cast<uint32_t>(std::fmod(seed, 4294967296.0)) * 2654435761u + 0x9E3779B9u;
        if (s == 0) s = 1;
    }
    s ^= s << 13;
    s ^= s >> 17;
    s ^= s << 5;
    state[0] = static_cast<double>(s);
    out[0] = static_cast<double>(s >> 8) / 16777216.0;
}

bool inScale(const std::array<int, 7>& scale, int degree) noexcept {
    for (int step : scale)
        if (step == degree) return true;
    return false;
}

void quantize(const double* in, double* out, double*, const IntrinsicContext&) noexcept {
    if (!std::isfinite(in[0])) {
        out[0] = 0.0;
        return;
    }
    const int pitch = boundedInt(in[0], 1e6);
    const int root = wrap12(boundedInt(in[1], 1e6));
    const int which = clampIndex(in[2], static_cast<int>(kScales.size()));
    if (which == 7) { // chromatic: every note is in it
        out[0] = pitch;
        return;
    }
    const auto& scale = kScales[static_cast<size_t>(which)];
    // The nearest scale note; a tie goes down. Every scale has a note within 6 semitones.
    for (int d = 0; d <= 6; ++d) {
        if (inScale(scale, wrap12(pitch - d - root))) {
            out[0] = pitch - d;
            return;
        }
        if (inScale(scale, wrap12(pitch + d - root))) {
            out[0] = pitch + d;
            return;
        }
    }
    out[0] = pitch;
}

void chordNote(const double* in, double* out, double*, const IntrinsicContext&) noexcept {
    const auto& chord = kChords[static_cast<size_t>(clampIndex(in[1], static_cast<int>(kChords.size())))];
    const int index = boundedInt(in[2], 4096.0);
    const int octave = index >= 0 ? index / 4 : -((-index + 3) / 4);
    const int k = index - octave * 4;
    out[0] = (std::isfinite(in[0]) ? std::round(in[0]) : 0.0) + chord[static_cast<size_t>(k)] + 12.0 * octave;
}

// 0, 1, … length − 1, 0, …: the value before this call's step.
void counter(const double* in, double* out, double* state, const IntrinsicContext&) noexcept {
    const double length = std::isfinite(in[0]) && in[0] >= 1.0 ? std::floor(in[0]) : 1.0;
    double n = state[0];
    if (!(n >= 0.0 && n < length)) n = 0.0;
    out[0] = n;
    state[0] = n + 1.0 >= length ? 0.0 : n + 1.0;
}

} // namespace

void registerMidi(IntrinsicRegistry& r) {
    r.add("midi", "random", {{"seed", 0.0, true}}, 1, 1, 4, random,
        "A random number from 0 to 1; the same seed gives the same sequence after a reset.", Rate::Event);
    r.add("midi", "quantize", {{"pitch"}, {"root", 0.0, true}, {"scale", 0.0, true}}, 1, 0, 8, quantize,
        "The nearest note of a scale (0 major, 1 minor, 2 dorian, 3 mixolydian, 4 major pentatonic, "
        "5 minor pentatonic, 6 harmonic minor, 7 chromatic) on root (0 = C).",
        Rate::Event);
    r.add("midi", "chordNote", {{"pitch"}, {"chord", 0.0, true}, {"index", 0.0, true}}, 1, 0, 2, chordNote,
        "The index-th note of a chord on pitch (0 major, 1 minor, 2 sus4, 3 major 7, 4 minor 7, 5 dominant 7, "
        "6 octaves, 7 fifths); past the fourth note it goes up an octave.",
        Rate::Event);
    r.add("midi", "counter", {{"length", 4.0, true}}, 1, 1, 2, counter,
        "Counts 0, 1 … length − 1 and starts again, one step per call.", Rate::Event);
}

} // namespace nota::customdevice
