// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionMorphDsp — dual-direction morph core (8 WOLA STFT modes, 2 zero-latency analytic SVF modes, 1 modal bank).

#pragma once

#include "FusionParams.h"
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
    static constexpr int32_t kShapeBands = 32;
    static constexpr int32_t kModalCount = 48;
    static constexpr int32_t kMaxLpcOrder = 48;
    static constexpr int32_t kMaxErbBands = 64;
    static constexpr int32_t kMaxAtoms = 96;
    static constexpr int32_t kRingSize = kMaxWindow * 2;
    static constexpr int32_t kMaxBins = kMaxWindow / 2;

    using Complex = std::complex<float>;
    using Spectrum = std::array<std::vector<Complex>, 2>;

    struct FastSvf {
        float a1 = 0.0f;
        float a2 = 0.0f;
        float a3 = 0.0f;
        float k = 0.5f;
        float ic1 = 0.0f;
        float ic2 = 0.0f;

        void setParams(float fc, float q, double sr) noexcept;
        void reset() noexcept { ic1 = ic2 = 0.0f; }
        [[nodiscard]] inline float processBp(float x) noexcept {
            const float v3 = x - ic2;
            const float v1 = a1 * ic1 + a2 * v3;
            const float v2 = ic2 + a2 * ic1 + a3 * v3;
            ic1 = 2.0f * v1 - ic1;
            ic2 = 2.0f * v2 - ic2;
            return v1;
        }
        inline void processAll(float x, float& lp, float& bp, float& hp) noexcept {
            const float v3 = x - ic2;
            const float v1 = a1 * ic1 + a2 * v3;
            const float v2 = ic2 + a2 * ic1 + a3 * v3;
            ic1 = 2.0f * v1 - ic1;
            ic2 = 2.0f * v2 - ic2;
            bp = v1;
            lp = v2;
            hp = x - k * v1 - v2;
        }
    };

    struct ShapeChannel {
        std::array<FastSvf, kShapeBands> svfA1{};
        std::array<FastSvf, kShapeBands> svfA2{};
        std::array<FastSvf, kShapeBands> svfB1{};
        std::array<FastSvf, kShapeBands> svfB2{};
        std::array<float, kShapeBands> fastA{};
        std::array<float, kShapeBands> slowA{};
        std::array<float, kShapeBands> fastB{};
        std::array<float, kShapeBands> slowB{};
    };

    struct ModalVoice {
        float freqHz = 220.0f;
        float targetFreqHz = 220.0f;
        float gain = 0.0f;
        float targetGain = 0.0f;
        Complex pole{0.99f, 0.0f};
        float drive = 0.01f;
        Complex zL{};
        Complex zR{};
    };

    struct Partial {
        int32_t bin = 1;
        int32_t left = 1;
        int32_t right = 2;
        float frequency = 1.0f;
        float mass = 0.0f;
        float shift = 0.0f;
        Complex rotation{1.0f, 0.0f};
    };

    struct Frame {
        Spectrum bins, previous;
        std::vector<float> mag, prevMag, envelope, logEnv, gammaEnv;
        std::vector<float> instFreq, prevOffset, tonality;
        std::vector<Partial> peaks, history;
        std::array<float, kMaxErbBands> erbEnv{}, prevErbEnv{}, erbFlux{};
        std::array<float, kMaxAtoms> atomEnergy{}, prevAtomEnergy{}, atomFlux{};
        std::array<float, kMaxLpcOrder + 1> lar{};
        std::vector<Complex> lpcResp;
        size_t peakCount = 0;
        int32_t lpcOrder = 0;
        float energy = 0.0f;
        float l1Slope = 0.0f;
        float l2Slope = 0.0f;
        float fundamental = 0.0f;
    };

    void reconfigureWindow(int32_t algo, int32_t res) noexcept;
    void runStftHop(const MorphControls& ctl) noexcept;
    void computeBraidProduct() noexcept;

    // FusionEnvelope.cpp
    void analyse(Frame& frame, const MorphControls& ctl) noexcept;
    void computeTrueEnvelope(const std::vector<float>& mag, float rms, float detail, std::vector<float>& env,
        std::vector<float>& logEnv) noexcept;
    void applyGammaShape(const std::vector<float>& env, float rms, float gamma, std::vector<float>& out) noexcept;
    void computeErbFeatures(Frame& frame, float detail) noexcept;
    void computeAtomFeatures(Frame& frame, float detail) noexcept;
    void warpFormants(float semitones) noexcept;

    // FusionPartials.cpp
    void detectPartials(Frame& frame) noexcept;
    [[nodiscard]] float estimateFundamental(const Frame& frame) const noexcept;
    void movePartials(Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void applyIdentityPhaseLock(const Frame& src, size_t direction, Spectrum& target) noexcept;

    // FusionSpectralMorph.cpp
    void synthesize(size_t direction, Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void synthesizeWeave(size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void synthesizeBraid(const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void synthesizePulse(const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void synthesizeHarmonic(
        size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void synthesizeClear(size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void synthesizeFracture(
        size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;

    // FusionLattice.cpp
    void analyseLpc(Frame& frame, int32_t order) noexcept;
    void synthesizeLattice(const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;

    // FusionBanks.cpp
    void prepareShapeBank() noexcept;
    void resetBanks() noexcept;
    void processShapeSample(int32_t ch, float a, float b, const MorphControls& ctl, float& u, float& v) noexcept;
    void updateModalTargets(const MorphControls& ctl) noexcept;
    void processResonateSample(float dAL, float dAR, float dBL, float dBR, const MorphControls& ctl, float& outU_L,
        float& outU_R, float& outV_L, float& outV_R) noexcept;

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

    std::array<std::vector<float>, 2> inRingA_;
    std::array<std::vector<float>, 2> inRingB_;
    std::array<std::vector<float>, 2> outRingU_;
    std::array<std::vector<float>, 2> outRingV_;

    std::vector<float> timeScratch_, bandLimitedA_, bandLimitedB_;
    std::vector<float> cepLog_, cepWork_, cepEnv_, cepTime_;
    std::vector<Complex> cepSpec_;
    std::vector<float> warpedMag_, warpedEnv_, warpedLog_;
    std::vector<Complex> lpcRespMix_;
    std::array<double, kMaxLpcOrder + 2> lpcR_{}, lpcA_{}, lpcTmp_{}, lpcK_{};

    Frame frameA_, frameB_;
    Spectrum hybrid_, product_;
    std::array<std::vector<float>, 2> bleedState_;
    std::array<Spectrum, 2> freezeSpec_;
    std::array<std::vector<float>, 2> freezeFreq_;
    std::array<std::array<float, kMaxAtoms>, 2> freezeHold_{};
    std::array<std::vector<Complex>, 2> peakPhaseRot_;

    std::array<float, 3> shapePoles_{};
    std::array<float, kShapeBands> shapeBandGain_{};
    std::array<ShapeChannel, 2> shape_{};

    std::array<std::array<ModalVoice, kModalCount>, 2> modalBank_{};
    std::array<float, 2> modalDense_{{0.0f, 0.0f}};
    uint32_t modalCtrlCounter_ = 0;

    std::array<std::atomic<float>, 64> contourPreview_{};
};

} // namespace nota::devices::fusion
