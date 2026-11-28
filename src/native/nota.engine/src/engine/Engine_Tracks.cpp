// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Engine — tracks, mixer strips, send/return buses, arrangement clips (geometry + move/trim/split/duplicate/delete), MIDI clips & notes, and audio-clip/sample persistence.

#include "Engine.h"
#include "media/AudioFile.h"
#include "bridge/PluginHostBridge.h"
#include "devices/racks/RackCore.h"
#include "devices/instruments/Sampler.h"
#include "devices/instruments/Mosaic.h"
#include "devices/instruments/GrainSynth.h"
#include "devices/instruments/RhythmMachine.h"
#include "media/TempoDetect.h"
#include "media/WarpStream.h"

#include <algorithm>
#include <cstring>
#include <cmath>
#include <limits>
#include <map>
#include <set>
#include <type_traits>

namespace nota {

// --- audio persistence (M7-6b) ---------------------------------------------
std::shared_ptr<SampleBuffer> Engine::findSampleById(int64_t sampleId) const {
    if (sampleId <= 0) return nullptr;
    for (auto& t : authoring_->tracks) {
        for (auto& c : t->clips)
            if (c.sample && c.sample->id == sampleId) return c.sample;
        for (auto& k : t->takes)
            if (k.sample && k.sample->id == sampleId) return k.sample;
        for (auto& sl : t->sessionSlots)
            if (sl.audio.sample && sl.audio.sample->id == sampleId) return sl.audio.sample;
        if (auto* smp = dynamic_cast<Sampler*>(t->instrument.get()))
            if (smp->sample() && smp->sample()->id == sampleId) return smp->sample();
        if (auto* gr = dynamic_cast<GrainSynth*>(t->instrument.get()))
            if (gr->sample() && gr->sample()->id == sampleId) return gr->sample();
        // Nota Mosaic's zones (the editor's waveform; never bundled — they are referenced).
        if (auto* mo = dynamic_cast<Mosaic*>(t->instrument.get()))
            for (auto& b : mo->samples())
                if (b->id == sampleId) return b;
        // Nota Rhythm per-voice one-shots.
        if (auto* rh = dynamic_cast<RhythmMachine*>(t->instrument.get()))
            for (int v = 0; v < RhythmMachine::kVoices; ++v)
                if (auto b = rh->voiceSampleBuf(v))
                    if (b->id == sampleId) return b;
        // Samplers and Mosaics in a rack's chains (Drum Rack pads / Instrument Rack chains), and
        // in the pads of a Drum Rack nested in a chain (specs/041).
        if (auto b = chainSampleById(dynamic_cast<RackCore*>(t->instrument.get()), sampleId, 0)) return b;
    }
    return nullptr;
}

std::shared_ptr<SampleBuffer> Engine::chainSampleById(const RackCore* rack, int64_t sampleId, int depth) {
    if (!rack || depth > 1) return nullptr;
    for (int32_t c = 0; c < rack->chainCount(); ++c) {
        Instrument* inst = rack->chainInstrument(c);
        if (auto* smp = dynamic_cast<Sampler*>(inst))
            if (smp->sample() && smp->sample()->id == sampleId) return smp->sample();
        if (auto* mo = dynamic_cast<Mosaic*>(inst))
            for (auto& b : mo->samples())
                if (b->id == sampleId) return b;
        if (auto b = chainSampleById(dynamic_cast<RackCore*>(inst), sampleId, depth + 1)) return b;
    }
    return nullptr;
}

bool Engine::audioClipInfo(int32_t trackId, int32_t clipIndex, NotaAudioClipInfo* out) const {
    if (!out) return false;
    auto t = findTrackAuthoring(trackId);
    if (!t || t->type() != TrackType::Audio) return false;
    if (!audioClipRef(*t, clipIndex)) return false;
    const AudioClip& c = (*audioClipRef(*t, clipIndex));
    out->start_beat = c.startBeat;
    out->source_offset_frames = c.sourceOffsetFrames;
    out->length_frames = c.lengthFrames;
    out->gain = c.gain;
    out->sample_id = c.sample ? c.sample->id : 0;
    out->pitch_semitones = c.pitchSemitones;
    out->warp_enabled = c.warpEnabled ? 1 : 0;
    out->warp_mode = static_cast<int32_t>(c.warpMode);
    out->warp_beats = c.warpBeats;
    out->warp_play_start = c.warpPlayStart;
    out->warp_play_end = c.warpPlayEnd;
    out->reversed = c.reversed ? 1 : 0;
    return true;
}

int32_t Engine::getRetainedAudioTiming(int32_t trackId, int32_t clipIndex, NotaRetainedAudioTiming& out,
    NotaAutomationPoint* points, int32_t cap) const {
    const auto track = findTrackAuthoring(trackId);
    const auto* clip = track && clipIndex >= 0 ? audioClipRef(*track, clipIndex) : nullptr;
    if (!clip || !clip->retainedTiming || cap < 0) return -1;
    const auto& timing = *clip->retainedTiming;
    out = {timing.originalStartBeat, timing.flatBpm, timing.startSeconds, timing.endSeconds};
    if (!timing.map) return 0;
    int32_t count = 0;
    auto append = [&](double beat, double bpm, float curve) {
        if (points && count < cap) points[count] = {beat, static_cast<float>(bpm), curve};
        ++count;
    };
    for (const auto& point : timing.map->points) {
        if (point.incomingBpm != point.bpm) append(point.beat, point.incomingBpm, 0);
        append(point.beat, point.bpm, point.curve);
    }
    return points ? std::min(count, cap) : count;
}

bool Engine::restoreRetainedAudioTiming(int32_t trackId, int32_t clipIndex, const NotaRetainedAudioTiming& timing,
    const NotaAutomationPoint* points, int32_t count) {
    const auto track = findTrackAuthoring(trackId);
    const auto* clip = track && clipIndex >= 0 ? audioClipRef(*track, clipIndex) : nullptr;
    if (!clip || !std::isfinite(timing.original_start_beat) || timing.original_start_beat < 0 ||
        timing.original_start_beat > 1e8 || !(timing.flat_bpm >= 1 && timing.flat_bpm <= 999) ||
        !std::isfinite(timing.start_seconds) || timing.start_seconds < 0 ||
        !std::isfinite(timing.end_seconds) || timing.end_seconds <= timing.start_seconds ||
        count < 0 || count > 2 * static_cast<int32_t>(TempoMap::kMaxPoints) || (count > 0 && !points))
        return false;
    std::shared_ptr<const TempoMap> map;
    if (count > 0) {
        std::vector<AutomationPoint> lane;
        lane.reserve(static_cast<size_t>(count));
        for (int32_t i = 0; i < count; ++i) {
            const auto& p = points[i];
            if (!std::isfinite(p.beat) || p.beat < 0 || (i > 0 && p.beat < points[i - 1].beat) ||
                !(p.value >= TempoMap::kMinBpm && p.value <= TempoMap::kMaxBpm) ||
                !(p.curve >= -1 && p.curve <= 1)) return false;
            lane.push_back({p.beat, p.value, p.curve});
        }
        map = TempoMap::fromLane(lane);
        if (!map) return false;
    }
    const double startBeat = secondsToBeat(timing.start_seconds);
    const double endBeat = secondsToBeat(timing.end_seconds);
    if (!std::isfinite(startBeat) || !std::isfinite(endBeat) || endBeat <= startBeat || endBeat > 1e8)
        return false;
    auto next = cloneTrack(*track);
    auto& restored = *audioClipWrite(*next, clipIndex);
    restored.retainedStartBeat = restored.startBeat = startBeat;
    restored.retainedTiming = restored.captureTiming(std::move(map), timing.original_start_beat,
        timing.flat_bpm, timing.start_seconds, timing.end_seconds);
    hasRetainedAudioTiming_ = true;
    republishWithTrackRaw(trackId, std::move(next));
    return true;
}

bool Engine::setClipGain(int32_t trackId, int32_t clipIndex, float gain) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    auto nt = cloneTrack(*old);
    (*audioClipWrite(*nt, clipIndex)).gain = gain < 0.0f ? 0.0f : gain;
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return true;
}

bool Engine::clipAdsr(int32_t trackId, int32_t clipIndex, NotaClipAdsr* out) const {
    if (!out) return false;
    auto t = findTrackAuthoring(trackId);
    if (!t || t->type() != TrackType::Audio) return false;
    if (!audioClipRef(*t, clipIndex)) return false;
    const ClipAdsr& a = (*audioClipRef(*t, clipIndex)).adsr;
    out->attack_beats = a.attack;
    out->decay_beats = a.decay;
    out->release_beats = a.release;
    out->sustain = a.sustain;
    out->reserved = 0;
    return true;
}

// ADSR is plain clip data (no cache to rebuild), so this is as cheap as a gain change.
bool Engine::setClipAdsr(int32_t trackId, int32_t clipIndex, const NotaClipAdsr& in) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    auto finite = [](double v) { return std::isfinite(v) ? std::max(0.0, v) : 0.0; };
    ClipAdsr a;
    a.attack = finite(in.attack_beats);
    a.decay = finite(in.decay_beats);
    a.release = finite(in.release_beats);
    a.sustain = std::isfinite(in.sustain) ? std::clamp(in.sustain, 0.0f, 1.0f) : 1.0f;
    auto nt = cloneTrack(*old);
    (*audioClipWrite(*nt, clipIndex)).adsr = a;
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return true;
}

// clip deactivate (key 0): an inactive clip stays on the timeline but plays no
// audio / emits no MIDI. Works on both audio and instrument tracks.
bool Engine::setClipActive(int32_t trackId, int32_t clipIndex, bool active) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return false;
    auto nt = cloneTrack(*old);
    if (nt->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->midiClips.size())) return false;
        nt->midiClips.write()[clipIndex].active = active;
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->clips.size())) return false;
        nt->clips.write()[clipIndex].active = active;
    }
    republishWithTrack(trackId, nt);
    return true;
}

namespace {
constexpr int32_t kWarpBuildChunk = 16384; // matches WarpStream::kMaxBlock (its out scratch cap)

// Played-window length in device frames for a warp clip (0 = not a buildable warp clip).
int64_t warpCacheFrames(const AudioClip& c, double spb, double devSR) {
    if (!c.warpEnabled || !c.sample || devSR <= 0.0 || spb <= 0.0 || c.sample->sourceSampleRate <= 0.0 ||
        c.warpMarkers.size() < 2)
        return 0;
    return std::llround(c.warpPlayLen() * spb);
}

// What a cache built for c right now would be stretched from (see WarpInputs).
WarpInputs warpInputsOf(const AudioClip& c, double spb, double devSR) {
    WarpInputs in;
    in.sample = c.sample.get();
    in.markers = c.warpMarkers;
    in.warpBeats = c.warpMarkers.size() >= 2 ? c.warpMarkers.back().beat : c.warpBeats;
    in.playStart = c.warpPlayStart;
    in.playEnd = c.warpPlayEndEff();
    in.mode = c.warpMode;
    in.pitch = c.pitchSemitones;
    in.spb = spb;
    in.devSR = devSR;
    return in;
}

bool tempoWarpPlan(const AudioClip& c, const std::shared_ptr<const TempoMap>& map, double devSR,
    WarpInputs& renderInputs, int64_t& frames) {
    if (!map || !c.warpEnabled || !c.sample || c.warpMarkers.size() < 2 || devSR <= 0) return false;
    const double from = c.warpPlayStart, to = c.warpPlayEndEff();
    const double start = c.warpTimingStart();
    const double origin = map->secondsAt(start);
    const double length = to - from;
    std::vector<double> beats{0, length};
    for (const auto& p : c.warpMarkers)
        if (p.beat > from && p.beat < to) beats.push_back(c.reversed ? to - p.beat : p.beat - from);
    for (const auto& n : map->nodes) {
        const double b = n.beat - start;
        if (b > 0 && b < length) beats.push_back(b);
    }
    std::sort(beats.begin(), beats.end());
    beats.erase(std::unique(beats.begin(), beats.end()), beats.end());
    renderInputs = warpInputsOf(c, devSR, devSR);
    renderInputs.markers.clear();
    for (double local : beats) {
        const double b = c.reversed ? to - local : from + local;
        auto hi = std::upper_bound(c.warpMarkers.begin(), c.warpMarkers.end(), b,
            [](double beat, const WarpMarker& p) { return beat < p.beat; });
        const auto& p = hi == c.warpMarkers.begin() ? c.warpMarkers.front() : *(hi - 1);
        const auto& q = hi == c.warpMarkers.end() ? c.warpMarkers.back() : *hi;
        const double src = p.beat == q.beat ? p.srcFrame
            : p.srcFrame + (q.srcFrame - p.srcFrame) * (b - p.beat) / (q.beat - p.beat);
        // The virtual source advances forwards while its reader walks PCM backwards.
        // Reverse musical positions before stretching, rather than mirroring elapsed time.
        renderInputs.markers.push_back({c.reversed ? c.sample->frames - src : src,
            map->secondsAt(start + local) - origin});
    }
    renderInputs.warpBeats = renderInputs.markers.back().beat;
    renderInputs.playStart = 0;
    renderInputs.playEnd = renderInputs.warpBeats;
    renderInputs.spb = renderInputs.devSR = devSR;
    frames = std::llround(renderInputs.warpBeats * devSR);
    return frames > 0;
}

// Stretch `frames` device frames of the played window described by `in` into `out`
// (interleaved stereo). The stream primes once on the first chunk, then runs seamlessly
// (drift-free feed) to the end. Gain is 1 (applied at read time). Stops early — returning
// false — when `cancel` is raised; `done` (optional) tracks progress for a worker build.
bool renderWarpWindow(const WarpInputs& in, const SampleBuffer& sample, float* out, int64_t frames,
    const std::atomic<bool>* cancel = nullptr, std::atomic<int64_t>* done = nullptr, bool reverseSource = false) {
    ClipWarpStream st;
    st.configure(sample.channels, in.mode, in.pitch, sample.sourceSampleRate, in.devSR, reverseSource);
    const double warpOffset = in.playStart * in.spb;
    for (int64_t off = 0; off < frames; off += kWarpBuildChunk) {
        if (cancel && cancel->load(std::memory_order_relaxed)) return false;
        const int32_t n = static_cast<int32_t>(std::min<int64_t>(kWarpBuildChunk, frames - off));
        st.render(out + off * 2, n, warpOffset + static_cast<double>(off), in.markers, in.warpBeats, sample, in.spb,
            in.devSR, 1.0f);
        if (done) done->store(off + n, std::memory_order_relaxed);
    }
    return true;
}

// Build a warped clip's offline stretch cache, or clear it when off.
// Runs the streaming stretcher ONCE over the whole played window on the authoring
// thread and captures the device-rate output, so the audio thread just copies from
// the buffer (renderAudioClipsRaw) with no realtime stretch and no per-clip-start
// priming spike. Called only on discrete edits / tempo / SR changes (never per
// block); the in-use cache retires with the old snapshot, so it's race-free.
// For a big project this is heavy (stretches every clip's played window), so the load
// path defers it to Engine::warpBuildStep — see Engine::configureClipWarp.
// Make the clip's cache current without stretching, when its current cache already holds
// the audio (#299): the same inputs → keep it; the same stretch over a window that contains
// the clip's new played window (a split, a trim, a range carve) → a slice sharing its samples.
// The slice is the very audio the wider window played there, so a cut is seamless. False when
// the cache can't serve (a tempo / pitch / mode / marker change, or a wider window).
bool reuseWarpCache(AudioClip& c, double spb, double devSR) {
    if (!c.warpCache) return false;
    const WarpCache& old = *c.warpCache;
    // Compare borrowed identity first. A split only needs an owned marker copy for
    // its final slice, not temporary vectors for both equality checks.
    const auto& in = old.inputs;
    const double warpBeats = c.warpMarkers.size() >= 2 ? c.warpMarkers.back().beat : c.warpBeats;
    const double from = c.warpPlayStart, to = c.warpPlayEndEff();
    if (!(in.sample == c.sample.get() && in.markers == c.warpMarkers && in.warpBeats == warpBeats &&
        in.mode == c.warpMode && in.pitch == c.pitchSemitones && in.spb == spb && in.devSR == devSR)) return false;
    if (in.playStart == from && in.playEnd == to) return true;
    constexpr double eps = 1e-9;
    if (from < in.playStart - eps || to > in.playEnd + eps)
        return false;
    // The offset is taken from the cache that owns the samples, not added up slice by
    // slice, so repeated splits don't each round and drift off the original audio.
    std::shared_ptr<const WarpCache> root = old.base ? old.base : c.warpCache;
    // Both ends are rounded on the owner's frame grid, so neighbouring slices meet exactly.
    const int64_t offset = std::clamp<int64_t>(
        std::llround((from - root->inputs.playStart) * spb), 0, root->frames);
    const int64_t end = std::clamp<int64_t>(
        std::llround((to - root->inputs.playStart) * spb), offset, root->frames);
    const int64_t frames = end - offset;
    if (frames <= 0) return false;
    auto slice = std::make_shared<WarpCache>();
    slice->frames = frames;
    slice->spb = old.spb;
    slice->devSR = old.devSR;
    slice->inputs = warpInputsOf(c, spb, devSR);
    slice->base = std::move(root);
    slice->baseOffset = offset;
    c.warpCache = std::move(slice);
    return true;
}

void buildWarpCache(AudioClip& c, double spb, double devSR) {
    if (c.warpMarkers.size() >= 2) c.warpBeats = c.warpMarkers.back().beat;
    const int64_t frames = warpCacheFrames(c, spb, devSR);
    if (frames <= 0) {
        c.warpCache = nullptr;
        return;
    }
    if (reuseWarpCache(c, spb, devSR)) return;

    auto cache = std::make_shared<WarpCache>();
    cache->frames = frames;
    cache->spb = spb;
    cache->devSR = devSR;
    cache->inputs = warpInputsOf(c, spb, devSR);
    cache->samples.assign(static_cast<size_t>(frames) * 2, 0.0f);
    // The played window [warpPlayStart, warpPlayEndEff] — exactly the audio the old realtime
    // path produced, minus the RT cost. Gain changes don't invalidate the cache.
    renderWarpWindow(cache->inputs, *c.sample, cache->samples.data(), frames);
    c.warpCache = std::move(cache);
}

// Length-neutral warp seed: keep the clip's current musical length so toggling
// warp doesn't move audio; tempo changes then stretch it. Two end markers.
void seedNeutralWarp(AudioClip& c, double spb, double devSR) {
    c.warpBeats = static_cast<double>(c.effectiveLength()) * devSR / c.sample->sourceSampleRate / spb;
    c.warpMarkers = {
        {c.sourceOffsetFrames, 0.0}, {c.sourceOffsetFrames + static_cast<double>(c.effectiveLength()), c.warpBeats}};
    c.warpPlayStart = 0.0;
    c.warpPlayEnd = 0.0; // fresh warp → play the whole material
}

// Auto-warp seed: estimate the source tempo, round the clip's true musical length
// to the beat grid, and seed two end markers so the whole clip stretches to that
// many beats at the project tempo (i.e. conforms to the current BPM). Returns the
// detected BPM, or 0 when detection fails (leaving markers untouched by caller).
double seedAutoWarp(AudioClip& c, double spb, double devSR, double knownBpm = 0.0) {
    const double srcSR = c.sample->sourceSampleRate;
    const int64_t srcLen = c.effectiveLength();
    const double bpm =
        knownBpm > 0.0 ? knownBpm : detectTempo(*c.sample, static_cast<int64_t>(c.sourceOffsetFrames), srcLen, srcSR);
    if (bpm <= 0.0 || srcLen <= 0) return 0.0;
    const double durationSec = static_cast<double>(srcLen) / srcSR;
    const double beatsRaw = durationSec * bpm / 60.0;
    double beats = std::llround(beatsRaw);
    if (beats < 1.0) beats = 1.0;
    c.warpBeats = beats;
    c.warpMarkers = {{c.sourceOffsetFrames, 0.0}, {c.sourceOffsetFrames + static_cast<double>(srcLen), beats}};
    c.warpPlayStart = 0.0;
    c.warpPlayEnd = 0.0; // fresh warp → play the whole material
    return bpm;
}

// Remember which unwarped region a warp-off clip's markers belong to (see AudioClip).
void stampWarpOffRegion(AudioClip& c) {
    c.warpOffRegionOffset = c.sourceOffsetFrames;
    c.warpOffRegionLength = c.effectiveLength();
}

// A warp-off clip's markers can come back on re-enable only while the region is the one
// they were stamped with — a split or trim made with warp off has moved it since.
bool warpMarkersRestorable(const AudioClip& c) {
    return c.warpMarkers.size() >= 2 && c.warpBeats > 0.0 && c.warpOffRegionLength >= 0 &&
           c.warpOffRegionOffset == c.sourceOffsetFrames && c.warpOffRegionLength == c.effectiveLength();
}

// Keep the trim window valid after warpBeats changes (marker/length edits). Preserves
// the window (clamped); an explicit end past the new length snaps back to full.
void clampWarpPlay(AudioClip& c) {
    if (c.warpPlayStart < 0.0 || c.warpPlayStart >= c.warpBeats) c.warpPlayStart = 0.0;
    if (c.warpPlayEnd > c.warpBeats || c.warpPlayEnd <= c.warpPlayStart) c.warpPlayEnd = 0.0; // 0 = full
}
} // namespace

// Build (or clear) a clip's warp cache — unless the caller has asked to defer it.
// During project load `deferWarpBuild_` is set so Apply's many warp edits stay cheap;
// the caches are then filled by warpBuildStep / warpBuildPoll with a progress bar, so a
// project with hundreds of warped clips opens at once instead of freezing for ~a minute.
// Editor edits defer too: the clip keeps its now-stale cache (played clipped to the new
// length) until the background build replaces it, instead of the UI freezing on a long file.
void Engine::configureClipWarp(AudioClip& c, double spb, double devSR) {
    if (c.tempoWarp) c.tempoWarp.reset();
    if (!c.warpEnabled) {
        c.warpCache = nullptr;
        return;
    }
    if (c.warpMarkers.size() >= 2) c.warpBeats = c.warpMarkers.back().beat;
    if (warpCacheFrames(c, spb, devSR) > 0 && reuseWarpCache(c, spb, devSR)) return; // free, so even when deferred
    if (deferWarpBuild_) return; // stale (or no) cache until warpBuildStep / warpBuildPoll
    buildWarpCache(c, spb, devSR);
}

void Engine::configureTempoWarp(AudioClip& c, const std::shared_ptr<const TempoMap>& map, double devSR, bool force) {
    if (!map || !c.warpEnabled || !c.sample || c.warpMarkers.size() < 2 || devSR <= 0) return;
    const auto inputs = warpInputsOf(c, devSR, devSR);
    if (c.tempoWarpCache() && c.tempoWarp->map == map && c.tempoWarp->startBeat == c.warpTimingStart() && c.tempoWarp->reversed == c.reversed &&
        c.tempoWarpCache()->inputs == inputs) return;
    if (deferWarpBuild_ && !force) return;
    WarpInputs renderInputs;
    int64_t frames = 0;
    if (!tempoWarpPlan(c, map, devSR, renderInputs, frames)) return;
    auto cache = std::make_shared<WarpCache>();
    cache->frames = frames;
    cache->devSR = cache->spb = devSR;
    cache->inputs = inputs;
    cache->samples.assign(static_cast<size_t>(frames) * 2, 0.0f);
    renderWarpWindow(renderInputs, *c.sample, cache->samples.data(), frames, nullptr, nullptr, c.reversed);
    c.tempoWarp = std::make_shared<const AudioClip::TempoWarp>(AudioClip::TempoWarp{std::move(cache), map, c.warpTimingStart(), c.reversed});
}

bool Engine::warpNeedsBuild(const AudioClip& c, bool arrangement) const {
    const double devSR = transport_.sampleRate();
    const double spb = c.warpTimingSamplesPerBeat(transport_.samplesPerBeat(), devSR);
    if (arrangement && authoring_ && c.warpTimingMap(authoring_->tempoMap)) {
        const auto& map = c.warpTimingMap(authoring_->tempoMap);
        WarpInputs renderInputs;
        int64_t frames = 0;
        if (!tempoWarpPlan(c, map, devSR, renderInputs, frames)) return false;
        return !c.tempoWarpCache() || c.tempoWarp->map != map || c.tempoWarp->startBeat != c.warpTimingStart() || c.tempoWarp->reversed != c.reversed ||
            !(c.tempoWarpCache()->inputs == warpInputsOf(c, devSR, devSR));
    }
    if (warpCacheFrames(c, spb, devSR) <= 0) return false;
    return !c.warpCache || !(c.warpCache->inputs == warpInputsOf(c, spb, devSR));
}

const AudioClip* Engine::nextWarpBuildTarget(int32_t& trackId, int32_t& clipIndex) const {
    if (!authoring_) return nullptr;
    for (auto& t : authoring_->tracks) {
        if (t->type() != TrackType::Audio) continue;
        for (size_t i = 0; i < t->clips.size(); ++i)
            if (warpNeedsBuild(t->clips[i])) {
                trackId = t->id();
                clipIndex = static_cast<int32_t>(i);
                return &t->clips[i];
            }
        for (size_t sc = 0; sc < t->sessionSlots.size(); ++sc) {
            const SessionSlot& sl = t->sessionSlots[sc];
            if (sl.hasClip && warpNeedsBuild(sl.audio, false)) {
                trackId = t->id();
                clipIndex = sessionClipIndex(static_cast<int32_t>(sc));
                return &sl.audio;
            }
        }
    }
    return nullptr;
}

// --- incremental warp-cache build (managed-driven, with a progress bar) --------------
// The load path defers cache building (above); these drive it afterwards in bounded
// chunks on the authoring thread so the UI stays responsive and a progress bar advances
// smoothly. State is a cursor over the ONE clip currently building (its partial buffer +
// stretcher), plus a scan for the next un-built warp clip when idle.

// The authoring clip the build cursor currently targets, if it's still valid to build
// (exists, still warped, still un-cached, same played length). Null when the cursor is
// idle or a mid-build edit changed the clip out from under us (→ abandon + rescan).
const AudioClip* Engine::warpBuildTargetClip() const {
    if (!wb_.building) return nullptr;
    auto t = findTrackAuthoring(wb_.trackId);
    if (!t || t->type() != TrackType::Audio) return nullptr;
    const AudioClip* cp = audioClipRef(*t, wb_.clipIndex); // an arrangement clip or a session slot's
    if (!cp) return nullptr;
    const AudioClip& c = *cp;
    if (!wb_.cache || !warpNeedsBuild(c, wb_.clipIndex >= 0)) return nullptr;
    const double sr = transport_.sampleRate();
    if (wb_.clipIndex >= 0 && c.warpTimingMap(authoring_->tempoMap) != wb_.tempoMap) return nullptr;
    if (wb_.tempoMap) {
        if (c.warpTimingStart() != wb_.tempoStartBeat || c.reversed != wb_.reverseSource ||
            !(warpInputsOf(c, sr, sr) == wb_.cache->inputs)) return nullptr;
    } else if (!(warpInputsOf(c, c.warpTimingSamplesPerBeat(transport_.samplesPerBeat(), sr), sr) == wb_.cache->inputs)) return nullptr;
    return &c;
}

// Total device frames of warped audio still needing a cache (progress denominator).
int64_t Engine::warpBuildRemainingFrames() const {
    if (!authoring_) return 0;
    const double spb = transport_.samplesPerBeat();
    const double devSR = transport_.sampleRate();
    int64_t sum = 0;
    for (auto& t : authoring_->tracks) {
        if (t->type() != TrackType::Audio) continue;
        for (auto& c : t->clips)
            if (warpNeedsBuild(c)) {
                WarpInputs renderInputs; int64_t frames = 0;
                const auto& map = c.warpTimingMap(authoring_->tempoMap);
                sum += map && tempoWarpPlan(c, map, devSR, renderInputs, frames)
                    ? frames : warpCacheFrames(c, c.warpTimingSamplesPerBeat(spb, devSR), devSR);
            }
        for (auto& sl : t->sessionSlots)
            if (sl.hasClip && warpNeedsBuild(sl.audio, false)) sum += warpCacheFrames(sl.audio, spb, devSR);
    }
    // The in-progress clip is still un-cached above, so its full length was counted —
    // subtract what's already rendered so the bar reflects real progress.
    if (warpBuildTargetClip()) sum -= wb_.offset;
    if (wj_ && !wj_->cancel.load(std::memory_order_relaxed)) sum -= wj_->done.load(std::memory_order_relaxed);
    return std::max<int64_t>(0, sum);
}

