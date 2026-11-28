// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Engine — CV modulation (Phase 3, Modular editor). Modulator (LFO) sources and
// CvLink edges to built-in device params. Add/remove are structural (clone +
// republish); field/depth/mode edits hit the live object's atomics. The block-rate
// apply/restore runs inside mixGraph (Engine_Render.cpp): each block we swing every
// modulated param around its base (= the device's atomic, which the UI wrote) and
// restore the base afterwards, so cards/knobs keep showing the base while the audio
// hears the modulation. Modulators are stateless (see Modulation.h), so this whole
// layer copies trivially across graph snapshots and needs no per-block phase state.

#include "Engine.h"
#include "RenderRoutingPlan.h"
#include "ParamResolve.h"

#include <algorithm>
#include <cmath>

namespace nota {

// ---- helpers ---------------------------------------------------------------

const Modulator* Engine::modulatorPtr(const Track& t, int32_t modId) {
    for (auto& m : t.modulators)
        if (m.id == modId) return &m;
    return nullptr;
}

// ---- modulator CRUD (message thread, structural) ---------------------------

int32_t Engine::addModulator(int32_t trackId, int32_t kind) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return -1;
    auto nt = cloneTrack(*old);
    Modulator m;
    m.id = nt->nextModId++;
    m.kind = static_cast<ModulatorKind>(kind);
    if (m.kind == ModulatorKind::Scope) m.scope = std::make_shared<ScopeHistory>();
    const int32_t id = m.id;
    nt->modulators.write().push_back(m);
    republishWithTrack(trackId, nt);
    return id;
}

bool Engine::removeModulator(int32_t trackId, int32_t modId) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return false;
    auto nt = cloneTrack(*old);
    auto& mods = nt->modulators.write();
    const size_t before = mods.size();
    mods.erase(
        std::remove_if(mods.begin(), mods.end(), [&](const Modulator& m) { return m.id == modId; }),
        mods.end());
    if (mods.size() == before) return false;
    // Restore + drop links fed by the removed modulator (leave param-source links alone).
    auto fedBy = [&](const CvLink& l) {
        return l.sourceKind == static_cast<int32_t>(CvSourceKind::Modulator) && l.sourceModId == modId;
    };
    for (auto& l : old->cvLinks)
        if (fedBy(l)) restoreLinkTarget(trackId, l);
    auto& links = nt->cvLinks.write();
    links.erase(std::remove_if(links.begin(), links.end(), fedBy), links.end());
    republishWithTrack(trackId, nt);
    return true;
}

int32_t Engine::modulatorCount(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    return t ? static_cast<int32_t>(t->modulators.size()) : 0;
}

int32_t Engine::modulatorIdAt(int32_t trackId, int32_t index) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || index < 0 || index >= static_cast<int32_t>(t->modulators.size())) return -1;
    return t->modulators[index].id;
}

int32_t Engine::modulatorKind(int32_t trackId, int32_t modId) const {
    auto t = findTrackAuthoring(trackId);
    if (!t) return -1;
    for (auto& m : t->modulators)
        if (m.id == modId) return static_cast<int32_t>(m.kind);
    return -1;
}

float Engine::modulatorGet(int32_t trackId, int32_t modId, int32_t field) const {
    auto t = findTrackAuthoring(trackId);
    if (!t) return 0.0f;
    for (auto& m : t->modulators)
        if (m.id == modId) return m.get(static_cast<ModField>(field));
    return 0.0f;
}

bool Engine::setRoutingModInput(int32_t trackId, int32_t target, int32_t field, int32_t source) {
    auto old = findTrackAuthoring(trackId);
    if (!old || (field != 10 && field != 11) || source < -1 || source == target) return false;
    const int kind = modulatorKind(trackId, target);
    if ((kind != 5 && kind != 6) || (kind == 6 && field != 10)
        || (source >= 0 && modulatorKind(trackId, source) < 0)) return false;
    if (modulatorGet(trackId, target, field) == source) return true;
    auto track = cloneTrack(*old);
    track->modulators.write();
    modulatorPtr(*track, target)->set(static_cast<ModField>(field), static_cast<float>(source));
    republishWithTrack(trackId, std::move(track)); return true;
}

void Engine::modulatorSet(int32_t trackId, int32_t modId, int32_t field, float value) {
    if (field == 10 || field == 11) {
        if (std::isfinite(value) && value >= -1 && static_cast<double>(value) <= INT32_MAX)
            setRoutingModInput(trackId, modId, field, static_cast<int32_t>(std::lround(value)));
        return;
    }
    auto t = findTrackAuthoring(trackId);
    if (!t) return;
    if (auto* m = modulatorPtr(*t, modId)) m->set(static_cast<ModField>(field), value);
}

float Engine::modulatorValue(int32_t trackId, int32_t modId) const {
    auto t = findTrackAuthoring(trackId);
    if (!t) return 0.0f;
    const double spb = transport_.samplesPerBeat();
    const double sr = transport_.sampleRate() > 0 ? transport_.sampleRate() : 44100.0;
    const double samples = static_cast<double>(transport_.playheadSamples());
    const double beat = spb > 0 ? samples / spb : 0.0;
    for (auto& m : t->modulators)
        if (m.id == modId) return m.eval(beat, samples / sr);
    return 0.0f;
}

// ---- CV link CRUD ----------------------------------------------------------

// ---- modulation target read/write (device / instrument / MIDI-FX) ----------

// A nested Drum Rack is addressed by the containing chain's stable UID as
// well as its pad UID. Its encoded UI host is recomputed after outer reorders.
static const RackCore* cvRack(const Track& t, int32_t host, uint64_t outer) {
    if (!outer) return rackAtHost(t, host);
    auto* root = t.instrument ? t.instrument->asRack() : nullptr;
    auto* child = root ? root->childInstrument(outer) : nullptr;
    return child ? child->asRack() : nullptr;
}
static int32_t cvHost(const Track& t, int32_t host, uint64_t outer) {
    if (!outer) return host;
    auto* root = t.instrument ? t.instrument->asRack() : nullptr;
    const int32_t index = root ? root->chainIndexOfUid(outer) : -1;
    return index >= 0 ? Engine::kNestedRackBase - index : Engine::kNestedRackBase + 1;
}
static ParamOwner cvNested(const Track& t, int32_t host, uint64_t chain, int32_t slot, uint64_t outer) {
    ParamOwner result;
    auto* rack = cvRack(t, host, outer);
    if (!rack) return result;
    if (slot >= 0) result.device = rack->childDevice(chain, slot);
    else if (RackCore::isMidiTarget(slot)) result.midi = rack->childMidi(chain, slot);
    else if (slot == -1) result.instrument = rack->childInstrument(chain);
    return result;
}

