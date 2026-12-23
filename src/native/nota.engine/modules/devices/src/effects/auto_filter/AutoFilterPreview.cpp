// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "AutoFilter.h"

#include "common/DeviceMath.h"
#include "common/SongLfoClock.h"
#include "nota/dsp/capabilities/IAutoFilterLfoPreview.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>

namespace nota {

int AutoFilter::lfoWaveOf(float value) {
    return std::clamp(static_cast<int>(std::lround(value * 4.0f)), 0, 4);
}

double AutoFilter::lfoDivisionOf(float rate) {
    return kLfoDiv[std::clamp(static_cast<int>(std::lround(rate * 7.0f)), 0, 7)];
}

double AutoFilter::lfoSmoothing(float amount, double steps, double sampleRate) {
    const auto value = static_cast<double>(amount);
    const double ms = 120.0 * value * value;
    return ms < 0.05 ? 0.0 : std::exp(-steps / (ms * 0.001 * sampleRate));
}

int32_t AutoFilter::autoFilterLfoPreview(double bpm, float* raw, float* left, float* right, int32_t count,
    dsp::capabilities::AutoFilterLfoPreview& info) const {
    if (!raw || !left || !right || count < 2) return 0;
    const float rate = get(LfoRate);
    const bool synced = get(LfoSync) >= 0.5f;
    const double div = lfoDivisionOf(rate);
    const double hz = synced ? bpm / (60.0 * div) : expMap(rate, 0.01, 40.0);
    const double cycles = synced ? 8.0 / div : std::clamp(hz * 2.0, 1.0, 16.0);
    const double seconds = cycles / hz;
    const double stereo = static_cast<double>(std::clamp(get(LfoPhase), 0.0f, 1.0f)) * 0.5;
    info = {cycles, seconds, std::clamp(get(LfoAmt), 0.0f, 1.0f), {}, synced, stereo > 1e-4};
    if (get(LfoOn) < 0.5f) return 0;

    const int wave = lfoWaveOf(get(LfoWave));
    const float morph = std::clamp(get(LfoMorph), 0.0f, 1.0f);
    const double offset = std::clamp(get(LfoOffset), 0.0f, 1.0f);
    auto position = lfoPosition_.load(std::memory_order_acquire);
    const uint64_t shState = lfoShState_.load(std::memory_order_relaxed);
    const int64_t baseCycle =
        position.phase >= 0.0f ? static_cast<int64_t>(static_cast<int32_t>(shState & 0xffffffffu)) : 0;
    const uint64_t epoch = position.phase >= 0.0f ? (shState >> 32) : 0;
    const int32_t intervals = count - 1;
    const double smooth = lfoSmoothing(get(ModSmooth), seconds / intervals, 1.0);
    double previousL = 0.0, previousR = 0.0;
    // Warm up the display's one-pole filter for one window before its first sample.
    for (int32_t i = smooth > 0.0 ? -intervals : 0; i < count; ++i) {
        const double time = cycles * i / intervals;
        const double cycle = std::floor(time);
        const int64_t sampleCycle = baseCycle + static_cast<int64_t>(cycle);
        const float held = wave == 4 ? SongLfoClock::shValue(sampleCycle, epoch) : 0.0f;
        const double a = time - cycle + offset;
        const double b = a + stereo;
        const double l = lfoValue(wave, morph, a - std::floor(a), held);
        const double r = info.stereo ? lfoValue(wave, morph, b - std::floor(b), held) : l;
        previousL = l + smooth * (previousL - l);
        previousR = r + smooth * (previousR - r);
        if (i < 0) continue;
        raw[i] = static_cast<float>(l);
        left[i] = static_cast<float>(previousL);
        right[i] = static_cast<float>(previousR);
    }
    if (position.phase >= 0.0f) {
        const double phase = position.phase - offset;
        position.phase = static_cast<float>((phase - std::floor(phase)) / cycles);
    }
    info.position = position;
    return count;
}

} // namespace nota
