// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// One target's cables, summed (specs/170). Shared by the parameters and the modulation system's own targets.

#pragma once

#include "automation/CvCurve.h"
#include "automation/Modulation.h"
#include "render/RenderRoutingPlan.h"

#include <atomic>
#include <cstddef>

namespace nota::detail {

// A cable's source now, and what it can reach.
bool readCableSource(
    const RenderRoutingPlan::CompiledCvLinkEntry& entry, const CvLink& link, float& value, float& low, float& high);

// Where one cable alone takes the target, before it is held to the range.
inline float combineCable(int32_t mode, float base, float depth, float source, float min, float span) {
    switch (mode) {
    case 1: return base * (1.0f + depth * source);
    case 2: return base + depth * (min + (source * 0.5f + 0.5f) * span - base);
    default: return base + depth * source * span;
    }
}

// The target's value now, held to its range. False when no source can be read.
bool sumCables(const RenderRoutingPlan& plan, const RenderRoutingPlan::CompiledCvTarget& target, float base, float min,
    float span, float& value);

} // namespace nota::detail