// Do up to ~maxFrames of warp-cache building; returns frames still remaining (0 = done).
// Installs each finished clip via an atomic republish so playback picks it up mid-build.
int64_t Engine::warpBuildStep(int32_t maxFrames) {
    if (!authoring_) return 0;
    const double spb = transport_.samplesPerBeat();
    const double devSR = transport_.sampleRate();
    if (spb <= 0.0 || devSR <= 0.0) return 0;
    if (maxFrames < kWarpBuildChunk) maxFrames = kWarpBuildChunk;
    cancelWarpJob(); // the synchronous path owns the build from here

    int32_t budget = maxFrames;
    while (budget > 0) {
        // Idle: find the next warp clip needing a cache and start building it.
        if (!wb_.building) {
            int32_t tid = -1, ci = -1;
            const AudioClip* target = nextWarpBuildTarget(tid, ci);
            if (!target) break; // nothing left to build
            int64_t frames = 0;
            wb_.tempoMap = ci >= 0 ? target->warpTimingMap(authoring_->tempoMap) : nullptr;
            wb_.tempoStartBeat = wb_.tempoMap ? target->warpTimingStart() : -1.0;
            wb_.reverseSource = wb_.tempoMap && target->reversed;
            const double cacheSpb = wb_.tempoMap ? devSR : target->warpTimingSamplesPerBeat(spb, devSR);
            if (wb_.tempoMap) tempoWarpPlan(*target, wb_.tempoMap, devSR, wb_.renderInputs, frames);
            else { frames = warpCacheFrames(*target, cacheSpb, devSR); wb_.renderInputs = warpInputsOf(*target, cacheSpb, devSR); }
            wb_.cache = std::make_shared<WarpCache>();
            wb_.cache->frames = frames;
            wb_.cache->spb = cacheSpb;
            wb_.cache->devSR = devSR;
            wb_.cache->inputs = warpInputsOf(*target, cacheSpb, devSR);
            wb_.cache->samples.assign(static_cast<size_t>(frames) * 2, 0.0f);
            wb_.stream = std::make_unique<ClipWarpStream>();
            wb_.stream->configure(target->sample->channels, target->warpMode, target->pitchSemitones,
                target->sample->sourceSampleRate, devSR, wb_.reverseSource);
            wb_.trackId = tid;
            wb_.clipIndex = ci;
            wb_.offset = 0;
            wb_.building = true;
        }

        // Re-fetch + revalidate the target (an edit between steps may have changed it).
        const AudioClip* clip = warpBuildTargetClip();
        if (!clip) {
            wb_ = {};
            continue;
        } // abandon this clip, rescan on the next loop

        // Render another chunk of the in-progress clip.
            const double warpOffset = wb_.renderInputs.playStart * wb_.renderInputs.spb;
        const int32_t n = static_cast<int32_t>(std::min<int64_t>(
            {static_cast<int64_t>(kWarpBuildChunk), static_cast<int64_t>(budget), wb_.cache->frames - wb_.offset}));
        if (n > 0) {
            wb_.stream->render(wb_.cache->samples.data() + wb_.offset * 2, n,
                warpOffset + static_cast<double>(wb_.offset), wb_.renderInputs.markers, wb_.renderInputs.warpBeats,
                *clip->sample, wb_.renderInputs.spb, devSR, 1.0f);
            wb_.offset += n;
            budget -= n;
        }

        // Finished this clip: install its cache via an atomic republish, then continue.
        if (wb_.offset >= wb_.cache->frames) {
            auto old = findTrackAuthoring(wb_.trackId);
            if (old && audioClipRef(*old, wb_.clipIndex)) {
                auto nt = cloneTrack(*old);
                auto* built = audioClipWrite(*nt, wb_.clipIndex);
                if (wb_.tempoMap) {
                    built->tempoWarp = std::make_shared<const AudioClip::TempoWarp>(AudioClip::TempoWarp{
                        std::const_pointer_cast<const WarpCache>(wb_.cache), wb_.tempoMap, wb_.tempoStartBeat, wb_.reverseSource});
                } else built->warpCache = std::const_pointer_cast<const WarpCache>(wb_.cache);
                republishWithTrackRaw(wb_.trackId, nt); // no undo entry — a cache isn't an edit
            }
            wb_ = {}; // clear the cursor (also frees the stretcher)
        }
    }
    return warpBuildRemainingFrames();
}

void Engine::setDeferWarpBuild(bool defer) {
    deferWarpBuild_ = defer;
}

void Engine::cancelWarpJob() {
    if (!wj_) return;
    wj_->cancel.store(true, std::memory_order_relaxed);
    if (wj_->thread.joinable()) wj_->thread.join();
    wj_.reset();
}

// Background warp build. Each call (from the UI's poll loop): if the worker finished,
// install its cache — only if the clip still has the inputs it was built from, else drop
// it — then start the next clip needing a build on a fresh worker. A clip edited while its
// build runs cancels that build early. Returns frames still remaining (0 = all built).
int64_t Engine::warpBuildPoll() {
    if (!authoring_) return 0;
    const double spb = transport_.samplesPerBeat();
    const double devSR = transport_.sampleRate();
    if (spb <= 0.0 || devSR <= 0.0) return 0;

    if (wj_) {
        const AudioClip* c = nullptr;
        if (auto t = findTrackAuthoring(wj_->trackId); t && t->type() == TrackType::Audio)
            c = audioClipRef(*t, wj_->clipIndex);
        const bool valid = c && warpNeedsBuild(*c, wj_->clipIndex >= 0) &&
            (wj_->clipIndex < 0 || c->warpTimingMap(authoring_->tempoMap) == wj_->tempoMap) &&
            (wj_->tempoMap ? c->warpTimingStart() == wj_->tempoStartBeat && c->reversed == wj_->reverseSource &&
                    warpInputsOf(*c, devSR, devSR) == wj_->cache->inputs
                : warpInputsOf(*c, c->warpTimingSamplesPerBeat(spb, devSR), devSR) == wj_->cache->inputs);
        if (!valid) wj_->cancel.store(true, std::memory_order_relaxed);
        if (valid && !wj_->finished.load(std::memory_order_acquire)) return warpBuildRemainingFrames();
        if (wj_->thread.joinable()) wj_->thread.join();
        if (valid && !wj_->cancel.load(std::memory_order_relaxed)) {
            auto nt = cloneTrack(*findTrackAuthoring(wj_->trackId));
            auto* built = audioClipWrite(*nt, wj_->clipIndex);
            if (wj_->tempoMap) {
                built->tempoWarp = std::make_shared<const AudioClip::TempoWarp>(AudioClip::TempoWarp{
                    std::const_pointer_cast<const WarpCache>(wj_->cache), wj_->tempoMap, wj_->tempoStartBeat, wj_->reverseSource});
            } else built->warpCache = std::const_pointer_cast<const WarpCache>(wj_->cache);
            republishWithTrackRaw(wj_->trackId, nt); // no undo entry — a cache isn't an edit
        }
        wj_.reset();
    }

    int32_t tid = -1, ci = -1;
    const AudioClip* target = nextWarpBuildTarget(tid, ci);
    if (!target) return 0;
    auto job = std::make_unique<WarpJob>();
    job->trackId = tid;
    job->clipIndex = ci;
    job->sample = target->sample; // keeps the buffer alive for the worker
    job->tempoMap = ci >= 0 ? target->warpTimingMap(authoring_->tempoMap) : nullptr;
    job->tempoStartBeat = job->tempoMap ? target->warpTimingStart() : -1.0;
    job->reverseSource = job->tempoMap && target->reversed;
    const double cacheSpb = job->tempoMap ? devSR : target->warpTimingSamplesPerBeat(spb, devSR);
    job->cache = std::make_shared<WarpCache>();
    if (job->tempoMap) tempoWarpPlan(*target, job->tempoMap, devSR, job->renderInputs, job->cache->frames);
    else { job->cache->frames = warpCacheFrames(*target, cacheSpb, devSR); job->renderInputs = warpInputsOf(*target, cacheSpb, devSR); }
    job->cache->spb = cacheSpb;
    job->cache->devSR = devSR;
    job->cache->inputs = warpInputsOf(*target, cacheSpb, devSR);
    WarpJob* j = job.get();
    job->thread = std::thread([j] {
        WarpCache& wc = *j->cache;
        wc.samples.assign(static_cast<size_t>(wc.frames) * 2, 0.0f);
        renderWarpWindow(j->renderInputs, *j->sample, wc.samples.data(), wc.frames, &j->cancel, &j->done, j->reverseSource);
        j->finished.store(true, std::memory_order_release);
    });
    wj_ = std::move(job);
    return warpBuildRemainingFrames();
}

// Rebuild every warped clip's offline stretch cache for the given tempo + device rate.
// The stretched audio depends on both (spb sets the played length; the device rate sets
// the window sizes + src≠device pitch compensation), so a tempo or SR change must re-run
// the build — else warped clips play at the wrong length/pitch. Atomic republish (no
// undo): audio-thread safe. `spb` is passed explicitly so a tempo change can rebuild
// with the NEW value before the transport command that carries it has drained.
void Engine::reconfigureAllWarpStreams() {
    reconfigureAllWarpStreams(transport_.samplesPerBeat(), transport_.sampleRate());
}
void Engine::reconfigureAllWarpStreams(double spb, double devSR) {
    if (!authoring_) return;
    if (devSR <= 0.0 || spb <= 0.0) return;
    bool any = false;
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        bool warped = false;
        if (t->type() == TrackType::Audio) {
            for (auto& c : t->clips)
                if (c.warpEnabled && c.sample) {
                    warped = true;
                    break;
                }
            for (auto& sl : t->sessionSlots)
                if (sl.hasClip && sl.audio.warpEnabled && sl.audio.sample) {
                    warped = true;
                    break;
                }
        }
        if (!warped) {
            g->tracks.push_back(t);
            continue;
        }
        auto nt = cloneTrack(*t);
        bool hasWarpedClip = false;
        for (const auto& c : nt->clips)
            if (c.warpEnabled && c.sample) { hasWarpedClip = true; break; }
        if (hasWarpedClip) {
            for (auto& c : nt->clips.write()) {
                if (!c.warpEnabled || !c.sample) continue;
                if (c.retainedTiming && c.retainedTiming->map)
                    configureTempoWarp(c, c.retainedTiming->map, devSR);
                else configureClipWarp(c, c.warpTimingSamplesPerBeat(spb, devSR), devSR);
            }
        }
        bool hasWarpedSlot = false;
        for (const auto& sl : nt->sessionSlots)
            if (sl.hasClip && sl.audio.warpEnabled && sl.audio.sample) { hasWarpedSlot = true; break; }
        if (hasWarpedSlot) {
            for (auto& sl : nt->sessionSlots.write()) // session audio slots warp like clips (S-06)
                if (sl.hasClip && sl.audio.warpEnabled && sl.audio.sample) configureClipWarp(sl.audio, spb, devSR);
        }
        g->tracks.push_back(std::move(nt));
        any = true;
    }
    if (any) publishRaw(std::move(g));
}

bool Engine::setClipPitch(int32_t trackId, int32_t clipIndex, float semitones) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    auto nt = cloneTrack(*old);
    AudioClip& c = (*audioClipWrite(*nt, clipIndex));
    c.pitchSemitones = semitones;
    configureClipWarp(c, transport_.samplesPerBeat(),
        transport_.sampleRate()); // pitch is baked into the warp
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return true;
}

// Reverse an audio clip (non-destructive): the played region is read back-to-front.
// Ordinary caches mirror their read index; mapped caches rebuild with direction in
// their source mapping, so reversed content still lands on the same musical grid.
bool Engine::setClipReverse(int32_t trackId, int32_t clipIndex, bool reversed) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    auto nt = cloneTrack(*old);
    (*audioClipWrite(*nt, clipIndex)).reversed = reversed;
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return true;
}

bool Engine::setClipWarp(int32_t trackId, int32_t clipIndex, bool enabled, int32_t mode) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    auto nt = cloneTrack(*old);
    AudioClip& c = (*audioClipWrite(*nt, clipIndex));
    const double spb = transport_.samplesPerBeat();
    const double devSR = transport_.sampleRate();
    // Off is a bypass (#310): the markers stay on the clip, stamped with the region they
    // belong to, and turning warp back on restores them as they were. Only a first enable
    // (or one after a split / trim moved the region) seeds: auto-detect the source tempo
    // and snap the clip's length to the beat grid so it conforms to the project BPM; if
    // detection fails, a length-neutral seed (toggling warp then leaves audio where it is).
    if (!enabled && c.warpEnabled) stampWarpOffRegion(c);
    if (enabled && !c.warpEnabled && !warpMarkersRestorable(c) && c.sample && spb > 0.0 && devSR > 0.0 &&
        c.sample->sourceSampleRate > 0.0) {
        if (seedAutoWarp(c, spb, devSR) <= 0.0) seedNeutralWarp(c, spb, devSR);
    }
    c.warpEnabled = enabled;
    if (mode >= 0) c.warpMode = static_cast<WarpMode>(mode);
    configureClipWarp(c, spb, devSR);
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return true;
}

double Engine::autoWarpClip(int32_t trackId, int32_t clipIndex, double knownBpm) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return 0.0;
    if (!audioClipRef(*old, clipIndex)) return 0.0;
    const double spb = transport_.samplesPerBeat();
    const double devSR = transport_.sampleRate();
    auto nt = cloneTrack(*old);
    AudioClip& c = (*audioClipWrite(*nt, clipIndex));
    if (!c.sample || spb <= 0.0 || devSR <= 0.0 || c.sample->sourceSampleRate <= 0.0) return 0.0;
    const double bpm = seedAutoWarp(c, spb, devSR, knownBpm);
    if (bpm <= 0.0) return 0.0; // detection failed: leave the clip unchanged
    c.warpEnabled = true;
    configureClipWarp(c, spb, devSR);
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return bpm;
}

double Engine::beatWarpClip(int32_t trackId, int32_t clipIndex) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return 0.0;
    if (!audioClipRef(*old, clipIndex)) return 0.0;
    const double spb = transport_.samplesPerBeat();
    const double devSR = transport_.sampleRate();
    auto nt = cloneTrack(*old);
    AudioClip& c = (*audioClipWrite(*nt, clipIndex));
    if (!c.sample || spb <= 0.0 || devSR <= 0.0 || c.sample->sourceSampleRate <= 0.0) return 0.0;

    // Establish the beat grid from the detected tempo (rounded musical length).
    const int64_t srcLen = c.effectiveLength();
    const double srcSR = c.sample->sourceSampleRate;
    const double bpm = detectTempo(*c.sample, static_cast<int64_t>(c.sourceOffsetFrames), srcLen, srcSR);
    if (bpm <= 0.0 || srcLen <= 0) return 0.0;
    double beats = std::max(1.0, static_cast<double>(std::llround(srcLen / srcSR * bpm / 60.0)));
    const double srcPerBeat = static_cast<double>(srcLen) / beats; // uniform source frames per beat

    // Detect transients and pin a marker at each — snapping its beat to the 1/16 grid —
    // so every hit locks to the grid ("Beats" warp). Segments between markers
    // stretch to fit, correcting drift a uniform stretch can't.
    double trans[256];
    const int32_t nt2 =
        detectTransients(*c.sample, static_cast<int64_t>(c.sourceOffsetFrames), srcLen, srcSR, trans, 256);
    std::vector<WarpMarker> markers;
    markers.push_back({c.sourceOffsetFrames, 0.0});
    const double grid = 0.25; // 1/16 note in 4/4
    double prevBeat = 0.0;
    for (int32_t i = 0; i < nt2; ++i) {
        const double beatRaw = (trans[i] - c.sourceOffsetFrames) / srcPerBeat;
        const double snapped = std::round(beatRaw / grid) * grid;
        if (snapped <= prevBeat + 1e-6 || snapped >= beats - 1e-6)
            continue; // keep beats strictly rising, inside (0,beats)
        markers.push_back({trans[i], snapped});
        prevBeat = snapped;
    }
    markers.push_back({c.sourceOffsetFrames + static_cast<double>(srcLen), beats});

    c.warpEnabled = true;
    c.warpMode = WarpMode::Beats;
    c.warpBeats = beats;
    c.warpMarkers = std::move(markers);
    c.warpPlayStart = 0.0;
    c.warpPlayEnd = 0.0; // fresh warp → play the whole material
    configureClipWarp(c, spb, devSR);
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return bpm;
}

bool Engine::setClipWarpLength(int32_t trackId, int32_t clipIndex, double beats) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    if (beats < 0.25) beats = 0.25;
    auto nt = cloneTrack(*old);
    AudioClip& c = (*audioClipWrite(*nt, clipIndex));
    c.warpBeats = beats;
    // The end marker owns the total length; keep interior markers within it.
    if (!c.warpMarkers.empty()) {
        c.warpMarkers.back().beat = beats;
        for (auto& m : c.warpMarkers)
            if (m.beat > beats) m.beat = beats;
    }
    clampWarpPlay(c); // keep the trim window valid for the new length
    configureClipWarp(c, transport_.samplesPerBeat(), transport_.sampleRate());
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return true;
}

bool Engine::setClipWarpMarkers(
    int32_t trackId, int32_t clipIndex, const double* srcFrames, const double* beats, int32_t count) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    if (count < 2 || !srcFrames || !beats) return false;
    auto nt = cloneTrack(*old);
    AudioClip& c = (*audioClipWrite(*nt, clipIndex));
    c.warpMarkers.clear();
    c.warpMarkers.reserve(count);
    for (int32_t i = 0; i < count; ++i) c.warpMarkers.push_back({srcFrames[i], beats[i]});
    std::sort(c.warpMarkers.begin(), c.warpMarkers.end(),
        [](const WarpMarker& a, const WarpMarker& b) { return a.srcFrame < b.srcFrame; });
    c.warpBeats = c.warpMarkers.back().beat;
    clampWarpPlay(c); // preserve the trim window across marker edits (clamped to new length)
    if (!c.warpEnabled) stampWarpOffRegion(c); // markers kept for a later re-enable (a project load)
    configureClipWarp(c, transport_.samplesPerBeat(), transport_.sampleRate());
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return true;
}

// Trim a warped clip's played window (clip Start/End over the warp). Markers
// and warpBeats are untouched; only the [playStart, playEnd] beat window moves. No-op
// on unwarped clips (their region is set via setClipSourceRegion).
bool Engine::setClipWarpTrim(int32_t trackId, int32_t clipIndex, double playStart, double playEnd) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    const AudioClip& oc = (*audioClipRef(*old, clipIndex));
    // A warp-off clip still takes the window of the markers it keeps (a project load).
    if ((!oc.warpEnabled && !warpMarkersRestorable(oc)) || oc.warpBeats <= 0.0) return false;
    constexpr double kMinBeat = 0.05;
    double ps = std::clamp(playStart, 0.0, std::max(0.0, oc.warpBeats - kMinBeat));
    double pe = std::clamp(playEnd, ps + kMinBeat, oc.warpBeats);
    auto nt = cloneTrack(*old);
    AudioClip& c = (*audioClipWrite(*nt, clipIndex));
    c.warpPlayStart = ps;
    c.warpPlayEnd = pe;
    configureClipWarp(c, transport_.samplesPerBeat(), transport_.sampleRate()); // window is baked into the cache
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return true;
}

int32_t Engine::clipWarpMarkers(
    int32_t trackId, int32_t clipIndex, double* outSrc, double* outBeat, int32_t maxCount) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || t->type() != TrackType::Audio) return 0;
    if (!audioClipRef(*t, clipIndex)) return 0;
    const AudioClip& c = (*audioClipRef(*t, clipIndex));
    // A warp-off clip split or trimmed since has markers for a region it no longer
    // plays: they'd be re-seeded on re-enable, so they aren't reported (nor saved).
    if (!c.warpEnabled && !warpMarkersRestorable(c)) return 0;
    const auto& m = c.warpMarkers;
    const int32_t n = std::min<int32_t>(maxCount, static_cast<int32_t>(m.size()));
    for (int32_t i = 0; i < n; ++i) {
        if (outSrc) outSrc[i] = m[i].srcFrame;
        if (outBeat) outBeat[i] = m[i].beat;
    }
    return static_cast<int32_t>(m.size());
}

int32_t Engine::addAudioClipEx(int32_t trackId, const std::string& path, double startBeat, double sourceOffsetFrames,
    int64_t lengthFrames, float gain) {
    auto sample = decodeAudioFile(path, decodeOptions());
    if (!sample || sample->empty()) return -1;
    if (sample->source) sample->source->primeAround(static_cast<int64_t>(std::max(0.0, sourceOffsetFrames)), false);
    auto old = findTrackAuthoring(trackId);
    if (!old) return -1;
    auto nt = cloneTrack(*old);
    AudioClip clip;
    clip.sample = sample;
    clip.startBeat = startBeat;
    clip.sourceOffsetFrames = sourceOffsetFrames;
    clip.lengthFrames = lengthFrames;
    clip.gain = gain;
    nt->clips.write().push_back(clip);
    const int32_t idx = static_cast<int32_t>(nt->clips.size()) - 1;
    republishWithTrack(trackId, nt);
    return idx;
}

bool Engine::sampleInfo(int64_t sampleId, NotaSampleInfo* out) const {
    if (!out) return false;
    auto s = findSampleById(sampleId);
    if (!s) return false;
    out->channels = s->channels;
    out->frames = s->frames;
    out->sample_rate = s->sourceSampleRate;
    return true;
}

int64_t Engine::sampleRead(int64_t sampleId, float* out, int64_t cap) const {
    auto s = findSampleById(sampleId);
    if (!s) return 0;
    return s->readAllInterleaved(out, cap);
}

bool Engine::samplerInfo(int32_t trackId, NotaSamplerInfo* out) const {
    if (!out) return false;
    auto t = findTrackAuthoring(trackId);
    if (!t) return false;
    auto* smp = dynamic_cast<Sampler*>(t->instrument.get());
    if (!smp) return false;
    out->sample_id = smp->sample() ? smp->sample()->id : 0;
    out->root_note = smp->rootNote();
    out->loop = smp->loopEnabled() ? 1 : 0;
    return true;
}

bool Engine::grainInfo(int32_t trackId, NotaSamplerInfo* out) const {
    if (!out) return false;
    auto t = findTrackAuthoring(trackId);
    if (!t) return false;
    auto* gr = dynamic_cast<GrainSynth*>(t->instrument.get());
    if (!gr) return false;
    out->sample_id = gr->sample() ? gr->sample()->id : 0;
    out->root_note = gr->rootNote();
    out->loop = 0;
    return true;
}

// Nota Rhythm Phase 2: per-voice sample id + source (0 Synth, 1 Sample).
bool Engine::rhythmVoiceInfo(int32_t trackId, int32_t voice, NotaSamplerInfo* out) const {
    if (!out) return false;
    auto t = findTrackAuthoring(trackId);
    auto* rh = t ? dynamic_cast<RhythmMachine*>(t->instrument.get()) : nullptr;
    if (!rh) return false;
    out->sample_id = rh->voiceSampleId(voice);
    out->root_note = 60;
    out->loop = 0;
    return true;
}
int32_t Engine::rhythmVoiceSource(int32_t trackId, int32_t voice) const {
    auto t = findTrackAuthoring(trackId);
    auto* rh = t ? dynamic_cast<RhythmMachine*>(t->instrument.get()) : nullptr;
    return rh ? rh->voiceSource(voice) : 0;
}

// Nota Rhythm voice FX. The machine swaps its chains as snapshots itself (like a rack), so
// these edit the live instrument in place — a clone would drop the running voices.
static RhythmMachine* rhythmOf(const std::shared_ptr<Track>& t) {
    return t ? dynamic_cast<RhythmMachine*>(t->instrument.get()) : nullptr;
}
int32_t Engine::rhythmVoiceDeviceCount(int32_t trackId, int32_t voice) const {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh ? rh->voiceDeviceCount(voice) : 0;
}
int32_t Engine::rhythmAddVoiceDevice(int32_t trackId, int32_t voice, int32_t kind) {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh ? rh->addVoiceDevice(voice, kind) : -1;
}
bool Engine::rhythmRemoveVoiceDevice(int32_t trackId, int32_t voice, int32_t dev) {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh && rh->removeVoiceDevice(voice, dev);
}
bool Engine::rhythmMoveVoiceDevice(int32_t trackId, int32_t voice, int32_t from, int32_t to) {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh && rh->moveVoiceDevice(voice, from, to);
}
Device* Engine::rhythmVoiceDevice(int32_t trackId, int32_t voice, int32_t dev) const {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh ? rh->voiceDevice(voice, dev) : nullptr;
}

void Engine::rhythmVoiceDeviceParamSet(int32_t trackId, int32_t voice, int32_t dev, int32_t param, float value) {
    if (auto* device = rhythmVoiceDevice(trackId, voice, dev)) {
        if (device->isLatencyConfigurationParam(param)) setLatencyConfigurationParam(*device, param, value);
        else device->setParam(param, value);
    }
}
std::string Engine::rhythmKitName(int32_t trackId) const {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh ? rh->kitName() : std::string{};
}
void Engine::setRhythmKitName(int32_t trackId, const std::string& name) {
    if (auto* rh = rhythmOf(findTrackAuthoring(trackId))) rh->setKitName(name);
}
std::string Engine::rhythmMacroName(int32_t trackId, int32_t macro) const {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh ? rh->macroName(macro) : std::string{};
}
void Engine::setRhythmMacroName(int32_t trackId, int32_t macro, const std::string& name) {
    if (auto* rh = rhythmOf(findTrackAuthoring(trackId))) rh->setMacroName(macro, name);
}
int32_t Engine::rhythmAddMacroMapping(
    int32_t trackId, int32_t macro, int32_t voice, int32_t device, int32_t param, float lo, float hi) {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh ? rh->addMacroMapping(macro, voice, device, param, lo, hi) : -1;
}
int32_t Engine::rhythmMacroMappingCount(int32_t trackId) const {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh ? rh->macroMappingCount() : 0;
}
bool Engine::rhythmMacroMappingInfo(int32_t trackId, int32_t index, int32_t& macro, int32_t& voice, int32_t& device,
    int32_t& param, float& lo, float& hi, int32_t& curve) const {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    RhythmMachine::MacroMap m;
    if (!rh || !rh->macroMapping(index, m)) return false;
    macro = m.macro;
    voice = m.voice;
    device = m.device;
    param = m.param;
    lo = m.lo;
    hi = m.hi;
    curve = m.curve;
    return true;
}
bool Engine::rhythmRemoveMacroMapping(int32_t trackId, int32_t index) {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh && rh->removeMacroMapping(index);
}
bool Engine::rhythmSetMacroMappingRange(int32_t trackId, int32_t index, float lo, float hi) {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh && rh->setMacroMappingRange(index, lo, hi);
}
bool Engine::rhythmSetMacroMappingCurve(int32_t trackId, int32_t index, int32_t curve) {
    auto* rh = rhythmOf(findTrackAuthoring(trackId));
    return rh && rh->setMacroMappingCurve(index, curve);
}
void Engine::rhythmClearMacros(int32_t trackId) {
    if (auto* rh = rhythmOf(findTrackAuthoring(trackId))) rh->clearMacros();
}

int32_t Engine::grainPlayPositions(int32_t trackId, float* out, int32_t maxN) const {
    if (!out || maxN <= 0) return 0;
    auto t = findTrackAuthoring(trackId);
    auto* gr = t ? dynamic_cast<GrainSynth*>(t->instrument.get()) : nullptr;
    return gr ? gr->playPositions(out, maxN) : 0;
}

int32_t Engine::instrumentVoiceCount(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    return (t && t->instrument) ? t->instrument->activeVoiceCount() : -1;
}

int32_t Engine::instrumentHeldNotes(int32_t trackId, int32_t* out, int32_t maxN) const {
    if (!out || maxN <= 0) return 0;
    auto t = findTrackAuthoring(trackId);
    return (t && t->instrument) ? t->instrument->heldNotes(out, maxN) : 0;
}

int32_t Engine::instrumentScope(int32_t trackId, float* out, int32_t maxN) const {
    if (!out || maxN <= 0) return 0;
    auto t = findTrackAuthoring(trackId);
    return (t && t->instrument) ? t->instrument->scopeRead(out, maxN) : 0;
}

int32_t Engine::instrumentOutput(int32_t trackId, float* out, int32_t maxN) const {
    if (!out || maxN <= 0) return 0;
    auto t = findTrackAuthoring(trackId);
    return (t && t->instrument) ? t->instrument->readOutput(out, maxN) : 0;
}

// --- structural edits: audio (M1) ------------------------------------------
int32_t Engine::addAudioTrack() {
    auto g = std::make_shared<Graph>(*authoring_);
    const int32_t id = nextTrackId_++;
    auto t = std::make_shared<Track>(id, TrackType::Audio);
    // A new track records input 1 alone, as most microphones are mono (#340); stereo (1/2) is
    // one pick away. Older projects keep the stereo pair they were made with.
    t->setInputChannels(Track::kInputMono1);
    g->tracks.push_back(std::move(t));
    publish(g);
    return id;
}

int32_t Engine::addAudioClip(int32_t trackId, const std::string& path, double startBeat) {
    return addAudioClipBuffer(trackId, decodeAudioFile(path, decodeOptions()), startBeat);
}

int32_t Engine::addAudioClipBuffer(int32_t trackId, std::shared_ptr<SampleBuffer> sample, double startBeat) {
    if (!sample || sample->empty()) return -1;
    if (sample->source) sample->source->primeAround(0, false);
    auto old = findTrackAuthoring(trackId);
    if (!old) return -1;

    auto nt = cloneTrack(*old);
    AudioClip clip;
    clip.sample = sample;
    clip.startBeat = startBeat;
    nt->clips.write().push_back(clip);
    const int32_t clipIndex = static_cast<int32_t>(nt->clips.size()) - 1;
    republishWithTrack(trackId, nt);
    return clipIndex;
}

