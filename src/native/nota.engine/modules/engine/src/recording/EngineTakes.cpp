// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Take lanes (specs/067): the passes of an Arrangement audio loop recording, kept on the track
// so they can be comped. Takes are graph data, so every edit here is a message-thread clone +
// republish (AR-5) and undo comes from the snapshot history. The comp is the track's ordinary
// clips; a section made from a take carries the take's id, which only the lanes' highlight and
// flatten read — the audio thread plays clips as always. A take and the sections still where
// it put them share one beat mapping (AudioTake::beatsPerFrame), re-placed on a tempo change
// so the comp stays one recording that meets frame to frame and the lanes keep matching it.

#include "core/EnginePrelude.h"
#include "clips/ClipOps.h"
#include "core/EngineRuntime.h"
#include "recording/RecordingOps.h"
#include "model/Track.h"
#include "model/Graph.h"
#include "core/TempoMap.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstddef>
#include <limits>
#include <vector>
#include <utility>
#include <string>
#include <memory>

namespace nota::detail {

namespace {

const AudioTake* findTake(const Track& t, int32_t takeId) {
    for (const auto& k : t.takes)
        if (k.id == takeId) return &k;
    return nullptr;
}

// A section still where its take put it starts where the take plays its first frame.
bool atTakePosition(const AudioClip& c, const AudioTake& k) {
    return std::abs(c.startBeat - k.beatAtFrame(c.sourceOffsetFrames)) < 1e-6;
}

// Timeline length (beats) of an unwarped clip at `spb` samples per beat. Matches playback.
double unwarpedLenBeats(const AudioClip& c, double spb, double devSR, const TempoMap* map) {
    if (!c.sample || spb <= 0.0 || devSR <= 0.0 || c.sample->sourceSampleRate <= 0.0) return 0.0;
    const double devFrames =
        static_cast<double>(c.effectiveLength()) * devSR / c.sample->sourceSampleRate / c.pitchRatio();
    return map ? map->beatAt(map->secondsAt(c.startBeat) + devFrames / devSR) - c.startBeat : devFrames / spb;
}

} // namespace

double EngineRuntime::beatsPerSourceFrame(double sampleRate) const {
    const double sr = sampleRate > 0.0 ? sampleRate : transport_.sampleRate();
    return sr > 0.0 && authoringBpm_ > 0.0 ? authoringBpm_ / 60.0 / sr : 0.0;
}

double EngineRuntime::authoringSamplesPerBeat() const {
    const double devSR = transport_.sampleRate();
    if (authoringBpm_ > 0.0 && devSR > 0.0) return devSR * 60.0 / authoringBpm_;
    return transport_.samplesPerBeat();
}

std::vector<uint8_t> RecordingOps::takeJoinEdges(const Track& t) const {
    const double devSR = rt_.transport_.sampleRate();
    const double spb = rt_.authoringSamplesPerBeat();
    constexpr double eps = 1e-6;
    const size_t n = t.clips.size();
    std::vector<uint8_t> off(n, 0);
    if (n < 2) return off;

    // One edge of an unwarped clip: where it sits, which clip, and the take group a take
    // section belongs to (-1 for none). Silent clips count: a join outlives deactivation.
    struct Edge {
        double at;
        size_t index;
        int32_t group;
    };
    std::vector<int32_t> groupOf(n, -1);
    if (!t.takes.empty()) {
        std::vector<std::pair<int32_t, int32_t>> ids; // take id -> group, sorted by id
        ids.reserve(t.takes.size());
        for (const auto& k : t.takes) ids.emplace_back(k.id, k.group);
        std::sort(ids.begin(), ids.end());
        for (size_t i = 0; i < n; ++i) {
            const int32_t id = t.clips[i].takeId;
            if (id == 0) continue;
            auto it = std::lower_bound(ids.begin(), ids.end(), std::make_pair(id, std::numeric_limits<int32_t>::min()));
            if (it != ids.end() && it->first == id) groupOf[i] = it->second;
        }
    }
    std::vector<Edge> heads, tails;
    heads.reserve(n);
    tails.reserve(n);
    for (size_t i = 0; i < n; ++i) {
        const AudioClip& c = t.clips[i];
        if (!c.sample || c.warpEnabled) continue;
        heads.push_back({c.startBeat, i, groupOf[i]});
        tails.push_back({c.startBeat + unwarpedLenBeats(c, spb, devSR, rt_.tempoMap()), i, groupOf[i]});
    }
    std::sort(heads.begin(), heads.end(), [](const Edge& a, const Edge& b) { return a.at < b.at; });

    // Each tail meets the heads that start where it ends. Two sections of one recording
    // join; so does a pair that already joined and still meets (flatten and delete clear
    // the take id, the clips that stay keep the join). A join plays at full level only
    // when both sides play: a silent clip leaves its neighbour's edge to fade.
    for (const Edge& tl : tails) {
        auto it =
            std::lower_bound(heads.begin(), heads.end(), tl.at - eps, [](const Edge& h, double v) { return h.at < v; });
        for (; it != heads.end() && it->at <= tl.at + eps; ++it) {
            if (it->index == tl.index) continue;
            const AudioClip& a = t.clips[tl.index];
            const AudioClip& b = t.clips[it->index];
            const bool sameTake = tl.group >= 0 && tl.group == it->group;
            const bool kept = (a.joinedEdges & 2) && (b.joinedEdges & 1);
            if (!sameTake && !kept) continue;
            off[tl.index] |= 2;
            off[it->index] |= 1;
            if (a.active && b.active) {
                off[tl.index] |= 8;
                off[it->index] |= 4;
            }
        }
    }
    return off;
}

bool RecordingOps::mayHaveTakeJoins(const Track& t) {
    for (const auto& c : t.clips)
        if (c.joinedEdges || !c.fadeHead || !c.fadeTail || (c.takeId != 0 && !c.warpEnabled)) return true;
    return false;
}

bool RecordingOps::settleTakeJoins(Track& nt) const {
    if (!mayHaveTakeJoins(nt)) return false;
    const auto off = takeJoinEdges(nt);
    auto& clipsW = nt.clips.write();
    bool changed = false;
    for (size_t i = 0; i < off.size(); ++i) {
        AudioClip& c = clipsW[i];
        const uint8_t joined = off[i] & 3;
        const bool head = !(off[i] & 4), tail = !(off[i] & 8);
        if (c.joinedEdges == joined && c.fadeHead == head && c.fadeTail == tail) continue;
        c.joinedEdges = joined;
        c.fadeHead = head;
        c.fadeTail = tail;
        changed = true;
    }
    return changed;
}

bool RecordingOps::takeJoinsSettled(const Track& t) const {
    if (!mayHaveTakeJoins(t)) return true;
    const auto off = takeJoinEdges(t);
    for (size_t i = 0; i < off.size(); ++i) {
        const AudioClip& c = t.clips[i];
        if (c.joinedEdges != (off[i] & 3) || c.fadeHead != !(off[i] & 4) || c.fadeTail != !(off[i] & 8)) return false;
    }
    return true;
}

void RecordingOps::keepAudioTakeStart(double bpmRatio) {
    if (rt_.audioRecording_ && !rt_.recordSessionAudio_ && !captureLoop_) rt_.audioRecordStartBeat_ *= bpmRatio;
}

void RecordingOps::placeTakesForTempo() {
    if (!rt_.authoring_) return;
    // A join outlives its takes (flatten, delete), and a tempo change moves the ends of the
    // unwarped clips that kept it: a track with no takes still needs its joins refreshed.
    const bool joins = rt_.nextTakeId_ > 0 || rt_.joinedEdgesRestored_;
    auto stale = [&](const Track& t) {
        for (const auto& k : t.takes)
            if (k.sample &&
                (k.tempoMap != rt_.authoring_->tempoMap ||
                    (!k.tempoMap && k.beatsPerFrame != rt_.beatsPerSourceFrame(k.sample->sourceSampleRate))))
                return true;
        return joins && mayHaveTakeJoins(t) && !takeJoinsSettled(t);
    };
    // Runs after every undo/redo: no new graph unless a take is off its tempo or a join no
    // longer matches where the clips end.
    if (std::none_of(
            rt_.authoring_->tracks.begin(), rt_.authoring_->tracks.end(), [&](const auto& t) { return stale(*t); }))
        return;
    bool any = false;
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *rt_.authoring_);
    g->tracks.reserve(rt_.authoring_->tracks.size());
    for (auto& t : rt_.authoring_->tracks) {
        if (!stale(*t)) {
            g->tracks.push_back(t);
            continue;
        }
        auto nt = rt_.cloneTrack(*t);
        // Warped sections already follow the tempo from where they start; moved ones stay put.
        for (auto& c : nt->clips.write()) {
            const AudioTake* k = c.takeId != 0 && !c.warpEnabled ? findTake(*nt, c.takeId) : nullptr;
            if (k && k->sample && atTakePosition(c, *k))
                c.startBeat =
                    rt_.tempoMap()
                        ? rt_.secondsToBeat(
                              rt_.beatToSeconds(k->originBeat) + c.sourceOffsetFrames / k->sample->sourceSampleRate)
                        : k->originBeat + c.sourceOffsetFrames * rt_.beatsPerSourceFrame(k->sample->sourceSampleRate);
        }
        for (auto& k : nt->takes.write())
            if (k.sample) {
                k.beatsPerFrame = rt_.beatsPerSourceFrame(k.sample->sourceSampleRate);
                k.tempoMap = rt_.authoring_->tempoMap;
            }
        g->tracks.push_back(std::move(nt)); // publishRaw settles joins on this clone
        any = true;
    }
    if (any) rt_.publishRaw(std::move(g));
}

