// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "model/Graph.h"
#include "model/Track.h"
#include "nota/dsp/rt/AutomationRender.h"

#include <cstdint>

namespace nota::detail::render_detail {

struct MixerControls {
    float volume;
    float pan;
    PanLaw to;
    PanLaw from;
    float fadePosition;
    float fadeStep;
};

bool renderTrackMixerLanes(const Track& track, const dsp::AutomationRenderClock& clock, const float* in, float* out,
    int32_t frames, const MixerControls& controls);

inline bool renderMixerAutomation(const Track& track, const dsp::AutomationRenderClock& clock, const float* in,
    float* out, int32_t frames, const MixerControls& controls) {
    return clock.rolling && clock.samplesPerBeat > 0.0 && !track.automation.empty() &&
           renderTrackMixerLanes(track, clock, in, out, frames, controls);
}

} // namespace nota::detail::render_detail
