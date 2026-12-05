// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "render/RenderParameterAutomation.h"

#include "automation/Modulation.h"
#include "model/Graph.h"
#include "model/ParamResolve.h"
#include "model/Track.h"
#include "nota/devices/racks/RackCore.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/MidiDevice.h"
#include "nota/dsp/rt/AutomationTypes.h"

#include <algorithm>
#include <cstddef>
#include <cstdint>

namespace nota::detail {

RenderParameterAutomation::RenderParameterAutomation(
    const Graph* graph, const Track& track, const dsp::AutomationRenderClock& clock)
    : track_(track), plan_(graph ? graph->routingPlan.get() : nullptr), context_{this, find, visitLanes, clock} {
    if (!plan_ || !clock.rolling || clock.samplesPerBeat <= 0.0 || track_.automation.empty()) return;
    if (graph->masterTrack.get() == &track_) {
        targets_ = plan_->masterLaneTargets();
        return;
    }
    const int32_t index = plan_->findTrackIndex(track_.id());
    if (index < 0) return;
    const auto& tracks = plan_->automatedTracks();
    const auto it = std::lower_bound(tracks.begin(), tracks.end(), index,
        [](const RenderRoutingPlan::CompiledAutomationTrack& entry, int32_t i) { return entry.trackIndex < i; });
    if (it == tracks.end() || it->track != &track_) return;
    targets_ = it->laneTargets;
    ccRoutes_ = plan_->ccRoutesForTrack(static_cast<std::size_t>(index));
}

bool automationHasLaterWriter(const Track& track, const RenderRoutingPlan& plan,
    const std::vector<RenderRoutingPlan::CompiledCcRouteEntry>* ccRoutes, const TrackLane& lane,
    const RenderRoutingPlan::CompiledParamEndpoint& endpoint) {
    const auto kind = lane.target == dsp::AutomationTarget::MidiDeviceParam
                          ? CvTargetKind::MidiFx
                          : (lane.target == dsp::AutomationTarget::PluginParam &&
                                        (lane.nested() ? lane.slot == -1 : lane.deviceIndex < 0)
                                    ? CvTargetKind::Instrument
                                    : CvTargetKind::Device);
    // Let the scalar route keep driving parameters that another control source
    // can write after the lane. This preserves the existing source ordering.
    for (const auto& link : plan.cvLinks())
        if (link.targetTrack == &track && link.targetKind == static_cast<int32_t>(kind) &&
            link.targetParam == lane.paramIndex && link.targetDevice == lane.deviceIndex &&
            link.targetChainUid == lane.chainUid && (!lane.nested() || link.targetSlot == lane.slot))
            return true;
    if (ccRoutes)
        for (const auto& route : *ccRoutes)
            if (route.target.device && route.target.paramIndex == lane.paramIndex &&
                route.target.host == lane.deviceIndex && route.target.chainUid == lane.chainUid &&
                (!lane.nested() || route.target.slot == lane.slot))
                return true;
    if (lane.nested() && endpoint.rack)
        if (const auto* rack = endpoint.rack->live())
            for (const auto& mapping : rack->mappings) {
                const bool slotMatches = lane.target == dsp::AutomationTarget::MidiDeviceParam
                                             ? (devices::RackCore::isMidiTarget(mapping.deviceIndex) &&
                                                   devices::RackCore::midiTargetIndex(mapping.deviceIndex) == lane.slot)
                                             : mapping.deviceIndex == lane.slot;
                if (mapping.paramIndex == lane.paramIndex && slotMatches && mapping.chainIndex >= 0 &&
                    static_cast<std::size_t>(mapping.chainIndex) < rack->chains.size() &&
                    rack->chains[static_cast<std::size_t>(mapping.chainIndex)].uid == lane.chainUid)
                    return true;
            }
    return false;
}

bool RenderParameterAutomation::matches(const TrackLane& lane, const RenderRoutingPlan::CompiledParamEndpoint& endpoint,
    const dsp::Device* device, const dsp::Instrument* instrument, const dsp::MidiDevice* midiDevice) const {
    if (endpoint.nested && (!endpoint.rack || endpoint.rack->liveGeneration() != endpoint.expectedRackGen)) {
        const auto owner = resolveNested(track_, lane.deviceIndex, lane.chainUid, lane.slot);
        return device       ? device == owner.device
               : instrument ? instrument == owner.instrument
                            : midiDevice && midiDevice == owner.midi;
    }
    return device       ? device == endpoint.device
           : instrument ? instrument == endpoint.instrument
                        : midiDevice && midiDevice == endpoint.midi;
}

void RenderParameterAutomation::visitLanes(const void* parameters, const dsp::Device* device,
    const dsp::Instrument* instrument, const dsp::MidiDevice* midiDevice, void* visitorContext,
    dsp::AutomationLaneVisitor visitor) {
    const auto& view = *static_cast<const RenderParameterAutomation*>(parameters);
    const auto& lanes = view.track_.automation;
    const std::size_t count = std::min(lanes.size(), view.targets_.size());
    for (std::size_t i = 0; i < count; ++i) {
        const auto& lane = lanes[i];
        if (lane.paramIndex < 0 || lane.suppressRead || lane.points.empty()) continue;
        if (device) {
            const auto want = (device->hostsPlugin() || device->asRack() != nullptr)
                                  ? dsp::AutomationTarget::PluginParam
                                  : dsp::AutomationTarget::DeviceParam;
            if (lane.target != want) continue;
            if (want == dsp::AutomationTarget::DeviceParam && device->isLatencyConfigurationParam(lane.paramIndex))
                continue;
        } else if (instrument) {
            if (lane.target != dsp::AutomationTarget::PluginParam || instrument->pluginParamSteps(lane.paramIndex) > 0)
                continue;
        } else if (midiDevice) {
            if (lane.target != dsp::AutomationTarget::MidiDeviceParam) continue;
        } else {
            continue;
        }
        const auto& endpoint = view.targets_[i];
        if (view.matches(lane, endpoint, device, instrument, midiDevice) &&
            !automationHasLaterWriter(view.track_, *view.plan_, view.ccRoutes_, lane, endpoint))
            visitor(visitorContext, lane);
    }
}

const dsp::AutomationLane* RenderParameterAutomation::find(
    const void* parameters, const dsp::Device* device, const dsp::Instrument* instrument, int32_t index) {
    const auto& view = *static_cast<const RenderParameterAutomation*>(parameters);
    const auto& lanes = view.track_.automation;
    for (std::size_t i = std::min(lanes.size(), view.targets_.size()); i > 0; --i) {
        const auto& lane = lanes[i - 1];
        if (lane.paramIndex != index || lane.suppressRead || lane.points.empty()) continue;
        const auto& target = view.targets_[i - 1];
        if (view.matches(lane, target, device, instrument, nullptr)) {
            if (device && lane.target == dsp::AutomationTarget::DeviceParam &&
                device->isLatencyConfigurationParam(index))
                return nullptr;
            return automationHasLaterWriter(view.track_, *view.plan_, view.ccRoutes_, lane, target) ? nullptr : &lane;
        }
    }
    return nullptr;
}

} // namespace nota::detail
