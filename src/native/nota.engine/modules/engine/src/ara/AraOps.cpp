// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "ara/AraOps.h"

#include "ara/AraClipGeometry.h"
#include "core/EngineRuntime.h"
#include "core/MeterMap.h"
#include "core/TempoMap.h"
#include "model/Graph.h"
#include "model/Track.h"
#include "nota/dsp/AraContracts.h"
#include "nota/dsp/Device.h"
#include "nota/engine/ModelTypes.h"

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <functional>
#include <map>
#include <memory>
#include <utility>
#include <vector>

namespace nota::detail {

using dsp::AraClipState;
using dsp::AraVersion;
using dsp::IAraPlayer;

namespace {

IAraPlayer* playerOf(const Track& t) noexcept {
    if (t.type() != TrackType::Audio) return nullptr;
    for (const auto& d : t.devices)
        if (d)
            if (auto* p = d->araPlayer(); p != nullptr) return p;
    return nullptr;
}

const Track* trackById(const Graph& g, int32_t id) {
    for (const auto& t : g.tracks)
        if (t && t->id() == id) return t.get();
    return nullptr;
}

bool sharesGround(const AraSpan& a, const AraSpan& b, double rate) {
    // Parts that meet may overlap by a rounding or a tiny crossfade, but not by most of one of them.
    constexpr double kSeconds = 0.02;
    const double shorter = std::min(a.end - a.begin, b.end - b.begin);
    return std::min(a.end, b.end) - std::max(a.begin, b.begin) > std::min(kSeconds * rate, shorter * 0.5);
}

// Whether `b` plays on where `a` stops: cut only by a warp marker or a tempo change, not a loop's next round.
bool playsOn(const dsp::AraRegion& a, const dsp::AraRegion& b, double rate) {
    return std::abs(a.songStart + a.songLength - b.songStart) < 1e-3 &&
           std::abs(a.sourceStart + a.sourceLength - b.sourceStart) < 2.0 / rate;
}

const AudioClip* clipAt(const Track* t, int32_t index) {
    if (t == nullptr || index < 0 || index >= static_cast<int32_t>(t->clips.size())) return nullptr;
    return &t->clips[static_cast<size_t>(index)];
}

} // namespace

dsp::Device* araPlayingDevice(const Track& t) noexcept {
    if (t.type() != TrackType::Audio) return nullptr;
    for (const auto& d : t.devices)
        if (d && !d->bypassed())
            if (const auto* p = d->araPlayer(); p != nullptr && p->playsClips()) return d.get();
    return nullptr;
}

struct AraOps::Links {
    std::vector<std::shared_ptr<AraVersion>> clips;                     // one for each clip, null = none
    std::vector<std::pair<int32_t, std::shared_ptr<AraVersion>>> takes; // by take id
};

IAraPlayer* AraOps::playerById(uint64_t id) const {
    if (id != 0 && rt_.authoring_)
        for (const auto& t : rt_.authoring_->tracks)
            if (t)
                if (auto* p = playerOf(*t); p != nullptr && p->playerId() == id) return p;
    return nullptr;
}

std::shared_ptr<const dsp::AraAudio> AraOps::audioFor(const AudioClip& clip) {
    std::erase_if(audio_, [](const auto& w) { return w.expired(); });
    for (const auto& w : audio_)
        if (auto a = w.lock(); a && araAudioFits(*a, clip)) return a;
    auto made = makeAraAudio(clip);
    if (made) audio_.push_back(made);
    return made;
}

std::shared_ptr<AraVersion> AraOps::versionFor(
    const AudioClip& clip, std::shared_ptr<const dsp::AraAudio> audio, IAraPlayer& player) {
    const auto& was = clip.ara;
    const auto known = [&](int32_t id) {
        auto v = player.findVersion(id, *audio);
        return v ? v : std::make_shared<AraVersion>(id, player.playerId(), audio);
    };
    if (!was) return std::make_shared<AraVersion>(++nextVersion_, player.playerId(), audio);
    if (was->owner == player.playerId() && was->audio && was->audio->id() == audio->id()) {
        auto v = player.findVersion(was->id, *audio);
        return v ? v : was;
    }
    // Turned round or transposed: the plug-in has another version of it under the same id. Read from a
    // project, or on a copy of a track: the edits came with the plug-in's state.
    if (was->owner == player.playerId() || was->owner == 0 || player.hasStoredEdits(was->id) ||
        player.findVersion(was->id, *audio))
        return known(was->id);
    // Moved here from another track: it brings its edits when that one has the same plug-in.
    const int32_t id = ++nextVersion_;
    if (auto* from = playerById(was->owner); from != nullptr && from != &player) player.adoptEdits(id, *from, *was);
    return std::make_shared<AraVersion>(id, player.playerId(), audio);
}

AraOps::Links AraOps::planLinks(const Track& t, const Track* before, IAraPlayer& player) {
    Links links;
    links.clips.resize(t.clips.size());
    struct Use {
        std::shared_ptr<AraVersion> version;
        std::vector<AraSpan> spans;
        const AraVersion* copyOf = nullptr;
    };
    std::vector<Use> uses;
    const auto stayed = [&](const AudioClip& c) {
        return before != nullptr && c.ara &&
               std::any_of(before->clips.begin(), before->clips.end(), [&](const AudioClip& o) {
                   return o.ara == c.ara && o.startBeat == c.startBeat &&
                          o.sourceOffsetFrames == c.sourceOffsetFrames && o.warpPlayStart == c.warpPlayStart;
               });
    };
    const auto free = [](const Use& u, const AraSpan& span) {
        return std::none_of(u.spans.begin(), u.spans.end(),
            [&](const AraSpan& s) { return sharesGround(s, span, u.version->audio->sampleRate()); });
    };
    const auto settle = [&](size_t i) {
        const AudioClip& c = t.clips[i];
        auto audio = audioFor(c);
        if (!audio) return;
        AudioClip linked = c;
        if (!linked.ara && c.takeId != 0)
            for (const auto& k : t.takes)
                if (k.id == c.takeId) linked.ara = k.ara;
        auto version = versionFor(linked, audio, player);
        // Two clips that brought the same id from a project or another plug-in must end on one object.
        for (const auto& u : uses)
            if (u.version->id == version->id && u.version->audio->id() == version->audio->id()) version = u.version;
        const AraSpan span = araSourceSpan(c);
        auto use = std::find_if(uses.begin(), uses.end(),
            [&](const Use& u) { return (u.version == version || u.copyOf == version.get()) && free(u, span); });
        if (use == uses.end()) {
            const bool taken =
                std::any_of(uses.begin(), uses.end(), [&](const Use& u) { return u.version == version; });
            Use fresh{version, {}, nullptr};
            if (taken) { // a copy: edited on its own from here on
                fresh.version = std::make_shared<AraVersion>(++nextVersion_, player.playerId(), audio);
                fresh.version->startsFrom = version;
                fresh.copyOf = version.get();
            }
            use = uses.insert(uses.end(), std::move(fresh));
        }
        use->spans.push_back(span);
        links.clips[i] = use->version;
        if (c.takeId != 0) links.takes.emplace_back(c.takeId, use->version);
    };
    std::vector<size_t> later;
    for (size_t i = 0; i < t.clips.size(); ++i) {
        if (stayed(t.clips[i])) settle(i);
        else
            later.push_back(i);
    }
    for (const size_t i : later) settle(i);
    return links;
}

void AraOps::settleLinks(std::shared_ptr<Graph>& g, bool restored, const std::function<void()>& own) {
    if (!used() || !g) return;
    for (size_t i = 0; i < g->tracks.size(); ++i) {
        const auto t = g->tracks[i];
        if (!t || t->type() != TrackType::Audio) continue;
        auto* player = playerOf(*t);
        if (player == nullptr) continue;
        const Track* before = rt_.authoring_ ? trackById(*rt_.authoring_, t->id()) : nullptr;
        if (before == t.get()) continue; // the audio thread's
        const Links links = planLinks(*t, before, *player);
        bool same = true;
        for (size_t c = 0; c < links.clips.size() && same; ++c) same = t->clips[c].ara == links.clips[c];
        for (const auto& [id, version] : links.takes)
            for (const auto& k : t->takes) same = same && (k.id != id || k.ara == version);
        if (same) continue;
        auto target = t;
        if (restored) { // a render may still be walking it
            target = rt_.cloneTrack(*t);
            own();
            g->tracks[i] = target;
            g->routingPlan.reset();
        }
        auto& clips = target->clips.write();
        for (size_t c = 0; c < links.clips.size(); ++c) clips[c].ara = links.clips[c];
        if (!links.takes.empty()) {
            auto& takes = target->takes.write();
            for (auto& k : takes)
                for (const auto& [id, version] : links.takes)
                    if (k.id == id) k.ara = version;
        }
    }
}

void AraOps::arrangeTrack(const Graph& g, const std::shared_ptr<Track>& t) {
    auto* player = playerOf(*t);
    if (player == nullptr) return;
    const double bpm = g.tempoMap ? 0.0 : rt_.authoringBpm_;
    auto& last = arranged_[t->id()];
    if (last.track.lock() == t && last.tempo == g.tempoMap.get() && last.meter == g.meterMap.get() && last.bpm == bpm &&
        last.numerator == rt_.authoringTsNum_ && last.denominator == rt_.authoringTsDenom_ &&
        last.document == player->documentId())
        return;
    last = {
        t, g.tempoMap.get(), g.meterMap.get(), bpm, rt_.authoringTsNum_, rt_.authoringTsDenom_, player->documentId()};

    dsp::AraArrangement a;
    char name[256] = {};
    rt_.clips().trackName(t->id(), name, static_cast<int32_t>(sizeof name));
    a.trackName = name;
    std::vector<double> tempoBeats;
    if (g.tempoMap) {
        for (const auto& n : g.tempoMap->nodes) {
            a.tempo.push_back({n.seconds, n.beat});
            tempoBeats.push_back(n.beat);
        }
        const double end = g.tempoMap->nodes.back().beat + 1.0;
        a.tempo.push_back({g.tempoMap->secondsAt(end), end});
    } else {
        a.tempo = {{0.0, 0.0}, {60.0 / bpm, 1.0}};
    }
    if (g.meterMap)
        for (const auto& r : g.meterMap->regions())
            a.meter.push_back({r.marker.numerator, r.marker.denominator, r.startBeat});
    else
        a.meter.push_back({rt_.authoringTsNum_, rt_.authoringTsDenom_, 0.0});

    const BeatClock secondsAt = [&g, bpm](double beat) {
        return g.tempoMap ? g.tempoMap->secondsAt(beat) : beat * 60.0 / bpm;
    };
    for (const auto& c : t->clips) {
        if (!c.ara || !c.ara->audio || c.ara->owner != player->playerId()) continue;
        if (c.ara->startsFrom) a.copies.push_back(c.ara);
        if (c.active) appendAraRegions(c, c.ara, player->canStretch(), secondsAt, tempoBeats, a.regions);
    }
    player->arrange(a);
    latencyChanged_ = true;
    ++revision_;
}

void AraOps::arrange(const Graph& g) {
    if (!used()) return;
    for (const auto& t : g.tracks)
        if (t && t->type() == TrackType::Audio) arrangeTrack(g, t);
}

dsp::Device* AraOps::chosenDevice(const Track& t) noexcept {
    if (t.type() != TrackType::Audio || t.id() == kMasterTrackId) return nullptr;
    for (const auto& d : t.devices)
        if (d && d->araCapable()) return d.get();
    return nullptr;
}

void AraOps::chooseDevices() {
    if (!rt_.authoring_) return;
    for (const auto& t : rt_.authoring_->tracks) {
        auto* d = t ? chosenDevice(*t) : nullptr;
        if (d == nullptr) continue;
        d->setAraWanted(true);
        used_.store(true, std::memory_order_relaxed);
    }
}

int32_t AraOps::service() {
    if (!used() || !rt_.authoring_ || rt_.offlineRenderActive_) return revision_;
    std::vector<int32_t> unlinked;
    for (const auto& t : rt_.authoring_->tracks) {
        if (!t) continue;
        auto* player = playerOf(*t);
        if (player == nullptr) continue;
        // Its plug-in finished loading after the clips came.
        if (std::any_of(t->clips.begin(), t->clips.end(), [&](const AudioClip& c) {
                return c.sample && !c.sample->empty() &&
                       (!c.ara || c.ara->owner != player->playerId() || !c.ara->audio);
            }))
            unlinked.push_back(t->id());
    }
    for (const int32_t id : unlinked)
        if (const auto t = rt_.findTrackAuthoring(id)) rt_.republishWithTrackRaw(id, rt_.cloneTrack(*t));
    const auto g = rt_.authoring_;
    arrange(*g); // a tempo or a plug-in that changed without an edit
    for (const auto& t : g->tracks) {
        auto* player = t ? playerOf(*t) : nullptr;
        if (player == nullptr) continue;
        if (player->service()) ++revision_;
        takeTransportRequests(*player);
    }
    if (std::exchange(latencyChanged_, false)) rt_.devices().recomputePdc();
    return revision_;
}

void AraOps::takeTransportRequests(IAraPlayer& player) {
    using Kind = dsp::AraTransportRequest::Kind;
    for (auto r = player.takeTransportRequest(); r.kind != Kind::None; r = player.takeTransportRequest()) {
        if (r.kind == Kind::Start) rt_.transportPlay();
        else if (r.kind == Kind::Stop)
            rt_.transportStop();
        else if (std::isfinite(r.seconds))
            rt_.seekBeats(std::max(0.0, rt_.secondsToBeat(r.seconds)));
    }
}

int32_t AraOps::deviceIndex(int32_t trackId) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    if (!t || t->type() != TrackType::Audio) return -1;
    for (size_t i = 0; i < t->devices.size(); ++i)
        if (t->devices[i] && t->devices[i]->araPlayer() != nullptr) return static_cast<int32_t>(i);
    return -1;
}

