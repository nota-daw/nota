// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
#pragma once
#include "FossilParams.h"
#include <nota/dsp/Instrument.h>
#include <nota/dsp/primitives/Envelope.h>
#include <nota/dsp/primitives/SvfFilter.h>
#include <nota/dsp/rt/ExpressionTypes.h>
#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>
namespace nota {
class Fossil final : public dsp::Instrument {
  public:
    Fossil();
    int32_t kind() const override { return 21; }
    const char* displayName() const override { return "Nota Fossil"; }
    void setSampleRate(double sr) override {
        if (sr >= 8000 && sr <= 768000) rate_.store(static_cast<float>(sr));
    }
    int32_t pluginParamCount() const override { return count; }
    std::string pluginParamId(int32_t i) const override;
    std::string pluginParamName(int32_t i) const override;
    int32_t pluginParamIndexOfId(const std::string& id) const override;
    float pluginParamGet(int32_t i) const override;
    void pluginParamSet(int32_t i, float v) override;
    std::vector<uint8_t> getState() const override;
    void setState(const uint8_t* data, int32_t size) override;
    std::shared_ptr<dsp::Instrument> clone() const override;
    void noteOn(int32_t pitch, float velocity) override;
    void noteOff(int32_t pitch) override;
    void allNotesOff() override;
    bool supportsMpe() const override { return true; }
    void controller(int32_t ctl, float value) override;
    void noteExpression(int32_t pitch, int32_t dim, float v) override;
    void render(float* out, int32_t frames) override;
    int32_t activeVoiceCount() const override { return active_.load(std::memory_order_relaxed); }
    bool hasTail() const override { return true; }
    bool isIdle() const override { return !activeVoiceCount(); }

  private:
    static constexpr int count = static_cast<int>(fossil::parameters.size());
    struct Voice {
        dsp::AdsrEnvelope env;
        dsp::VoiceExpr expression;
        float shimmer = 0;
        int pitch = -1;
        bool held = false;
        float releaseMix = 0, phase = 0, step = 0, velocity = 0, frequency = 0, hit = 1, bloom = 0, noise = 0, pan = 0;
        uint32_t seed = 1;
    };
    std::array<Voice, 16> voices_{};
    std::array<std::atomic<float>, count> params_{};
    std::atomic<float> rate_{44100};
    std::atomic<int> active_{0};
    dsp::GlobalExpr expression_;
    dsp::SvfFilter left_, right_;
    float vibrato_ = 0, wheel_ = 0;
    float lastRate_ = 0, lfo_ = 0;
    unsigned tick_ = 0;
};
} // namespace nota