void Engine::setTrackVolume(int32_t id, float v) {
    if (auto t = findTrackAuthoring(id)) t->setVolume(v);
}
void Engine::setTrackPan(int32_t id, float p) {
    if (auto t = findTrackAuthoring(id)) t->setPan(p);
}
void Engine::setTrackMute(int32_t id, bool m) {
    if (auto t = findTrackAuthoring(id)) t->setMute(m);
}
void Engine::setTrackSolo(int32_t id, bool s) {
    if (auto t = findTrackAuthoring(id)) t->setSolo(s);
}
bool Engine::setTrackCue(int32_t id, bool on) {
    auto t = findTrackAuthoring(id);
    if (!t) return false;
    t->setCue(on);
    return true;
}
int32_t Engine::trackCue(int32_t id) const {
    auto t = findTrackAuthoring(id);
    return t ? (t->cue() ? 1 : 0) : -1;
}
int32_t Engine::trackCount() const {
    return static_cast<int32_t>(authoring_->tracks.size());
}

// --- send/return buses (M6-1) ----------------------------------------------

int32_t Engine::returnTrackCount() const {
    int32_t n = 0;
    for (auto& t : authoring_->tracks)
        if (t->type() == TrackType::Return) ++n;
    return n;
}

int32_t Engine::addReturnTrack() {
    const int32_t idx = returnTrackCount();
    if (idx >= kMaxReturns) return -1; // bus slots are fixed
    auto g = std::make_shared<Graph>(*authoring_);
    const int32_t id = nextTrackId_++;
    auto rt = std::make_shared<Track>(id, TrackType::Return);
    rt->setReturnIndex(idx);
    g->tracks.push_back(rt);
    publish(g);
    return id;
}

void Engine::setTrackSend(int32_t id, int32_t bus, float level) {
    if (auto t = findTrackAuthoring(id)) t->setSend(bus, level);
}
float Engine::trackSend(int32_t id, int32_t bus) const {
    auto t = findTrackAuthoring(id);
    return t ? t->send(bus) : 0.0f;
}
int32_t Engine::trackReturnIndex(int32_t id) const {
    auto t = findTrackAuthoring(id);
    return t ? t->returnIndex() : -1;
}

// Peak-pick a warped clip's source envelope over a beat range [beat0, beat1] via the
// marker map (time-stretch preserves the amplitude envelope). Shared by the played
// window (getClipPeaks) and the full-material view (getClipWarpFullPeaks).
static int32_t warpPeaksRange(const AudioClip& clip, float* out, float* outRms, int32_t maxPoints, double beat0,
    double beat1, int32_t cap = 2048, const AudioClip::RetainedTiming* timing = nullptr) {
    if (!out || maxPoints <= 0 || !clip.sample) return 0;
    const auto& m = clip.warpMarkers;
    if (m.size() < 2) return 0;
    const SampleBuffer& sb = *clip.sample;
    const int32_t buckets = std::min<int32_t>(maxPoints, cap);
    const double span = beat1 - beat0;
    if (!(span > 0.0)) return 0;
    auto srcAtBeat = [&](double beat) -> double {
        if (beat <= m.front().beat) return m.front().srcFrame;
        if (beat >= m.back().beat) return m.back().srcFrame;
        for (size_t i = 0; i + 1 < m.size(); ++i)
            if (beat < m[i + 1].beat) {
                const double bs = m[i + 1].beat - m[i].beat;
                if (bs <= 0.0) return m[i].srcFrame;
                return m[i].srcFrame + (m[i + 1].srcFrame - m[i].srcFrame) * (beat - m[i].beat) / bs;
            }
        return m.back().srcFrame;
    };
    auto beatAt = [&](double value) {
        if (!timing) return value;
        const double seconds = timing->startSeconds + value * (timing->endSeconds - timing->startSeconds);
        const double local = timing->map ? timing->map->beatAt(seconds) - timing->originalStartBeat
            : (seconds - timing->startSeconds) * timing->flatBpm / 60.0;
        return clip.reversed ? clip.warpPlayEndEff() - local : clip.warpPlayStart + local;
    };
    for (int32_t b = 0; b < buckets; ++b) {
        int64_t s0 = static_cast<int64_t>(srcAtBeat(beatAt(beat0 + span * b / buckets)));
        int64_t s1 = static_cast<int64_t>(srcAtBeat(beatAt(beat0 + span * (b + 1) / buckets)));
        if (s1 < s0) std::swap(s0, s1);
        float mn, mx;
        sb.peakRange(s0, s1 + 1, mn, mx);
        out[b * 2] = mn;
        out[b * 2 + 1] = mx;
        if (outRms) outRms[b] = sb.rmsRange(s0, s1 + 1);
    }
    return buckets;
}

// Flip a min/max peak array end-to-end (each bucket's own min/max is unchanged) so a
// reversed clip draws the waveform it actually plays.
static void reversePeaks(float* peaks, float* rms, int32_t count) {
    for (int32_t a = 0, b = count - 1; a < b; ++a, --b) {
        std::swap(peaks[a * 2], peaks[b * 2]);
        std::swap(peaks[a * 2 + 1], peaks[b * 2 + 1]);
        if (rms) std::swap(rms[a], rms[b]);
    }
}

int32_t Engine::getClipPeaks(
    int32_t trackId, int32_t clipIndex, float* outMinMax, int32_t maxPoints, float* outRms) const {
    if (!outMinMax || maxPoints <= 0) return 0;
    auto t = findTrackAuthoring(trackId);
    if (!t || !audioClipRef(*t, clipIndex)) return 0;
    const AudioClip& clip = (*audioClipRef(*t, clipIndex));
    if (!clip.sample) return 0;
    const SampleBuffer& sb = *clip.sample;

    // Warped clips: the waveform is drawn in the beat domain (0..warpBeats). With the
    // realtime streaming warp there is no stretched cache, so derive the envelope from
    // the SOURCE via the marker map (beat→source) — time-stretch preserves the
    // amplitude envelope, so peak-picking the mapped source window matches the warped
    // timeline (and dragged markers shift it correctly). Unwarped: straight source.
    const auto& m = clip.warpMarkers;
    const bool warped = clip.warpEnabled && m.size() >= 2 && clip.warpBeats > 0.0;

    if (warped) { // peaks over the PLAYED window (what the arrangement shows/plays)
        if (clip.retainedTiming)
            return warpPeaksRange(clip, outMinMax, outRms, maxPoints, 0, 1, 2048, clip.retainedTiming.get());
        const int32_t n = warpPeaksRange(clip, outMinMax, outRms, maxPoints, clip.warpPlayStart, clip.warpPlayEndEff());
        if (clip.reversed) reversePeaks(outMinMax, outRms, n);
        return n;
    }

    const int64_t base = static_cast<int64_t>(clip.sourceOffsetFrames);
    const int64_t total = clip.effectiveLength();
    if (total <= 0) return 0;
    const int32_t buckets = static_cast<int32_t>(std::min<int64_t>(maxPoints, total));
    const int64_t per = total / buckets;
    for (int32_t b = 0; b < buckets; ++b) {
        const int64_t begin = base + b * per;
        float mn, mx;
        sb.peakRange(begin, begin + per, mn, mx);
        outMinMax[b * 2] = mn;
        outMinMax[b * 2 + 1] = mx;
        if (outRms) outRms[b] = sb.rmsRange(begin, begin + per);
    }
    if (clip.reversed) reversePeaks(outMinMax, outRms, buckets);
    return buckets;
}

int32_t Engine::getRetainedWarpPeaks(int32_t trackId, int32_t clipIndex, double from, double to,
    float* peaks, int32_t count, float* rms) const {
    const auto track = findTrackAuthoring(trackId);
    const auto* clip = track && clipIndex >= 0 ? audioClipRef(*track, clipIndex) : nullptr;
    if (!clip || !clip->warpEnabled || !clip->retainedTiming || !std::isfinite(from) || !std::isfinite(to))
        return 0;
    return warpPeaksRange(*clip, peaks, rms, count, std::clamp(from, 0.0, 1.0),
        std::clamp(to, 0.0, 1.0), 8192, clip->retainedTiming.get());
}

// Peaks over the WHOLE sample (frames 0..sample->frames), regardless of the clip's
// trimmed region — the clip editor draws the full file so the Start/End brackets can
// reveal audio that was trimmed off. Unwarped only (warped uses getClipPeaks). Always in
// FILE order: the editor draws this view together with source-frame brackets, so it
// mirrors the two as one when the clip is reversed rather than flipping peaks here.
int32_t Engine::getClipSourcePeaks(
    int32_t trackId, int32_t clipIndex, float* outMinMax, int32_t maxPoints, float* outRms) const {
    if (!outMinMax || maxPoints <= 0) return 0;
    auto t = findTrackAuthoring(trackId);
    if (!t || !audioClipRef(*t, clipIndex)) return 0;
    const AudioClip& clip = (*audioClipRef(*t, clipIndex));
    if (!clip.sample) return 0;
    const SampleBuffer& sb = *clip.sample;
    const int64_t total = sb.frames;
    if (total <= 0) return 0;
    const int32_t buckets = static_cast<int32_t>(std::min<int64_t>(maxPoints, total));
    const int64_t per = total / buckets;
    for (int32_t b = 0; b < buckets; ++b) {
        float mn, mx;
        sb.peakRange(b * per, (b + 1) * per, mn, mx);
        outMinMax[b * 2] = mn;
        outMinMax[b * 2 + 1] = mx;
        if (outRms) outRms[b] = sb.rmsRange(b * per, (b + 1) * per);
    }
    return buckets;
}

// Peaks over the FULL warped material [0..warpBeats], ignoring the trim window — the
// clip editor draws the whole warp so the Start/End brackets can reveal trimmed beats.
// In marker (file) order — the editor mirrors this view and its markers together when the
// clip is reversed, so flipping the peaks alone here would desync them.
int32_t Engine::getClipWarpFullPeaks(
    int32_t trackId, int32_t clipIndex, float* outMinMax, int32_t maxPoints, float* outRms) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || !audioClipRef(*t, clipIndex)) return 0;
    const AudioClip& clip = (*audioClipRef(*t, clipIndex));
    if (!(clip.warpEnabled && clip.warpBeats > 0.0)) return 0;
    return warpPeaksRange(clip, outMinMax, outRms, maxPoints, 0.0, clip.warpBeats);
}

// The clip editor's zoomed-in detail: peaks over just the visible slice, so zooming
// re-resolves the waveform instead of magnifying the whole-clip overview into blocks.
constexpr int32_t kRangePeaksCap = 8192;

int32_t Engine::getClipWarpPeaksRange(int32_t trackId, int32_t clipIndex, double beat0, double beat1, float* outMinMax,
    int32_t maxPoints, float* outRms) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || !audioClipRef(*t, clipIndex)) return 0;
    const AudioClip& clip = (*audioClipRef(*t, clipIndex));
    if (!(clip.warpEnabled && clip.warpBeats > 0.0)) return 0;
    beat0 = std::clamp(beat0, 0.0, clip.warpBeats);
    beat1 = std::clamp(beat1, 0.0, clip.warpBeats);
    return warpPeaksRange(clip, outMinMax, outRms, maxPoints, beat0, beat1, kRangePeaksCap);
}

int32_t Engine::getClipSourcePeaksRange(int32_t trackId, int32_t clipIndex, double frame0, double frame1,
    float* outMinMax, int32_t maxPoints, float* outRms) const {
    if (!outMinMax || maxPoints <= 0) return 0;
    auto t = findTrackAuthoring(trackId);
    if (!t || !audioClipRef(*t, clipIndex)) return 0;
    const AudioClip& clip = (*audioClipRef(*t, clipIndex));
    if (!clip.sample) return 0;
    const SampleBuffer& sb = *clip.sample;
    const double total = static_cast<double>(sb.frames);
    frame0 = std::clamp(frame0, 0.0, total);
    frame1 = std::clamp(frame1, 0.0, total);
    if (!(frame1 > frame0)) return 0;
    const int32_t buckets = std::min(maxPoints, kRangePeaksCap);
    const double per = (frame1 - frame0) / buckets;
    for (int32_t b = 0; b < buckets; ++b) {
        const int64_t f0 = static_cast<int64_t>(std::floor(frame0 + per * b));
        const int64_t f1 = std::max<int64_t>(f0 + 1, static_cast<int64_t>(std::floor(frame0 + per * (b + 1))));
        float mn, mx;
        sb.peakRange(f0, f1, mn, mx);
        outMinMax[b * 2] = mn;
        outMinMax[b * 2 + 1] = mx;
        if (outRms) outRms[b] = sb.rmsRange(f0, f1);
    }
    return buckets;
}

// --- arrangement geometry (M4) ---------------------------------------------

bool Engine::trackInfo(int32_t index, NotaTrackInfo* out) const {
    if (!out || index < 0 || index >= static_cast<int32_t>(authoring_->tracks.size())) return false;
    const Track& t = *authoring_->tracks[index];
    const bool inst = t.type() == TrackType::Instrument;
    const bool ret = t.type() == TrackType::Return;
    const bool grp = t.type() == TrackType::Group;
    out->id = t.id();
    out->type = grp ? 3 : ret ? 2 : (inst ? 1 : 0); // 0=audio,1=instrument,2=return,3=group
    out->clip_count =
        (ret || grp) ? 0 : (inst ? static_cast<int32_t>(t.midiClips.size()) : static_cast<int32_t>(t.clips.size()));
    out->muted = t.mute() ? 1 : 0;
    out->soloed = t.solo() ? 1 : 0;
    out->armed = t.armed() ? 1 : 0;
    out->volume = t.volume();
    out->pan = t.pan();
    out->group_id = t.groupId();
    return true;
}

bool Engine::clipInfo(int32_t trackId, int32_t clipIndex, NotaClipInfo* out) const {
    if (!out) return false;
    auto t = findTrackAuthoring(trackId);
    if (!t) return false;
    if (t->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->midiClips.size())) return false;
        const MidiClip& c = t->midiClips[clipIndex];
        out->start_beat = c.startBeat;
        out->length_beats = c.lengthBeats;
        out->kind = 1;
        out->active = c.active ? 1 : 0;
        return true;
    }
    if (!audioClipRef(*t, clipIndex)) return false;
    const AudioClip& c = (*audioClipRef(*t, clipIndex));
    out->start_beat = c.startBeat;
    out->kind = 0;
    out->active = c.active ? 1 : 0;
    if (c.retainedTiming) {
        out->length_beats = std::max(0.0, secondsToBeat(c.retainedTiming->endSeconds) - c.startBeat);
        return true;
    }
    // Warped clips hold a fixed musical length = the trimmed play window; unwarped
    // length depends on tempo.
    if (c.warpEnabled && c.warpBeats > 0.0) {
        out->length_beats = c.warpPlayLen();
        return true;
    }
    const double spb = transport_.samplesPerBeat();
    const double devSR = transport_.sampleRate();
    if (c.sample && spb > 0.0 && devSR > 0.0 && c.sample->sourceSampleRate > 0.0) {
        const double devFrames =
            static_cast<double>(c.effectiveLength()) * devSR / c.sample->sourceSampleRate / c.pitchRatio();
        out->length_beats = tempoMap() ? secondsToBeat(beatToSeconds(c.startBeat) + devFrames / devSR) - c.startBeat : devFrames / spb;
    } else {
        out->length_beats = 0.0;
    }
    return true;
}

// --- clip editing (M4-2) ---------------------------------------------------
namespace {
// Audio isn't warped: convert between musical beats and *source* sample frames
// at the current tempo/sample-rate.
double audioBeatsToSrcFrames(const AudioClip& c, double beats, double spb, double devSR,
    const TempoMap* map = nullptr, double fromBeat = std::numeric_limits<double>::quiet_NaN()) {
    if (!c.sample || spb <= 0 || devSR <= 0 || c.sample->sourceSampleRate <= 0) return 0.0;
    if (map && !c.warpEnabled) {
        const double start = std::isnan(fromBeat) ? c.startBeat : fromBeat;
        return (map->secondsAt(start + beats) - map->secondsAt(start)) * c.sample->sourceSampleRate * c.pitchRatio();
    }
    return beats * spb * c.sample->sourceSampleRate / devSR * c.pitchRatio();
}
double audioLenBeats(const AudioClip& c, double spb, double devSR, const TempoMap* map = nullptr,
    double fromBeat = std::numeric_limits<double>::quiet_NaN()) {
    if (!c.sample || spb <= 0 || devSR <= 0 || c.sample->sourceSampleRate <= 0) return 0.0;
    const double devFrames =
        static_cast<double>(c.effectiveLength()) * devSR / c.sample->sourceSampleRate / c.pitchRatio();
    const double start = std::isnan(fromBeat) ? c.startBeat : fromBeat;
    return map ? map->beatAt(map->secondsAt(start) + devFrames / devSR) - start : devFrames / spb;
}
// Timeline span (beats) of an audio clip as shown/played: warp uses the play window,
// unwarped uses the source region.
double audioDisplayLenBeats(const AudioClip& c, double spb, double devSR, const TempoMap* map = nullptr,
    double fromBeat = std::numeric_limits<double>::quiet_NaN()) {
    if (c.retainedTiming) {
        const double start = std::isnan(fromBeat) ? c.startBeat : fromBeat;
        const double duration = c.retainedTiming->endSeconds - c.retainedTiming->startSeconds;
        return map ? map->beatAt(map->secondsAt(start) + duration) - start
            : (devSR > 0 && spb > 0 ? duration * devSR / spb : 0.0);
    }
    if (c.warpEnabled && c.warpMarkers.size() >= 2 && c.warpBeats > 0.0) return c.warpPlayLen();
    return audioLenBeats(c, spb, devSR, map, fromBeat);
}
// Source frame just past a REVERSED clip's audible head (its region end) after the left
// edge moved by `deltaBeats`. Trims measure a reversed clip backwards from here.
double audioReverseHead(const AudioClip& c, double deltaBeats, double spb, double devSR, const TempoMap* map = nullptr) {
    double head = c.sourceOffsetFrames + static_cast<double>(c.effectiveLength()) -
                  audioBeatsToSrcFrames(c, deltaBeats, spb, devSR, map);
    if (c.sample) head = std::min(head, static_cast<double>(c.sample->frames));
    return std::max(0.0, head);
}

// Push `start` right until [start, start+len) overlaps no existing clip on the track.
double placeMidiNonOverlap(const Track& t, double start, double len) {
    bool moved = true;
    while (moved) {
        moved = false;
        for (const auto& c : t.midiClips) {
            const double cs = c.startBeat, ce = cs + c.lengthBeats;
            if (start < ce && start + len > cs) {
                start = ce;
                moved = true;
            }
        }
    }
    return start;
}
double placeAudioNonOverlap(const Track& t, const AudioClip& placed, double start, double spb, double devSR, const TempoMap* map = nullptr) {
    bool moved = true;
    while (moved) {
        moved = false;
        for (const auto& c : t.clips) {
            const double cs = c.startBeat, ce = cs + audioDisplayLenBeats(c, spb, devSR, map);
            const double len = audioDisplayLenBeats(placed, spb, devSR, map, start);
            if (start < ce && start + len > cs) {
                start = ce;
                moved = true;
            }
        }
    }
    return start;
}

// --- overwrite / comp: carve existing clips out of a timeline range ---------
// Replace-on-drop: a newly placed clip (recorded / dragged) replaces the region it covers.
// The parts of an existing clip outside the range survive as trimmed remainders.
// The curvature of the lane's segment running through `t` (0 before the first point).
float curveThrough(const AutomationLane& lane, double t) {
    float c = 0.0f;
    for (const auto& q : lane.points) {
        if (q.beat > t + 1e-9) break;
        c = q.curve;
    }
    return c;
}

// Append the lane from `t` up to (not including) its next point, shifted by `shift`: one point
// carrying the rest of the segment through `t`, its curve scaled to end at the next point or at
// `limit`, whichever comes first — exact, as the segment shape is shift-invariant (#591).
void appendLaneFrom(std::vector<AutomationPoint>& out, const AutomationLane& lane, double t, double limit, double shift) {
    out.push_back({t + shift, lane.valueAt(t), AutomationLane::pieceCurve(lane.points, t, limit)});
}

// The last point of `out` (an original point of `src` at its own beat) now ends its segment at
// `end`: shorten its curve so the stretch before `end` keeps its values (#591).
void endSegmentAt(std::vector<AutomationPoint>& out, const std::vector<AutomationPoint>& src, double end) {
    if (!out.empty()) out.back().curve = AutomationLane::pieceCurve(src, out.back().beat, end);
}

// The lane over [a,b] re-based so `a` is 0, playing as it did: the value at each edge plus
// every point strictly inside. Empty when the lane is.
std::vector<AutomationPoint> laneSliceExact(const AutomationLane& lane, double a, double b) {
    constexpr double eps = 1e-9;
    std::vector<AutomationPoint> out;
    if (lane.points.empty()) return out;
    appendLaneFrom(out, lane, a, b, -a);
    for (const auto& q : lane.points)
        if (q.beat > a + eps && q.beat < b - eps) {
            if (!out.empty() && q.beat - a <= out.back().beat + eps) continue;
            out.push_back({q.beat - a, q.value, AutomationLane::pieceCurve(lane.points, q.beat, b)});
        }
    out.push_back({b - a, lane.valueAt(b), 0.0f});
    return out;
}


MidiClip midiCarveLeft(const MidiClip& src, double endLocal) { // keep [start, start+endLocal)
    MidiClip r;
    r.name = src.name;
    r.startBeat = src.startBeat;
    r.lengthBeats = endLocal;
    for (const auto& n : src.notes)
        if (n.startBeat < endLocal) r.notes.push_back(n);
    r.sliceControllersFrom(src, 0.0, endLocal);
    return r;
}
MidiClip midiCarveRight(const MidiClip& src, double startLocal) { // keep [start+startLocal, end)
    MidiClip r;
    r.name = src.name;
    r.startBeat = src.startBeat + startLocal;
    r.lengthBeats = src.lengthBeats - startLocal;
    for (const auto& n : src.notes)
        if (n.startBeat >= startLocal) {
            Note m = n;
            m.startBeat -= startLocal;
            r.notes.push_back(m);
        }
    r.sliceControllersFrom(src, startLocal, r.lengthBeats);
    return r;
}
// Both carves work in PLAYED time, so a reversed clip mirrors: its audible head is the
// region's end, so keeping the first beats keeps the region's tail and vice versa.
template <bool prepareWarp = true>
AudioClip audioCarveLeft(const AudioClip& src, double endLocal, double spb, double devSR, const TempoMap* map = nullptr) {
    AudioClip left = src;
    left.adsr.release = 0.0; // the cut is a new, hard end: the tail's release stays with the right piece
    if (src.warpEnabled && src.warpMarkers.size() >= 2 && src.warpBeats > 0.0) {
        if (src.reversed) {
            left.warpPlayStart = std::max(0.0, src.warpPlayEndEff() - endLocal);
            left.warpPlayEnd = src.warpPlayEndEff();
        } else {
            left.warpPlayEnd = src.warpPlayStart + endLocal;
        }
        if constexpr (prepareWarp) buildWarpCache(left, spb, devSR);
    } else {
        const int64_t keep = static_cast<int64_t>(audioBeatsToSrcFrames(src, endLocal, spb, devSR, map));
        if (src.reversed)
            left.sourceOffsetFrames = src.sourceOffsetFrames + static_cast<double>(src.effectiveLength() - keep);
        left.lengthFrames = keep;
    }
    return left;
}
template <bool prepareWarp = true>
AudioClip audioCarveRight(const AudioClip& src, double startLocal, double spb, double devSR, const TempoMap* map = nullptr) {
    AudioClip right = src;
    right.startBeat = src.startBeat + startLocal;
    right.adsr.attack = 0.0;
    right.adsr.decay = 0.0; // the head's attack/decay stay with the left piece
    if (src.warpEnabled && src.warpMarkers.size() >= 2 && src.warpBeats > 0.0) {
        if (src.reversed) {
            right.warpPlayStart = src.warpPlayStart;
            right.warpPlayEnd = std::max(src.warpPlayStart, src.warpPlayEndEff() - startLocal);
        } else {
            right.warpPlayStart = src.warpPlayStart + startLocal;
            right.warpPlayEnd = src.warpPlayEndEff();
        }
        if constexpr (prepareWarp) buildWarpCache(right, spb, devSR);
    } else {
        const int64_t cut = static_cast<int64_t>(audioBeatsToSrcFrames(src, startLocal, spb, devSR, map));
        if (!src.reversed) // reversed drops the region's tail instead, so the offset stays
            right.sourceOffsetFrames = src.sourceOffsetFrames + static_cast<double>(cut);
        right.lengthFrames = src.effectiveLength() - cut;
    }
    return right;
}
// What a carve leaves out, for a piece cut from `src` over clip-local [a,b]: the clip's
// deactivation and its own part of every envelope (#467). The carves stay lean (a split is a
// hot edit, perf-gate edit-warp-split), so the callers that cut a clip into pieces that stay
// — a split, an overwrite's remainders — add this, and only when the clip has something to
// carry: an active clip without envelopes costs a few compares.
void carryMidiPiece(MidiClip& piece, const MidiClip& src, double a, double b) {
    piece.active = src.active;
    if (!src.velocityEnvelope.points.empty()) {
        piece.velocityEnvelope = src.velocityEnvelope;
        piece.velocityEnvelope.points = laneSliceExact(src.velocityEnvelope, a, b);
    }
    if (!src.volumeEnvelope.points.empty()) {
        piece.volumeEnvelope = src.volumeEnvelope;
        piece.volumeEnvelope.points = laneSliceExact(src.volumeEnvelope, a, b);
    }
}
// An audio piece already holds the whole clip's envelopes (a carve copies the clip); re-base
// them onto the piece, so the right-hand one plays the envelope from where it begins.
void carryAudioPiece(AudioClip& piece, const AudioClip& src, double a, double b) {
    if (!src.volumeEnvelope.points.empty()) piece.volumeEnvelope.points = laneSliceExact(src.volumeEnvelope, a, b);
    if (!src.panEnvelope.points.empty()) piece.panEnvelope.points = laneSliceExact(src.panEnvelope, a, b);
}
bool midiCarriesState(const MidiClip& c) {
    return !c.active || !c.velocityEnvelope.points.empty() || !c.volumeEnvelope.points.empty();
}
bool audioCarriesState(const AudioClip& c) {
    return !c.volumeEnvelope.points.empty() || !c.panEnvelope.points.empty();
}

void storeAudioSplit(Track& track, int32_t index, AudioClip&& left, AudioClip&& right) {
    const auto& old = track.clips.read();
    const auto cut = old.begin() + index;
    // Build the new snapshot once. Detaching and then inserting would copy
    // the discarded clip and grow the vector after the copy.
    std::vector<AudioClip> clips;
    clips.reserve(old.size() + 1);
    clips.insert(clips.end(), old.begin(), cut);
    clips.push_back(std::move(left));
    clips.push_back(std::move(right));
    clips.insert(clips.end(), cut + 1, old.end());
    track.clips.replace(std::move(clips));
}

void midiOverwriteRange(std::vector<MidiClip>& clips, double ns, double ne) {
    std::vector<MidiClip> out;
    out.reserve(clips.size() + 2);
    constexpr double eps = 1e-6;
    for (const auto& c : clips) {
        const double cs = c.startBeat, ce = cs + c.lengthBeats;
        if (ce <= ns + eps || cs >= ne - eps) {
            out.push_back(c);
            continue;
        } // no overlap
        const bool carry = midiCarriesState(c);
        if (ns > cs + eps) { // left remainder
            out.push_back(midiCarveLeft(c, ns - cs));
            if (carry) carryMidiPiece(out.back(), c, 0.0, ns - cs);
        }
        if (ne < ce - eps) { // right remainder
            out.push_back(midiCarveRight(c, ne - cs));
            if (carry) carryMidiPiece(out.back(), c, ne - cs, c.lengthBeats);
        }
    }
    clips.swap(out);
}
void audioOverwriteRange(std::vector<AudioClip>& clips, double ns, double ne, double spb, double devSR, const TempoMap* map = nullptr) {
    std::vector<AudioClip> out;
    out.reserve(clips.size() + 2);
    constexpr double eps = 1e-6;
    for (const auto& c : clips) {
        const double cs = c.startBeat, ce = cs + audioDisplayLenBeats(c, spb, devSR, map);
        if (ce <= ns + eps || cs >= ne - eps) {
            out.push_back(c);
            continue;
        }
        const bool carry = audioCarriesState(c);
        if (ns > cs + eps) {
            out.push_back(audioCarveLeft(c, ns - cs, spb, devSR, map));
            if (carry) carryAudioPiece(out.back(), c, 0.0, ns - cs);
        }
        if (ne < ce - eps) {
            out.push_back(audioCarveRight(c, ne - cs, spb, devSR, map));
            if (carry) carryAudioPiece(out.back(), c, ne - cs, ce - cs);
        }
    }
    clips.swap(out);
}
// A clip clipped to the timeline range [ns,ne] (its intersection), timeline positions
// preserved — used to lift the covered slice for a range duplicate.
// The carves keep a MIDI piece's notes and controllers only, and leave an audio piece's
// envelopes where the whole clip had them. A slice is a piece that moves on its own (range
// duplicate, insert time, section edits — specs/073), so it also keeps the clip's
// deactivation and its own share of the envelopes, as a split's and an overwrite's pieces do
// (carryMidiPiece / carryAudioPiece, #467). (The carves themselves stay lean: a split is a
// hot edit, perf-gate edit-warp-split.)
MidiClip midiSlice(const MidiClip& c, double ns, double ne) {
    const double cs = c.startBeat, ce = cs + c.lengthBeats;
    const double a = std::max(cs, ns), b = std::min(ce, ne);
    MidiClip r = midiCarveLeft(midiCarveRight(c, a - cs), b - a);
    r.active = c.active;
    if (!c.velocityEnvelope.points.empty()) {
        r.velocityEnvelope = c.velocityEnvelope;
        r.velocityEnvelope.points = laneSliceExact(c.velocityEnvelope, a - cs, b - cs);
    }
    if (!c.volumeEnvelope.points.empty()) {
        r.volumeEnvelope = c.volumeEnvelope;
        r.volumeEnvelope.points = laneSliceExact(c.volumeEnvelope, a - cs, b - cs);
    }
    return r;
}
AudioClip audioSlice(const AudioClip& c, double ns, double ne, double spb, double devSR, const TempoMap* map = nullptr) {
    const double cs = c.startBeat, ce = cs + audioDisplayLenBeats(c, spb, devSR, map);
    const double a = std::max(cs, ns), b = std::min(ce, ne);
    // Carve only the edges that are cut: a carve resets that edge's ADSR stages (attack and
    // decay at a new head, release at a new tail), and a piece that keeps the clip's own start
    // or end keeps the user's fade there.
    constexpr double eps = 1e-6;
    AudioClip r = a > cs + eps ? audioCarveRight(c, a - cs, spb, devSR, map) : c;
    if (b < ce - eps) r = audioCarveLeft(r, b - a, spb, devSR, map);
    if (!c.volumeEnvelope.points.empty()) r.volumeEnvelope.points = laneSliceExact(c.volumeEnvelope, a - cs, b - cs);
    if (!c.panEnvelope.points.empty()) r.panEnvelope.points = laneSliceExact(c.panEnvelope, a - cs, b - cs);
    return r;
}

// A split fade (issue #286) is a short ADSR edge at a cut. Clips on one track cannot
// overlap, so it is a fade-out on the left piece and a fade-in on the right — the same
// handles the user can drag — not a hidden declick and not an overlapping crossfade.
// Only raises an edge that is shorter than `fadeBeats`; a longer fade stays as the user
// left it. Each edge is capped at half the piece and at the room the other stages leave.
constexpr double kSplitFadeSeconds = 0.004;

bool raiseSplitEdge(AudioClip& clip, bool fadeIn, bool fadeOut, double fadeBeats, double lenBeats) {
    if (!(fadeBeats > 0.0) || !(lenBeats > 1e-9)) return false;
    bool changed = false;
    if (fadeIn && clip.adsr.attack + 1e-9 < fadeBeats) {
        const double cap = std::min(lenBeats * 0.5, std::max(0.0, lenBeats - clip.adsr.decay - clip.adsr.release));
        const double v = std::min(fadeBeats, cap);
        if (v > clip.adsr.attack + 1e-12) {
            clip.adsr.attack = v;
            changed = true;
        }
    }
    if (fadeOut && clip.adsr.release + 1e-9 < fadeBeats) {
        const double cap = std::min(lenBeats * 0.5, std::max(0.0, lenBeats - clip.adsr.attack - clip.adsr.decay));
        const double v = std::min(fadeBeats, cap);
        if (v > clip.adsr.release + 1e-12) {
            clip.adsr.release = v;
            changed = true;
        }
    }
    return changed;
}
} // namespace

