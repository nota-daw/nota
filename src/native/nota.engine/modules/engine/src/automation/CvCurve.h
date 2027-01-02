// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A cable's response curve (specs/170): maps a source's own range, as 0..1, onto itself.

#pragma once

#include "nota/engine/ModulationTypes.h"

#include <algorithm>
#include <array>
#include <cstddef>
#include <cstdint>

namespace nota::detail {

// Straight lines between points whose x ascends. Shared by cable curves and LFO shapes.
template <size_t N> float linesAt(const std::array<float, N>& x, const std::array<float, N>& y, int32_t n, float at) {
    if (n <= 0) return at;
    if (at <= x[0]) return y[0];
    for (size_t i = 1; i < static_cast<size_t>(n); ++i)
        if (at <= x[i]) {
            const float width = x[i] - x[i - 1];
            return width > 1e-6f ? y[i - 1] + (y[i] - y[i - 1]) * (at - x[i - 1]) / width : y[i];
        }
    return y[static_cast<size_t>(n) - 1];
}

inline float curveAt(const engine::CvCurve& curve, float u) {
    switch (static_cast<engine::CvCurveKind>(curve.kind)) {
    case engine::CvCurveKind::Exp: return u * u * u;
    case engine::CvCurveKind::Log: return 1.0f - (1.0f - u) * (1.0f - u) * (1.0f - u);
    case engine::CvCurveKind::S: return u * u * (3.0f - 2.0f * u);
    case engine::CvCurveKind::Drawn: return linesAt(curve.x, curve.y, curve.pointCount, u);
    default: return u;
    }
}

inline float shapeSource(const engine::CvCurve* curve, float value, float low, float high) {
    if (!curve || high - low < 1e-9f) return value;
    return low + (high - low) * curveAt(*curve, std::clamp((value - low) / (high - low), 0.0f, 1.0f));
}

} // namespace nota::detail
