// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// EngineRuntime — tracks, mixer strips, send/return buses, arrangement clips (geometry + move/trim/split/duplicate/delete), MIDI clips & notes, and audio-clip/sample persistence.

#include "automation/AutomationOps.h"
#include "automation/Modulation.h"
#include "core/EnginePrelude.h"
#include "clips/ClipOps.h"
#include "tracks/TrackOps.h"
#include "core/EngineRuntime.h"
#include "model/Track.h"
#include "model/MidiClip.h"
#include "model/Graph.h"
#include "model/MainAudioPlan.h"
#include "nota/devices/ExternalMidi.h"
#include "nota/devices/racks/RackCore.h"
#include "render/RenderTypes.h"
#include "render/SoloSpread.h"

#include <algorithm>
#include <cstdint>
#include <cstddef>
#include <atomic>
#include <cstring>
#include <cmath>
#include <map>
#include <memory>
#include <set>
#include <unordered_map>
#include <vector>
#include <utility>

namespace nota::detail {

int32_t TrackOps::addAudioTrack() {
    auto g = std::make_shared<Graph>(*rt_.authoring_);
    const int32_t id = rt_.nextTrackId_++;
    auto t = std::make_shared<Track>(id, TrackType::Audio);
    // A new track records input 1 alone, as most microphones are mono (#340); stereo (1/2) is
    // one pick away. Older projects keep the stereo pair they were made with.
    t->setInputChannels(Track::kInputMono1);
    g->tracks.push_back(std::move(t));
    rt_.publish(g);
    return id;
}

void TrackOps::setTrackVolume(int32_t id, float v) {
    if (auto t = rt_.findTrackAuthoring(id)) t->setVolume(v);
}
void TrackOps::setTrackPan(int32_t id, float p) {
    if (auto t = rt_.findTrackAuthoring(id)) t->setPan(p);
}
void TrackOps::setTrackMute(int32_t id, bool m) {
    if (auto t = rt_.findTrackAuthoring(id)) t->setMute(m);
}
void TrackOps::setTrackSolo(int32_t id, bool s) {
    if (auto t = rt_.findTrackAuthoring(id)) t->setSolo(s);
}
bool TrackOps::trackMuteBeforeSolo(int32_t id) const {
    auto t = rt_.findTrackAuthoring(id);
    return t && t->muteBeforeSolo();
}
void TrackOps::setTrackMuteBeforeSolo(int32_t id, bool m) {
    if (auto t = rt_.findTrackAuthoring(id)) t->setMuteBeforeSolo(m);
}
bool TrackOps::trackSoloSafe(int32_t id) const {
    auto t = rt_.findTrackAuthoring(id);
    return t && t->soloSafe();
}
bool TrackOps::setTrackSoloSafe(int32_t id, bool s) {
    auto t = rt_.findTrackAuthoring(id);
    if (!t || t->type() == TrackType::Return || id == kMasterTrackId) return false;
    t->setSoloSafe(s);
    return true;
}
int32_t TrackOps::readTrackMix(engine::TrackMixInfo* out, int32_t cap) const {
    using engine::TrackMixInfo;
    const Graph& g = *rt_.authoring_;
    const size_t n = g.tracks.size();
    std::map<int32_t, size_t> groups;
    bool anySolo = false;
    for (size_t i = 0; i < n; ++i) {
        if (g.tracks[i]->type() == TrackType::Group) groups.emplace(g.tracks[i]->id(), i);
        anySolo = anySolo || g.tracks[i]->soloActs();
    }
    // Each track with the groups above it, nearest first.
    const auto anyAbove = [&](size_t i, const auto& test) {
        size_t hops = 0;
        for (size_t at = i; hops <= n; ++hops) {
            if (test(at)) return true;
            const auto up = groups.find(g.tracks[at]->groupId());
            if (up == groups.end()) return false;
            at = up->second;
        }
        return false;
    };
    // Which tracks pass on what reaches them: muted by neither itself nor a group, and playing into
    // something that passes it on in turn.
    const bool routed = g.mainAudio && g.mainAudio->nodes.size() == n;
    std::vector<uint8_t> passes(n, 1);
    for (size_t i = 0; i < n; ++i)
        passes[i] = !g.tracks[i]->off && !anyAbove(i, [&](size_t at) { return g.tracks[at]->mute(); });
    // An external synth is heard through hardware: only mute and solo stop its notes, not its audio
    // output (specs/115). A frozen track plays its audio instead.
    std::vector<uint8_t> onHardware(n, 0);
    for (size_t i = 0; i < n; ++i) {
        const Track& t = *g.tracks[i];
        onHardware[i] = passes[i] && !(t.frozen() && t.frozenBuf) && t.instrument &&
                        t.instrument->kind() == devices::ExternalMidi::kKind &&
                        !static_cast<const devices::ExternalMidi&>(*t.instrument).outputUid().empty();
    }
    if (routed)
        for (auto it = g.mainAudio->order.rbegin(); it != g.mainAudio->order.rend(); ++it) {
            const auto& edges = g.mainAudio->nodes[*it].edges;
            if (!passes[*it]) continue; // one that plays nowhere passes nothing on
            passes[*it] = std::any_of(edges.begin(), edges.end(), [&](const auto& edge) {
                return (edge.sendBus < 0 || (edge.to < n && sendConnected(*g.tracks[*it], *g.tracks[edge.to]))) &&
                       (edge.to >= n || passes[edge.to]);
            });
        }
    // The same answers the mix works out: own = its clips sound under a solo, heard = something
    // of it reaches the mix.
    std::vector<uint8_t> own(n, 1), heard(n, 1);
    if (anySolo) {
        for (size_t i = 0; i < n; ++i) own[i] = anyAbove(i, [&](size_t at) { return g.tracks[at]->heardInSolo(); });
        if (routed) spreadSolo(*g.mainAudio, n, own.data(), heard.data());
        else {
            heard = own;
            for (size_t i = 0; i < n; ++i)
                if (own[i] && !g.tracks[i]->off)
                    anyAbove(i, [&](size_t at) {
                        heard[at] = 1;
                        return false;
                    });
        }
    }
    for (size_t i = 0; out && i < n && i < static_cast<size_t>(std::max(cap, 0)); ++i) {
        const Track& t = *g.tracks[i];
        uint32_t flags = (t.mute() ? TrackMixInfo::kMuted : 0u) | (t.solo() ? TrackMixInfo::kSoloed : 0u) |
                         (t.soloSafe() ? TrackMixInfo::kSoloSafe : 0u);
        if (!t.off) { // a track that is off has a look of its own
            const bool bus = t.type() == TrackType::Return;
            if (!bus && !heard[i]) flags |= TrackMixInfo::kSoloSilenced;
            const bool sounds = bus || (t.type() == TrackType::Group ? heard[i] : own[i]);
            if (!sounds || !(passes[i] || onHardware[i])) flags |= TrackMixInfo::kClipsUnheard;
        }
        out[i] = {t.id(), flags};
    }
    return static_cast<int32_t>(n);
}
bool TrackOps::setTracksActive(const int32_t* ids, int32_t n, bool on) {
    if (!ids || n <= 0) return false;
    if (!on && (rt_.recording_.load(std::memory_order_relaxed) || rt_.audioRecording_ ||
                   rt_.freezeCaptureTrackId_.load(std::memory_order_relaxed) >= 0))
        return false;
    std::vector<int32_t> change;
    for (int32_t i = 0; i < n; ++i) {
        const auto t = rt_.findTrackAuthoring(ids[i]);
        if (!t || t->type() == TrackType::Return || ids[i] == kMasterTrackId) return false;
        if (t->active != on) change.push_back(ids[i]);
    }
    if (change.empty()) return true; // no change, no undo step
    rt_.trackActivityUsed_ = true;
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *rt_.authoring_);
    g->tracks.reserve(rt_.authoring_->tracks.size());
    for (const auto& t : rt_.authoring_->tracks) {
        if (std::find(change.begin(), change.end(), t->id()) == change.end()) {
            g->tracks.push_back(t);
            continue;
        }
        auto nt = rt_.cloneTrack(*t);
        nt->active = on;
        g->tracks.push_back(std::move(nt));
    }
    rt_.publish(std::move(g));
    return true;
}
int32_t TrackOps::trackActive(int32_t id) const {
    auto t = rt_.findTrackAuthoring(id);
    return t ? (t->active ? 1 : 0) : -1;
}
bool TrackOps::trackOff(int32_t id) const {
    auto t = rt_.findTrackAuthoring(id);
    return t && t->off;
}
bool TrackOps::setTrackCue(int32_t id, bool on) {
    auto t = rt_.findTrackAuthoring(id);
    if (!t) return false;
    t->setCue(on);
    return true;
}
int32_t TrackOps::trackCue(int32_t id) const {
    auto t = rt_.findTrackAuthoring(id);
    return t ? (t->cue() ? 1 : 0) : -1;
}
int32_t TrackOps::trackCount() const {
    return static_cast<int32_t>(rt_.authoring_->tracks.size());
}