void Engine::overwriteAudioClipsInRange(std::vector<AudioClip>& clips, double ns, double ne, double spb) {
    // The caller measured ns/ne with `spb`. Comp and a loop take use the authoring tempo;
    // a recording that just stopped uses the same clock as the clip it is about to place.
    audioOverwriteRange(clips, ns, ne, spb, transport_.sampleRate(), tempoMap());
}

void Engine::overwriteMidiClipsInRange(std::vector<MidiClip>& clips, double ns, double ne) {
    midiOverwriteRange(clips, ns, ne);
}

AudioClip Engine::sliceAudioClip(const AudioClip& c, double ns, double ne) const {
    return audioSlice(c, ns, ne, authoringSamplesPerBeat(), transport_.sampleRate(), tempoMap());
}

int32_t Engine::pasteAudioFrames(
    int32_t trackId, const float* interleaved, int64_t frames, double startBeat, const std::string& name) {
    if (!interleaved || frames <= 0) return -1;
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return -1;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    if (spb <= 0.0 || devSR <= 0.0) return -1;
    startBeat = std::max(0.0, startBeat);

    auto sb = std::make_shared<SampleBuffer>();
    sb->channels = 2;
    sb->frames = frames;
    sb->sourceSampleRate = devSR; // the capture ran at the device rate
    sb->samples.assign(interleaved, interleaved + static_cast<size_t>(frames) * 2);

    auto nt = cloneTrack(*old);
    const double endBeat = tempoMap() ? secondsToBeat(beatToSeconds(startBeat) + frames / devSR)
        : startBeat + static_cast<double>(frames) / spb;
    audioOverwriteRange(nt->clips.write(), startBeat, endBeat, spb, devSR, tempoMap());
    AudioClip clip;
    clip.sample = std::move(sb);
    clip.startBeat = startBeat;
    clip.lengthFrames = frames;
    clip.name = name;
    nt->clips.write().push_back(std::move(clip));
    const int32_t idx = static_cast<int32_t>(nt->clips.size()) - 1;
    republishWithTrack(trackId, nt);
    lastPlaced_ = {{trackId, idx}};
    return idx;
}

bool Engine::moveClip(int32_t trackId, int32_t clipIndex, double newStartBeat) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return false;
    if (newStartBeat < 0) newStartBeat = 0;
    lastMoveKeptDeviceAuto_ = false;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    auto nt = cloneTrack(*old);
    // The dragged clip overwrites whatever it lands on: pull it out, carve its new range
    // from the remaining clips, then drop it back on top.
    double oldStart = 0, sourceLen = 0, len = 0; // separate lift and landing spans
    if (nt->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->midiClips.size())) return false;
        auto& mc = nt->midiClips.write();
        MidiClip moved = mc[clipIndex];
        oldStart = moved.startBeat;
        sourceLen = len = moved.lengthBeats;
        moved.startBeat = newStartBeat;
        mc.erase(mc.begin() + clipIndex);
        midiOverwriteRange(mc, newStartBeat, newStartBeat + moved.lengthBeats);
        mc.push_back(moved);
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->clips.size())) return false;
        auto& ac = nt->clips.write();
        AudioClip moved = ac[clipIndex];
        oldStart = moved.startBeat;
        sourceLen = audioDisplayLenBeats(moved, spb, devSR, tempoMap());
        moved.startBeat = newStartBeat;
        ac.erase(ac.begin() + clipIndex);
        len = audioDisplayLenBeats(moved, spb, devSR, tempoMap());
        audioOverwriteRange(ac, newStartBeat, newStartBeat + len, spb, devSR, tempoMap());
        ac.push_back(moved);
    }
    // Automation follows the clip within its span (req 8.3.1), unless envelopes are locked.
    if (!automationLock_ && sourceLen > 1e-6 && std::abs(newStartBeat - oldStart) > 1e-9) {
        auto snips = captureClipAutomation(*nt, oldStart, oldStart + sourceLen);
        removeAutomationInRange(*nt, oldStart, oldStart + sourceLen);
        applyClipAutomation(*nt, trackId, snips, newStartBeat, len, /*sameTrack*/ true);
    }
    republishWithTrack(trackId, nt);
    return true;
}

bool Engine::moveClipToTrack(int32_t srcTrackId, int32_t clipIndex, int32_t sourceTrackId, double newStartBeat) {
    if (srcTrackId == sourceTrackId) return moveClip(srcTrackId, clipIndex, newStartBeat);
    auto src = findTrackAuthoring(srcTrackId);
    auto dst = findTrackAuthoring(sourceTrackId);
    if (!src || !dst) return false;
    // Same-type only: instrument→instrument (MIDI) or audio→audio; never a return.
    if (src->type() != dst->type() || src->type() == TrackType::Return) return false;
    if (newStartBeat < 0) newStartBeat = 0;

    lastMoveKeptDeviceAuto_ = false;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    auto nsrc = cloneTrack(*src);
    auto ndst = cloneTrack(*dst);
    double oldStart = 0, sourceLen = 0, len = 0; // separate lift and landing spans
    // The moved clip overwrites what it lands on at the destination.
    if (src->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nsrc->midiClips.size())) return false;
        auto& smc = nsrc->midiClips.write();
        MidiClip clip = smc[clipIndex]; // copy before erasing
        oldStart = clip.startBeat;
        sourceLen = len = clip.lengthBeats;
        clip.startBeat = newStartBeat;
        smc.erase(smc.begin() + clipIndex);
        auto& dmc = ndst->midiClips.write();
        midiOverwriteRange(dmc, newStartBeat, newStartBeat + clip.lengthBeats);
        dmc.push_back(clip);
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nsrc->clips.size())) return false;
        auto& sac = nsrc->clips.write();
        AudioClip clip = sac[clipIndex]; // copy before erasing
        oldStart = clip.startBeat;
        sourceLen = audioDisplayLenBeats(clip, spb, devSR, tempoMap());
        clip.startBeat = newStartBeat;
        sac.erase(sac.begin() + clipIndex);
        len = audioDisplayLenBeats(clip, spb, devSR, tempoMap());
        auto& dac = ndst->clips.write();
        audioOverwriteRange(dac, newStartBeat, newStartBeat + len, spb, devSR, tempoMap());
        dac.push_back(clip);
    }

    // Automation follow across tracks (req 8.3.1/8.3.4). Identical device layout → everything
    // follows, exactly like a same-track move. Otherwise only the mix lanes (volume, pan, sends)
    // move and device/plugin automation stays on the source (its indices are positional); we
    // flag that so the UI can tell the user.
    if (!automationLock_ && sourceLen > 1e-6) {
        auto snips = captureClipAutomation(*nsrc, oldStart, oldStart + sourceLen);
        if (tracksDeviceLayoutMatch(*nsrc, *ndst)) {
            removeAutomationInRange(*nsrc, oldStart, oldStart + sourceLen);
            applyClipAutomation(*ndst, sourceTrackId, snips, newStartBeat, len, /*sameTrack*/ true);
        } else {
            for (const auto& s : snips)
                if (!isMixTarget(s.target)) {
                    lastMoveKeptDeviceAuto_ = true;
                    break;
                }
            // Clear only the mix lanes from the source span; leave device/plugin points in place.
            constexpr double eps = 1e-6;
            bool anyMix = false;
            for (const auto& lane : nsrc->automation)
                if (isMixTarget(lane.target) && !lane.points.empty()) { anyMix = true; break; }
            if (anyMix) {
                for (auto& lane : nsrc->automation.write()) {
                    if (!isMixTarget(lane.target)) continue;
                    auto& pts = lane.points;
                    pts.erase(std::remove_if(pts.begin(), pts.end(),
                                  [&](const AutomationPoint& p) {
                                      return p.beat >= oldStart - eps && p.beat <= oldStart + sourceLen + eps;
                                  }),
                        pts.end());
                }
            }
            applyClipAutomation(*ndst, sourceTrackId, snips, newStartBeat, len, /*sameTrack*/ false);
        }
    }

    // Atomic two-track swap in a single publish (one undo checkpoint).
    pushUndo();
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        if (t->id() == srcTrackId) g->tracks.push_back(nsrc);
        else if (t->id() == sourceTrackId)
            g->tracks.push_back(ndst);
        else
            g->tracks.push_back(t);
    }
    publishRaw(std::move(g));
    return true;
}

bool Engine::moveClipBlock(const std::vector<ClipMoveReq>& moves) {
    lastPlaced_.clear();
    lastMoveKeptDeviceAuto_ = false;
    if (moves.empty() || !authoring_) return false;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();

    // Validate everything up front (all-or-nothing) and clone each touched track once.
    std::map<int32_t, std::shared_ptr<Track>> clones;
    std::set<std::pair<int32_t, int32_t>> seen;
    for (const auto& m : moves) {
        auto src = findTrackAuthoring(m.srcTrackId);
        auto dst = findTrackAuthoring(m.dstTrackId);
        if (!src || !dst || src->type() != dst->type() || src->type() == TrackType::Return) return false;
        if (m.srcTrackId == kMasterTrackId || m.dstTrackId == kMasterTrackId) return false;
        const size_t n = src->type() == TrackType::Instrument ? src->midiClips.size() : src->clips.size();
        if (m.clipIndex < 0 || m.clipIndex >= static_cast<int32_t>(n)) return false;
        if (!seen.emplace(m.srcTrackId, m.clipIndex).second) return false; // same clip twice
        if (!clones.count(m.srcTrackId)) clones[m.srcTrackId] = cloneTrack(*src);
        if (!clones.count(m.dstTrackId)) clones[m.dstTrackId] = cloneTrack(*dst);
    }

    // Snapshot each moving clip (+ the automation in its span) from the pre-move tracks.
    struct Item {
        const ClipMoveReq* req;
        bool midi;
        MidiClip mc;
        AudioClip ac;
        double oldStart, sourceLen, len, newStart;
        bool sameTrack, layoutMatch;
        std::vector<TrackLane> snips;
    };
    std::vector<Item> items;
    items.reserve(moves.size());
    for (const auto& m : moves) {
        const Track& src = *clones[m.srcTrackId];
        Item it{&m, src.type() == TrackType::Instrument, {}, {}, 0, 0, 0, std::max(0.0, m.newStartBeat),
            m.srcTrackId == m.dstTrackId, true, {}};
        if (it.midi) {
            it.mc = src.midiClips[m.clipIndex];
            it.oldStart = it.mc.startBeat;
            it.sourceLen = it.len = it.mc.lengthBeats;
            it.mc.startBeat = it.newStart;
        } else {
            it.ac = src.clips[m.clipIndex];
            it.oldStart = it.ac.startBeat;
            it.sourceLen = audioDisplayLenBeats(it.ac, spb, devSR, tempoMap());
            it.len = audioDisplayLenBeats(it.ac, spb, devSR, tempoMap(), it.newStart);
            it.ac.startBeat = it.newStart;
        }
        it.layoutMatch = it.sameTrack || tracksDeviceLayoutMatch(src, *clones[m.dstTrackId]);
        const bool follow =
            !automationLock_ && it.sourceLen > 1e-6 && (!it.sameTrack || std::abs(it.newStart - it.oldStart) > 1e-9);
        if (follow) it.snips = captureClipAutomation(src, it.oldStart, it.oldStart + it.sourceLen);
        items.push_back(std::move(it));
    }

    // Rebuild each touched track's clip list: clips staying on the track keep their slot (new
    // start), clips leaving are dropped, and every stationary clip is carved by all incoming
    // ranges. Cross-track arrivals are appended afterwards.
    std::map<int32_t, std::vector<std::pair<double, double>>> incoming; // dst track → landing ranges
    for (const auto& it : items) incoming[it.req->dstTrackId].emplace_back(it.newStart, it.newStart + it.len);
    std::map<std::pair<int32_t, int32_t>, size_t> itemOf; // (src track, index) → item
    for (size_t i = 0; i < items.size(); ++i) itemOf[{items[i].req->srcTrackId, items[i].req->clipIndex}] = i;
    std::vector<int32_t> newIndex(items.size(), -1);

    for (auto& [tid, nt] : clones) {
        const auto& ranges = incoming[tid];
        auto rebuild = [&](auto& clips, auto carve) {
            std::remove_reference_t<decltype(clips)> out;
            out.reserve(clips.size() + 2 * ranges.size());
            for (int32_t ci = 0; ci < static_cast<int32_t>(clips.size()); ++ci) {
                auto f = itemOf.find({tid, ci});
                if (f != itemOf.end()) {
                    auto& it = items[f->second];
                    if (!it.sameTrack) continue; // leaves this track
                    newIndex[f->second] = static_cast<int32_t>(out.size());
                    if constexpr (std::is_same_v<std::decay_t<decltype(clips[0])>, MidiClip>) out.push_back(it.mc);
                    else
                        out.push_back(it.ac);
                    continue;
                }
                std::remove_reference_t<decltype(clips)> pieces{clips[ci]};
                for (const auto& [s, e] : ranges) carve(pieces, s, e);
                for (auto& p : pieces) out.push_back(std::move(p));
            }
            clips.swap(out);
        };
        if (nt->type() == TrackType::Instrument)
            rebuild(nt->midiClips.write(), [](std::vector<MidiClip>& v, double s, double e) { midiOverwriteRange(v, s, e); });
        else
            rebuild(nt->clips.write(),
                [&](std::vector<AudioClip>& v, double s, double e) { audioOverwriteRange(v, s, e, spb, devSR, tempoMap()); });
    }
    for (size_t i = 0; i < items.size(); ++i) {
        auto& it = items[i];
        if (it.sameTrack) continue;
        Track& dst = *clones[it.req->dstTrackId];
        if (it.midi) {
            dst.midiClips.write().push_back(it.mc);
            newIndex[i] = static_cast<int32_t>(dst.midiClips.size()) - 1;
        } else {
            dst.clips.write().push_back(it.ac);
            newIndex[i] = static_cast<int32_t>(dst.clips.size()) - 1;
        }
    }

    // Automation follows (req 8.3.1/8.3.4): lift every source span first, then re-land, so
    // one clip's landing never gets erased by another's lift. Cross-track moves between
    // differing device layouts carry only Volume/Pan; device/plugin points stay behind.
    constexpr double eps = 1e-6;
    for (auto& it : items) {
        if (it.snips.empty()) continue;
        Track& src = *clones[it.req->srcTrackId];
        if (it.layoutMatch) {
            removeAutomationInRange(src, it.oldStart, it.oldStart + it.sourceLen);
            continue;
        }
        for (const auto& s : it.snips)
            if (!isMixTarget(s.target)) {
                lastMoveKeptDeviceAuto_ = true;
                break;
            }
        bool anyMix = false;
        for (const auto& lane : src.automation)
            if (isMixTarget(lane.target) && !lane.points.empty()) { anyMix = true; break; }
        if (anyMix) {
            for (auto& lane : src.automation.write()) {
                if (!isMixTarget(lane.target)) continue;
                auto& pts = lane.points;
                pts.erase(std::remove_if(pts.begin(), pts.end(),
                              [&](const AutomationPoint& p) {
                                  return p.beat >= it.oldStart - eps && p.beat <= it.oldStart + it.sourceLen + eps;
                              }),
                    pts.end());
            }
        }
    }
    for (auto& it : items)
        if (!it.snips.empty())
            applyClipAutomation(
                *clones[it.req->dstTrackId], it.req->dstTrackId, it.snips, it.newStart, it.len, it.layoutMatch,
                ClipAutomationPass::Clear);
    for (auto& it : items)
        if (!it.snips.empty())
            applyClipAutomation(
                *clones[it.req->dstTrackId], it.req->dstTrackId, it.snips, it.newStart, it.len, it.layoutMatch,
                ClipAutomationPass::Insert);

    for (size_t i = 0; i < items.size(); ++i) lastPlaced_.emplace_back(items[i].req->dstTrackId, newIndex[i]);

    // Publish every touched track at once — a single undo checkpoint for the whole group.
    pushUndo();
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        auto it = clones.find(t->id());
        g->tracks.push_back(it != clones.end() ? it->second : t);
    }
    publishRaw(std::move(g));
    return true;
}

// --- time-range clip ops (arrangement time-selection) -----------------------
namespace {
bool rangeTouchesTrack(const Track& t, double s, double e, double spb, double devSR, const TempoMap* map = nullptr) {
    constexpr double eps = 1e-6;
    if (t.type() == TrackType::Instrument) {
        for (const auto& c : t.midiClips) {
            double cs = c.startBeat, ce = cs + c.lengthBeats;
            if (ce > s + eps && cs < e - eps) return true;
        }
    } else {
        for (const auto& c : t.clips) {
            double cs = c.startBeat, ce = cs + audioDisplayLenBeats(c, spb, devSR, map);
            if (ce > s + eps && cs < e - eps) return true;
        }
    }
    return false;
}
} // namespace

bool Engine::deleteClipsInRange(const std::vector<int32_t>& trackIds, double start, double end,
                                bool withAutomation) {
    if (end <= start + 1e-9 || trackIds.empty()) return false;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    auto listed = [&](int32_t id) { return std::find(trackIds.begin(), trackIds.end(), id) != trackIds.end(); };
    bool any = false;
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        if (t->type() != TrackType::Return && listed(t->id()) && rangeTouchesTrack(*t, start, end, spb, devSR, tempoMap())) {
            auto nt = cloneTrack(*t);
            if (withAutomation) { // the spans copyRange captured: each clip's slice of the range
                auto clear = [&](double cs, double ce) {
                    if (ce > start + 1e-6 && cs < end - 1e-6)
                        removeAutomationInRange(*nt, std::max(cs, start), std::min(ce, end));
                };
                if (nt->type() == TrackType::Instrument)
                    for (const auto& c : nt->midiClips) clear(c.startBeat, c.startBeat + c.lengthBeats);
                else
                    for (const auto& c : nt->clips) clear(c.startBeat, c.startBeat + audioDisplayLenBeats(c, spb, devSR, tempoMap()));
            }
            if (nt->type() == TrackType::Instrument) midiOverwriteRange(nt->midiClips.write(), start, end);
            else
                audioOverwriteRange(nt->clips.write(), start, end, spb, devSR, tempoMap());
            g->tracks.push_back(nt);
            any = true;
        } else
            g->tracks.push_back(t);
    }
    if (!any) return false;
    pushUndo();
    publishRaw(std::move(g));
    return true;
}

// Cut (not delete) every listed track's clips at both `start` and `end`, so the covered
// slice becomes standalone clip(s). Any clip crossing a boundary is replaced by its
// consecutive slices; clips clear of both boundaries are untouched. One undo step.
bool Engine::splitClipsAtRange(const std::vector<int32_t>& trackIds, double start, double end) {
    if (end <= start + 1e-9 || trackIds.empty()) return false;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    constexpr double eps = 1e-6;
    auto listed = [&](int32_t id) { return std::find(trackIds.begin(), trackIds.end(), id) != trackIds.end(); };
    bool any = false;
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        if (t->type() == TrackType::Return || !listed(t->id()) || !rangeTouchesTrack(*t, start, end, spb, devSR, tempoMap())) {
            g->tracks.push_back(t);
            continue;
        }
        auto nt = cloneTrack(*t);
        bool split = false;
        if (nt->type() == TrackType::Instrument) {
            std::vector<MidiClip> out;
            out.reserve(nt->midiClips.size() + 2);
            for (const auto& c : nt->midiClips) {
                const double cs = c.startBeat, ce = cs + c.lengthBeats;
                int nc = 0;
                double cuts[2];
                if (start > cs + eps && start < ce - eps) cuts[nc++] = start;
                if (end > cs + eps && end < ce - eps) cuts[nc++] = end;
                if (nc == 0) {
                    out.push_back(c);
                    continue;
                }
                double a = cs;
                for (int i = 0; i < nc; ++i) {
                    out.push_back(midiSlice(c, a, cuts[i]));
                    a = cuts[i];
                }
                out.push_back(midiSlice(c, a, ce));
                split = true;
            }
            if (split) nt->midiClips.replace(std::move(out));
        } else {
            std::vector<AudioClip> out;
            out.reserve(nt->clips.size() + 2);
            for (const auto& c : nt->clips) {
                const double cs = c.startBeat, ce = cs + audioDisplayLenBeats(c, spb, devSR, tempoMap());
                int nc = 0;
                double cuts[2];
                if (start > cs + eps && start < ce - eps) cuts[nc++] = start;
                if (end > cs + eps && end < ce - eps) cuts[nc++] = end;
                if (nc == 0) {
                    out.push_back(c);
                    continue;
                }
                const double fadeBeats = splitFades_ ? splitFadeBeats() : 0.0;
                double a = cs;
                auto pushPiece = [&](double from, double to) {
                    AudioClip piece = audioSlice(c, from, to, spb, devSR, tempoMap());
                    if (fadeBeats > 0.0)
                        raiseSplitEdge(piece, from > cs + eps, to < ce - eps, fadeBeats, to - from);
                    out.push_back(std::move(piece));
                };
                for (int i = 0; i < nc; ++i) {
                    pushPiece(a, cuts[i]);
                    a = cuts[i];
                }
                pushPiece(a, ce);
                split = true;
            }
            if (split) nt->clips.replace(std::move(out));
        }
        if (split) {
            g->tracks.push_back(nt);
            any = true;
        } else
            g->tracks.push_back(t);
    }
    if (!any) return false;
    pushUndo();
    publishRaw(std::move(g));
    return true;
}

double Engine::splitFadeBeats() const {
    double bpm = authoringBpm_;
    if (!(bpm > 0.0)) bpm = 120.0;
    return kSplitFadeSeconds * bpm / 60.0;
}

bool Engine::fadeTouchingSplits(const std::vector<std::pair<int32_t, int32_t>>& sel) {
    if (sel.empty() || !authoring_) return false;
    const double fade = splitFadeBeats();
    if (!(fade > 0.0)) return false;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    constexpr double join = 1e-4;
    auto picked = [&](int32_t trackId, int32_t clipIndex) {
        for (const auto& s : sel)
            if (s.first == trackId && s.second == clipIndex) return true;
        return false;
    };
    auto trackPicked = [&](int32_t trackId) {
        for (const auto& s : sel)
            if (s.first == trackId) return true;
        return false;
    };
    bool any = false;
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        if (t->type() != TrackType::Audio || !trackPicked(t->id())) {
            g->tracks.push_back(t);
            continue;
        }
        auto nt = cloneTrack(*t);
        const int n = static_cast<int>(nt->clips.size());
        std::vector<int> order(n);
        for (int i = 0; i < n; ++i) order[i] = i;
        std::sort(order.begin(), order.end(), [&](int a, int b) {
            const double ds = nt->clips[a].startBeat - nt->clips[b].startBeat;
            return ds < 0.0 || (ds == 0.0 && a < b);
        });
        bool changed = false;
        auto& ac = nt->clips.write();
        for (int i = 0; i + 1 < n; ++i) {
            const int li = order[i], ri = order[i + 1];
            if (!picked(t->id(), li) && !picked(t->id(), ri)) continue;
            AudioClip& left = ac[li];
            AudioClip& right = ac[ri];
            const double llen = audioDisplayLenBeats(left, spb, devSR, tempoMap());
            const double rlen = audioDisplayLenBeats(right, spb, devSR, tempoMap());
            if (std::abs((left.startBeat + llen) - right.startBeat) > join) continue;
            if (raiseSplitEdge(left, false, true, fade, llen)) changed = true;
            if (raiseSplitEdge(right, true, false, fade, rlen)) changed = true;
        }
        if (changed) {
            g->tracks.push_back(nt);
            any = true;
        } else
            g->tracks.push_back(t);
    }
    if (!any) return false;
    pushUndo();
    publishRaw(std::move(g));
    return true;
}

double Engine::duplicateRange(const std::vector<int32_t>& trackIds, double start, double end) {
    if (end <= start + 1e-9 || trackIds.empty()) return -1.0;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    const double len = end - start;
    constexpr double eps = 1e-6;
    auto listed = [&](int32_t id) { return std::find(trackIds.begin(), trackIds.end(), id) != trackIds.end(); };
    bool any = false;
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        if (t->type() == TrackType::Return || !listed(t->id()) || !rangeTouchesTrack(*t, start, end, spb, devSR, tempoMap())) {
            g->tracks.push_back(t);
            continue;
        }
        auto nt = cloneTrack(*t);
        if (nt->type() == TrackType::Instrument) {
            std::vector<MidiClip> slices;
            for (auto& c : nt->midiClips) {
                double cs = c.startBeat, ce = cs + c.lengthBeats;
                if (ce > start + eps && cs < end - eps) {
                    auto s = midiSlice(c, start, end);
                    s.startBeat += len;
                    slices.push_back(std::move(s));
                }
            }
            auto& mc = nt->midiClips.write();
            midiOverwriteRange(mc, end, end + len); // the copy overwrites what it lands on (2.8)
            for (auto& s : slices) mc.push_back(std::move(s));
        } else {
            std::vector<AudioClip> slices;
            bool changedSpan = false;
            for (auto& c : nt->clips) {
                double cs = c.startBeat, ce = cs + audioDisplayLenBeats(c, spb, devSR, tempoMap());
                if (ce > start + eps && cs < end - eps) {
                    auto s = audioSlice(c, start, end, spb, devSR, tempoMap());
                    const double sourceLen = audioDisplayLenBeats(s, spb, devSR, tempoMap());
                    s.startBeat += len;
                    changedSpan |= std::abs(audioDisplayLenBeats(s, spb, devSR, tempoMap()) - sourceLen) > eps;
                    slices.push_back(std::move(s));
                }
            }
            // Natural-rate copies can grow or shrink in beats after placement. Carve
            // their actual landing spans before inserting any copy. When lengths stay
            // the same, retain the selected range's existing silence/gap semantics.
            auto& ac = nt->clips.write();
            if (changedSpan) {
                for (const auto& s : slices)
                    audioOverwriteRange(ac, s.startBeat,
                        s.startBeat + audioDisplayLenBeats(s, spb, devSR, tempoMap()), spb, devSR, tempoMap());
            } else
                audioOverwriteRange(ac, end, end + len, spb, devSR, tempoMap());
            for (auto& s : slices) ac.push_back(std::move(s));
        }
        g->tracks.push_back(nt);
        any = true;
    }
    if (!any) return -1.0;
    pushUndo();
    publishRaw(std::move(g));
    return len;
}

