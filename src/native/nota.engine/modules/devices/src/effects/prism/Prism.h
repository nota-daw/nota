// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Prism — three-band dynamics. The crossover runs on the shared dsp::SvfFilter TPT core
// (shared-stage LR4 topology), with per-channel decoupled peak/RMS detectors, sliding-window
// lookahead, Stereo Link, Mid/Side with Low-Side upward suppression, Feedback topology, Delta
// audition, Depth-scaled output, 2× oversampled soft clipping, and auto-sleep via isIdle().

#pragma once

#include "common/DeviceMath.h"
#include "nota/dsp/primitives/Oversampler.h"
#include "nota/dsp/primitives/SvfFilter.h"

#include <atomic>
#include <cstdint>
#include <vector>

namespace nota {

namespace prism {

// Butterworth-Q TPT coefficients (Cytomic form, k = √2).
struct XCoe {
    float a1 = 1, a2 = 0, a3 = 0;
};
XCoe xcoef(double hz, double sr);

// One channel's band splitter. LR4 low/high share their first stage (its lp
// feeds the low LR4, its hp the high LR4); in 3-band mode the low band passes
// the second crossover's allpass so Low + Mid + High sums to a flat allpass.
struct Splitter {
    dsp::SvfFilter a1, b1, c1, ap2, a2, b2, c2;
    void reset();
    void setXovers(const XCoe& k1, const XCoe& k2);
    void run(float x, int nb, float out[3]);
};

// Soft-knee static curve: 0 below −W/2, quadratic across the knee, linear (= u) above.
inline float knee(float u, float w) {
    if (w > 0.01f) {
        if (2.0f * u < -w) return 0.0f;
        if (2.0f * u <= w) {
            const float t = u + 0.5f * w;
            return t * t / (2.0f * w);
        }
        return u;
    }
    return u > 0.0f ? u : 0.0f;
}

// Pre-allocated monotonic deque for O(1) sliding-window maximum over [t − window, t].
struct SlidingMax {
    struct Entry {
        float value = 0.0f;
        uint64_t sample = 0;
    };
    std::vector<Entry> ring;
    size_t head = 0, size = 0;
    uint64_t sample = 0;

    void prepare(size_t capacity) {
        ring.assign(std::max<size_t>(capacity, 4), Entry{});
        reset();
    }
    void reset() {
        head = 0;
        size = 0;
        sample = 0;
    }
    float push(float v, int window) {
        const size_t cap = ring.size();
        const uint64_t s = sample++;
        const uint64_t win = static_cast<uint64_t>(std::max(0, window));
        while (size > 0 && s - ring[head].sample > win) {
            head = (head + 1) % cap;
            --size;
        }
        while (size > 0 && ring[(head + size - 1) % cap].value <= v) --size;
        ring[(head + size) % cap] = {v, s};
        ++size;
        return ring[head].value;
    }
};

} // namespace prism

class Prism final : public Device {
  public:
    static constexpr int kBands = 3;
    // Global params.
    enum {
        Amount = 0,
        Output,
        Bands,
        XoverLow,
        XoverHigh,
        Detect,
        Lookahead,
        AutoMakeup,
        SoftClip,
        ScListen,
        Solo,
        PeakHold,
        Mix,
        kGlobal
    };
    // Per-band fields (band b's field f lives at kGlobal + b * kPerBand + f).
    enum {
        AboveThresh = 0,
        AboveRatio,
        Attack,
        Release,
        Gain,
        BelowOn,
        BelowThresh,
        BelowRatio,
        BelowAttack,
        BelowRelease,
        Floor,
        Knee,
        AutoRelease,
        kPerBand
    };
    static constexpr int View =
        kGlobal + kBands * kPerBand; // 52: card size, not sound: 0 = L, 1 = S (#531); presets skip it
    enum {
        Time = View + 1, // 53: attack/release multiplier (0.2–5×)
        Upward,          // 54: upward compression strength (0–100%)
        Downward,        // 55: downward compression strength (0–100%)
        Input,           // 56: pre-split input trim (−24..+24 dB)
        LowOn,           // 57: low band dynamics active (0 = bypass band dynamics & gain)
        MidOn,           // 58: mid band dynamics active
        HighOn,          // 59: high band dynamics active
        StereoLink,      // 60: stereo link amount (0 = dual-mono, 1 = 100% linked)
        MidSide,         // 61: 0 = L/R, 1 = Mid/Side (+6 dB Side emphasis)
        LowSideSuppress, // 62: suppress upward lift on Low-Side in Mid/Side mode
        Feedback,        // 63: 0 = feedforward, 1 = feedback (disabled while lookahead > 0)
        Delta,           // 64: audition wet − dry difference (display state, skipped by presets)
        DepthScale,      // 65: scale Output gain with Mix × Depth
        kNumParams
    };
    static constexpr int P(int band, int field) { return kGlobal + band * kPerBand + field; }
    static constexpr int BandOn(int band) { return LowOn + band; }

    // Packed scope telemetry (lock-free, UI-polled).
    enum {
        S_Gr0 = 0,
        S_Gr1,
        S_Gr2,
        S_Boost0,
        S_Boost1,
        S_Boost2,
        S_Level0,
        S_Level1,
        S_Level2,
        S_OutL,
        S_OutR,
        S_InPeak,
        S_Cpu,
        S_SampleRate,
        S_Latency,
        S_ScActive,
        S_ClipDb,
        S_Bands,
        S_XoverLow,
        S_XoverHigh,
        kLegacyScope,
        S_InPeak0 = kLegacyScope,
        S_WetPeak0 = S_InPeak0 + kBands,
        kPeakScope = S_WetPeak0 + kBands,
        S_InPeakL0 = kPeakScope,
        S_InPeakR0 = S_InPeakL0 + kBands,
        S_WetPeakL0 = S_InPeakR0 + kBands,
        S_WetPeakR0 = S_WetPeakL0 + kBands,
        kScope = S_WetPeakR0 + kBands
    };

