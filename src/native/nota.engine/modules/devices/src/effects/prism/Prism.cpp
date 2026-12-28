// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Prism — parameters, lifecycle, parameter mappings, and lock-free telemetry accessors.
// Real-time DSP (LR4 splitter + process()) lives in PrismDsp.cpp.

#include "Prism.h"

#include "common/DeviceMath.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota {

double Prism::ratioBelow(float v) {
    return std::pow(4.0, (v - 0.5) * 2.0);
}

double Prism::timeMs(float v, bool release) {
    const double c = std::clamp(static_cast<double>(v), 0.0, 1.0);
    const double lo = release ? 5.0 : 0.1, hi = release ? 3000.0 : 300.0;
    if (hi <= lo) return lo;
    return lo * fast_math::exp2f(static_cast<float>(c * fast_math::log2f(static_cast<float>(hi / lo))));
}

double Prism::xoverHz(float v) {
    const double c = std::clamp(static_cast<double>(v), 0.0, 1.0);
    return 20.0 * fast_math::exp2f(static_cast<float>(c * fast_math::log2f(1000.0f)));
}

double Prism::timeScale(float v) {
    const double c = std::clamp(static_cast<double>(v), 0.0, 1.0);
    return std::pow(5.0, 2.0 * c - 1.0);
}

Prism::Prism() {
    static const float glob[kGlobal] = {1.0f, 0.5f, 0.0f, 0.318f,
        0.693f,                  // amount 100 % · output 0 dB · 3 bands · 180 Hz · 2.4 kHz
        0.0f, 0.0f, 0.0f, 0.0f,  // peak · lookahead 0 · auto makeup off · soft clip off
        0.0f, 0.0f, 0.0f, 1.0f}; // listen off · no solo · peak hold off · mix 100 %
    for (int i = 0; i < kGlobal; ++i) p_[i].store(glob[i], std::memory_order_relaxed);
    // Attack / release per band: Low 20 / 200 ms, Mid 10 / 150 ms, High 5 / 100 ms.
    static const float atk[kBands] = {0.6618f, 0.5752f, 0.4886f};
    static const float rel[kBands] = {0.5767f, 0.5317f, 0.4683f};
    for (int b = 0; b < kBands; ++b) {
        const float def[kPerBand] = {0.7f, 0.5f, atk[b], rel[b],
            0.5f,                // above −18 dB · 2:1 · attack · release · gain 0 dB
            0.0f, 0.5f, 0.6214f, // below off · −40 dB · 1.4:1
            0.7124f, 0.6401f,    // below attack 30 ms · release 300 ms
            0.5f, 0.25f, 0.0f};  // floor 24 dB · knee 6 dB · auto release off
        for (int f = 0; f < kPerBand; ++f) p_[P(b, f)].store(def[f], std::memory_order_relaxed);
    }
    p_[View].store(0.0f, std::memory_order_relaxed);
    p_[Time].store(0.5f, std::memory_order_relaxed);
    p_[Upward].store(1.0f, std::memory_order_relaxed);
    p_[Downward].store(1.0f, std::memory_order_relaxed);
    p_[Input].store(0.5f, std::memory_order_relaxed);
    p_[LowOn].store(1.0f, std::memory_order_relaxed);
    p_[MidOn].store(1.0f, std::memory_order_relaxed);
    p_[HighOn].store(1.0f, std::memory_order_relaxed);
    p_[StereoLink].store(1.0f, std::memory_order_relaxed);
    p_[MidSide].store(0.0f, std::memory_order_relaxed);
    p_[LowSideSuppress].store(1.0f, std::memory_order_relaxed);
    p_[Feedback].store(0.0f, std::memory_order_relaxed);
    p_[Delta].store(0.0f, std::memory_order_relaxed);
    p_[DepthScale].store(0.0f, std::memory_order_relaxed);
    setSampleRate(44100.0, 0);
}