int32_t RecordingOps::takeCount(int32_t trackId) const {
    auto t = rt_.findTrackAuthoring(trackId);
    return t ? static_cast<int32_t>(t->takes.size()) : 0;
}

bool RecordingOps::takeInfo(int32_t trackId, int32_t index, TakeInfo* out) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || !out || index < 0 || index >= static_cast<int32_t>(t->takes.size())) return false;
    const AudioTake& k = t->takes[static_cast<size_t>(index)];
    *out = TakeInfo{};
    out->id = k.id;
    out->number = k.number;
    out->group = k.group;
    out->originBeat = k.originBeat;
    out->startBeat = k.beatAtFrame(k.sourceOffsetFrames);
    out->lengthBeats = k.beatAtFrame(k.sourceOffsetFrames + static_cast<double>(k.lengthFrames)) - out->startBeat;
    out->sourceOffsetFrames = k.sourceOffsetFrames;
    out->lengthFrames = k.lengthFrames;
    out->sampleId = k.sample ? k.sample->id : 0;
    return true;
}

int32_t RecordingOps::takePeaks(int32_t trackId, int32_t index, float* outMinMax, int32_t maxPoints) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || !outMinMax || maxPoints <= 0 || index < 0 || index >= static_cast<int32_t>(t->takes.size())) return 0;
    const AudioTake& k = t->takes[static_cast<size_t>(index)];
    if (!k.sample || k.lengthFrames <= 0) return 0;
    const int64_t base = static_cast<int64_t>(k.sourceOffsetFrames);
    const int32_t buckets = static_cast<int32_t>(std::min<int64_t>(maxPoints, k.lengthFrames));
    const int64_t per = k.lengthFrames / buckets;
    for (int32_t b = 0; b < buckets; ++b) {
        const int64_t begin = base + b * per;
        float mn, mx;
        k.sample->displayLevels(begin, begin + per, mn, mx);
        outMinMax[b * 2] = mn;
        outMinMax[b * 2 + 1] = mx;
    }
    return buckets;
}

