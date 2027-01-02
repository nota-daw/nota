// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// LFO shapes and warps.

#include "automation/ModShape.h"
#include "automation/CvCurve.h"
#include "nota/dsp/capabilities/IWavetableInstrument.h"
#include "nota/math/Constants.h"

#include <algorithm>
#include <bit>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <utility>

namespace nota::detail {
namespace {

using Warp = engine::ModWarp;

bool movesPhase(Warp w) {
    return w == Warp::Bend || w == Warp::Skew || w == Warp::Mirror || w == Warp::Sync;
}

float warpPhase(Warp w, float a, float p) {
    switch (w) {
    case Warp::Bend: return std::pow(p, std::exp2(2.0f * a));
    case Warp::Skew: {
        const float mid = 0.5f + 0.49f * a;
        return p < mid ? 0.5f * p / mid : 0.5f + 0.5f * (p - mid) / (1.0f - mid);
    }
    case Warp::Mirror: {
        const float q = p * (1.0f + a);
        return q > 1.0f ? 2.0f - q : q;
    }
    case Warp::Sync: {
        const float q = p * (1.0f + 7.0f * a);
        return q - std::floor(q);
    }
    default: return p;
    }
}

float warpValue(Warp w, float a, float v) {
    if (w == Warp::Fold) {
        // Turn the value back at each limit, as often as it takes.
        const float u = v * (1.0f + 3.0f * a) + 1.0f;
        const float t = u - 4.0f * std::floor(u * 0.25f);
        return (t > 2.0f ? 4.0f - t : t) - 1.0f;
    }
    if (w == Warp::Quantize && a > 0.0f) {
        const float steps = std::max(1.0f, std::round(std::pow(32.0f, 1.0f - a)));
        return std::round((v * 0.5f + 0.5f) * steps) / steps * 2.0f - 1.0f;
    }
    return v;
}

float tableAt(const std::array<float, LfoSmoothed::kSize>& t, float p) {
    const float at = p * static_cast<float>(LfoSmoothed::kSize);
    const auto i = static_cast<size_t>(at) % LfoSmoothed::kSize;
    return t[i] + (t[(i + 1) % LfoSmoothed::kSize] - t[i]) * (at - std::floor(at));
}

// Warps first..last-1 over the shape itself, or over what an earlier Smooth left.
float warped(const LfoShape& s, int32_t first, int32_t last, const LfoSmoothed* before, float p) {
    for (int32_t i = last - 1; i >= first; --i) {
        const auto w = static_cast<Warp>(s.data->warps[static_cast<size_t>(i)]);
        if (movesPhase(w)) p = warpPhase(w, s.amounts[static_cast<size_t>(i)], p);
    }
    p = std::clamp(p, 0.0f, 0.9999999f);
    float v = before ? tableAt(before->values, p) : s.source(p);
    for (int32_t i = first; i < last; ++i)
        v = warpValue(static_cast<Warp>(s.data->warps[static_cast<size_t>(i)]), s.amounts[static_cast<size_t>(i)], v);
    return v;
}

void smooth(LfoSmoothed& t, float amount) {
    constexpr int32_t n = LfoSmoothed::kSize;
    const int32_t half = static_cast<int32_t>(std::lround(amount * 0.25f * static_cast<float>(n)));
    const auto at = [&](int32_t i) { return t.scratch[static_cast<size_t>((i + 2 * n) % n)]; };
    double sum = 0.0;
    for (int32_t i = -half; i <= half; ++i) sum += at(i);
    for (int32_t i = 0; i < n; ++i) {
        t.values[static_cast<size_t>(i)] = static_cast<float>(sum / (2 * half + 1));
        sum += at(i + half + 1) - at(i - half);
    }
}

uint64_t keyOf(const LfoShape& s, int32_t warps) {
    uint64_t h = 14695981039346656037ULL;
    const auto mix = [&h](uint64_t v) { h = (h ^ v) * 1099511628211ULL; };
    mix(static_cast<uint64_t>(s.wave) + 1);
    mix(std::bit_cast<uintptr_t>(s.data));
    mix(std::bit_cast<uintptr_t>(s.table));
    mix(std::bit_cast<uint32_t>(s.position));
    mix(std::bit_cast<uint32_t>(s.random));
    for (int32_t i = 0; i < warps; ++i) mix(std::bit_cast<uint32_t>(s.amounts[static_cast<size_t>(i)]));
    return h | 1;
}

} // namespace

const engine::ModulatorShape& plainShape() {
    static const engine::ModulatorShape shape = [] {
        engine::ModulatorShape s;
        s.pointCount = 3;
        s.x = {0.0f, 0.5f, 1.0f};
        s.y = {0.0f, 1.0f, 0.0f};
        constexpr std::array<float, 16> pattern{
            1.0f, 0.35f, 0.6f, 0.2f, 0.85f, 0.35f, 0.5f, 0.1f, 1.0f, 0.35f, 0.7f, 0.2f, 0.9f, 0.55f, 0.3f, 0.75f};
        for (size_t i = 0; i < s.steps.size(); ++i) s.steps[i] = pattern[i % pattern.size()];
        return s;
    }();
    return shape;
}

float LfoShape::source(float p) const {
    switch (wave) {
    case LfoTriangle: return 1.0f - 4.0f * std::fabs(p - 0.5f);
    case LfoSaw: return 2.0f * p - 1.0f;
    case LfoSquare: return p < 0.5f ? 1.0f : -1.0f;
    case LfoRandom: return random;
    case LfoDrawn: return data ? linesAt(data->x, data->y, data->pointCount, p) * 2.0f - 1.0f : 0.0f;
    case LfoTable: {
        if (!table || table->frames <= 0) return 0.0f;
        constexpr int32_t size = dsp::WavetableAsset::kSize;
        const float f = std::clamp(position, 0.0f, 1.0f) * static_cast<float>(table->frames - 1);
        const int32_t f0 = static_cast<int32_t>(f), f1 = std::min(f0 + 1, table->frames - 1);
        const float at = p * static_cast<float>(size);
        const int32_t i = static_cast<int32_t>(at) % size, j = (i + 1) % size;
        const float t = at - std::floor(at);
        const float *a = table->frame(0, f0), *b = table->frame(0, f1);
        const float va = a[i] + (a[j] - a[i]) * t, vb = b[i] + (b[j] - b[i]) * t;
        return std::clamp(va + (vb - va) * (f - static_cast<float>(f0)), -1.0f, 1.0f);
    }
    default: return std::sin(p * nota::math::tau<float>);
    }
}

float lfoShapeAt(const LfoShape& s, float p, LfoSmoothed& smoothed) {
    const int32_t warps = s.data ? s.warpCount : 0;
    int32_t done = 0; // warps already in the table
    for (int32_t i = 0; i < warps; ++i)
        if (static_cast<Warp>(s.data->warps[static_cast<size_t>(i)]) == Warp::Smooth) done = i + 1;
    if (!warps) return s.source(p);
    if (done) {
        if (const uint64_t key = keyOf(s, done); key != smoothed.key) {
            smoothed.key = key;
            for (int32_t i = 0, first = 0; i < done; ++i) {
                if (static_cast<Warp>(s.data->warps[static_cast<size_t>(i)]) != Warp::Smooth) continue;
                for (int32_t k = 0; k < LfoSmoothed::kSize; ++k)
                    smoothed.scratch[static_cast<size_t>(k)] = warped(s, first, i, first ? &smoothed : nullptr,
                        static_cast<float>(k) / static_cast<float>(LfoSmoothed::kSize));
                smooth(smoothed, s.amounts[static_cast<size_t>(i)]);
                first = i + 1;
            }
        }
    }
    return warped(s, done, warps, done ? &smoothed : nullptr, p);
}

} // namespace nota::detail