void Prism::setSampleRate(double sr, int32_t maxBlock) {
    sr_ = sr > 0 ? sr : 44100.0;
    srA_.store(static_cast<float>(sr_), std::memory_order_relaxed);
    laSize_ = static_cast<int>(sr_ * 0.0105) + 2; // up to 10 ms lookahead
    for (auto& d : delay_) d.assign(static_cast<size_t>(laSize_) * 2, 0.0f);
    for (auto& d : scDelay_) d.assign(static_cast<size_t>(laSize_) * 2, 0.0f);
    clipMaxFrames_ = std::max<int32_t>(maxBlock, kClipChunk);
    clipOs_.prepare(clipMaxFrames_);
    clipOs_.setActive(1);
    float z[2]{};
    clipOs_.process(z, 1, [](float&, float&, int32_t) {});
    clipWasActive_ = false;
    laW_ = 0;
    ctrl_ = 0;
    traceDiv_ = std::max(1, static_cast<int>(std::lround(sr_ * 0.006)));
    traceCount_ = 0;
    for (auto& s : split_) s.reset();
    scSplit_.reset();
    for (int b = 0; b < kBands; ++b) {
        BandState& s = st_[b];
        s = BandState{};
        for (int c = 0; c < 2; ++c) s.ch[c].laMax.prepare(static_cast<size_t>(laSize_) + 2);
        const bool bandOn = get(BandOn(b)) >= 0.5f;
        const float amt = get(Amount);
        s.thrA = static_cast<float>(threshAboveDb(get(P(b, AboveThresh))));
        s.slopeA =
            bandOn ? std::clamp(get(P(b, AboveRatio)), 0.0f, 1.0f) * amt * std::clamp(get(Downward), 0.0f, 1.0f) : 0.0f;
        s.thrB = std::min(s.thrA, static_cast<float>(threshBelowDb(get(P(b, BelowThresh)))));
        const double rb = ratioBelow(get(P(b, BelowRatio)));
        s.slopeB = (bandOn && get(P(b, BelowOn)) >= 0.5f)
                       ? static_cast<float>(rb - 1.0) * amt * (rb < 1.0 ? std::clamp(get(Upward), 0.0f, 1.0f) : 1.0f)
                       : 0.0f;
        s.gain = bandOn ? static_cast<float>((get(P(b, Gain)) - 0.5f) * 48.0f) : 0.0f;
        s.knee = get(P(b, Knee)) * 24.0f;
        s.floor = get(P(b, Floor)) * 48.0f;
        const float effThrB = std::min(s.thrB, s.thrA);
        s.thrAStartLin = fast_math::dbToLin(s.thrA - 0.5f * s.knee);
        s.thrBStartLin = fast_math::dbToLin(effThrB + 0.5f * s.knee);
        s.gMk = fast_math::exp2f(s.gain * 0.166096404744f);
        gr_[b].store(0.0f, std::memory_order_relaxed);
        boost_[b].store(0.0f, std::memory_order_relaxed);
        level_[b].store(-120.0f, std::memory_order_relaxed);
        inPeak_[b].store(-120.0f, std::memory_order_relaxed);
        wetPeak_[b].store(-120.0f, std::memory_order_relaxed);
        inPeakL_[b].store(-120.0f, std::memory_order_relaxed);
        inPeakR_[b].store(-120.0f, std::memory_order_relaxed);
        wetPeakL_[b].store(-120.0f, std::memory_order_relaxed);
        wetPeakR_[b].store(-120.0f, std::memory_order_relaxed);
    }
    xl_ = static_cast<float>(std::log(xoverHz(get(XoverLow))));
    xh_ = static_cast<float>(std::log(xoverHz(get(XoverHigh))));
    inS_ = fast_math::dbToLin((get(Input) - 0.5f) * 48.0f);
    outS_ = 1.0f;
    mixS_ = get(Mix);
    depthS_ = get(Amount);
    prevMidSide_ = get(MidSide) >= 0.5f;
    quietSamples_ = 0;
    idle_ = false;
}

int32_t Prism::latencySamples() const {
    const int la = std::clamp(static_cast<int>(std::lround(get(Lookahead) * 10.0 * 0.001 * sr_)), 0, laSize_ - 1);
    const float detRaw = get(Detect);
    const bool ottMode = detRaw >= 0.25f && detRaw < 0.75f;
    return ottMode ? std::max(la, std::min(2, laSize_ - 1)) : la;
}

void Prism::wake() {
    idle_ = false;
    quietSamples_ = 0;
}

const char* Prism::paramName(int32_t i) const {
    static const char* nm[kNumParams] = {"Amount", "Output", "Bands", "Crossover Low", "Crossover High", "Detect",
        "Lookahead", "Auto Makeup", "Soft Clip", "SC Listen", "Solo", "Peak Hold", "Mix", "Low Above Thresh",
        "Low Above Ratio", "Low Attack", "Low Release", "Low Gain", "Low Below On", "Low Below Thresh",
        "Low Below Ratio", "Low Below Attack", "Low Below Release", "Low Floor", "Low Knee", "Low Auto Release",
        "Mid Above Thresh", "Mid Above Ratio", "Mid Attack", "Mid Release", "Mid Gain", "Mid Below On",
        "Mid Below Thresh", "Mid Below Ratio", "Mid Below Attack", "Mid Below Release", "Mid Floor", "Mid Knee",
        "Mid Auto Release", "High Above Thresh", "High Above Ratio", "High Attack", "High Release", "High Gain",
        "High Below On", "High Below Thresh", "High Below Ratio", "High Below Attack", "High Below Release",
        "High Floor", "High Knee", "High Auto Release", "View", "Time", "Upward", "Downward", "Input", "Low On",
        "Mid On", "High On", "Stereo Link", "Mid/Side", "Low Side Suppress", "Feedback", "Delta", "Depth Scale"};
    return (i >= 0 && i < kNumParams) ? nm[i] : "";
}

