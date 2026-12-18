// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionParams — parameter catalog, unit laws, telemetry indices, and latency table for Nota Fusion.

#pragma once

#include "nota/dsp/Device.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>

namespace nota::devices::fusion {

enum Param : int32_t {
    SourceB = 0,
    GainA = 1,
    GainB = 2,
    Morph = 3,
    Direction = 4,
    Algorithm = 5,
    Resolution = 6,
    Detail = 7,
    Gamma = 8,
    Crest = 9,
    Bleed = 10,
    BleedRelease = 11,
    Ring = 12,
    TransientOn = 13,
    TransientMode = 14,
    TransientLength = 15,
    TransientSens = 16,
    TransientAmount = 17,
    FormantOn = 18,
    FormantShift = 19,
    FormantTransients = 20,
    FileBank = 21,
    FileMode = 22,
    SliceSize = 23,
    MinSlice = 24,
    MaxSlice = 25,
    FileInertia = 26,
    SliceFade = 27,
    SkipSilence = 28,
    TriggerThresh = 29,
    SpectralRange = 30,
    FileTempo = 31,
    ZoneInFeature = 32,
    ZoneSortFeature = 33,
    Zone1On = 34,
    Zone1Mute = 35,
    Zone1InPos = 36,
    Zone1InWidth = 37,
    Zone1SliceMin = 38,
    Zone1SliceMax = 39,
    Zone2On = 40,
    Zone2Mute = 41,
    Zone2InPos = 42,
    Zone2InWidth = 43,
    Zone2SliceMin = 44,
    Zone2SliceMax = 45,
    Zone3On = 46,
    Zone3Mute = 47,
    Zone3InPos = 48,
    Zone3InWidth = 49,
    Zone3SliceMin = 50,
    Zone3SliceMax = 51,
    MixMorphGain = 52,
    MixMorphMute = 53,
    MixMorphSolo = 54,
    MixMorphLowCut = 55,
    MixMorphHighCut = 56,
    MixAGain = 57,
    MixAMute = 58,
    MixASolo = 59,
    MixALowCut = 60,
    MixAHighCut = 61,
    MixBGain = 62,
    MixBMute = 63,
    MixBSolo = 64,
    MixBLowCut = 65,
    MixBHighCut = 66,
    MixFileGain = 67,
    MixFileMute = 68,
    MixFileSolo = 69,
    MixFileLowCut = 70,
    MixFileHighCut = 71,
    ReverbMix = 72,
    ReverbSize = 73,
    ReverbDamp = 74,
    LimiterOn = 75,
    OutputGain = 76,
    DryWet = 77,
    View = 78,
    kParamCount = 79,
};

enum AlgorithmKind : int32_t {
    AlgoSpectral = 0,
    AlgoWeave = 1,
    AlgoBraid = 2,
    AlgoPulse = 3,
    AlgoShapeSmooth = 4,
    AlgoShapeCrisp = 5,
    AlgoHarmonic = 6,
    AlgoResonate = 7,
    AlgoClear = 8,
    kAlgoCount = 9,
};

enum SourceBKind : int32_t {
    SrcNone = 0,
    SrcSidechain = 1,
    SrcFile = 2,
};

enum FileModeKind : int32_t {
    ModeLoop = 0,
    ModeLevel = 1,
    ModePeak = 2,
    ModeBrightness = 3,
    ModeZones = 4,
};

enum TeleSlot : int32_t {
    S_PeakAL = 0,
    S_PeakAR = 1,
    S_PeakBL = 2,
    S_PeakBR = 3,
    S_PeakOutL = 4,
    S_PeakOutR = 5,
    S_HasB = 6,
    S_NoBReason = 7,
    S_LimitingGrDb = 8,
    S_TransientActivity = 9,
    S_ActiveSliceNorm = 10,
    S_SliceCount = 11,
    S_FileStatus = 12,
    S_FileSeconds = 13,
    S_EffectiveBpm = 14,
    S_LatencyMs = 15,
    kTeleCount = 16,
};

inline constexpr int32_t kMaxWindow = 16384;
inline constexpr int32_t kMixUnityNormNum = 5; // 60 / 72 = 5 / 6

inline constexpr std::array<const char*, kParamCount> kParamNames{{
    "Source B",
    "A gain",
    "B gain",
    "Morph",
    "Direction",
    "Algorithm",
    "Resolution",
    "Detail",
    "Gamma",
    "Crest",
    "Bleed",
    "Bleed release",
    "Ring",
    "Transient keep",
    "Transient mode",
    "Transient length",
    "Transient sensitivity",
    "Transient amount",
    "Formant on",
    "Formant shift",
    "Shift transients",
    "File bank",
    "File mode",
    "Slice size",
    "Min slice",
    "Max slice",
    "Inertia",
    "Slice fade",
    "Skip silence",
    "Trigger threshold",
    "Spectral range",
    "File tempo",
    "Zone input",
    "Zone sort",
    "Zone 1 on",
    "Zone 1 mute",
    "Zone 1 position",
    "Zone 1 width",
    "Zone 1 first",
    "Zone 1 last",
    "Zone 2 on",
    "Zone 2 mute",
    "Zone 2 position",
    "Zone 2 width",
    "Zone 2 first",
    "Zone 2 last",
    "Zone 3 on",
    "Zone 3 mute",
    "Zone 3 position",
    "Zone 3 width",
    "Zone 3 first",
    "Zone 3 last",
    "Morph level",
    "Morph mute",
    "Morph solo",
    "Morph low cut",
    "Morph high cut",
    "Input A level",
    "Input A mute",
    "Input A solo",
    "Input A low cut",
    "Input A high cut",
    "Input B level",
    "Input B mute",
    "Input B solo",
    "Input B low cut",
    "Input B high cut",
    "File level",
    "File mute",
    "File solo",
    "File low cut",
    "File high cut",
    "Reverb mix",
    "Reverb size",
    "Reverb damping",
    "Limiter",
    "Output",
    "Dry/wet",
    "View",
}};

inline constexpr std::array<float, kParamCount> kParamDefaults{{
    0.0f,
    0.5f,
    0.5f,
    0.5f, // SourceB, GainA, GainB, Morph
    0.0f,
    0.0f,
    0.5f,
    0.65f, // Direction, Algorithm, Resolution, Detail
    0.5f,
    0.5f,
    0.35f,
    0.45f, // Gamma, Crest, Bleed, BleedRelease
    0.6f,
    0.0f,
    0.0f,
    0.45f, // Ring, TransientOn, TransientMode, TransientLength
    0.55f,
    0.5f,
    0.0f,
    0.5f, // TransientSens, TransientAmount, FormantOn, FormantShift
    0.0f,
    0.0f,
    0.25f,
    0.4f, // FormantTransients, FileBank, FileMode, SliceSize
    0.0f,
    1.0f,
    0.3f,
    0.25f, // MinSlice, MaxSlice, FileInertia, SliceFade
    1.0f,
    0.2f,
    0.0f,
    0.0f, // SkipSilence, TriggerThresh, SpectralRange, FileTempo
    0.0f,
    0.0f,
    1.0f,
    0.0f, // ZoneInFeature, ZoneSortFeature, Zone1On, Zone1Mute
    0.0f,
    0.34f,
    0.0f,
    0.33f, // Zone1InPos, Zone1InWidth, Zone1SliceMin, Zone1SliceMax
    1.0f,
    0.0f,
    0.33f,
    0.34f, // Zone2On, Zone2Mute, Zone2InPos, Zone2InWidth
    0.33f,
    0.67f,
    1.0f,
    0.0f, // Zone2SliceMin, Zone2SliceMax, Zone3On, Zone3Mute
    0.66f,
    0.34f,
    0.67f,
    1.0f, // Zone3InPos, Zone3InWidth, Zone3SliceMin, Zone3SliceMax
    5.0f / 6.0f,
    0.0f,
    0.0f,
    0.0f,
    1.0f, // Morph mixer ch
    0.0f,
    0.0f,
    0.0f,
    0.0f,
    1.0f, // Input A mixer ch
    0.0f,
    0.0f,
    0.0f,
    0.0f,
    1.0f, // Input B mixer ch
    0.0f,
    0.0f,
    0.0f,
    0.0f,
    1.0f, // File mixer ch
    0.0f,
    0.5f,
    0.45f,
    1.0f, // ReverbMix, ReverbSize, ReverbDamp, LimiterOn
    0.5f,
    1.0f,
    0.0f, // OutputGain, DryWet, View
}};

[[nodiscard]] inline int32_t discreteOf(float norm, int32_t count) noexcept {
    if (count <= 1) return 0;
    const float clamped = std::clamp(norm, 0.0f, 1.0f);
    return std::clamp(static_cast<int32_t>(std::lround(clamped * static_cast<float>(count - 1))), 0, count - 1);
}

[[nodiscard]] inline float dbToLinBipolar24(float norm) noexcept {
    const double db = (static_cast<double>(std::clamp(norm, 0.0f, 1.0f)) - 0.5) * 48.0;
    return static_cast<float>(std::pow(10.0, db / 20.0));
}

[[nodiscard]] inline float mixerLevelToLin(float norm) noexcept {
    const float v = std::clamp(norm, 0.0f, 1.0f);
    if (v <= 0.001f) return 0.0f;
    const double db = -60.0 + static_cast<double>(v) * 72.0;
    return static_cast<float>(std::pow(10.0, db / 20.0));
}

[[nodiscard]] inline float expMap(float norm, double lo, double hi) noexcept {
    const double v = static_cast<double>(std::clamp(norm, 0.0f, 1.0f));
    return static_cast<float>(lo * std::pow(hi / lo, v));
}

[[nodiscard]] inline int32_t srScaleFor(double sr) noexcept {
    if (sr >= 150000.0) return 4;
    if (sr >= 75000.0) return 2;
    return 1;
}

[[nodiscard]] inline int32_t windowSamplesFor(int32_t algo, int32_t res, int32_t srScale) noexcept {
    const int32_t scale = std::clamp(srScale, 1, 4);
    int32_t base = 2048;
    switch (algo) {
    case AlgoShapeSmooth:
    case AlgoShapeCrisp: return 0;
    case AlgoPulse: base = (res == 0) ? 256 : (res == 1 ? 512 : 1024); break;
    case AlgoHarmonic: base = 2048; break;
    case AlgoResonate: base = 1024; break;
    case AlgoClear: base = (res == 0) ? 1024 : (res == 1 ? 2048 : 4096); break;
    default: base = (res == 0) ? 512 : (res == 1 ? 2048 : 4096); break;
    }
    return std::min(kMaxWindow, base * scale);
}

[[nodiscard]] constexpr bool isLatencyConfigParam(int32_t index) noexcept {
    return index == Algorithm || index == Resolution;
}

[[nodiscard]] constexpr uint32_t paramFlagsFor(int32_t index) noexcept {
    if (index == View) return dsp::kParamEditorView;
    if (isLatencyConfigParam(index)) return dsp::kParamConfig;
    return dsp::kParamSound;
}

} // namespace nota::devices::fusion