// The owner of a link's target: a track-level device, the instrument or a MIDI effect,
// or (uid != 0, specs/044) a child of the rack at `dev`. Reads the published graph only.
static ParamOwner targetOwner(Track& t, int32_t kind, int32_t dev, uint64_t uid, int32_t slot, uint64_t outer = 0) {
    if (uid != 0) return cvNested(t, dev, uid, slot, outer);
    ParamOwner o;
    if (kind == static_cast<int32_t>(CvTargetKind::Instrument)) o.instrument = t.instrument.get();
    else if (kind == static_cast<int32_t>(CvTargetKind::MidiFx)) {
        if (dev >= 0 && dev < static_cast<int32_t>(t.midiEffects.size())) o.midi = t.midiEffects[dev].get();
    } else if (dev >= 0 && dev < static_cast<int32_t>(t.devices.size()))
        o.device = t.devices[dev].get();
    return o;
}

// True if (kind, dev, param) names a live target on track t.
static bool targetValid(Track& t, int32_t kind, int32_t dev, int32_t param, uint64_t uid = 0, int32_t slot = -1, uint64_t outer = 0) {
    const ParamOwner o = targetOwner(t, kind, dev, uid, slot, outer);
    if (param < 0) return false;
    if (kind == static_cast<int32_t>(CvTargetKind::Instrument))
        return o.instrument && param < o.instrument->pluginParamCount();
    if (kind == static_cast<int32_t>(CvTargetKind::MidiFx)) return o.midi && param < o.midi->paramCount();
    return o.device && param < o.device->paramCount() && !o.device->isLatencyConfigurationParam(param);
}
// A link being made (a project open) onto a hosted instrument whose plug-in hasn't loaded yet
// (specs/113): its params don't exist yet, so targetValid can't tell. The link is kept; the
// audio thread's targetValid skips it until the plug-in attaches, and a save keeps it. Message
// thread only (the load state is).
static bool targetValidOrPending(Track& t, int32_t kind, int32_t dev, int32_t param, uint64_t uid = 0, int32_t slot = -1, uint64_t outer = 0) {
    if (targetValid(t, kind, dev, param, uid, slot, outer)) return true;
    if (param < 0 || kind != static_cast<int32_t>(CvTargetKind::Instrument)) return false;
    const ParamOwner o = targetOwner(t, kind, dev, uid, slot, outer);
    return o.instrument && o.instrument->pluginLoadState() != 0;
}
// Current value + range of a target (instrument params are normalized 0..1). Call after targetValid.
static float targetGet(Track& t, int32_t kind, int32_t dev, int32_t param, float& mn, float& mx, uint64_t uid = 0,
    int32_t slot = -1, uint64_t outer = 0) {
    mn = 0.0f;
    mx = 1.0f;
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
static void targetSet(Track& t, int32_t kind, int32_t dev, int32_t param, float v, uint64_t uid = 0, int32_t slot = -1, uint64_t outer = 0) {
    const ParamOwner o = targetOwner(t, kind, dev, uid, slot, outer);
    if (kind == static_cast<int32_t>(CvTargetKind::Instrument)) {
        if (o.instrument) o.instrument->pluginParamSet(param, v);
    } else if (kind == static_cast<int32_t>(CvTargetKind::MidiFx)) {
        if (o.midi) o.midi->setParam(param, v);
    } else if (o.device)
        o.device->setLiveParam(param, v);
}

static bool sameCvTarget(const CvLink& a, const CvLink& b) {
    return a.targetKind == b.targetKind && a.targetTrack == b.targetTrack && a.targetChainUid == b.targetChainUid
        && a.targetOuterUid == b.targetOuterUid && a.targetSlot == b.targetSlot
        && ((a.targetKind == 1 && !a.targetChainUid) || a.targetOuterUid || a.targetDevice == b.targetDevice)
        && a.targetParam == b.targetParam;
}
static bool sameCvSource(const CvLink& a, const CvLink& b) {
    return a.sourceKind == b.sourceKind && (a.sourceKind == 0 ? a.sourceModId == b.sourceModId
        : a.sourceParam == b.sourceParam && a.sourceChainUid == b.sourceChainUid && a.sourceOuterUid == b.sourceOuterUid
            && a.sourceSlot == b.sourceSlot && (a.sourceOuterUid || a.sourceDevice == b.sourceDevice));
}

bool Engine::buildRoutingCv(int32_t owner, const NotaCvRoute& r, CvLink& result) const {
    auto source = findTrackAuthoring(owner), target = findTrackAuthoring(r.target_track < 0 ? owner : r.target_track);
    if (!source || !target || (r.source_kind != 0 && r.source_kind != 1) || r.target_kind < 0 || r.target_kind > 2
        || r.source_chain < -1 || r.target_chain < -1 || !std::isfinite(r.depth) || r.depth < -1 || r.depth > 1
        || r.mode < 0 || r.mode > 2) return false;
    auto path = [&](const Track& track, int host, int chain, uint64_t& uid, uint64_t& outer) {
        uid = outer = 0;
        if (chain < 0) return true;
        auto* rack = rackCoreAt(track.id(), host);
        uid = rack ? rack->chainBaseUid(chain) : 0;
        if (isNestedRack(host)) {
            auto* root = track.instrument ? track.instrument->asRack() : nullptr;
            outer = root ? root->chainBaseUid(kNestedRackBase - host) : 0;
            if (!outer) return false;
        }
        return uid != 0;
    };
    if (r.source_kind == 0) {
        if (modulatorKind(owner, r.source_mod) < 0) return false;
        result.sourceModId = r.source_mod;
    } else {
        if (!path(*source, r.source_device, r.source_chain, result.sourceChainUid, result.sourceOuterUid)) return false;
        const auto from = targetOwner(*source, 0, r.source_device, result.sourceChainUid, r.source_slot, result.sourceOuterUid);
        if (!from.device || r.source_param < 0 || r.source_param >= from.device->paramCount()
            || from.device->isLatencyConfigurationParam(r.source_param)) return false;
        result.sourceDevice = r.source_device; result.sourceParam = r.source_param;
        result.sourceSlot = result.sourceChainUid ? r.source_slot : -1;
    }
    result.sourceKind = r.source_kind;
    result.targetKind = r.target_kind; result.targetTrack = target->id() == owner ? -1 : target->id();
    result.targetDevice = r.target_kind == 1 && r.target_chain < 0 ? -1 : r.target_device;
    result.targetParam = r.target_param;
    if (!path(*target, result.targetDevice, r.target_chain, result.targetChainUid, result.targetOuterUid)) return false;
    result.targetSlot = result.targetChainUid ? r.target_slot : -1;
    if (result.sourceKind == 1 && result.targetKind == 0 && target->id() == owner
        && result.sourceOuterUid == result.targetOuterUid && result.sourceChainUid == result.targetChainUid
        && result.sourceSlot == result.targetSlot && (result.sourceOuterUid || result.sourceDevice == result.targetDevice)
        && result.sourceParam == result.targetParam) return false;
    if (!targetValid(*target, result.targetKind, result.targetDevice, result.targetParam,
        result.targetChainUid, result.targetSlot, result.targetOuterUid)) return false;
    float mn, mx;
    float base = targetGet(*target, result.targetKind, result.targetDevice, result.targetParam, mn, mx,
        result.targetChainUid, result.targetSlot, result.targetOuterUid);
    // A second source uses the target's established centre, not its current
    // modulated atomic value. Each owner stores self as -1, normalize for comparison.
    for (const auto& track : authoring_->allTracks()) for (const auto& existing : track->cvLinks) {
        auto normalized = existing;
        normalized.targetTrack = (existing.targetTrack < 0 ? track->id() : existing.targetTrack) == owner ? -1
            : (existing.targetTrack < 0 ? track->id() : existing.targetTrack);
        if (sameCvTarget(normalized, result)) { base = existing.base.load(std::memory_order_relaxed); break; }
    }
    result.base.store(base, std::memory_order_relaxed);
    result.depth.store(r.depth, std::memory_order_relaxed); result.mode.store(r.mode, std::memory_order_relaxed);
    return true;
}

int32_t Engine::setRoutingCv(int32_t owner, uint64_t linkId, const NotaCvRoute& route) {
    auto old = findTrackAuthoring(owner); if (!old) return -1;
    int index = -1;
    if (linkId) {
        for (size_t n = 0; n < old->cvLinks.size(); ++n) if (old->cvLinks[n].identity == linkId) { index = int(n); break; }
        if (index < 0) return -1;
    }
    CvLink next;
    if (!buildRoutingCv(owner, route, next)) return -1;
    for (size_t n = 0; n < old->cvLinks.size(); ++n) {
        const auto& existing = old->cvLinks[n];
        if (sameCvSource(existing, next) && sameCvTarget(existing, next)) {
            if (int(n) != index) return linkId ? -2 : int(n);
            if (existing.depth.load(std::memory_order_relaxed) == route.depth
                && existing.mode.load(std::memory_order_relaxed) == route.mode) return index;
        }
    }
    auto track = cloneTrack(*old);
    if (index >= 0) {
        const auto& before = old->cvLinks[index]; next.identity = before.identity;
        if (sameCvTarget(before, next)) next.base.store(before.base.load(std::memory_order_relaxed), std::memory_order_relaxed);
        else restoreLinkTarget(owner, before);
        track->cvLinks.write()[index] = next;
    } else { index = int(track->cvLinks.size()); track->cvLinks.write().push_back(next); }
    republishWithTrack(owner, std::move(track)); return index;
}

void Engine::restoreRemovedCvTargets(const Graph& next) {
    auto trackIn = [&](int32_t id) -> Track* {
        for (const auto& t : next.tracks) if (t->id() == id) return t.get();
        return id == kMasterTrackId ? next.masterTrack.get() : nullptr;
    };
    for (const auto& owner : authoring_->allTracks()) for (const auto& link : owner->cvLinks) {
        const auto* newOwner = trackIn(owner->id());
        const CvLink* retained = nullptr;
        if (newOwner) for (const auto& candidate : newOwner->cvLinks)
            if (candidate.identity == link.identity) { retained = &candidate; break; }
        if (retained && retained->targetKind == link.targetKind && retained->targetParam == link.targetParam) {
            auto currentTrack = findTrackAuthoring(link.targetTrack < 0 ? owner->id() : link.targetTrack);
            auto* restoredTrack = trackIn(retained->targetTrack < 0 ? owner->id() : retained->targetTrack);
            if (currentTrack && restoredTrack) {
                auto before = targetOwner(*currentTrack, link.targetKind, link.targetDevice, link.targetChainUid, link.targetSlot, link.targetOuterUid);
                auto after = targetOwner(*restoredTrack, retained->targetKind, retained->targetDevice,
                    retained->targetChainUid, retained->targetSlot, retained->targetOuterUid);
                if ((before.device && before.device == after.device) || (before.midi && before.midi == after.midi)
                    || (before.instrument && before.instrument == after.instrument)) continue;
            }
        }
        restoreLinkTarget(owner->id(), link);
    }
}

uint64_t Engine::routingCvId(int32_t owner, int32_t index) const {
    auto track = findTrackAuthoring(owner);
    return track && index >= 0 && index < int(track->cvLinks.size()) ? track->cvLinks[index].identity : 0;
}

bool Engine::removeRoutingCv(int32_t owner, uint64_t linkId) {
    auto track = findTrackAuthoring(owner);
    if (!track || !linkId) return false;
    for (size_t n = 0; n < track->cvLinks.size(); ++n) if (track->cvLinks[n].identity == linkId)
        return removeCvLink(owner, int(n));
    return false;
}

// Generalized link creation. Source: modulator or param. Target: device / instrument / MIDI-FX.
int32_t Engine::addCvLinkFull(int32_t trackId, int32_t sourceKind, int32_t modId, int32_t srcDev, int32_t srcParam,
    int32_t targetKind, int32_t targetTrack, int32_t targetDevice, int32_t targetParam) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return -1;
    if (sourceKind == static_cast<int32_t>(CvSourceKind::Param)) {
        if (srcDev < 0 || srcDev >= static_cast<int32_t>(old->devices.size())) return -1;
        if (const auto* source = old->devices[srcDev].get(); source && source->isLatencyConfigurationParam(srcParam)) return -1;
    } else if (modulatorKind(trackId, modId) < 0)
        return -1;
    const int32_t tgt = targetTrack < 0 ? trackId : targetTrack;
    auto tgtTrack = findTrackAuthoring(tgt);
    if (!tgtTrack || !targetValidOrPending(*tgtTrack, targetKind, targetDevice, targetParam)) return -1;
    const int32_t storedTarget = tgt == trackId ? -1 : tgt;
    for (auto& l : old->cvLinks)
        if (l.sourceChainUid == 0 && l.targetChainUid == 0 && l.sourceKind == sourceKind && l.sourceModId == modId && l.sourceDevice == srcDev &&
            l.sourceParam == srcParam && l.targetKind == targetKind && l.targetTrack == storedTarget &&
            l.targetDevice == targetDevice && l.targetParam == targetParam)
            return -1;
    auto nt = cloneTrack(*old);
    CvLink l;
    l.sourceKind = sourceKind;
    l.sourceModId = modId;
    l.sourceDevice = srcDev;
    l.sourceParam = srcParam;
    l.targetKind = targetKind;
    l.targetTrack = storedTarget;
    l.targetDevice = targetDevice;
    l.targetParam = targetParam;
    float mn, mx;
    l.base.store(targetGet(*tgtTrack, targetKind, targetDevice, targetParam, mn, mx), std::memory_order_relaxed);
    auto& links = nt->cvLinks.write();
    links.push_back(l);
    const int32_t idx = static_cast<int32_t>(links.size()) - 1;
    republishWithTrack(trackId, nt);
    return idx;
}

