// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Dynamic EQ-8 parameter metadata, ranges, and human/MCP descriptions.

#include "DynamicEq.h"
#include "common/EqFilterBank.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <string>

namespace nota {

const char* DynamicEq::paramName(int32_t i) const {
    if (i == Output) return "Output";
    if (i == Sidechain) return "Sidechain";
    if (i == Solo) return "Solo";
    if (i == Dynamics) return "Dynamics";
    if (i == View) return "View";
    if (i == Analyzer) return "Analyzer";
    if (i == AnaRange) return "Analyzer Range";
    if (i == AnaPeak) return "Analyzer Peak";
    if (i == AnaTilt) return "Analyzer Tilt";
    if (i == AnaFreeze) return "Analyzer Freeze";
    if (i == Collision) return "Collision";
    if (i == GraphRange) return "Graph Range";
    if (i == PianoRuler) return "Piano Ruler";
    if (i == Labels) return "Labels";
    if (i == PhaseMode) return "Phase Mode";
    if (i == Lookahead) return "Lookahead";
    if (i == AnaSpeed) return "Analyzer Speed";

    static thread_local char buf[24];
    if (i >= KeyBase && i < View) {
        std::snprintf(buf, sizeof(buf), "%d Key", i - KeyBase + 1);
        return buf;
    }
    if (i >= SlopeBase && i < ChannelBase) {
        std::snprintf(buf, sizeof(buf), "%d Slope", i - SlopeBase + 1);
        return buf;
    }
    if (i >= ChannelBase && i < AutoThreshBase) {
        std::snprintf(buf, sizeof(buf), "%d Channel", i - ChannelBase + 1);
        return buf;
    }
    if (i >= AutoThreshBase && i < KneeBase) {
        std::snprintf(buf, sizeof(buf), "%d Auto Thresh", i - AutoThreshBase + 1);
        return buf;
    }
    if (i >= KneeBase && i < Analyzer) {
        std::snprintf(buf, sizeof(buf), "%d Knee", i - KneeBase + 1);
        return buf;
    }
    if (i < 0 || i >= kBandParams) return "";
    const int b = i / kPerBand, f = i % kPerBand;
    const char* fld = f == On       ? "On"
                      : f == Type   ? "Type"
                      : f == Freq   ? "Freq"
                      : f == Gain   ? "Gain"
                      : f == Q      ? "Q"
                      : f == Mode   ? "Mode"
                      : f == Thresh ? "Thr"
                      : f == Range  ? "Rng"
                      : f == Attack ? "Atk"
                                    : "Rel";
    std::snprintf(buf, sizeof(buf), "%d %s", b + 1, fld);
    return buf;
}

uint32_t DynamicEq::paramFlags(int32_t i) const {
    switch (i) {
    case View: return dsp::kParamEditorView;
    case Lookahead: return dsp::kParamConfig;
    case Solo: return dsp::kParamDisplayState | dsp::kParamNoPreset;
    case Analyzer:
    case AnaRange:
    case AnaPeak:
    case AnaTilt:
    case AnaFreeze:
    case Collision:
    case GraphRange:
    case PianoRuler:
    case Labels:
    case AnaSpeed: return dsp::kParamDisplayState;
    default: return dsp::kParamSound;
    }
}

float DynamicEq::paramMin(int32_t i) const {
    if (i == Output) return -18.0f;
    if (i < 0 || i >= kBandParams) return 0.0f;
    switch (i % kPerBand) {
    case Freq: return 20.0f;
    case Gain: return -30.0f;
    case Q: return 0.025f;
    case Thresh: return -60.0f;
    case Range: return -30.0f;
    case Attack: return 0.1f;
    case Release: return 5.0f;
    default: return 0.0f;
    }
}

float DynamicEq::paramMax(int32_t i) const {
    if (i == Output) return 18.0f;
    if (i == Solo) return static_cast<float>(kBands);
    if (i == View || i == Analyzer || i == AnaRange || i == AnaSpeed) return 2.0f;
    if (i == AnaTilt || i == GraphRange) return 4.0f;
    if (i >= SlopeBase && i < ChannelBase) return static_cast<float>(devices::EqFilterBank::kNumSlopes - 1);
    if (i >= ChannelBase && i < AutoThreshBase) return static_cast<float>(kNumChannels - 1);
    if (i >= AutoThreshBase && i < KneeBase) return 1.0f;
    if (i >= KneeBase && i < Analyzer) return 18.0f;
    if (i == Sidechain || i == Dynamics || (i >= KeyBase && i < View) || i == AnaPeak || i == AnaFreeze ||
        i == Collision || i == PianoRuler || i == Labels || i == PhaseMode || i == Lookahead) {
        return 1.0f;
    }
    if (i < 0 || i >= kBandParams) return 0.0f;
    switch (i % kPerBand) {
    case On: return 1.0f;
    case Type: return static_cast<float>(kNumTypes - 1);
    case Freq: return 20000.0f;
    case Gain: return 30.0f;
    case Q: return 40.0f;
    case Mode: return 2.0f;
    case Thresh: return 6.0f;
    case Range: return 30.0f;
    case Attack: return 300.0f;
    default: return 2000.0f;
    }
}

float DynamicEq::getParam(int32_t i) const {
    return (i >= 0 && i < kNumParams) ? p_[i].load(std::memory_order_relaxed) : 0.0f;
}

void DynamicEq::setParam(int32_t i, float v) {
    if (i >= 0 && i < kNumParams && std::isfinite(v)) {
        p_[i].store(std::clamp(v, paramMin(i), paramMax(i)), std::memory_order_relaxed);
        paramGen_.fetch_add(1, std::memory_order_release);
    }
    wake();
}

std::string DynamicEq::deviceText(int32_t id) const {
    static const char* types[kNumTypes] = {"Low cut", "Low shelf", "Bell", "Notch", "High shelf", "High cut",
        "Band pass", "Tilt shelf", "Flat tilt", "All pass"};
    static const char* modes[3] = {"static", "duck", "lift"};
    static const char* chans[kNumChannels] = {"stereo", "mid", "side", "left", "right"};
    char b[320];
    if (id == 0) {
        int nOn = 0, nDyn = 0;
        for (int k = 0; k < kBands; ++k) {
            if (bandOn(k)) ++nOn;
            if (bandDyn(k)) ++nDyn;
        }
        std::snprintf(b, sizeof b, "%d bands on, %d dynamic - dynamics %s%s%s", nOn, nDyn,
            get(Dynamics) >= 0.5f ? "on" : "off (all static)", get(PhaseMode) >= 0.5f ? " - natural phase" : "",
            get(Lookahead) >= 0.5f ? " - lookahead 3 ms" : "");
        std::string s = b;
        for (int k = 0; k < kBands; ++k) {
            if (!bandOn(k)) continue;
            const int ty = typeOf(k);
            const bool g = devices::EqFilterBank::shapeUsesGain(ty);
            std::snprintf(b, sizeof b, " | B%d %s %.0f Hz", k + 1, types[ty], bp(k, Freq));
            s += b;
            if (g) {
                std::snprintf(b, sizeof b, " %+.1f dB", bp(k, Gain));
                s += b;
            }
            std::snprintf(b, sizeof b, " Q %.2f", bp(k, Q));
            s += b;
            if (channelOf(k) != ChStereo) {
                std::snprintf(b, sizeof b, " %s", chans[channelOf(k)]);
                s += b;
            }
            if (g && modeOf(k) != DynOff) {
                std::snprintf(b, sizeof b, " %s %sthr %.0f dB range %+.1f dB knee %.0f atk %.1f ms rel %.0f ms key %s",
                    modes[modeOf(k)], get(AutoThreshBase + k) >= 0.5f ? "auto-" : "", bp(k, Thresh), bp(k, Range),
                    get(KneeBase + k), bp(k, Attack), bp(k, Release), keyExt(k) ? "ext" : "self");
                s += b;
            }
        }
        const int solo = std::clamp(static_cast<int>(std::lround(get(Solo))), 0, kBands);
        if (solo > 0) {
            std::snprintf(b, sizeof b, " | solo B%d", solo);
            s += b;
        }
        std::snprintf(b, sizeof b, " | output %+.1f dB", get(Output));
        s += b;
        if (scTrackId_.load(std::memory_order_relaxed) >= 0) s += " - sidechain routed";
        return s;
    }
    if (id == 1) {
        float sc[kTele];
        scopeRead(sc, kTele);
        auto lv = [](float v) {
            char t[24];
            if (v <= -119.0f) std::snprintf(t, sizeof t, "-inf");
            else
                std::snprintf(t, sizeof t, "%.1f", v);
            return std::string(t);
        };
        std::snprintf(b, sizeof b, "in %s dBFS - out %s dBFS - key %s", lv(sc[S_InPeak]).c_str(),
            lv(sc[S_OutPeak]).c_str(), sc[S_KeyLive] > 0.5f ? "live" : "none");
        std::string s = b;
        for (int k = 0; k < kBands; ++k) {
            if (!bandOn(k)) continue;
            std::snprintf(b, sizeof b, " | B%d level %s dBFS", k + 1, lv(sc[S_Level + k]).c_str());
            s += b;
            if (bandDyn(k)) {
                std::snprintf(
                    b, sizeof b, " (thr %.0f) gain now %+.1f of %+.1f dB", bp(k, Thresh), sc[S_Gain + k], bp(k, Range));
                s += b;
            }
        }
        std::snprintf(
            b, sizeof b, " | latency %d smp | CPU %.2f %%", static_cast<int>(sc[S_Latency]), sc[S_Cpu] * 100.0f);
        s += b;
        return s;
    }
    if (id == 2) {
        return "Raw units. Band n (1..8) 0..79: On, Type (0..9), Freq 20..20000, Gain -30..+30, Q 0.025..40, Mode "
               "(0 Static, 1 Duck, 2 Lift), Thr -60..+6, Rng -30..+30, Atk 0.1..300, Rel 5..2000. 80 Output -18..+18. "
               "81 Sidechain. 82 Solo 0..8. 83 Dynamics. 84..91 Key. 92 View. 93..100 Slope 0..8. 101..108 Channel "
               "0..4. 109..116 Auto Thresh. 117..124 Knee 0..18 dB. 125..133 display/analyzer flags. 134 Phase Mode "
               "(0 Zero, 1 Natural). 135 Lookahead (3 ms PDC). 136 Analyzer Speed (0 Slow, 1 Med, 2 Fast).";
    }
    return {};
}

} // namespace nota
