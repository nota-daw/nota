// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "automation/AutomationOps.h"
#include "automation/Modulation.h"
#include "automation/ModulationInternal.h"
#include "core/EngineRuntime.h"
#include "devices/RackOps.h"
#include "model/Graph.h"
#include "model/Track.h"
#include "nota/devices/racks/RackCore.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/MidiDevice.h"
#include "nota/engine/ModulationTypes.h"

#include <atomic>
#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <span>
#include <string_view>

namespace nota::detail {
namespace {

engine::CvPortAddress devicePort(const Track& track, const EngineRuntime& runtime, engine::CvObjectKind kind,
    int32_t host, uint64_t chainUid, int32_t slot, uint64_t outer, int32_t parameter) {
    const auto* rack = chainUid ? cvRack(track, host, outer) : nullptr;
    const int32_t chain = chainUid ? (rack ? rack->chainIndexOfUid(chainUid) : -2) : -1;
    if (kind == engine::CvObjectKind::MidiEffect && RackCore::isMidiTarget(slot))
        slot = RackCore::midiTargetIndex(slot);
    const int32_t address = chainUid ? cvHost(track, host, outer) : -1;
    const auto identity = chainUid && chain < 0
                              ? 0
                              : runtime.routingObjectId(track.id(), address, chain, static_cast<int32_t>(kind), slot);
    return {{track.routingIdentity(), identity}, track.id(), address, chain, slot, parameter, kind};
}

ParamOwner parameterOwner(const Track& track, const EngineRuntime& runtime, const engine::CvPortAddress& address) {
    using Kind = engine::CvObjectKind;
    ParamOwner owner;
    if (address.kind == Kind::Modulator || address.kind == Kind::Cable) return owner;
    if (address.chain < 0) {
        switch (address.kind) {
        case Kind::Instrument: owner.instrument = track.instrument.get(); break;
        case Kind::AudioEffect: owner.device = track.devices[static_cast<size_t>(address.slot)].get(); break;
        case Kind::MidiEffect: owner.midi = track.midiEffects[static_cast<size_t>(address.slot)].get(); break;
        default: break;
        }
        return owner;
    }
    const auto* rack = runtime.racks().coreAt(track.id(), address.rack);
    if (!rack) return owner;
    const auto uid = rack->chainBaseUid(address.chain);
    switch (address.kind) {
    case Kind::Instrument: owner.instrument = rack->childInstrument(uid); break;
    case Kind::AudioEffect: owner.device = rack->childDevice(uid, address.slot); break;
    case Kind::MidiEffect: owner.midi = rack->childMidi(uid, RackCore::midiTarget(address.slot)); break;
    default: break;
    }
    return owner;
}

int32_t parameterCount(const ParamOwner& owner) {
    if (owner.instrument) return owner.instrument->pluginParamCount();
    if (owner.midi) return owner.midi->paramCount();
    return owner.device ? owner.device->paramCount() : 0;
}

uint8_t parameterPorts(const ParamOwner& owner, int32_t index) {
    using namespace engine;
    if (owner.instrument) return owner.instrument->pluginParamId(index) == "view" ? 0 : CvParameterInput;
    if (owner.midi) {
        const auto* name = owner.midi->paramName(index);
        return name && std::string_view(name) == "View" ? 0 : CvParameterInput;
    }
    if (!owner.device || owner.device->isLatencyConfigurationParam(index)) return 0;
    const auto* name = owner.device->paramName(index);
    const bool reserved = owner.device->hostsPlugin()
                              ? name && std::string_view(name) == "View"
                              : (owner.device->paramFlags(index) & (dsp::kParamEditorView | dsp::kParamConfig)) != 0;
    return reserved ? 0 : CvParameterInput | CvParameterOutput;
}

} // namespace

int32_t AutomationOps::cvParameterPorts(
    const engine::CvPortAddress& address, int32_t first, std::span<uint8_t> ports) const {
    const auto track = rt_.findTrackAuthoring(address.track);
    if (!track || first < 0 || !address.identity.object || track->routingIdentity() != address.identity.track ||
        rt_.routingObjectId(address.track, address.rack, address.chain, static_cast<int32_t>(address.kind),
            address.slot) != address.identity.object)
        return 0;
    if (address.kind == engine::CvObjectKind::Modulator || address.kind == engine::CvObjectKind::Cable) {
        const bool modulator = address.kind == engine::CvObjectKind::Modulator;
        const int32_t left = std::max(0, (modulator ? kModFieldCount : 1) - first);
        const auto fields = std::min(static_cast<size_t>(left), ports.size());
        const auto kind = static_cast<int32_t>(modulator ? CvTargetKind::Modulator : CvTargetKind::Cable);
        for (size_t i = 0; i < fields; ++i)
            ports[i] = targetValid(*track, kind, address.slot, first + static_cast<int32_t>(i))
                           ? engine::CvParameterInput
                           : uint8_t{0};
        return left;
    }
    const auto owner = parameterOwner(*track, rt_, address);
    const int32_t count = std::max(0, parameterCount(owner) - first);
    const auto n = std::min(static_cast<size_t>(count), ports.size());
    for (size_t i = 0; i < n; ++i) ports[i] = parameterPorts(owner, first + static_cast<int32_t>(i));
    return count;
}

engine::CvTopology AutomationOps::cvTopology() const {
    using Kind = engine::CvObjectKind;
    engine::CvTopology snapshot;
    const auto& graph = *rt_.authoring_;
    for (const auto& owner : graph.allTracks()) {
        for (const auto& mod : owner->modulators) {
            engine::CvTopologyModulator node{{mod.identity, owner->routingIdentity(), owner->id(), mod.id}, {}, {},
                static_cast<int32_t>(mod.kind), 0};
            if (const auto* a = modulatorInput(mod, static_cast<int32_t>(ModField::InputA))) {
                node.inputs |= 1;
                node.inputA = modulatorEndpoint(*owner, a->load(std::memory_order_relaxed));
            }
            if (const auto* b = modulatorInput(mod, static_cast<int32_t>(ModField::InputB))) {
                node.inputs |= 2;
                node.inputB = modulatorEndpoint(*owner, b->load(std::memory_order_relaxed));
            }
            snapshot.modulators.push_back(node);
        }
        for (size_t i = 0; i < owner->cvLinks.size(); ++i) {
            const auto& link = owner->cvLinks[i];
            const auto target = link.targetTrack < 0 ? owner : rt_.findTrackAuthoring(link.targetTrack);
            if (!target) continue;
            const auto kind = link.targetKind == 1   ? Kind::Instrument
                              : link.targetKind == 2 ? Kind::MidiEffect
                              : link.targetKind == 3 ? Kind::Modulator
                              : link.targetKind == 4 ? Kind::Cable
                                                     : Kind::AudioEffect;
            const int32_t slot = link.targetChainUid        ? link.targetSlot
                                 : kind == Kind::Instrument ? -1
                                                            : link.targetDevice;
            auto to = devicePort(*target, rt_, kind, link.targetDevice, link.targetChainUid, slot, link.targetOuterUid,
                link.targetParam);
            if (!to.identity.object) continue;
            auto from = link.sourceKind == 0
                            ? devicePort(*owner, rt_, Kind::Modulator, -1, 0, link.sourceModId, 0, -1)
                            : devicePort(*owner, rt_, Kind::AudioEffect, link.sourceDevice, link.sourceChainUid,
                                  link.sourceChainUid ? link.sourceSlot : link.sourceDevice, link.sourceOuterUid,
                                  link.sourceParam);
            if (from.identity.object) snapshot.links.push_back({from, to, link.identity, static_cast<int32_t>(i)});
        }
    }
    return snapshot;
}

} // namespace nota::detail