// A link reaching into a rack (specs/044), for project load: as addCvLinkFull with the source
// and / or target given as (device, chain index, slot); chain index -1 = track level.
int32_t Engine::addNestedCvLink(int32_t trackId, int32_t sourceKind, int32_t modId, int32_t srcDev, int32_t srcChain,
    int32_t srcSlot, int32_t srcParam, int32_t targetKind, int32_t targetTrack, int32_t targetDevice, int32_t tgtChain,
    int32_t tgtSlot, int32_t targetParam) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return -1;
    const int32_t tgt = targetTrack < 0 ? trackId : targetTrack;
    auto tgtTrack = findTrackAuthoring(tgt);
    if (!tgtTrack) return -1;
    const auto* sr = srcChain >= 0 ? rackCoreAt(trackId, srcDev) : nullptr;
    const auto* tr = tgtChain >= 0 ? rackCoreAt(tgt, targetDevice) : nullptr;
    const uint64_t su = sr ? sr->chainBaseUid(srcChain) : 0;
    const uint64_t tu = tr ? tr->chainBaseUid(tgtChain) : 0;
    const auto* sourceRoot = old->instrument ? old->instrument->asRack() : nullptr;
    const auto* targetRoot = tgtTrack->instrument ? tgtTrack->instrument->asRack() : nullptr;
    const uint64_t so = isNestedRack(srcDev) && srcChain >= 0 && sourceRoot ? sourceRoot->chainBaseUid(kNestedRackBase - srcDev) : 0;
    const uint64_t to = isNestedRack(targetDevice) && tgtChain >= 0 && targetRoot ? targetRoot->chainBaseUid(kNestedRackBase - targetDevice) : 0;
    if ((srcChain >= 0 && !su) || (tgtChain >= 0 && !tu)) return -1;
    if (sourceKind == static_cast<int32_t>(CvSourceKind::Param) && !su
        && (srcDev < 0 || srcDev >= static_cast<int32_t>(old->devices.size())))
        return -1;
    if (sourceKind == static_cast<int32_t>(CvSourceKind::Param)) {
        const auto source = targetOwner(*old, 0, srcDev, su, srcSlot, so);
        if (source.device && source.device->isLatencyConfigurationParam(srcParam)) return -1;
    }
    if (!targetValidOrPending(*tgtTrack, targetKind, targetDevice, targetParam, tu, tgtSlot, to)) return -1;
    auto nt = cloneTrack(*old);
    CvLink l;
    l.sourceKind = sourceKind;
    l.sourceModId = modId;
    l.sourceDevice = srcDev;
    l.sourceParam = srcParam;
    l.sourceOuterUid = so; l.targetOuterUid = to;
    l.sourceChainUid = su;
    l.sourceSlot = su ? srcSlot : -1;
    l.targetKind = targetKind;
    l.targetTrack = tgt == trackId ? -1 : tgt;
    l.targetDevice = targetDevice;
    l.targetParam = targetParam;
    l.targetChainUid = tu;
    l.targetSlot = tu ? tgtSlot : -1;
    float mn, mx;
    l.base.store(targetGet(*tgtTrack, targetKind, targetDevice, targetParam, mn, mx, tu, tgtSlot, to), std::memory_order_relaxed);
    auto& links = nt->cvLinks.write();
    links.push_back(l);
    const int32_t idx = static_cast<int32_t>(links.size()) - 1;
    republishWithTrack(trackId, nt);
    return idx;
}

