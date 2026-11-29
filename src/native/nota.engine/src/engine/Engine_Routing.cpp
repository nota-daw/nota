// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Authoring-side routing and addressed identity readback for the Global graph.

#include "Engine.h"
#include "devices/racks/RackCore.h"
#include <algorithm>
#include <cmath>
#include <unordered_set>

namespace nota {

SidechainSettings Engine::sidechainSettings(const Graph& g, const Device& d) const {
    if (g.sidechainOverrides) {
        const auto it = g.sidechainOverrides->devices.find(d.lineage());
        if (it != g.sidechainOverrides->devices.end()) return it->second;
    }
    return {d.sidechainSourceTrackId(), d.sidechainPart(), d.sidechainTapPre(), d.sidechainGainDb(), d.sidechainMix()};
}

SidechainSettings Engine::sidechainSettings(const Graph& g, const Instrument& i) const {
    if (g.sidechainOverrides) {
        const auto it = g.sidechainOverrides->instruments.find(i.uid());
        if (it != g.sidechainOverrides->instruments.end()) return it->second;
    }
    return {i.sidechainSourceTrackId(), i.sidechainPart()};
}

void Engine::copySidechainSettings(const Device& src, Device& dst) const {
    const auto key = sidechainSettings(*authoring_, src);
    dst.setSidechainSourceTrackId(key.source); dst.setSidechainPart(key.part);
    dst.setSidechainTapPre(key.pre); dst.setSidechainGainDb(key.gain); dst.setSidechainMix(key.mix);
    if (src.asRack() && dst.asRack()) copyRackSidechainSettings(*src.asRack(), *dst.asRack());
}

void Engine::copySidechainSettings(const Instrument& src, Instrument& dst) const {
    const auto key = sidechainSettings(*authoring_, src);
    dst.setSidechainSourceTrackId(key.source); dst.setSidechainPart(key.part);
    if (src.asRack() && dst.asRack()) copyRackSidechainSettings(*src.asRack(), *dst.asRack());
}

void Engine::copyRackSidechainSettings(const RackCore& src, const RackCore& dst) const {
    for (int c = 0, n = std::min(src.chainCount(), dst.chainCount()); c < n; ++c) {
        auto* si = src.chainInstrument(c); auto* di = dst.chainInstrument(c);
        if (si && di) copySidechainSettings(*si, *di);
        for (int d = 0, m = std::min(src.chainDeviceCount(c), dst.chainDeviceCount(c)); d < m; ++d) {
            auto* sd = src.chainDeviceAt(c, d); auto* dd = dst.chainDeviceAt(c, d);
            if (sd && dd) copySidechainSettings(*sd, *dd);
        }
    }
}

// Authoring only. A complete, bounded slot plan travels with its graph, so a
// reroute cannot change the table underneath an older block or its workers.
void Engine::prepareSidechainRouting(Graph& g) const {
    g.sidechainSlots = {};
    auto claim = [&](int32_t source, uint64_t part) {
        if (source < 0 || g.sidechainSlots.find(source, part) >= 0) return;
        bool exists = false;
        for (const auto& t : g.tracks) if (t->id() == source) {
            exists = !part || (t->instrument && t->instrument->partIndex(part) >= 0); break;
        }
        if (!exists || g.sidechainSlots.count == SidechainSlots::capacity) return;
        g.sidechainSlots.keys[g.sidechainSlots.count++] = {source, part};
    };
    auto device = [&](const Device& d) { const auto c = sidechainSettings(g, d); claim(c.source, c.part); };
    auto instrument = [&](const Instrument& i) { const auto c = sidechainSettings(g, i); claim(c.source, c.part); };
    auto children = [&](auto&& self, const RackCore& rack) -> void {
        rack.forEachChildDevice(device);
        rack.forEachChildInstrument([&](Instrument& i) { instrument(i); if (auto* nested = i.asRack()) self(self, *nested); });
    };
    for (const auto& t : g.tracks) {
        if (t->instrument) { instrument(*t->instrument); if (auto* rack = t->instrument->asRack()) children(children, *rack); }
        for (const auto& d : t->devices) if (d) { device(*d); if (auto* rack = d->asRack()) children(children, *rack); }
        if (t->type() == TrackType::Audio && t->monitor() && t->recordInputSource() > 0) claim(t->recordInputSource(), 0);
    }
    if (g.masterTrack) {
        auto masterDevice = [&](const Device& d) {
            if (!d.acceptsSidechain() && !d.wantsMidiKey()) return;
            const auto key = sidechainSettings(g, d);
            claim(key.source, key.part);
            const int32_t slot = g.sidechainSlots.find(key.source, key.part);
            if (slot < 0) return;
            const uint32_t bit = uint32_t{1} << slot;
            if (!d.wantsMidiKey() || d.canSwitchSidechainSignal())
                (key.pre ? g.sidechainSlots.masterPre : g.sidechainSlots.masterPost) |= bit;
            if (!key.part && (d.wantsMidiKey() || d.canSwitchSidechainSignal()))
                g.sidechainSlots.masterMidi |= bit;
        };
        for (const auto& d : g.masterTrack->devices) if (d) {
            masterDevice(*d);
            if (auto* rack = d->asRack()) rack->forEachChildDevice(masterDevice);
        }
    }

    for (const auto& t : g.tracks)
        if (t->type() == TrackType::Audio && t->armed() && !t->monitor() && t->recordInputSource() > 0) claim(t->recordInputSource(), 0);

    // Resolve configured audio-key feedback once on the authoring thread. A
    // consumer can produce several track/part slots, all rendered in one DSP
    // job, so each of its slots carries the same direct dependencies. MIDI keys
    // already exist after the prepass and are not audio scheduling dependencies.
    const int count = g.sidechainSlots.count;
    if (!count) return;
    std::array<uint32_t, SidechainSlots::capacity> dependencies{}, reach{};
    auto dependency = [&](int32_t consumer, const SidechainSettings& settings) {
        const int source = g.sidechainSlots.find(settings.source, settings.part);
        if (source < 0) return;
        for (int slot = 0; slot < count; ++slot)
            if (g.sidechainSlots.keys[slot].track == consumer) dependencies[slot] |= uint32_t{1} << source;
    };
    for (const auto& t : g.tracks) {
        auto depDevice = [&](const Device& d) { if (!d.wantsMidiKey()) dependency(t->id(), sidechainSettings(g, d)); };
        auto depInstrument = [&](const Instrument& i) { dependency(t->id(), sidechainSettings(g, i)); };
        auto depChildren = [&](auto&& self, const RackCore& rack) -> void {
            rack.forEachChildDevice(depDevice);
            rack.forEachChildInstrument([&](Instrument& i) { depInstrument(i); if (auto* nested = i.asRack()) self(self, *nested); });
        };
        if (t->instrument) { depInstrument(*t->instrument); if (auto* rack = t->instrument->asRack()) depChildren(depChildren, *rack); }
        for (const auto& d : t->devices) if (d) { depDevice(*d); if (auto* rack = d->asRack()) depChildren(depChildren, *rack); }
    }
    reach = dependencies;
    for (int via = 0; via < count; ++via)
        for (int slot = 0; slot < count; ++slot)
            if (reach[slot] & (uint32_t{1} << via)) reach[slot] |= reach[via];
    for (int slot = 0; slot < count; ++slot)
        for (int source = 0; source < count; ++source)
            if ((dependencies[slot] & (uint32_t{1} << source)) && (reach[source] & (uint32_t{1} << slot)))
                g.sidechainSlots.previousMasks[slot] |= uint32_t{1} << source;
}

int32_t Engine::setSidechainSettings(Device* d, Instrument* i, const SidechainSettings& settings, bool checkpoint) {
    if ((!d && !i) || !authoring_ || !std::isfinite(settings.gain) || !std::isfinite(settings.mix)
        || settings.mix < 0 || settings.mix > 1 || settings.pre < 0 || settings.pre > 1) return -1;
    auto desired = settings;
    if (desired.source < 0) { desired.source = -1; desired.part = 0; }
    else {
        auto source = findTrackAuthoring(desired.source);
        if (!source || desired.source == kMasterTrackId
            || (desired.part && (!source->instrument || source->instrument->partIndex(desired.part) < 0))) return -1;
    }
    if (i) { desired.pre = 0; desired.gain = 0; desired.mix = 1; }
    const auto before = d ? sidechainSettings(*authoring_, *d) : sidechainSettings(*authoring_, *i);
    if (before == desired) return 0;
    auto bindings = authoring_->sidechainOverrides ? std::make_shared<SidechainOverrides>(*authoring_->sidechainOverrides)
        : std::make_shared<SidechainOverrides>();
    if (d) bindings->devices[d->lineage()] = desired;
    else bindings->instruments[i->uid()] = desired;
    auto candidate = std::make_shared<Graph>(*authoring_);
    candidate->sidechainOverrides = std::move(bindings);
    prepareSidechainRouting(*candidate);
    // Keep every audible old listener, allowing a full pool to reuse the old
    // key's slot when this consumer was its last listener. Meter-only keys yield.
    bool fits = true;
    auto check = [&](int32_t source, uint64_t part) {
        if (source < 0 || candidate->sidechainSlots.find(source, part) >= 0) return;
        auto track = findTrackAuthoring(source);
        if (track && (!part || (track->instrument && track->instrument->partIndex(part) >= 0))) fits = false;
    };
    auto device = [&](const Device& c) { auto key = sidechainSettings(*candidate, c); check(key.source, key.part); };
    auto instrument = [&](const Instrument& c) { auto key = sidechainSettings(*candidate, c); check(key.source, key.part); };
    auto children = [&](auto&& self, const RackCore& rack) -> void {
        rack.forEachChildDevice(device);
        rack.forEachChildInstrument([&](Instrument& i) { instrument(i); if (auto* nested = i.asRack()) self(self, *nested); });
    };
    for (const auto& t : candidate->tracks) {
        if (t->instrument) { instrument(*t->instrument); if (auto* r = t->instrument->asRack()) children(children, *r); }
        for (const auto& c : t->devices) if (c) { device(*c); if (auto* r = c->asRack()) children(children, *r); }
        if (t->type() == TrackType::Audio && t->monitor()) check(t->recordInputSource(), 0);
    }
    if (candidate->masterTrack) {
        auto masterDevice = [&](const Device& d) { if (d.acceptsSidechain() || d.wantsMidiKey()) device(d); };
        for (const auto& c : candidate->masterTrack->devices) if (c) {
            masterDevice(*c);
            if (auto* rack = c->asRack()) rack->forEachChildDevice(masterDevice);
        }
    }
    if (!fits) return -2;
    if (checkpoint) publish(std::move(candidate)); else publishRaw(std::move(candidate));
    return 0;
}

bool Engine::sidechainConsumer(int32_t trackId, int32_t rackAddress, int32_t chain, int32_t kind, int32_t slot,
    Device*& device, Instrument*& instrument) const {
    device = nullptr; instrument = nullptr;
    if (kind != 0 && kind != 1) return false;
    if (chain == -1) {
        auto track = findTrackAuthoring(trackId); if (!track) return false;
        if (kind == 0 && slot == -1) instrument = track->instrument.get();
        if (kind == 1 && slot >= 0 && slot < int32_t(track->devices.size())) device = track->devices[slot].get();
    } else if (chain >= 0) {
        auto* rack = rackCoreAt(trackId, rackAddress); if (!rack) return false;
        if (kind == 0 && slot == -1) instrument = rack->chainInstrument(chain);
        if (kind == 1 && slot >= 0) device = rack->chainDeviceAt(chain, slot);
    }
    return device || instrument;
}

int32_t Engine::addressedSidechainKind(int32_t t, int32_t rack, int32_t chain, int32_t kind, int32_t slot) const {
    Device* d; Instrument* i;
    if (!sidechainConsumer(t, rack, chain, kind, slot, d, i)) return 0;
    if (t == kMasterTrackId && !d) return 0;
    if (d) return d->wantsMidiKey() ? 2 : d->acceptsSidechain() ? 1 : 0;
    return i && i->acceptsSidechain() ? 1 : 0;
}

void Engine::addressedKeyActivity(int32_t t, int32_t rack, int32_t chain, int32_t kind,
    int32_t slot, uint64_t identity, float& peak, uint64_t& midi) const {
    peak = 0;
    midi = 0;
    if (!identity || routingObjectId(t, rack, chain, kind, slot) != identity) return;
    Device* device; Instrument* instrument;
    if (!sidechainConsumer(t, rack, chain, kind, slot, device, instrument)) return;
    if (device && device->bypassed()) return;
    const auto& input = device ? device->keyActivity : instrument->keyActivity;
    // The MIDI serial is a pulse sequence, not a level. Retain it across graph
    // publications so a caller can establish a baseline for a newly drawn wire.
    midi = input.midiSerial();
    if (authoring_->routingRevision == completedKeyActivityRevision_.load(std::memory_order_acquire))
        peak = input.peak(completedKeyActivityBlock_.load(std::memory_order_relaxed));
}

void Engine::addressedOutputActivity(int32_t t, int32_t rack, int32_t chain, int32_t kind,
    int32_t slot, uint64_t identity, float& peak, uint64_t& midi) const {
    peak = 0;
    midi = 0;
    if (!identity || routingObjectId(t, rack, chain, kind, slot) != identity) return;
    const RoutingInputActivity* activity = nullptr;
    if (kind == 4 && chain == -1) {
        if (auto track = findTrackAuthoring(t)) activity = &track->liveHeld->routingInputActivity;
    } else if (kind == 2) {
        if (chain >= 0) {
            if (auto* d = rackChainMidiAt(t, rack, chain, slot)) activity = &d->outputActivity;
        } else if (auto track = findTrackAuthoring(t); track && slot >= 0 && static_cast<size_t>(slot) < track->midiEffects.size()) {
            if (const auto& d = track->midiEffects[slot]) activity = &d->outputActivity;
        }
    } else {
        Device* device; Instrument* instrument;
        if (sidechainConsumer(t, rack, chain, kind, slot, device, instrument))
            activity = device ? &device->outputActivity : &instrument->outputActivity;
    }
    if (!activity) return;
    midi = activity->midiSerial();
    if (authoring_->routingRevision == completedKeyActivityRevision_.load(std::memory_order_acquire))
        peak = activity->peak(completedKeyActivityBlock_.load(std::memory_order_relaxed));
}

bool Engine::addressedSidechain(int32_t t, int32_t rack, int32_t chain, int32_t kind, int32_t slot,
    SidechainSettings& settings) const {
    Device* d; Instrument* i;
    if (!sidechainConsumer(t, rack, chain, kind, slot, d, i)) return false;
    settings = d ? sidechainSettings(*authoring_, *d) : sidechainSettings(*authoring_, *i); return true;
}

int32_t Engine::setAddressedSidechain(int32_t t, int32_t rack, int32_t chain, int32_t kind, int32_t slot,
    int32_t source, int32_t part, int32_t pre, float gain, float mix) {
    Device* d; Instrument* i;
    if (!sidechainConsumer(t, rack, chain, kind, slot, d, i)
        || (t == kMasterTrackId && !d)
        || (d && !d->acceptsSidechain() && !d->wantsMidiKey()) || (i && !i->acceptsSidechain())
        || (d && d->wantsMidiKey() && part >= 0)) return -1;
    uint64_t id = 0;
    if (source >= 0 && !partIdAt(source, part, &id)) return -1;
    return setSidechainSettings(d, i, {source, id, pre, gain, mix}, true);
}

bool Engine::setTrackSendConnections(int32_t trackId, const std::vector<std::pair<int32_t, float>>& sends) {
    auto source = findTrackAuthoring(trackId);
    if (!source || trackId == kMasterTrackId || sends.size() > kMaxReturns) return false;
    std::vector<RoutingSendChange> changes;
    auto nt = cloneTrack(*source);
    for (size_t i = 0; i < sends.size(); ++i) {
        const auto [returnId, level] = sends[i];
        const auto target = findTrackAuthoring(returnId);
        if (!target || target->type() != TrackType::Return || target->returnIndex() < 0
            || target->returnIndex() >= kMaxReturns || !std::isfinite(level)) return false;
        for (size_t j = 0; j < i; ++j) if (sends[j].first == returnId) return false;
        const float before = source->send(target->returnIndex());
        if (before == level) continue;
        nt->setSend(target->returnIndex(), level);
        changes.push_back({trackId, returnId, before, level});
    }
    if (changes.empty()) return true;
    Graph candidate = *authoring_;
    for (auto& t : candidate.tracks) if (t->id() == trackId) t = nt;
    std::vector<size_t> order;
    if (!mainAudioOrder(candidate, order)) return false;
    pushUndo();
    auto* entry = &undoStack_.back();
    if (undoGroupDepth_ > 0) for (size_t i = undoGroupBase_; i < undoStack_.size(); ++i)
        if (undoStack_[i].graph) { entry = &undoStack_[i]; break; }
    mergeRoutingSends(entry->routingSends, changes);
    republishWithTrackRaw(trackId, nt);
    return true;
}

void Engine::mergeRoutingSends(std::vector<RoutingSendChange>& into, const std::vector<RoutingSendChange>& later) {
    for (const auto& change : later) {
        auto it = std::find_if(into.begin(), into.end(), [&](const auto& old) {
            return old.sourceId == change.sourceId && old.returnId == change.returnId;
        });
        if (it == into.end()) into.push_back(change);
        else it->after = change.after;
    }
    into.erase(std::remove_if(into.begin(), into.end(), [](const auto& c) { return c.before == c.after; }), into.end());
}

void Engine::restoreRoutingSends(Graph& graph, const std::vector<RoutingSendChange>& changes, bool after) const {
    std::vector<int32_t> cloned;
    for (const auto& change : changes) {
        int bus = -1;
        for (const auto& t : graph.tracks) if (t->id() == change.returnId && t->type() == TrackType::Return) bus = t->returnIndex();
        if (bus < 0 || bus >= kMaxReturns) continue;
        for (auto& t : graph.tracks) if (t->id() == change.sourceId) {
            if (std::find(cloned.begin(), cloned.end(), change.sourceId) == cloned.end()) {
                t = cloneTrack(*t); cloned.push_back(change.sourceId);
            }
            t->setSend(bus, after ? change.after : change.before);
            break;
        }
    }
}

void Engine::captureInverseRoutingSends(UndoEntry& inverse, const UndoEntry& entry, bool after) const {
    inverse.routingSends = entry.routingSends;
    for (auto& change : inverse.routingSends) {
        const auto source = findTrackAuthoring(change.sourceId), target = findTrackAuthoring(change.returnId);
        if (!source || !target || target->type() != TrackType::Return) continue;
        const float live = source->send(target->returnIndex());
        if (after) change.before = live;
        else change.after = live; // preserve a fader move made since this connection command
    }
    captureRoutingSendSnapshot(inverse);
}

void Engine::captureRoutingSendSnapshot(UndoEntry& entry) const {
    if (!entry.graph) return;
    entry.hasRoutingSendSnapshot = true;
    std::pair<int32_t, int32_t> returns[kMaxReturns];
    int count = 0;
    for (const auto& t : entry.graph->tracks)
        if (t->type() == TrackType::Return && t->returnIndex() >= 0 && t->returnIndex() < kMaxReturns && count < kMaxReturns)
            returns[count++] = {t->id(), t->returnIndex()};
    if (count == 0) return; // common clip/device edits without Returns allocate nothing
    for (const auto& source : entry.graph->tracks) for (int r = 0; r < count; ++r) {
        if (source->send(returns[r].second) != 0) entry.routingSendSnapshot.emplace_back(source->id(), returns[r].first);
    }
}

// Ordinary faders remain undo-free. Restoring a main route can, however, put a later
// send activation into a feedback cycle. Remove only new sends IN that cycle, and put
// the corresponding inverse changes into the opposite history entry for reversible redo.
bool Engine::repairRoutingFeedback(Graph& graph, const UndoEntry& target, UndoEntry& inverse, bool after) const {
    if (!needsMainAudioPlan(graph)) return true; // retain the established flat-history fast path
    std::vector<size_t> order;
    if (mainAudioOrder(graph, order)) return true;
    if (!target.hasRoutingSendSnapshot) return false;
    auto pairKey = [](int32_t source, int32_t ret) {
        return (static_cast<uint64_t>(static_cast<uint32_t>(source)) << 32) | static_cast<uint32_t>(ret);
    };
    std::unordered_set<uint64_t> old;
    for (const auto& pair : target.routingSendSnapshot) old.insert(pairKey(pair.first, pair.second));
    const size_t n = graph.tracks.size();
    std::vector<size_t> mainTo(n, n), queue(n);
    std::vector<uint32_t> seen(n, 0);
    std::vector<bool> cloned(n, false);
    size_t returns[kMaxReturns]; std::fill_n(returns, kMaxReturns, n);
    for (size_t i = 0; i < n; ++i) {
        const auto& t = *graph.tracks[i];
        if (t.type() == TrackType::Return && t.returnIndex() >= 0 && t.returnIndex() < kMaxReturns) returns[t.returnIndex()] = i;
        int32_t dest = t.mainOutput();
        if (dest == Track::kMainLegacy) dest = t.groupId() >= 0 ? t.groupId() : kMasterTrackId;
        for (size_t j = 0; j < n; ++j) if (graph.tracks[j]->id() == dest) { mainTo[i] = j; break; }
    }
    uint32_t stamp = 0;
    auto reaches = [&](size_t from, size_t to) {
        if (++stamp == 0) { std::fill(seen.begin(), seen.end(), 0); ++stamp; }
        size_t head = 0, tail = 0;
        queue[tail++] = from; seen[from] = stamp;
        while (head < tail) {
            size_t at = queue[head++];
            if (at == to) return true;
            auto visit = [&](size_t next) { if (next < n && seen[next] != stamp) { seen[next] = stamp; queue[tail++] = next; } };
            visit(mainTo[at]);
            for (int bus = 0; bus < kMaxReturns; ++bus) if (graph.tracks[at]->send(bus) != 0) visit(returns[bus]);
        }
        return false;
    };
    for (size_t source = 0; source < n; ++source) for (int bus = 0; bus < kMaxReturns; ++bus) {
        if (returns[bus] == n || graph.tracks[source]->send(bus) == 0) continue;
        const int32_t sourceId = graph.tracks[source]->id(), returnId = graph.tracks[returns[bus]]->id();
        if (old.contains(pairKey(sourceId, returnId)) || !reaches(returns[bus], source)) continue;
        const auto liveSource = findTrackAuthoring(sourceId), liveReturn = findTrackAuthoring(returnId);
        const float live = liveSource && liveReturn ? liveSource->send(liveReturn->returnIndex()) : 0;
        if (!cloned[source]) { graph.tracks[source] = cloneTrack(*graph.tracks[source]); cloned[source] = true; }
        graph.tracks[source]->setSend(bus, 0);
        auto change = std::find_if(inverse.routingSends.begin(), inverse.routingSends.end(), [&](const auto& c) {
            return c.sourceId == sourceId && c.returnId == returnId;
        });
        if (change == inverse.routingSends.end()) inverse.routingSends.push_back({sourceId, returnId, after ? live : 0, after ? 0 : live});
        else if (after) change->after = 0;
        else change->before = 0;
    }
    inverse.routingSends.erase(std::remove_if(inverse.routingSends.begin(), inverse.routingSends.end(),
        [](const auto& c) { return c.before == c.after; }), inverse.routingSends.end());
    return mainAudioOrder(graph, order);
}

int32_t Engine::trackMainOutput(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    return t && trackId != kMasterTrackId ? t->mainOutput() : -3;
}

Engine::MainOutputResult Engine::setTrackMainOutput(int32_t trackId, int32_t destination) {
    auto source = findTrackAuthoring(trackId);
    if (!source || trackId == kMasterTrackId) return MainOutputResult::InvalidSource;
    if (destination != Track::kMainNone && destination != Track::kMainLegacy && destination != kMasterTrackId) {
        auto target = findTrackAuthoring(destination);
        if (!target) return MainOutputResult::InvalidDestination;
        if (target->type() == TrackType::Instrument) return MainOutputResult::IncompatibleDestination;
    }
    if (source->mainOutput() == destination) return MainOutputResult::Ok;
    auto nt = cloneTrack(*source);
    nt->setMainOutput(destination);
    Graph candidate = *authoring_;
    for (auto& t : candidate.tracks) if (t->id() == trackId) t = nt;
    std::vector<size_t> order;
    if (!mainAudioOrder(candidate, order)) return MainOutputResult::Cycle;
    republishWithTrack(trackId, nt);
    return MainOutputResult::Ok;
}

// Message-thread DAG check includes active parallel sends. Muting a track does
// not make a feedback loop valid: it may be unmuted without an authoring edit.
// The returned order also supplies the dependency order for main-audio processing.
bool Engine::mainAudioOrder(const Graph& graph, std::vector<size_t>& ready) {
    const auto& tracks = graph.tracks;
    std::vector<std::vector<size_t>> edges(tracks.size());
    auto indexOf = [&](int32_t id) {
        for (size_t i = 0; i < tracks.size(); ++i) if (tracks[i]->id() == id) return i;
        return tracks.size();
    };
    for (size_t i = 0; i < tracks.size(); ++i) {
        const auto& t = *tracks[i];
        int32_t output = t.mainOutput();
        if (output == Track::kMainLegacy) output = t.groupId() >= 0 ? t.groupId() : kMasterTrackId;
        const size_t target = indexOf(output);
        if (target < tracks.size()) edges[i].push_back(target);
        {
            for (size_t r = 0; r < tracks.size(); ++r) {
                const auto& rt = *tracks[r];
                if (rt.type() == TrackType::Return && rt.returnIndex() >= 0 && t.send(rt.returnIndex()) != 0)
                    edges[i].push_back(r);
            }
        }
    }
    // Kahn's algorithm avoids recursion at project-sized track counts.
    std::vector<size_t> incoming(tracks.size(), 0);
    ready.clear();
    for (const auto& outgoing : edges) for (size_t to : outgoing) ++incoming[to];
    for (size_t i = 0; i < incoming.size(); ++i) if (incoming[i] == 0) ready.push_back(i);
    for (size_t head = 0; head < ready.size(); ++head)
        for (size_t to : edges[ready[head]]) if (--incoming[to] == 0) ready.push_back(to);
    return ready.size() == tracks.size();
}

bool Engine::needsMainAudioPlan(const Graph& graph) const {
    bool hasPrintedLatency = false;
    for (const auto& t : graph.tracks) {
        if (t->mainOutput() != Track::kMainLegacy) return true;
        hasPrintedLatency |= t->frozen() && t->frozenBuf && t->frozenRoutingLatency >= 0;
        if (t->type() == TrackType::Group || t->type() == TrackType::Return)
            for (int bus = 0; bus < kMaxReturns; ++bus) if (t->send(bus) != 0) return true;
    }
    if (!hasPrintedLatency) return false; // ordinary graphs do not walk their device chains here
    int32_t maxLatency = 0;
    for (const auto& t : graph.tracks) maxLatency = std::max(maxLatency, trackLatency(*t));
    // A printed cumulative mix can outlive its explicit inputs. Keep prepared
    // merge delays when flat PDC cannot represent it, or when it needs extra
    // alignment after another live track gains latency. Legacy blobs retain the
    // established flat behavior; no routing setting is changed by this choice.
    for (const auto& t : graph.tracks) if (t->frozen() && t->frozenBuf && t->frozenRoutingLatency >= 0) {
        const int32_t latency = trackLatency(*t);
        if (latency > 65535 || latency < maxLatency) return true;
    }
    return false;
}

void Engine::prepareMainAudio(Graph& graph) const {
    const auto& tracks = graph.tracks;
    if (!needsMainAudioPlan(graph)) {
        graph.mainAudio.reset();
        return;
    }
    auto plan = std::make_shared<MainAudioPlan>();
    plan->valid = mainAudioOrder(graph, plan->order);
    plan->nodes.resize(tracks.size());
    auto indexOf = [&](int32_t id) {
        for (size_t i = 0; i < tracks.size(); ++i) if (tracks[i]->id() == id) return i;
        return tracks.size();
    };
    for (size_t i = 0; i < tracks.size(); ++i) {
        const auto& t = *tracks[i];
        auto& node = plan->nodes[i];
        node.id = t.id();
        node.ownLatency = t.instrument ? t.instrument->latencySamples() : 0;
        node.effectLatency = trackLatency(t) - node.ownLatency;
        if (t.frozen() && t.frozenBuf) { node.ownLatency += node.effectLatency; node.effectLatency = 0; }
        node.inputLatency = node.ownLatency;
        int32_t output = t.mainOutput();
        if (output == Track::kMainLegacy) output = t.groupId() >= 0 ? t.groupId() : kMasterTrackId;
        const size_t target = indexOf(output);
        if (output == kMasterTrackId || target < tracks.size()) node.edges.push_back({target});
        for (size_t r = 0; r < tracks.size(); ++r) {
            const auto& ret = *tracks[r];
            if (ret.type() == TrackType::Return && ret.returnIndex() >= 0 && t.send(ret.returnIndex()) != 0)
                node.edges.push_back({r, ret.returnIndex()});
        }
    }
    for (size_t i : plan->order) {
        auto& node = plan->nodes[i];
        node.outputLatency = node.inputLatency + node.effectLatency;
        for (const auto& edge : node.edges) {
            if (edge.to == tracks.size()) plan->masterLatency = std::max(plan->masterLatency, node.outputLatency);
            else {
                auto& target = plan->nodes[edge.to];
                target.incoming = true;
                ++target.incomingCount;
                // The frozen PCM already contains every upstream path and its
                // cumulative delay. Live inputs cannot retime that printed mix.
                if (!(tracks[edge.to]->frozen() && tracks[edge.to]->frozenBuf))
                    target.inputLatency = std::max(target.inputLatency, node.outputLatency);
            }
        }
    }
    const auto old = authoring_ ? authoring_->mainAudio : nullptr;
    auto previousNode = [&](int32_t id) -> const MainAudioPlan::Node* {
        if (old) for (const auto& node : old->nodes) if (node.id == id) return &node;
        return nullptr;
    };
    auto makeDelay = [](int32_t samples) {
        return std::make_shared<MainAudioDelay>(samples);
    };
    bool unchanged = old && old->valid == plan->valid && old->nodes.size() == plan->nodes.size() && old->order == plan->order;
    for (size_t i = 0; i < plan->nodes.size(); ++i) {
        auto& node = plan->nodes[i];
        const auto* prev = previousNode(node.id);
        const int32_t ownDelay = node.inputLatency - node.ownLatency;
        if (ownDelay > 0) node.ownDelay = prev && prev->ownDelay && prev->ownDelay->delay() == ownDelay
            ? prev->ownDelay : makeDelay(ownDelay);
        unchanged = unchanged && old->nodes[i].id == node.id && prev && prev->inputLatency == node.inputLatency
            && prev->ownLatency == node.ownLatency && prev->effectLatency == node.effectLatency && prev->edges.size() == node.edges.size();
        for (size_t e = 0; e < node.edges.size(); ++e) {
            auto& edge = node.edges[e];
            const bool frozenTarget = edge.to < tracks.size() && tracks[edge.to]->frozen() && tracks[edge.to]->frozenBuf;
            edge.delaySamples = frozenTarget ? 0 : std::max(0,
                (edge.to == tracks.size() ? plan->masterLatency : plan->nodes[edge.to].inputLatency) - node.outputLatency);
            const int32_t targetId = edge.to == tracks.size() ? kMasterTrackId : plan->nodes[edge.to].id;
            if (prev && old) for (const auto& pe : prev->edges) {
                const int32_t oldTargetId = pe.to == old->nodes.size() ? kMasterTrackId : old->nodes[pe.to].id;
                if (oldTargetId == targetId && (pe.sendBus < 0) == (edge.sendBus < 0) && pe.delaySamples == edge.delaySamples) {
                    edge.delay = pe.delay; break;
                }
            }
            if (edge.delaySamples > 0 && !edge.delay) edge.delay = makeDelay(edge.delaySamples);
            if (unchanged) unchanged = prev->edges[e].to == edge.to && prev->edges[e].sendBus == edge.sendBus
                && prev->edges[e].delaySamples == edge.delaySamples;
        }
    }
    graph.mainAudio = unchanged ? old : plan;
}

int32_t Engine::trackMidiSourceCount(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    return t ? t->midiSourceCount() : 0;
}
int32_t Engine::trackMidiSourceAt(int32_t trackId, int32_t index) const {
    auto t = findTrackAuthoring(trackId);
    return t ? t->midiSourceAt(index) : -1;
}
bool Engine::setTrackMidiSources(int32_t trackId, const std::vector<int32_t>& sources) {
    auto t = findTrackAuthoring(trackId);
    if (!t || t->type() != TrackType::Instrument || sources.size() > Track::kMaxMidiSources) return false;
    for (size_t i = 0; i < sources.size(); ++i) {
        const int32_t id = sources[i];
        if (id == trackId || std::find(sources.begin(), sources.begin() + i, id) != sources.begin() + i) return false;
        auto source = findTrackAuthoring(id);
        // Keep an existing dangling cable when editing the receiver's other sources.
        if (source ? source->type() != TrackType::Instrument : !t->hasMidiSource(id)) return false;
    }
    // One-hop routing reads only each source's OWN post-FX stream. Mutual track links
    // therefore do not feed a merged stream back into itself; preserving them keeps older
    // projects sounding the same. Self routes/duplicates would duplicate the local stream.
    bool same = static_cast<size_t>(t->midiSourceCount()) == sources.size();
    for (size_t i = 0; same && i < sources.size(); ++i) same = t->midiSourceAt(i) == sources[i];
    if (same) return true;
    auto nt = cloneTrack(*t);
    nt->setMidiSources(sources);
    republishWithTrack(trackId, nt);
    return true;
}

uint64_t Engine::routingMidiOutputSerial(int32_t trackId, uint64_t identity) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || t->type() != TrackType::Instrument || t->routingIdentity() != identity) return 0;
    return t->liveHeld->midiOutputSerial.load(std::memory_order_relaxed);
}