// --- insert time (Insert Silence ⌘⇧I / Duplicate Time ⌘⇧D) ----------------------
namespace {
// The lane's curve over [a,b] re-based so `a` is 0 (laneSliceExact: the value at each edge and
// every point strictly inside, a curved segment cut at either end keeping its shape).
std::vector<AutomationPoint> laneSlice(const AutomationLane& lane, double a, double b) {
    return laneSliceExact(lane, a, b);
}

// Opens a `len`-beat gap at `at`: points at or after `at` move right. With `fill` (a
// laneSlice `len` long) the gap plays that curve; without, it holds the lane's value at `at`.
// False when the lane didn't change.
bool laneInsertGap(AutomationLane& lane, double at, double len, const std::vector<AutomationPoint>* fill) {
    if (lane.points.empty()) return false;
    constexpr double eps = 1e-9;
    const float v = lane.valueAt(at);
    auto& p = lane.points;
    const auto mid = std::find_if(p.begin(), p.end(), [&](const AutomationPoint& q) { return q.beat >= at - eps; });
    const bool before = mid != p.begin(), after = mid != p.end();
    if (!fill && !after) return false;
    std::vector<AutomationPoint> out;
    out.reserve(p.size() + (fill ? fill->size() + 1 : 2));
    out.insert(out.end(), p.begin(), mid);
    if (before) endSegmentAt(out, p, at);
    // After the gap the lane resumes the segment that ran through `at`, its curve scaled to
    // what is left of it, so the tail keeps its shape (#591).
    const float tail = AutomationLane::pieceCurve(p, at, std::numeric_limits<double>::infinity());
    if (fill) {
        out.push_back({at, v, 0.0f}); // a step from the left side into the copy
        for (auto q : *fill) {
            q.beat += at;
            out.push_back(q);
        }
        if (!fill->empty()) out.back().curve = tail;
    } else if (before) {
        out.push_back({at, v, 0.0f});
        out.push_back({at + len, v, tail});
    }
    for (auto it = mid; it != p.end(); ++it) {
        auto q = *it;
        q.beat += len;
        out.push_back(q);
    }
    p.swap(out);
    return true;
}
} // namespace

bool Engine::insertTime(double at, double len, bool duplicate) {
    at = std::max(0.0, at);
    if (len <= 1e-9) return false;
    if (duplicate && at - len < -1e-9) return false;
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    if (!insertTimeInto(*g, at, len, duplicate)) return false;
    pushUndo();
    publishRaw(std::move(g));
    return true;
}

bool Engine::insertTimeInto(Graph& g, double at, double len, bool duplicate) {
    const double src = at - len; // Duplicate Time copies [src, at) into the gap
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    constexpr double eps = 1e-6;

    auto shiftLane = [&](AutomationLane& lane) {
        if (!duplicate) return laneInsertGap(lane, at, len, nullptr);
        if (lane.points.empty() || lane.points.back().beat < src - eps) return laneInsertGap(lane, at, len, nullptr);
        const auto fill = laneSlice(lane, src, at);
        return laneInsertGap(lane, at, len, &fill);
    };
    // A clone of `t` with the gap opened (and filled), or null when nothing in it moved.
    auto shiftTrack = [&](const Track& t) -> std::shared_ptr<Track> {
        auto nt = cloneTrack(t);
        bool changed = false;
        if (nt->type() == TrackType::Instrument) {
            std::vector<MidiClip> out;
            out.reserve(nt->midiClips.size() + 2);
            std::vector<MidiClip> copies;
            for (const auto& c : nt->midiClips) {
                const double cs = c.startBeat, ce = cs + c.lengthBeats;
                if (duplicate && ce > src + eps && cs < at - eps) {
                    auto s = midiSlice(c, src, at);
                    s.startBeat += len;
                    copies.push_back(std::move(s));
                }
                if (ce <= at + eps) {
                    out.push_back(c);
                    continue;
                }
                if (cs < at - eps) { // crosses the insert point: cut it there
                    out.push_back(midiSlice(c, cs, at));
                    auto r = midiSlice(c, at, ce);
                    r.startBeat += len;
                    out.push_back(std::move(r));
                } else {
                    auto m = c;
                    m.startBeat += len;
                    out.push_back(std::move(m));
                }
                changed = true;
            }
            changed |= !copies.empty();
            for (auto& c : copies) out.push_back(std::move(c));
            if (changed) nt->midiClips.replace(std::move(out));
        } else if (nt->type() == TrackType::Audio) {
            std::vector<AudioClip> out;
            out.reserve(nt->clips.size() + 2);
            std::vector<AudioClip> copies;
            for (const auto& c : nt->clips) {
                const double cs = c.startBeat, ce = cs + audioDisplayLenBeats(c, spb, devSR, tempoMap());
                if (duplicate && ce > src + eps && cs < at - eps) {
                    auto s = audioSlice(c, src, at, spb, devSR, tempoMap());
                    s.startBeat += len;
                    copies.push_back(std::move(s));
                }
                if (ce <= at + eps) {
                    out.push_back(c);
                    continue;
                }
                if (cs < at - eps) {
                    out.push_back(audioSlice(c, cs, at, spb, devSR, tempoMap()));
                    auto r = audioSlice(c, at, ce, spb, devSR, tempoMap());
                    r.startBeat += len;
                    out.push_back(std::move(r));
                } else {
                    auto m = c;
                    m.startBeat += len;
                    out.push_back(std::move(m));
                }
                changed = true;
            }
            changed |= !copies.empty();
            for (auto& c : copies) out.push_back(std::move(c));
            if (changed) nt->clips.replace(std::move(out));
        }
        // The master Tempo lane (specs/099) is the ruler itself, not content on it: time and
        // section edits leave it where it is, as they left the tempo map before it was a lane.
        bool hasShiftLanes = false;
        for (const auto& lane : nt->automation)
            if (lane.target != AutomationTarget::Tempo && !lane.points.empty()) { hasShiftLanes = true; break; }
        if (hasShiftLanes) {
            for (auto& lane : nt->automation.write())
                if (lane.target != AutomationTarget::Tempo) changed |= shiftLane(lane);
        }
        return changed ? nt : nullptr;
    };

    bool any = false;
    any |= shiftLane(g.masterVolume);
    if (g.masterTrack)
        if (auto nm = shiftTrack(*g.masterTrack)) {
            g.masterTrack = nm;
            any = true;
        }
    g.tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        if (auto nt = shiftTrack(*t)) {
            g.tracks.push_back(nt);
            any = true;
        } else
            g.tracks.push_back(t);
    }
    return any;
}

// --- section edits with content (specs/073) ----------------------------------------
// Moving, duplicating or deleting a section carries everything in its span. A move is a
// remap of a window [lo,hi) tiled by regions that each shift by their own offset (the moved
// section one way, the material it passes the other), so clips, lanes, takes and sections
// all follow the same map and cannot drift apart. Clips are cut where a region ends, like
// Insert silence; each lane plays every region's own curve, stepping at a join.
namespace {

constexpr double kSecEps = 1e-6;

// A partial take's first played frame moves by beats; its frame-zero origin must
// be solved in seconds so later comp swipes still address the same source audio.
void shiftTake(AudioTake& take, double offset) {
    if (take.tempoMap && take.sample && take.sample->sourceSampleRate > 0.0) {
        const double start = take.beatAtFrame(take.sourceOffsetFrames) + offset;
        take.originBeat = take.tempoMap->beatAt(take.tempoMap->secondsAt(start) -
            take.sourceOffsetFrames / take.sample->sourceSampleRate);
    } else
        take.originBeat += offset;
}

const TimeRegion* regionAt(const std::vector<TimeRegion>& rs, double t) {
    for (const auto& r : rs)
        if (t >= r.start - kSecEps && t < r.end - kSecEps) return &r;
    return nullptr;
}

// Cut every clip crossing a region edge and shift each piece by its region's offset (dropped
// regions lose theirs); what lies outside [lo,hi) stays. True when a clip was touched.
template <class Clip, class LenFn, class SliceFn>
bool remapClips(std::vector<Clip>& clips, double lo, double hi, const std::vector<TimeRegion>& rs, LenFn len,
                SliceFn slice) {
    std::vector<Clip> out;
    out.reserve(clips.size() + 4);
    bool changed = false;
    for (const auto& c : clips) {
        const double cs = c.startBeat, ce = cs + len(c);
        if (ce <= lo + kSecEps || cs >= hi - kSecEps) {
            out.push_back(c);
            continue;
        }
        changed = true;
        if (cs < lo - kSecEps) out.push_back(slice(c, cs, lo));
        for (const auto& r : rs) {
            const double a = std::max(cs, r.start), b = std::min(ce, r.end);
            if (r.drop || b <= a + kSecEps) continue;
            Clip piece = a <= cs + kSecEps && b >= ce - kSecEps ? c : slice(c, a, b);
            piece.startBeat += r.offset;
            out.push_back(std::move(piece));
        }
        if (ce > hi + kSecEps) out.push_back(slice(c, hi, ce));
    }
    clips.swap(out);
    return changed;
}

// Two points on one beat make a step, but AutomationLane::valueAt returns the first (outgoing)
// value exactly on that beat — so a section starting there would begin with its neighbour's
// setting for a block. The outgoing point moves a hair earlier (a millionth of a beat, under a
// sample at any tempo), so the incoming value holds from the join itself; where there is no
// room for it (beat 0, or right after another point) it goes, and an equal pair is merged.
void settleJoins(std::vector<AutomationPoint>& pts) {
    constexpr double eps = 1e-9, nudge = 1e-6;
    std::vector<AutomationPoint> out;
    out.reserve(pts.size());
    for (size_t i = 0; i < pts.size(); ++i) {
        const bool join = i + 1 < pts.size() && std::abs(pts[i + 1].beat - pts[i].beat) < eps;
        if (!join) {
            out.push_back(pts[i]);
            continue;
        }
        if (pts[i + 1].value == pts[i].value) continue; // same value: the incoming point alone
        AutomationPoint q = pts[i];
        q.beat -= nudge;
        if (q.beat < 0.0 || (!out.empty() && out.back().beat > q.beat - eps)) continue; // no room: drop it
        out.push_back(q);
    }
    pts.swap(out);
}

// Rebuild the lane over [lo,hi): points before and after keep their place, each kept region's
// curve (laneSlice: exact values at both edges) is laid at its new start, in new order. Every
// cut and join holds the value the original had there (FR-005). False when the lane is empty
// or holds one value through the window.
bool laneRemap(AutomationLane& lane, double lo, double hi, const std::vector<TimeRegion>& rs) {
    constexpr double eps = 1e-9;
    auto& p = lane.points;
    if (p.empty() || p.back().beat < lo - eps) return false;
    if (std::isfinite(hi) && p.front().beat > hi + eps) return false;

    std::vector<AutomationPoint> out;
    out.reserve(p.size() + 2 * rs.size() + 2);
    for (const auto& q : p)
        if (q.beat < lo - eps) out.push_back(q);
    endSegmentAt(out, p, lo);
    out.push_back({lo, lane.valueAt(lo), 0.0f}); // the left side ends (or holds) as it did

    std::vector<const TimeRegion*> order;
    for (const auto& r : rs)
        if (!r.drop) order.push_back(&r);
    std::sort(order.begin(), order.end(),
              [](const TimeRegion* a, const TimeRegion* b) { return a->start + a->offset < b->start + b->offset; });
    for (const TimeRegion* r : order) {
        const double at = r->start + r->offset;
        if (std::isfinite(r->end)) {
            for (auto q : laneSlice(lane, r->start, r->end)) {
                q.beat += at;
                out.push_back(q);
            }
        } else { // to the end of the song: the curve from its start, then every later point
            appendLaneFrom(out, lane, r->start, std::numeric_limits<double>::infinity(), r->offset);
            for (const auto& q : p)
                if (q.beat > r->start + eps) out.push_back({q.beat + r->offset, q.value, q.curve});
        }
    }

    if (std::isfinite(hi)) {
        // The right side starts (or holds) on hi as it did, playing the rest of the segment
        // that ran through it.
        const auto right = std::find_if(p.begin(), p.end(), [&](const AutomationPoint& q) { return q.beat > hi + eps; });
        appendLaneFrom(out, lane, hi, std::numeric_limits<double>::infinity(), 0.0);
        out.insert(out.end(), right, p.end());
    }
    settleJoins(out);
    p.swap(out);
    return true;
}

// The lane with a copy of [a,b) inserted at b (Duplicate with content): the original up to b,
// the copy, then the rest from b on, later by the section's length — every piece playing as
// it did, cuts laid as in laneRemap. False when the lane is empty or holds one value from a on.
bool laneDuplicate(AutomationLane& lane, double a, double b) {
    constexpr double eps = 1e-9;
    auto& p = lane.points;
    if (p.empty() || p.back().beat < a - eps) return false;
    const double len = b - a;
    std::vector<AutomationPoint> out;
    out.reserve(p.size() * 2 + 4);
    for (const auto& q : p)
        if (q.beat < b - eps) out.push_back(q);
    endSegmentAt(out, p, b);
    out.push_back({b, lane.valueAt(b), 0.0f}); // the left side ends as it did
    for (auto q : laneSliceExact(lane, a, b)) {
        q.beat += b;
        out.push_back(q);
    }
    appendLaneFrom(out, lane, b, std::numeric_limits<double>::infinity(), len);
    for (const auto& q : p)
        if (q.beat > b + eps) out.push_back({q.beat + len, q.value, q.curve});
    settleJoins(out);
    p.swap(out);
    return true;
}

} // namespace

void Engine::remapTimeline(double lo, double hi, const std::vector<TimeRegion>& rs, std::vector<Section> sections) {
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    auto remapTrack = [&](const Track& t) -> std::shared_ptr<Track> {
        auto nt = cloneTrack(t);
        bool changed = false;
        if (nt->type() == TrackType::Instrument && !nt->midiClips.empty())
            changed |= remapClips(
                nt->midiClips.write(), lo, hi, rs, [](const MidiClip& c) { return c.lengthBeats; },
                [](const MidiClip& c, double a, double b) { return midiSlice(c, a, b); });
        else if (nt->type() == TrackType::Audio && !nt->clips.empty())
            changed |= remapClips(
                nt->clips.write(), lo, hi, rs, [&](const AudioClip& c) { return audioDisplayLenBeats(c, spb, devSR, tempoMap()); },
                [&](const AudioClip& c, double a, double b) { return audioSlice(c, a, b, spb, devSR, tempoMap()); });
        {
            bool hasLanes = false;
            for (const auto& lane : nt->automation)
                if (lane.target != AutomationTarget::Tempo && !lane.points.empty()) { hasLanes = true; break; }
            if (hasLanes) {
                for (auto& lane : nt->automation.write()) // not the master Tempo lane: the ruler stays (specs/099)
                    if (lane.target != AutomationTarget::Tempo) changed |= laneRemap(lane, lo, hi, rs);
            }
        }
        // A take travels with the region its first played frame is in, so the comp sections
        // still where it put them stay on it (specs/067).
        for (size_t ki = 0; ki < nt->takes.size(); ++ki) {
            const auto& k = nt->takes[ki];
            if (const TimeRegion* r = regionAt(rs, k.beatAtFrame(k.sourceOffsetFrames));
                r && !r->drop && r->offset != 0.0) {
                shiftTake(nt->takes.write()[ki], r->offset);
                changed = true;
            }
        }
        return changed ? nt : nullptr;
    };

    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    laneRemap(g->masterVolume, lo, hi, rs);
    if (g->masterTrack)
        if (auto nm = remapTrack(*g->masterTrack)) g->masterTrack = nm;
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        auto nt = remapTrack(*t);
        g->tracks.push_back(nt ? nt : t);
    }
    std::stable_sort(sections.begin(), sections.end(),
                     [](const Section& a, const Section& b) { return a.startBeat < b.startBeat; });
    g->sections = std::move(sections);
    pushUndo();
    publishRaw(std::move(g));
}

bool Engine::sectionOverlaps(int32_t index) const {
    const auto& ss = sections();
    if (index < 0 || index >= static_cast<int32_t>(ss.size())) return false;
    const Section& s = ss[index];
    for (int32_t i = 0; i < static_cast<int32_t>(ss.size()); ++i) {
        if (i == index) continue;
        const double a = std::max(s.startBeat, ss[i].startBeat);
        const double b = std::min(s.startBeat + s.lengthBeats, ss[i].startBeat + ss[i].lengthBeats);
        if (b - a > kSecEps) return true;
    }
    return false;
}

namespace {
// True when `beat` lies strictly inside a section's span — a cut there would split it.
bool insideSection(const std::vector<Section>& ss, double beat) {
    for (const auto& s : ss)
        if (beat > s.startBeat + kSecEps && beat < s.startBeat + s.lengthBeats - kSecEps) return true;
    return false;
}
} // namespace

bool Engine::moveSection(int32_t index, int32_t toBoundary) {
    if (!authoring_) return false;
    const auto& ss = authoring_->sections;
    const auto n = static_cast<int32_t>(ss.size());
    if (index < 0 || index >= n || toBoundary < 0 || toBoundary > n) return false;
    if (toBoundary == index || toBoundary == index + 1) return false; // already there
    if (sectionOverlaps(index)) return false;
    double end = 0.0; // "after the last section": the end of the song's structure
    for (const auto& s : ss) end = std::max(end, s.startBeat + s.lengthBeats);
    const double a = ss[index].startBeat, b = a + ss[index].lengthBeats, len = b - a;
    const double d = toBoundary < n ? ss[toBoundary].startBeat : end;
    if (insideSection(ss, d)) return false;

    std::vector<TimeRegion> rs;
    double lo, hi;
    if (d <= a) { // earlier: [d,a) moves right by the section's length, the section lands on d
        lo = d;
        hi = b;
        rs.push_back({d, a, len, false});
        rs.push_back({a, b, d - a, false});
    } else { // later: [b,d) moves left, the section lands so it ends on d
        lo = a;
        hi = d;
        rs.push_back({a, b, d - b, false});
        rs.push_back({b, d, -len, false});
    }
    std::vector<Section> next = ss;
    for (auto& s : next)
        if (const TimeRegion* r = regionAt(rs, s.startBeat)) s.startBeat += r->offset;
    remapTimeline(lo, hi, rs, std::move(next));
    return true;
}

bool Engine::deleteSectionWithContent(int32_t index) {
    if (!authoring_) return false;
    const auto& ss = authoring_->sections;
    if (index < 0 || index >= static_cast<int32_t>(ss.size()) || sectionOverlaps(index)) return false;
    const double a = ss[index].startBeat, b = a + ss[index].lengthBeats, len = b - a;
    constexpr double inf = std::numeric_limits<double>::infinity();
    const std::vector<TimeRegion> rs{{a, b, 0.0, true}, {b, inf, -len, false}};
    std::vector<Section> next;
    next.reserve(ss.size());
    for (int32_t i = 0; i < static_cast<int32_t>(ss.size()); ++i) {
        if (i == index) continue;
        Section s = ss[i];
        if (s.startBeat >= b - kSecEps) s.startBeat -= len;
        next.push_back(std::move(s));
    }
    // Take lanes that start in the deleted span — picked before the remap shifts later ones in.
    std::set<int32_t> inSpan;
    for (const auto& t : authoring_->tracks)
        for (const auto& k : t->takes)
            if (const double ks = k.beatAtFrame(k.sourceOffsetFrames); ks >= a - kSecEps && ks < b - kSecEps)
                inSpan.insert(k.id);
    remapTimeline(a, inf, rs, std::move(next));
    if (inSpan.empty()) return true;
    // Such a take goes with the section, unless a comp clip still plays from it elsewhere
    // (specs/067).
    auto g = std::make_shared<Graph>(*authoring_);
    bool dropped = false;
    for (auto& t : g->tracks) {
        auto gone = [&](const AudioTake& k) {
            return inSpan.count(k.id) && std::none_of(t->clips.begin(), t->clips.end(), [&](const AudioClip& c) { return c.takeId == k.id; });
        };
        if (std::none_of(t->takes.begin(), t->takes.end(), gone)) continue;
        auto nt = cloneTrack(*t);
        std::erase_if(nt->takes.write(), gone);
        t = nt;
        dropped = true;
    }
    if (dropped) publishRaw(std::move(g)); // part of the same undo step
    return true;
}

bool Engine::duplicateSectionWithContent(int32_t index) {
    if (!authoring_) return false;
    const auto& ss = authoring_->sections;
    if (index < 0 || index >= static_cast<int32_t>(ss.size()) || sectionOverlaps(index)) return false;
    const double a = ss[index].startBeat, b = a + ss[index].lengthBeats, len = b - a;
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    insertTimeInto(*g, b, len, true); // nothing to copy is fine: the section still doubles
    // Automation: Duplicate time's gap closes a curved segment cut at b with a straight line, so
    // the lanes are rebuilt from the originals the way a move lays them (laneDuplicate).
    auto redoLanes = [&](std::shared_ptr<Track>& t, const Track& orig) {
        if (std::none_of(orig.automation.begin(), orig.automation.end(), [](const TrackLane& l) { return !l.points.empty(); }))
            return;
        auto nt = cloneTrack(*t);
        auto& autos = nt->automation.write();
        for (size_t j = 0; j < autos.size() && j < orig.automation.size(); ++j) {
            autos[j].points = orig.automation[j].points;
            if (autos[j].target != AutomationTarget::Tempo) laneDuplicate(autos[j], a, b); // specs/099
        }
        t = nt;
    };
    for (size_t i = 0; i < g->tracks.size() && i < authoring_->tracks.size(); ++i) redoLanes(g->tracks[i], *authoring_->tracks[i]);
    if (g->masterTrack && authoring_->masterTrack) redoLanes(g->masterTrack, *authoring_->masterTrack);
    g->masterVolume = authoring_->masterVolume;
    laneDuplicate(g->masterVolume, a, b);
    // Take lanes: later ones move with the song; one starting in the section gets a copy (a new
    // id, number and recording group) under the copied section, and the copied comp clips point at it so the
    // copy can be comped on its own (specs/067).
    auto takeStart = [](const AudioTake& k) { return k.beatAtFrame(k.sourceOffsetFrames); };
    for (auto& t : g->tracks) {
        if (t->takes.empty()) continue;
        auto nt = cloneTrack(*t);
        std::map<int32_t, int32_t> copied; // old take id -> its copy's
        std::map<int32_t, int32_t> groups; // old recording group -> its copy's: Flatten reads a
                                           // group's origin from its first take
        int32_t number = 0;
        for (const auto& k : nt->takes) number = std::max(number, k.number);
        std::vector<AudioTake> copies;
        {
            auto& takes = nt->takes.write();
            for (auto& k : takes) {
                const double ks = takeStart(k);
                if (ks >= b - kSecEps) shiftTake(k, len);
                else if (ks >= a - kSecEps) {
                    AudioTake c = k;
                    c.id = ++nextTakeId_;
                    c.number = ++number;
                    shiftTake(c, len);
                    auto [git, fresh] = groups.try_emplace(k.group, 0);
                    if (fresh) git->second = ++nextTakeGroup_;
                    c.group = git->second;
                    copied[k.id] = c.id;
                    copies.push_back(std::move(c));
                }
            }
            for (auto& c : copies) takes.push_back(std::move(c));
        }
        if (!copied.empty()) {
            for (auto& c : nt->clips.write()) // the copies insertTimeInto laid in [b, b+len)
                if (c.takeId != 0 && c.startBeat >= b - kSecEps && c.startBeat < b + len - kSecEps)
                    if (auto it = copied.find(c.takeId); it != copied.end()) c.takeId = it->second;
        }
        t = nt;
    }
    std::vector<Section> next;
    next.reserve(ss.size() + 1);
    for (const auto& s0 : ss) {
        Section s = s0;
        if (s.startBeat >= b - kSecEps) s.startBeat += len;
        next.push_back(std::move(s));
    }
    Section copy = ss[index];
    copy.startBeat = b;
    next.push_back(std::move(copy));
    std::stable_sort(next.begin(), next.end(),
                     [](const Section& x, const Section& y) { return x.startBeat < y.startBeat; });
    g->sections = std::move(next);
    pushUndo();
    publishRaw(std::move(g));
    return true;
}

// --- consolidate (⌘J): one clip per track over a range ------------------------
namespace {
// One source clip's audible slice [a,b) of a consolidate range (timeline beats), with the
// clip's start and its envelope (null/empty = unity) for stitching.
struct EnvSpan {
    double a, b, clipStart;
    const AutomationLane* lane;
};

// Stitch per-clip envelopes into one lane in consolidated-clip-local beats: each span keeps
// its clip's curve, clips without one and the gaps between clips hold unity, and a boundary
// between two clips is a step (two points on the same beat). Empty when no span carries an
// envelope, so the result keeps the no-envelope fast path.
AutomationLane stitchEnvelopes(const std::vector<EnvSpan>& spans, double start, double end) {
    AutomationLane out;
    if (std::none_of(spans.begin(), spans.end(), [](const EnvSpan& s) { return s.lane && !s.lane->points.empty(); }))
        return out;
    auto add = [&](double beat, float v, float curve = 0.0f) { out.points.push_back({beat - start, v, curve}); };
    double cursor = start;
    for (const auto& s : spans) {
        const double a = std::max(s.a, cursor), b = s.b;
        if (b <= a) continue;
        if (a > cursor) {
            add(cursor, 1.0f);
            add(a, 1.0f);
        }
        const bool has = s.lane && !s.lane->points.empty();
        // Each piece keeps its curve scaled to the part of its segment inside the span (#591).
        const double la = a - s.clipStart, lb = b - s.clipStart;
        add(a, has ? s.lane->valueAt(la) : 1.0f, has ? AutomationLane::pieceCurve(s.lane->points, la, lb) : 0.0f);
        if (has)
            for (const auto& p : s.lane->points) {
                const double x = s.clipStart + p.beat;
                if (x > a && x < b) add(x, p.value, AutomationLane::pieceCurve(s.lane->points, p.beat, lb));
            }
        add(b, has ? s.lane->valueAt(b - s.clipStart) : 1.0f);
        cursor = b;
    }
    if (cursor < end) {
        add(cursor, 1.0f);
        add(end, 1.0f);
    }
    return out;
}

// The covered MIDI clips merged into one clip over [s,e): exactly the notes that play —
// a note must start inside its clip's window and the range, and its tail stops at its clip's
// end (or the range end), as playback cuts it. Velocity envelopes are baked into the notes.
MidiClip consolidateMidiClips(const std::vector<MidiClip>& clips, double s, double e) {
    constexpr double eps = 1e-6;
    std::vector<const MidiClip*> src;
    for (const auto& c : clips)
        if (c.startBeat + c.lengthBeats > s + eps && c.startBeat < e - eps) src.push_back(&c);
    std::sort(src.begin(), src.end(), [](const MidiClip* x, const MidiClip* y) { return x->startBeat < y->startBeat; });

    MidiClip out;
    out.startBeat = s;
    out.lengthBeats = e - s;
    for (const MidiClip* c : src)
        if (!c->name.empty()) {
            out.name = c->name;
            break;
        }
    std::vector<EnvSpan> spans;
    for (const MidiClip* c : src) {
        if (!c->active) continue; // a deactivated clip is silent
        const double cs = c->startBeat, ce = std::min(cs + c->lengthBeats, e);
        spans.push_back({std::max(cs, s), ce, cs, &c->volumeEnvelope});
        const bool hasVel = !c->velocityEnvelope.points.empty();
        for (const Note& n : c->notes) {
            // A note starting before its clip (#56) sounds from the clip start, as in playback.
            if (n.startBeat >= c->lengthBeats || n.startBeat + n.lengthBeats <= 0.0) continue;
            const double on = cs + std::max(0.0, n.startBeat);
            if (on < s - eps || on >= e - eps) continue;
            Note m = n;
            m.startBeat = std::max(0.0, on - s);
            m.lengthBeats = std::min(cs + n.startBeat + n.lengthBeats, ce) - on;
            if (m.lengthBeats <= 0.0) continue;
            if (hasVel) m.velocity = n.velocity * std::clamp(c->velocityEnvelope.valueAt(n.startBeat), 0.0f, 1.0f);
            out.notes.push_back(m);
        }
    }
    out.volumeEnvelope = stitchEnvelopes(spans, s, e);
    // Controllers (specs/020): each clip's piece in turn; where a clip ends holding a pedal down
    // or the wheel bent, it goes back to rest there, as playback releases it.
    std::vector<int32_t> ctls;
    for (const MidiClip* c : src)
        for (const auto& cv : c->controllers)
            if (cv && std::find(ctls.begin(), ctls.end(), cv->ctl) == ctls.end()) ctls.push_back(cv->ctl);
    for (int32_t ctl : ctls) {
        std::vector<AutomationPoint> pts;
        for (const MidiClip* c : src) {
            if (!c->active) continue;
            const ControllerCurve* cv = c->controller(ctl);
            if (!cv) continue;
            const double cs = c->startBeat, a = std::max(cs, s), b = std::min(cs + c->lengthBeats, e);
            if (b <= a) continue;
            for (auto p : sliceCtlPoints(*cv, a - cs, b - cs)) {
                p.beat += a - s;
                pts.push_back(p);
            }
            if ((ctlIsSwitch(ctl) || ctl == kCtlPitchWheel) && cv->valueAt(b - cs) != kCtlRest && !cv->points.empty() &&
                b - cs >= cv->points.front().beat)
                pts.push_back({b - s, kCtlRest, 0.0f});
        }
        // A point the next clip pins on the same beat wins (setController keeps the last).
        std::stable_sort(
            pts.begin(), pts.end(), [](const AutomationPoint& x, const AutomationPoint& y) { return x.beat < y.beat; });
        if (!pts.empty()) out.setController(ctl, std::move(pts));
    }
    return out;
}
} // namespace

