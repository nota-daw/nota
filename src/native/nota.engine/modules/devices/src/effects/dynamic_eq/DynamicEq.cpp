// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Dynamic EQ-8 lifecycle, telemetry scopeRead, and 256-pt Pre/Post/Sidechain analyzer.

#include "DynamicEq.h"
#include "nota/dsp/primitives/SpectrumAnalyzer.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <mutex>
#include <vector>

namespace nota {

DynamicEq::DynamicEq() {
    band(0, 1, LowCut, 30.0f, 0.0f, 0.71f);
    band(1, 1, Bell, 120.0f, 0.0f, 1.00f);
    band(2, 1, Bell, 800.0f, 0.0f, 0.90f);
    band(3, 1, Bell, 3000.0f, 0.0f, 1.50f);
    band(4, 0, Bell, 4500.0f, 0.0f, 1.00f);
    band(5, 0, Bell, 6000.0f, 0.0f, 1.20f);
    band(6, 1, HighShelf, 10000.0f, 0.0f, 0.71f);
    band(7, 1, HighCut, 20000.0f, 0.0f, 0.71f);
    p_[Output].store(0.0f);
    p_[Sidechain].store(0.0f);
    p_[Solo].store(0.0f);
    p_[Dynamics].store(1.0f);
    for (int b = 0; b < kBands; ++b) {
        p_[KeyBase + b].store(0.0f);
        p_[SlopeBase + b].store(0.0f);
        p_[ChannelBase + b].store(0.0f);
        p_[AutoThreshBase + b].store(0.0f);
        p_[KneeBase + b].store(6.0f);
        lvlA_[b].store(-120.0f);
        gr_[b].store(0.0f);
    }
    p_[View].store(0.0f);
    p_[Analyzer].store(static_cast<float>(AnaPost));
    p_[AnaRange].store(1.0f);
    p_[AnaPeak].store(0.0f);
    p_[AnaTilt].store(3.0f); // 4.5 dB/oct
    p_[AnaFreeze].store(0.0f);
    p_[Collision].store(1.0f);
    p_[GraphRange].store(3.0f); // ±18 dB
    p_[PianoRuler].store(0.0f);
    p_[Labels].store(1.0f);
    p_[PhaseMode].store(0.0f);
    p_[Lookahead].store(0.0f);
    p_[AnaSpeed].store(1.0f); // Med
    setSampleRate(44100.0, 0);
}

void DynamicEq::setSampleRate(double sr, int32_t maxBlock) {
    std::lock_guard<std::mutex> lock(mx_);
    sr_ = sr > 0.0 ? sr : 44100.0;
    maxOsBlock_ = std::max(kMaxOsBlock, maxBlock);
    lookaheadSamples_ = std::clamp(static_cast<int32_t>(std::lround(0.003 * sr_)), 1, kMaxLookahead);
    srA_.store(static_cast<float>(sr_), std::memory_order_relaxed);
    for (auto& bd : bands_) bd.reset();
    soloCascade_.reset();
    for (auto& st : detSect_) st.reset();
    for (int b = 0; b < kBands; ++b) {
        detEnv_[b] = 0.0;
        autoEnv_[b] = 0.0;
        dynDb_[b] = 0.0;
        dynAppliedDb_[b] = 0.0;
        lvlDisp_[b] = -120.0;
        lastChannel_[b] = channelOf(b);
        bandSettled_[b] = false;
        cachedAtkMs_[b] = 0.0;
        cachedRelMs_[b] = 0.0;
        glMoving_[b] = false;
    }
    cachedGen_ = 0;
    cachedSr_ = -1.0;
    cachedDspSr_ = -1.0;
    cachedFallSr_ = -1.0;
    cachedFallFrames_ = -1;
    anyMoving_ = false;
    ctrlLeft_ = 0;
    scRingHasData_ = false;
    scZeroedSamples_ = 0;
    lastPhase_ = static_cast<int>(std::lround(get(PhaseMode)));
    lastSoloKey_ = -1;
    lastLookahead_ = get(Lookahead) >= 0.5f;
    primed_ = false;
    inPk_ = outPk_ = 0.0f;
    quietSamples_ = 0;
    idle_ = false;

    os_.prepare(maxOsBlock_);
    os_.setActive(lastPhase_ == 1 ? 2 : 1);
    lookBuf_.assign(static_cast<size_t>(kMaxLookahead) * 2u, 0.0f);
    lookWrite_ = 0;

    const int fftN = dsp::SpectrumAnalyzer::fftSizeFor(sr_);
    size_t ring = 1;
    while (ring < static_cast<size_t>(fftN) * 2u) ring <<= 1;
    for (auto& r : ring_) r.assign(ring, 0.0f);
    ringMask_ = static_cast<uint32_t>(ring - 1);
    ringW_.store(0, std::memory_order_relaxed);
    for (auto& a : ana_) a.prepare(sr_);
    lastAnaS_ = -1.0;
    anaValid_ = false;
    scValid_ = false;
}

void DynamicEq::wake() {
    idle_ = false;
    quietSamples_ = 0;
}

bool DynamicEq::bandDyn(int b) const {
    return get(Dynamics) >= 0.5f && bandOn(b) && devices::EqFilterBank::shapeUsesGain(typeOf(b)) && modeOf(b) != DynOff;
}

void DynamicEq::band(int b, float on, int type, float freq, float gain, float q, int mode, float thr, float range,
    float atk, float rel) {
    p_[b * kPerBand + On].store(on);
    p_[b * kPerBand + Type].store(static_cast<float>(type));
    p_[b * kPerBand + Freq].store(freq);
    p_[b * kPerBand + Gain].store(gain);
    p_[b * kPerBand + Q].store(q);
    p_[b * kPerBand + Mode].store(static_cast<float>(mode));
    p_[b * kPerBand + Thresh].store(thr);
    p_[b * kPerBand + Range].store(range);
    p_[b * kPerBand + Attack].store(atk);
    p_[b * kPerBand + Release].store(rel);
}

int32_t DynamicEq::scopeRead(float* out, int32_t maxSamples) const {
    if (!out || maxSamples <= 0) return 0;
    const bool extended = maxSamples > kTele + kLegacySpec;
    float t[kTele] = {};
    for (int b = 0; b < kBands; ++b) {
        t[S_Gain + b] = gr_[b].load(std::memory_order_relaxed);
        t[S_Level + b] = lvlA_[b].load(std::memory_order_relaxed);
    }
    t[S_SampleRate] = srA_.load(std::memory_order_relaxed);
    t[S_Cpu] = readScopeCpuLoad();
    t[S_InPeak] = inPkA_.load(std::memory_order_relaxed);
    t[S_OutPeak] = outPkA_.load(std::memory_order_relaxed);
    t[S_KeyLive] = keyLive_.load(std::memory_order_relaxed);
    t[S_Bands] = static_cast<float>(extended ? kSpec : kLegacySpec);
    t[S_Latency] = static_cast<float>(latencySamples());

    int32_t n = 0;
    if (maxSamples > kTele) {
        std::lock_guard<std::mutex> lock(mx_);
        t[S_Analysed] = analyse() ? 1.0f : 0.0f;
        t[S_ScValid] = scValid_ ? 1.0f : 0.0f;
        for (int k = 0; k < kTele && n < maxSamples; ++k) out[n++] = t[k];
        if (!extended) {
            const float* src = ana_[analyzerMode() == AnaPre ? 0 : 1].curve();
            for (int b = 0; b < kLegacySpec && n < maxSamples; ++b) {
                const int idx = std::clamp((b * (kSpec - 1)) / (kLegacySpec - 1), 0, kSpec - 1);
                out[n++] = src[idx];
            }
            return n;
        }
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

void DynamicEq::deviceAction(int32_t id, int32_t /*iarg*/, float /*farg*/) {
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

float DynamicEq::gainReductionDb() const {
    float g = 0.0f;
    for (int b = 0; b < kBands; ++b) {
        const float v = gr_[b].load(std::memory_order_relaxed);
        if (v < g) g = v;
    }
    return g;
}

bool DynamicEq::analyse() const {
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
