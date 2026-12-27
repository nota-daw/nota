// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Nota Transient's detector (specs/151 research R2). Every measure is a ratio of two
// envelopes of the same signal, so it reads the same at any input level: no threshold.
//
//   level → peak envelope P (instant rise, held, then a short fall: no waveform ripple)
//   attack:  P against a copy that rises over Speed and falls slowly — differs only while an
//            onset rises faster than Speed
//   rise:    the attack gain moves away from 0 dB over Rise (a one-pole, Rise / 3) and back
//            with the 0.25 ms smoothing
//   sustain: a copy that falls over Release against one that falls quickly — differs only
//            while a tail lasts longer than the quick fall
//
// Allocation-free; one call per sample.
#pragma once
#include <nota/math/FastMath.h>
#include <algorithm>
#include <cmath>
#include <cstdint>

namespace nota::devices::transient {
class Detector {
  public:
    static constexpr float kFloor = 1.0e-5f;     // −100 dBFS
    static constexpr float kMaxDb = 24.0f;       // most boost or cut
    static constexpr float kGateOpenDb = -60.0f; // full shaping above this level
    static constexpr float kGateShutDb = -70.0f; // none below: hiss between hits is left alone
    static constexpr float kKeyOpenDb = -20.0f;  // the key high-pass lets this much through: full shaping
    static constexpr float kKeyShutDb = -32.0f;  // it removes nearly everything: none (SC-007)
    static constexpr float kHoldMs = 20.0f;      // covers a half period down to 25 Hz
    static constexpr float kPeakFallMs = 10.0f;
    static constexpr float kSmoothMs = 0.25f;

    struct Gain {
        float attackDb = 0.0f;
        float sustainDb = 0.0f;
        float totalDb() const { return attackDb + sustainDb; }
    };

    void setSampleRate(double sr) {
        sr_ = sr > 0.0 ? sr : 48000.0;
        holdN_ = static_cast<int32_t>(kHoldMs * 0.001 * sr_);
        peakFall_ = coef(kPeakFallMs);
        smooth_ = 1.0f - coef(kSmoothMs);
        speedMs_ = releaseMs_ = riseMs_ = -1.0f;
        rise_ = smooth_;
        reset();
    }

    void setTimes(float speedMs, float releaseMs) {
        if (speedMs == speedMs_ && releaseMs == releaseMs_) return;
        speedMs_ = speedMs;
        releaseMs_ = releaseMs;
        attackRise_ = coef(speedMs);
        attackFall_ = coef(2.0f * releaseMs);
        sustainQuick_ = coef(std::max(2.0f * speedMs, 10.0f));
        sustainSlow_ = coef(releaseMs);
    }

    // Rise 0 keeps the 0.25 ms smoothing both ways (the output from before Rise existed);
    // otherwise the attack gain is about 95 % in after Rise (research R10).
    void setRise(float riseMs) {
        if (riseMs == riseMs_) return;
        riseMs_ = riseMs;
        rise_ = riseMs > 0.0f ? 1.0f - coef(std::max(riseMs / 3.0f, kSmoothMs)) : smooth_;
    }

    void reset() {
        peak_ = rawSlow_ = attack_ = quick_ = slow_ = kFloor;
        hold_ = 0;
        gain_ = {};
    }

    // level: the key's linear level after its high-pass; raw: before it; attack / sustain: −1…1.
    Gain step(float level, float raw, float attack, float sustain) {
        const float x = std::max(level, kFloor), r = std::max(raw, kFloor);
        rawSlow_ = r >= rawSlow_ ? r : r + sustainSlow_ * (rawSlow_ - r);
        if (x >= peak_) {
            peak_ = x;
            hold_ = holdN_;
        } else if (hold_ > 0)
            --hold_;
        else
            peak_ = std::max(x + peakFall_ * (peak_ - x), kFloor);

        attack_ = peak_ + (peak_ > attack_ ? attackRise_ : attackFall_) * (attack_ - peak_);
        quick_ = peak_ >= quick_ ? peak_ : peak_ + sustainQuick_ * (quick_ - peak_);
        slow_ = peak_ >= slow_ ? peak_ : peak_ + sustainSlow_ * (slow_ - peak_);

        const float peakDb = math::linToDb(peak_);
        const float da = std::max(0.0f, peakDb - math::linToDb(attack_));
        const float ds = std::max(0.0f, math::linToDb(slow_) - math::linToDb(quick_));
        float a = attack * da, s = sustain * ds;
        const float total = std::fabs(a + s);
        if (total > kMaxDb) {
            const float k = kMaxDb / total;
            a *= k;
            s *= k;
        }
        // The gate: quiet hiss between hits is left alone, and so is a key the high-pass removes
        // (the filtered against the raw key, both held over Release, so an onset is judged against
        // what came before it).
        const float passed = math::linToDb(slow_) - math::linToDb(rawSlow_);
        const float gate = std::clamp((peakDb - kGateShutDb) / (kGateOpenDb - kGateShutDb), 0.0f, 1.0f) *
                           std::clamp((passed - kKeyShutDb) / (kKeyOpenDb - kKeyShutDb), 0.0f, 1.0f);
        const float ta = a * gate;
        gain_.attackDb += (std::fabs(ta) > std::fabs(gain_.attackDb) ? rise_ : smooth_) * (ta - gain_.attackDb);
        gain_.sustainDb += smooth_ * (s * gate - gain_.sustainDb);
        return gain_;
    }

    const Gain& gain() const { return gain_; }
    float keyDb() const { return math::linToDb(peak_); }

  private:
    float coef(float ms) const { return static_cast<float>(std::exp(-1.0 / (std::max(ms, 0.01f) * 0.001 * sr_))); }

    double sr_ = 48000.0;
    int32_t holdN_ = 960;
    int32_t hold_ = 0;
    float peakFall_ = 0.0f, smooth_ = 1.0f, rise_ = 1.0f;
    float attackRise_ = 0.0f, attackFall_ = 0.0f, sustainQuick_ = 0.0f, sustainSlow_ = 0.0f;
    float speedMs_ = -1.0f, releaseMs_ = -1.0f, riseMs_ = -1.0f;
    float peak_ = kFloor, rawSlow_ = kFloor, attack_ = kFloor, quick_ = kFloor, slow_ = kFloor;
    Gain gain_{};
};
} // namespace nota::devices::transient
