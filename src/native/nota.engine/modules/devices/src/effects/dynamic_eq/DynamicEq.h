// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Dynamic EQ-8 (device kind 13) — 8-band FabFilter-class dynamic equalizer:
// 10 shapes, slopes 6..96 dB/oct + Brickwall, Stereo/M/S/L/R routing + channel-matched key
// detection, Zero Latency (Vicanek) & Natural Phase (2x oversampling), Auto Threshold,
// soft/brick-hard Knee, 3 ms Lookahead PDC, Pre/Post/Peak/Sidechain 256-pt analyzers,
// Solo bandpass audition, and undoable UTF-8 band annotations.

#pragma once

#include "common/DeviceMath.h"
#include "common/EqFilterBank.h"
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

class DynamicEq : public Device, public dsp::capabilities::ISlotAnnotationDevice {
  public:
    static constexpr int kBands = 8;
    static constexpr int kPerBand = 10;
    enum { On = 0, Type = 1, Freq = 2, Gain = 3, Q = 4, Mode = 5, Thresh = 6, Range = 7, Attack = 8, Release = 9 };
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
    enum { DynOff = 0, DynAbove = 1, DynBelow = 2 };
    enum { AnaPre = 0, AnaPost = 1, AnaOff = 2 };

    static constexpr int kBandParams = kBands * kPerBand; // 80
    enum {
        Output = kBandParams,                  // 80
        Sidechain = Output + 1,                // 81
        Solo = Output + 2,                     // 82
        Dynamics = Output + 3,                 // 83
        KeyBase = Output + 4,                  // 84..91
        View = KeyBase + kBands,               // 92
        SlopeBase = View + 1,                  // 93..100
        ChannelBase = SlopeBase + kBands,      // 101..108
        AutoThreshBase = ChannelBase + kBands, // 109..116
        KneeBase = AutoThreshBase + kBands,    // 117..124
        Analyzer = KneeBase + kBands,          // 125
        AnaRange = Analyzer + 1,               // 126
        AnaPeak = Analyzer + 2,                // 127
        AnaTilt = Analyzer + 3,                // 128
        AnaFreeze = Analyzer + 4,              // 129
        Collision = Analyzer + 5,              // 130
        GraphRange = Analyzer + 6,             // 131
        PianoRuler = Analyzer + 7,             // 132
        Labels = Analyzer + 8,                 // 133
        PhaseMode = Analyzer + 9,              // 134: 0=Zero, 1=Natural
        Lookahead = Analyzer + 10,             // 135: 0/1 (3 ms PDC when on)
        AnaSpeed = Analyzer + 11,              // 136: 0=Slow, 1=Med, 2=Fast
        kNumParams
    }; // 137

    // Telemetry slots (scopeRead).
    enum {
        S_Gain = 0,
        S_Level = 8,
        S_SampleRate = 16,
        S_Cpu,
        S_Analysed,
        S_InPeak,
        S_OutPeak,
        S_KeyLive,
        S_Bands,
        S_Latency,
        S_ScValid,
        kTele = 32
    };
    static constexpr int kLegacySpec = 96;
    static constexpr int kSpec = dsp::SpectrumAnalyzer::kPoints; // 256
    static constexpr int kSpecAt = kTele;
    static constexpr int kScope = kTele + kLegacySpec; // 128 (legacy maxSamples compat)
    static constexpr int kPreAt = kTele;
    static constexpr int kPostAt = kTele + kSpec;
    static constexpr int kPeakAt = kTele + 2 * kSpec;
    static constexpr int kScAt = kTele + 3 * kSpec;
    static constexpr int kExtendedScope = kTele + 4 * kSpec; // 1056

    DynamicEq();
    void setSampleRate(double sr, int32_t maxBlock) override;

    bool acceptsSidechain() const override { return true; }
    int32_t sidechainSourceTrackId() const override { return scTrackId_.load(std::memory_order_relaxed); }
    void setSidechainSourceTrackId(int32_t id) override { scTrackId_.store(id, std::memory_order_relaxed); }
    void setSidechain(const float* interleaved, int32_t frames) override {
        scBuf_ = interleaved;
        scFrames_ = frames;
    }

