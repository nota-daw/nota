// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Fusion.h"
#include "FusionParams.h"

#include <nota/dsp/Device.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <memory>

namespace nota::devices {

Fusion::Fusion() {
    for (size_t i = 0; i < fusion::kParamCount; ++i) {
        p_[i].store(fusion::kParamDefaults[i], std::memory_order_relaxed);
    }
    for (auto& t : tele_) t.store(0.0f, std::memory_order_relaxed);
    setSidechainTapPre(1);
}

const char* Fusion::paramName(int32_t index) const {
    if (index < 0 || index >= fusion::kParamCount) return "";
    return fusion::kParamNames[static_cast<size_t>(index)];
}

float Fusion::getParam(int32_t index) const {
    if (index < 0 || index >= fusion::kParamCount) return 0.0f;
    return p_[static_cast<size_t>(index)].load(std::memory_order_relaxed);
}

void Fusion::setParam(int32_t index, float value) {
    if (index < 0 || index >= fusion::kParamCount) return;
    if (!std::isfinite(value)) value = fusion::kParamDefaults[static_cast<size_t>(index)];
    const float previous =
        p_[static_cast<size_t>(index)].exchange(std::clamp(value, 0.0f, 1.0f), std::memory_order_relaxed);
    if (previous != value && index != fusion::View) wakeRequested_.store(true, std::memory_order_release);
}

int32_t Fusion::latencySamples() const {
    const int32_t algo = fusion::discreteOf(getParam(fusion::Algorithm), fusion::kAlgoCount);
    const int32_t res = fusion::discreteOf(getParam(fusion::Resolution), 3);
    const int32_t scale = srScale_.load(std::memory_order_relaxed);
    return fusion::windowSamplesFor(algo, res, scale);
}

void Fusion::setSampleRate(double sr, int32_t /*maxBlock*/) {
    sr_ = sr > 8000.0 ? sr : 44100.0;
    srScale_.store(fusion::srScaleFor(sr_), std::memory_order_relaxed);
    morphDsp_.prepare(sr_);
    trOutDsp_.prepare(sr_);
    prepared_ = true;
    snap_ = true;
    idle_ = false;
    quietSamples_ = 0;
}

std::shared_ptr<dsp::Device> Fusion::clone() const {
    auto c = std::make_shared<Fusion>();
    for (int32_t i = 0; i < fusion::kParamCount; ++i) { c->setParam(i, getParam(i)); }
    c->setSidechainSourceTrackId(sidechainSourceTrackId());
    c->setSidechainGainDb(sidechainGainDb());
    c->setSidechainMix(sidechainMix());
    c->setSidechainTapPre(sidechainTapPre());
    c->setSidechainPart(sidechainPart());
    if (prepared_) c->setSampleRate(sr_, 512);
    return c;
}

bool Fusion::isIdle() const {
    if (!idle_ || wakeRequested_.load(std::memory_order_acquire) || morphDsp_.isTransitioning()) return false;
    const int32_t reqLat = latencySamples();
    return reqLat == morphDsp_.activeLatency();
}

void Fusion::wake() {
    const uint64_t clk = morphDsp_.clock();
    if (idle_) {
        morphDsp_.reset();
        morphDsp_.syncClock(clk);
        trOutDsp_.reset();
    }
    idle_ = false;
    quietSamples_ = 0;
}

int32_t Fusion::scopeRead(float* out, int32_t maxSamples) const {
    if (!out || maxSamples <= 0) return 0;
    const int32_t n = std::min<int32_t>(maxSamples, fusion::kTeleCount);
    for (int32_t i = 0; i < n; ++i) { out[i] = tele_[static_cast<size_t>(i)].load(std::memory_order_relaxed); }
    if (n > fusion::S_LatencyMs) {
        out[fusion::S_LatencyMs] =
            static_cast<float>(1000.0 * static_cast<double>(latencySamples()) / std::max(8000.0, sr_));
    }
    return n;
}

int32_t Fusion::layerWave(int32_t layer, float* out, int32_t maxSamples) const {
    if (!out || maxSamples <= 0) return 0;
    if (layer == 1) {
        const int32_t n = std::min<int32_t>(maxSamples, 64);
        morphDsp_.readContour(out, n);
        return n;
    }
    return 0;
}

} // namespace nota::devices