bool Engine::cvLinkPath(int32_t trackId, int32_t index, int32_t* srcChain, int32_t* srcSlot, int32_t* tgtChain,
    int32_t* tgtSlot) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || index < 0 || index >= static_cast<int32_t>(t->cvLinks.size())) return false;
    const CvLink& l = t->cvLinks[index];
    const int32_t tgt = l.targetTrack < 0 ? trackId : l.targetTrack;
    const auto target = findTrackAuthoring(tgt);
    const auto* sr = cvRack(*t, l.sourceDevice, l.sourceOuterUid);
    const auto* tr = target ? cvRack(*target, l.targetDevice, l.targetOuterUid) : nullptr;
    if (srcChain) *srcChain = l.sourceChainUid ? (sr ? sr->chainIndexOfUid(l.sourceChainUid) : -2) : -1;
    if (srcSlot) *srcSlot = l.sourceChainUid ? l.sourceSlot : -1;
    if (tgtChain) *tgtChain = l.targetChainUid ? (tr ? tr->chainIndexOfUid(l.targetChainUid) : -2) : -1;
    if (tgtSlot) *tgtSlot = l.targetChainUid ? l.targetSlot : -1;
    return true;
}

int32_t Engine::addCvLink(int32_t trackId, int32_t modId, int32_t device, int32_t param) {
    return addCvLinkFull(trackId, 0, modId, -1, -1, 0, -1, device, param);
}
int32_t Engine::addCvLinkTo(int32_t trackId, int32_t modId, int32_t targetTrack, int32_t device, int32_t param) {
    return addCvLinkFull(trackId, 0, modId, -1, -1, 0, targetTrack, device, param);
}
int32_t Engine::addCvLinkToTarget(int32_t trackId, int32_t modId, int32_t targetKind, int32_t targetTrack,
    int32_t targetDevice, int32_t targetParam) {
    return addCvLinkFull(trackId, 0, modId, -1, -1, targetKind, targetTrack, targetDevice, targetParam);
}

int32_t Engine::addCvLinkFromParam(int32_t trackId, int32_t srcDevice, int32_t srcParam, int32_t targetTrack,
    int32_t targetDevice, int32_t targetParam) {
    return addCvLinkFull(trackId, 1, 0, srcDevice, srcParam, 0, targetTrack, targetDevice, targetParam);
}
int32_t Engine::addCvLinkFromParamToTarget(int32_t trackId, int32_t srcDevice, int32_t srcParam, int32_t targetKind,
    int32_t targetTrack, int32_t targetDevice, int32_t targetParam) {
    return addCvLinkFull(trackId, 1, 0, srcDevice, srcParam, targetKind, targetTrack, targetDevice, targetParam);
}

// Return a link's target param to its base (so it doesn't stick at the last modulated
// value once the link is gone). Targets are shared across the clone, so this is live.
void Engine::restoreLinkTarget(int32_t ownerTrack, const CvLink& l) {
    const int32_t tgt = l.targetTrack < 0 ? ownerTrack : l.targetTrack;
    if (auto tt = findTrackAuthoring(tgt))
        if (targetValid(*tt, l.targetKind, l.targetDevice, l.targetParam, l.targetChainUid, l.targetSlot, l.targetOuterUid))
            targetSet(*tt, l.targetKind, l.targetDevice, l.targetParam, l.base.load(std::memory_order_relaxed),
                l.targetChainUid, l.targetSlot, l.targetOuterUid);
}

