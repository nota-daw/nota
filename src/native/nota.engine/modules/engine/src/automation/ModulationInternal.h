// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// ModulationInternal — shared CV modulation target resolution and accessors.

#pragma once

#include "automation/ModCycle.h"
#include "automation/ModFields.h"
#include "automation/Modulation.h"
#include "model/ParamResolve.h"
#include "model/Track.h"
#include "devices/DeviceTypes.h"

#include <cstddef>
#include <cstdint>
#include <atomic>

namespace nota::detail {

inline std::atomic<int32_t>* modulatorInput(const Modulator& mod, int32_t field) {
    if (field == static_cast<int32_t>(ModField::InputA) &&
        (mod.kind == ModulatorKind::Math || mod.kind == ModulatorKind::Scope))
        return &mod.inputA;
    if (field == static_cast<int32_t>(ModField::InputB) && mod.kind == ModulatorKind::Math) return &mod.inputB;
    return nullptr;
}

// A nested Drum Rack is addressed by the containing chain's stable UID as
// well as its pad UID. Its encoded UI host is recomputed after outer reorders.
inline const RackCore* cvRack(const Track& t, int32_t host, uint64_t outer) {
    if (!outer) return rackAtHost(t, host);
    auto* root = t.instrument ? t.instrument->asRack() : nullptr;
    auto* child = root ? root->childInstrument(outer) : nullptr;
    return child ? child->asRack() : nullptr;
}
inline int32_t cvHost(const Track& t, int32_t host, uint64_t outer) {
    if (!outer) return host;
    auto* root = t.instrument ? t.instrument->asRack() : nullptr;
    const int32_t index = root ? root->chainIndexOfUid(outer) : -1;
    return index >= 0 ? kNestedRackBase - index : kNestedRackBase + 1;
}
inline ParamOwner cvNested(const Track& t, int32_t host, uint64_t chain, int32_t slot, uint64_t outer) {
    ParamOwner result;
    auto* rack = cvRack(t, host, outer);
    if (!rack) return result;
    if (slot >= 0) result.device = rack->childDevice(chain, slot);
    else if (RackCore::isMidiTarget(slot))
        result.midi = rack->childMidi(chain, slot);
    else if (slot == -1)
        result.instrument = rack->childInstrument(chain);
    return result;
}

// A target inside the modulation system: a modulator's field or a cable's depth (specs/170). Its own
// value stays in the modulator or cable; cables move a live copy of it (ModulatorState, CableState).
struct InnerTarget {
    const Modulator* mod = nullptr;
    const CvLink* cable = nullptr;
    ModulationRange range;
    explicit operator bool() const { return mod || cable; }
    float own(int32_t field, double beatsPerSecond) const {
        if (cable) return cable->depth.load(std::memory_order_relaxed);
        const auto f = static_cast<ModField>(field);
        if (f == ModField::RateHz)
            return rateToShare(mod->synced(), mod->get(mod->synced() ? ModField::RateSyncBeats : ModField::RateHz));
        return f == ModField::Phase ? phaseTurn(*mod, beatsPerSecond) : mod->get(f);
    }
};
inline InnerTarget innerTarget(const Track& t, int32_t kind, int32_t dev, int32_t param) {
    InnerTarget target;
    if (kind == static_cast<int32_t>(CvTargetKind::Modulator)) {
        for (const auto& m : t.modulators)
            if (m.id == dev) {
                if (const auto range = modulationRange(m, param)) target = {&m, nullptr, *range};
                break;
            }
    } else if (kind == static_cast<int32_t>(CvTargetKind::Cable) && param == 0) {
        for (const auto& l : t.cvLinks)
            if (l.number == dev) {
                target = {nullptr, &l, {-1.0f, 1.0f}};
                break;
            }
    }
    return target;
}

inline ParamOwner targetOwner(Track& t, int32_t kind, int32_t dev, uint64_t uid, int32_t slot, uint64_t outer = 0) {
    if (uid != 0) return cvNested(t, dev, uid, slot, outer);
    ParamOwner o;
    if (isInnerTarget(kind)) return o;
    if (kind == static_cast<int32_t>(CvTargetKind::Instrument)) o.instrument = t.instrument.get();
    else if (kind == static_cast<int32_t>(CvTargetKind::MidiFx)) {
        if (dev >= 0 && dev < static_cast<int32_t>(t.midiEffects.size()))
            o.midi = t.midiEffects[static_cast<size_t>(dev)].get();
    } else if (dev >= 0 && dev < static_cast<int32_t>(t.devices.size()))
        o.device = t.devices[static_cast<size_t>(dev)].get();
    return o;
}

inline bool targetValid(
    Track& t, int32_t kind, int32_t dev, int32_t param, uint64_t uid = 0, int32_t slot = -1, uint64_t outer = 0) {
    if (isInnerTarget(kind)) return static_cast<bool>(innerTarget(t, kind, dev, param));
    const ParamOwner o = targetOwner(t, kind, dev, uid, slot, outer);
    if (param < 0) return false;
    if (kind == static_cast<int32_t>(CvTargetKind::Instrument))
        return o.instrument && param < o.instrument->pluginParamCount();
    if (kind == static_cast<int32_t>(CvTargetKind::MidiFx)) return o.midi && param < o.midi->paramCount();
    return o.device && param < o.device->paramCount() && !o.device->isLatencyConfigurationParam(param);
}

inline bool targetValidOrPending(
    Track& t, int32_t kind, int32_t dev, int32_t param, uint64_t uid = 0, int32_t slot = -1, uint64_t outer = 0) {
    if (targetValid(t, kind, dev, param, uid, slot, outer)) return true;
    if (param < 0 || kind != static_cast<int32_t>(CvTargetKind::Instrument)) return false;
    const ParamOwner o = targetOwner(t, kind, dev, uid, slot, outer);
    return o.instrument && o.instrument->pluginLoadState() != 0;
}

inline float targetGet(Track& t, int32_t kind, int32_t dev, int32_t param, float& mn, float& mx, uint64_t uid = 0,
    int32_t slot = -1, uint64_t outer = 0) {
    mn = 0.0f;
    mx = 1.0f;
    if (isInnerTarget(kind)) {
        const auto inner = innerTarget(t, kind, dev, param);
        if (!inner) return 0.0f;
        mn = inner.range.min;
        mx = inner.range.max;
        return inner.own(param, 2.0);
    }
    const ParamOwner o = targetOwner(t, kind, dev, uid, slot, outer);
    if (kind == static_cast<int32_t>(CvTargetKind::Instrument))
        return o.instrument ? o.instrument->pluginParamGet(param) : 0.0f;
    if (kind == static_cast<int32_t>(CvTargetKind::MidiFx)) {
        if (!o.midi) return 0.0f;
        mn = o.midi->paramMin(param);
        mx = o.midi->paramMax(param);
        return o.midi->getParam(param);
    }
    if (!o.device) return 0.0f;
    mn = o.device->paramMin(param);
    mx = o.device->paramMax(param);
    return o.device->getParam(param);
}

inline void targetSet(Track& t, int32_t kind, int32_t dev, int32_t param, float v, uint64_t uid = 0, int32_t slot = -1,
    uint64_t outer = 0) {
    const ParamOwner o = targetOwner(t, kind, dev, uid, slot, outer);
    if (kind == static_cast<int32_t>(CvTargetKind::Instrument)) {
        if (o.instrument) o.instrument->pluginParamSet(param, v);
    } else if (kind == static_cast<int32_t>(CvTargetKind::MidiFx)) {
        if (o.midi) o.midi->setParam(param, v);
    } else if (o.device)
        o.device->setLiveParam(param, v);
}

} // namespace nota::detail
