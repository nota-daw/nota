// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "SamplerProgram.h"

#include <cstdint>
#include <memory>

namespace nota::media {
struct SampleBuffer;
}

namespace nota {

class SamplerStretchBank {
  public:
    static constexpr int kVoices = 4;
    static constexpr int kChunk = 16;

    SamplerStretchBank(double sampleRate, SamplerWarpMode mode);
    ~SamplerStretchBank();

    double sampleRate() const noexcept { return sampleRate_; }
    SamplerWarpMode warpMode() const noexcept { return mode_; }

    void begin(int index, double readStep, double initialOffset = 0.0) noexcept;
    void render(int index, const media::SampleBuffer& sample, double start, double end, int direction, double ratio,
        double pitchScale, float formantShift, int32_t frames) noexcept;
    float left(int index, int offset) const noexcept;
    float right(int index, int offset) const noexcept;

  private:
    struct Voice;
    double sampleRate_;
    SamplerWarpMode mode_;
    std::unique_ptr<Voice[]> voices_;
};

} // namespace nota