bool RecordingOps::compTake(int32_t trackId, int32_t takeId, double startBeat, double endBeat) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old) return false;
    const AudioTake* k = findTake(*old, takeId);
    if (!k || !k->sample) return false;
    const double bpf = k->beatsPerFrame;
    if (bpf <= 0.0) return false;
    // Whole frames of the take, clamped to what the pass recorded: sections from one
    // recording then meet frame to frame, so a comp has no gaps or overlaps at its seams.
    const double lo = k->sourceOffsetFrames, hi = k->sourceOffsetFrames + static_cast<double>(k->lengthFrames);
    const double f0 = std::clamp(std::round(k->frameAtBeat(std::min(startBeat, endBeat))), lo, hi);
    const double f1 = std::clamp(std::round(k->frameAtBeat(std::max(startBeat, endBeat))), lo, hi);
    if (f1 - f0 < 1.0) return false;

    auto nt = rt_.cloneTrack(*old);
    const double ns = k->beatAtFrame(f0), ne = k->beatAtFrame(f1);
    auto& clipsW = nt->clips.write();
    rt_.clips().overwriteAudioClipsInRange(clipsW, ns, ne, rt_.authoringSamplesPerBeat());
    AudioClip clip;
    clip.sample = k->sample;
    clip.startBeat = ns;
    clip.sourceOffsetFrames = f0;
    clip.lengthFrames = static_cast<int64_t>(f1 - f0);
    clip.takeId = k->id;
    clip.ara = k->ara;
    clipsW.push_back(std::move(clip));
    rt_.republishWithTrack(trackId, nt);
    return true;
}

