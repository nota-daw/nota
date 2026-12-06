// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "render/RenderMixerAutomation.h"

#include "model/Track.h"
#include "nota/dsp/rt/AutomationRender.h"
#include "nota/dsp/rt/AutomationTypes.h"
#include "render/RenderGraphExecutor.h"

#include <algorithm>
#include <cstdint>
#include <span>

namespace nota::detail::render_detail {

bool renderTrackMixerLanes(const Track& track, const dsp::AutomationRenderClock& clock, const float* in, float* out,
    int32_t frames, const MixerControls& controls) {
    const dsp::AutomationLane* volume = nullptr;
    const dsp::AutomationLane* pan = nullptr;
    for (const dsp::TrackLane& lane : track.automation) {
        if (lane.suppressRead || lane.nested() || lane.points.empty()) continue;
        if (lane.target == dsp::AutomationTarget::Volume) volume = &lane;
        if (lane.target == dsp::AutomationTarget::Pan) pan = &lane;
    }
    if (!volume && !pan) return false;

    dsp::AutomationRenderCursor volumeCurve(
        volume ? std::span<const dsp::AutomationPoint>(volume->points) : std::span<const dsp::AutomationPoint>{});
    dsp::AutomationRenderCursor panCurve(
        pan ? std::span<const dsp::AutomationPoint>(pan->points) : std::span<const dsp::AutomationPoint>{});
    const bool group = track.type() == TrackType::Group;
    float lastPan = controls.pan;
    PanStage channel(controls.pan, 1.0f, controls.to, controls.from, controls.fadePosition, controls.fadeStep);
    for (int32_t i = 0; i < frames; ++i) {
        const double beat = clock.beatAtOffset(i);
        const float gain = volume ? volumeCurve.valueAt(beat) : controls.volume;
        const float balance = pan ? std::clamp(panCurve.valueAt(beat), -1.0f, 1.0f) : controls.pan;
        if (group) {
            // Group buses preserve unity at centre and apply their own balance law.
            out[i * 2] = in[i * 2] * ((balance <= 0.0f ? 1.0f : 1.0f - balance) * gain);
            out[i * 2 + 1] = in[i * 2 + 1] * ((balance >= 0.0f ? 1.0f : 1.0f + balance) * gain);
        } else {
            if (balance != lastPan) {
                channel = PanStage(balance, 1.0f, controls.to, controls.from, controls.fadePosition, controls.fadeStep);
                lastPan = balance;
            }
            float l, r;
            channel.apply(i, in[i * 2], in[i * 2 + 1], l, r);
            out[i * 2] = l * gain;
            out[i * 2 + 1] = r * gain;
        }
    }
    return true;
}

} // namespace nota::detail::render_detail