// --- send/return buses (M6-1) ----------------------------------------------

int32_t TrackOps::returnTrackCount() const {
    int32_t n = 0;
    for (auto& t : rt_.authoring_->tracks)
        if (t->type() == TrackType::Return) ++n;
    return n;
}

int32_t TrackOps::addReturnTrack() {
    const int32_t idx = returnTrackCount();
    if (idx >= kMaxReturns) return -1; // bus slots are fixed
    auto g = std::make_shared<Graph>(*rt_.authoring_);
    const int32_t id = rt_.nextTrackId_++;
    auto rt = std::make_shared<Track>(id, TrackType::Return);
    rt->setReturnIndex(idx);
    g->tracks.push_back(rt);
    rt_.publish(g);
    return id;
}

void TrackOps::setTrackSend(int32_t id, int32_t bus, float level) {
    if (!std::isfinite(level) || bus < 0 || bus >= kMaxReturns) return;
    if (auto t = rt_.findTrackAuthoring(id)) {
        // The plain setter makes no undo step (a mix gesture does). A zero/nonzero membership change prepares a new DAG
        // for advanced routing and checks cycles before publication. Default leaf sends
        // retain their atomic fader path.
        // A send with a lane stays connected at any level (specs/166).
        const bool laned = hasSendLane(*t, rt_.automation().returnOnBus(bus));
        if (!laned && (level != 0) != (t->send(bus) != 0) &&
            (rt_.authoring_->mainAudio || t->type() == TrackType::Group || t->type() == TrackType::Return)) {
            auto nt = rt_.cloneTrack(*t);
            nt->setSend(bus, level);
            Graph candidate = *rt_.authoring_;
            for (auto& tt : candidate.tracks)
                if (tt->id() == id) tt = nt;
            std::vector<size_t> order;
            if (!EngineRuntime::mainAudioOrder(candidate, order)) return;
            rt_.republishWithTrackRaw(id, nt); // topology prepared before the new edge can render
            return;
        }
        t->setSend(bus, level);
    }
}
float TrackOps::trackSend(int32_t id, int32_t bus) const {
    auto t = rt_.findTrackAuthoring(id);
    return t ? t->send(bus) : 0.0f;
}
int32_t TrackOps::trackReturnIndex(int32_t id) const {
    auto t = rt_.findTrackAuthoring(id);
    return t ? t->returnIndex() : -1;
}