bool RecordingOps::deleteTake(int32_t trackId, int32_t takeId) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || !findTake(*old, takeId)) return false;
    auto nt = rt_.cloneTrack(*old);
    auto& takesW = nt->takes.write();
    takesW.erase(
        std::remove_if(takesW.begin(), takesW.end(), [&](const AudioTake& k) { return k.id == takeId; }), takesW.end());
    for (auto& c : nt->clips.write())
        if (c.takeId == takeId) c.takeId = 0; // keeps playing, no longer a section of a take
    rt_.republishWithTrack(trackId, nt);
    return true;
}

bool RecordingOps::flattenTakes(int32_t trackId) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || old->takes.empty()) return false;
    auto nt = rt_.cloneTrack(*old);

    std::vector<int32_t> groups;
    for (const auto& k : nt->takes)
        if (std::find(groups.begin(), groups.end(), k.group) == groups.end()) groups.push_back(k.group);

    for (int32_t g : groups) {
        const AudioTake* first = nullptr;
        for (const auto& k : nt->takes)
            if (k.group == g && k.sample) {
                first = &k;
                break;
            }
        auto inGroup = [&](int32_t takeId) {
            for (const auto& k : nt->takes)
                if (k.id == takeId) return k.group == g;
            return false;
        };
        if (!first) continue;
        const SampleBuffer& ref = *first->sample;
        const double bpf = first->beatsPerFrame;
        const int64_t frames = ref.frames;
        const int32_t ch = ref.channels;

        // A section merges when it is still exactly where its take put it and plays its
        // frames as they are; anything else was edited into a clip of its own and stays one.
        auto plain = [&](const AudioClip& c) {
            if (!c.sample || c.sample->frames != frames || c.sample->channels != ch ||
                c.sample->sourceSampleRate != ref.sourceSampleRate)
                return false;
            if (!c.active || c.warpEnabled || c.reversed || c.pitchSemitones != 0.0f) return false;
            if (!c.volumeEnvelope.points.empty() || !c.panEnvelope.points.empty() || !c.adsr.isIdentity()) return false;
            const double off = std::round(c.sourceOffsetFrames);
            const int64_t len = c.effectiveLength();
            if (off < 0.0 || len <= 0 || static_cast<int64_t>(off) + len > frames) return false;
            return bpf > 0.0 && std::abs(c.startBeat - first->beatAtFrame(off)) < 1e-6;
        };

        std::vector<const AudioClip*> merged; // into `srcClips`, kept in place while assembling `kept`
        int64_t lo = frames, hi = 0;
        std::vector<AudioClip> kept;
        kept.reserve(nt->clips.size());
        auto& srcClips = nt->clips.write();
        for (auto& c : srcClips) {
            if (c.takeId == 0 || !inGroup(c.takeId)) {
                kept.push_back(std::move(c));
                continue;
            }
            if (!plain(c)) {
                c.takeId = 0;
                kept.push_back(std::move(c));
                continue;
            }
            const int64_t off = static_cast<int64_t>(std::round(c.sourceOffsetFrames));
            lo = std::min(lo, off);
            hi = std::max(hi, off + c.effectiveLength());
            merged.push_back(&c);
        }

        // Each section keeps the edge fades it played with, so the joins sound as the comp did.
        // A butt-joined take section has that shared edge off. Only where the merged clip's
        // own edge falls does its playback fade take over.
        std::vector<float> buf;
        if (hi > lo) buf.assign(static_cast<size_t>(frames) * static_cast<size_t>(ch), 0.0f);
        const double devSR = rt_.transport_.sampleRate();
        const double devPerFrame = devSR > 0.0 && ref.sourceSampleRate > 0.0 ? devSR / ref.sourceSampleRate : 0.0;
        for (const AudioClip* c : merged) {
            const int64_t off = static_cast<int64_t>(std::round(c->sourceOffsetFrames));
            const int64_t len = c->effectiveLength();
            const double devLen = static_cast<double>(len) * devPerFrame;
            const bool fadeIn = c->fadeHead && off != lo, fadeOut = c->fadeTail && off + len != hi;
            const float* src = c->sample->samples.data() + off * ch;
            float* dst = buf.data() + off * ch;
            for (int64_t j = 0; j < len; ++j) {
                const double into = static_cast<double>(j) * devPerFrame;
                const bool fade = into < devLen * 0.5 ? fadeIn : fadeOut;
                const float gain =
                    fade ? c->gain * static_cast<float>(audioClipEdgeGain(into, devLen, devSR)) : c->gain;
                for (int32_t m = 0; m < ch; ++m) dst[j * ch + m] += src[j * ch + m] * gain;
            }
        }
        nt->clips.replace(std::move(kept));
        if (hi > lo) {
            auto sb = std::make_shared<SampleBuffer>();
            sb->channels = ch;
            sb->frames = frames;
            sb->sourceSampleRate = ref.sourceSampleRate;
            sb->samples = std::move(buf);
            AudioClip clip;
            clip.sample = std::move(sb);
            clip.startBeat = first->beatAtFrame(static_cast<double>(lo));
            clip.sourceOffsetFrames = static_cast<double>(lo);
            clip.lengthFrames = hi - lo;
            // A neighbour that could not merge (reversed, moved, pitched) and joined this range
            // keeps that join. publishRaw would otherwise fade both new edges.
            const double mergedEnd = first->beatAtFrame(static_cast<double>(hi));
            for (const auto& kpt : nt->clips) {
                if (!kpt.sample || kpt.warpEnabled) continue;
                const double kEnd =
                    kpt.startBeat + unwarpedLenBeats(kpt, rt_.authoringSamplesPerBeat(), devSR, rt_.tempoMap());
                if ((kpt.joinedEdges & 2) && std::abs(kEnd - clip.startBeat) < 1e-6) clip.joinedEdges |= 1;
                if ((kpt.joinedEdges & 1) && std::abs(kpt.startBeat - mergedEnd) < 1e-6) clip.joinedEdges |= 2;
            }
            nt->clips.write().push_back(std::move(clip));
        }
        auto& takesW = nt->takes.write();
        takesW.erase(std::remove_if(takesW.begin(), takesW.end(), [&](const AudioTake& k) { return k.group == g; }),
            takesW.end());
    }
    rt_.republishWithTrack(trackId, nt);
    return true;
}