// Bounce what the covered clips play over [s,e) — the same renderer the audio thread uses,
// so gain, varispeed, warp, edge fades and clip envelopes are all baked — into a new
// device-rate stereo sample, placed as one clip at `s`. If any audible source was warped the
// result is warped too (neutral markers, that clip's mode) so it keeps following tempo; an
// all-unwarped range stays an unwarped, sample-exact copy.
AudioClip Engine::consolidateAudioClips(const std::vector<AudioClip>& clips, double s, double e) {
    constexpr double eps = 1e-6;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    std::vector<AudioClip> src;
    for (const auto& c : clips) {
        const double cs = c.startBeat, ce = cs + audioDisplayLenBeats(c, spb, devSR, tempoMap());
        if (ce <= s + eps || cs >= e - eps) continue;
        src.push_back(c);
        // Consolidation must capture deferred clips too. Build only this private copy;
        // the live graph and its background cache job keep their existing state.
        if (tempoMap()) configureTempoWarp(src.back(), authoring_->tempoMap, devSR, true);
        else if (warpNeedsBuild(src.back(), false)) buildWarpCache(src.back(), spb, devSR);
    }
    std::sort(src.begin(), src.end(), [](const AudioClip& x, const AudioClip& y) { return x.startBeat < y.startBeat; });

    Transport clock;
    clock.setSampleRate(devSR);
    clock.setBpm(authoringBpm_);
    clock.attachTempoMap(tempoMap());
    clock.seekBeats(s);
    clock.play();
    const double origin = clock.samplesAtBeat(s);
    const int64_t frames = std::max<int64_t>(1, std::llround(clock.samplesAtBeat(e) - origin));
    auto sb = std::make_shared<SampleBuffer>();
    sb->channels = 2;
    sb->frames = frames;
    sb->sourceSampleRate = devSR;
    sb->samples.assign(static_cast<size_t>(frames) * 2, 0.0f);
    constexpr int64_t kBlock = 4096;
    for (int64_t off = 0; off < frames; off += kBlock) {
        const int32_t n = static_cast<int32_t>(std::min(kBlock, frames - off));
        renderAudioClipsAt(src, sb->samples.data() + off * 2, n, clock);
        clock.advanceBy(n);
    }

    AudioClip out;
    out.sample = std::move(sb);
    out.startBeat = s;
    out.lengthFrames = frames;
    for (const auto& c : src)
        if (!c.name.empty()) {
            out.name = c.name;
            break;
        }
    const auto warped =
        std::find_if(src.begin(), src.end(), [](const AudioClip& c) { return c.active && c.warpEnabled; });
    if (warped != src.end()) {
        out.warpEnabled = true;
        out.warpMode = warped->warpMode;
        if (tempoMap()) {
            out.warpBeats = e - s;
            out.warpMarkers.push_back({0, 0});
            for (const auto& node : tempoMap()->nodes)
                if (node.beat > s && node.beat < e)
                    out.warpMarkers.push_back({clock.samplesAtBeat(node.beat) - origin, node.beat - s});
            out.warpMarkers.push_back({static_cast<double>(frames), e - s});
        } else seedNeutralWarp(out, spb, devSR);
        configureClipWarp(out, spb, devSR);
    }
    return out;
}

bool Engine::consolidateRange(const std::vector<int32_t>& trackIds, double start, double end) {
    start = std::max(0.0, start);
    if (end <= start + 1e-9 || trackIds.empty()) return false;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    if (spb <= 0.0 || devSR <= 0.0) return false;
    auto listed = [&](int32_t id) { return std::find(trackIds.begin(), trackIds.end(), id) != trackIds.end(); };
    std::vector<std::pair<int32_t, int32_t>> placed;
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        const bool clipTrack = t->type() == TrackType::Instrument || t->type() == TrackType::Audio;
        if (!clipTrack || !listed(t->id()) || !rangeTouchesTrack(*t, start, end, spb, devSR, tempoMap())) {
            g->tracks.push_back(t);
            continue;
        }
        auto nt = cloneTrack(*t);
        if (nt->type() == TrackType::Instrument) {
            MidiClip merged = consolidateMidiClips(nt->midiClips.read(), start, end);
            auto& mc = nt->midiClips.write();
            midiOverwriteRange(mc, start, end);
            mc.push_back(std::move(merged));
            placed.emplace_back(nt->id(), static_cast<int32_t>(mc.size()) - 1);
        } else {
            AudioClip bounced = consolidateAudioClips(nt->clips.read(), start, end);
            auto& ac = nt->clips.write();
            audioOverwriteRange(ac, start, end, spb, devSR, tempoMap());
            ac.push_back(std::move(bounced));
            placed.emplace_back(nt->id(), static_cast<int32_t>(ac.size()) - 1);
        }
        g->tracks.push_back(nt);
    }
    if (placed.empty()) return false;
    pushUndo();
    publishRaw(std::move(g));
    lastPlaced_ = std::move(placed);
    return true;
}

bool Engine::trimClip(int32_t trackId, int32_t clipIndex, double newStartBeat, double newLengthBeats) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return false;
    if (newStartBeat < 0) newStartBeat = 0;
    if (newLengthBeats < 0.25) newLengthBeats = 0.25;
    auto nt = cloneTrack(*old);
    if (nt->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->midiClips.size())) return false;
        MidiClip& c = nt->midiClips.write()[clipIndex];
        const double delta = newStartBeat - c.startBeat; // shift notes to stay put
        for (auto& n : c.notes) n.startBeat -= delta;
        c.shiftControllers(-delta); // and controllers (a point left of the new start still sets the value there)
        c.startBeat = newStartBeat;
        c.lengthBeats = newLengthBeats;
    } else {
        if (!audioClipRef(*old, clipIndex)) return false;
        AudioClip& c = (*audioClipWrite(*nt, clipIndex));
        const double spb = transport_.samplesPerBeat();
        const double devSR = transport_.sampleRate();
        const double delta = newStartBeat - c.startBeat;
        const double want = audioBeatsToSrcFrames(c, newLengthBeats, spb, devSR, clipIndex >= 0 ? tempoMap() : nullptr, newStartBeat);
        if (c.reversed) {
            // Mirrored: a reversed clip's audible head is the region's END, so the left
            // edge moves that end in and the length is taken backwards from it.
            const double headEnd = audioReverseHead(c, delta, spb, devSR, clipIndex >= 0 ? tempoMap() : nullptr);
            const double off = std::max(0.0, headEnd - want);
            c.startBeat = newStartBeat;
            c.sourceOffsetFrames = off;
            c.lengthFrames = static_cast<int64_t>(std::max(0.0, headEnd - off));
        } else {
            double newOffset = c.sourceOffsetFrames + audioBeatsToSrcFrames(c, delta, spb, devSR, clipIndex >= 0 ? tempoMap() : nullptr);
            if (newOffset < 0) newOffset = 0;
            c.startBeat = newStartBeat;
            c.sourceOffsetFrames = newOffset;
            c.lengthFrames = static_cast<int64_t>(want);
        }
    }
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return true;
}

bool Engine::resizeAudioClip(int32_t trackId, int32_t clipIndex, double newStartBeat, double newLengthBeats) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    if (newStartBeat < 0) newStartBeat = 0;
    if (newLengthBeats < 0.25) newLengthBeats = 0.25;
    const double spb = transport_.samplesPerBeat();
    const double devSR = transport_.sampleRate();
    auto nt = cloneTrack(*old);
    AudioClip& c = (*audioClipWrite(*nt, clipIndex));

    if (c.warpEnabled) {
        // Warped: TRIM the played window — do NOT stretch (stretch is the
        // markers / BPM chip). Markers, warpBeats and the stream are untouched; we only
        // move the [warpPlayStart, warpPlayEnd] window and the timeline start. Dragging
        // the left edge shifts playStart (and startBeat); the right edge moves playEnd.
        constexpr double kMinBeat = 0.05;
        const double d = newStartBeat - c.startBeat;
        double ps, pe;
        if (c.reversed) { // the window's END is the audible head, so the edges swap roles
            pe = std::clamp(c.warpPlayEndEff() - d, kMinBeat, c.warpBeats);
            ps = std::clamp(pe - newLengthBeats, 0.0, pe - kMinBeat);
        } else {
            ps = std::clamp(c.warpPlayStart + d, 0.0, std::max(0.0, c.warpBeats - kMinBeat));
            pe = std::clamp(ps + newLengthBeats, ps + kMinBeat, c.warpBeats);
        }
        c.startBeat = newStartBeat;
        c.warpPlayStart = ps;
        c.warpPlayEnd = pe;
        configureClipWarp(c, spb, devSR); // the played window is baked into the cache
        syncSessionAudioSlot(*nt, clipIndex);
        republishWithTrack(trackId, nt);
        return true;
    }

    // Unwarped: trim within the source; if the drag asks for more than the source
    // can provide, auto-enable warp and stretch the current content to fit (this is
    // what lets a short one-shot be dragged out to a whole bar).
    const double delta = newStartBeat - c.startBeat;
    const int64_t wantFrames = static_cast<int64_t>(audioBeatsToSrcFrames(c, newLengthBeats, spb, devSR, clipIndex >= 0 ? tempoMap() : nullptr, newStartBeat));
    // A reversed clip reads the region backwards, so the source a drag can reveal sits
    // BEFORE its audible head (the region's end) rather than after the offset: the head is
    // the anchor and the region grows leftwards from it.
    double newOffset;
    int64_t srcAvail;
    if (c.reversed) {
        const double head = audioReverseHead(c, delta, spb, devSR, clipIndex >= 0 ? tempoMap() : nullptr);
        srcAvail = static_cast<int64_t>(head);
        newOffset = head - static_cast<double>(std::min<int64_t>(wantFrames, srcAvail));
    } else {
        newOffset = c.sourceOffsetFrames + audioBeatsToSrcFrames(c, delta, spb, devSR, clipIndex >= 0 ? tempoMap() : nullptr);
        if (newOffset < 0) newOffset = 0;
        srcAvail = c.sample ? (c.sample->frames - static_cast<int64_t>(newOffset)) : 0;
    }
    if (newOffset < 0) newOffset = 0;
    c.startBeat = newStartBeat;
    c.sourceOffsetFrames = newOffset;
    if (!c.sample || wantFrames <= srcAvail) {
        c.lengthFrames = wantFrames; // plain trim (reveal/hide source)
    } else {
        // Stretch the current content (from the new offset to end of source) to the
        // requested musical length; two end markers = uniform stretch you can refine.
        c.lengthFrames = srcAvail;
        c.warpEnabled = true;
        c.warpBeats = newLengthBeats;
        c.warpMarkers = {{static_cast<double>(newOffset), 0.0},
            {static_cast<double>(newOffset) + static_cast<double>(c.effectiveLength()), newLengthBeats}};
        configureClipWarp(c, spb, devSR);
    }
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return true;
}

// Set the clip's source region directly (clip Start/End markers): which part
// of the sample plays. The timeline position (startBeat) is unchanged — only the read
// offset and length move. Unwarped audio clips only (warped regions are governed by
// warp markers). Frame-precise; clamped to the sample bounds with a small minimum.
bool Engine::setClipSourceRegion(int32_t trackId, int32_t clipIndex, double offsetFrames, int64_t lengthFrames) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    const AudioClip& oc = (*audioClipRef(*old, clipIndex));
    if (!oc.sample || oc.warpEnabled) return false; // warped: region is marker-driven
    const int64_t total = oc.sample->frames;
    if (total <= 0) return false;
    constexpr int64_t kMinFrames = 256;
    double off = offsetFrames;
    if (off < 0) off = 0;
    if (off > static_cast<double>(total - kMinFrames)) off = static_cast<double>(total - kMinFrames);
    if (off < 0) off = 0;
    int64_t len = lengthFrames;
    const int64_t avail = total - static_cast<int64_t>(off);
    len = std::clamp<int64_t>(len, std::min<int64_t>(kMinFrames, avail), avail);
    auto nt = cloneTrack(*old);
    AudioClip& c = (*audioClipWrite(*nt, clipIndex));
    c.sourceOffsetFrames = off;
    c.lengthFrames = len;
    syncSessionAudioSlot(*nt, clipIndex);
    republishWithTrack(trackId, nt);
    return true;
}

int32_t Engine::splitClip(int32_t trackId, int32_t clipIndex, double atBeat) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return -1;
    auto nt = cloneTrack(*old);
    if (nt->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->midiClips.size())) return -1;
        const MidiClip& src = old->midiClips[clipIndex];
        const double local = atBeat - src.startBeat;
        if (local <= 0 || local >= src.lengthBeats) return -1;
        // The overwrite's carves, so the halves keep the clip's name, and its deactivation
        // and envelopes come along (#467).
        MidiClip left = midiCarveLeft(src, local);
        MidiClip right = midiCarveRight(src, local);
        if (midiCarriesState(src)) {
            carryMidiPiece(left, src, 0.0, local);
            carryMidiPiece(right, src, local, src.lengthBeats);
        }
        auto& mc = nt->midiClips.write();
        mc[clipIndex] = std::move(left);
        mc.insert(mc.begin() + clipIndex + 1, std::move(right));
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->clips.size())) return -1;
        const double spb = transport_.samplesPerBeat();
        const double devSR = transport_.sampleRate();
        // The old graph owns an immutable source throughout the split. Reading it
        // avoids copying its markers, envelopes and cache ownership a third time.
        const AudioClip& src = old->clips[clipIndex];
        if (src.retainedTiming) {
            if (!splitRetainedAudioClip(*nt, clipIndex, src, atBeat, devSR)) return -1;
        } else {
            const auto* map = tempoMap();
            const double local = atBeat - src.startBeat;
            if (!(local > 0.0)) return -1;
            // Ordinary warped clips already know their length in project beats.
            const double display = src.warpEnabled && src.warpMarkers.size() >= 2 && src.warpBeats > 0.0
                ? src.warpPlayLen() : audioLenBeats(src, spb, devSR, map);
            if (local >= display) return -1;
            AudioClip left = audioCarveLeft(src, local, spb, devSR, map);
            AudioClip right = audioCarveRight(src, local, spb, devSR, map);
            if (audioCarriesState(src)) {
                carryAudioPiece(left, src, 0.0, local);
                carryAudioPiece(right, src, local, display);
            }
            if (splitFades_) {
                const double fade = splitFadeBeats();
                raiseSplitEdge(left, false, true, fade, local);
                raiseSplitEdge(right, true, false, fade, display - local);
            }
            storeAudioSplit(*nt, clipIndex, std::move(left), std::move(right));
        }
    }
    republishWithTrack(trackId, nt);
    return clipIndex + 1;
}

bool Engine::splitRetainedAudioClip(Track& track, int32_t clipIndex, const AudioClip& src,
    double atBeat, double devSR) {
    const auto* timing = src.retainedTiming.get();
    if (!std::isfinite(atBeat) || atBeat <= src.startBeat) return false;
    const double splitSeconds = beatToSeconds(atBeat);
    if (splitSeconds <= timing->startSeconds || splitSeconds >= timing->endSeconds) return false;
    auto originalBeatAt = [&](double seconds) {
        return timing->map ? timing->map->beatAt(seconds)
            : timing->originalStartBeat + (seconds - timing->startSeconds) * timing->flatBpm / 60.0;
    };
    const double local = originalBeatAt(splitSeconds) - timing->originalStartBeat;
    const double display = originalBeatAt(timing->endSeconds) - timing->originalStartBeat;
    if (local <= 0.0 || local >= display) return false;
    AudioClip original = src;
    original.startBeat = timing->originalStartBeat;
    const auto* carveMap = timing->map.get();
    const double carveSpb = devSR * 60.0 / timing->flatBpm;
    // The same carves the range ops use: they cut in played time, so warped halves
    // split over the beat window (not lengthFrames, which warp ignores) and a reversed
    // clip's halves keep the audio each one sounded. Each warped half also gets its own
    // stretch cache, since the stretcher's seek state is per-clip.
    const bool retainedWarp = carveMap && src.warpEnabled;
    AudioClip left = retainedWarp ? audioCarveLeft<false>(original, local, carveSpb, devSR, carveMap)
        : audioCarveLeft(original, local, carveSpb, devSR, carveMap);
    AudioClip right = retainedWarp ? audioCarveRight<false>(original, local, carveSpb, devSR, carveMap)
        : audioCarveRight(original, local, carveSpb, devSR, carveMap);
    left.retainedStartBeat = left.startBeat = src.startBeat;
    right.retainedStartBeat = right.startBeat = atBeat;
    left.retainedTiming = left.captureTiming(timing->map, timing->originalStartBeat,
        timing->flatBpm, timing->startSeconds, splitSeconds);
    right.retainedTiming = right.captureTiming(timing->map, timing->originalStartBeat + local,
        timing->flatBpm, splitSeconds, timing->endSeconds);
    if (retainedWarp) {
        left.tempoWarp.reset();
        right.tempoWarp.reset();
        const auto* built = src.tempoWarpCache();
        if (built && src.tempoWarp->map == timing->map && src.tempoWarp->startBeat == timing->originalStartBeat &&
            src.tempoWarp->reversed == src.reversed && built->inputs == warpInputsOf(src, devSR, devSR)) {
            const int64_t cut = std::clamp<int64_t>(std::llround(splitSeconds * devSR) -
                std::llround(timing->startSeconds * devSR), 0, built->frames);
            auto slice = [&](AudioClip& piece, int64_t offset, int64_t frames) {
                if (frames <= 0) return;
                auto cache = std::make_shared<WarpCache>();
                cache->base = built->base ? built->base : src.tempoWarp->cache;
                cache->baseOffset = built->baseOffset + offset;
                cache->frames = frames;
                cache->spb = cache->devSR = devSR;
                cache->inputs = warpInputsOf(piece, devSR, devSR);
                piece.tempoWarp = std::make_shared<const AudioClip::TempoWarp>(AudioClip::TempoWarp{
                    std::move(cache), timing->map, piece.warpTimingStart(), piece.reversed});
            };
            slice(left, 0, cut);
            slice(right, cut, built->frames - cut);
        }
        configureTempoWarp(left, timing->map, devSR);
        configureTempoWarp(right, timing->map, devSR);
    }
    if (audioCarriesState(src)) { // each half plays its own part of the envelopes (#467)
        carryAudioPiece(left, src, 0.0, local);
        carryAudioPiece(right, src, local, display);
    }
    if (splitFades_) {
        const double fade = splitFadeBeats();
        raiseSplitEdge(left, false, true, fade, local);
        raiseSplitEdge(right, true, false, fade, display - local);
    }
    storeAudioSplit(track, clipIndex, std::move(left), std::move(right));
    return true;
}

int32_t Engine::duplicateClip(int32_t trackId, int32_t clipIndex) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return -1;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    auto nt = cloneTrack(*old);
    int32_t newIdx;
    if (nt->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->midiClips.size())) return -1;
        MidiClip d = nt->midiClips[clipIndex];
        const double srcStart = d.startBeat, len = d.lengthBeats;
        auto snips = captureClipAutomation(*nt, srcStart, srcStart + len);
        // Land right after the source, overwriting whatever sits there (like a drag).
        d.startBeat = srcStart + len;
        {
            auto& mc = nt->midiClips.write();
            midiOverwriteRange(mc, d.startBeat, d.startBeat + len);
            mc.push_back(d);
        }
        newIdx = static_cast<int32_t>(nt->midiClips.size()) - 1;
        applyClipAutomation(*nt, trackId, snips, d.startBeat, len, /*sameTrack*/ true);
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->clips.size())) return -1;
        AudioClip d = nt->clips[clipIndex];
        const double len = audioDisplayLenBeats(d, spb, devSR, tempoMap());
        const double srcStart = d.startBeat;
        auto snips = captureClipAutomation(*nt, srcStart, srcStart + len);
        d.startBeat = srcStart + len;
        {
            auto& ac = nt->clips.write();
            audioOverwriteRange(ac, d.startBeat, d.startBeat + audioDisplayLenBeats(d, spb, devSR, tempoMap()), spb, devSR, tempoMap());
            if (d.warpEnabled) configureClipWarp(d, spb, devSR); // shares the source's cache when it's current
            ac.push_back(d);
        }
        newIdx = static_cast<int32_t>(nt->clips.size()) - 1;
        applyClipAutomation(*nt, trackId, snips, d.startBeat, len, /*sameTrack*/ true);
    }
    republishWithTrack(trackId, nt);
    return newIdx;
}

// --- clip clipboard (copy/cut/paste, incl. cross-track) ---------------------

// Pull the points of every automation lane that fall in [start,end] out into a
// per-lane snippet, with beats rebased to be relative to `start`. Empty lanes are
// dropped so paste only touches targets the clip actually carried.
std::vector<TrackLane> Engine::captureClipAutomation(const Track& t, double start, double end) const {
    constexpr double eps = 1e-6;
    std::vector<TrackLane> out;
    for (const auto& lane : t.automation) {
        TrackLane snip;
        snip.target = lane.target;
        snip.deviceIndex = lane.deviceIndex;
        snip.paramIndex = lane.paramIndex;
        snip.paramId = lane.paramId;
        snip.chainUid = lane.chainUid; // a lane into a rack (specs/044)
        snip.slot = lane.slot;
        for (const auto& p : lane.points)
            if (p.beat >= start - eps && p.beat <= end + eps) {
                AutomationPoint q = p;
                q.beat = p.beat - start; // clip-relative
                snip.points.push_back(q);
            }
        if (!snip.points.empty()) out.push_back(std::move(snip));
    }
    return out;
}

// Drop every automation point in [start,end] across all of `t`'s lanes (Cut, and the
// pre-clear before a paste re-lands its points).
void Engine::removeAutomationInRange(Track& t, double start, double end) {
    constexpr double eps = 1e-6;
    bool anyToRemove = false;
    for (const auto& lane : t.automation) {
        for (const auto& p : lane.points)
            if (p.beat >= start - eps && p.beat <= end + eps) { anyToRemove = true; break; }
        if (anyToRemove) break;
    }
    if (!anyToRemove) return;
    for (auto& lane : t.automation.write()) {
        auto& pts = lane.points;
        pts.erase(std::remove_if(pts.begin(), pts.end(),
                      [&](const AutomationPoint& p) { return p.beat >= start - eps && p.beat <= end + eps; }),
            pts.end());
    }
}

bool Engine::tracksDeviceLayoutMatch(const Track& a, const Track& b) {
    const int ka = a.instrument ? a.instrument->kind() : -100;
    const int kb = b.instrument ? b.instrument->kind() : -100;
    if (ka != kb) return false;
    if (a.devices.size() != b.devices.size()) return false;
    for (size_t i = 0; i < a.devices.size(); ++i)
        if (a.devices[i]->builtinKind() != b.devices[i]->builtinKind()) return false;
    return true;
}

// Re-land captured automation onto `nt`, placing the snippet's relative beats at
// placedStart..placedStart+len. Each matching lane's target span is cleared first so
// the pasted envelope replaces (not overlaps) whatever was there. Blocks separate
// clearing from insertion so one landing cannot erase another's copied points. Device/plugin/MIDI
// lanes only apply when sameTrack — their indices are positional, so a cross-track
// paste would otherwise bind them to the wrong device.
void Engine::applyClipAutomation(Track& nt, int32_t trackId, const std::vector<TrackLane>& snips,
    double placedStart, double len, bool sameTrack, ClipAutomationPass pass) const {
    const double s = placedStart, e = placedStart + len;
    for (const auto& snip : snips) {
        if (!sameTrack && !isMixTarget(snip.target)) continue;
        // Find the matching lane on nt, or create one bound to the same target.
        int32_t laneIdx = -1;
        {
            const auto& autos = nt.automation.read();
            for (int32_t li = 0; li < static_cast<int32_t>(autos.size()); ++li) {
                const auto& l = autos[li];
                if (l.target != snip.target || l.chainUid != snip.chainUid || l.slot != snip.slot) continue;
                bool match = true;
                switch (snip.target) {
                case AutomationTarget::DeviceParam:
                case AutomationTarget::MidiDeviceParam:
                    match = l.deviceIndex == snip.deviceIndex && l.paramIndex == snip.paramIndex;
                    break;
                case AutomationTarget::PluginParam:
                    match = l.deviceIndex == snip.deviceIndex && l.paramId == snip.paramId;
                    break;
                case AutomationTarget::Send: match = l.deviceIndex == snip.deviceIndex; break; // one lane per bus
                default: break; // Volume / Pan: single lane
                }
                if (match) {
                    laneIdx = li;
                    break;
                }
            }
        }
        if (laneIdx < 0 && pass == ClipAutomationPass::Clear) continue;
        TrackLane* lane = nullptr;
        auto& autos = nt.automation.write();
        if (laneIdx >= 0) {
            lane = &autos[laneIdx];
        } else {
            TrackLane nl;
            nl.target = snip.target;
            nl.deviceIndex = snip.deviceIndex;
            nl.paramId = snip.paramId;
            nl.chainUid = snip.chainUid;
            nl.slot = snip.slot;
            nl.paramIndex = snip.target == AutomationTarget::PluginParam && !snip.nested()
                                ? pluginParamIndexOfId(trackId, snip.deviceIndex, snip.paramId)
                                : snip.paramIndex;
            autos.push_back(std::move(nl));
            lane = &autos.back();
        }
        auto& pts = lane->points;
        constexpr double eps = 1e-6;
        if (pass != ClipAutomationPass::Insert)
            pts.erase(std::remove_if(pts.begin(), pts.end(),
                          [&](const AutomationPoint& p) { return p.beat >= s - eps && p.beat <= e + eps; }),
                pts.end());
        if (pass == ClipAutomationPass::Clear) continue;
        for (const auto& p : snip.points) {
            AutomationPoint q = p;
            q.beat = placedStart + p.beat;
            pts.push_back(q);
        }
        std::sort(
            pts.begin(), pts.end(), [](const AutomationPoint& a, const AutomationPoint& b) { return a.beat < b.beat; });
    }
}

bool Engine::copyClip(int32_t trackId, int32_t clipIndex) {
    auto t = findTrackAuthoring(trackId);
    if (!t) return false;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    double start = 0.0, len = 0.0;
    if (t->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->midiClips.size())) return false;
        clipboardMidi_ = t->midiClips[clipIndex];
        clipboardKind_ = 1;
        start = clipboardMidi_.startBeat;
        len = clipboardMidi_.lengthBeats;
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->clips.size())) return false;
        clipboardAudio_ = t->clips[clipIndex];
        clipboardKind_ = 0;
        start = clipboardAudio_.startBeat;
        len = audioDisplayLenBeats(clipboardAudio_, spb, devSR, tempoMap());
    }
    clipboardAuto_ = captureClipAutomation(*t, start, start + len);
    clipboardAutoTrack_ = trackId;
    return true;
}

bool Engine::cutClip(int32_t trackId, int32_t clipIndex) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return false;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    auto nt = cloneTrack(*old);
    double start = 0.0, len = 0.0;
    if (nt->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->midiClips.size())) return false;
        clipboardMidi_ = nt->midiClips[clipIndex];
        clipboardKind_ = 1;
        start = clipboardMidi_.startBeat;
        len = clipboardMidi_.lengthBeats;
        auto& mc = nt->midiClips.write();
        mc.erase(mc.begin() + clipIndex);
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->clips.size())) return false;
        clipboardAudio_ = nt->clips[clipIndex];
        clipboardKind_ = 0;
        start = clipboardAudio_.startBeat;
        len = audioDisplayLenBeats(clipboardAudio_, spb, devSR, tempoMap());
        auto& ac = nt->clips.write();
        ac.erase(ac.begin() + clipIndex);
    }
    clipboardAuto_ = captureClipAutomation(*nt, start, start + len);
    clipboardAutoTrack_ = trackId;
    removeAutomationInRange(*nt, start, start + len); // Cut carries the automation away
    republishWithTrack(trackId, nt);
    return true;
}