// Peak-pick a warped clip's source envelope over a beat range [beat0, beat1] via the
bool TrackOps::trackInfo(int32_t index, TrackInfo* out) const {
    if (!out || index < 0 || index >= static_cast<int32_t>(rt_.authoring_->tracks.size())) return false;
    const Track& t = *rt_.authoring_->tracks[static_cast<size_t>(index)];
    const bool inst = t.type() == TrackType::Instrument;
    const bool ret = t.type() == TrackType::Return;
    const bool grp = t.type() == TrackType::Group;
    out->id = t.id();
    out->type = grp ? 3 : ret ? 2 : (inst ? 1 : 0); // 0=audio,1=instrument,2=return,3=group
    out->clipCount =
        (ret || grp) ? 0 : (inst ? static_cast<int32_t>(t.midiClips.size()) : static_cast<int32_t>(t.clips.size()));
    out->muted = t.mute() ? 1 : 0;
    out->soloed = t.solo() ? 1 : 0;
    out->armed = t.armed() ? 1 : 0;
    out->volume = t.volume();
    out->pan = t.pan();
    out->groupId = t.groupId();
    return true;
}

bool TrackOps::clipInfo(int32_t trackId, int32_t clipIndex, ClipInfo* out) const {
    if (!out) return false;
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return false;
    if (t->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->midiClips.size())) return false;
        const MidiClip& c = t->midiClips[static_cast<size_t>(clipIndex)];
        out->startBeat = c.startBeat;
        out->lengthBeats = c.lengthBeats;
        out->kind = 1;
        out->active = c.active ? 1 : 0;
        return true;
    }
    if (!audioClipRef(*t, clipIndex)) return false;
    const AudioClip& c = (*audioClipRef(*t, clipIndex));
    out->startBeat = c.startBeat;
    out->kind = 0;
    out->active = c.active ? 1 : 0;
    if (c.loop) {
        out->lengthBeats = c.loop->duration;
        return true;
    }
    // Warped clips hold a fixed musical length = the trimmed play window; unwarped
    // length depends on tempo.
    if (c.warpEnabled && c.warpBeats > 0.0) {
        if (c.retainedTiming) {
            out->lengthBeats = rt_.secondsToBeat(c.retainedTiming->endSeconds) - c.startBeat;
            return true;
        }
        out->lengthBeats = c.warpPlayLen();
        return true;
    }
    const double spb = rt_.transport_.samplesPerBeat();
    const double devSR = rt_.transport_.sampleRate();
    if (c.sample && spb > 0.0 && devSR > 0.0 && c.sample->sourceSampleRate > 0.0) {
        const double devFrames =
            static_cast<double>(c.effectiveLength()) * devSR / c.sample->sourceSampleRate / c.pitchRatio();
        out->lengthBeats = rt_.tempoMap()
                               ? rt_.secondsToBeat(rt_.beatToSeconds(c.startBeat) + devFrames / devSR) - c.startBeat
                               : devFrames / spb;
    } else {
        out->lengthBeats = 0.0;
    }
    return true;
}

// --- clip editing (M4-2) ---------------------------------------------------
bool TrackOps::deleteClip(int32_t trackId, int32_t clipIndex) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old) return false;
    auto nt = rt_.cloneTrack(*old);
    if (nt->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->midiClips.size())) return false;
        auto& mc = nt->midiClips.write();
        mc.erase(mc.begin() + clipIndex);
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->clips.size())) return false;
        auto& ac = nt->clips.write();
        ac.erase(ac.begin() + clipIndex);
    }
    rt_.republishWithTrack(trackId, nt);
    return true;
}

namespace {
// A copied rack has chains of its own: from each source chain's uid to its copy's, racks inside
// racks included.
using ChainUids = std::unordered_map<uint64_t, uint64_t>;
void mapChains(const RackCore* from, const RackCore* to, ChainUids& uids) {
    const auto* a = from ? from->live() : nullptr;
    const auto* b = to ? to->live() : nullptr;
    if (!a || !b) return;
    const auto child = [&uids](const auto& source, const auto& copy) {
        if (source && copy) mapChains(std::as_const(*source).asRack(), std::as_const(*copy).asRack(), uids);
    };
    const auto children = [&child](const auto& sources, const auto& copies) {
        for (size_t i = 0; i < std::min(sources.size(), copies.size()); ++i) child(sources[i], copies[i]);
    };
    for (size_t i = 0; i < std::min(a->chains.size(), b->chains.size()); ++i) {
        const auto& source = a->chains[i];
        const auto& copy = b->chains[i];
        uids[source.uid] = copy.uid;
        child(source.instrument, copy.instrument);
        children(source.devices, copy.devices);
        children(source.midiDevices, copy.midiDevices);
    }
}

// Once all the tracks are copied: a cable from one into a rack on another points into the rack's copy.
void relinkCopiedCables(const std::vector<std::shared_ptr<Track>>& copies, const ChainUids& chains) {
    if (chains.empty()) return;
    for (const auto& t : copies) {
        if (std::none_of(t->cvLinks.begin(), t->cvLinks.end(), [](const CvLink& l) { return l.targetTrack >= 0; }))
            continue;
        for (auto& l : t->cvLinks.write()) {
            if (l.targetTrack < 0) continue; // its own rack is settled already
            for (uint64_t* uid : {&l.targetOuterUid, &l.targetChainUid})
                if (const auto it = chains.find(*uid); it != chains.end()) *uid = it->second;
        }
    }
}
} // namespace

