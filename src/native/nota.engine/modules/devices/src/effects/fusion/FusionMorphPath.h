// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionMorphPath — shared immutable tables/scratch and per-path mutable DSP state for click-free dual-path switching.

#pragma once

#include "FusionParams.h"

#include <nota/math/Fft.h>
#include <array>
#include <atomic>
#include <complex>
#include <cstddef>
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
    bool transportPlaying = false;
    double beatPos = 0.0;
    double samplesPerBeat = 22050.0;
};

struct FusionSharedState {
    static constexpr int32_t kMaxShapeBands = 48;
    static constexpr int32_t kMaxLpcOrder = 32;
    static constexpr int32_t kMinWindow = 256;
    static constexpr size_t kPlanCount = 7;
    static constexpr int32_t kMaxBins = kMaxWindow / 2;

    using Complex = std::complex<float>;
    using Spectrum = std::array<std::vector<Complex>, 2>;

    struct StftPlan {
        math::RealFft fft;
        std::vector<float> window;
        std::vector<float> erbPosition;
    };

    struct ShapeBankConfig {
        int32_t count = 32;
        float semitonesPerBand = 3.385f;
        std::array<Complex, kMaxShapeBands> pole{};
        std::array<float, kMaxShapeBands> drive{};
        std::array<float, kMaxShapeBands> normGain{};
        std::array<Complex, kMaxShapeBands> phaseCal{};
    };

    double sr = 44100.0;
    int32_t srScale = 1;
    float braidSplitPole = 0.85f;

    std::array<StftPlan, kPlanCount> plans{};
    std::array<ShapeBankConfig, 3> shapeConfigs{};

    // Shared continuous input rings (never cleared on live mode switch)
    std::array<std::vector<float>, 2> inRingA;
    std::array<std::vector<float>, 2> inRingB;

    // Shared 2.5 s rolling Mosaic audio buffer with O(1) validity tracking
    size_t mosaicWindow = 120000;
    size_t mosaicCap = 132000;
    uint64_t mosaicWriteSample = 0;
    uint64_t mosaicValidFrom = 0;
    std::array<std::vector<float>, 2> mosaicRingA;
    std::array<std::vector<float>, 2> mosaicRingB;

    // Sequential FFT / analysis scratch buffers (strictly intra-hop, never persistent)
    std::vector<float> timeScratch, timeScratch2;
    std::vector<float> cepLog, cepWork, cepEnv, cepTime;
    std::vector<Complex> cepSpec, convSpecA, convSpecB;
    std::vector<float> warpedMag, warpedEnv, warpedLog, glideEnv;
    std::vector<Complex> lpcRespMix;
    std::array<double, kMaxLpcOrder + 2> lpcR{}, lpcA{}, lpcTmp{}, lpcK{};
    Spectrum hybrid, product;

    std::array<std::atomic<float>, 64> contourPreview{};

    void prepare(double sampleRate);
    void prepareShapeBank() noexcept;
    void resetRings() noexcept;
};

class FusionMorphPath {
    friend struct FusionStageProbe;

  public:
    static constexpr int32_t kMaxShapeBands = FusionSharedState::kMaxShapeBands;
    static constexpr int32_t kModalCount = 48;
    static constexpr int32_t kMaxLpcOrder = FusionSharedState::kMaxLpcOrder;
    static constexpr int32_t kMaxErbBands = 64;
    static constexpr int32_t kLoudnessBands = 32;
    static constexpr int32_t kMaxAtoms = 96;
    static constexpr int32_t kHprHistory = 5;
    static constexpr int32_t kMosaicGrains = 48;
    static constexpr int32_t kRingSize = kMaxWindow * 2;
    static constexpr int32_t kMaxBins = kMaxWindow / 2;

    using Complex = FusionSharedState::Complex;
    using Spectrum = FusionSharedState::Spectrum;

    void prepare(FusionSharedState* shared);
    void resetAll() noexcept;
    void configureForSwitch(int32_t algo, int32_t res, uint64_t currentSample) noexcept;
    void clearActiveTail(uint64_t currentSample) noexcept;

