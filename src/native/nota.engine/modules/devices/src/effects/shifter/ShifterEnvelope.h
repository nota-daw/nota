// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

// Ripple-free stereo analytic + peak envelope follower for pitch/frequency modulation.
#pragma once
#include "ShifterHilbert.h"
#include <algorithm>
#include <array>
#include <cmath>

namespace nota::devices::shifter {

class StereoEnvelopeFollower {
  public:
    void setSampleRate(double sr) noexcept {
        sr_ = sr >= 8000.0 ? sr : 48000.0;
        reset();
    }

    void reset() noexcept {
        for (auto& h : hilbert_) h.reset();
        value_ = 0.0f;
    }

    void setTimes(float attackSec, float releaseSec) noexcept {
        const float a = std::max(attackSec, 1.0e-5f);
        const float r = std::max(releaseSec, 1.0e-4f);
        attackCoef_ = static_cast<float>(1.0 - std::exp(-1.0 / (static_cast<double>(a) * sr_)));
        releaseCoef_ = static_cast<float>(1.0 - std::exp(-1.0 / (static_cast<double>(r) * sr_)));
    }

    // Combines instantaneous stereo peak (zero-latency transient response) with analytic
    // Hilbert magnitude (zero 2f ripple on steady bass and tonal signals).
    float process(float l, float r) noexcept {
        const float instPeak = std::max(std::abs(l), std::abs(r));
        const float analytic = std::max(hilbert_[0].magnitude(l), hilbert_[1].magnitude(r));
        const float level = std::max(instPeak, analytic);
        const float coef = level > value_ ? attackCoef_ : releaseCoef_;
        value_ += coef * (level - value_);
        if (value_ < 1.0e-20f) value_ = 0.0f;
        return value_;
    }

  private:
    std::array<EnvelopeHilbert, 2> hilbert_{};
    double sr_ = 48000.0;
    float attackCoef_ = 0.1f;
    float releaseCoef_ = 0.001f;
    float value_ = 0.0f;
};

} // namespace nota::devices::shifter
