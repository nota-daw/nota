// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota EQ-8 (device kind 0) — an eight-band FabFilter-class parametric equalizer:
// 10 filter shapes, slopes 6..96 dB/oct + Brickwall, per-band Stereo/M/S/L/R routing,
// Zero Latency (Vicanek analog-matched biquads), Natural Phase (2x oversampling),
// Linear Phase (UPOLS FFT with PDC), Adaptive Q, Character, Perceptual Auto Gain,
// Band Solo audition, and Pre/Post/Peak/External Sidechain 256-pt analyzers.

#pragma once

#include "common/DeviceMath.h"
#include "common/EqFilterBank.h"
#include "common/EqLinearPhase.h"
#include "common/SlotAnnotationState.h"
#include <nota/dsp/capabilities/ISlotAnnotationDevice.h>
#include "nota/dsp/primitives/BiquadCascade.h"
#include "nota/dsp/primitives/Oversampler.h"
#include "nota/dsp/primitives/SpectrumAnalyzer.h"

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <mutex>
#include <string>
#include <vector>

namespace nota {

class Eq : public Device, public dsp::capabilities::ISlotAnnotationDevice {
  public:
    static constexpr int kBands = 8;
    static constexpr int kPerBand = 5; // On, Type, Freq, Gain, Q
    enum { On = 0, Type = 1, Freq = 2, Gain = 3, Q = 4 };
    // Filter types (per band, 0..5 legacy preserved, 6..9 extended).
    enum {
        LowCut = devices::EqFilterBank::LowCut,
        LowShelf = devices::EqFilterBank::LowShelf,
        Bell = devices::EqFilterBank::Bell,
        Notch = devices::EqFilterBank::Notch,
        HighShelf = devices::EqFilterBank::HighShelf,
        HighCut = devices::EqFilterBank::HighCut,
        BandPass = devices::EqFilterBank::BandPass,
        TiltShelf = devices::EqFilterBank::TiltShelf,
        FlatTilt = devices::EqFilterBank::FlatTilt,
        AllPass = devices::EqFilterBank::AllPass,
        kNumTypes = devices::EqFilterBank::kNumShapes,
    };
    enum { ChStereo = 0, ChMid = 1, ChSide = 2, ChLeft = 3, ChRight = 4, kNumChannels = 5 };
    enum { PhaseZero = 0, PhaseNatural = 1, PhaseLinear = 2 };

    static constexpr int kBandParams = kBands * kPerBand; // 40 — the original layout
    enum {
        SlopeBase = kBandParams,          // 40..47: Slope ID 0..8
        ChannelBase = SlopeBase + kBands, // 48..55: Channel 0..4
        Scale = ChannelBase + kBands,     // 56: 0..200 %
        Output,                           // 57: -24..+24 dB
        AutoGain,                         // 58: 0/1
        Analyzer,                         // 59: 0=Pre, 1=Post, 2=Off
        AnaRange,                         // 60: 0=60, 1=90, 2=120
        AnaPeak,                          // 61: 0/1
        Labels,                           // 62: 0/1
        View,                             // 63: 0=L, 1=S, 2=XL
        PhaseMode,                        // 64: 0=Zero, 1=Natural, 2=Linear (PDC config)
        LinQuality,                       // 65: 0=Low, 1=Med, 2=High, 3=Max (PDC config)
        GraphRange,                       // 66: 0=±3, 1=±6, 2=±12, 3=±18, 4=±30 dB
        AnaTilt,                          // 67: 0=0, 1=1.5, 2=3.0, 3=4.5, 4=6.0 dB/oct
        AnaSpeed,                         // 68: 0=Slow, 1=Med, 2=Fast
        AnaFreeze,                        // 69: 0/1
        Collision,                        // 70: 0/1
        PianoRuler,                       // 71: 0/1
        SoloBand,                         // 72: 0=Off, 1..8=Band N
        AdaptiveQ,                        // 73: 0/1
        Character,                        // 74: 0=Clean, 1=Warm
        kNumParams
    }; // 75
    enum { AnaPre = 0, AnaPost = 1, AnaOff = 2 };

    // Telemetry slots (scopeRead).
    enum {
        S_InPeak = 0,
        S_OutPeak,
        S_AutoGain,
        S_SampleRate,
        S_Cpu,
        S_Analysed,
        S_Latency,
        S_Bands,
        S_ScValid,
        S_KeyLive,
        kTele = 16
    };
    static constexpr int kSpec = dsp::SpectrumAnalyzer::kPoints;
    static constexpr int kPreAt = kTele, kPostAt = kTele + kSpec, kPeakAt = kTele + 2 * kSpec,
                         kScAt = kTele + 3 * kSpec;
    static constexpr int kScope = kTele + 4 * kSpec;