int32_t Engine::clipboardClipKind() const {
    return clipboardKind_;
}

int32_t Engine::pasteClip(int32_t sourceTrackId, double atBeat) {
    if (clipboardKind_ < 0) return -1;
    auto old = findTrackAuthoring(sourceTrackId);
    if (!old) return -1;
    const bool destInstrument = old->type() == TrackType::Instrument;
    if (clipboardKind_ == 1 && !destInstrument) return -1;                 // MIDI clip → instrument track
    if (clipboardKind_ == 0 && old->type() != TrackType::Audio) return -1; // audio clip → audio track
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    double start = std::max(0.0, atBeat);
    auto nt = cloneTrack(*old);
    const bool sameTrack = sourceTrackId == clipboardAutoTrack_;
    if (clipboardKind_ == 1) {
        MidiClip m = clipboardMidi_;
        m.startBeat = placeMidiNonOverlap(*nt, start, m.lengthBeats);
        nt->midiClips.write().push_back(m);
        applyClipAutomation(*nt, sourceTrackId, clipboardAuto_, m.startBeat, m.lengthBeats, sameTrack);
        republishWithTrack(sourceTrackId, nt);
        return static_cast<int32_t>(nt->midiClips.size()) - 1;
    }
    AudioClip a = clipboardAudio_;
    a.startBeat = placeAudioNonOverlap(*nt, a, start, spb, devSR, tempoMap());
    const double len = audioDisplayLenBeats(a, spb, devSR, tempoMap());
    if (a.warpEnabled) configureClipWarp(a, spb, devSR);
    nt->clips.write().push_back(a);
    applyClipAutomation(*nt, sourceTrackId, clipboardAuto_, a.startBeat, len, sameTrack);
    republishWithTrack(sourceTrackId, nt);
    return static_cast<int32_t>(nt->clips.size()) - 1;
}

// --- block clip clipboard (multi-selection copy/cut/paste + duplicate) ------

// Pull the selected clips (+ their automation) out into BlockClip entries with beats
// rebased to the block start. blockLen returns the block's total span (max end - min start).
std::vector<Engine::BlockClip> Engine::captureBlock(
    const std::vector<std::pair<int32_t, int32_t>>& sel, double& blockLen) const {
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    std::vector<BlockClip> items;
    double minS = std::numeric_limits<double>::max(), maxE = -std::numeric_limits<double>::max();
    for (const auto& [tid, ci] : sel) {
        auto t = findTrackAuthoring(tid);
        if (!t) continue;
        BlockClip b;
        b.trackId = tid;
        double s, e;
        if (t->type() == TrackType::Instrument) {
            if (ci < 0 || ci >= static_cast<int32_t>(t->midiClips.size())) continue;
            b.kind = 1;
            b.midi = t->midiClips[ci];
            s = b.midi.startBeat;
            b.len = b.midi.lengthBeats;
        } else {
            if (ci < 0 || ci >= static_cast<int32_t>(t->clips.size())) continue;
            b.kind = 0;
            b.audio = t->clips[ci];
            s = b.audio.startBeat;
            b.len = audioDisplayLenBeats(b.audio, spb, devSR, tempoMap());
        }
        e = s + b.len;
        b.relStart = s; // absolute for now; rebased below
        b.autom = captureClipAutomation(*t, s, e);
        minS = std::min(minS, s);
        maxE = std::max(maxE, e);
        items.push_back(std::move(b));
    }
    if (items.empty()) {
        blockLen = 0.0;
        return items;
    }
    blockLen = maxE - minS;
    for (auto& b : items) b.relStart -= minS; // rebase to the block start
    return items;
}

// Re-land a captured block at placedStart onto the same tracks, one shared non-overlap
// shift for the whole block (so relative geometry is preserved), publishing every touched
// track in a single undo step. Records the placed clips in lastPlaced_.
void Engine::placeBlock(const std::vector<BlockClip>& items, double placedStart, bool overwrite) {
    lastPlaced_.clear();
    if (items.empty() || !authoring_) return;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    placedStart = std::max(0.0, placedStart);

    // One clone per touched track (multiple clips on a track accumulate into it). Clones
    // start from the current authoring track so the shared shift sees existing clips.
    std::map<int32_t, std::shared_ptr<Track>> clones;
    for (const auto& b : items) {
        if (clones.count(b.trackId)) continue;
        auto old = findTrackAuthoring(b.trackId);
        if (old) clones[b.trackId] = cloneTrack(*old);
    }

    // Find the minimal shared shift d >= 0 so no clip in the block overlaps an existing
    // clip on its track. All clips move together by d, so relative positions never change.
    // In overwrite mode the block lands exactly at placedStart and carves what it covers
    // instead (all carves first, so they never cut a copy placed by an earlier item).
    double d = 0.0;
    bool moved = !overwrite;
    auto lengthAt = [&](const BlockClip& b, double start) {
        return b.kind == 1 ? b.len : audioDisplayLenBeats(b.audio, spb, devSR, tempoMap(), start);
    };
    if (overwrite) {
        for (const auto& b : items) {
            auto it = clones.find(b.trackId);
            if (it == clones.end()) continue;
            const double s = placedStart + b.relStart, e = s + lengthAt(b, s);
            if (b.kind == 1) midiOverwriteRange(it->second->midiClips.write(), s, e);
            else
                audioOverwriteRange(it->second->clips.write(), s, e, spb, devSR, tempoMap());
        }
    }
    while (moved) {
        moved = false;
        for (const auto& b : items) {
            auto it = clones.find(b.trackId);
            if (it == clones.end()) continue;
            const Track& t = *it->second;
            const double s = placedStart + b.relStart + d, e = s + lengthAt(b, s);
            if (b.kind == 1) {
                for (const auto& c : t.midiClips) {
                    const double cs = c.startBeat, ce = cs + c.lengthBeats;
                    if (s < ce && e > cs) {
                        const double need = ce - (placedStart + b.relStart);
                        if (need > d + 1e-9) {
                            d = need;
                            moved = true;
                        }
                    }
                }
            } else {
                for (const auto& c : t.clips) {
                    const double cs = c.startBeat, ce = cs + audioDisplayLenBeats(c, spb, devSR, tempoMap());
                    if (s < ce && e > cs) {
                        const double need = ce - (placedStart + b.relStart);
                        if (need > d + 1e-9) {
                            d = need;
                            moved = true;
                        }
                    }
                }
            }
        }
    }

    // Clear every landing before inserting any copied automation. Mapped audio
    // spans can overlap even when their beat-relative point offsets do not.
    for (const auto& b : items) {
        auto it = clones.find(b.trackId);
        if (it == clones.end()) continue;
        const double start = placedStart + b.relStart + d;
        applyClipAutomation(*it->second, b.trackId, b.autom, start, lengthAt(b, start), b.sameTrack,
            ClipAutomationPass::Clear);
    }

    // Insert the shifted copies + their automation, remembering each new clip's index.
    for (const auto& b : items) {
        auto it = clones.find(b.trackId);
        if (it == clones.end()) continue;
        Track& nt = *it->second;
        const double start = placedStart + b.relStart + d;
        int32_t newIdx;
        if (b.kind == 1) {
            MidiClip m = b.midi;
            m.startBeat = start;
            nt.midiClips.write().push_back(m);
            newIdx = static_cast<int32_t>(nt.midiClips.size()) - 1;
        } else {
            AudioClip a = b.audio;
            a.startBeat = start;
            if (a.warpEnabled) configureClipWarp(a, spb, devSR); // reuses the copied cache when it is current
            nt.clips.write().push_back(a);
            newIdx = static_cast<int32_t>(nt.clips.size()) - 1;
        }
        applyClipAutomation(nt, b.trackId, b.autom, start, lengthAt(b, start), b.sameTrack,
            ClipAutomationPass::Insert);
        lastPlaced_.emplace_back(b.trackId, newIdx);
    }

    // Publish all touched tracks at once — a single undo checkpoint for the whole block.
    pushUndo();
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        auto it = clones.find(t->id());
        g->tracks.push_back(it != clones.end() ? it->second : t);
    }
    publishRaw(std::move(g));
}

bool Engine::copyClipBlock(const std::vector<std::pair<int32_t, int32_t>>& sel) {
    double len = 0.0;
    auto items = captureBlock(sel, len);
    if (items.empty()) return false;
    clipboardBlock_ = std::move(items);
    clipboardBlockLen_ = len;
    clipboardBlockOverwrite_ = false;
    clipboardBlockAnchor_ = -1;
    return true;
}

bool Engine::copyRange(const std::vector<int32_t>& trackIds, double start, double end) {
    if (end <= start + 1e-9 || trackIds.empty() || !authoring_) return false;
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    constexpr double eps = 1e-6;
    auto listed = [&](int32_t id) { return std::find(trackIds.begin(), trackIds.end(), id) != trackIds.end(); };
    std::vector<BlockClip> items;
    int32_t anchor = -1; // the range's top row
    for (const auto& t : authoring_->tracks) {
        if (t->type() == TrackType::Return || !listed(t->id())) continue;
        if (anchor < 0) anchor = t->id();
        auto add = [&](BlockClip b, double s) {
            b.trackId = t->id();
            b.relStart = s - start;
            b.autom = captureClipAutomation(*t, s, s + b.len);
            items.push_back(std::move(b));
        };
        if (t->type() == TrackType::Instrument) {
            for (const auto& c : t->midiClips) {
                const double cs = c.startBeat, ce = cs + c.lengthBeats;
                if (ce <= start + eps || cs >= end - eps) continue;
                BlockClip b;
                b.kind = 1;
                b.midi = midiSlice(c, start, end);
                b.len = b.midi.lengthBeats;
                const double s = b.midi.startBeat;
                add(std::move(b), s);
            }
        } else if (t->type() == TrackType::Audio) {
            for (const auto& c : t->clips) {
                const double cs = c.startBeat, ce = cs + audioDisplayLenBeats(c, spb, devSR, tempoMap());
                if (ce <= start + eps || cs >= end - eps) continue;
                BlockClip b;
                b.kind = 0;
                b.audio = audioSlice(c, start, end, spb, devSR, tempoMap());
                b.len = audioDisplayLenBeats(b.audio, spb, devSR, tempoMap());
                const double s = b.audio.startBeat;
                add(std::move(b), s);
            }
        }
    }
    if (items.empty()) return false;
    clipboardBlock_ = std::move(items);
    clipboardBlockLen_ = end - start;
    clipboardBlockOverwrite_ = true;
    clipboardBlockAnchor_ = anchor;
    return true;
}

bool Engine::cutRange(const std::vector<int32_t>& trackIds, double start, double end) {
    if (!copyRange(trackIds, start, end)) return false;
    deleteClipsInRange(trackIds, start, end, /*withAutomation=*/true);
    return true;
}

bool Engine::cutClipBlock(const std::vector<std::pair<int32_t, int32_t>>& sel) {
    if (!copyClipBlock(sel)) return false;
    // Remove the source clips (highest index first per track) + the automation in their
    // spans, publishing every touched track in one undo step.
    std::map<int32_t, std::shared_ptr<Track>> clones;
    std::map<int32_t, std::vector<int32_t>> byTrack;
    for (const auto& [tid, ci] : sel) byTrack[tid].push_back(ci);
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    for (auto& [tid, idxs] : byTrack) {
        auto old = findTrackAuthoring(tid);
        if (!old) continue;
        auto nt = cloneTrack(*old);
        std::sort(idxs.begin(), idxs.end(), std::greater<int32_t>());
        for (int32_t ci : idxs) {
            if (nt->type() == TrackType::Instrument) {
                if (ci < 0 || ci >= static_cast<int32_t>(nt->midiClips.size())) continue;
                const MidiClip m = nt->midiClips[ci];
                removeAutomationInRange(*nt, m.startBeat, m.startBeat + m.lengthBeats);
                auto& mc = nt->midiClips.write();
                mc.erase(mc.begin() + ci);
            } else {
                if (ci < 0 || ci >= static_cast<int32_t>(nt->clips.size())) continue;
                const AudioClip a = nt->clips[ci];
                removeAutomationInRange(*nt, a.startBeat, a.startBeat + audioDisplayLenBeats(a, spb, devSR, tempoMap()));
                auto& ac = nt->clips.write();
                ac.erase(ac.begin() + ci);
            }
        }
        clones[tid] = nt;
    }
    if (clones.empty()) return true;
    pushUndo();
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        auto it = clones.find(t->id());
        g->tracks.push_back(it != clones.end() ? it->second : t);
    }
    publishRaw(std::move(g));
    return true;
}

int32_t Engine::pasteClipBlock(double atBeat, int32_t sourceTrackId) {
    if (clipboardBlock_.empty() || !authoring_) return 0;
    // sourceTrackId >= 0 remaps the whole block onto that track (see remapBlock).
    std::vector<BlockClip> items = sourceTrackId >= 0 ? remapBlock(clipboardBlock_, sourceTrackId, clipboardBlockAnchor_) : clipboardBlock_;
    if (items.empty()) return 0;
    placeBlock(items, atBeat, clipboardBlockOverwrite_);
    return static_cast<int32_t>(lastPlaced_.size());
}

// Remap a block by the track-index delta from its top track to the destination (so a single
// clip lands on that track; a multi-track block shifts together). Clips that fall off the
// track list or hit a type-mismatched track are skipped; a remapped clip's device/plugin
// automation is dropped (indices are positional).
std::vector<Engine::BlockClip> Engine::remapBlock(const std::vector<BlockClip>& items, int32_t destTrackId,
                                                  int32_t anchorTrackId) const {
    auto idxOf = [&](int32_t tid) -> int {
        for (size_t i = 0; i < authoring_->tracks.size(); ++i)
            if (authoring_->tracks[i]->id() == tid) return static_cast<int>(i);
        return -1;
    };
    const int destIdx = idxOf(destTrackId);
    int topIdx = std::numeric_limits<int>::max();
    for (const auto& b : items) {
        int ix = idxOf(b.trackId);
        if (ix >= 0) topIdx = std::min(topIdx, ix);
    }
    if (anchorTrackId >= 0 && idxOf(anchorTrackId) >= 0) topIdx = idxOf(anchorTrackId);
    if (destIdx < 0 || topIdx == std::numeric_limits<int>::max()) return {};
    const int delta = destIdx - topIdx;
    std::vector<BlockClip> remapped;
    for (const auto& b : items) {
        const int ix = idxOf(b.trackId);
        if (ix < 0) continue;
        const int ti = ix + delta;
        if (ti < 0 || ti >= static_cast<int>(authoring_->tracks.size())) continue;
        const auto& tt = authoring_->tracks[ti];
        const bool typeOk = (b.kind == 1) ? (tt->type() == TrackType::Instrument) : (tt->type() == TrackType::Audio);
        if (!typeOk) continue;
        BlockClip nb = b;
        nb.sameTrack = tt->id() == b.trackId;
        nb.trackId = tt->id();
        remapped.push_back(std::move(nb));
    }
    return remapped;
}

double Engine::duplicateClipBlock(const std::vector<std::pair<int32_t, int32_t>>& sel) {
    double len = 0.0;
    auto items = captureBlock(sel, len);
    if (items.empty()) return -1.0;
    // captureBlock rebases relStart to the block start; recover the block's absolute start
    // (the min clip start across the selection) so we can place the copy right after it.
    double absStart = std::numeric_limits<double>::max();
    for (const auto& [tid, ci] : sel) {
        auto t = findTrackAuthoring(tid);
        if (!t) continue;
        if (t->type() == TrackType::Instrument) {
            if (ci >= 0 && ci < static_cast<int32_t>(t->midiClips.size()))
                absStart = std::min(absStart, t->midiClips[ci].startBeat);
        } else {
            if (ci >= 0 && ci < static_cast<int32_t>(t->clips.size()))
                absStart = std::min(absStart, t->clips[ci].startBeat);
        }
    }
    if (absStart == std::numeric_limits<double>::max()) return -1.0;
    placeBlock(items, absStart + len, /*overwrite*/ true); // right after itself, like a drag
    return len;
}

// --- clip / track names + track colour (UI metadata) ------------------------
namespace {
int32_t copyStr(const std::string& s, char* out, int32_t cap) {
    if (out && cap > 0) {
        const int32_t n = std::min<int32_t>(static_cast<int32_t>(s.size()), cap - 1);
        std::memcpy(out, s.data(), n);
        out[n] = '\0';
    }
    return static_cast<int32_t>(s.size());
}
} // namespace

bool Engine::setClipName(int32_t trackId, int32_t clipIndex, const std::string& name) {
    // A Session slot (SessionClip index, MIDI or audio): its name is the slot's.
    if (const int32_t scene = sessionSceneOfClip(clipIndex); scene >= 0)
        return setSessionClipName(trackId, scene, name);
    auto old = findTrackAuthoring(trackId);
    if (!old) return false;
    auto nt = cloneTrack(*old);
    if (nt->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->midiClips.size())) return false;
        nt->midiClips.write()[clipIndex].name = name;
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->clips.size())) return false;
        nt->clips.write()[clipIndex].name = name;
    }
    republishWithTrack(trackId, nt);
    return true;
}
int32_t Engine::clipName(int32_t trackId, int32_t clipIndex, char* out, int32_t cap) const {
    if (const int32_t scene = sessionSceneOfClip(clipIndex); scene >= 0) {
        std::string n;
        return sessionClipName(trackId, scene, n) ? copyStr(n, out, cap) : copyStr(std::string(), out, cap);
    }
    auto t = findTrackAuthoring(trackId);
    if (!t) return 0;
    if (t->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->midiClips.size())) return 0;
        return copyStr(t->midiClips[clipIndex].name, out, cap);
    }
    if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->clips.size())) return 0;
    return copyStr(t->clips[clipIndex].name, out, cap);
}
bool Engine::setTrackName(int32_t trackId, const std::string& name) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return false;
    auto nt = cloneTrack(*old);
    nt->name = name;
    republishWithTrack(trackId, nt);
    return true;
}
int32_t Engine::trackName(int32_t trackId, char* out, int32_t cap) const {
    auto t = findTrackAuthoring(trackId);
    return t ? copyStr(t->name, out, cap) : 0;
}
bool Engine::setTrackColorIndex(int32_t trackId, int32_t colorIndex) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return false;
    auto nt = cloneTrack(*old);
    nt->colorIndex = colorIndex;
    republishWithTrack(trackId, nt);
    return true;
}
int32_t Engine::trackColorIndex(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    return t ? t->colorIndex : -1;
}
bool Engine::setTrackPianoFold(int32_t trackId, bool on) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return false;
    if (old->pianoFold == on) return true;
    auto nt = cloneTrack(*old);
    nt->pianoFold = on;
    republishWithTrackRaw(trackId, nt); // a view change, not an edit: no undo step
    return true;
}
int32_t Engine::trackPianoFold(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    return t ? (t->pianoFold ? 1 : 0) : -1;
}
bool Engine::setTrackEditLink(int32_t trackId, bool on) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Group) return false;
    if (old->editLink == on) return true; // no change, no undo step
    auto nt = cloneTrack(*old);
    nt->editLink = on;
    republishWithTrack(trackId, nt); // changes what edits do: an undo step (unlike pianoFold)
    return true;
}
int32_t Engine::trackEditLink(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    return t ? (t->editLink ? 1 : 0) : -1;
}

bool Engine::deleteClip(int32_t trackId, int32_t clipIndex) {
    auto old = findTrackAuthoring(trackId);
    if (!old) return false;
    auto nt = cloneTrack(*old);
    if (nt->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->midiClips.size())) return false;
        auto& mc = nt->midiClips.write();
        mc.erase(mc.begin() + clipIndex);
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->clips.size())) return false;
        auto& ac = nt->clips.write();
        ac.erase(ac.begin() + clipIndex);
    }
    republishWithTrack(trackId, nt);
    return true;
}

// Fully independent copy of a track: cloned instrument/MIDI-FX/insert devices (own DSP
// state), copied clips/automation with fresh warp stretchers, and the UI metadata.
// withContent = false leaves out what it plays: clips, Session slots and automation.
std::shared_ptr<Track> Engine::deepCloneTrack(const Track& src, int32_t newId, bool withContent) {
    auto nt = std::make_shared<Track>(newId, src.type());
    nt->setVolume(src.volume());
    nt->setPan(src.pan());
    nt->setMute(src.mute());
    nt->setSolo(src.solo());
    nt->setArmed(src.armed());
    nt->setCue(src.cue());
    nt->setReturnIndex(src.returnIndex());
    nt->setGroupId(src.groupId()); // keep membership on duplicate (paste resets to top-level)
    nt->setRecordInputSource(src.recordInputSource());
    nt->setInput(src.inputFirst(), src.inputWidth());
    nt->setMonitor(src.monitor());
    nt->setMidiFromTrackId(src.midiFromTrackId());
    nt->setMidiInput(src.midiInputSource(), src.midiInputChannel());
    nt->midiInputUid = src.midiInputUid;
    nt->setMidiOffsetMs(src.midiOffsetMs());
    nt->articulationTable = src.articulationTable;   // the map goes with the instrument, content or not
    nt->articulationMapJson = src.articulationMapJson;
    for (int b = 0; b < kMaxReturns; ++b) nt->setSend(b, src.send(b));
    if (withContent) {
        nt->clips = src.clips; // sample buffers are shared_ptr (immutable) — fine
        nt->takes = src.takes;
        nt->midiClips = src.midiClips;
        nt->sessionSlots = src.sessionSlots;
        nt->automation = src.automation;
    }
    nt->name = src.name;
    nt->colorIndex = src.colorIndex;
    nt->pianoFold = src.pianoFold;
    nt->editLink = src.editLink;
    nt->instrument = cloneInstrument(src);
    if (nt->instrument && src.instrument) nt->instrument->setBypassed(src.instrument->bypassed());
    for (auto& m : src.midiEffects)
        if (auto nm = cloneMidiDevice(*m)) nt->midiEffects.push_back(nm);
    for (auto& d : src.devices)
        if (auto nd = cloneDevice(*d)) nt->devices.push_back(nd);
    // Warped clips must not share a stretcher across tracks — rebuild per clip.
    const double spb = transport_.samplesPerBeat(), devSR = transport_.sampleRate();
    bool hasWarped = false;
    for (const auto& c : nt->clips)
        if (c.warpEnabled && c.sample) { hasWarped = true; break; }
    if (hasWarped) {
        for (auto& c : nt->clips.write())
            if (c.warpEnabled && c.sample) configureClipWarp(c, spb, devSR);
    }
    return nt;
}

int32_t Engine::duplicateTrack(int32_t trackId) {
    auto src = findTrackAuthoring(trackId);
    if (!src) return -1;
    const int32_t newId = nextTrackId_++;
    auto nt = deepCloneTrack(*src, newId);

    // Insert the copy right after the source (new snapshot; checkpoints undo).
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size() + 1);
    for (auto& t : authoring_->tracks) {
        g->tracks.push_back(t);
        if (t->id() == trackId) g->tracks.push_back(nt);
    }
    publish(std::move(g));
    recomputePdc();
    return newId;
}

int32_t Engine::addTrackLike(int32_t trackId) {
    if (trackId == kMasterTrackId) return -1;
    auto src = findTrackAuthoring(trackId);
    if (!src || src->type() == TrackType::Return || src->type() == TrackType::Group) return -1;
    const int32_t newId = nextTrackId_++;
    auto nt = deepCloneTrack(*src, newId, /*withContent=*/false); // publish sizes the Session slots, all empty
    // The source's clips move onto this track, so it must sound the same: refuse it when the
    // instrument or any device didn't copy (a plugin that won't load a second instance).
    if (static_cast<bool>(src->instrument) != static_cast<bool>(nt->instrument)
        || src->midiEffects.size() != nt->midiEffects.size() || src->devices.size() != nt->devices.size())
        return -1;
    nt->setGroupId(-1);
    nt->setArmed(false);
    nt->name.clear();
    nt->colorIndex = -1;

    // After the last regular track. Returns aren't always trailing in the graph (a track
    // added later is appended after them), so place it by the last regular track, not
    // in front of the first return.
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size() + 1);
    std::ptrdiff_t lastRegular = -1;
    for (std::size_t i = 0; i < authoring_->tracks.size(); ++i)
        if (authoring_->tracks[i]->type() != TrackType::Return) lastRegular = static_cast<std::ptrdiff_t>(i);
    if (lastRegular < 0) g->tracks.push_back(nt);
    for (std::size_t i = 0; i < authoring_->tracks.size(); ++i) {
        g->tracks.push_back(authoring_->tracks[i]);
        if (static_cast<std::ptrdiff_t>(i) == lastRegular) g->tracks.push_back(nt);
    }
    publish(std::move(g));
    recomputePdc();
    return newId;
}

bool Engine::removeTrack(int32_t trackId) {
    auto rt = findTrackAuthoring(trackId);
    if (!rt) return false;
    // Close any open plugin editor windows for this track before it leaves the live
    // graph — otherwise the native window lingers on screen after the track is gone.
    // (The track object itself survives in undo history, so the plugin isn't freed
    // yet; hiding the editor is the visible fix.)
    if (rt->instrument) rt->instrument->closeEditor();
    for (auto& d : rt->devices)
        if (d) d->closeEditor();
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks)
        if (t->id() != trackId) g->tracks.push_back(t);
    if (rt->type() == TrackType::Return) compactReturns(*g);
    publish(std::move(g));
    recomputePdc();
    return true;
}

bool Engine::moveTrack(int32_t trackId, int32_t toIndex) {
    auto rt = findTrackAuthoring(trackId);
    if (!rt || rt->type() == TrackType::Return) return false; // returns aren't reorderable here
    // Split into the movable (non-return) list + the returns, which keep their trailing slots.
    std::vector<std::shared_ptr<Track>> regular, returns;
    for (auto& t : authoring_->tracks) {
        if (t->type() == TrackType::Return) returns.push_back(t);
        else
            regular.push_back(t);
    }
    int32_t from = -1;
    for (int32_t i = 0; i < static_cast<int32_t>(regular.size()); ++i)
        if (regular[i]->id() == trackId) {
            from = i;
            break;
        }
    if (from < 0) return false;
    int32_t to = std::clamp(toIndex, 0, static_cast<int32_t>(regular.size()) - 1);
    if (to == from) return true;
    auto tr = regular[from];
    regular.erase(regular.begin() + from);
    regular.insert(regular.begin() + to, tr);
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(regular.size() + returns.size());
    for (auto& t : regular) g->tracks.push_back(t);
    for (auto& t : returns) g->tracks.push_back(t);
    publish(std::move(g));
    recomputePdc();
    return true;
}

// --- track groups (submix buses) -------------------------------------------
int32_t Engine::addGroupTrack() {
    auto g = std::make_shared<Graph>(*authoring_);
    const int32_t id = nextTrackId_++;
    g->tracks.push_back(std::make_shared<Track>(id, TrackType::Group));
    publish(g);
    return id;
}

int32_t Engine::createGroup(const int32_t* ids, int32_t n) {
    if (!ids || n <= 0) return -1;
    std::vector<int32_t> members;
    int32_t parent = -1;
    for (int32_t i = 0; i < n; ++i) {
        auto t = findTrackAuthoring(ids[i]);
        if (!t || t->type() == TrackType::Return) continue;
        if (members.empty()) parent = t->groupId(); // nest the group under the members' common parent
        if (std::find(members.begin(), members.end(), ids[i]) == members.end()) members.push_back(ids[i]);
    }
    if (members.empty()) return -1;
    const int32_t gid = nextTrackId_++;
    auto grp = std::make_shared<Track>(gid, TrackType::Group);
    grp->setGroupId(parent);
    auto isMember = [&](int32_t id) { return std::find(members.begin(), members.end(), id) != members.end(); };

    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size() + 1);
    bool placed = false;
    for (auto& t : authoring_->tracks) {
        if (isMember(t->id())) {
            if (!placed) {
                g->tracks.push_back(grp);
                placed = true;
            } // group sits at the topmost member
            auto nt = cloneTrack(*t);
            nt->setGroupId(gid);
            g->tracks.push_back(nt);
        } else {
            g->tracks.push_back(t);
        }
    }
    if (!placed) g->tracks.push_back(grp);
    publish(std::move(g));
    recomputePdc();
    return gid;
}

bool Engine::ungroup(int32_t groupId) {
    auto grp = findTrackAuthoring(groupId);
    if (!grp || grp->type() != TrackType::Group) return false;
    for (auto& d : grp->devices)
        if (d) d->closeEditor();           // its plugin windows shouldn't linger
    const int32_t parent = grp->groupId(); // children reparent up one level
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks) {
        if (t->id() == groupId) continue; // drop the group track
        if (t->groupId() == groupId) {
            auto nt = cloneTrack(*t);
            nt->setGroupId(parent);
            g->tracks.push_back(nt);
        } else
            g->tracks.push_back(t);
    }
    publish(std::move(g));
    recomputePdc();
    return true;
}