bool Engine::removeCvLink(int32_t trackId, int32_t index) {
    auto old = findTrackAuthoring(trackId);
    if (!old || index < 0 || index >= static_cast<int32_t>(old->cvLinks.size())) return false;
    restoreLinkTarget(trackId, old->cvLinks[index]);
    auto nt = cloneTrack(*old);
    auto& links = nt->cvLinks.write();
    links.erase(links.begin() + index);
    republishWithTrack(trackId, nt);
    return true;
}

int32_t Engine::cvLinkCount(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    return t ? static_cast<int32_t>(t->cvLinks.size()) : 0;
}

static const CvLink* linkAt(const std::shared_ptr<Track>& t, int32_t index) {
    if (!t || index < 0 || index >= static_cast<int32_t>(t->cvLinks.size())) return nullptr;
    return &t->cvLinks[index];
}

int32_t Engine::cvLinkSource(int32_t trackId, int32_t index) const {
    auto* l = linkAt(findTrackAuthoring(trackId), index);
    return l ? l->sourceModId : -1;
}
int32_t Engine::cvLinkSourceKind(int32_t trackId, int32_t index) const {
    auto* l = linkAt(findTrackAuthoring(trackId), index);
    return l ? l->sourceKind : 0;
}
int32_t Engine::cvLinkSourceDevice(int32_t trackId, int32_t index) const {
    auto* l = linkAt(findTrackAuthoring(trackId), index);
    auto t = findTrackAuthoring(trackId);
    return l && t ? cvHost(*t, l->sourceDevice, l->sourceOuterUid) : -1;
}
int32_t Engine::cvLinkSourceParam(int32_t trackId, int32_t index) const {
    auto* l = linkAt(findTrackAuthoring(trackId), index);
    return l ? l->sourceParam : -1;
}
int32_t Engine::cvLinkTargetKind(int32_t trackId, int32_t index) const {
    auto* l = linkAt(findTrackAuthoring(trackId), index);
    return l ? l->targetKind : 0;
}
int32_t Engine::cvLinkTargetTrack(int32_t trackId, int32_t index) const {
    auto* l = linkAt(findTrackAuthoring(trackId), index);
    return l ? l->targetTrack : -1;
}
int32_t Engine::cvLinkDevice(int32_t trackId, int32_t index) const {
    auto* l = linkAt(findTrackAuthoring(trackId), index);
    auto t = l ? findTrackAuthoring(l->targetTrack < 0 ? trackId : l->targetTrack) : nullptr;
    return l && t ? cvHost(*t, l->targetDevice, l->targetOuterUid) : -1;
}
int32_t Engine::cvLinkParam(int32_t trackId, int32_t index) const {
    auto* l = linkAt(findTrackAuthoring(trackId), index);
    return l ? l->targetParam : -1;
}
float Engine::cvLinkDepth(int32_t trackId, int32_t index) const {
    auto* l = linkAt(findTrackAuthoring(trackId), index);
    return l ? l->depth.load(std::memory_order_relaxed) : 0.0f;
}
int32_t Engine::cvLinkMode(int32_t trackId, int32_t index) const {
    auto* l = linkAt(findTrackAuthoring(trackId), index);
    return l ? l->mode.load(std::memory_order_relaxed) : 0;
}
void Engine::setCvLinkDepth(int32_t trackId, int32_t index, float depth) {
    auto t = findTrackAuthoring(trackId);
    if (!t || index < 0 || index >= static_cast<int32_t>(t->cvLinks.size())) return;
    t->cvLinks[index].depth.store(std::clamp(depth, -1.0f, 1.0f), std::memory_order_relaxed);
}
void Engine::setCvLinkMode(int32_t trackId, int32_t index, int32_t mode) {
    auto t = findTrackAuthoring(trackId);
    if (!t || index < 0 || index >= static_cast<int32_t>(t->cvLinks.size())) return;
    t->cvLinks[index].mode.store(mode, std::memory_order_relaxed);
}
float Engine::cvLinkBase(int32_t trackId, int32_t index) const {
    auto* l = linkAt(findTrackAuthoring(trackId), index);
    return l ? l->base.load(std::memory_order_relaxed) : 0.0f;
}
void Engine::setCvLinkBase(int32_t trackId, int32_t index, float base) {
    auto t = findTrackAuthoring(trackId);
    if (!t || index < 0 || index >= static_cast<int32_t>(t->cvLinks.size())) return;
    t->cvLinks[index].base.store(base, std::memory_order_relaxed);
}

bool Engine::deviceParamModulated(int32_t trackId, int32_t device, int32_t param) const {
    return paramModulated(0, trackId, device, param);
}
bool Engine::paramModulated(int32_t targetKind, int32_t trackId, int32_t device, int32_t param) const {
    if (!authoring_) return false;
    // Modulated if any track's link targets (kind, trackId, device, param) — including
    // cross-track links owned by another track.
    for (auto& op : authoring_->allTracks()) {
        const int32_t owner = op->id();
        for (auto& l : op->cvLinks) {
            const int32_t tgt = l.targetTrack < 0 ? owner : l.targetTrack;
            if (tgt == trackId && l.targetChainUid == 0 && l.targetKind == targetKind && l.targetDevice == device && l.targetParam == param)
                return true;
        }
    }
    return false;
}

// A UI edit of a modulated target sets the link's base (the atomic is driven by the
// modulation each block). Called from the param setters; returns nothing.
void Engine::routeCvBaseEdit(int32_t targetKind, int32_t trackId, int32_t device, int32_t param, float value) {
    if (!authoring_) return;
    for (auto& op : authoring_->allTracks()) {
        const int32_t owner = op->id();
        for (auto& l : op->cvLinks) {
            const int32_t tgt = l.targetTrack < 0 ? owner : l.targetTrack;
            if (tgt == trackId && l.targetChainUid == 0 && l.targetKind == targetKind && l.targetDevice == device && l.targetParam == param)
                l.base.store(value, std::memory_order_relaxed);
        }
    }
}

void Engine::routeNestedCvBaseEdit(int32_t trackId, int32_t rack, int32_t chain, int32_t slot, int32_t param, float value) {
    if (!authoring_) return;
    const auto* r = rackCoreAt(trackId, rack);
    const uint64_t uid = r ? r->chainBaseUid(chain) : 0;
    if (!uid) return;
    for (auto& op : authoring_->allTracks()) {
        const int32_t owner = op->id();
        for (auto& l : op->cvLinks) {
            const int32_t tgt = l.targetTrack < 0 ? owner : l.targetTrack;
            if (tgt == trackId && l.targetChainUid == uid && cvHost(*findTrackAuthoring(tgt), l.targetDevice, l.targetOuterUid) == rack && l.targetSlot == slot
                && l.targetParam == param)
                l.base.store(value, std::memory_order_relaxed);
        }
    }
}

