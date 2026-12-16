// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SoundFontRegions — flattens an SF2 preset (preset zones → instrument zones → samples) into
// a list of regions the instrument can play directly: one sample on a key × velocity
// rectangle with its tuning, level, pan, loop and volume envelope already resolved. Doing the
// SF2 inheritance rules once, off the audio thread, keeps note-on to a short scan of the
// regions that cover the key.
//
// What is honoured and what is ignored is listed in specs/134-soundfont-instruments/research.md
// (R5): modulators, LFOs, the modulation envelope and the filter are out of scope.

#pragma once

#include "instruments/soundfont/Sf2Reader.h"

#include <array>
#include <cstdint>
#include <string>
#include <vector>

namespace nota::soundfont {

// A volume envelope in SF2 units, resolved per note at note-on (the key-dependent hold and
// decay need the key).
struct EnvSpec {
    int32_t delayTc = -12000, attackTc = -12000, holdTc = -12000, decayTc = -12000, releaseTc = -12000;
    int32_t keyToHold = 0, keyToDecay = 0; // timecents per key away from 60
    int32_t sustainCb = 0;                 // attenuation of the sustain level, 0 … 1440 cB
};

struct Region {
    int32_t keyLo = 0, keyHi = 127, velLo = 0, velHi = 127;
    int32_t sample = -1;
    int64_t start = 0, end = 0, loopStart = 0, loopEnd = 0; // frames into the sample data
    int32_t loopMode = 0;                                   // 0 none · 1 continuous · 3 until release
    int32_t rootKey = 60;
    int32_t fixedKey = -1, fixedVel = -1; // SF2 "keynum" / "velocity" overrides (−1 = off)
    float tuneCents = 0.0f;               // coarse × 100 + fine + the sample's pitch correction
    float scaleTuning = 100.0f;           // cents per key
    float attenCb = 0.0f;                 // initial attenuation, centibels
    float pan = 0.0f;                     // −1 … +1
    int32_t exclusiveClass = 0;
    float sampleRate = 44100.0f;
    EnvSpec env;
};

struct PresetRegions {
    std::string name;
    int32_t bank = 0, program = 0;
    std::vector<Region> regions;
    std::vector<uint16_t> keyList;        // region indices, grouped by key
    std::array<uint32_t, 129> keyStart{}; // key k's regions: keyList[keyStart[k] … keyStart[k+1])
    EnvSpec representative;               // the first region at key 60, velocity 100
    int32_t ignoredGenerators = 0;        // modulation / filter generators present (debug only)
};

// Every playable preset of `f`, sorted by bank then program. Presets with no playable region
// are dropped. Never throws on file contents (indices were checked by readSf2).
std::vector<PresetRegions> buildPresets(const Sf2File& f);

// Seconds from SF2 timecents, clamped to 1 ms … 100 s.
double timecentsToSeconds(int32_t tc);
// How long a zone's decay takes to reach its sustain level, in seconds, for a key. SF2 gives the
// decay as the time a fall of 100 dB would take; it stops at the sustain level, so the time to
// get there is that share of it (0 when the zone sustains at full level).
double decayToSustainSeconds(const EnvSpec& e, int32_t key);

} // namespace nota::soundfont