int32_t RecordingOps::clipTakeId(int32_t trackId, int32_t clipIndex) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->clips.size())) return 0;
    return t->clips[static_cast<size_t>(clipIndex)].takeId;
}

int32_t RecordingOps::restoreTake(int32_t trackId, const std::string& path, int32_t number, int32_t group,
    double originBeat, double sourceOffsetFrames, int64_t lengthFrames) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return -1;
    auto sample = decodeAudioFile(path);
    if (!sample || sample->empty()) return -1;
    auto nt = rt_.cloneTrack(*old);
    AudioTake k;
    k.sample = std::move(sample);
    k.id = ++rt_.nextTakeId_;
    k.number = number;
    k.group = group;
    rt_.nextTakeGroup_ = std::max(rt_.nextTakeGroup_, group);
    k.originBeat = originBeat;
    k.sourceOffsetFrames = std::clamp(sourceOffsetFrames, 0.0, static_cast<double>(k.sample->frames));
    k.lengthFrames =
        std::clamp<int64_t>(lengthFrames, 0, k.sample->frames - static_cast<int64_t>(k.sourceOffsetFrames));
    k.beatsPerFrame = rt_.beatsPerSourceFrame(k.sample->sourceSampleRate);
    k.tempoMap = rt_.authoring_->tempoMap;
    nt->takes.write().push_back(std::move(k));
    rt_.republishWithTrackRaw(trackId, nt);
    return rt_.nextTakeId_;
}