bool Engine::cvBaseValue(int32_t targetKind, int32_t trackId, int32_t device, int32_t param, float& out) const {
    if (!authoring_) return false;
    for (auto& op : authoring_->allTracks()) {
        const int32_t owner = op->id();
        for (auto& l : op->cvLinks) {
            const int32_t tgt = l.targetTrack < 0 ? owner : l.targetTrack;
            if (tgt == trackId && l.targetChainUid == 0 && l.targetKind == targetKind && l.targetDevice == device && l.targetParam == param) {
                out = l.base.load(std::memory_order_relaxed);
                return true;
            }
        }
    }
    return false;
}

// ---- device edit → CV-link index fix-up (message thread) -------------------

// New index of `idx` after the device at `from` is moved to `to` (vector erase+insert).
static int32_t remappedMoveIndex(int32_t idx, int32_t from, int32_t to) {
    if (idx == from) return to;
    if (from < to) {
        if (idx > from && idx <= to) return idx - 1;
    } else {
        if (idx >= to && idx < from) return idx + 1;
    }
    return idx;
}

void Engine::remapCvLinksAfterDeviceChange(int32_t track, int32_t removedIndex, int32_t from, int32_t to, bool midi) {
    if (!authoring_) return;
    const auto chainKind = static_cast<int32_t>(midi ? CvTargetKind::MidiFx : CvTargetKind::Device);
    bool anyChange = false;
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& ot : authoring_->allTracks()) {
        const bool ownerIsEdited = ot->id() == track;
        bool needs = false;
        for (auto& l : ot->cvLinks) {
            const int32_t tgt = l.targetTrack < 0 ? ot->id() : l.targetTrack;
            const bool paramSrcHere = !midi && ownerIsEdited && l.sourceKind == static_cast<int32_t>(CvSourceKind::Param);
            if (tgt == track || paramSrcHere) {
                needs = true;
                break;
            }
        }
        if (!needs) {
            if (ot->id() == kMasterTrackId) g->masterTrack = ot; else g->tracks.push_back(ot);
            continue;
        }
        auto nt = cloneTrack(*ot);
        std::vector<CvLink> kept;
        kept.reserve(nt->cvLinks.size());
        for (CvLink l : nt->cvLinks) {
            bool drop = false;
            // Target index fix-up (links into the edited chain of the edited track).
            const int32_t tgt = l.targetTrack < 0 ? nt->id() : l.targetTrack;
            // A target inside a rack (specs/044) follows the rack: targetDevice is its address.
            const bool nestedTgt = l.targetChainUid != 0;
            const bool tgtOnChain = nestedTgt ? (midi ? isMidiHost(l.targetDevice) : l.targetDevice >= 0)
                                              : l.targetKind == chainKind;
            if (!l.targetOuterUid && tgt == track && tgtOnChain) {
                int32_t idx = nestedTgt && midi ? midiHostIndex(l.targetDevice) : l.targetDevice;
                if (removedIndex >= 0) {
                    if (idx == removedIndex) drop = true;
                    else if (idx > removedIndex)
                        idx -= 1;
                } else
                    idx = remappedMoveIndex(idx, from, to);
                l.targetDevice = nestedTgt && midi ? midiHost(idx) : idx;
            }
            // Source index fix-up (param source lives on the owner = edited track; a nested source
            // inside the Instrument Rack has no chain index to follow).
            if (!l.sourceOuterUid && !drop && !midi && ownerIsEdited && l.sourceKind == static_cast<int32_t>(CvSourceKind::Param)
                && (l.sourceChainUid == 0 || l.sourceDevice >= 0)) {
                if (removedIndex >= 0) {
                    if (l.sourceDevice == removedIndex) drop = true;
                    else if (l.sourceDevice > removedIndex)
                        l.sourceDevice -= 1;
                } else
                    l.sourceDevice = remappedMoveIndex(l.sourceDevice, from, to);
            }
            if (!drop) kept.push_back(l);
        }
        nt->cvLinks.replace(std::move(kept));
        anyChange = true;
        if (nt->id() == kMasterTrackId) g->masterTrack = nt; else g->tracks.push_back(nt);
    }
    if (anyChange) publishRaw(std::move(g)); // no extra undo step: part of the device edit
}

// ---- block-rate apply / restore (audio thread, called from mixGraph) -------

namespace {

bool readCompiledSourceParam(const RenderRoutingPlan::CompiledCvLinkEntry& e, float& outMv) {
    const auto& src = e.sourceParam;
    Device* sdev = src.device;
    float mn = src.minVal;
    float span = src.spanVal;
    if (src.nested) {
        if (!src.rack || src.rack->liveGeneration() != src.expectedRackGen) {
            if (!e.ownerTrack || src.paramIndex < 0) return false;
            sdev = resolveNested(*e.ownerTrack, src.host, src.chainUid, src.slot).device;
            if (!sdev || src.paramIndex >= sdev->paramCount()) return false;
            mn = sdev->paramMin(src.paramIndex);
            span = sdev->paramMax(src.paramIndex) - mn;
        }
    }
    if (!sdev || src.paramIndex < 0 || src.paramIndex >= sdev->paramCount()) return false;
    outMv = span > 1e-9f ? (sdev->getParam(src.paramIndex) - mn) / span : 0.0f;
    return true;
}

float combineCvValue(const CvLink& link, float base, float mv, float mn, float span) {
    const float ld = link.depth.load(std::memory_order_relaxed);
    float v;
    switch (link.mode.load(std::memory_order_relaxed)) {
    case 1: v = base * (1.0f + ld * mv); break;
    case 2: {
        const float target = mn + (mv * 0.5f + 0.5f) * span;
        v = base + ld * (target - base);
        break;
    }
    default: v = base + ld * mv * span; break;
    }
    return std::clamp(v, mn, mn + span);
}

} // namespace

void Engine::replayMasterCv(const RenderRoutingPlan& plan, const float* values) {
    for (size_t i : plan.masterCvLinks()) {
        const auto& entry = plan.cvLinks()[i];
        const float value = values[entry.masterWrite];
        if (!std::isfinite(value)) continue;
        const auto& link = entry.ownerTrack->cvLinks[static_cast<size_t>(entry.linkIndex)];
        targetSet(*entry.targetTrack, entry.targetKind, entry.targetDevice, entry.targetParam, value,
            entry.targetChainUid, entry.targetSlot, link.targetOuterUid);
    }
}