    void processSample(uint64_t sampleClock, float aL, float aR, float bL, float bR, const MorphControls& ctl,
        bool writePreview, const FusionMorphPath* sharedAnalysis, float& outU_L, float& outU_R, float& outV_L,
        float& outV_R) noexcept;

    [[nodiscard]] int32_t activeAlgo() const noexcept { return activeAlgo_; }
    [[nodiscard]] int32_t activeRes() const noexcept { return activeRes_; }
    [[nodiscard]] int32_t activeWin() const noexcept { return activeWin_; }
    [[nodiscard]] bool isWarm() const noexcept;

    [[nodiscard]] static float directionalWeight(float m) noexcept;
    [[nodiscard]] static float carrierStage(float m) noexcept;
    [[nodiscard]] static float envelopeGuideStage(float m) noexcept;
    [[nodiscard]] static float deterministicPhase(uint64_t seed, size_t k, size_t ch) noexcept;

  private:
    struct GammatoneBand {
        Complex pole{0.9f, 0.0f};
        float drive = 0.1f;
        Complex zA1{}, zA2{};
        Complex zB1{}, zB2{};
        float fastA = 0.0f;
        float slowA = 0.0f;
        float fastB = 0.0f;
        float slowB = 0.0f;
        float curGainU = 1.0f;
        float stepGainU = 0.0f;
        float curGainV = 1.0f;
        float stepGainV = 0.0f;
    };

    struct ModalVoice {
        float freqHz = 220.0f;
        float targetFreqHz = 220.0f;
        float gain = 0.0f;
        float targetGain = 0.0f;
        float panL = 1.0f;
        float panR = 1.0f;
        float detune = 1.0f;
        Complex poleL{0.99f, 0.0f};
        Complex poleR{0.99f, 0.0f};
        float drive = 0.01f;
        Complex zL{};
        Complex zR{};
        bool active = false;
    };

    struct AllpassHilbert {
        std::array<float, 4> ax1{}, ax2{}, ay1{}, ay2{};
        std::array<float, 4> bx1{}, bx2{}, by1{}, by2{};
        float delayA = 0.0f;
        void reset() noexcept {
            ax1.fill(0.0f);
            ax2.fill(0.0f);
            ay1.fill(0.0f);
            ay2.fill(0.0f);
            bx1.fill(0.0f);
            bx2.fill(0.0f);
            by1.fill(0.0f);
            by2.fill(0.0f);
            delayA = 0.0f;
        }
        void process(float x, float& realOut, float& imagOut) noexcept;
    };

    struct BraidTimeChannel {
        float prevA = 0.0f;
        float prevB = 0.0f;
        float splitA = 0.0f;
        float splitB = 0.0f;
        AllpassHilbert hilbA0{}, hilbB0{};
        AllpassHilbert hilbA1{}, hilbB1{};
        void reset() noexcept {
            prevA = prevB = splitA = splitB = 0.0f;
            hilbA0.reset();
            hilbB0.reset();
            hilbA1.reset();
            hilbB1.reset();
        }
    };

    struct MosaicGrain {
        uint64_t recordSample = 0;
        uint32_t generation = 0;
        size_t startPos = 0;
        float rms = 0.0f;
        float centroid = 0.0f;
        float brightness = 0.0f;
        float flux = 0.0f;
        bool valid = false;
    };

    struct MosaicHead {
        uint64_t recordSample = 0;
        uint32_t generation = 0;
        size_t startPos = 0;
        size_t age = 0;
        size_t length = 2048;
        int32_t grainIndex = 0;
        bool active = false;
    };