uint64_t Engine::routingObjectId(int32_t trackId, int32_t rackAddress, int32_t chain, int32_t kind, int32_t slot) const {
    if (chain < -1 || slot < -1) return 0;
    if (chain == -1) {
        auto t = findTrackAuthoring(trackId);
        if (!t) return 0;
        switch (kind) {
        case 4: return t->routingIdentity();
        case 5:
            for (const auto& m : t->modulators) if (m.id == slot) return m.identity;
            return 0;
        case 0: return t->instrument ? t->instrument->uid() : 0;
        case 1:
            return slot >= 0 && slot < static_cast<int32_t>(t->devices.size()) && t->devices[slot]
                ? t->devices[slot]->lineage() : 0;
        case 2:
            return slot >= 0 && slot < static_cast<int32_t>(t->midiEffects.size()) && t->midiEffects[slot]
                ? t->midiEffects[slot]->lineage() : 0;
        default: return 0;
        }
    }
    const auto* rack = rackCoreAt(trackId, rackAddress);
    if (!rack) return 0;
    const auto uid = rack->chainBaseUid(chain);
    if (uid == 0) return 0;
    switch (kind) {
    case 0: { const auto* p = rack->childInstrument(uid); return p ? p->uid() : 0; }
    case 1: { const auto* p = rack->childDevice(uid, slot); return p ? p->lineage() : 0; }
    case 2: {
        if (slot < 0) return 0;
        const auto* p = rack->childMidi(uid, RackCore::midiTarget(slot));
        return p ? p->lineage() : 0;
    }
    case 3: return uid;
    default: return 0;
    }
}

} // namespace nota