void Engine::applyModulation(Graph* g, double beat, double timeSec) {
    if (const RenderRoutingPlan* plan = g ? g->routingPlan.get() : nullptr) {
        for (const auto& e : plan->cvLinks()) {
            if (!e.ownerTrack || !e.targetTrack ||
                e.linkIndex < 0 || static_cast<size_t>(e.linkIndex) >= e.ownerTrack->cvLinks.size())
                continue;
            const CvLink& link = e.ownerTrack->cvLinks[static_cast<size_t>(e.linkIndex)];
            float mv = 0.0f;
            if (e.sourceIsParam) {
                if (link.sourceOuterUid) {
                    auto* device = cvNested(*e.ownerTrack, link.sourceDevice, link.sourceChainUid, link.sourceSlot, link.sourceOuterUid).device;
                    if (!device || link.sourceParam < 0 || link.sourceParam >= device->paramCount()) continue;
                    const float min = device->paramMin(link.sourceParam), span = device->paramMax(link.sourceParam) - min;
                    mv = span > 1e-9f ? (device->getParam(link.sourceParam) - min) / span : 0;
                } else if (!readCompiledSourceParam(e, mv)) continue;
            } else {
                if (!e.sourceMod) continue;
                mv = e.sourceMod->eval(beat, timeSec);
            }

            const float base = link.base.load(std::memory_order_relaxed);
            const auto& dst = e.destParam;
            using Kind = RenderRoutingPlan::CompiledParamEndpoint::Kind;
            const bool nestedFresh = !link.targetOuterUid && (!dst.nested || (dst.rack && dst.rack->liveGeneration() == dst.expectedRackGen));
            if (nestedFresh) {
                if (dst.kind == Kind::Invalid) continue;
                const float clamped = combineCvValue(link, base, mv, dst.minVal, dst.spanVal);
                switch (dst.kind) {
                case Kind::InstrumentPlugin:
                case Kind::NestedRackInstrumentPlugin:
                    if (dst.instrument) dst.instrument->pluginParamSet(dst.paramIndex, clamped);
                    break;
                case Kind::MidiDeviceGeneric:
                case Kind::NestedRackMidiGeneric:
                    if (dst.midi) dst.midi->setParam(dst.paramIndex, clamped);
                    break;
                case Kind::DeviceGeneric:
                case Kind::NestedRackDeviceGeneric:
                    if (dst.device) {
                        dst.device->setLiveParam(dst.paramIndex, clamped);
                        if (masterCvCapture_ && e.masterWrite >= 0) masterCvCapture_[e.masterWrite] = clamped;
                    }
                    break;
                default: break;
                }
                continue;
            }

            if (!targetValid(*e.targetTrack, e.targetKind, e.targetDevice, e.targetParam, e.targetChainUid, e.targetSlot, link.targetOuterUid))
                continue;
            float mn, mx;
            targetGet(*e.targetTrack, e.targetKind, e.targetDevice, e.targetParam, mn, mx, e.targetChainUid, e.targetSlot, link.targetOuterUid);
            const float clamped = combineCvValue(link, base, mv, mn, mx - mn);
            targetSet(*e.targetTrack, e.targetKind, e.targetDevice, e.targetParam, clamped, e.targetChainUid, e.targetSlot, link.targetOuterUid);
            if (masterCvCapture_ && e.masterWrite >= 0) masterCvCapture_[e.masterWrite] = clamped;
        }
        return;
    }

    for (auto& tptr : g->allTracks()) {
        Track& t = *tptr;
        if (t.cvLinks.empty()) continue;
        for (auto& link : t.cvLinks) {
            // Source value `mv`: modulator output, or a source param's normalized value.
            float mv;
            if (link.sourceKind == static_cast<int32_t>(CvSourceKind::Param)) {
                const int32_t sd = link.sourceDevice, sp = link.sourceParam;
                Device* sdev = link.sourceChainUid != 0 ? cvNested(t, sd, link.sourceChainUid, link.sourceSlot, link.sourceOuterUid).device
                             : sd >= 0 && sd < static_cast<int32_t>(t.devices.size()) ? t.devices[sd].get()
                                                                                       : nullptr;
                if (!sdev || sp < 0 || sp >= sdev->paramCount()) continue;
                const float smn = sdev->paramMin(sp), smx = sdev->paramMax(sp), sspan = smx - smn;
                mv = sspan > 1e-9f ? (sdev->getParam(sp) - smn) / sspan : 0.0f; // 0..1
            } else {
                const Modulator* src = nullptr;
                for (auto& m : t.modulators)
                    if (m.id == link.sourceModId) {
                        src = &m;
                        break;
                    }
                if (!src) continue;
                mv = src->eval(beat, timeSec); // [-1,1] * depth
            }
            // Target track: this track for a self-link, else find it in the graph.
            Track* tgt = &t;
            if (link.targetTrack >= 0) {
                tgt = nullptr;
                for (auto& op : g->allTracks())
                    if (op->id() == link.targetTrack) {
                        tgt = op.get();
                        break;
                    }
                if (!tgt) continue;
            }
            const int32_t tk = link.targetKind, di = link.targetDevice, pi = link.targetParam;
            const uint64_t tu = link.targetChainUid;
            const int32_t ts = link.targetSlot;
            if (!targetValid(*tgt, tk, di, pi, tu, ts, link.targetOuterUid)) continue;

            // Swing around the stored base (the target atomic holds the live modulated
            // value continuously — no per-block restore — so the UI shows it smoothly).
            const float base = link.base.load(std::memory_order_relaxed);
            float mn, mx;
            targetGet(*tgt, tk, di, pi, mn, mx, tu, ts, link.targetOuterUid);
            const float span = mx - mn;
            const float ld = link.depth.load(std::memory_order_relaxed);
            float v;
            switch (link.mode.load(std::memory_order_relaxed)) {
            case 1: v = base * (1.0f + ld * mv); break; // Multiply
            case 2: {
                const float target = mn + (mv * 0.5f + 0.5f) * span; // Override
                v = base + ld * (target - base);
                break;
            }
            default: v = base + ld * mv * span; break; // Add
            }
            targetSet(*tgt, tk, di, pi, std::clamp(v, mn, mx), tu, ts, link.targetOuterUid);
        }
    }
}

void Engine::updateModulators(Graph* g, double beat, double timeSec, double dt) {
    auto updateTrack = [&](Track& t) {
        // Stateful sources first (env / MIDI / ADSR smooth into envValue).
        for (auto& m : t.modulators) {
            if (m.kind == ModulatorKind::EnvFollower) {
                m.updateEnv(0.5f * (t.meterRmsL() + t.meterRmsR()), dt); // own post-fader level (last block)
            } else if (m.kind == ModulatorKind::MidiToCv) {
                const int32_t sel = m.waveform.load(std::memory_order_relaxed); // 0 vel, 1 gate, 2 note
                const float target = sel == 1   ? (t.midiGate() ? 1.0f : 0.0f)
                                     : sel == 2 ? t.midiNoteNorm()
                                                : t.midiVelocity();
                m.updateEnv(target, dt);
            } else if (m.kind == ModulatorKind::Adsr) {
                m.updateAdsr(t.midiGate(), dt); // gated by held MIDI notes
            }
        }
        // Math / Scope read other modulators' current outputs (forward refs one block late).
        for (auto& m : t.modulators) {
            if (m.kind == ModulatorKind::Math) {
                const float a = modOutput(t, m.inputA.load(std::memory_order_relaxed), beat, timeSec);
                const float b = modOutput(t, m.inputB.load(std::memory_order_relaxed), beat, timeSec);
                m.outValue.store(m.mathEval(a, b), std::memory_order_relaxed);
            } else if (m.kind == ModulatorKind::Scope) {
                const float v = modOutput(t, m.inputA.load(std::memory_order_relaxed), beat, timeSec);
                m.outValue.store(v, std::memory_order_relaxed); // pass-through
                m.pushScope(v, static_cast<float>(dt));
            }
        }
    };
    if (const RenderRoutingPlan* plan = g ? g->routingPlan.get() : nullptr) {
        for (int32_t idx : plan->modulatorTrackIndices())
            if (idx >= 0 && static_cast<size_t>(idx) < g->tracks.size() && g->tracks[static_cast<size_t>(idx)])
                updateTrack(*g->tracks[static_cast<size_t>(idx)]);
        if (g->masterTrack && !g->masterTrack->modulators.empty()) updateTrack(*g->masterTrack);
        return;
    }
    for (auto& tptr : g->allTracks()) updateTrack(*tptr);
}

