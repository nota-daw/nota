// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "nota/dsp/rt/AutomationRender.h"
#include "render/RenderRoutingPlan.h"

#include <cstdint>
#include <span>
#include <vector>

namespace nota::detail {

bool automationHasLaterWriter(const Track& track, const RenderRoutingPlan& plan,
    const std::vector<RenderRoutingPlan::CompiledCcRouteEntry>* ccRoutes, const TrackLane& lane,
    const RenderRoutingPlan::CompiledParamEndpoint& endpoint);

// Borrows a track's compiled automation for the duration of a render. Racks
// pass the same view to their children and report offsets in the root window.
class RenderParameterAutomation {
  public:
    RenderParameterAutomation(const Graph* graph, const Track& track, const dsp::AutomationRenderClock& clock);
    RenderParameterAutomation(const RenderParameterAutomation&) = delete;
    RenderParameterAutomation& operator=(const RenderParameterAutomation&) = delete;

    const dsp::AutomationRenderContext* context() const { return targets_.empty() ? nullptr : &context_; }

  private:
    static const dsp::AutomationLane* find(
        const void* parameters, const dsp::Device* device, const dsp::Instrument* instrument, int32_t index);
    static void visitLanes(const void* parameters, const dsp::Device* device, const dsp::Instrument* instrument,
        const dsp::MidiDevice* midiDevice, void* visitorContext, dsp::AutomationLaneVisitor visitor);
    bool matches(const TrackLane& lane, const RenderRoutingPlan::CompiledParamEndpoint& endpoint,
        const dsp::Device* device, const dsp::Instrument* instrument, const dsp::MidiDevice* midiDevice) const;
    const Track& track_;
    const RenderRoutingPlan* plan_;
    std::span<const RenderRoutingPlan::CompiledParamEndpoint> targets_;
    const std::vector<RenderRoutingPlan::CompiledCcRouteEntry>* ccRoutes_ = nullptr;
    dsp::AutomationRenderContext context_;
};

} // namespace nota::detail
