// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Authoring-side routing and addressed identity readback for the Global graph.

#include "Engine.h"
#include "devices/racks/RackCore.h"

namespace nota {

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
        if (t.type() != TrackType::Return) {
            for (size_t r = 0; r < tracks.size(); ++r) {
                const auto& rt = *tracks[r];
                if (rt.type() == TrackType::Return && rt.returnIndex() >= 0 && t.send(rt.returnIndex()) > 0)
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