int32_t Engine::modulatorScope(int32_t trackId, int32_t modId, float* values, float* dts, int32_t cap) const {
    auto t = findTrackAuthoring(trackId);
    if (!t) return 0;
    for (auto& m : t->modulators)
        if (m.id == modId) return m.readScope(values, dts, cap);
    return 0;
}

// A modulator's current output value by id (0 if not found), for Math inputs.
float Engine::modOutput(Track& t, int32_t modId, double beat, double timeSec) {
    if (modId < 0) return 0.0f;
    for (auto& m : t.modulators)
        if (m.id == modId) return m.eval(beat, timeSec);
    return 0.0f;
}

// ---- self-test -------------------------------------------------------------

bool Engine::modulationSelfTest() {
    auto tid = addInstrumentTrack();
    const int32_t dev = addTrackBuiltinDevice(tid, 3); // Delay (has params)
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

    // Two different beats produce two different modulated values; the stored base is
    // untouched by apply (the atomic holds the live modulated value, no restore).
    Device* d = deviceAt(tid, dev);
    const float base = cvLinkBase(tid, link);
    applyModulation(authoring_.get(), 0.10, 0.10); // saw near trough
    const float v0 = d->getParam(0);
    applyModulation(authoring_.get(), 0.90, 0.90); // saw near crest
    const float v1 = d->getParam(0);
    const bool moved = std::fabs(v1 - v0) > 1e-4f && std::fabs(cvLinkBase(tid, link) - base) < 1e-5f;

    // Cross-track: tid's LFO modulates a device param on a second track.
    auto tid2 = addInstrumentTrack();
    const int32_t dev2 = addTrackBuiltinDevice(tid2, 3);
    const int32_t xlink = addCvLinkTo(tid, mod, tid2, dev2, 0);
    const bool xTargetsOther =
        xlink >= 0 && cvLinkTargetTrack(tid, xlink) == tid2 && deviceParamModulated(tid2, dev2, 0);
    Device* d2 = deviceAt(tid2, dev2);
    const float base2 = cvLinkBase(tid, xlink);
    applyModulation(authoring_.get(), 0.10, 0.10); // saw near trough → moves down from base
    const bool xMoved = std::fabs(d2->getParam(0) - base2) > 1e-4f;
    // Removing the cross-track link restores the target param to its base.
    removeCvLink(tid, xlink);
    const bool restored = std::fabs(deviceAt(tid2, dev2)->getParam(0) - base2) < 1e-4f;
    addCvLinkTo(tid, mod, tid2, dev2, 0); // re-add for the remap checks below

    // Remap: reordering the target device follows the link; removing it drops the link.
    addTrackBuiltinDevice(tid2, 4); // Utility at index 1
    moveDevice(tid2, dev2, 1);      // move the modulated device 0 -> 1
    const bool followed = cvLinkTargetTrack(tid, xlink) == tid2 && cvLinkDevice(tid, xlink) == 1;
    removeDevice(tid2, 1);                      // remove the (now index-1) modulated device
    const bool dropped = cvLinkCount(tid) == 1; // cross-track link gone; self link remains

    // Envelope follower: kind 1, and driving it with a level raises its output.
    const int32_t env = addModulator(tid, 1);
    modulatorSet(tid, env, static_cast<int32_t>(ModField::Attack), 1.0f); // fast attack
    bool envOk = modulatorKind(tid, env) == 1;
    if (auto et = findTrackAuthoring(tid))
        if (auto* ep = modulatorPtr(*et, env))
            for (int i = 0; i < 100; ++i) ep->updateEnv(0.8f, 0.01); // ~1s of high level
    envOk = envOk && modulatorValue(tid, env) > 0.3f;

    // ADSR: gate on → rises to sustain; gate off → releases to 0.
    const int32_t adsr = addModulator(tid, 3);
    modulatorSet(tid, adsr, static_cast<int32_t>(ModField::Attack), 5.0f);
    modulatorSet(tid, adsr, static_cast<int32_t>(ModField::Decay), 5.0f);
    modulatorSet(tid, adsr, static_cast<int32_t>(ModField::Sustain), 0.5f);
    bool adsrOk = modulatorKind(tid, adsr) == 3;
    if (auto at = findTrackAuthoring(tid))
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
    modulatorSet(tid, mth, static_cast<int32_t>(ModField::InputA), (float)ma);
    modulatorSet(tid, mth, static_cast<int32_t>(ModField::InputB), (float)mb);
    updateModulators(authoring_.get(), 0.0, 0.0, 0.01);
    bool mathOk = std::fabs(modulatorValue(tid, mth) - 0.7f) < 1e-3f;
    // Scale with a gain above 1 (the Math gain runs 0..2, #92): 0.3 × 1.5 = 0.45.
    modulatorSet(tid, mth, static_cast<int32_t>(ModField::Waveform), 4); // op Scale
    modulatorSet(tid, mth, static_cast<int32_t>(ModField::Depth), 1.5f);
    updateModulators(authoring_.get(), 0.0, 0.0, 0.01);
    mathOk = mathOk && std::fabs(modulatorValue(tid, mth) - 0.45f) < 1e-3f;
    envOk = envOk && mathOk;

    // Removing the modulator must drop all its remaining links.
    removeModulator(tid, mod);
    const bool cleaned = cvLinkCount(tid) == 0;

    // Param → param source: dev's param 0 drives its own param 1 (no modulator).
    const int32_t psl = addCvLinkFromParam(tid, dev, 0, -1, dev, 1);
    const bool psOk = psl >= 0 && cvLinkSourceKind(tid, psl) == 1 && cvLinkSourceDevice(tid, psl) == dev &&
                      cvLinkSourceParam(tid, psl) == 0;

    removeTrack(tid);
    removeTrack(tid2);
    return moved && restored && cleaned && xTargetsOther && xMoved && followed && dropped && envOk && psOk;
}

} // namespace nota
