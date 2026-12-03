// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota EQ-8 parameter metadata, text descriptions, and UTF-8 band-label state serialization.

#include "Eq.h"
#include "common/EqFilterBank.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

namespace nota {

void Eq::setBand(int b, float on, int type, float freq, float gain, float q) {
    p_[b * kPerBand + On].store(on);
    p_[b * kPerBand + Type].store(static_cast<float>(type));
    p_[b * kPerBand + Freq].store(freq);
    p_[b * kPerBand + Gain].store(gain);
    p_[b * kPerBand + Q].store(q);
}

const char* Eq::paramName(int32_t i) const {
    if (i == Scale) return "Scale";
    if (i == Output) return "Output";
    if (i == AutoGain) return "Auto Gain";
    if (i == Analyzer) return "Analyzer";
    if (i == AnaRange) return "Analyzer Range";
    if (i == AnaPeak) return "Analyzer Peak";
    if (i == Labels) return "Labels";
    if (i == View) return "View";
    if (i == PhaseMode) return "Phase Mode";
    if (i == LinQuality) return "Linear Quality";
    if (i == GraphRange) return "Graph Range";
    if (i == AnaTilt) return "Analyzer Tilt";
    if (i == AnaSpeed) return "Analyzer Speed";
    if (i == AnaFreeze) return "Analyzer Freeze";
    if (i == Collision) return "Collision";
    if (i == PianoRuler) return "Piano Ruler";
    if (i == SoloBand) return "Solo Band";
    if (i == AdaptiveQ) return "Adaptive Q";
    if (i == Character) return "Character";

    static thread_local char buf[16];
    if (i >= SlopeBase && i < ChannelBase) {
        std::snprintf(buf, sizeof(buf), "%d Slope", i - SlopeBase + 1);
        return buf;
    }
    if (i >= ChannelBase && i < Scale) {
        std::snprintf(buf, sizeof(buf), "%d Channel", i - ChannelBase + 1);
        return buf;
    }
    if (i < 0 || i >= kBandParams) return "";
    const int b = i / kPerBand, f = i % kPerBand;
    const char* fld = f == On ? "On" : f == Type ? "Type" : f == Freq ? "Freq" : f == Gain ? "Gain" : "Q";
    std::snprintf(buf, sizeof(buf), "%d %s", b + 1, fld);
    return buf;
}

uint32_t Eq::paramFlags(int32_t i) const {
    switch (i) {
    case View: return dsp::kParamEditorView;
    case PhaseMode:
    case LinQuality: return dsp::kParamConfig;
    case SoloBand: return dsp::kParamDisplayState | dsp::kParamNoPreset;
    case Analyzer:
    case AnaRange:
    case AnaPeak:
    case Labels:
    case GraphRange:
    case AnaTilt:
    case AnaSpeed:
    case AnaFreeze:
    case Collision:
    case PianoRuler: return dsp::kParamDisplayState;
    default: return dsp::kParamSound;
    }
}

float Eq::paramMin(int32_t i) const {
    if (i == Output) return -24.0f;
    if (i < 0 || i >= kBandParams) return 0.0f;
    switch (i % kPerBand) {
    case On: return 0.0f;
    case Type: return 0.0f;
    case Freq: return 20.0f;
    case Gain: return -30.0f;
    default: return 0.025f;
    }
}

float Eq::paramMax(int32_t i) const {
    if (i >= SlopeBase && i < ChannelBase) return static_cast<float>(devices::EqFilterBank::kNumSlopes - 1);
    if (i >= ChannelBase && i < Scale) return static_cast<float>(kNumChannels - 1);
    if (i == Scale) return 200.0f;
    if (i == Output) return 24.0f;
    if (i == AutoGain || i == AnaPeak || i == Labels || i == AnaFreeze || i == Collision || i == PianoRuler ||
        i == AdaptiveQ || i == Character) {
        return 1.0f;
    }
    if (i == Analyzer || i == AnaRange || i == View || i == PhaseMode || i == AnaSpeed) return 2.0f;
    if (i == LinQuality) return 3.0f;
    if (i == GraphRange || i == AnaTilt) return 4.0f;
    if (i == SoloBand) return static_cast<float>(kBands);
    if (i < 0 || i >= kBandParams) return 0.0f;
    switch (i % kPerBand) {
    case On: return 1.0f;
    case Type: return static_cast<float>(kNumTypes - 1);
    case Freq: return 20000.0f;
    case Gain: return 30.0f;
    default: return 40.0f;
    }
}

float Eq::getParam(int32_t i) const {
    return (i >= 0 && i < kNumParams) ? p_[i].load(std::memory_order_relaxed) : 0.0f;
}

void Eq::setParam(int32_t i, float v) {
    if (i >= 0 && i < kNumParams && std::isfinite(v)) {
        p_[i].store(std::clamp(v, paramMin(i), paramMax(i)), std::memory_order_relaxed);
        paramGen_.fetch_add(1, std::memory_order_release);
    }
    wake();
}

std::string Eq::deviceText(int32_t id) const {
    static const char* types[kNumTypes] = {"Low cut", "Low shelf", "Bell", "Notch", "High shelf", "High cut",
        "Band pass", "Tilt shelf", "Flat tilt", "All pass"};
    static const char* chans[kNumChannels] = {"stereo", "mid", "side", "left", "right"};
    static const char* anas[3] = {"pre", "post", "off"};
    static const char* phases[3] = {"zero latency", "natural phase", "linear phase"};
    char b[256];
    if (id == 0) {
        int nOn = 0;
        for (int k = 0; k < kBands; ++k)
            if (bandOn(k)) ++nOn;
        std::snprintf(b, sizeof b, "%d bands on - scale %.0f %% - %s", nOn, get(Scale), phases[phaseMode()]);
        std::string s = b;
        for (int k = 0; k < kBands; ++k) {
            if (!bandOn(k)) continue;
            const int ty = typeOf(k);
            std::snprintf(b, sizeof b, " | B%d %s %.0f Hz", k + 1, types[ty], bp(k, Freq));
            s += b;
            if (hasGain(ty)) {
                std::snprintf(b, sizeof b, " %+.1f dB", bp(k, Gain));
                s += b;
            }
            std::snprintf(b, sizeof b, " Q %.2f", bp(k, Q));
            s += b;
            const int sl = slopeOf(k);
            if (ty == LowCut || ty == HighCut || sl != 0) {
                if (sl == devices::EqFilterBank::SlopeBrickwall) s += " Brickwall";
                else {
                    std::snprintf(b, sizeof b, " %d dB/oct", devices::EqFilterBank::slopeDbPerOct(sl));
                    s += b;
                }
            }
            if (channelOf(k) != ChStereo) {
                std::snprintf(b, sizeof b, " %s", chans[channelOf(k)]);
                s += b;
            }
        }
        std::snprintf(b, sizeof b, " | output %+.1f dB%s | analyzer %s", get(Output),
            get(AutoGain) >= 0.5f ? " + auto gain" : "",
            anas[std::clamp(static_cast<int>(std::lround(get(Analyzer))), 0, 2)]);
        s += b;
        for (int k = 0; k < kBands; ++k) {
            const std::string& lab = annotations_.label(k);
            const std::string& nt = annotations_.note(k);
            if (lab.empty() && nt.empty()) continue;
            std::snprintf(b, sizeof b, " | B%d", k + 1);
            s += b;
            if (!lab.empty()) s += " label \"" + lab + "\"";
            if (!nt.empty()) s += " note \"" + nt + "\"";
        }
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
        std::snprintf(b, sizeof b, "in %s dBFS - out %s dBFS - auto gain %+.1f dB%s - latency %d smp - CPU %.2f %%",
            lv(sc[S_InPeak]).c_str(), lv(sc[S_OutPeak]).c_str(), sc[S_AutoGain], get(AutoGain) >= 0.5f ? "" : " (off)",
            static_cast<int>(sc[S_Latency]), sc[S_Cpu] * 100.0f);
        return b;
    }
    if (id == 2) {
        return "Raw units. Band n (1..8) params \"n <field>\": On (0/1), Type (0 Low cut, 1 Low shelf, 2 Bell, 3 "
               "Notch, "
               "4 High shelf, 5 High cut, 6 Band pass, 7 Tilt shelf, 8 Flat tilt, 9 All pass), Freq 20..20000 Hz, Gain "
               "-30..+30 dB, Q 0.025..40; 40..47 \"n Slope\" (0=12, 1=24, 2=48, 3=6, 4=18, 5=36, 6=72, 7=96, "
               "8=Brickwall); 48..55 \"n Channel\" (0 Stereo, 1 Mid, 2 Side, 3 Left, 4 Right). 56 Scale 0..200 %. "
               "57 Output -24..+24 dB. 58 Auto Gain 0/1. 59 Analyzer 0 Pre/1 Post/2 Off. 60 Analyzer Range 60/90/120. "
               "61 Analyzer Peak 0/1. 62 Labels 0/1. 63 View L/S/XL. 64 Phase Mode 0 Zero/1 Natural/2 Linear. "
               "65 Linear Quality 0..3. 66..71 display flags. 72 Solo Band 0..8. 73 Adaptive Q 0/1. 74 Character 0/1.";
    }
    return {};
}

} // namespace nota