bool RecordingOps::setClipTakeId(int32_t trackId, int32_t clipIndex, int32_t takeId) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || clipIndex < 0 || clipIndex >= static_cast<int32_t>(old->clips.size())) return false;
    auto nt = rt_.cloneTrack(*old);
    AudioClip& c = nt->clips.write()[static_cast<size_t>(clipIndex)];
    c.takeId = takeId;
    // A reopened comp section decodes its own copy of the take's file: share the take's buffer
    // instead, as a freshly recorded comp does.
    if (const AudioTake* k = findTake(*nt, takeId);
        k && k->sample && c.sample && c.sample != k->sample && c.sample->frames == k->sample->frames &&
        c.sample->channels == k->sample->channels && c.sample->sourceSampleRate == k->sample->sourceSampleRate)
        c.sample = k->sample;
    rt_.republishWithTrackRaw(trackId, nt);
    return true;
}

int32_t RecordingOps::clipJoinedEdges(int32_t trackId, int32_t clipIndex) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->clips.size())) return 0;
    const AudioClip& c = t->clips[static_cast<size_t>(clipIndex)];
    return c.joinedEdges;
}

bool RecordingOps::restoreJoinedEdges(int32_t trackId, const int32_t* edges, int32_t count) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || count < 0 || (count > 0 && !edges)) return false;
    auto nt = rt_.cloneTrack(*old);
    const size_t n = std::min(nt->clips.size(), static_cast<size_t>(count));
    auto& clipsW = nt->clips.write();
    for (size_t i = 0; i < n; ++i) {
        if (edges[i] & 3) rt_.joinedEdgesRestored_ = true;
        clipsW[i].joinedEdges = static_cast<uint8_t>(edges[i] & 3);
    }
    rt_.republishWithTrackRaw(trackId, nt); // publishRaw keeps the pairs that still meet
    return true;
}

bool RecordingOps::takeRecordTest(int32_t trackId, const float* interleavedStereo, int32_t frames, double startBeat) {
    return takeRecordTestImpl(trackId, interleavedStereo, 2, frames, startBeat, 0, 2);
}

bool RecordingOps::takeRecordTestN(
    int32_t trackId, const float* interleaved, int32_t channels, int32_t frames, double startBeat) {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || t->type() != TrackType::Audio) return false;
    return takeRecordTestImpl(trackId, interleaved, channels, frames, startBeat, t->inputFirst(), t->inputWidth());
}

