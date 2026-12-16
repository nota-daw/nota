// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "instruments/soundfont/SoundFontParams.h"

#include <algorithm>
#include <cmath>
#include <cstring>

namespace nota::soundfont {

namespace {
constexpr const char* kIds[kNumParams] = {
    "volume", "pan", "transpose", "fine", "attack", "decay", "sustain", "release"};
constexpr const char* kNames[kNumParams] = {
    "Volume", "Pan", "Transpose", "Fine", "Attack", "Decay", "Sustain", "Release"};
// The envelope defaults (5 ms, 300 ms, full, 300 ms) stand until a file's own values replace them.
constexpr float kDefaults[kNumParams] = {0.70710678f, 0.5f, 0.5f, 0.5f, 0.22378f, 0.71279f, 1.0f, 0.71279f};
constexpr double kTimeBase = 3001.0; // 0 … 3000 ms
} // namespace

const char* paramId(int32_t i) {
    return i >= 0 && i < kNumParams ? kIds[i] : "";
}
const char* paramName(int32_t i) {
    return i >= 0 && i < kNumParams ? kNames[i] : "";
}
float paramDefault(int32_t i) {
    return i >= 0 && i < kNumParams ? kDefaults[i] : 0.0f;
}
int32_t paramIndexOf(const char* id) {
    if (!id) return -1;
    for (int32_t i = 0; i < kNumParams; ++i)
        if (std::strcmp(kIds[i], id) == 0) return i;
    return -1;
}

double volumeGain(float v) {
    const double x = std::clamp(static_cast<double>(v), 0.0, 1.0);
    return 2.0 * x * x;
}
double panOf(float v) {
    return (std::clamp(static_cast<double>(v), 0.0, 1.0) - 0.5) * 2.0;
}
double transposeSemis(float v) {
    return std::round((std::clamp(static_cast<double>(v), 0.0, 1.0) - 0.5) * 48.0);
}
double fineCents(float v) {
    return (std::clamp(static_cast<double>(v), 0.0, 1.0) - 0.5) * 200.0;
}
double timeSeconds(float v) {
    return (std::pow(kTimeBase, std::clamp(static_cast<double>(v), 0.0, 1.0)) - 1.0) / 1000.0;
}
float timeValue(double seconds) {
    const double s = std::clamp(seconds, 0.0, 3.0);
    return static_cast<float>(std::log(s * 1000.0 + 1.0) / std::log(kTimeBase));
}

} // namespace nota::soundfont
