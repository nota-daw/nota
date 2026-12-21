// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

// Stereo transposition, single-sideband translation and ring modulation.
#pragma once
#include "ShifterParams.h"
#include "common/AllpassHilbert.h"
#include "common/SongLfoClock.h"
#include <nota/dsp/Device.h>
#include <nota/dsp/MidiTypes.h>
#include <nota/dsp/capabilities/IStereoLfoPreview.h>
#include <nota/dsp/primitives/DelayLine.h>
#include <nota/dsp/primitives/Envelope.h>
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
    struct Channel {
        dsp::DelayLine pitch, echo;
        AllpassHilbert hilbert;
        double grain = 0, carrier = 0;
        // Fractional zero-crossing intervals identify a steady fundamental.
        float previous = 0, elapsed = 0, period = 0, stablePeriod = 0, adaptedWindow = 0;
        float windowFor(float x, float requested);
        float low = 0, shift = 0, shiftedMix = 0, previousWet = 0, transitionFrom = 0;
        float transpose(float x, float st, float window);
        float modulate(float x, double hz, int mode, double sr);
    };
    shifter::Values values() const;
    std::array<std::atomic<float>, shifter::Count> params_{};
    std::array<Channel, 2> channels_;
    std::atomic<int32_t> source_{-1};
    dsp::MidiKeyBlock key_{};
    dsp::MidiKeyNotes start_{};
    int note_ = -1, lastMode_ = -1;
    float transition_ = 1;
    bool lastDelay_ = false;
    float glideNote_ = 60;
    dsp::EnvelopeFollower follower_;
    SongLfoClock clock_;
    double sr_ = 48000, spb_ = 24000, cycles_ = 0, spinCycles_ = 0;
    std::atomic<double> previewCycles_{0}, previewSpin_{0};
    float mix_ = 1, delaySamples_ = 0, window_ = 0, feedback_ = 0;
    int32_t silent_ = 0, echoAge_ = 0;
    bool idle_ = false, first_ = true;
};
} // namespace nota::devices