bool RecordingOps::takeRecordTestImpl(int32_t trackId, const float* interleaved, int32_t channels, int32_t frames,
    double startBeat, int32_t first, int32_t width) {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || t->type() != TrackType::Audio || !interleaved || channels <= 0 || frames <= 0 || rt_.audioRecording_)
        return false;
    const size_t before = t->takes.size();
    beginTestLane(trackId, first, width);
    rt_.inputDroppedFrames_.store(0, std::memory_order_relaxed);
    rt_.audioRecordStartBeat_ = startBeat;
    audioRecordSampleRate_ = rt_.transport_.sampleRate();
    audioRecordLatencyFrames_ = 0;
    beginCaptureLayout();
    rt_.audioRecording_ = true;
    constexpr int32_t kChunk = 1024; // well inside the capture ring, drained like poll() would
    for (int32_t at = 0; at < frames; at += kChunk) {
        // The take's playhead as a rolling transport would have it (the loop-on-mid-take check).
        const double spb = rt_.transport_.samplesPerBeat();
        takeBeatOverride_ = spb > 0.0 ? startBeat + at / spb : startBeat;
        pushInputFramesForTestN(interleaved + static_cast<size_t>(at) * static_cast<size_t>(channels),
            std::min(kChunk, frames - at), channels);
        drainInputQueue();
    }
    takeBeatOverride_ = std::numeric_limits<double>::quiet_NaN(); // later takes read the transport
    stopAudioRecording();
    auto nt = rt_.findTrackAuthoring(trackId);
    return nt && (nt->takes.size() > before || !nt->clips.empty());
}

// Tests (specs/086): one take on every armed audio track through the real lane set-up — picks,
// skips, layout — fed `channels`-wide device frames, drained and stopped like poll() would.
// The take starts at start_beat with the transport treated as rolling. Returns the lanes.
// With disarmAtFrame >= 0, disarmTrackId is disarmed once that many frames are in (it leaves mid-take).
int32_t RecordingOps::takeRecordTestArmed(const float* interleaved, int32_t channels, int32_t frames, double startBeat,
    int32_t disarmTrackId, int32_t disarmAtFrame) {
    if (!interleaved || channels <= 0 || frames <= 0 || rt_.audioRecording_ || !rt_.authoring_) return 0;
    std::vector<int32_t> ids;
    for (auto& t : rt_.authoring_->tracks)
        if (t->armActs() && t->type() == TrackType::Audio) ids.push_back(t->id());
    inputTestMode_ = true; // never open a real device
    takeStartOverride_ = startBeat;
    takePlayingOverride_ = 1;
    const bool ok = startAudioRecordingLanes(ids);
    takeStartOverride_ = std::numeric_limits<double>::quiet_NaN();
    takePlayingOverride_ = -1;
    if (!ok) return 0;
    audioRecordSampleRate_ = rt_.transport_.sampleRate() > 0 ? rt_.transport_.sampleRate() : 48000.0;
    audioRecordLatencyFrames_ = 0;
    recordReturnBeat_ = startBeat;
    recordStartedTransport_ = false;
    const int32_t lanes = static_cast<int32_t>(rt_.captureLanes_.size());
    constexpr int32_t kChunk = 1024;
    for (int32_t at = 0; at < frames; at += kChunk) {
        if (disarmAtFrame >= 0 && at >= disarmAtFrame) {
            setTrackArmed(disarmTrackId, false);
            disarmAtFrame = -1;
        }
        // The take's playhead as a rolling transport would have it (the loop-on-mid-take check).
        const double spb = rt_.transport_.samplesPerBeat();
        takeBeatOverride_ = spb > 0.0 ? startBeat + at / spb : startBeat;
        pushInputFramesForTestN(interleaved + static_cast<size_t>(at) * static_cast<size_t>(channels),
            std::min(kChunk, frames - at), channels);
        drainInputQueue();
    }
    takeBeatOverride_ = std::numeric_limits<double>::quiet_NaN();
    stopAudioRecording();
    return lanes;
}

} // namespace nota::detail
