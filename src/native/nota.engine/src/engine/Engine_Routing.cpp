// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Authoring-side routing and addressed identity readback for the Global graph.

#include "Engine.h"
#include "devices/racks/RackCore.h"
#include <algorithm>
#include <cmath>

namespace nota {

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

bool Engine::needsMainAudioPlan(const Graph& graph) {
    for (const auto& t : graph.tracks) {
        if (t->mainOutput() != Track::kMainLegacy) return true;
        if (t->type() == TrackType::Group || t->type() == TrackType::Return)
            for (int bus = 0; bus < kMaxReturns; ++bus) if (t->send(bus) != 0) return true;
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
            edge.delaySamples = (edge.to == tracks.size() ? plan->masterLatency : plan->nodes[edge.to].inputLatency) - node.outputLatency;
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
        auto source = findTrackAuthoring(sources[i]);
        if (!source || source->type() != TrackType::Instrument || sources[i] == trackId
            || std::find(sources.begin(), sources.begin() + i, sources[i]) != sources.begin() + i) return false;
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

uint64_t Engine::routingObjectId(int32_t trackId, int32_t rackAddress, int32_t chain, int32_t kind, int32_t slot) const {
    if (chain < -1 || slot < -1) return 0;
    if (chain == -1) {
        auto t = findTrackAuthoring(trackId);
        if (!t) return 0;
        switch (kind) {
        case 4: return t->routingIdentity();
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
