// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota EQ-8 implementation: lifecycle, band construction helpers, telemetry scopeRead, and analyzer.

#include "Eq.h"
#include "common/EqFilterBank.h"
#include "nota/dsp/primitives/SpectrumAnalyzer.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <mutex>
#include <vector>

namespace nota {

Eq::Eq() {
    setBand(0, 0, LowCut, 60.0f, 0.0f, 0.71f);
    setBand(1, 1, LowShelf, 100.0f, 0.0f, 0.70f);
    setBand(2, 1, Bell, 300.0f, 0.0f, 0.70f);
    setBand(3, 0, Bell, 800.0f, 0.0f, 0.70f);
    setBand(4, 1, Bell, 2000.0f, 0.0f, 0.70f);
    setBand(5, 0, Bell, 5000.0f, 0.0f, 0.70f);
    setBand(6, 1, HighShelf, 8000.0f, 0.0f, 0.70f);
    setBand(7, 0, HighCut, 16000.0f, 0.0f, 0.70f);
    for (int b = 0; b < kBands; ++b) {
        p_[SlopeBase + b].store(0.0f);
        p_[ChannelBase + b].store(0.0f);
    }
    p_[Scale].store(100.0f);
    p_[Output].store(0.0f);
    p_[AutoGain].store(0.0f);
    p_[Analyzer].store(static_cast<float>(AnaPost));
    p_[AnaRange].store(1.0f);
    p_[AnaPeak].store(0.0f);
    p_[Labels].store(1.0f);
    p_[View].store(0.0f);
    p_[PhaseMode].store(0.0f);
    p_[LinQuality].store(static_cast<float>(devices::EqLinearPhase::Med));
    p_[GraphRange].store(3.0f); // ±18 dB
    p_[AnaTilt].store(3.0f);    // 4.5 dB/oct
    p_[AnaSpeed].store(1.0f);   // Med
    p_[AnaFreeze].store(0.0f);
    p_[Collision].store(1.0f);
    p_[PianoRuler].store(0.0f);
    p_[SoloBand].store(0.0f);
    p_[AdaptiveQ].store(0.0f);
    p_[Character].store(0.0f);
    setSampleRate(44100.0, 0);
}

void Eq::setSampleRate(double sr, int32_t maxBlock) {
    std::lock_guard<std::mutex> lock(mx_);
    sr_ = sr > 0.0 ? sr : 44100.0;
    maxOsBlock_ = std::max(kMaxOsBlock, maxBlock);
    srA_.store(static_cast<float>(sr_), std::memory_order_relaxed);
    for (auto& bd : bands_) bd.reset();
    soloCascade_.reset();
    for (auto& bc : bandCache_) bc = BandCache{};
    for (auto& c : cfgKey_) c = -1;
    cachedGen_ = 0;
    cachedSr_ = -1.0;
    cachedFallSr_ = -1.0;
    cachedFallFrames_ = -1;
    cachedGlideSr_ = -1.0;
    anyMoving_ = false;
    scRingHasData_ = false;
    scZeroedSamples_ = 0;
    lastPhase_ = phaseMode();
    lastSoloKey_ = -1;
    wasSolo_ = false;
    linDirty_ = true;
    autoSr_ = -1.0;
    autoDb_ = 0.0;
    autoCur_ = 1.0;
    outCur_ = 1.0;
    warmDcY1_[0] = warmDcY1_[1] = 0.0f;
    lastWarm_ = get(Character) >= 0.5f;
    primed_ = false;
    ctrlLeft_ = 0;
    ctrlPos_ = 0;
    inPk_ = outPk_ = 0.0f;
    quietSamples_ = 0;
    idle_ = false;

    os_.prepare(maxOsBlock_);
    os_.setActive(lastPhase_ == PhaseNatural ? 2 : 1);
    linPhase_.prepare(sr_);
    lastLinQuality_ = linQuality();
    linPhase_.setQuality(lastLinQuality_);

    const int fftN = dsp::SpectrumAnalyzer::fftSizeFor(sr_);
    size_t ring = 1;
    while (ring < static_cast<size_t>(fftN) * 2) ring <<= 1;
    for (auto& r : ring_) r.assign(ring, 0.0f);
    ringMask_ = static_cast<uint32_t>(ring - 1);
    ringW_.store(0, std::memory_order_relaxed);
    for (auto& a : ana_) a.prepare(sr_);
    lastAnaS_ = -1.0;
    anaValid_ = false;
    scValid_ = false;
}

void Eq::wake() {
    idle_ = false;
    quietSamples_ = 0;
}

int32_t Eq::latencySamples() const {
    if (phaseMode() != PhaseLinear) return 0;
    switch (linQuality()) {
    case devices::EqLinearPhase::Low: return 512;
    case devices::EqLinearPhase::Med: return 1024;
    case devices::EqLinearPhase::High: return 2048;
    default: return 4096;
    }
}

int Eq::buildBand(
    dsp::BiquadCoeffs* out, int type, int slope, double sr, double f0, double gainDb, double q, bool adaptiveQ) {
    double qEff = q;
    if (adaptiveQ && type == Bell) { qEff = std::clamp(q * (1.0 + 0.045 * std::fabs(gainDb)), 0.025, 40.0); }
    return devices::EqFilterBank::buildBand(out, type, slope, sr, f0, gainDb, qEff);
}

int32_t Eq::scopeRead(float* out, int32_t maxSamples) const {
    if (!out || maxSamples <= 0) return 0;
    float t[kTele] = {};
    t[S_InPeak] = inPkA_.load(std::memory_order_relaxed);
    t[S_OutPeak] = outPkA_.load(std::memory_order_relaxed);
    t[S_AutoGain] = autoA_.load(std::memory_order_relaxed);
    t[S_SampleRate] = srA_.load(std::memory_order_relaxed);
    t[S_Cpu] = readScopeCpuLoad();
    t[S_Latency] = static_cast<float>(latencySamples());
    t[S_Bands] = static_cast<float>(kSpec);
    t[S_KeyLive] = keyLive_.load(std::memory_order_relaxed);

    int32_t n = 0;
    if (maxSamples > kTele) {
        std::lock_guard<std::mutex> lock(mx_);
        t[S_Analysed] = analyse() ? 1.0f : 0.0f;
        t[S_ScValid] = scValid_ ? 1.0f : 0.0f;
        for (int k = 0; k < kTele && n < maxSamples; ++k) out[n++] = t[k];
        for (int s = 0; s < 2; ++s)
            for (int b = 0; b < kSpec && n < maxSamples; ++b) out[n++] = ana_[s].curve()[b];
        const float* pk = ana_[analyzerMode() == AnaPre ? 0 : 1].peak();
        for (int b = 0; b < kSpec && n < maxSamples; ++b) out[n++] = pk[b];
        for (int b = 0; b < kSpec && n < maxSamples; ++b) out[n++] = ana_[2].curve()[b];
        return n;
    }
    for (int k = 0; k < kTele && n < maxSamples; ++k) out[n++] = t[k];
    return n;
}

void Eq::deviceAction(int32_t id, int32_t /*iarg*/, float /*farg*/) {
    if (id != 0) return;
    std::lock_guard<std::mutex> lock(mx_);
    resetPk_.store(true, std::memory_order_release);
    inPkA_.store(-120.0f, std::memory_order_relaxed);
    outPkA_.store(-120.0f, std::memory_order_relaxed);
    lastAnaS_ = -1.0;
    anaValid_ = false;
    scValid_ = false;
    for (auto& a : ana_) a.reset();
}

bool Eq::analyse() const {
    const int mode = analyzerMode();
    if (ring_[0].empty()) return false;
    if (get(AnaFreeze) >= 0.5f) return anaValid_;
    const double now = nowSeconds();
    if (lastAnaS_ >= 0 && now - lastAnaS_ < 1.0 / 30.0) return anaValid_;

    const double rawDt = lastAnaS_ < 0 ? 0.0 : now - lastAnaS_;
    const int spd = std::clamp(static_cast<int>(std::lround(get(AnaSpeed))), 0, 2);
    const double speedMul = spd == 0 ? 0.35 : spd == 2 ? 2.8 : 1.0;
    const double dt = rawDt * speedMul;

    const uint32_t w = ringW_.load(std::memory_order_acquire);
    const bool peak = get(AnaPeak) >= 0.5f;
    if (mode != AnaOff) {
        ana_[0].analyse(ring_[0].data(), ringMask_, w, dt, peak && mode == AnaPre);
        if (mode == AnaPost) ana_[1].analyse(ring_[1].data(), ringMask_, w, dt, peak);
        else
            ana_[1].reset();
    } else {
        ana_[0].reset();
        ana_[1].reset();
    }

    if (keyLive_.load(std::memory_order_relaxed) > 0.5f || renderedSidechainSource() >= 0) {
        ana_[2].analyse(ring_[2].data(), ringMask_, w, dt, false);
        scValid_ = ana_[2].valid();
    } else {
        ana_[2].reset();
        scValid_ = false;
    }

    lastAnaS_ = now;
    anaValid_ = (mode != AnaOff) && (ana_[0].valid() || (mode == AnaPost && ana_[1].valid()));
    return anaValid_;
}

} // namespace nota