engine::AraDeviceInfo AraOps::deviceInfo(int32_t trackId, int32_t deviceIndex) const {
    engine::AraDeviceInfo info;
    const auto t = rt_.findTrackAuthoring(trackId);
    if (!t || deviceIndex < 0 || deviceIndex >= static_cast<int32_t>(t->devices.size())) return info;
    const auto& d = t->devices[static_cast<size_t>(deviceIndex)];
    if (!d) return info;
    info.capable = d->araCapable();
    auto* p = d->araPlayer();
    if (p == nullptr) return info;
    info.hasDocument = true;
    info.playsClips = p->playsClips();
    info.canStretch = p->canStretch();
    info.sharesNotes = p->sharesNotes();
    info.editsUnsaved = p->editsUnsaved();
    for (const auto& c : t->clips) {
        if (!c.ara || c.ara->owner != p->playerId()) continue;
        ++info.clips;
        if (c.active && c.ara->state.load(std::memory_order_relaxed) == AraClipState::Analysing) ++info.analysing;
    }
    return info;
}

engine::AraClipInfo AraOps::clipInfo(int32_t trackId, int32_t clipIndex) const {
    engine::AraClipInfo info;
    const auto t = rt_.findTrackAuthoring(trackId);
    const auto* c = clipAt(t.get(), clipIndex);
    if (c == nullptr || !c->ara) return info;
    info.version = c->ara->id;
    auto* p = playerOf(*t);
    if (p == nullptr || c->ara->owner != p->playerId()) return info;
    info.progress = c->ara->progress.load(std::memory_order_relaxed);
    info.state = c->active && araCanPlay(*c) ? static_cast<int32_t>(c->ara->state.load(std::memory_order_relaxed)) : 0;
    info.stretches = c->warpEnabled && p->playsClips() && p->canStretch();
    info.plays = araPlayingDevice(*t) != nullptr;
    return info;
}

