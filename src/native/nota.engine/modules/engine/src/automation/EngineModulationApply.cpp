// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// AutomationOps — block-rate CV modulation apply/restore and modulation self-test.

#include "automation/AutomationOps.h"
#include "automation/CvSum.h"
#include "automation/ModCycle.h"
#include "automation/Modulation.h"
#include "automation/ModulationInternal.h"
#include "core/EnginePrelude.h"
#include "core/EngineRuntime.h"
#include "tracks/TrackOps.h"
#include "model/Graph.h"
#include "model/ParamResolve.h"
#include "render/RenderRoutingPlan.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <memory>
#include <vector>

namespace nota::detail {

// ---- block-rate apply / restore (audio thread, called from mixGraph) -------

void EngineRuntime::replayMasterCv(const RenderRoutingPlan& plan, const float* values) {
    for (size_t i : plan.masterCvLinks()) {
        const auto& entry = plan.cvLinks()[i];
        const float value = values[entry.masterWrite];
        if (!std::isfinite(value)) continue;
        const auto& link = entry.ownerTrack->cvLinks[static_cast<size_t>(entry.linkIndex)];
        targetSet(*entry.targetTrack, entry.targetKind, entry.targetDevice, entry.targetParam, value,
            entry.targetChainUid, entry.targetSlot, link.targetOuterUid);
    }
}

void AutomationOps::applyModulation(Graph* g) {
    const RenderRoutingPlan* plan = g ? g->routingPlan.get() : nullptr;
    if (!plan) return;
    using Kind = RenderRoutingPlan::CompiledParamEndpoint::Kind;
    for (const auto& target : plan->cvTargets()) {
        const auto& e = plan->cvLinks()[target.first];
        const CvLink& link = e.ownerTrack->cvLinks[static_cast<size_t>(e.linkIndex)];
        const float base = link.base.load(std::memory_order_relaxed);
        const auto& dst = e.destParam;
        const bool fresh =
            !link.targetOuterUid && (!dst.nested || (dst.rack && dst.rack->liveGeneration() == dst.expectedRackGen));
        float value;
        if (fresh) {
            if (dst.kind == Kind::Invalid || !sumCables(*plan, target, base, dst.minVal, dst.spanVal, value)) continue;
            switch (dst.kind) {
            case Kind::InstrumentPlugin:
            case Kind::NestedRackInstrumentPlugin:
                if (dst.instrument) dst.instrument->setRenderPluginParam(dst.paramIndex, value);
                break;
            case Kind::MidiDeviceGeneric:
            case Kind::NestedRackMidiGeneric:
                if (dst.midi) dst.midi->setParam(dst.paramIndex, value);
                break;
            case Kind::DeviceGeneric:
            case Kind::NestedRackDeviceGeneric:
                if (dst.device) {
                    dst.device->setLiveParam(dst.paramIndex, value);
                    if (rt_.masterCvCapture_ && e.masterWrite >= 0) rt_.masterCvCapture_[e.masterWrite] = value;
                }
                break;
            default: break;
            }
            continue;
        }
        if (!targetValid(*e.targetTrack, e.targetKind, e.targetDevice, e.targetParam, e.targetChainUid, e.targetSlot,
                link.targetOuterUid))
            continue;
        float mn, mx;
        targetGet(*e.targetTrack, e.targetKind, e.targetDevice, e.targetParam, mn, mx, e.targetChainUid, e.targetSlot,
            link.targetOuterUid);
        if (!sumCables(*plan, target, base, mn, mx - mn, value)) continue;
        targetSet(*e.targetTrack, e.targetKind, e.targetDevice, e.targetParam, value, e.targetChainUid, e.targetSlot,
            link.targetOuterUid);
        if (rt_.masterCvCapture_ && e.masterWrite >= 0) rt_.masterCvCapture_[e.masterWrite] = value;
    }
}

int32_t AutomationOps::modulatorScope(int32_t trackId, int32_t modId, float* values, float* dts, int32_t cap) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return 0;
    for (auto& m : t->modulators)
        if (m.id == modId) return m.readScope(values, dts, cap);
    return 0;
}

// ---- self-test -------------------------------------------------------------