uint32_t Prism::paramFlags(int32_t i) const {
    switch (i) {
    case View: return dsp::kParamEditorView;
    case Solo:
    case Delta: return dsp::kParamDisplayState;
    default: return dsp::kParamSound;
    }
}

float Prism::getParam(int32_t i) const {
    return (i >= 0 && i < kNumParams) ? p_[i].load(std::memory_order_relaxed) : 0.0f;
}

void Prism::setParam(int32_t i, float v) {
    if (i >= 0 && i < kNumParams) p_[i].store(std::clamp(v, 0.0f, 1.0f), std::memory_order_relaxed);
    wake();
}

float Prism::gainReductionDb() const {
    float g = 0.0f;
    for (int b = 0; b < kBands; ++b) g = std::max(g, gr_[b].load(std::memory_order_relaxed));
    return g;
}

int32_t Prism::scopeRead(float* out, int32_t maxSamples) const {
    if (!out || maxSamples < kLegacyScope) return 0;
    for (int b = 0; b < kBands; ++b) {
        out[S_Gr0 + b] = gr_[b].load(std::memory_order_relaxed);
        out[S_Boost0 + b] = boost_[b].load(std::memory_order_relaxed);
        out[S_Level0 + b] = level_[b].load(std::memory_order_relaxed);
    }
    out[S_OutL] = mOutL_.load(std::memory_order_relaxed);
    out[S_OutR] = mOutR_.load(std::memory_order_relaxed);
    out[S_InPeak] = mIn_.load(std::memory_order_relaxed);
    out[S_Cpu] = readScopeCpuLoad();
    out[S_SampleRate] = srA_.load(std::memory_order_relaxed);
    out[S_Latency] = static_cast<float>(latencySamples());
    out[S_ScActive] = scActA_.load(std::memory_order_relaxed) ? 1.0f : 0.0f;
    out[S_ClipDb] = clipA_.load(std::memory_order_relaxed);
    out[S_Bands] = static_cast<float>(bandsA_.load(std::memory_order_relaxed));
    out[S_XoverLow] = xlA_.load(std::memory_order_relaxed);
    out[S_XoverHigh] = xhA_.load(std::memory_order_relaxed);
    if (maxSamples < kPeakScope) return kLegacyScope;
    for (int b = 0; b < kBands; ++b) {
        out[S_InPeak0 + b] = inPeak_[b].load(std::memory_order_relaxed);
        out[S_WetPeak0 + b] = wetPeak_[b].load(std::memory_order_relaxed);
    }
    if (maxSamples < kScope) return kPeakScope;
    for (int b = 0; b < kBands; ++b) {
        out[S_InPeakL0 + b] = inPeakL_[b].load(std::memory_order_relaxed);
        out[S_InPeakR0 + b] = inPeakR_[b].load(std::memory_order_relaxed);
        out[S_WetPeakL0 + b] = wetPeakL_[b].load(std::memory_order_relaxed);
        out[S_WetPeakR0 + b] = wetPeakR_[b].load(std::memory_order_relaxed);
    }
    return kScope;
}

int32_t Prism::layerWave(int32_t layer, float* out, int32_t maxSamples) const {
    if (!out || maxSamples <= 0) return 0;
    if (layer == 0 || layer == 1) {
        const float* ring = layer == 0 ? inRing_ : outRing_;
        const uint32_t w = specWA_.load(std::memory_order_acquire);
        const int32_t n = std::min<int32_t>(maxSamples, kSpecLen);
        const uint32_t start = w - static_cast<uint32_t>(n);
        for (int32_t k = 0; k < n; ++k) out[k] = ring[(start + static_cast<uint32_t>(k)) & (kSpecLen - 1)];
        return n;
    }
    const int b = (layer - 2) / 2;
    if (b < 0 || b >= kBands) return 0;
    const float* ring = ((layer - 2) & 1) ? trDet_[b] : trIn_[b];
    const uint32_t w = traceWA_.load(std::memory_order_acquire);
    const int32_t n = std::min<int32_t>(maxSamples, kTraceLen);
    const uint32_t start = w - static_cast<uint32_t>(n);
    for (int32_t k = 0; k < n; ++k) out[k] = ring[(start + static_cast<uint32_t>(k)) & (kTraceLen - 1)];
    return n;
}

} // namespace nota