    int32_t latencySamples() const override { return get(Lookahead) >= 0.5f ? lookaheadSamples_ : 0; }
    bool isLatencyConfigurationParam(int32_t i) const override { return i == Lookahead; }

    void process(float* buf, int32_t frames) override;

    bool hasTail() const override { return false; }
    bool isIdle() const override { return idle_; }
    void wake() override;

    const char* displayName() const override { return "Nota Dynamic EQ-8"; }
    int32_t builtinKind() const override { return 13; }

    int32_t paramCount() const override { return kNumParams; }
    const char* paramName(int32_t i) const override;
    uint32_t paramFlags(int32_t i) const override;
    float paramMin(int32_t i) const override;
    float paramMax(int32_t i) const override;
    float getParam(int32_t i) const override;
    void setParam(int32_t i, float v) override;

    int32_t scopeRead(float* out, int32_t maxSamples) const override;
    void deviceAction(int32_t id, int32_t iarg, float farg) override;
    float gainReductionDb() const override;
    std::string deviceText(int32_t id) const override;

    std::vector<uint8_t> getState() const override { return annotations_.encode(); }
    void setState(const uint8_t* data, int32_t size) override { annotations_.decode(data, size); }
    int32_t slotAnnotationCount() const override { return kBands; }
    const std::string& slotAnnotationLabel(int32_t slot) const override { return annotations_.label(slot); }
    const std::string& slotAnnotationNote(int32_t slot) const override { return annotations_.note(slot); }
    void setSlotAnnotationText(int32_t slot, const std::string& label, const std::string& note) override {
        annotations_.set(slot, label, note);
    }

  private:
    static constexpr int kMaxSec = devices::EqFilterBank::kMaxSections;
    static constexpr int kCtrl = 16;
    static constexpr int kMaxOsBlock = 4096;
    static constexpr int kMaxLookahead = 768; // > 3 ms @ 192 kHz
    static constexpr int kMidChunk = 512;
    static constexpr double kGlideS = 0.02;
    static constexpr uint64_t kIdleSamples = 16384;

    float get(int i) const { return p_[i].load(std::memory_order_relaxed); }
    float bp(int b, int f) const { return p_[b * kPerBand + f].load(std::memory_order_relaxed); }
    int typeOf(int b) const { return std::clamp(static_cast<int>(std::lround(bp(b, Type))), 0, kNumTypes - 1); }
    int slopeOf(int b) const {
        return std::clamp(static_cast<int>(std::lround(get(SlopeBase + b))), 0, devices::EqFilterBank::kNumSlopes - 1);
    }
    int channelOf(int b) const {
        return std::clamp(static_cast<int>(std::lround(get(ChannelBase + b))), 0, kNumChannels - 1);
    }
    int modeOf(int b) const { return std::clamp(static_cast<int>(std::lround(bp(b, Mode))), 0, 2); }
    int analyzerMode() const { return std::clamp(static_cast<int>(std::lround(get(Analyzer))), 0, 2); }
    bool bandOn(int b) const { return bp(b, On) > 0.5f; }
    bool keyExt(int b) const { return get(Sidechain) >= 0.5f || get(KeyBase + b) >= 0.5f; }
    bool bandDyn(int b) const;
    void band(int b, float on, int type, float freq, float gain, float q, int mode = DynOff, float thr = -24.0f,
        float range = -6.0f, float atk = 10.0f, float rel = 120.0f);

    static double clampd(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }
    static double settle(double v, double target, double eps) { return std::fabs(v - target) < eps ? target : v; }
    static float db(float lin) { return lin > 1e-6f ? 20.0f * std::log10(lin) : -120.0f; }

    bool analyse() const;
    static double nowSeconds() {
        return std::chrono::duration<double>(std::chrono::steady_clock::now().time_since_epoch()).count();
    }