    static constexpr int kSpecLen = 2048; // spectrum rings (power of two)
    static constexpr int kTraceLen = 256; // detector traces

    static double threshAboveDb(float v) { return -60.0 + 60.0 * v; }
    static double threshBelowDb(float v) { return -80.0 + 80.0 * v; }
    static double ratioBelow(float v);
    static double timeMs(float v, bool release);
    static double xoverHz(float v);
    static double timeScale(float v);

    Prism();
    void setSampleRate(double sr, int32_t maxBlock) override;
    int32_t latencySamples() const override;

    int32_t sidechainSourceTrackId() const override { return scTrackId_.load(std::memory_order_relaxed); }
    void setSidechainSourceTrackId(int32_t id) override { scTrackId_.store(id, std::memory_order_relaxed); }
    void setSidechain(const float* interleaved, int32_t frames) override {
        scBuf_ = interleaved;
        scFrames_ = frames;
    }
    bool acceptsSidechain() const override { return true; }

    void process(float* buf, int32_t frames) override;

    bool hasTail() const override { return true; }
    bool isIdle() const override { return idle_; }
    void wake() override;

    const char* displayName() const override { return "Nota Prism"; }
    int32_t builtinKind() const override { return 21; }
    int32_t paramCount() const override { return kNumParams; }
    const char* paramName(int32_t i) const override;
    uint32_t paramFlags(int32_t i) const override;
    float paramMin(int32_t) const override { return 0.0f; }
    float paramMax(int32_t) const override { return 1.0f; }
    float getParam(int32_t i) const override;
    void setParam(int32_t i, float v) override;

    float gainReductionDb() const override;
    int32_t scopeRead(float* out, int32_t maxSamples) const override;
    int32_t layerWave(int32_t layer, float* out, int32_t maxSamples) const override;

  private:
    static constexpr int kCtrl = 16;                // crossover coefficient refresh (samples)
    static constexpr uint64_t kIdleSamples = 16384; // hangover before sleep
    static constexpr int32_t kClipChunk = 2048;     // max oversampler chunk size

    struct ChanState {
        float ms = 0, progMs = 0;
        float pkHold = 0, pkHoldB = 0, envA = 0, envS = 0, envB = 0, progEnv = 0;
        float meterPk = 0, meterEnv = 0;
        double ottPower = 1e-25, ottEnv = 1.5848931924611134e-5; // −96 dBFS initial OTT state
        float crestPk = 0, crestRms = 0;
        float prevOut = 0;
        prism::SlidingMax laMax;
        void resetDynamics() {
            ms = progMs = pkHold = pkHoldB = envA = envS = envB = progEnv = 0.0f;
            meterPk = meterEnv = 0.0f;
            ottPower = 1e-25;
            ottEnv = 1.5848931924611134e-5;
            crestPk = crestRms = prevOut = 0.0f;
            laMax.reset();
        }
    };

    struct BandState {
        ChanState ch[2];
        float thrA = -18, slopeA = 0, thrB = -40, slopeB = 0, gain = 0;
        float knee = 6, floor = 24;
        float thrAStartLin = 0, thrBStartLin = 0, gMk = 1.0f;
        float level = -120, dyn = 0, trPk = 0;
    };

    float get(int i) const { return p_[i].load(std::memory_order_relaxed); }

    double sr_ = 44100.0;
    std::atomic<float> p_[kNumParams] = {};
    prism::Splitter split_[2], scSplit_;
    BandState st_[kBands];
    std::vector<float> delay_[kBands];
    std::vector<float> scDelay_[kBands]; // interleaved 2-channel lookahead delay for Below key
    dsp::Oversampler clipOs_;
    int32_t clipMaxFrames_ = kClipChunk;
    int laSize_ = 2, laW_ = 0;
    int ctrl_ = 0;
    float xl_ = 5.2f, xh_ = 7.8f, inS_ = 1.0f, outS_ = 1.0f, mixS_ = 1.0f, depthS_ = 1.0f;
    bool prevMidSide_ = false;
    bool clipWasActive_ = false;
    const float* scBuf_ = nullptr;
    int32_t scFrames_ = 0;
    std::atomic<int32_t> scTrackId_{-1};

    uint64_t quietSamples_ = 0;
    bool idle_ = false;

    float inRing_[kSpecLen] = {}, outRing_[kSpecLen] = {};
    uint32_t specW_ = 0;
    std::atomic<uint32_t> specWA_{0};
    float trIn_[kBands][kTraceLen] = {}, trDet_[kBands][kTraceLen] = {};
    uint32_t traceW_ = 0;
    std::atomic<uint32_t> traceWA_{0};
    int traceDiv_ = 256, traceCount_ = 0;
    std::atomic<float> gr_[kBands] = {}, boost_[kBands] = {}, level_[kBands] = {};
    std::atomic<float> inPeak_[kBands] = {}, wetPeak_[kBands] = {};
    std::atomic<float> inPeakL_[kBands] = {}, inPeakR_[kBands] = {};
    std::atomic<float> wetPeakL_[kBands] = {}, wetPeakR_[kBands] = {};
    std::atomic<float> mOutL_{0}, mOutR_{0}, mIn_{0}, srA_{44100}, clipA_{0}, xlA_{180}, xhA_{2400};
    std::atomic<int32_t> bandsA_{3};
    std::atomic<bool> scActA_{false};
};

} // namespace nota