// Fully independent copy of a track: cloned instrument/MIDI-FX/insert devices (own DSP
// state), copied clips/automation with fresh warp stretchers, and the UI metadata.
// withContent = false leaves out what it plays: clips, Session slots and automation.
std::shared_ptr<Track> TrackOps::deepCloneTrack(
    const Track& src, int32_t newId, bool withContent, std::unordered_map<uint64_t, uint64_t>* copiedChains) {
    auto nt = std::make_shared<Track>(newId, src.type());
    nt->setVolume(src.volume());
    nt->setPan(src.pan());
    nt->setMute(src.mute());
    nt->setSolo(src.solo());
    nt->setSoloSafe(src.soloSafe());
    nt->setMuteBeforeSolo(src.muteBeforeSolo());
    nt->setArmed(src.armed());
    nt->setCue(src.cue());
    nt->setReturnIndex(src.returnIndex());
    nt->setGroupId(src.groupId()); // keep membership on duplicate (paste resets to top-level)
    nt->setMainOutput(src.mainOutput());
    nt->setRecordInputSource(src.recordInputSource());
    nt->setInput(src.inputFirst(), src.inputWidth());
    nt->setMonitor(src.monitor());
    nt->setMidiFromTrackId(src.midiFromTrackId());
    nt->copyMidiSourcesFrom(src);
    nt->copyMidiInputFrom(src); // MIDI input filter (specs/086, specs/115)
    nt->setMidiOffsetMs(src.midiOffsetMs());
    nt->articulationTable = src.articulationTable; // the map goes with the instrument, content or not
    nt->articulationMapJson = src.articulationMapJson;
    for (int b = 0; b < kMaxReturns; ++b) nt->setSend(b, src.send(b));
    if (withContent) {
        nt->clips = src.clips; // sample buffers are shared_ptr (immutable) — fine
        nt->takes = src.takes;
        nt->midiClips = src.midiClips;
        auto unlinkCopies = [](auto& clips) {
            if (std::any_of(clips.begin(), clips.end(), [](const auto& clip) { return clip.sourceId != 0; }))
                for (auto& clip : clips.write()) clip.sourceId = 0;
        };
        unlinkCopies(nt->midiClips);
        unlinkCopies(nt->clips);
        nt->sessionSlots = src.sessionSlots;
        nt->automation = src.automation;
        if (!nt->automation.empty())
            for (auto& l : nt->automation.write()) l.id = rt_.nextLaneId_++; // the copy's own lanes
    }
    nt->name = src.name;
    nt->colorIndex = src.colorIndex;
    nt->pianoFold = src.pianoFold;
    nt->editLink = src.editLink;
    nt->active = src.active;
    nt->off = src.off;
    // Automation and routing refer to device slots. A partial chain would point at the wrong devices.
    if (src.instrument) {
        nt->instrument = rt_.devices().cloneInstrument(src);
        if (!nt->instrument) return nullptr;
        nt->instrument->setBypassed(src.instrument->bypassed());
    }
    for (const auto& m : src.midiEffects) {
        auto copy = rt_.devices().cloneMidiDevice(*m);
        if (!copy) return nullptr;
        nt->midiEffects.push_back(std::move(copy));
    }
    for (const auto& d : src.devices) {
        auto copy = rt_.devices().cloneDevice(*d);
        if (!copy) return nullptr;
        nt->devices.push_back(std::move(copy));
    }
    // What points into a rack points into the copy's.
    ChainUids chains;
    if (src.instrument)
        mapChains(std::as_const(*src.instrument).asRack(), std::as_const(*nt->instrument).asRack(), chains);
    for (size_t i = 0; i < src.midiEffects.size(); ++i)
        mapChains(src.midiEffects[i]->asRack(), nt->midiEffects[i]->asRack(), chains);
    for (size_t i = 0; i < src.devices.size(); ++i)
        mapChains(src.devices[i]->asRack(), nt->devices[i]->asRack(), chains);
    const auto chainOf = [&chains](uint64_t uid) {
        const auto it = chains.find(uid);
        return it == chains.end() ? uid : it->second;
    };
    if (!chains.empty()) {
        if (!nt->automation.empty())
            for (auto& l : nt->automation.write()) l.chainUid = chainOf(l.chainUid);
        for (const auto& m : nt->midiEffects)
            if (const uint64_t uid = m->ccDestChainUid()) m->setCcDestNested(chainOf(uid), m->ccDestSlot());
    }
    if (copiedChains) copiedChains->insert(chains.begin(), chains.end());
    // Its modulators, which its lanes drive, and its cables. One to another track is settled by whoever
    // places the copy.
    nt->nextModId = src.nextModId;
    nt->nextCvId = src.nextCvId;
    if (!src.modulators.empty()) {
        nt->modulators = src.modulators;
        for (auto& m : nt->modulators.write()) m.detach();
    }
    if (!src.cvLinks.empty()) {
        nt->cvLinks = src.cvLinks;
        for (auto& l : nt->cvLinks.write()) {
            l.detach();
            if (l.targetTrack == src.id()) l.targetTrack = -1;
            for (uint64_t* uid : {&l.sourceOuterUid, &l.sourceChainUid, &l.targetOuterUid, &l.targetChainUid})
                *uid = chainOf(*uid);
        }
    }
    // Warped clips must not share a stretcher across tracks — rebuild per clip.
    const double spb = rt_.transport_.samplesPerBeat(), devSR = rt_.transport_.sampleRate();
    bool hasWarped = false;
    for (const auto& c : nt->clips)
        if (c.warpEnabled && c.sample) {
            hasWarped = true;
            break;
        }
    if (hasWarped) {
        for (auto& c : nt->clips.write())
            if (c.warpEnabled && c.sample) rt_.clips().configureClipWarp(c, spb, devSR);
    }
    return nt;
}

