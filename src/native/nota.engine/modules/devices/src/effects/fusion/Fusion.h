// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Fusion — built-in real-time morphing audio effect (kind 29, specs/140-fusion-morph-effect).

#pragma once

#include "FusionFileSource.h"
#include "FusionMorphDsp.h"
#include "FusionParams.h"
#include "FusionTransientOut.h"
#include "nota/dsp/Device.h"

#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::devices {

class Fusion final : public dsp::Device {
  public:
    Fusion();
    ~Fusion() override = default;

    const char* displayName() const override { return "Nota Fusion"; }
    int32_t builtinKind() const override { return 29; }

    void setSampleRate(double sr, int32_t maxBlock) override;
    void process(float* buf, int32_t frames) override;

    int32_t latencySamples() const override;
    bool isLatencyConfigurationParam(int32_t index) const override { return fusion::isLatencyConfigParam(index); }
    uint32_t paramFlags(int32_t index) const override { return fusion::paramFlagsFor(index); }

    int32_t paramCount() const override { return fusion::kParamCount; }
    const char* paramName(int32_t index) const override;
    float paramMin(int32_t /*index*/) const override { return 0.0f; }
    float paramMax(int32_t /*index*/) const override { return 1.0f; }
    float getParam(int32_t index) const override;
    void setParam(int32_t index, float value) override;

    bool acceptsSidechain() const override { return true; }
    int32_t sidechainSourceTrackId() const override { return scTrackId_.load(std::memory_order_relaxed); }
    void setSidechainSourceTrackId(int32_t trackId) override { scTrackId_.store(trackId, std::memory_order_relaxed); }
    void setSidechain(const float* interleaved, int32_t frames) override {
        scBuf_ = interleaved;
        scFrames_ = frames;
    }
    void setPreviewKey(const float* interleaved, int32_t frames) override {
        pvBuf_ = interleaved;
        pvFrames_ = frames;
    }

    void setTransportInfo(const dsp::TransportInfo& ti) override;

    bool loadFile(const std::string& path) override;
    std::vector<uint8_t> getState() const override;
    void setState(const uint8_t* data, int32_t size) override;
    std::shared_ptr<dsp::Device> clone() const override;

    bool hasTail() const override { return true; }
    bool isIdle() const override;
    void wake() override;

    int32_t scopeRead(float* out, int32_t maxSamples) const override;
    int32_t layerWave(int32_t layer, float* out, int32_t maxSamples) const override;
    std::string deviceText(int32_t id) const override;
    void deviceAction(int32_t id, int32_t iarg, float farg) override;

  private:
    std::array<std::atomic<float>, fusion::kParamCount> p_{};
    std::array<std::atomic<float>, fusion::kTeleCount> tele_{};
    std::atomic<int32_t> scTrackId_{-1};
    std::atomic<int32_t> srScale_{1};

    double sr_ = 44100.0;
    bool prepared_ = false;
    bool snap_ = true;
    bool idle_ = false;
    std::atomic<bool> wakeRequested_{false};
    uint64_t quietSamples_ = 0;

    const float* scBuf_ = nullptr;
    int32_t scFrames_ = 0;
    const float* pvBuf_ = nullptr;
    int32_t pvFrames_ = 0;

    double hostBpm_ = 120.0;
    double hostPpq_ = 0.0;
    bool hostPlaying_ = false;

    float smoothMorph_ = 0.5f;
    float smoothDir_ = 0.0f;
    float smoothGainA_ = 1.0f;
    float smoothGainB_ = 1.0f;
    float smoothOutGain_ = 1.0f;
    float smoothDryWet_ = 1.0f;
    float envPresA_ = 0.0f;
    float envPresB_ = 0.0f;

    fusion::FusionMorphDsp morphDsp_{};
    fusion::FusionTransientOut trOutDsp_{};
    fusion::FusionFileSource fileDsp_{};
};

} // namespace nota::devices