    struct MosaicDirState {
        std::array<MosaicGrain, kMosaicGrains> grains{};
        int32_t writeGrain = 0;
        int32_t currentGrain = -1;
        uint64_t currentRecordSample = 0;
        uint64_t sampleAccum = 0;
        float peakFluxAccum = 0.0f;
        bool hasAnyGrain = false;
        std::array<MosaicHead, 2> heads{};
        int32_t activeHead = 0;
        size_t fadeSamples = 256;
        size_t fadeRemaining = 0;
        size_t sinceTrigger = 0;
        float prevFluxRms = 0.0f;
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
        std::vector<float> instFreq, prevOffset, tonality, percussive;
        std::array<std::vector<float>, kHprHistory> magHist{};
        size_t histPos = 0;
        std::vector<Partial> peaks, history;
        std::array<float, kMaxErbBands> erbEnv{}, prevErbEnv{}, erbFlux{};
        std::array<float, kMaxAtoms> atomEnergy{}, prevAtomEnergy{}, atomFlux{};
        std::array<float, kMaxLpcOrder> lsf{};
        std::vector<Complex> lpcResp;
        size_t peakCount = 0;
        int32_t lpcOrder = 0;
        float energy = 0.0f;
        float l1Slope = 0.0f;
        float l2Slope = 0.0f;
        float fundamental = 0.0f;
        float transientStrength = 0.0f;
        float unvoicedScore = 0.0f;
        float centroid = 0.0f;
        float brightness = 0.0f;
    };

    void reconfigureWindow(int32_t algo, int32_t res) noexcept;
    void resetFrameSlice(Frame& frame, size_t maxBinCount) noexcept;
    void runStftHop(const MorphControls& ctl, bool writePreview, const FusionMorphPath* sharedAnalysis) noexcept;
    void copyAnalysisFrom(const Frame& src, Frame& dst, size_t bins, bool preservePeakTracking) noexcept;

    // FusionEnvelope.cpp
    void analyse(Frame& frame, const MorphControls& ctl) noexcept;
    void computeTrueEnvelope(const std::vector<float>& mag, float rms, float detail, float f0Bins,
        std::vector<float>& env, std::vector<float>& logEnv) noexcept;
    void applyGammaShape(const std::vector<float>& env, const std::vector<float>& logEnv, float rms, float gamma,
        std::vector<float>& out) noexcept;
    void computeErbFeatures(Frame& frame, float detail) noexcept;
    void computeAtomFeatures(Frame& frame, float detail) noexcept;
    void warpFormants(float semitones) noexcept;

    // FusionEnvelopeGlide.cpp
    void computeHprAndFeatures(Frame& frame) noexcept;
    void computeEnvelopeGlide(const Frame& guide, const Frame& carrier, float guideWeight, float glideStrength,
        std::vector<float>& outEnv) noexcept;
    void applyErbLoudnessMatch(
        size_t direction, const Frame& guide, const Frame& carrier, float m, Spectrum& target) noexcept;
    void applyTransientPhaseReset(
        const Frame& guide, const Frame& carrier, float m, float strength, Spectrum& target) noexcept;