    devices::SlotAnnotationState annotations_;
    double sr_ = 44100.0;
    int32_t lookaheadSamples_ = 132;
    int32_t maxOsBlock_ = kMaxOsBlock;
    std::atomic<float> p_[kNumParams] = {};
    std::atomic<uint32_t> paramGen_{1};
    uint32_t cachedGen_ = 0;
    double cachedSr_ = -1.0, cachedDspSr_ = -1.0;
    double cachedGlideC_ = 0.0, cachedDetC_ = 0.0, cachedAutoC_ = 0.0;
    double cachedFallSr_ = -1.0;
    int32_t cachedFallFrames_ = -1;
    float cachedFall_ = 1.0f;
    bool cachedAllExt_ = false, cachedDynMaster_ = true, cachedLookOn_ = false;
    double cachedOutGain_ = 1.0;
    int cachedPhase_ = 0, cachedSolo_ = -1;
    bool cachedOn_[kBands] = {}, cachedDyn_[kBands] = {}, cachedHasGain_[kBands] = {};
    bool cachedKeyExt_[kBands] = {}, cachedAutoThr_[kBands] = {}, glMoving_[kBands] = {};
    bool bandSettled_[kBands] = {};
    int cachedMode_[kBands] = {}, cachedType_[kBands] = {}, cachedSlope_[kBands] = {}, cachedCh_[kBands] = {};
    dsp::BiquadChannel cachedRt_[kBands] = {};
    double cachedTf_[kBands] = {}, cachedTg_[kBands] = {}, cachedTq_[kBands] = {};
    double cachedF0_[kBands] = {}, cachedGStat_[kBands] = {}, cachedQ_[kBands] = {};
    double cachedThr_[kBands] = {}, cachedRange_[kBands] = {}, cachedInvKnee_[kBands] = {};
    double cachedAtkMs_[kBands] = {}, cachedRelMs_[kBands] = {};
    double cachedAtkC_[kBands] = {}, cachedRelC_[kBands] = {};
    int act_[kBands] = {}, nAct_ = 0;
    int detAct_[kBands] = {}, nDetAct_ = 0;
    bool anyDyn_ = false, anyAutoThr_ = false, anyNonStereo_ = false, anyKeyExt_ = false, anyMoving_ = false;
    bool scRingHasData_ = false;
    uint32_t scZeroedSamples_ = 0;
    dsp::BiquadCascade bands_[kBands];
    dsp::BiquadCascade soloCascade_;
    dsp::BiquadSection detSect_[kBands];
    double detEnv_[kBands] = {};
    double autoEnv_[kBands] = {};
    double dynDb_[kBands] = {};
    double dynAppliedDb_[kBands] = {};
    double glF_[kBands] = {}, glG_[kBands] = {}, glQ_[kBands] = {};
    bool wasOn_[kBands] = {};
    int lastChannel_[kBands] = {};
    int lastPhase_ = 0;
    int lastSoloKey_ = -1;
    bool lastLookahead_ = false;
    bool primed_ = false;
    int32_t ctrlLeft_ = 0;

    dsp::Oversampler os_;
    std::vector<float> lookBuf_;
    int32_t lookWrite_ = 0;

    double lvlDisp_[kBands] = {};
    std::atomic<float> gr_[kBands];
    std::atomic<float> lvlA_[kBands];
    float inPk_ = 0.0f, outPk_ = 0.0f;
    std::atomic<float> inPkA_{-120.0f}, outPkA_{-120.0f}, srA_{44100.0f}, keyLive_{0.0f};
    std::atomic<bool> resetPk_{false};

    uint64_t quietSamples_ = 0;
    bool idle_ = false;

    std::atomic<int32_t> scTrackId_{-1};
    const float* scBuf_ = nullptr;
    int32_t scFrames_ = 0;

    // 0 = Pre, 1 = Post, 2 = Sidechain
    std::vector<float> ring_[3];
    uint32_t ringMask_ = 0;
    std::atomic<uint32_t> ringW_{0};
    mutable std::mutex mx_;
    mutable dsp::SpectrumAnalyzer ana_[3];
    mutable double lastAnaS_ = -1.0;
    mutable bool anaValid_ = false;
    mutable bool scValid_ = false;
};

} // namespace nota