int32_t TrackOps::duplicateTrack(int32_t trackId) {
    auto src = rt_.findTrackAuthoring(trackId);
    if (!src || src->type() == TrackType::Return || trackId == kMasterTrackId) return -1;
    const int32_t newId = rt_.nextTrackId_++;
    auto nt = deepCloneTrack(*src, newId);
    if (!nt) return -1;
    AutomationOps::dropCopiedCables(*nt, {});

    // Insert the copy right after the source (new snapshot; checkpoints undo).
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *rt_.authoring_);
    g->tracks.reserve(rt_.authoring_->tracks.size() + 1);
    for (auto& t : rt_.authoring_->tracks) {
        g->tracks.push_back(t);
        if (t->id() == trackId) g->tracks.push_back(nt);
    }
    std::vector<size_t> order;
    if (!EngineRuntime::mainAudioOrder(*g, order)) return -1;
    rt_.publish(std::move(g));
    rt_.devices().recomputePdc();
    return newId;
}

int32_t TrackOps::addTrackLike(int32_t trackId) {
    if (trackId == kMasterTrackId) return -1;
    auto src = rt_.findTrackAuthoring(trackId);
    if (!src || src->type() == TrackType::Return || src->type() == TrackType::Group) return -1;
    const int32_t newId = rt_.nextTrackId_++;
    auto nt = deepCloneTrack(*src, newId, /*withContent=*/false); // publish sizes the Session slots, all empty
    if (!nt) return -1;
    AutomationOps::dropCopiedCables(*nt, {});
    nt->setGroupId(-1);
    nt->setArmed(false);
    nt->name.clear();
    nt->colorIndex = -1;

    // After the last regular track. Returns aren't always trailing in the graph (a track
    // added later is appended after them), so place it by the last regular track, not
    // in front of the first return.
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *rt_.authoring_);
    g->tracks.reserve(rt_.authoring_->tracks.size() + 1);
    std::ptrdiff_t lastRegular = -1;
    for (std::size_t i = 0; i < rt_.authoring_->tracks.size(); ++i)
        if (rt_.authoring_->tracks[i]->type() != TrackType::Return) lastRegular = static_cast<std::ptrdiff_t>(i);
    if (lastRegular < 0) g->tracks.push_back(nt);
    for (std::size_t i = 0; i < rt_.authoring_->tracks.size(); ++i) {
        g->tracks.push_back(rt_.authoring_->tracks[i]);
        if (static_cast<std::ptrdiff_t>(i) == lastRegular) g->tracks.push_back(nt);
    }
    std::vector<size_t> order;
    if (!EngineRuntime::mainAudioOrder(*g, order)) return -1;
    rt_.publish(std::move(g));
    rt_.devices().recomputePdc();
    return newId;
}

bool TrackOps::removeTrack(int32_t trackId) {
    auto rt = rt_.findTrackAuthoring(trackId);
    if (!rt) return false;
    // Close any open plugin editor windows for this track before it leaves the live
    // graph — otherwise the native window lingers on screen after the track is gone.
    // (The track object itself survives in undo history, so the plugin isn't freed
    // yet; hiding the editor is the visible fix.)
    if (rt->instrument) rt->instrument->closeEditor();
    for (auto& d : rt->devices)
        if (d) d->closeEditor();
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *rt_.authoring_);
    g->tracks.reserve(rt_.authoring_->tracks.size());
    for (auto& t : rt_.authoring_->tracks)
        if (t->id() != trackId) g->tracks.push_back(t);
    if (rt->type() == TrackType::Return) compactReturns(*g);
    rt_.publish(std::move(g));
    rt_.devices().recomputePdc();
    return true;
}

bool TrackOps::moveTrack(int32_t trackId, int32_t toIndex) {
    auto rt = rt_.findTrackAuthoring(trackId);
    if (!rt || rt->type() == TrackType::Return) return false; // returns aren't reorderable here
    // Split into the movable (non-return) list + the returns, which keep their trailing slots.
    std::vector<std::shared_ptr<Track>> regular, returns;
    for (auto& t : rt_.authoring_->tracks) {
        if (t->type() == TrackType::Return) returns.push_back(t);
        else
            regular.push_back(t);
    }
    int32_t from = -1;
    for (int32_t i = 0; i < static_cast<int32_t>(regular.size()); ++i)
        if (regular[static_cast<size_t>(i)]->id() == trackId) {
            from = i;
            break;
        }
    if (from < 0) return false;
    int32_t to = std::clamp(toIndex, 0, static_cast<int32_t>(regular.size()) - 1);
    if (to == from) return true;
    auto tr = regular[static_cast<size_t>(from)];
    regular.erase(regular.begin() + from);
    regular.insert(regular.begin() + to, tr);
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *rt_.authoring_);
    g->tracks.reserve(regular.size() + returns.size());
    for (auto& t : regular) g->tracks.push_back(t);
    for (auto& t : returns) g->tracks.push_back(t);
    rt_.publish(std::move(g));
    rt_.devices().recomputePdc();
    return true;
}

