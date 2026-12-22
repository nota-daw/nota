// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

// Stereo transposition, single-sideband translation and ring modulation.
#pragma once
#include "ShifterEnvelope.h"
#include "ShifterHilbert.h"
#include "ShifterParams.h"
#include "ShifterPitchEngine.h"
#include "common/SongLfoClock.h"
#include <nota/dsp/Device.h>
#include <nota/dsp/MidiTypes.h>
#include <nota/dsp/capabilities/IStereoLfoPreview.h>
#include <nota/dsp/primitives/DelayLine.h>
#include <nota/dsp/primitives/Oversampler.h>
#include <nota/dsp/primitives/SvfFilter.h>
#include <array>
#include <atomic>
#include <cstdint>
#include <memory>

namespace nota::devices {
class Shifter final : public dsp::Device, public dsp::capabilities::IStereoLfoPreview {
  public:
    Shifter();
    const char* displayName() const override { return "Nota Shifter"; }
    int32_t builtinKind() const override { return 30; }
    int32_t paramCount() const override { return shifter::Count; }
    const char* paramName(int32_t index) const override;
    float getParam(int32_t index) const override;
    void setParam(int32_t index, float value) override;
    std::shared_ptr<dsp::Device> clone() const override;
    void setSampleRate(double sr, int32_t maxBlock) override;
    void setTransport(double beat, double spb, bool playing) override;
    void process(float* buf, int32_t frames) override;
    bool hasTail() const override { return true; }
    bool isIdle() const override { return idle_; }
    void wake() override;
    bool acceptsSidechain() const override { return true; }
    bool wantsMidiKey() const override { return true; }
    bool wantsMidiKeyWhenSilent() const override { return true; }
    int32_t sidechainSourceTrackId() const override { return source_.load(std::memory_order_relaxed); }
    void setSidechainSourceTrackId(int32_t id) override { source_.store(id, std::memory_order_relaxed); }
    void setMidiKeyBlock(const dsp::MidiKeyBlock& block) override {
        // Automation slicing advances its running note book before process().
        key_ = block;
        if (block.start) {
            start_ = *block.start;
            key_.start = &start_;
        }
    }
    int32_t stereoLfoPreview(float* left, float* right, int32_t count, float& phase) const override;

  private:
    static constexpr int32_t kChunk = 64;

    struct Channel {
        dsp::DelayLine echo;
        shifter::PrecisionHilbert hilbert;
        dsp::SvfFilter toneFilter;
        double carrier = 0.0;
        float detuneSmooth = 0.0f;
        float lfoSmooth = 0.0f;
        float prevShift = 0.0f;
        float shiftedMix = 0.0f;
        float fbDcX = 0.0f;
        float fbDcY = 0.0f;
        float driveDcX = 0.0f;
        float driveDcY = 0.0f;
        float previousWet = 0.0f;
        float transitionFrom = 0.0f;
    };

    shifter::Values values() const;
    void resetDelayPath() noexcept;
    void resetModulationPath(int mode) noexcept;

    std::array<std::atomic<float>, shifter::Count> params_{};
    std::array<Channel, 2> channels_{};
    shifter::StereoPitchEngine pitchEngine_{};
    shifter::StereoEnvelopeFollower follower_{};
    dsp::Oversampler modOversampler_{};
    dsp::Oversampler driveOversampler_{};
    std::atomic<int32_t> source_{-1};
    dsp::MidiKeyBlock key_{};
    dsp::MidiKeyNotes start_{};
    int note_ = -1;
    int lastMode_ = -1;
    bool lastDelay_ = false;
    bool lastDrive_ = false;
    float transition_ = 1.0f;
    float glideNote_ = 60.0f;
    float baseSmooth_ = 0.0f;
    float wheelSmooth_ = 0.0f;
    float lastToneHz_ = -1.0f;
    SongLfoClock clock_;
    double sr_ = 48000.0;
    double spb_ = 24000.0;
    double cycles_ = 0.0;
    double spinCycles_ = 0.0;
    std::atomic<double> previewCycles_{0.0};
    std::atomic<double> previewSpin_{0.0};
    float mix_ = 1.0f;
    float delaySamples_ = 0.0f;
    float compDelay_ = 0.0f;
    float window_ = 0.0f;
    float feedback_ = 0.0f;
    int32_t silent_ = 0;
    bool idle_ = false;
    bool first_ = true;
};
} // namespace nota::devices
