// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#pragma once

#include "model/MainAudioPlan.h"

#include <algorithm>
#include <cstddef>
#include <cstdint>

namespace nota::detail {

// How solo travels when tracks play into other tracks. The mix and what M and S show
// (TrackOps::readTrackMix) both take it from here.
//
// own: in, the tracks heard by their own or a group's solo; out, those whose own clips sound,
// as a soloed receiving bus hears its sources. heard: own plus the buses they play through,
// whose own clips stay silent.
inline void spreadSolo(const MainAudioPlan& plan, size_t ntracks, uint8_t* own, uint8_t* heard) noexcept {
    for (auto it = plan.order.rbegin(); it != plan.order.rend(); ++it)
        for (const auto& edge : plan.nodes[*it].edges)
            if (edge.to < ntracks && own[edge.to]) own[*it] = 1;
    std::copy_n(own, ntracks, heard);
    for (size_t i : plan.order)
        for (const auto& edge : plan.nodes[i].edges)
            if (edge.to < ntracks && heard[i]) heard[edge.to] = 1;
}

} // namespace nota::detail