bool AutomationOps::modulationSelfTest() {
    auto tid = rt_.devices().addInstrumentTrack();
    const int32_t dev = rt_.devices().addTrackBuiltinDevice(tid, 3); // Delay (has params)
    if (dev < 0) return false;
    const int32_t mod = addModulator(tid, 0); // LFO
    if (mod < 0) return false;
    modulatorSet(tid, mod, static_cast<int32_t>(ModField::Waveform), 2); // saw (monotonic in phase)
    modulatorSet(tid, mod, static_cast<int32_t>(ModField::TempoSync), 1);
    modulatorSet(tid, mod, static_cast<int32_t>(ModField::RateSyncBeats), 1.0f);
    modulatorSet(tid, mod, static_cast<int32_t>(ModField::Depth), 1.0f);
    const int32_t link = addCvLink(tid, mod, dev, 0);
    if (link < 0) return false;
    if (!deviceParamModulated(tid, dev, 0)) return false;

    const auto modulateAt = [this](double at) {
        updateModulators(rt_.authoring_.get(), {.beat = at, .time = at, .jumped = true, .started = true});
        applyModulation(rt_.authoring_.get());
    };
    // Two different beats produce two different modulated values; the stored base is
    // untouched by apply (the atomic holds the live modulated value, no restore).
    Device* d = rt_.devices().deviceAt(tid, dev);
    const float base = cvLinkBase(tid, link);
    modulateAt(0.10); // saw near trough
    const float v0 = d->getParam(0);
    modulateAt(0.90); // saw near crest
    const float v1 = d->getParam(0);
    const bool moved = std::fabs(v1 - v0) > 1e-4f && std::fabs(cvLinkBase(tid, link) - base) < 1e-5f;

    // Cross-track: tid's LFO modulates a device param on a second track.
    auto tid2 = rt_.devices().addInstrumentTrack();
    const int32_t dev2 = rt_.devices().addTrackBuiltinDevice(tid2, 3);
    const int32_t xlink = addCvLinkTo(tid, mod, tid2, dev2, 0);
    const bool xTargetsOther =
        xlink >= 0 && cvLinkTargetTrack(tid, xlink) == tid2 && deviceParamModulated(tid2, dev2, 0);
    Device* d2 = rt_.devices().deviceAt(tid2, dev2);
    const float base2 = cvLinkBase(tid, xlink);
    modulateAt(0.10); // saw near trough → moves down from base
    const bool xMoved = std::fabs(d2->getParam(0) - base2) > 1e-4f;
    // Removing the cross-track link restores the target param to its base.
    removeCvLink(tid, xlink);
    const bool restored = std::fabs(rt_.devices().deviceAt(tid2, dev2)->getParam(0) - base2) < 1e-4f;
    addCvLinkTo(tid, mod, tid2, dev2, 0); // re-add for the remap checks below

    // Remap: reordering the target device follows the link; removing it drops the link.
    rt_.devices().addTrackBuiltinDevice(tid2, 4); // Utility at index 1
    rt_.devices().moveDevice(tid2, dev2, 1);      // move the modulated device 0 -> 1
    const bool followed = cvLinkTargetTrack(tid, xlink) == tid2 && cvLinkDevice(tid, xlink) == 1;
    rt_.devices().removeDevice(tid2, 1);        // remove the (now index-1) modulated device
    const bool dropped = cvLinkCount(tid) == 1; // cross-track link gone; self link remains

    // Envelope follower: kind 1, and driving it with a level raises its output.
    const int32_t env = addModulator(tid, 1);
    modulatorSet(tid, env, static_cast<int32_t>(ModField::Attack), 1.0f); // fast attack
    bool envOk = modulatorKind(tid, env) == 1;
    if (auto et = rt_.findTrackAuthoring(tid))
        if (auto* ep = modulatorPtr(*et, env))
            for (int i = 0; i < 100; ++i) ep->updateEnv(0.8f, 0.01); // ~1s of high level
    envOk = envOk && modulatorValue(tid, env) > 0.3f;

    // ADSR: gate on → rises to sustain; gate off → releases to 0.
    const int32_t adsr = addModulator(tid, 3);
    modulatorSet(tid, adsr, static_cast<int32_t>(ModField::Attack), 5.0f);
    modulatorSet(tid, adsr, static_cast<int32_t>(ModField::Decay), 5.0f);
    modulatorSet(tid, adsr, static_cast<int32_t>(ModField::Sustain), 0.5f);
    bool adsrOk = modulatorKind(tid, adsr) == 3;
    if (auto at = rt_.findTrackAuthoring(tid))
        if (auto* ap = modulatorPtr(*at, adsr)) {
            for (int i = 0; i < 100; ++i) ap->updateAdsr(true, 0.01); // attack → decay → sustain
            const float held = modulatorValue(tid, adsr);
            for (int i = 0; i < 300; ++i) ap->updateAdsr(false, 0.01); // release → 0
            adsrOk = adsrOk && held > 0.3f && modulatorValue(tid, adsr) < 0.05f;
        }
    envOk = envOk && adsrOk;

    // Math: two macros (0.3, 0.4) added → 0.7.
    const int32_t ma = addModulator(tid, 4);
    modulatorSet(tid, ma, static_cast<int32_t>(ModField::Depth), 0.3f);
    const int32_t mb = addModulator(tid, 4);
    modulatorSet(tid, mb, static_cast<int32_t>(ModField::Depth), 0.4f);
    const int32_t mth = addModulator(tid, 5);
    modulatorSet(tid, mth, static_cast<int32_t>(ModField::Waveform), 0); // op Add
    modulatorSet(tid, mth, static_cast<int32_t>(ModField::InputA), static_cast<float>(ma));
    modulatorSet(tid, mth, static_cast<int32_t>(ModField::InputB), static_cast<float>(mb));
    updateModulators(rt_.authoring_.get(), {.seconds = 0.01});
    bool mathOk = std::fabs(modulatorValue(tid, mth) - 0.7f) < 1e-3f;
    // Scale with a gain above 1 (the Math gain runs 0..2, #92): 0.3 × 1.5 = 0.45.
    modulatorSet(tid, mth, static_cast<int32_t>(ModField::Waveform), 4); // op Scale
    modulatorSet(tid, mth, static_cast<int32_t>(ModField::Depth), 1.5f);
    updateModulators(rt_.authoring_.get(), {.seconds = 0.01});
    mathOk = mathOk && std::fabs(modulatorValue(tid, mth) - 0.45f) < 1e-3f;
    envOk = envOk && mathOk;

    // Removing the modulator must drop all its remaining links.
    removeModulator(tid, mod);
    const bool cleaned = cvLinkCount(tid) == 0;

    // Param → param source: dev's param 0 drives its own param 1 (no modulator).
    const int32_t psl = addCvLinkFromParam(tid, dev, 0, -1, dev, 1);
    const bool psOk = psl >= 0 && cvLinkSourceKind(tid, psl) == 1 && cvLinkSourceDevice(tid, psl) == dev &&
                      cvLinkSourceParam(tid, psl) == 0;

    rt_.tracks().removeTrack(tid);
    rt_.tracks().removeTrack(tid2);
    return moved && restored && cleaned && xTargetsOther && xMoved && followed && dropped && envOk && psOk;
}

} // namespace nota::detail
