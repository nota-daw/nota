// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Sampler parameters — constructor defaults, stable parameter IDs and display names.

#include "Sampler.h"

#include <string>

namespace nota {

Sampler::Sampler() {
    pn_[Volume].store(1.0f);
    pn_[Pan].store(0.5f);
    pn_[Transpose].store(0.5f);
    pn_[Detune].store(0.5f); // 0 st / 0 cents
    pn_[Start].store(0.0f);
    pn_[End].store(1.0f);
    pn_[Reverse].store(0.0f);
    pn_[LoopMode].store(0.0f);
    pn_[LoopStart].store(0.0f);
    pn_[LoopEnd].store(1.0f);
    pn_[Attack].store(0.0f);
    pn_[Decay].store(0.3f);
    pn_[Sustain].store(1.0f);
    pn_[Release].store(0.06f);
    pn_[FilterType].store(0.0f);
    pn_[Cutoff].store(1.0f);
    pn_[Resonance].store(0.0f);
    pn_[VoiceMode].store(0.0f);
    pn_[LoopXfade].store(0.1f);
    pn_[FilterKeyTrack].store(0.0f);
    pn_[VelAmount].store(1.0f);
    pn_[Gain].store(0.5f);
    pn_[Glide].store(0.0f);
    pn_[PitchTrack].store(1.0f); // 0 dB · no glide · chromatic
    pn_[EnvCutoff].store(0.0f);
    pn_[EnvAmount].store(0.75f);
    pn_[Output].store(1.0f); // env → cutoff off (+3 oct when on)
    pn_[DCurve].store(0.5f);
    pn_[RCurve].store(0.5f);
    pn_[EnvExp].store(0.0f); // straight, Lin: old projects keep their envelope
    pn_[LfoRate].store(0.4f);
    pn_[LfoSync].store(0.0f);
    pn_[LfoShape].store(0.0f);
    pn_[LfoRetrig].store(1.0f);
    pn_[LfoPitch].store(0.5f);
    pn_[LfoCutoff].store(0.5f);
    pn_[LfoVol].store(0.0f);
    pn_[LfoPan].store(0.0f);
    pn_[PitchEnvAtt].store(0.0f);
    pn_[PitchEnvDec].store(0.25f);
    pn_[PitchEnvAmt].store(0.5f);
    pn_[FilterDrive].store(0.0f);
    pn_[Spread].store(0.0f);
    pn_[PanRandom].store(0.0f);
    pn_[Bend].store(0.5f);
    pn_[BendRange].store(2.0f / 24.0f);
    pn_[ModWheel].store(0.0f);
    pn_[WheelLfo].store(0.0f);
    pn_[WheelCutoff].store(0.5f);
    pn_[Pedal].store(1.0f);
    pn_[MpePressure].store(0.5f);
    pn_[PressureLevel].store(0.0f);
    pn_[MpeSlide].store(0.5f);
    pn_[FAttack].store(0.0f);
    pn_[FDecay].store(0.3f);
    pn_[FSustain].store(1.0f);
    pn_[FRelease].store(0.06f);
    pn_[FilterSlope].store(0.0f);
    pn_[FilterNotch].store(0.0f);
    pn_[VelFilter].store(0.5f);
    pn_[VelStart].store(0.5f);
    pn_[RandStart].store(0.0f);
}

std::string Sampler::pluginParamId(int32_t i) const {
    static const char* ids[] = {"volume", "pan", "transpose", "detune", "start", "end", "reverse", "loopmode",
        "loopstart", "loopend", "attack", "decay", "sustain", "release", "filtertype", "cutoff", "resonance",
        "voicemode", "loopxfade", "keytrack", "velamount", "gain", "glide", "pitchtrack", "envcutoff", "envamount",
        "output", "dcurve", "rcurve", "envexp", "lforate", "lfosync", "lfoshape", "lforetrig", "lfopitch", "lfocutoff",
        "lfovol", "lfopan", "penvatt", "penvdec", "penvamt", "filterdrive", "spread", "panrandom", "bend", "bendrange",
        "modwheel", "wheellfo", "wheelcutoff", "pedal", "mpepressure", "pressurelevel", "mpeslide", "fattack", "fdecay",
        "fsustain", "frelease", "filterslope", "filternotch", "velfilter", "velstart", "randstart"};
    return (i >= 0 && i < kNumParams) ? std::string(ids[i]) : std::string{};
}

std::string Sampler::pluginParamName(int32_t i) const {
    // Display names group by their head in the automation menu (Sample › Start,
    // Filter › Cutoff …); the ids are what persists, so names may change.
    static const char* nm[] = {"Out Volume", "Out Pan", "Pitch Transpose", "Pitch Detune", "Sample Start", "Sample End",
        "Sample Reverse", "Loop Mode", "Loop Start", "Loop End", "Env Attack", "Env Decay", "Env Sustain",
        "Env Release", "Filter Type", "Filter Cutoff", "Filter Resonance", "Voice Mode", "Loop Crossfade",
        "Filter Keytrack", "Voice Velocity", "Sample Gain", "Voice Glide", "Pitch Keytrack", "Filter Env On",
        "Filter Env Amount", "Out Level", "Env Decay Curve", "Env Release Curve", "Env Exp", "LFO Rate", "LFO Sync",
        "LFO Shape", "LFO Retrig", "LFO Pitch", "LFO Cutoff", "LFO Volume", "LFO Pan", "Pitch Env Attack",
        "Pitch Env Decay", "Pitch Env Amount", "Filter Drive", "Stereo Spread", "Pan Random", "Pitch Bend",
        "Bend Range", "Mod Wheel", "Wheel → LFO", "Wheel → Cutoff", "Sustain Pedal", "Pressure → Cutoff",
        "Pressure → Level", "MPE Slide", "Filter Attack", "Filter Decay", "Filter Sustain", "Filter Release",
        "Filter Slope", "Filter Notch", "Vel → Cutoff", "Vel → Start", "Random Start"};
    return (i >= 0 && i < kNumParams) ? std::string(nm[i]) : std::string{};
}

} // namespace nota
