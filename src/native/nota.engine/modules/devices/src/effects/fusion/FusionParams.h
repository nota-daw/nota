// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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
    GainA = 0,
    GainB = 1,
    Morph = 2,
    Direction = 3,
    Algorithm = 4,
    Resolution = 5,
    Detail = 6,
    Gamma = 7,
    Crest = 8,
    Bleed = 9,
    BleedRelease = 10,
    Ring = 11,
    TransientOn = 12,
    TransientMode = 13,
    TransientLength = 14,
    TransientSens = 15,
    TransientAmount = 16,
    FormantOn = 17,
    FormantShift = 18,
    FormantTransients = 19,
    MixMorphGain = 20,
    MixMorphMute = 21,
    MixMorphSolo = 22,
    MixMorphLowCut = 23,
    MixMorphHighCut = 24,
    MixAGain = 25,
    MixAMute = 26,
    MixASolo = 27,
    MixALowCut = 28,
    MixAHighCut = 29,
    MixBGain = 30,
    MixBMute = 31,
    MixBSolo = 32,
    MixBLowCut = 33,
    MixBHighCut = 34,
    LimiterOn = 35,
    OutputGain = 36,
    DryWet = 37,
    View = 38,
    kParamCount = 39,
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
    AlgoLattice = 9,
    AlgoFracture = 10,
    AlgoVoice = 11,
    AlgoConvolve = 12,
    AlgoMosaic = 13,
    AlgoTransplant = 14,
    kAlgoCount = 15,
};

enum TeleSlot : int32_t {
    S_PeakAL = 0,
    S_PeakAR = 1,
    S_PeakBL = 2,
    S_PeakBR = 3,
    S_PeakOutL = 4,
    S_PeakOutR = 5,
    S_HasAux = 6,
    S_NoAuxReason = 7,
    S_LimitingGrDb = 8,
    S_TransientActivity = 9,
    S_LatencyMs = 10,
    kTeleCount = 11,
};

inline constexpr int32_t kMaxWindow = 16384;

inline constexpr std::array<const char*, kParamCount> kParamNames{{
    "A gain",
    "AUX gain",
    "Morph",
    "X-fade",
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
    "AUX level",
    "AUX mute",
    "AUX solo",
    "AUX low cut",
    "AUX high cut",
    "Limiter",
    "Output",
    "Dry/wet",
    "View",
}};

inline constexpr std::array<float, kParamCount> kParamDefaults{{
    0.5f,
    0.5f,
    0.5f,
    0.0f, // GainA, GainB, Morph, Direction (X-fade)
    0.0f,
    0.5f,
    0.65f,
    0.5f, // Algorithm, Resolution, Detail, Gamma
    0.5f,
    0.35f,
    0.45f,
    0.6f, // Crest, Bleed, BleedRelease, Ring
    0.0f,
    0.0f,
    0.45f,
    0.55f, // TransientOn, TransientMode, TransientLength, TransientSens
    0.5f,
    0.0f,
    0.5f,
    0.0f, // TransientAmount, FormantOn, FormantShift, FormantTransients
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
    1.0f, // AUX mixer ch
    1.0f,
    0.5f,
    1.0f,
    0.0f, // LimiterOn, OutputGain, DryWet, View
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
    case AlgoClear:
    case AlgoVoice: base = (res == 0) ? 1024 : (res == 1 ? 2048 : 4096); break;
    case AlgoLattice:
    case AlgoConvolve: base = (res == 0) ? 512 : (res == 1 ? 1024 : 2048); break;
    case AlgoMosaic: base = 512; break;
    case AlgoFracture:
    case AlgoTransplant:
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