    Eq();
    void setSampleRate(double sr, int32_t maxBlock) override;
    void process(float* buf, int32_t frames) override;

    bool acceptsSidechain() const override { return true; }
    int32_t sidechainSourceTrackId() const override { return scTrackId_.load(std::memory_order_relaxed); }
    void setSidechainSourceTrackId(int32_t id) override { scTrackId_.store(id, std::memory_order_relaxed); }
    void setSidechain(const float* interleaved, int32_t frames) override {
        scBuf_ = interleaved;
        scFrames_ = frames;
    }

    int32_t latencySamples() const override;
    bool isLatencyConfigurationParam(int32_t i) const override { return i == PhaseMode || i == LinQuality; }

    bool hasTail() const override { return false; }
    bool isIdle() const override { return idle_; }
    void wake() override;

    const char* displayName() const override { return "Nota EQ-8"; }
    int32_t builtinKind() const override { return 0; }

    int32_t paramCount() const override { return kNumParams; }
    const char* paramName(int32_t i) const override;
    uint32_t paramFlags(int32_t i) const override;
    float paramMin(int32_t i) const override;
    float paramMax(int32_t i) const override;
    float getParam(int32_t i) const override;
    void setParam(int32_t i, float v) override;

    int32_t scopeRead(float* out, int32_t maxSamples) const override;
    void deviceAction(int32_t id, int32_t iarg, float farg) override;
    std::string deviceText(int32_t id) const override;

    static constexpr size_t kLabelMax = devices::SlotAnnotationState::kLabelMax;
    static constexpr size_t kNoteMax = devices::SlotAnnotationState::kNoteMax;
    std::vector<uint8_t> getState() const override { return annotations_.encode(); }
    void setState(const uint8_t* data, int32_t size) override { annotations_.decode(data, size); }
    const std::string& bandLabel(int b) const { return annotations_.label(b); }
    const std::string& bandNote(int b) const { return annotations_.note(b); }
    void setBandText(int b, const std::string& label, const std::string& note) { annotations_.set(b, label, note); }

    int32_t slotAnnotationCount() const override { return kBands; }
    const std::string& slotAnnotationLabel(int32_t slot) const override { return bandLabel(slot); }
    const std::string& slotAnnotationNote(int32_t slot) const override { return bandNote(slot); }
    void setSlotAnnotationText(int32_t slot, const std::string& label, const std::string& note) override {
        setBandText(slot, label, note);
    }

  private:
    devices::SlotAnnotationState annotations_;

    static constexpr int kMaxSec = devices::EqFilterBank::kMaxSections;
    static constexpr int kCtrl = 16;
    static constexpr int kMaxOsBlock = 4096;
    static constexpr int kAutoKeys = Scale + 1;
    static constexpr uint64_t kIdleSamples = 16384;

    float get(int i) const { return p_[i].load(std::memory_order_relaxed); }
    float bp(int b, int f) const { return p_[b * kPerBand + f].load(std::memory_order_relaxed); }
    bool bandOn(int b) const { return bp(b, On) > 0.5f; }
    int typeOf(int b) const { return std::clamp(static_cast<int>(std::lround(bp(b, Type))), 0, kNumTypes - 1); }
    int slopeOf(int b) const {
        return std::clamp(static_cast<int>(std::lround(get(SlopeBase + b))), 0, devices::EqFilterBank::kNumSlopes - 1);
    }
    int channelOf(int b) const {
        return std::clamp(static_cast<int>(std::lround(get(ChannelBase + b))), 0, kNumChannels - 1);
    }
    int phaseMode() const { return std::clamp(static_cast<int>(std::lround(get(PhaseMode))), 0, 2); }
    int linQuality() const { return std::clamp(static_cast<int>(std::lround(get(LinQuality))), 0, 3); }
    static bool hasGain(int ty) { return devices::EqFilterBank::shapeUsesGain(ty); }
    void setBand(int b, float on, int type, float freq, float gain, float q);

    static double clampd(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }
    static double settle(double v, double target, double eps) { return std::fabs(v - target) < eps ? target : v; }
    static float db(float lin) { return lin > 1e-6f ? 20.0f * std::log10(lin) : -120.0f; }

    static int buildBand(
        dsp::BiquadCoeffs* out, int type, int slope, double sr, double f0, double gainDb, double q, bool adaptiveQ);
    void processBlockZeroOrNatural(float* buf, int32_t frames, bool natural, int soloIdx, const bool* on, const int* ty,
        const int* ch, const int* sl, const double* tF, const double* tG, const double* tQ, bool adaptiveQ);

