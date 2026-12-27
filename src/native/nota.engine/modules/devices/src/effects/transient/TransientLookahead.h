// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Nota Transient's lookahead attack ramp (specs/151 research R10). The attack contour runs
// riseN samples ahead of the sound; when a larger boost or cut is coming, the ramp goes
// straight to it so it is in when that sample plays, and a larger one still further ahead
// re-aims it. Once the ramp is done the sound's own contour takes over.
//
// Allocation-free; one call per sample.
#pragma once
#include <cmath>
#include <cstdint>

namespace nota::devices::transient {
class PreRamp {
  public:
    void setSampleRate(double sr) {
        relax_ = static_cast<float>(1.0 - std::exp(-1.0 / (0.25e-3 * (sr > 0.0 ? sr : 48000.0))));
        reset();
    }

    void reset() {
        left_ = 0;
        pos_ = target_ = inc_ = 0.0f;
    }

    // now: the attack gain (dB) that goes with the sound playing now; ahead: riseN samples later.
    float step(float now, float ahead, int32_t riseN) {
        if (std::fabs(ahead) > std::fabs(left_ > 0 ? target_ : now)) {
            const float from = left_ > 0 ? pos_ : louder(pos_, now);
            target_ = ahead;
            left_ = riseN;
            inc_ = (ahead - from) / static_cast<float>(riseN);
            pos_ = from;
        }
        if (left_ > 0) {
            pos_ += inc_;
            --left_;
        } else
            pos_ -= relax_ * pos_; // let go within about a millisecond (0.25 ms, like the detector)
        return louder(pos_, now);
    }

  private:
    static float louder(float a, float b) { return std::fabs(b) > std::fabs(a) ? b : a; }

    int32_t left_ = 0;
    float pos_ = 0.0f, target_ = 0.0f, inc_ = 0.0f, relax_ = 1.0f;
};
} // namespace nota::devices::transient