// --- track groups (submix buses) -------------------------------------------
int32_t TrackOps::addGroupTrack() {
    auto g = std::make_shared<Graph>(*rt_.authoring_);
    const int32_t id = rt_.nextTrackId_++;
    g->tracks.push_back(std::make_shared<Track>(id, TrackType::Group));
    rt_.publish(g);
    return id;
}

int32_t TrackOps::createGroup(const int32_t* ids, int32_t n) {
    if (!ids || n <= 0) return -1;
    std::vector<int32_t> members;
    int32_t parent = -1;
    for (int32_t i = 0; i < n; ++i) {
        auto t = rt_.findTrackAuthoring(ids[i]);
        if (!t || t->type() == TrackType::Return) continue;
        if (members.empty()) parent = t->groupId(); // nest the group under the members' common parent
        if (std::find(members.begin(), members.end(), ids[i]) == members.end()) members.push_back(ids[i]);
    }
    if (members.empty()) return -1;
    const int32_t gid = rt_.nextTrackId_++;
    auto grp = std::make_shared<Track>(gid, TrackType::Group);
    grp->setGroupId(parent);
    auto isMember = [&](int32_t id) { return std::find(members.begin(), members.end(), id) != members.end(); };
    // Selecting a parent after one of its children must not nest that parent
    // inside its own new child, even when explicit audio outputs hide the cycle.
    for (int32_t a = parent; a >= 0;) {
        if (isMember(a)) return -1;
        auto ancestor = rt_.findTrackAuthoring(a);
        a = ancestor ? ancestor->groupId() : -1;
    }

    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *rt_.authoring_);
    g->tracks.reserve(rt_.authoring_->tracks.size() + 1);
    bool placed = false;
    for (auto& t : rt_.authoring_->tracks) {
        if (isMember(t->id())) {
            if (!placed) {
                g->tracks.push_back(grp);
                placed = true;
            } // group sits at the topmost member
            auto nt = rt_.cloneTrack(*t);
            nt->setGroupId(gid);
            g->tracks.push_back(nt);
        } else {
            g->tracks.push_back(t);
        }
    }
    if (!placed) g->tracks.push_back(grp);
    std::vector<size_t> order;
    if (!EngineRuntime::mainAudioOrder(*g, order)) return -1;
    rt_.publish(std::move(g));
    rt_.devices().recomputePdc();
    return gid;
}

bool TrackOps::ungroup(int32_t groupId) {
    auto grp = rt_.findTrackAuthoring(groupId);
    if (!grp || grp->type() != TrackType::Group) return false;
    const int32_t parent = grp->groupId(); // children reparent up one level
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *rt_.authoring_);
    g->tracks.reserve(rt_.authoring_->tracks.size());
    for (auto& t : rt_.authoring_->tracks) {
        if (t->id() == groupId) continue; // drop the group track
        if (t->groupId() == groupId) {
            auto nt = rt_.cloneTrack(*t);
            nt->setGroupId(parent);
            g->tracks.push_back(nt);
        } else
            g->tracks.push_back(t);
    }
    std::vector<size_t> order;
    if (!EngineRuntime::mainAudioOrder(*g, order)) return false;
    for (auto& d : grp->devices)
        if (d) d->closeEditor(); // close only after the edit has been accepted
    rt_.publish(std::move(g));
    rt_.devices().recomputePdc();
    return true;
}

bool TrackOps::setTrackGroup(int32_t trackId, int32_t groupId) {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || t->type() == TrackType::Return || trackId == groupId) return false;
    if (t->groupId() == groupId) return true; // already there
    if (groupId >= 0) {
        auto grp = rt_.findTrackAuthoring(groupId);
        if (!grp || grp->type() != TrackType::Group) return false;
        // Reject cycles: groupId must not live inside trackId's own subtree.
        for (int32_t a = groupId; a >= 0;) {
            if (a == trackId) return false;
            auto at = rt_.findTrackAuthoring(a);
            a = at ? at->groupId() : -1;
        }
    }
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *rt_.authoring_);
    g->tracks.reserve(rt_.authoring_->tracks.size());
    for (auto& tt : rt_.authoring_->tracks) {
        if (tt->id() == trackId) {
            auto nt = rt_.cloneTrack(*tt);
            nt->setGroupId(groupId);
            g->tracks.push_back(nt);
        } else
            g->tracks.push_back(tt);
    }
    std::vector<size_t> order;
    if (!EngineRuntime::mainAudioOrder(*g, order)) return false;
    rt_.publish(std::move(g));
    rt_.devices().recomputePdc();
    return true;
}

