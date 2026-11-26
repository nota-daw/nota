// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Authoring-side routing and addressed identity readback for the Global graph.

#include "Engine.h"
#include "devices/racks/RackCore.h"

namespace nota {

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