int32_t AraOps::pendingClips() const {
    int32_t n = 0;
    if (used() && rt_.authoring_)
        for (const auto& t : rt_.authoring_->tracks)
            if (t && !t->off && !t->frozen() && araPlayingDevice(*t) != nullptr) n += playerOf(*t)->pendingAnalyses();
    return n;
}

bool AraOps::showClip(int32_t trackId, int32_t clipIndex) {
    const auto t = rt_.findTrackAuthoring(trackId);
    const auto* c = clipAt(t.get(), clipIndex);
    auto* p = c != nullptr ? playerOf(*t) : nullptr;
    if (p == nullptr || !c->ara || c->ara->owner != p->playerId()) return false;
    const double start = rt_.beatToSeconds(c->startBeat);
    p->showVersion(*c->ara, start, start + araSourceSpan(*c).end / c->ara->audio->sampleRate() + 0.001);
    return true;
}

std::vector<engine::AraClipNote> AraOps::clipNotes(int32_t trackId, int32_t clipIndex) const {
    std::vector<engine::AraClipNote> out;
    const auto t = rt_.findTrackAuthoring(trackId);
    const auto* c = clipAt(t.get(), clipIndex);
    auto* p = c != nullptr ? playerOf(*t) : nullptr;
    if (p == nullptr || !c->ara || c->ara->owner != p->playerId()) return out;
    std::vector<dsp::AraRegion> regions;
    std::vector<double> tempoBeats;
    if (const auto* map = rt_.tempoMap())
        for (const auto& n : map->nodes) tempoBeats.push_back(n.beat);
    appendAraRegions(
        *c, c->ara, p->canStretch(), [this](double b) { return rt_.beatToSeconds(b); }, tempoBeats, regions);
    std::vector<size_t> held; // the notes in `out` that go on past the last region
    for (size_t i = 0; i < regions.size(); ++i) {
        const auto& r = regions[i];
        if (i > 0 && !playsOn(regions[i - 1], r, c->ara->audio->sampleRate())) held.clear();
        std::vector<size_t> goOn;
        for (const auto& n : p->notes(*c->ara, r.songStart, r.songStart + r.songLength)) {
            const double start = rt_.secondsToBeat(n.startSeconds) - c->startBeat;
            const double end = rt_.secondsToBeat(n.startSeconds + n.lengthSeconds) - c->startBeat;
            if (end <= start) continue;
            size_t at = out.size();
            const auto begun = !n.cutAtStart ? held.end() : std::find_if(held.begin(), held.end(), [&](size_t h) {
                return out[h].pitch == n.pitch;
            });
            if (begun != held.end()) {
                at = *begun;
                held.erase(begun);
                out[at].lengthBeats = end - out[at].startBeat;
            } else {
                out.push_back({start, end - start, n.pitch, n.velocity});
            }
            if (n.cutAtEnd) goOn.push_back(at);
        }
        held = std::move(goOn);
    }
    return out;
}

