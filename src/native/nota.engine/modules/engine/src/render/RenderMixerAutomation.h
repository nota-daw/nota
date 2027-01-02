// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "model/Graph.h"
#include "model/Track.h"
#include "nota/dsp/rt/AutomationRender.h"

#include <array>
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

// The send lanes playing on a track, by bus (specs/166); null on a bus without one. All null while
// the song stands still: the send level then holds the lane's value there.
using SendLanes = std::array<const TrackLane*, kMaxReturns>;
SendLanes playingSendLanes(const Graph& graph, int32_t trackIndex, const dsp::AutomationRenderClock& clock);

// out = in * the lane's level, sample by sample; `add` mixes into out instead.
void renderSendLane(const TrackLane& lane, const dsp::AutomationRenderClock& clock, const float* in, float* out,
    int32_t frames, bool add);

} // namespace nota::detail::render_detail