// --- multi-track sets (header multi-selection) -----------------------------
std::vector<std::shared_ptr<Track>> TrackOps::expandTrackSet(const int32_t* ids, int32_t n) const {
    std::vector<std::shared_ptr<Track>> out;
    if (!ids || n <= 0) return out;
    std::set<int32_t> want(ids, ids + n);
    // A track belongs when it or any ancestor group is in the set.
    auto inSet = [&](const Track& t) {
        if (want.count(t.id())) return true;
        for (int32_t a = t.groupId(), hops = 0; a >= 0 && hops < 64; ++hops) {
            if (want.count(a)) return true;
            auto p = rt_.findTrackAuthoring(a);
            a = p ? p->groupId() : -1;
        }
        return false;
    };
    for (auto& t : rt_.authoring_->tracks)
        if (inSet(*t)) out.push_back(t);
    return out;
}

// Deleting a return leaves a hole in the bus slots, but the renderer only runs buses
// 0..count-1 and addReturnTrack hands out slot `count` — so the survivors move down to
// 0..n-1 (in track order) and every send level follows its bus. Send lanes name their return by
// track id (specs/142), so only those of a deleted return change: they go.
// Changed tracks are cloned, never edited in place: the old graph is the undo snapshot.
void TrackOps::compactReturns(Graph& g) const {
    int32_t remap[kMaxReturns];
    std::fill(std::begin(remap), std::end(remap), -1);
    int32_t n = 0;
    for (auto& t : g.tracks) {
        if (t->type() != TrackType::Return) continue;
        const int32_t old = t->returnIndex();
        if (old >= 0 && old < kMaxReturns) remap[old] = n++;
    }
    const auto orphan = [&](const TrackLane& l) {
        return l.target == AutomationTarget::Send && std::none_of(g.tracks.begin(), g.tracks.end(), [&](const auto& t) {
            return t->type() == TrackType::Return && t->id() == l.returnId;
        });
    };
    for (auto& t : g.tracks) {
        int32_t newReturnIndex = t->returnIndex();
        if (t->type() == TrackType::Return) {
            const int32_t old = t->returnIndex();
            newReturnIndex = (old >= 0 && old < kMaxReturns) ? remap[old] : -1;
        }
        float sends[kMaxReturns] = {};
        for (int32_t b = 0; b < kMaxReturns; ++b)
            if (remap[b] >= 0) sends[remap[b]] = t->send(b);
        bool changed = newReturnIndex != t->returnIndex();
        for (int32_t b = 0; b < kMaxReturns; ++b)
            if (sends[b] != t->send(b)) changed = true;
        const bool anyOrphan = std::any_of(t->automation.begin(), t->automation.end(), orphan);
        if (!changed && !anyOrphan) continue;
        auto nt = rt_.cloneTrack(*t);
        nt->setReturnIndex(newReturnIndex);
        for (int32_t b = 0; b < kMaxReturns; ++b) nt->setSend(b, sends[b]);
        if (anyOrphan) {
            // Gestures and overrides address a lane by index: keep them on their own lane.
            std::vector<int32_t> laneMap;
            int32_t kept = 0;
            for (const auto& l : nt->automation) laneMap.push_back(orphan(l) ? -1 : kept++);
            const auto gone = [&](auto& ref) {
                if (ref.trackId != nt->id() || ref.laneIndex < 0 ||
                    ref.laneIndex >= static_cast<int32_t>(laneMap.size()))
                    return false;
                ref.laneIndex = laneMap[static_cast<size_t>(ref.laneIndex)];
                return ref.laneIndex < 0;
            };
            std::erase_if(rt_.activeWrites_, gone);
            std::erase_if(rt_.overrides_, gone);
            std::erase_if(nt->automation.write(), orphan);
        }
        t = std::move(nt);
    }
}

std::vector<int32_t> TrackOps::insertTrackClones(
    const std::vector<std::shared_ptr<Track>>& src, int32_t afterId, int32_t rootParent, bool keepParent) {
    std::map<int32_t, int32_t> remap; // source id -> copy id
    for (auto& s : src)
        if (s->type() != TrackType::Return) remap[s->id()] = rt_.nextTrackId_++;
    std::vector<std::shared_ptr<Track>> clones;
    std::vector<int32_t> newIds;
    ChainUids chains;
    for (auto& s : src) {
        if (s->type() == TrackType::Return) continue; // return-bus identity can't be duplicated
        auto nt = deepCloneTrack(*s, remap[s->id()], true, &chains);
        if (!nt) return {};
        AutomationOps::dropCopiedCables(*nt, remap);
        auto it = remap.find(s->groupId());
        nt->setGroupId(it != remap.end() ? it->second : keepParent ? s->groupId() : rootParent);
        if (auto output = remap.find(s->mainOutput()); output != remap.end()) nt->setMainOutput(output->second);
        std::vector<int32_t> midiSources;
        for (int32_t i = 0; i < s->midiSourceCount(); ++i) {
            const int32_t source = s->midiSourceAt(i);
            auto mapped = remap.find(source);
            midiSources.push_back(mapped == remap.end() ? source : mapped->second);
        }
        nt->setMidiSources(midiSources);
        // A copied track's send envelopes stay with their returns; those of a return deleted since go.
        const auto orphan = [&](const TrackLane& l) {
            return l.target == AutomationTarget::Send && trackReturnIndex(l.returnId) < 0;
        };
        if (std::any_of(nt->automation.begin(), nt->automation.end(), orphan))
            std::erase_if(nt->automation.write(), orphan);
        clones.push_back(nt);
        newIds.push_back(nt->id());
    }
    if (clones.empty()) return newIds;
    relinkCopiedCables(clones, chains);

    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *rt_.authoring_);
    g->tracks.reserve(rt_.authoring_->tracks.size() + clones.size());
    for (auto& t : rt_.authoring_->tracks) g->tracks.push_back(t);
    int32_t insertAt = -1;
    for (int32_t i = 0; i < static_cast<int32_t>(g->tracks.size()); ++i)
        if (g->tracks[static_cast<size_t>(i)]->id() == afterId &&
            g->tracks[static_cast<size_t>(i)]->type() != TrackType::Return) {
            insertAt = i + 1;
            break;
        }
    if (insertAt < 0) {
        // Append after the last non-return track so the copies sit with the regular tracks.
        insertAt = static_cast<int32_t>(g->tracks.size());
        for (int32_t i = 0; i < static_cast<int32_t>(g->tracks.size()); ++i)
            if (g->tracks[static_cast<size_t>(i)]->type() == TrackType::Return) {
                insertAt = i;
                break;
            }
    }
    g->tracks.insert(g->tracks.begin() + insertAt, clones.begin(), clones.end());
    std::vector<size_t> order;
    if (!EngineRuntime::mainAudioOrder(*g, order)) return {};
    rt_.publish(std::move(g));
    rt_.devices().recomputePdc();
    return newIds;
}

