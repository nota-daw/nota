// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// FusionTransientOut — parallel transient extraction/recombination, 3-channel aligned mixer & soft-knee limiter.

#pragma once

#include "FusionParams.h"
#include "nota/dsp/primitives/SvfFilter.h"

#include <array>
#include <cstdint>
#include <vector>

namespace nota::devices::fusion {

struct TransientControls {
    bool enabled = false;
    int32_t mode = 0; // 0 = Punch, 1 = Fine
    float lengthMs = 15.0f;
    float sensitivity = 0.55f;
    float amount = 1.0f; // 0 .. 2
    bool shiftTransients = false;
    bool formantOn = false;
    float formantSemitones = 0.0f;
};

struct MixerChannelControls {
    float gainLin = 0.0f;
    bool mute = false;
    bool solo = false;
    float lowCutNorm = 0.0f;
    float highCutNorm = 1.0f;
};

struct OutputControls {
    std::array<MixerChannelControls, 3> ch{}; // 0=Morph, 1=A, 2=AUX
    bool limiterOn = true;
    float outputGainLin = 1.0f;
    float dryWet = 1.0f;
};

class FusionTransientOut {
  public:
    FusionTransientOut() = default;

    void prepare(double sr);
    void reset() noexcept;

    // Splits transients from A & AUX before morphing; stores transients + direct taps into latency rings.
    void splitAndStoreInputs(float rawDryAL, float rawDryAR, float aL, float aR, float bL, float bR,
        const TransientControls& tr, float& resAL, float& resAR, float& resBL, float& resBR) noexcept;

    // Combines morphed sound with delayed transients, runs 3-ch mixer, output gain, limiter, and dry/wet.
    void mixAndFinish(float latencySamples, float morphL, float morphR, float padMorph, float padDir,
        const TransientControls& tr, const OutputControls& out, float& finalL, float& finalR) noexcept;

    [[nodiscard]] float lastTransientActivity() const noexcept { return lastTrActivity_; }
    [[nodiscard]] float lastLimiterGrDb() const noexcept { return lastGrDb_; }

  private:
    static constexpr int32_t kDelayCap = kMaxWindow + 64;

    struct OnsetDetector {
        dsp::SvfFilter bassHp{};
        float fastEnv = 0.0f;
        float slowEnv = 0.0f;
        float gate = 0.0f;
        void prepare(double sr);
        void reset() noexcept;
        float detect(float l, float r, int32_t mode, float lengthMs, float sens, double sr) noexcept;
    };

    struct TransientFormant {
        static constexpr size_t bandCount = 24;
        std::array<dsp::SvfFilter, bandCount> bands{};
        std::array<float, bandCount> envelope{};
        float pole = 0.0f;

        void prepare(double sampleRate);
        void reset() noexcept;
        float process(float sample, float semitones) noexcept;
    };

    struct ChannelFilterPair {
        std::array<dsp::SvfFilter, 2> hp{};
        std::array<dsp::SvfFilter, 2> lp{};
        float lastLowNorm = -1.0f;
        float lastHighNorm = -1.0f;
        float smoothGain = 0.0f;
        float hpMix = 0.0f;
        float lpMix = 0.0f;
    };

    double sr_ = 44100.0;
    bool prepared_ = false;
    uint64_t writePos_ = 0;
    uint64_t trDrainRem_ = 0;

    OnsetDetector detA_{};
    OnsetDetector detB_{};
    std::array<TransientFormant, 2> transientFormant_{};

    // Interleaved L/R delay buffers of capacity kDelayCap * 2
    std::vector<float> delayRawDryA_;
    std::vector<float> delayDirA_;
    std::vector<float> delayDirB_;
    std::vector<float> delayTrA_;
    std::vector<float> delayTrB_;

    std::array<ChannelFilterPair, 3> mixCh_{};
    int32_t ctrlCounter_ = 0;

    // Soft-knee limiter
    float limEnv_ = 1.0f;
    float lastGrDb_ = 0.0f;
    float lastTrActivity_ = 0.0f;
};

} // namespace nota::devices::fusion
