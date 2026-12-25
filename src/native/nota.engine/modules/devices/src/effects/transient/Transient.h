// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Nota Transient (specs/151): level-independent attack / sustain shaping, no threshold.
// One stereo-linked gain from the key (this track or a sidechain, through the key high-pass),
// applied to the whole signal or to the band under / over Split, then Gain, Clip and Dry/wet.
// Zero latency unless Lookahead is on (a fixed kLookaheadMs, research R10). Telemetry for the
// card and MCP: contracts/telemetry.md.
#pragma once
#include "TransientDetector.h"
#include "TransientLookahead.h"
#include "TransientParams.h"
#include <nota/dsp/Device.h>
#include <nota/dsp/primitives/SvfFilter.h>
#include <nota/dsp/rt/Parameter.h>
#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::devices {
class Transient final : public dsp::Device {
  public:
    Transient();
    const char* displayName() const override { return "Nota Transient"; }
    int32_t builtinKind() const override { return 31; }
    int32_t paramCount() const override { return transient::Count; }
    const char* paramName(int32_t index) const override;
    float paramMin(int32_t index) const override;
    float paramMax(int32_t index) const override;
    float getParam(int32_t index) const override;
    void setParam(int32_t index, float value) override;
    std::shared_ptr<dsp::Device> clone() const override;
    void setSampleRate(double sr, int32_t maxBlock) override;
    void process(float* buf, int32_t frames) override;
    int32_t latencySamples() const override { return transient::isOn(get(transient::Lookahead)) ? laN_ : 0; }
    // Lookahead changes the latency, so it is a setup switch like the Dynamic EQ's: kept out of
    // automation, modulation and MIDI Learn, and set where the engine recomputes compensation.
    bool isLatencyConfigurationParam(int32_t index) const override { return index == transient::Lookahead; }
    uint32_t paramFlags(int32_t index) const override {
        return index == transient::Lookahead ? dsp::kParamConfig : dsp::Device::paramFlags(index);
    }
    int32_t scopeRead(float* out, int32_t maxSamples) const override;
    std::string deviceText(int32_t id) const override;

    // Sleep: the followers hold a level for up to Release; settled after a quiet hangover.
    bool hasTail() const override { return true; }
    bool isIdle() const override { return idle_; }
    void wake() override;

    bool acceptsSidechain() const override { return true; }
    int32_t sidechainSourceTrackId() const override { return source_.load(std::memory_order_relaxed); }
    void setSidechainSourceTrackId(int32_t id) override { source_.store(id, std::memory_order_relaxed); }
    void setSidechain(const float* interleaved, int32_t frames) override {
        scBuf_ = interleaved;
        scFrames_ = frames;
    }

    // Scope layout (contracts/telemetry.md).
    enum Scalar : int32_t {
        S_AtkGain = 0,
        S_SusGain,
        S_Gain,
        S_InPk,
        S_OutPk,
        S_KeyPk,
        S_SampleRate,
        S_ExtKey,
        S_EnvMs,
        S_Clipping,
        kScope
    };
    static constexpr int32_t kEnvN = 2048, kKeyN = 2048;

  private:
    static constexpr uint64_t kIdleSamples = 16384;
    static constexpr int32_t kFocusFade = 1024; // a Focus change cross-fades over ~20 ms
    static constexpr float kEnvMs = 1.0f;

    float get(int32_t i) const { return params_[static_cast<std::size_t>(i)].load(std::memory_order_relaxed); }
    void updateFilters();
    void idleTelemetry();
    void clearHistory();

    std::array<std::atomic<float>, transient::Count> params_{};
    std::atomic<int32_t> source_{-1};
    const float* scBuf_ = nullptr;
    int32_t scFrames_ = 0;
    double sr_ = 48000.0;
    transient::Detector detector_;
    dsp::BlockRamp gainRamp_, mixRamp_, clipRamp_;
    uint64_t quietSamples_ = 0;
    bool idle_ = false;

    // Focus: LR4 band split per channel; dry = low + high (the same allpass) so Dry/wet stays in phase.
    std::array<dsp::Lr4Splitter, 2> split_{};
    float splitHz_ = -1.0f;
    bool splitLive_ = false;
    transient::FocusMode focus_ = transient::FocusMode::Full, focusPrev_ = transient::FocusMode::Full;
    int32_t fadeLeft_ = 0;

    // Key high-pass: up to two stages per channel (12 / 24 dB/oct).
    std::array<std::array<dsp::SvfFilter, 2>, 2> keyHp_{};
    float keyHz_ = -1.0f;
    int32_t keyStages_ = 0;

    // Lookahead (research R10): the input, the filtered key (for Listen) and both gain parts go
    // through delay lines of laMax_ samples, sized in setSampleRate, and are read laN_ back with
    // Lookahead on (0 back off). The attack pre-ramp looks Rise further ahead (TransientLookahead.h).
    std::vector<float> laIn_, laKey_, laAtk_, laSus_;
    int32_t laN_ = 0, laMax_ = 1, laW_ = 0;
    transient::PreRamp preRamp_;
    bool laOn_ = false;

    // Telemetry: scalars, four 1 ms rings and the raw key. Each entry is atomic: the audio thread
    // writes while the card and MCP copy the rings (relaxed: a reader may mix old and new entries).
    std::atomic<float> atkA_{0.0f}, susA_{0.0f}, gainA_{0.0f}, inPkA_{0.0f}, outPkA_{0.0f}, keyPkA_{0.0f};
    std::atomic<float> extA_{0.0f}, clipA_{0.0f};
    std::array<std::atomic<float>, kEnvN> envMax_{}, envMin_{}, envAtk_{}, envSus_{};
    std::array<std::atomic<float>, kKeyN> keyRing_{};
    std::atomic<int32_t> envW_{0}, keyW_{0};
    int32_t envDecim_ = 48, envCnt_ = 0;
    float bMax_ = 0.0f, bMin_ = 0.0f, bAtk_ = 0.0f, bSus_ = 0.0f;
};
} // namespace nota::devices