bool Engine::setTrackGroup(int32_t trackId, int32_t groupId) {
    auto t = findTrackAuthoring(trackId);
    if (!t || t->type() == TrackType::Return || trackId == groupId) return false;
    if (t->groupId() == groupId) return true; // already there
    if (groupId >= 0) {
        auto grp = findTrackAuthoring(groupId);
        if (!grp || grp->type() != TrackType::Group) return false;
        // Reject cycles: groupId must not live inside trackId's own subtree.
        for (int32_t a = groupId; a >= 0;) {
            if (a == trackId) return false;
            auto at = findTrackAuthoring(a);
            a = at ? at->groupId() : -1;
        }
    }
    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& tt : authoring_->tracks) {
        if (tt->id() == trackId) {
            auto nt = cloneTrack(*tt);
            nt->setGroupId(groupId);
            g->tracks.push_back(nt);
        } else
            g->tracks.push_back(tt);
    }
    publish(std::move(g));
    recomputePdc();
    return true;
}

// --- multi-track sets (header multi-selection) -----------------------------
std::vector<std::shared_ptr<Track>> Engine::expandTrackSet(const int32_t* ids, int32_t n) const {
    std::vector<std::shared_ptr<Track>> out;
    if (!ids || n <= 0) return out;
    std::set<int32_t> want(ids, ids + n);
    // A track belongs when it or any ancestor group is in the set.
    auto inSet = [&](const Track& t) {
        if (want.count(t.id())) return true;
        for (int32_t a = t.groupId(), hops = 0; a >= 0 && hops < 64; ++hops) {
            if (want.count(a)) return true;
            auto p = findTrackAuthoring(a);
            a = p ? p->groupId() : -1;
        }
        return false;
    };
    for (auto& t : authoring_->tracks)
        if (inSet(*t)) out.push_back(t);
    return out;
}

// Deleting a return leaves a hole in the bus slots, but the renderer only runs buses
// 0..count-1 and addReturnTrack hands out slot `count` — so the survivors move down to
// 0..n-1 (in track order) and every send — level and lane — follows its bus; sends to a
// deleted bus go.
// Changed tracks are cloned, never edited in place: the old graph is the undo snapshot.
void Engine::compactReturns(Graph& g) const {
    int32_t remap[kMaxReturns];
    std::fill(std::begin(remap), std::end(remap), -1);
    int32_t n = 0;
    for (auto& t : g.tracks) {
        if (t->type() != TrackType::Return) continue;
        const int32_t old = t->returnIndex();
        if (old >= 0 && old < kMaxReturns) remap[old] = n++;
    }
    for (auto& t : g.tracks) {
        if (t->type() == TrackType::Return) {
            const int32_t old = t->returnIndex();
            const int32_t idx = (old >= 0 && old < kMaxReturns) ? remap[old] : -1;
            if (idx < 0 || idx == old) continue;
            auto nt = cloneTrack(*t);
            nt->setReturnIndex(idx);
            t = std::move(nt);
            continue;
        }
        float sends[kMaxReturns] = {};
        for (int32_t b = 0; b < kMaxReturns; ++b)
            if (remap[b] >= 0) sends[remap[b]] = t->send(b);
        bool changed = false;
        for (int32_t b = 0; b < kMaxReturns; ++b)
            if (sends[b] != t->send(b)) changed = true;
        // Send lanes (specs/072) follow their bus too; a lane to a deleted bus goes.
        auto busOf = [&](const TrackLane& l) {
            return l.deviceIndex >= 0 && l.deviceIndex < kMaxReturns ? remap[l.deviceIndex] : -1;
        };
        for (const auto& l : t->automation)
            if (l.target == AutomationTarget::Send && !l.nested() && busOf(l) != l.deviceIndex) changed = true;
        if (!changed) continue;
        auto nt = cloneTrack(*t);
        for (int32_t b = 0; b < kMaxReturns; ++b) nt->setSend(b, sends[b]);
        bool anySendLane = false;
        for (const auto& l : nt->automation)
            if (l.target == AutomationTarget::Send && !l.nested()) { anySendLane = true; break; }
        if (anySendLane) {
            auto& lanes = nt->automation.write();
            for (auto& l : lanes)
                if (l.target == AutomationTarget::Send && !l.nested()) l.deviceIndex = busOf(l);
            lanes.erase(std::remove_if(lanes.begin(), lanes.end(),
                            [](const TrackLane& l) { return l.target == AutomationTarget::Send && l.deviceIndex < 0; }),
                lanes.end());
        }
        t = std::move(nt);
    }
}

std::vector<int32_t> Engine::insertTrackClones(
    const std::vector<std::shared_ptr<Track>>& src, int32_t afterId, int32_t rootParent, bool keepParent) {
    std::map<int32_t, int32_t> remap; // source id -> copy id
    for (auto& s : src)
        if (s->type() != TrackType::Return) remap[s->id()] = nextTrackId_++;
    std::vector<std::shared_ptr<Track>> clones;
    std::vector<int32_t> newIds;
    for (auto& s : src) {
        if (s->type() == TrackType::Return) continue; // return-bus identity can't be duplicated
        auto nt = deepCloneTrack(*s, remap[s->id()]);
        auto it = remap.find(s->groupId());
        nt->setGroupId(it != remap.end() ? it->second : keepParent ? s->groupId() : rootParent);
        clones.push_back(nt);
        newIds.push_back(nt->id());
    }
    if (clones.empty()) return newIds;

    auto g = std::make_shared<Graph>();
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size() + clones.size());
    for (auto& t : authoring_->tracks) g->tracks.push_back(t);
    int32_t insertAt = -1;
    for (int32_t i = 0; i < static_cast<int32_t>(g->tracks.size()); ++i)
        if (g->tracks[i]->id() == afterId && g->tracks[i]->type() != TrackType::Return) {
            insertAt = i + 1;
            break;
        }
    if (insertAt < 0) {
        // Append after the last non-return track so the copies sit with the regular tracks.
        insertAt = static_cast<int32_t>(g->tracks.size());
        for (int32_t i = 0; i < static_cast<int32_t>(g->tracks.size()); ++i)
            if (g->tracks[i]->type() == TrackType::Return) {
                insertAt = i;
                break;
            }
    }
    g->tracks.insert(g->tracks.begin() + insertAt, clones.begin(), clones.end());
    publish(std::move(g));
    recomputePdc();
    return newIds;
}

int32_t Engine::duplicateTracks(const int32_t* ids, int32_t n, int32_t* outIds, int32_t cap) {
    auto set = expandTrackSet(ids, n);
    set.erase(std::remove_if(set.begin(), set.end(),
                  [](const std::shared_ptr<Track>& t) { return t->type() == TrackType::Return; }),
        set.end());
    if (set.empty()) return -1;
    auto newIds = insertTrackClones(set, set.back()->id(), -1, /*keepParent*/ true);
    const int32_t count = static_cast<int32_t>(newIds.size());
    if (outIds)
        for (int32_t i = 0; i < count && i < cap; ++i) outIds[i] = newIds[i];
    return count > 0 ? count : -1;
}

bool Engine::removeTracks(const int32_t* ids, int32_t n) {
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
    inheritGraphLevel(*g, *authoring_);
    g->tracks.reserve(authoring_->tracks.size());
    for (auto& t : authoring_->tracks)
        if (!drop.count(t->id())) g->tracks.push_back(t);
    if (anyReturn) compactReturns(*g);
    publish(std::move(g));
    recomputePdc();
    return true;
}

// --- track clipboard (copy/cut/paste) --------------------------------------
bool Engine::copyTrack(int32_t trackId) {
    return copyTracks(&trackId, 1);
}

bool Engine::copyTracks(const int32_t* ids, int32_t n) {
    auto set = expandTrackSet(ids, n);
    if (set.empty()) return false;
    std::vector<std::shared_ptr<Track>> clip;
    clip.reserve(set.size());
    for (auto& t : set) clip.push_back(deepCloneTrack(*t, t->id())); // source id kept for re-linking
    trackClipboard_ = std::move(clip);
    return true;
}

bool Engine::hasTrackClipboard() const {
    return !trackClipboard_.empty();
}

int32_t Engine::pasteTrack() {
    std::vector<int32_t> ids(trackClipboard_.size());
    int32_t n = pasteTracks(-1, ids.data(), static_cast<int32_t>(ids.size()));
    return n > 0 ? ids[0] : -1;
}

int32_t Engine::pasteTracks(int32_t afterTrackId, int32_t* outIds, int32_t cap) {
    if (trackClipboard_.empty()) return -1;
    // Land next to the anchor, in its group; without one, top-level (the source groups may be gone).
    int32_t parent = -1;
    auto anchor = findTrackAuthoring(afterTrackId);
    if (anchor && anchor->type() != TrackType::Return && anchor->id() != kMasterTrackId) parent = anchor->groupId();
    else
        afterTrackId = -1;
    auto newIds = insertTrackClones(trackClipboard_, afterTrackId, parent, /*keepParent*/ false);
    const int32_t count = static_cast<int32_t>(newIds.size());
    if (outIds)
        for (int32_t i = 0; i < count && i < cap; ++i) outIds[i] = newIds[i];
    return count > 0 ? count : -1;
}

int32_t Engine::addMidiClip(int32_t trackId, double startBeat, double lengthBeats) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Instrument) return -1;
    auto nt = cloneTrack(*old);
    MidiClip c;
    c.startBeat = startBeat;
    c.lengthBeats = lengthBeats;
    nt->midiClips.write().push_back(c);
    const int32_t idx = static_cast<int32_t>(nt->midiClips.size()) - 1;
    republishWithTrack(trackId, nt);
    return idx;
}

bool Engine::setClipNotes(int32_t trackId, int32_t clipIndex, const NotaNoteData* notes, int32_t count) {
    auto old = findTrackAuthoring(trackId);
    if (!old || clipIndex < 0 || clipIndex >= static_cast<int32_t>(old->midiClips.size())) return false;
    auto nt = cloneTrack(*old);
    MidiClip& clip = nt->midiClips.write()[clipIndex];
    clip.notes.clear();
    clip.notes.reserve(count);
    for (int32_t i = 0; i < count; ++i) { clip.notes.push_back(noteFromData(notes[i])); }
    republishWithTrack(trackId, nt);
    return true;
}

bool Engine::setClipNotesLive(int32_t trackId, int32_t clipIndex, const NotaNoteData* notes, int32_t count) {
    auto old = findTrackAuthoring(trackId);
    if (!old || clipIndex < 0 || clipIndex >= static_cast<int32_t>(old->midiClips.size())) return false;
    auto nt = cloneTrack(*old);
    MidiClip& clip = nt->midiClips.write()[clipIndex];
    clip.notes.clear();
    clip.notes.reserve(count);
    for (int32_t i = 0; i < count; ++i) { clip.notes.push_back(noteFromData(notes[i])); }
    republishWithTrackRaw(trackId, nt); // no undo checkpoint — the UI seeds one per gesture
    return true;
}

int32_t Engine::getClipNotes(int32_t trackId, int32_t clipIndex, NotaNoteData* out, int32_t maxNotes) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->midiClips.size())) return 0;
    const MidiClip& clip = t->midiClips[clipIndex];
    const int32_t n = std::min<int32_t>(maxNotes, static_cast<int32_t>(clip.notes.size()));
    for (int32_t i = 0; i < n; ++i) noteToData(clip.notes[i], out[i]);
    return n;
}

// ---- recorded MPE store ----------------------------------------------------------

int32_t Engine::storeNoteExpr(std::shared_ptr<const NoteExpr> e) {
    if (!e || e->empty()) return 0;
    std::lock_guard<std::mutex> lk(exprMx_);
    const int32_t id = nextExprId_++;
    exprStore_.emplace(id, std::move(e));
    return id;
}

int32_t Engine::createNoteExpr(const NotaExprPoint* points, int32_t count) {
    if (!points || count <= 0) return 0;
    auto e = std::make_shared<NoteExpr>();
    for (int32_t i = 0; i < count; ++i) {
        const auto& p = points[i];
        if (p.dim < 0 || p.dim >= kExprDims || !std::isfinite(p.beat) || !std::isfinite(p.value)) continue;
        const float v = p.dim == ExprBend ? std::clamp(p.value, -96.0f, 96.0f) : std::clamp(p.value, 0.0f, 1.0f);
        e->dim[p.dim].push_back({std::max(0.0f, p.beat), v});
    }
    for (auto& d : e->dim)
        std::stable_sort(d.begin(), d.end(), [](const ExprPoint& a, const ExprPoint& b) { return a.beat < b.beat; });
    return storeNoteExpr(std::move(e));
}

int32_t Engine::noteExprPoints(int32_t id, NotaExprPoint* out, int32_t maxPoints) const {
    std::shared_ptr<const NoteExpr> e;
    {
        std::lock_guard<std::mutex> lk(exprMx_);
        auto it = exprStore_.find(id);
        if (it == exprStore_.end()) return 0;
        e = it->second;
    }
    int32_t n = 0;
    for (int32_t d = 0; d < kExprDims; ++d)
        for (const auto& p : e->dim[d]) {
            if (out && n < maxPoints) out[n] = NotaExprPoint{d, p.beat, p.value};
            ++n;
        }
    return out ? std::min(n, maxPoints) : n;
}

Note Engine::noteFromData(const NotaNoteData& d) const {
    Note n;
    n.pitch = d.pitch;
    n.startBeat = d.start_beat;
    n.lengthBeats = d.length_beats;
    n.velocity = d.velocity;
    n.articulation = d.articulation_id > 0 ? d.articulation_id : 0;
    if (d.expr_id > 0) {
        std::lock_guard<std::mutex> lk(exprMx_);
        auto it = exprStore_.find(d.expr_id);
        if (it != exprStore_.end()) {
            n.exprId = d.expr_id;
            n.expr = it->second;
        }
    }
    return n;
}

void Engine::noteToData(const Note& n, NotaNoteData& d) {
    d.pitch = n.pitch;
    d.start_beat = n.startBeat;
    d.length_beats = n.lengthBeats;
    d.velocity = n.velocity;
    d.expr_id = n.expr ? n.exprId : 0;
    d.articulation_id = n.articulation;
}

// --- articulation maps (specs/085) ---------------------------------------------------------

namespace {
constexpr int32_t kMaxArticulationJson = 16 * 1024 * 1024; // the map file's own limit
}

bool Engine::setTrackArticulationMap(int32_t trackId, int32_t defaultId, const NotaArticulationEntry* entries,
    int32_t entryCount, const NotaArticulationAction* actions, int32_t actionCount, const char* json, int32_t jsonLen) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Instrument) return false;
    if (jsonLen < 0 || jsonLen > kMaxArticulationJson || (jsonLen > 0 && !json)) return false;
    // Sizes checked before anything is allocated for them; the rest is ArticulationTable::build's.
    if (entryCount < 0 || actionCount < 0 || entryCount > kArticulationMaxEntries || actionCount > kArticulationMaxActions)
        return false;
    if ((entryCount > 0 && !entries) || (actionCount > 0 && !actions)) return false;
    std::vector<ArticulationEntry> e(static_cast<size_t>(entryCount));
    for (int32_t i = 0; i < entryCount; ++i) {
        const NotaArticulationEntry& s = entries[i];
        e[i] = {s.id, static_cast<ArticulationTrigger>(s.trigger_mode), s.offset_ms, s.lead_ms, s.action_start, s.action_count};
    }
    std::vector<ArticulationAction> a(static_cast<size_t>(actionCount));
    for (int32_t i = 0; i < actionCount; ++i) {
        const NotaArticulationAction& s = actions[i];
        a[i] = {static_cast<ArticulationActionKind>(s.kind), s.channel, s.data1, s.data2};
    }
    auto table = ArticulationTable::build(defaultId, e.data(), entryCount, a.data(), actionCount);
    if (!table) return false;
    auto nt = cloneTrack(*old);
    nt->articulationTable = std::move(table);
    nt->articulationMapJson = std::make_shared<const std::string>(json ? json : "", static_cast<size_t>(jsonLen));
    republishWithTrack(trackId, nt); // the clips' timelines are rebuilt as it publishes
    return true;
}

bool Engine::clearTrackArticulationMap(int32_t trackId) {
    auto old = findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Instrument) return false;
    if (!old->articulationTable && !old->articulationMapJson) return true; // nothing to undo
    auto nt = cloneTrack(*old);
    nt->articulationTable = nullptr;
    nt->articulationMapJson = nullptr;
    republishWithTrack(trackId, nt);
    return true;
}

int32_t Engine::trackArticulationMapJson(int32_t trackId, char* out, int32_t maxLen) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || !t->articulationMapJson) return 0;
    const std::string& s = *t->articulationMapJson;
    const auto n = static_cast<int32_t>(s.size());
    if (out && maxLen >= n) std::memcpy(out, s.data(), s.size());
    return n;
}

std::shared_ptr<const ArticulationTable> Engine::trackArticulationTable(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    return t ? t->articulationTable : nullptr;
}

int32_t Engine::clipNoteCount(int32_t trackId, int32_t clipIndex) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->midiClips.size())) return 0;
    return static_cast<int32_t>(t->midiClips[clipIndex].notes.size());
}

// --- freeze (M7) -----------------------------------------------------------
// Frozen-audio blob layout: [double frozenSpb][int64 frameCount] then frameCount
// interleaved-stereo float samples. Small, self-describing; version-free (any change
// bumps the whole project format).
namespace {
constexpr int kFreezeHeaderBytes = static_cast<int>(sizeof(double) + sizeof(int64_t));
// Negative spb distinguishes a mapped freeze from legacy PCM. FTM2 (specs/099) stores
// {beat, bpm, incomingBpm, curve}; FTM1 (#568 builds) stored the old step/linear/Bezier
// points and is read back approximately (Bezier segments as linear).
constexpr uint32_t kFreezeMapMagicV1 = 0x314d5446; // FTM1
constexpr uint32_t kFreezeMapMagic = 0x324d5446;   // FTM2
constexpr uint32_t kFreezeRetainedMagic = 0x334d5446; // FTM3
constexpr int kFreezeMapHeaderBytes = 2 * sizeof(uint32_t) + 2 * sizeof(double);
constexpr int kFreezeRetainedHeaderBytes = sizeof(uint32_t) + sizeof(double);
constexpr int kFreezePointBytesV1 = 8 * sizeof(double);
constexpr int kFreezePointBytes = 4 * sizeof(double); // explicit fields, never native struct padding
}

int64_t Engine::beginFreeze(int32_t trackId, double lengthBeats, double tailSec, double startBeat) {
    auto t = findTrackAuthoring(trackId);
    if (!t) return 0;
    if (t->type() != TrackType::Instrument && t->type() != TrackType::Audio) return 0;
    const double sr = transport_.sampleRate() > 0.0 ? transport_.sampleRate() : 44100.0;
    const double spb = transport_.samplesPerBeat();
    if (spb <= 0.0 || !std::isfinite(lengthBeats) || lengthBeats <= 0.0 ||
        !std::isfinite(startBeat) || startBeat < 0 || !std::isfinite(tailSec)) return 0;
    // tailSec lets reverb/delay tails ring past the last clip (0 for an exact-range bounce).
    const double seconds = beatToSeconds(startBeat + lengthBeats) - beatToSeconds(startBeat);
    if (!std::isfinite(seconds) || seconds <= 0 || seconds + std::max(0.0, tailSec) >
        static_cast<double>(std::numeric_limits<int64_t>::max() / (2 * sizeof(float))) / sr) return 0;
    int64_t frames = static_cast<int64_t>(std::ceil(seconds * sr)) + static_cast<int64_t>(std::max(0.0, tailSec) * sr);
    if (frames <= 0) return 0;
    freezeCaptureBuf_.assign(static_cast<size_t>(frames) * 2, 0.0f);
    freezeCapFrames_ = frames;
    freezeCursor_ = 0;
    freezeCaptureSpb_ = spb;
    freezeCaptureTiming_.reset();
    if (tempoMap() || startBeat != 0.0)
        freezeCaptureTiming_ = std::make_shared<const Track::FrozenTiming>(
            Track::FrozenTiming{authoring_->tempoMap, sr, startBeat});
    freezeCaptureTrackId_.store(trackId, std::memory_order_relaxed);
    return frames;
}

void Engine::endFreeze(int32_t trackId) {
    freezeCaptureTrackId_.store(-1, std::memory_order_relaxed);
    auto old = findTrackAuthoring(trackId);
    if (!old || freezeCaptureBuf_.empty()) {
        cancelFreeze();
        return;
    }
    auto buf = std::make_shared<std::vector<float>>(std::move(freezeCaptureBuf_));
    freezeCaptureBuf_ = std::vector<float>(); // reset the moved-from vector
    auto nt = cloneTrack(*old);
    nt->frozenBuf = buf; // shared_ptr<vector> → shared_ptr<const vector>
    nt->frozenSpb = freezeCaptureSpb_;
    nt->frozenTiming = std::move(freezeCaptureTiming_);
    nt->setFrozen(true);
    republishWithTrackRaw(trackId, std::move(nt)); // a view toggle, not an undo step
    freezeCapFrames_ = 0;
    freezeCursor_ = 0;
}

void Engine::cancelFreeze() {
    freezeCaptureTrackId_.store(-1, std::memory_order_relaxed);
    freezeCaptureBuf_ = std::vector<float>();
    freezeCapFrames_ = 0;
    freezeCursor_ = 0;
    freezeCaptureTiming_.reset();
}

int64_t Engine::takeFreezeCapture(float* out, int64_t capFrames) {
    const int64_t n = (out && capFrames > 0) ? std::min(capFrames, freezeCursor_) : 0;
    if (n > 0) std::memcpy(out, freezeCaptureBuf_.data(), static_cast<size_t>(n) * 2 * sizeof(float));
    cancelFreeze(); // disarm + free the capture; the track itself is untouched
    return n;
}

void Engine::unfreeze(int32_t trackId) {
    auto old = findTrackAuthoring(trackId);
    if (!old || !old->frozen()) return;
    auto nt = cloneTrack(*old);
    nt->setFrozen(false);
    nt->frozenBuf.reset();
    nt->frozenSpb = 0.0;
    nt->frozenTiming.reset();
    republishWithTrackRaw(trackId, std::move(nt));
}

bool Engine::trackFrozen(int32_t trackId) const {
    auto t = findTrackAuthoring(trackId);
    return t && t->frozen() && t->frozenBuf != nullptr;
}

int32_t Engine::freezeGetState(int32_t trackId, uint8_t* out, int32_t cap) const {
    auto t = findTrackAuthoring(trackId);
    if (!t || !t->frozen() || !t->frozenBuf) return 0;
    const std::vector<float>& buf = *t->frozenBuf;
    const int64_t frames = static_cast<int64_t>(buf.size() / 2);
    const auto* timing = t->frozenTiming.get();
    const uint32_t count = timing && timing->map ? static_cast<uint32_t>(timing->map->points.size()) : 0;
    const bool retained = timing && timing->playbackBpm > 0;
    const uint32_t playbackCount = retained && timing->playbackMap
        ? static_cast<uint32_t>(timing->playbackMap->points.size()) : 0;
    const int64_t header = kFreezeHeaderBytes + (timing ? kFreezeMapHeaderBytes + count * kFreezePointBytes : 0) +
        (retained ? kFreezeRetainedHeaderBytes + playbackCount * kFreezePointBytes : 0);
    const int64_t size = header + frames * 2 * static_cast<int64_t>(sizeof(float));
    if (size > std::numeric_limits<int32_t>::max()) return 0; // 2 GB cap
    if (out && cap >= size) {
        const double spb = timing ? -t->frozenSpb : t->frozenSpb;
        std::memcpy(out, &spb, sizeof(double));
        std::memcpy(out + sizeof(double), &frames, sizeof(int64_t));
        if (timing) {
            uint8_t* cursor = out + kFreezeHeaderBytes;
            auto write = [&](const auto& value) { std::memcpy(cursor, &value, sizeof(value)); cursor += sizeof(value); };
            auto writeMap = [&](const std::shared_ptr<const TempoMap>& map) {
                if (!map) return;
                for (const auto& p : map->points) {
                    const double values[] = {p.beat, p.bpm, p.incomingBpm, static_cast<double>(p.curve)};
                    std::memcpy(cursor, values, sizeof(values)); cursor += sizeof(values);
                }
            };
            write(retained ? kFreezeRetainedMagic : kFreezeMapMagic);
            write(count); write(timing->sampleRate); write(timing->startBeat);
            writeMap(timing->map);
            if (retained) {
                write(playbackCount); write(timing->playbackBpm);
                writeMap(timing->playbackMap);
            }
        }
        std::memcpy(out + header, buf.data(), static_cast<size_t>(frames) * 2 * sizeof(float));
    }
    return static_cast<int32_t>(size);
}

void Engine::freezeSetState(int32_t trackId, const uint8_t* data, int32_t size) {
    if (!data || size < kFreezeHeaderBytes) return;
    auto old = findTrackAuthoring(trackId);
    if (!old) return;
    double spb = 0.0;
    int64_t frames = 0;
    std::memcpy(&spb, data, sizeof(double));
    std::memcpy(&frames, data + sizeof(double), sizeof(int64_t));
    if (frames <= 0 || !std::isfinite(spb) || spb == 0.0) return;
    int64_t header = kFreezeHeaderBytes;
    std::shared_ptr<const Track::FrozenTiming> timing;
    if (spb < 0) {
        if (size - header < kFreezeMapHeaderBytes) return;
        const uint8_t* cursor = data + header;
        auto read = [&](auto& value) { std::memcpy(&value, cursor, sizeof(value)); cursor += sizeof(value); };
        uint32_t magic = 0, count = 0;
        double sr = 0, start = 0;
        read(magic); read(count); read(sr); read(start);
        const bool v1 = magic == kFreezeMapMagicV1;
        const bool retained = magic == kFreezeRetainedMagic;
        if ((magic != kFreezeMapMagic && !v1 && !retained) || count > TempoMap::kMaxPoints || !std::isfinite(sr) || sr <= 0 ||
            !std::isfinite(start) || start < 0) return;
        header += kFreezeMapHeaderBytes + static_cast<int64_t>(count) * (v1 ? kFreezePointBytesV1 : kFreezePointBytes);
        if (header > size || frames > (size - header) / (2 * static_cast<int64_t>(sizeof(float)))) return;
        std::vector<TempoMap::Point> points;
        points.reserve(count);
        double prevBpm = 0; int prevShape = 1;
        for (uint32_t i = 0; i < count; ++i) {
            if (v1) { // beat, bpm, shape, x1, y1, x2, y2, incoming_bpm
                double v[8]; std::memcpy(v, cursor, sizeof(v)); cursor += sizeof(v);
                if (!std::isfinite(v[2]) || v[2] < 0 || v[2] > 2) return;
                const double bpm = TempoMap::clampBpm(v[1]);
                const double incoming = i == 0 ? bpm : prevShape == 0 ? prevBpm
                    : TempoMap::clampBpm(v[7] > 0 ? v[7] : v[1]);
                points.push_back({v[0], bpm, incoming, 0.0f});
                prevBpm = bpm; prevShape = static_cast<int>(v[2]);
            } else {
                double v[4]; std::memcpy(v, cursor, sizeof(v)); cursor += sizeof(v);
                points.push_back({v[0], v[1], v[2], static_cast<float>(v[3])});
            }
        }
        if (!points.empty() && !TempoMap::valid(points)) return;
        auto map = points.empty() ? nullptr : std::make_shared<const TempoMap>(std::move(points));
        Track::FrozenTiming parsed{std::move(map), sr, start};
        if (retained) {
            if (size - header < kFreezeRetainedHeaderBytes) return;
            uint32_t playbackCount = 0;
            read(playbackCount); read(parsed.playbackBpm);
            if (playbackCount > TempoMap::kMaxPoints || !(parsed.playbackBpm >= 1 && parsed.playbackBpm <= 999))
                return;
            header += kFreezeRetainedHeaderBytes + static_cast<int64_t>(playbackCount) * kFreezePointBytes;
            if (header > size || frames > (size - header) / (2 * static_cast<int64_t>(sizeof(float)))) return;
            std::vector<TempoMap::Point> playback;
            playback.reserve(playbackCount);
            for (uint32_t i = 0; i < playbackCount; ++i) {
                double v[4]; std::memcpy(v, cursor, sizeof(v)); cursor += sizeof(v);
                playback.push_back({v[0], v[1], v[2], static_cast<float>(v[3])});
            }
            if (!playback.empty()) {
                if (!TempoMap::valid(playback)) return;
                parsed.playbackMap = std::make_shared<const TempoMap>(std::move(playback));
            }
        }
        timing = std::make_shared<const Track::FrozenTiming>(std::move(parsed));
        spb = -spb;
    }
    if (frames > (size - header) / (2 * static_cast<int64_t>(sizeof(float)))) return;
    auto buf = std::make_shared<std::vector<float>>(static_cast<size_t>(frames) * 2);
    std::memcpy(buf->data(), data + header, static_cast<size_t>(frames) * 2 * sizeof(float));
    auto nt = cloneTrack(*old);
    nt->frozenBuf = buf;
    nt->frozenSpb = spb;
    nt->frozenTiming = std::move(timing);
    nt->setFrozen(true);
    republishWithTrackRaw(trackId, std::move(nt));
}

} // namespace nota
