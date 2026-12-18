// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionMorphDsp — dual-direction morph core (7 sample-clocked WOLA STFT modes + 2 zero-latency SVF modes + formant warp).

#pragma once

#include "FusionParams.h"
#include "nota/dsp/primitives/SvfFilter.h"
#include "nota/math/Fft.h"

#include <array>
#include <atomic>
#include <complex>
#include <cstdint>
#include <vector>

namespace nota::devices::fusion {

struct MorphControls {
    int32_t algo = AlgoSpectral;
    int32_t res = 1;
    float morph = 0.5f;
    float direction = 0.0f;
    float detail = 0.65f;
    float gamma = 0.5f;
    float crest = 0.5f;
    float bleed = 0.35f;
    float bleedReleaseMs = 120.0f;
    float ring = 0.6f;
    bool formantOn = false;
    float formantSemitones = 0.0f;
};

class FusionMorphDsp {
  public:
    FusionMorphDsp() = default;

    void prepare(double sr);
    void reset() noexcept;
    void syncClock(uint64_t clock) noexcept { sample_ = clock; }
    [[nodiscard]] uint64_t clock() const noexcept { return sample_; }
    [[nodiscard]] int32_t activeLatency() const noexcept { return activeWin_; }

    void processSample(float aL, float aR, float bL, float bR, const MorphControls& ctl, float& outU_L, float& outU_R,
        float& outV_L, float& outV_R) noexcept;

    void readContour(float* dst, int32_t count) const noexcept;

  private:
    static constexpr int32_t kShapeBands = 24;
    static constexpr int32_t kRingSize = kMaxWindow * 2;
    static constexpr int32_t kMaxBins = kMaxWindow / 2;

    struct ShapeChannel {
        std::array<dsp::SvfFilter, kShapeBands> svfA{};
        std::array<dsp::SvfFilter, kShapeBands> svfB{};
        std::array<float, kShapeBands> fastA{};
        std::array<float, kShapeBands> slowA{};
        std::array<float, kShapeBands> fastB{};
        std::array<float, kShapeBands> slowB{};
    };

    void reconfigureWindow(int32_t algo, int32_t res) noexcept;
    using Complex = std::complex<float>;
    using Spectrum = std::array<std::vector<Complex>, 2>;

    struct Partial {
        int32_t bin;
        float frequency; // in fractional FFT bins
        float shift;
        Complex rotation;
    };

    struct Frame {
        Spectrum bins, previous;
        std::vector<float> mag, envelope;
        std::vector<Partial> peaks, history;
        size_t peakCount = 0;
        float energy = 0, slope = 0;
        float fundamental = 0;
    };

    void runStftHop(const MorphControls& ctl) noexcept;
    void analyse(Frame& frame, const MorphControls& ctl) noexcept;
    void detectPartials(Frame& frame) noexcept;
    float estimateFundamental(const Frame& frame) const noexcept;
    void movePartials(Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void synthesize(size_t direction, Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void warpFormants(float semitones) noexcept;
    void envelope(const std::vector<float>& mag, std::vector<float>& env, float detail, bool peakHug) noexcept;
    void processShapeSample(int32_t ch, float a, float b, const MorphControls& ctl, float& u, float& v) noexcept;

    double sr_ = 44100.0;
    int32_t srScale_ = 1;
    bool prepared_ = false;

    int32_t activeAlgo_ = AlgoSpectral;
    int32_t activeRes_ = 1;
    int32_t activeWin_ = 2048;
    int32_t activeHop_ = 512;
    uint64_t sample_ = 0;

    int32_t declickTotal_ = 256;
    int32_t declickRem_ = 0;
    std::array<float, 4> prevOut_{{0.0f, 0.0f, 0.0f, 0.0f}};

    struct StftPlan {
        math::RealFft fft;
        std::vector<float> window;
        std::vector<float> erbPosition;
    };
    static constexpr int32_t kMinWindow = 256;
    static constexpr size_t kPlanCount = 7;
    std::array<StftPlan, kPlanCount> plans_{};
    size_t planIndex_ = 0;
    std::array<float, 3> shapePoles_{};
    std::array<std::vector<float>, 2> inRingA_;
    std::array<std::vector<float>, 2> inRingB_;
    std::array<std::vector<float>, 2> outRingU_;
    std::array<std::vector<float>, 2> outRingV_;

    std::vector<float> timeScratch_, bandLimited_;
    Frame frameA_, frameB_;
    Spectrum hybrid_, product_;
    std::vector<float> warpedMag_, warpedEnv_;
    std::vector<double> powerSum_;
    std::array<std::vector<float>, 2> bleedState_;
    std::array<Spectrum, 2> resState_;

    std::array<ShapeChannel, 2> shape_{};
    std::array<std::atomic<float>, 64> contourPreview_{};
};

} // namespace nota::devices::fusion