int32_t TrackOps::duplicateTracks(const int32_t* ids, int32_t n, int32_t* outIds, int32_t cap) {
    auto set = expandTrackSet(ids, n);
    set.erase(std::remove_if(set.begin(), set.end(),
                  [](const std::shared_ptr<Track>& t) { return t->type() == TrackType::Return; }),
        set.end());
    if (set.empty()) return -1;
    auto newIds = insertTrackClones(set, set.back()->id(), -1, /*keepParent*/ true);
    const int32_t count = static_cast<int32_t>(newIds.size());
    if (outIds)
        for (int32_t i = 0; i < count && i < cap; ++i) outIds[i] = newIds[static_cast<size_t>(i)];
    return count > 0 ? count : -1;
}

bool TrackOps::removeTracks(const int32_t* ids, int32_t n) {
    auto set = expandTrackSet(ids, n);
    if (set.empty()) return false;
    std::set<int32_t> drop;
    bool anyReturn = false;
    for (auto& t : set) {
        anyReturn |= t->type() == TrackType::Return;
        // Plugin windows shouldn't outlive the track (it survives in undo history, so only hide).
        if (t->instrument) t->instrument->closeEditor();
        for (auto& d : t->devices)
            if (d) d->closeEditor();
        drop.insert(t->id());
    }
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *rt_.authoring_);
    g->tracks.reserve(rt_.authoring_->tracks.size());
    for (auto& t : rt_.authoring_->tracks)
        if (!drop.count(t->id())) g->tracks.push_back(t);
    if (anyReturn) compactReturns(*g);
    rt_.publish(std::move(g));
    rt_.devices().recomputePdc();
    return true;
}

// --- track clipboard (copy/cut/paste) --------------------------------------
bool TrackOps::copyTrack(int32_t trackId) {
    return copyTracks(&trackId, 1);
}

bool TrackOps::copyTracks(const int32_t* ids, int32_t n) {
    auto set = expandTrackSet(ids, n);
    if (set.empty()) return false;
    std::vector<std::shared_ptr<Track>> clip;
    clip.reserve(set.size());
    ChainUids chains;
    for (const auto& t : set) {
        auto copy = deepCloneTrack(*t, t->id(), true, &chains); // source id kept for re-linking
        if (!copy) return false;
        clip.push_back(std::move(copy));
    }
    relinkCopiedCables(clip, chains);
    trackClipboard_ = std::move(clip);
    trackClipboardBpm_ = rt_.authoring_->flatLayoutBpm();
    return true;
}

void TrackOps::dropClipboardSendLanes() {
    const auto isSend = [](const TrackLane& l) { return l.target == AutomationTarget::Send; };
    for (auto& t : trackClipboard_) // our own copies, never in a graph
        if (std::any_of(t->automation.begin(), t->automation.end(), isSend))
            std::erase_if(t->automation.write(), isSend);
}

bool TrackOps::hasTrackClipboard() const {
    return !trackClipboard_.empty();
}

int32_t TrackOps::pasteTrack() {
    std::vector<int32_t> ids(trackClipboard_.size());
    int32_t n = pasteTracks(-1, ids.data(), static_cast<int32_t>(ids.size()));
    return n > 0 ? ids[0] : -1;
}

int32_t TrackOps::pasteTracks(int32_t afterTrackId, int32_t* outIds, int32_t cap) {
    if (trackClipboard_.empty()) return -1;
    // Land next to the anchor, in its group; without one, top-level (the source groups may be gone).
    int32_t parent = -1;
    auto anchor = rt_.findTrackAuthoring(afterTrackId);
    if (anchor && anchor->type() != TrackType::Return && anchor->id() != kMasterTrackId) parent = anchor->groupId();
    else
        afterTrackId = -1;
    auto copies = trackClipboard_;
    for (auto& t : copies) t = rt_.trackAtBpm(t, trackClipboardBpm_, rt_.authoring_->flatLayoutBpm());
    auto newIds = insertTrackClones(copies, afterTrackId, parent, /*keepParent*/ false);
    const int32_t count = static_cast<int32_t>(newIds.size());
    if (outIds)
        for (int32_t i = 0; i < count && i < cap; ++i) outIds[i] = newIds[static_cast<size_t>(i)];
    return count > 0 ? count : -1;
}

} // namespace nota::detail