    bool analyse() const;
    int analyzerMode() const { return std::clamp(static_cast<int>(std::lround(get(Analyzer))), 0, 2); }
    static double nowSeconds() {
        return std::chrono::duration<double>(std::chrono::steady_clock::now().time_since_epoch()).count();
    }

    struct BandCache {
        bool valid = false;
        bool settled = false;
        double sr = -1.0;
        double scale = -1.0;
        float rawOn = 0.0f, rawType = 0.0f, rawFreq = 0.0f, rawGain = 0.0f, rawQ = 0.0f;
        float rawSlope = 0.0f, rawCh = 0.0f;
        bool rawAdaptiveQ = false;
        bool on = false;
        int ty = 0, ch = 0, sl = 0, nSec = 0;
        double tF = 0.0, tG = 0.0, tQ = 0.0;
        dsp::BiquadCoeffs coeffs[kMaxSec]{};
    };

    double sr_ = 44100.0;
    int32_t maxOsBlock_ = kMaxOsBlock;
    std::atomic<float> p_[kNumParams] = {};
    std::atomic<uint32_t> paramGen_{1};
    uint32_t cachedGen_ = 0;
    double cachedSr_ = -1.0;
    double cachedFallSr_ = -1.0;
    int32_t cachedFallFrames_ = -1;
    float cachedFall_ = 1.0f;
    double cachedGlideSr_ = -1.0;
    double cachedGlide_ = 0.0;
    double cachedScale_ = 1.0, cachedOutTarget_ = 1.0;
    int cachedPhase_ = PhaseZero, cachedLinQual_ = devices::EqLinearPhase::Med, cachedSoloIdx_ = -1;
    bool cachedAdaptiveQ_ = false, cachedWarm_ = false, cachedAutoOn_ = false;
    bool cachedOn_[kBands] = {};
    int cachedTy_[kBands] = {}, cachedCh_[kBands] = {}, cachedSl_[kBands] = {};
    double cachedTf_[kBands] = {}, cachedTg_[kBands] = {}, cachedTq_[kBands] = {};
    int act_[kBands] = {}, nAct_ = 0;
    dsp::BiquadChannel rt_[kBands] = {};
    bool allStereo_ = true;
    bool anyMoving_ = false;
    bool scRingHasData_ = false;
    uint32_t scZeroedSamples_ = 0;
    dsp::BiquadCascade bands_[kBands];
    dsp::BiquadCascade soloCascade_;
    BandCache bandCache_[kBands]{};
    int cfgKey_[kBands] = {};
    int lastPhase_ = PhaseZero;
    int lastSoloKey_ = -1;
    bool wasSolo_ = false;
    bool linDirty_ = true;
    int lastLinQuality_ = devices::EqLinearPhase::Med;
    float autoKey_[kAutoKeys] = {};
    double autoSr_ = -1.0, autoDb_ = 0.0;
    bool autoLastAdaptive_ = false;
    double autoCur_ = 1.0, outCur_ = 1.0;
    float warmDcY1_[2] = {};
    bool lastWarm_ = false;
    bool primed_ = false;
    int32_t ctrlLeft_ = 0;
    int32_t ctrlPos_ = 0;
    double glF_[kBands] = {}, glG_[kBands] = {}, glQ_[kBands] = {};
    bool glMoving_[kBands] = {};

    dsp::Oversampler os_;
    devices::EqLinearPhase linPhase_;

    uint64_t quietSamples_ = 0;
    bool idle_ = false;

    std::atomic<int32_t> scTrackId_{-1};
    const float* scBuf_ = nullptr;
    int32_t scFrames_ = 0;

    float inPk_ = 0.0f, outPk_ = 0.0f;
    std::atomic<float> inPkA_{-120.0f}, outPkA_{-120.0f}, autoA_{0.0f}, srA_{44100.0f}, keyLive_{0.0f};
    std::atomic<bool> resetPk_{false};

    // 0 = Pre, 1 = Post, 2 = Sidechain
    std::vector<float> ring_[3];
    uint32_t ringMask_ = 0;
    std::atomic<uint32_t> ringW_{0};
    std::atomic<uint64_t> scEpoch_{0};
    mutable std::mutex mx_;
    mutable dsp::SpectrumAnalyzer ana_[3];
    mutable double lastAnaS_ = -1.0;
    mutable bool anaValid_ = false;
    mutable bool scValid_ = false;
};

} // namespace nota
