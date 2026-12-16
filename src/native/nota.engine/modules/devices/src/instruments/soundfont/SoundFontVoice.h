// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SoundFontVoice — one sounding region: a 4-point Hermite read head over the bank's samples,
// the region's loop (continuous, or until the key is released), and its SF2 volume envelope
// (delay, attack, hold, decay, sustain, release) with the card's time and sustain
// adjustments applied. A voice copies its region, so a preset change never pulls data from
// under a note that is still ringing (research R7).
//
// Audio thread only. No allocation, no locks.

#pragma once

#include "instruments/soundfont/SoundFontBank.h"
#include "instruments/soundfont/SoundFontRegions.h"

#include <cstdint>

namespace nota::soundfont {

// The card's adjustments, read once per note (release scale again at note-off).
struct EnvAdjust {
    double attack = 1.0, release = 1.0; // time multipliers on each zone's own times
    // Decay is the time to reach the sustain level: a multiplier on each zone's own time to get
    // there, or (decay < 0, or a zone that has none) decaySeconds for every zone.
    double decay = 1.0, decaySeconds = 0.0;
    double sustainScale = 1.0;  // multiplier on each zone's sustain level
    double sustainLevel = -1.0; // >= 0: every zone sustains at this level
};

class SoundFontVoice {
  public:
    enum class Stage : int32_t { Delay = 0, Attack, Hold, Decay, Sustain, Release, Off };

    bool active() const noexcept { return active_; }
    bool held() const noexcept { return held_; }
    bool releasing() const noexcept { return stage_ == Stage::Release; }
    bool fading() const noexcept { return kill_ > 0; }
    int32_t key() const noexcept { return key_; }
    int32_t exclusiveClass() const noexcept { return region_.exclusiveClass; }
    uint64_t age() const noexcept { return age_; }
    const SoundFontBank* bank() const noexcept { return bank_; }
    float loudness() const noexcept { return static_cast<float>(env_) * gain_; }
    Stage stage() const noexcept { return stage_; }
    float stageProgress() const noexcept;

    void start(const Region& r, const SoundFontBank& bank, int32_t key, int32_t velocity, const EnvAdjust& adj,
        double sampleRate, uint64_t age) noexcept;
    // Key up (the engine already holds keys while the sustain pedal is down).
    void release(double releaseScale) noexcept;
    // The card's envelope changed while the note plays: new rates and sustain level from here on.
    void update(const EnvAdjust& adj) noexcept;
    // A short fade to silence (voice steal, exclusive class).
    void fade(int32_t samples) noexcept;
    void stop() noexcept { active_ = false; }

    // Adds `frames` stereo frames to `out`. `semis` is the instrument-wide pitch offset
    // (transpose, fine, bend); gl0/gr0 → gl1/gr1 the output gains, ramped across the block.
    void render(float* out, int32_t frames, double semis, float gl0, float gr0, float gl1, float gr1) noexcept;

  private:
    float read(double pos) const noexcept;
    int64_t wrap(int64_t i) const noexcept;
    void stepEnvelope() noexcept;
    // Sets the envelope rates and sustain level from the zone and the card; returns the attack in samples.
    double applyEnvelope(const EnvAdjust& adj) noexcept;

    bool active_ = false, held_ = false;
    int32_t key_ = 0;
    uint64_t age_ = 0;
    const SoundFontBank* bank_ = nullptr;
    Region region_{};
    double sr_ = 48000.0;
    double pos_ = 0.0;
    float gain_ = 1.0f, panL_ = 0.7071f, panR_ = 0.7071f;
    // Envelope.
    Stage stage_ = Stage::Off;
    double env_ = 0.0;
    double stageLeft_ = 0.0, stageLen_ = 1.0; // samples, for Delay / Attack / Hold
    double holdSamples_ = 0.0;
    double attackInc_ = 1.0, decayCoef_ = 0.0, releaseCoef_ = 0.0, sustain_ = 1.0, glide_ = 0.0;
    int32_t kill_ = 0, killLen_ = 1;
};

} // namespace nota::soundfont
