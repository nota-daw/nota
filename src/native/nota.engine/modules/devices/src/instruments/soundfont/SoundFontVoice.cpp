// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Envelope units follow SF2 2.04 § 8.1.3: times in timecents, the sustain level as an
// attenuation in centibels. Release falls exponentially, reaching −100 dB in its stated time (the
// format's definition); decay falls the same way at the file's rate, which the card states as the
// time to reach the sustain level (decayToSustainSeconds); attack rises linearly. Level and velocity: the
// initial attenuation uses the 0.4 factor most players apply (research R5) and velocity maps
// to gain as (v/127)², the common reading of the format's default velocity modulator.

#include "instruments/soundfont/SoundFontVoice.h"

#include "instruments/soundfont/SoundFontParams.h"

#include <nota/math/Constants.h>

#include <algorithm>
#include <cmath>

namespace nota::soundfont {

namespace {
constexpr double kFloor = 1e-5; // −100 dB: where decay / release end
// Playback speed bounds: past these a voice is inaudible or aliasing noise anyway, and a
// finite step keeps the loop wrap bounded whatever the file says (malformed tuning).
constexpr double kMaxStep = 64.0;

double coefFor(double seconds, double sr) {
    return std::exp(std::log(kFloor) / std::max(1.0, seconds * sr));
}
// An SF2 delay / hold at the format's minimum (−12000 tc ≈ 1 ms) means "none".
double optionalSeconds(int32_t tc) {
    return tc <= -12000 ? 0.0 : timecentsToSeconds(tc);
}
} // namespace

void SoundFontVoice::start(const Region& r, const SoundFontBank& bank, int32_t key, int32_t velocity,
    const EnvAdjust& adj, double sampleRate, uint64_t age) noexcept {
    region_ = r;
    bank_ = &bank;
    sr_ = sampleRate > 0 ? sampleRate : 48000.0;
    key_ = key;
    age_ = age;
    active_ = held_ = true;
    kill_ = 0;
    pos_ = static_cast<double>(r.start);

    const int32_t vel = r.fixedVel >= 0 ? r.fixedVel : velocity;
    const double v = std::clamp(vel, 1, 127) / 127.0;
    gain_ = static_cast<float>(v * v * std::pow(10.0, -r.attenCb * 0.4 / 200.0));
    const double angle = (std::clamp(r.pan, -1.0f, 1.0f) + 1.0) * math::pi<double> / 4.0;
    panL_ = static_cast<float>(std::cos(angle));
    panR_ = static_cast<float>(std::sin(angle));

    const int32_t k = r.fixedKey >= 0 ? r.fixedKey : key;
    const EnvSpec& e = r.env;
    const double delay = optionalSeconds(e.delayTc) * sr_;
    const double attack = applyEnvelope(adj);
    env_ = 0.0;
    stage_ = delay >= 1.0 ? Stage::Delay : Stage::Attack;
    stageLeft_ = stageLen_ = delay >= 1.0 ? delay : std::max(1.0, attack);
    // The hold is kept for after the attack (stageLeft_ is reused per stage).
    const double hold = optionalSeconds(e.holdTc + e.keyToHold * (60 - k)) * sr_;
    holdSamples_ = hold;
}

double SoundFontVoice::applyEnvelope(const EnvAdjust& adj) noexcept {
    const int32_t k = region_.fixedKey >= 0 ? region_.fixedKey : key_;
    const EnvSpec& e = region_.env;
    const double attack = timecentsToSeconds(e.attackTc) * adj.attack * sr_;
    attackInc_ = 1.0 / std::max(1.0, attack);
    sustain_ = adj.sustainLevel >= 0.0 ? adj.sustainLevel
                                       : std::min(1.0, std::pow(10.0, -e.sustainCb / 200.0) * adj.sustainScale);
    // Decay falls from full level to the sustain level in the adjusted time, whatever that level is.
    const double own = decayToSustainSeconds(e, k);
    const double decay = adj.decay >= 0.0 && own > 1e-6 ? own * adj.decay : adj.decaySeconds;
    decayCoef_ = sustain_ >= 1.0 ? 1.0 : std::exp(std::log(std::max(sustain_, kFloor)) / std::max(1.0, decay * sr_));
    releaseCoef_ = coefFor(timecentsToSeconds(e.releaseTc) * adj.release, sr_);
    // About 5 ms: how fast a held note follows a changed sustain level.
    glide_ = 1.0 - std::exp(-1.0 / (0.005 * sr_));
    return attack;
}

void SoundFontVoice::update(const EnvAdjust& adj) noexcept {
    if (!active_) return;
    // The stage and level carry on; only the rates and the sustain level change.
    applyEnvelope(adj);
    // A lowered level is reached by decaying to it; a raised one (also mid-decay) by the glide.
    if (stage_ == Stage::Sustain && sustain_ < env_) stage_ = Stage::Decay;
    else if (stage_ == Stage::Decay && sustain_ >= env_)
        stage_ = Stage::Sustain;
}

float SoundFontVoice::stageProgress() const noexcept {
    switch (stage_) {
    case Stage::Delay:
    case Stage::Hold: return static_cast<float>(1.0 - stageLeft_ / std::max(1.0, stageLen_));
    case Stage::Attack: return static_cast<float>(env_);
    case Stage::Decay: return static_cast<float>(1.0 - (env_ - sustain_) / std::max(1e-9, 1.0 - sustain_));
    case Stage::Release: return static_cast<float>(1.0 - env_);
    default: return 1.0f;
    }
}

void SoundFontVoice::release(double releaseScale) noexcept {
    held_ = false;
    if (stage_ == Stage::Release || stage_ == Stage::Off) return;
    releaseCoef_ = coefFor(timecentsToSeconds(region_.env.releaseTc) * releaseScale, sr_);
    stage_ = Stage::Release;
}

void SoundFontVoice::fade(int32_t samples) noexcept {
    if (!active_ || kill_ > 0) return;
    killLen_ = kill_ = std::max(1, samples);
}

void SoundFontVoice::stepEnvelope() noexcept {
    switch (stage_) {
    case Stage::Delay:
        if (--stageLeft_ <= 0.0) {
            stage_ = Stage::Attack;
            stageLeft_ = stageLen_ = 1.0 / attackInc_;
        }
        break;
    case Stage::Attack:
        env_ += attackInc_;
        if (env_ >= 1.0) {
            env_ = 1.0;
            if (holdSamples_ >= 1.0) {
                stage_ = Stage::Hold;
                stageLeft_ = stageLen_ = holdSamples_;
            } else
                stage_ = Stage::Decay;
        }
        break;
    case Stage::Hold:
        if (--stageLeft_ <= 0.0) stage_ = Stage::Decay;
        break;
    case Stage::Decay:
        env_ *= decayCoef_;
        if (env_ <= sustain_) stage_ = sustain_ <= kFloor ? Stage::Off : Stage::Sustain;
        break;
    case Stage::Sustain: env_ += (sustain_ - env_) * glide_; break;
    case Stage::Release:
        env_ *= releaseCoef_;
        if (env_ <= kFloor) stage_ = Stage::Off;
        break;
    case Stage::Off: break;
    }
}

int64_t SoundFontVoice::wrap(int64_t i) const noexcept {
    const bool looping = region_.loopMode == 1 || (region_.loopMode == 3 && stage_ != Stage::Release);
    if (looping && i >= region_.loopEnd) i -= region_.loopEnd - region_.loopStart;
    return std::clamp<int64_t>(i, region_.start, region_.end - 1);
}

float SoundFontVoice::read(double pos) const noexcept {
    const auto i = static_cast<int64_t>(pos);
    const auto f = static_cast<float>(pos - static_cast<double>(i));
    const float x0 = bank_->frame(wrap(i - 1)), x1 = bank_->frame(wrap(i)), x2 = bank_->frame(wrap(i + 1)),
                x3 = bank_->frame(wrap(i + 2));
    const float c1 = 0.5f * (x2 - x0);
    const float c2 = x0 - 2.5f * x1 + 2.0f * x2 - 0.5f * x3;
    const float c3 = 0.5f * (x3 - x0) + 1.5f * (x1 - x2);
    return ((c3 * f + c2) * f + c1) * f + x1;
}

void SoundFontVoice::render(
    float* out, int32_t frames, double semis, float gl0, float gr0, float gl1, float gr1) noexcept {
    if (!active_ || !bank_) return;
    const int32_t k = region_.fixedKey >= 0 ? region_.fixedKey : key_;
    const double pitch = (k - region_.rootKey) * region_.scaleTuning / 100.0 + region_.tuneCents / 100.0 + semis;
    double step = std::pow(2.0, pitch / 12.0) * region_.sampleRate / sr_;
    step = std::isfinite(step) ? std::clamp(step, 0.0, kMaxStep) : 0.0;
    const float inv = frames > 0 ? 1.0f / static_cast<float>(frames) : 0.0f;
    for (int32_t i = 0; i < frames; ++i) {
        if (stage_ == Stage::Off) {
            active_ = false;
            return;
        }
        float amp = static_cast<float>(env_) * gain_;
        if (kill_ > 0) {
            amp *= static_cast<float>(kill_) / static_cast<float>(killLen_);
            if (--kill_ == 0) {
                active_ = false;
                return;
            }
        }
        const float t = static_cast<float>(i) * inv;
        const float s = read(pos_) * amp;
        out[i * 2] += s * panL_ * (gl0 + (gl1 - gl0) * t);
        out[i * 2 + 1] += s * panR_ * (gr0 + (gr1 - gr0) * t);
        stepEnvelope();

        pos_ += step;
        const bool looping = region_.loopMode == 1 || (region_.loopMode == 3 && stage_ != Stage::Release);
        if (looping) {
            const auto len = static_cast<double>(region_.loopEnd - region_.loopStart);
            if (pos_ >= static_cast<double>(region_.loopEnd))
                pos_ = static_cast<double>(region_.loopStart) +
                       std::fmod(pos_ - static_cast<double>(region_.loopStart), len);
        } else if (pos_ >= static_cast<double>(region_.end - 1)) {
            active_ = false;
            return;
        }
    }
}

} // namespace nota::soundfont
