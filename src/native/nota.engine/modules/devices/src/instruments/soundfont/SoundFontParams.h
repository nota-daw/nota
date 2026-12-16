// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SoundFontParams — the SoundFont instrument's controls (contracts/state-blob.md): stable
// ids, display names, defaults and the maps from the normalized 0..1 value to musical units.
// The order is the persisted state layout and is APPEND-ONLY. The managed SoundFontModel
// mirrors these maps for the card's readouts.
//
// The envelope controls are absolute: Attack, Decay and Release a time from 0 to 3 s on a log
// scale, Sustain a level. They start at the file's own values for the preset (its representative
// zone), and every zone's envelope follows them in proportion (FR-018): untouched, the
// instrument sounds exactly as the file defines.

#pragma once

#include <cstdint>

namespace nota::soundfont {

enum Param : int32_t { Volume = 0, Pan, Transpose, Fine, Attack, Decay, Sustain, Release, kNumParams };

const char* paramId(int32_t i);
const char* paramName(int32_t i);
float paramDefault(int32_t i);
int32_t paramIndexOf(const char* id);

// Linear gain: 2·v² — 0.7071 is unity, 1.0 is +6 dB.
double volumeGain(float v);
// −1 … +1.
double panOf(float v);
// Semitones −24 … +24 (whole steps).
double transposeSemis(float v);
// Cents −100 … +100.
double fineCents(float v);
// Attack / decay / release time in seconds: 0 … 3 s, log (3001^v − 1) / 1000.
double timeSeconds(float v);
// The control value for a time in seconds (timeSeconds inverted).
float timeValue(double seconds);
// The Sustain control is the sustain level itself (0..1 amplitude).
inline double sustainOf(float v) {
    return v < 0.0f ? 0.0 : v > 1.0f ? 1.0 : v;
}

} // namespace nota::soundfont
