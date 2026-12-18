// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Built-in Nota Sampler (kind 1) — classic, slicing, time-stretch and modulation sampler.

#pragma once

#include "SamplerProgram.h"
#include "SamplerStretch.h"
#include "common/EnvShape.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/capabilities/ISampleInstrument.h"
#include "nota/dsp/capabilities/ILfoPreview.h"
#include "nota/dsp/rt/ExpressionTypes.h"
#include "nota/dsp/rt/SnapshotHistory.h"
#include "nota/media/SampleBuffer.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota {

class Sampler final : public dsp::Instrument,
                      public dsp::capabilities::ISampleInstrument,
                      public dsp::capabilities::ILfoPreview {
  public:
    enum Param {
        Volume = 0,
        Pan,
        Transpose,
        Detune,
        Start,
        End,
        Reverse,
        LoopMode,
        LoopStart,
        LoopEnd,
        Attack,
        Decay,
        Sustain,
        Release,
        FilterType,
        Cutoff,
        Resonance,
        VoiceMode,
        LoopXfade,
        FilterKeyTrack,
        VelAmount,
        Gain,
        Glide,
        PitchTrack,
        EnvCutoff,
        EnvAmount,
        Output,
        DCurve,
        RCurve,
        EnvExp,
        // ---- appended Phase 2 (LFO, Pitch Env, Filter Drive, Spread, Pan Random) ----
        LfoRate,
        LfoSync,
        LfoShape,
        LfoRetrig,
        LfoPitch,
        LfoCutoff,
        LfoVol,
        LfoPan,
        PitchEnvAtt,
        PitchEnvDec,
        PitchEnvAmt,
        FilterDrive,
        Spread,
        PanRandom,
        // ---- appended Phase 3a (Pitch Bend & Mod Wheel) ----
        Bend,
        BendRange,
        ModWheel,
        WheelLfo,
        WheelCutoff,
        // ---- appended Phase 3b (Sustain Pedal, Aftertouch & MPE) ----
        Pedal,
        MpePressure,
        PressureLevel,
        MpeSlide,
        // ---- appended Phase 3c (Filter Env, Slope, Notch, Vel -> Cutoff) ----
        FAttack,
        FDecay,
        FSustain,
        FRelease,
        FilterSlope,
        FilterNotch,
        VelFilter,
        // ---- appended Phase 3d (Sample Start modulation) ----
        VelStart,
        RandStart,
        kNumParams
    };

    Sampler();

    // ---- value maps (mirrored by SamplerModel.cs) -------------------------------------
    static double gainDb(float v) { return (std::clamp(v, 0.0f, 1.0f) - 0.5) * 48.0; } // ±24 dB
    static double glideSeconds(float v) {
        return v <= 0.001f ? 0.0 : 0.001 * std::pow(2000.0, std::clamp(v, 0.0f, 1.0f));
    } // 1 ms … 2 s
    static double envOctaves(float v) { return (std::clamp(v, 0.0f, 1.0f) - 0.5) * 12.0; } // ±6 oct
    static double lfoRateHz(float v) { return expMap(v, 0.05, 30.0); }
    static double lfoPitchSt(float v) { return (std::clamp(v, 0.0f, 1.0f) - 0.5) * 48.0; } // ±24 st
    static double lfoOctaves(float v) { return (std::clamp(v, 0.0f, 1.0f) - 0.5) * 12.0; } // ±6 oct
    static double pitchEnvSt(float v) { return (std::clamp(v, 0.0f, 1.0f) - 0.5) * 96.0; } // ±48 st
    static double filterDriveDb(float v) { return std::clamp(v, 0.0f, 1.0f) * 24.0; }      // 0..24 dB
    static double bendSemis(float v) { return std::round(24.0 * std::clamp(v, 0.0f, 1.0f)); }

    // ---- telemetry --------------------------------------------------------------------
    static constexpr int kTele = 10;
    int32_t scopeRead(float* out, int32_t maxN) const override;
    int32_t lfoPreview(int32_t part, int32_t side, int32_t lfo, float* output, int32_t count,
        dsp::capabilities::LfoPreviewPosition& position) const override;

    int32_t kind() const override { return 1; }
    const char* displayName() const override { return "Nota Sampler"; }

    // --- sample (persist / Drum Rack; not a plugin-param) ------------------
    std::shared_ptr<media::SampleBuffer> sample() const override { return sample_; }
    int32_t rootNote() const override { return rootNote_.load(std::memory_order_relaxed); }
    void setRoot(int32_t r) override { rootNote_.store(std::clamp(r, 0, 127), std::memory_order_relaxed); }
    bool loopEnabled() const override { return loopModeOf() > 0; }
    bool playsOneShot() const override;
    void setSample(std::shared_ptr<media::SampleBuffer> s, int32_t rootNote, bool loop) override;
    void setSampleRate(double sr) override;
    void setTransport(double beat, double samplesPerBeat, bool playing) override;

    std::vector<uint8_t> getState() const override;
    void setState(const uint8_t* data, int32_t size) override;
    std::vector<uint8_t> editState() const override;
    void setEditState(const uint8_t* data, int32_t size) override;
    void action(int32_t id, int32_t note, float velocity) override;

    float playPosition() const override { return playPos_.load(std::memory_order_relaxed); }
    int32_t activeVoiceCount() const override { return activeVoices_.load(std::memory_order_relaxed); }

    // --- plugin-params (automatable) --------------------------------------
    int32_t pluginParamCount() const override { return kNumParams; }
    std::string pluginParamId(int32_t i) const override;
    std::string pluginParamName(int32_t i) const override;
    float pluginParamGet(int32_t i) const override {
        return (i >= 0 && i < kNumParams) ? pn_[i].load(std::memory_order_relaxed) : 0.0f;
    }
    void pluginParamSet(int32_t i, float v) override {
        if (i >= 0 && i < kNumParams) pn_[i].store(std::clamp(v, 0.0f, 1.0f), std::memory_order_relaxed);
        wake();
    }
    int32_t pluginParamIndexOfId(const std::string& id) const override {
        for (int32_t i = 0; i < kNumParams; ++i)
            if (pluginParamId(i) == id) return i;
        return -1;
    }

    std::shared_ptr<dsp::Instrument> clone() const override;

    bool supportsMpe() const override { return true; }
    bool handlesSustain() const override { return true; }
    void controller(int32_t ctl, float value) override;
    void noteExpression(int32_t pitch, int32_t dim, float value) override;
    void noteOn(int32_t pitch, float velocity) override;
    void noteOff(int32_t pitch) override;
    void noteOffHeldBack(int32_t pitch) override;
    void allNotesOff() override;

    void render(float* out, int32_t frames) override;

    bool hasTail() const override { return true; }
    bool isIdle() const override { return idle_ && !needsIdleRender(); }
    bool outputAlwaysSilent() const override { return !needsIdleRender() && (idle_ || !sample_ || sample_->empty()); }
    bool needsIdleRender() const override {
        return preview_.load(std::memory_order_relaxed) != 0 || program_.hasPendingRetire() ||
               stretch_.hasPendingRetire();
    }
    void wake() override {
        idle_ = false;
        quietSamples_ = 0;
    }

  private:
    static constexpr uint64_t kIdleSamples = 16384;
    enum class Stage { Attack, Decay, Sustain, Release, Off };
    enum class PitchStage { Attack, Decay, Off };
    struct Voice {
        bool active = false;
        int32_t pitch = 0, dir = 1;
        double pos = 0.0, note = 0.0, cutoff = 20000.0;
        float velocity = 0.0f, env = 0.0f, fEnv = 0.0f;
        double ic1L = 0, ic2L = 0, ic1R = 0, ic2R = 0;
        double ic1L2 = 0, ic2L2 = 0, ic1R2 = 0, ic2R2 = 0;
        Stage stage = Stage::Attack, fStage = Stage::Attack;
        EnvShapeState shape, fShape;
        double start = 0.0, end = 0.0, cursor = 0.0, sourceBpm = 0.0;
        double beatCursor = 0.0;
        float fadeInSec = 0.001f, fadeOutSec = 0.001f, formantShift = 0.0f;
        SamplerPlayback playback = SamplerPlayback::Repitch;
        SamplerSliceLoop sliceLoop = SamplerSliceLoop::Off;
        bool sliced = false, trigger = false, preview = false, prime = false, keyUp = false, sustained = false;
        bool warped = false, beatInit = false;
        const SamplerStretchBank* bank = nullptr;
        double lfoPhase = 0.0;
        float lfoVal = 0.0f, lfoHold = 0.0f;
        float pEnv = 0.0f;
        PitchStage pStage = PitchStage::Attack;
        float panBias = 0.0f;
        dsp::VoiceExpr ex;
    };
    void startVoice(int32_t pitch, float velocity, bool preview);
    Voice* findFreeVoice(int limit);
    void publishProgram(SamplerProgram program);
    void readSlice(const Voice& voice, float& left, float& right) const;
    void readInterp(double pos, float& l, float& r) const;
    int loopModeOf() const {
        return std::clamp(static_cast<int>(std::lround(pn_[LoopMode].load(std::memory_order_relaxed) * 2.0f)), 0, 2);
    }
    bool isPedalDown() const noexcept { return pn_[Pedal].load(std::memory_order_relaxed) >= 0.5f && cc64_; }
    int voiceModeOf() const {
        return std::clamp(static_cast<int>(std::lround(pn_[VoiceMode].load(std::memory_order_relaxed) * 2.0f)), 0, 2);
    }
    int filterTypeOf() const {
        if (pn_[FilterNotch].load(std::memory_order_relaxed) >= 0.5f) return 4;
        return std::clamp(static_cast<int>(std::lround(pn_[FilterType].load(std::memory_order_relaxed) * 3.0f)), 0, 3);
    }
    static double expMap(double v, double lo, double hi) { return lo * std::pow(hi / lo, std::clamp(v, 0.0, 1.0)); }
    double secOf(Param p, double lo, double hi) const { return expMap(pn_[p].load(std::memory_order_relaxed), lo, hi); }
    static float svf(double& ic1, double& ic2, float xf, double a1, double a2, double a3, double k, int type);
    float nextRandomSigned() noexcept;
    static float randomSigned(uint32_t& state) noexcept;

    void publishIdle();
    void pushHeld(int32_t p);
    void popHeld(int32_t p);

    static constexpr int kCtl = 16;
    static constexpr int kHeld = 16;
    int32_t held_[kHeld] = {};
    int heldN_ = 0;
    int32_t lastNote_ = -1;
    static constexpr uint32_t kRandomSeed = 0x13579bdfu;
    uint32_t rngState_ = kRandomSeed;
    double globalLfoPhase_ = 0.0;
    struct LfoVoicePosition {
        float phase = -1.0f;
        float held = 0.0f;
    };
    static_assert(std::atomic<LfoVoicePosition>::is_always_lock_free);
    std::atomic<LfoVoicePosition> lfoPosition_{LfoVoicePosition{}};
    dsp::GlobalExpr gexpr_;
    bool cc64_ = false;
    mutable std::atomic<float> tele_[kTele] = {};
    static constexpr int kVoices = 16;
    Voice voices_[kVoices];
    std::shared_ptr<media::SampleBuffer> sample_;
    dsp::SnapshotHistory<SamplerProgram> program_;
    dsp::SnapshotHistory<SamplerStretchBank> stretch_;
    std::atomic<int32_t> preview_{0};
    double samplesPerBeat_ = 0.0;
    std::atomic<int32_t> rootNote_{60};
    double sampleRate_ = 44100.0;
    std::atomic<float> playPos_{-1.0f};
    std::atomic<int32_t> activeVoices_{0};
    std::atomic<float> pn_[kNumParams];

    bool idle_ = false;
    uint64_t quietSamples_ = 0;
};

} // namespace nota