int32_t AraOps::clipVersion(int32_t trackId, int32_t clipIndex) const {
    const auto t = rt_.findTrackAuthoring(trackId);
    const auto* c = clipAt(t.get(), clipIndex);
    return c != nullptr && c->ara ? c->ara->id : 0;
}

int32_t AraOps::takeVersion(int32_t trackId, int32_t takeId) const {
    if (const auto t = rt_.findTrackAuthoring(trackId))
        for (const auto& k : t->takes)
            if (k.id == takeId && k.ara) return k.ara->id;
    return 0;
}

bool AraOps::restoreClipVersion(int32_t trackId, int32_t clipIndex, int32_t version) {
    const auto t = rt_.findTrackAuthoring(trackId);
    if (version <= 0 || clipAt(t.get(), clipIndex) == nullptr) return false;
    nextVersion_ = std::max(nextVersion_, version);
    auto fresh = rt_.cloneTrack(*t);
    fresh->clips.write()[static_cast<size_t>(clipIndex)].ara = std::make_shared<AraVersion>(version, 0, nullptr);
    rt_.republishWithTrackRaw(trackId, std::move(fresh));
    return true;
}

bool AraOps::restoreTakeVersion(int32_t trackId, int32_t takeId, int32_t version) {
    const auto t = rt_.findTrackAuthoring(trackId);
    if (version <= 0 || !t) return false;
    auto fresh = rt_.cloneTrack(*t);
    for (auto& k : fresh->takes.write())
        if (k.id == takeId) {
            nextVersion_ = std::max(nextVersion_, version);
            k.ara = std::make_shared<AraVersion>(version, 0, nullptr);
            rt_.republishWithTrackRaw(trackId, std::move(fresh));
            return true;
        }
    return false;
}

} // namespace nota::detail