    // FusionPartials.cpp
    void detectPartials(Frame& frame) noexcept;
    [[nodiscard]] float estimateFundamental(const Frame& frame) const noexcept;
    void movePartials(size_t direction, Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void applyIdentityPhaseLock(const Frame& src, size_t direction, Spectrum& target) noexcept;
    void applyBlendedIdentityPhaseLock(
        const Frame& guide, const Frame& carrier, float carrierWeight, size_t direction, Spectrum& target) noexcept;
    void splatWindowKernel(size_t ch, float centerBin, Complex ampPhase) noexcept;

    // FusionSpectralMorph.cpp
    void synthesize(
        size_t direction, Frame& carrier, const Frame& guide, const MorphControls& ctl, bool writePreview) noexcept;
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
    void analyseLpcFromEnvelope(
        const std::vector<float>& env, int32_t order, std::array<float, kMaxLpcOrder>& lsfOut) noexcept;
    void synthesizeLattice(const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;

    // FusionVoiceConvolve.cpp
    void synthesizeVoice(size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void synthesizeConvolve(
        size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;
    void synthesizeTransplant(
        size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept;

    // FusionBraidTime.cpp
    void processBraidTimeSample(float aL, float aR, float bL, float bR, float detail, size_t inSlot) noexcept;
    void resetMosaic(uint64_t currentSample) noexcept;
    void recordMosaicHop(const Frame& frameA, const Frame& frameB, bool writePreview) noexcept;
    void processMosaicSample(
        const MorphControls& ctl, float& outU_L, float& outU_R, float& outV_L, float& outV_R) noexcept;

    // FusionShapeBank.cpp
    void applyShapeResolution(int32_t res) noexcept;
    void resetShapeBank() noexcept;
    void processShapeSample(
        int32_t ch, float a, float b, const MorphControls& ctl, bool writePreview, float& u, float& v) noexcept;

    // FusionResonateBank.cpp
    void resetResonateBank() noexcept;
    void updateModalTargets(const MorphControls& ctl, bool writePreview) noexcept;
    void processResonateSample(float dAL, float dAR, float dBL, float dBR, const MorphControls& ctl, float& outU_L,
        float& outU_R, float& outV_L, float& outV_R) noexcept;

    FusionSharedState* s_ = nullptr;
    double sr_ = 44100.0;
    int32_t srScale_ = 1;

    int32_t activeAlgo_ = AlgoSpectral;
    int32_t activeRes_ = 1;
    int32_t activeWin_ = 2048;
    int32_t activeHop_ = 512;
    size_t planIndex_ = 0;
    uint64_t sample_ = 0;
    uint64_t warmSamples_ = 0;
    int32_t hopsRun_ = 0;
    int64_t lastBeat16th_ = -1;
    bool beatPulseThisHop_ = false;
    uint32_t mosaicGeneration_ = 1;
    uint64_t mosaicValidFrom_ = 0;
    uint32_t lsfFallbackCount_ = 0;

    std::array<std::vector<float>, 2> braidRing_;
    std::array<std::vector<float>, 2> outRingU_;
    std::array<std::vector<float>, 2> outRingV_;

    Frame frameA_, frameB_;
    std::array<std::vector<float>, 2> bleedState_;
    std::array<std::vector<float>, 2> harmonicMask_;
    std::array<std::vector<float>, 2> synthPhase_;
    std::array<Spectrum, 2> freezeSpec_;
    std::array<std::vector<float>, 2> freezeFreq_;
    std::array<std::array<float, kMaxAtoms>, 2> freezeHold_{};
    std::array<uint32_t, 2> fractureSeed_{{0x9E3779B9u, 0x85EBCA6Bu}};
    std::array<std::vector<Complex>, 2> peakPhaseRot_;
    std::array<std::array<float, kLoudnessBands>, 2> erbSmoothGain_{};
    std::array<float, 2> smoothMakeup_{{1.0f, 1.0f}};
    std::array<float, 2> unvoicedSmooth_{{0.0f, 0.0f}};
    std::array<float, 2> convolveEnv_{{0.0f, 0.0f}};
    std::array<float, 2> convolveDynGain_{{1.0f, 1.0f}};

    std::array<BraidTimeChannel, 2> braidTime_{};

    int32_t shapeBandCount_ = 32;
    float shapeSemitonesPerBand_ = 3.385f;
    std::array<float, 3> shapePoles_{};
    std::array<float, kMaxShapeBands> shapeBandGain_{};
    std::array<Complex, kMaxShapeBands> shapePhaseCal_{};
    std::array<std::array<GammatoneBand, kMaxShapeBands>, 2> shapeBands_{};
    std::array<uint32_t, 2> shapeCtrlCounter_{{0, 0}};
    float mosaicFormantMix_ = 0.0f;

    std::array<std::array<ModalVoice, kModalCount>, 2> modalBank_{};
    std::array<float, 2> modalDense_{{0.0f, 0.0f}};
    std::array<std::array<float, 2>, 2> modalExcHp_{{}};
    std::array<float, 2> modalRefEnv_{{0.0f, 0.0f}};
    std::array<float, 2> modalOutEnv_{{0.0f, 0.0f}};
    std::array<float, 2> modalGainCorr_{{1.0f, 1.0f}};
    uint32_t modalCtrlCounter_ = 0;

    std::array<MosaicDirState, 2> mosaicState_{};
};

} // namespace nota::devices::fusion
