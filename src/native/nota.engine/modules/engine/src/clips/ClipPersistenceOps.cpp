// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// ClipOps — audio/sample persistence, waveform peaks, track/clip UI metadata, MIDI notes, MPE store, and articulation maps.

#include "clips/ClipOps.h"
#include "clips/ClipHelpers.h"
#include "core/EnginePrelude.h"
#include "core/EngineRuntime.h"
#include "session/SessionOps.h"
#include "model/ArticulationTable.h"
#include "model/Graph.h"
#include "model/MidiClip.h"
#include "model/Track.h"
#include "model/TrackContent.h"
#include "nota/devices/racks/RackCore.h" // IWYU pragma: keep
#include "nota/dsp/capabilities/IMosaicInstrument.h"
#include "nota/dsp/capabilities/IRhythmInstrument.h"
#include "nota/dsp/capabilities/ISampleInstrument.h"
#include "nota/engine/Types.h"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <memory>
#include <mutex>
#include <optional>
#include <set>
#include <string>
#include <utility>
#include <vector>

namespace nota::detail {

// --- audio persistence (M7-6b) ---------------------------------------------
std::shared_ptr<SampleBuffer> ClipOps::findSampleById(int64_t sampleId) const {
    if (sampleId <= 0) return nullptr;
    for (auto& t : rt_.authoring_->tracks) {
        for (auto& c : t->clips)
            if (c.sample && c.sample->id == sampleId) return c.sample;
        for (auto& k : t->takes)
            if (k.sample && k.sample->id == sampleId) return k.sample;
        for (auto& sl : t->sessionSlots)
            if (sl.audio.sample && sl.audio.sample->id == sampleId) return sl.audio.sample;
        if (auto* smp = dynamic_cast<const dsp::capabilities::ISampleInstrument*>(t->instrument.get()))
            if (smp->sample() && smp->sample()->id == sampleId) return smp->sample();
        // Nota Mosaic's zones (the editor's waveform; never bundled — they are referenced).
        if (auto* mo = dynamic_cast<const dsp::capabilities::IMosaicInstrument*>(t->instrument.get()))
            for (const auto& b : mo->loadedSamples())
                if (b->id == sampleId) return b;
        // Nota Rhythm per-voice one-shots.
        if (auto* rh = dynamic_cast<const dsp::capabilities::IRhythmInstrument*>(t->instrument.get()))
            for (int v = 0; v < rh->rhythmVoiceCount(); ++v)
                if (auto b = rh->voiceSampleBuf(v))
                    if (b->id == sampleId) return b;
        // Samplers and Mosaics in a rack's chains (Drum Rack pads / Instrument Rack chains), and
        // in the pads of a Drum Rack nested in a chain (specs/041).
        if (auto b = chainSampleById(dynamic_cast<RackCore*>(t->instrument.get()), sampleId, 0)) return b;
    }
    return nullptr;
}

std::shared_ptr<SampleBuffer> ClipOps::chainSampleById(const RackCore* rack, int64_t sampleId, int depth) {
    if (!rack || depth > 1) return nullptr;
    for (int32_t c = 0; c < rack->chainCount(); ++c) {
        Instrument* inst = rack->chainInstrument(c);
        if (auto* smp = dynamic_cast<const dsp::capabilities::ISampleInstrument*>(inst))
            if (smp->sample() && smp->sample()->id == sampleId) return smp->sample();
        if (auto* mo = dynamic_cast<const dsp::capabilities::IMosaicInstrument*>(inst))
            for (const auto& b : mo->loadedSamples())
                if (b->id == sampleId) return b;
        if (auto b = chainSampleById(dynamic_cast<RackCore*>(inst), sampleId, depth + 1)) return b;
    }
    return nullptr;
}

bool ClipOps::audioClipInfo(int32_t trackId, int32_t clipIndex, AudioClipInfo* out) const {
    if (!out) return false;
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || t->type() != TrackType::Audio) return false;
    if (!audioClipRef(*t, clipIndex)) return false;
    const AudioClip& c = (*audioClipRef(*t, clipIndex));
    out->startBeat = c.startBeat;
    out->sourceOffsetFrames = c.sourceOffsetFrames;
    out->lengthFrames = c.lengthFrames;
    out->gain = c.gain;
    out->sampleId = c.sample ? c.sample->id : 0;
    out->pitchSemitones = c.pitchSemitones;
    out->warpEnabled = c.warpEnabled ? 1 : 0;
    out->warpMode = static_cast<int32_t>(c.warpMode);
    out->warpBeats = c.warpBeats;
    out->warpPlayStart = c.warpPlayStart;
    out->warpPlayEnd = c.warpPlayEnd;
    out->reversed = c.reversed ? 1 : 0;
    return true;
}

bool ClipOps::setClipGain(int32_t trackId, int32_t clipIndex, float gain) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    auto nt = rt_.cloneTrack(*old);
    (*audioClipWrite(*nt, clipIndex)).gain = gain < 0.0f ? 0.0f : gain;
    rt_.session().syncSessionAudioSlot(*nt, clipIndex);
    rt_.republishWithTrack(trackId, nt);
    return true;
}

bool ClipOps::clipAdsr(int32_t trackId, int32_t clipIndex, engine::ClipAdsr* out) const {
    if (!out) return false;
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || t->type() != TrackType::Audio) return false;
    if (!audioClipRef(*t, clipIndex)) return false;
    const ClipAdsr& a = (*audioClipRef(*t, clipIndex)).adsr;
    out->attackBeats = a.attack;
    out->decayBeats = a.decay;
    out->releaseBeats = a.release;
    out->sustain = a.sustain;
    out->attackCurve = a.attackCurve;
    out->decayCurve = a.decayCurve;
    out->releaseCurve = a.releaseCurve;
    return true;
}

// ADSR is plain clip data (no cache to rebuild), so this is as cheap as a gain change.
bool ClipOps::setClipAdsr(int32_t trackId, int32_t clipIndex, const engine::ClipAdsr& in) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Audio) return false;
    if (!audioClipRef(*old, clipIndex)) return false;
    ClipAdsr a;
    a.attack = in.attackBeats;
    a.decay = in.decayBeats;
    a.release = in.releaseBeats;
    a.sustain = in.sustain;
    a.attackCurve = in.attackCurve;
    a.decayCurve = in.decayCurve;
    a.releaseCurve = in.releaseCurve;
    auto nt = rt_.cloneTrack(*old);
    (*audioClipWrite(*nt, clipIndex)).adsr = a.sanitized();
    rt_.session().syncSessionAudioSlot(*nt, clipIndex);
    rt_.republishWithTrack(trackId, nt);
    return true;
}

// clip deactivate (key 0): an inactive clip stays on the timeline but plays no
// audio / emits no MIDI. Works on both audio and instrument tracks.
bool ClipOps::setClipActive(int32_t trackId, int32_t clipIndex, bool active) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old) return false;
    auto nt = rt_.cloneTrack(*old);
    if (nt->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->midiClips.size())) return false;
        nt->midiClips.write()[static_cast<size_t>(clipIndex)].active = active;
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->clips.size())) return false;
        nt->clips.write()[static_cast<size_t>(clipIndex)].active = active;
    }
    rt_.republishWithTrack(trackId, nt);
    return true;
}

int32_t ClipOps::addAudioClipEx(int32_t trackId, const std::string& path, double startBeat, double sourceOffsetFrames,
    int64_t lengthFrames, float gain) {
    auto sample = decodeAudioFile(path, rt_.decodeOptions());
    if (!sample || sample->empty()) return -1;
    if (sample->source) sample->source->primeAround(static_cast<int64_t>(std::max(0.0, sourceOffsetFrames)), false);
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old) return -1;
    auto nt = rt_.cloneTrack(*old);
    AudioClip clip;
    clip.sample = sample;
    clip.startBeat = startBeat;
    clip.sourceOffsetFrames = sourceOffsetFrames;
    clip.lengthFrames = lengthFrames;
    clip.gain = gain;
    nt->clips.write().push_back(clip);
    const int32_t idx = static_cast<int32_t>(nt->clips.size()) - 1;
    rt_.republishWithTrack(trackId, nt);
    return idx;
}

int32_t ClipOps::addAudioClip(int32_t trackId, const std::string& path, double startBeat) {
    auto sample = decodeAudioFile(path, rt_.decodeOptions());
    if (sample && !sample->empty() && sample->source) sample->source->primeAround(0, false);
    return addAudioClipBuffer(trackId, std::move(sample), startBeat);
}

int32_t ClipOps::addAudioClipBuffer(int32_t trackId, std::shared_ptr<SampleBuffer> sample, double startBeat) {
    if (!sample || sample->empty()) return -1;
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old) return -1;

    auto nt = rt_.cloneTrack(*old);
    AudioClip clip;
    clip.sample = sample;
    clip.startBeat = startBeat;
    nt->clips.write().push_back(clip);
    const int32_t clipIndex = static_cast<int32_t>(nt->clips.size()) - 1;
    rt_.republishWithTrack(trackId, nt);
    return clipIndex;
}

static nota::media::PeakChannel toMediaChannel(engine::ClipPeakChannel channel) noexcept {
    switch (channel) {
    case engine::ClipPeakChannel::Left: return nota::media::PeakChannel::Left;
    case engine::ClipPeakChannel::Right: return nota::media::PeakChannel::Right;
    default: return nota::media::PeakChannel::Mix;
    }
}

static void readClipLevels(const SampleBuffer& sample, int64_t first, int64_t last, bool useOverview, float& min,
    float& max, float* rms, engine::ClipPeakChannel channel = engine::ClipPeakChannel::Mix) {
    const nota::media::PeakChannel ch = toMediaChannel(channel);
    if (useOverview) {
        sample.displayLevels(first, last, min, max, rms, ch);
    } else {
        sample.peakRange(first, last, min, max, ch);
        if (rms) *rms = sample.rmsRange(first, last, ch);
    }
}

// marker map (time-stretch preserves the amplitude envelope). Shared by the played
// window (getClipPeaks) and the full-material view (getClipWarpFullPeaks).
static int32_t warpPeaksRange(const AudioClip& clip, float* out, float* outRms, int32_t maxPoints, double beat0,
    double beat1, bool useOverview, int32_t cap = 2048, const AudioClip::RetainedTiming* timing = nullptr,
    engine::ClipPeakChannel channel = engine::ClipPeakChannel::Mix) {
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
    auto timingBeat = [&](double value) {
        if (!timing) return value;
        const double seconds = timing->startSeconds + value * (timing->endSeconds - timing->startSeconds);
        const double local = timing->map ? timing->map->beatAt(seconds) - timing->originalStartBeat
                                         : (seconds - timing->startSeconds) * timing->flatBpm / 60.0;
        return clip.reversed ? clip.warpPlayEndEff() - local : clip.warpPlayStart + local;
    };
    for (int32_t b = 0; b < buckets; ++b) {
        int64_t s0 = static_cast<int64_t>(srcAtBeat(timingBeat(beat0 + span * b / buckets)));
        int64_t s1 = static_cast<int64_t>(srcAtBeat(timingBeat(beat0 + span * (b + 1) / buckets)));
        if (s1 < s0) std::swap(s0, s1);
        float mn, mx;
        readClipLevels(sb, s0, s1 + 1, useOverview, mn, mx, outRms ? outRms + b : nullptr, channel);
        out[b * 2] = mn;
        out[b * 2 + 1] = mx;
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

int32_t ClipOps::getClipPeaks(int32_t trackId, int32_t clipIndex, float* outMinMax, int32_t maxPoints, float* outRms,
    bool useOverview, engine::ClipPeakChannel channel) const {
    if (!outMinMax || maxPoints <= 0) return 0;
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || !audioClipRef(*t, clipIndex)) return 0;
    return clipPeaks(*audioClipRef(*t, clipIndex), outMinMax, maxPoints, outRms, useOverview, channel);
}

int32_t ClipOps::clipPeaks(const AudioClip& clip, float* outMinMax, int32_t maxPoints, float* outRms, bool useOverview,
    engine::ClipPeakChannel channel) const {
    if (!outMinMax || maxPoints <= 0 || !clip.sample) return 0;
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
            return warpPeaksRange(
                clip, outMinMax, outRms, maxPoints, 0.0, 1.0, useOverview, 2048, clip.retainedTiming.get(), channel);
        const int32_t n = warpPeaksRange(clip, outMinMax, outRms, maxPoints, clip.warpPlayStart, clip.warpPlayEndEff(),
            useOverview, 2048, nullptr, channel);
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
        readClipLevels(sb, begin, begin + per, useOverview, mn, mx, outRms ? outRms + b : nullptr, channel);
        outMinMax[b * 2] = mn;
        outMinMax[b * 2 + 1] = mx;
    }
    if (clip.reversed) reversePeaks(outMinMax, outRms, buckets);
    return buckets;
}

// Peaks over the WHOLE sample (frames 0..sample->frames), regardless of the clip's
// trimmed region — the clip editor draws the full file so the Start/End brackets can
// reveal audio that was trimmed off. Unwarped only (warped uses getClipPeaks). Always in
// FILE order: the editor draws this view together with source-frame brackets, so it
// mirrors the two as one when the clip is reversed rather than flipping peaks here.
int32_t ClipOps::getClipSourcePeaks(int32_t trackId, int32_t clipIndex, float* outMinMax, int32_t maxPoints,
    float* outRms, bool useOverview, engine::ClipPeakChannel channel) const {
    if (!outMinMax || maxPoints <= 0) return 0;
    auto t = rt_.findTrackAuthoring(trackId);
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
        readClipLevels(sb, b * per, (b + 1) * per, useOverview, mn, mx, outRms ? outRms + b : nullptr, channel);
        outMinMax[b * 2] = mn;
        outMinMax[b * 2 + 1] = mx;
    }
    return buckets;
}

// Peaks over the FULL warped material [0..warpBeats], ignoring the trim window — the
// clip editor draws the whole warp so the Start/End brackets can reveal trimmed beats.
// In marker (file) order — the editor mirrors this view and its markers together when the
// clip is reversed, so flipping the peaks alone here would desync them.
int32_t ClipOps::getClipWarpFullPeaks(int32_t trackId, int32_t clipIndex, float* outMinMax, int32_t maxPoints,
    float* outRms, bool useOverview, engine::ClipPeakChannel channel) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || !audioClipRef(*t, clipIndex)) return 0;
    const AudioClip& clip = (*audioClipRef(*t, clipIndex));
    if (!(clip.warpEnabled && clip.warpBeats > 0.0)) return 0;
    return warpPeaksRange(clip, outMinMax, outRms, maxPoints, 0.0, clip.warpBeats, useOverview, 2048, nullptr, channel);
}

// The clip editor's zoomed-in detail: peaks over just the visible slice, so zooming
// re-resolves the waveform instead of magnifying the whole-clip overview into blocks.
constexpr int32_t kRangePeaksCap = 8192;

int32_t ClipOps::getClipWarpPeaksRange(int32_t trackId, int32_t clipIndex, double beat0, double beat1, float* outMinMax,
    int32_t maxPoints, float* outRms, bool useOverview, engine::ClipPeakChannel channel) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || !audioClipRef(*t, clipIndex)) return 0;
    const AudioClip& clip = (*audioClipRef(*t, clipIndex));
    if (!(clip.warpEnabled && clip.warpBeats > 0.0)) return 0;
    beat0 = std::clamp(beat0, 0.0, clip.warpBeats);
    beat1 = std::clamp(beat1, 0.0, clip.warpBeats);
    return warpPeaksRange(
        clip, outMinMax, outRms, maxPoints, beat0, beat1, useOverview, kRangePeaksCap, nullptr, channel);
}

int32_t ClipOps::getRetainedWarpPeaks(int32_t trackId, int32_t clipIndex, double from, double to, float* outMinMax,
    int32_t maxPoints, float* outRms) const {
    const auto track = rt_.findTrackAuthoring(trackId);
    const auto* clip = track && clipIndex >= 0 ? audioClipRef(*track, clipIndex) : nullptr;
    if (!clip || !clip->warpEnabled || !clip->retainedTiming || !std::isfinite(from) || !std::isfinite(to)) return 0;
    return warpPeaksRange(*clip, outMinMax, outRms, maxPoints, std::clamp(from, 0.0, 1.0), std::clamp(to, 0.0, 1.0),
        false, kRangePeaksCap, clip->retainedTiming.get());
}

int32_t ClipOps::getClipSourcePeaksRange(int32_t trackId, int32_t clipIndex, double frame0, double frame1,
    float* outMinMax, int32_t maxPoints, float* outRms, bool useOverview, engine::ClipPeakChannel channel) const {
    if (!outMinMax || maxPoints <= 0) return 0;
    auto t = rt_.findTrackAuthoring(trackId);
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
        readClipLevels(sb, f0, f1, useOverview, mn, mx, outRms ? outRms + b : nullptr, channel);
        outMinMax[b * 2] = mn;
        outMinMax[b * 2 + 1] = mx;
    }
    return buckets;
}

// --- clip / track names + track colour (UI metadata) ------------------------
namespace {
int32_t copyStr(const std::string& s, char* out, int32_t cap) {
    if (out && cap > 0) {
        const int32_t n = std::min<int32_t>(static_cast<int32_t>(s.size()), cap - 1);
        std::memcpy(out, s.data(), static_cast<size_t>(n));
        out[n] = '\0';
    }
    return static_cast<int32_t>(s.size());
}
} // namespace

uint64_t ClipOps::clipSourceId(int32_t trackId, int32_t clipIndex) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || clipIndex < 0) return 0;
    const auto index = static_cast<size_t>(clipIndex);
    if (t->type() == TrackType::Instrument) return index < t->midiClips.size() ? t->midiClips[index].sourceId : 0;
    if (t->type() == TrackType::Audio) return index < t->clips.size() ? t->clips[index].sourceId : 0;
    return 0;
}

bool ClipOps::arrangementClipLoop(
    int32_t trackId, int32_t clipIndex, double& begin, double& end, double& offset) const {
    const auto track = rt_.findTrackAuthoring(trackId);
    if (!track || clipIndex < 0) return false;
    const auto index = static_cast<size_t>(clipIndex);
    const bool midi = track->type() == TrackType::Instrument;
    if (index >= (midi ? track->midiClips.size() : track->clips.size())) return false;
    const auto& midiRegion = midi ? track->midiClips[index].loopRegion : std::optional<ClipLoopRegion>{};
    const auto* loop = midi ? (midiRegion ? &*midiRegion : nullptr) : track->clips[index].audioLoopRegion();
    if (!loop) return false;
    begin = loop->sourceBegin;
    end = loop->sourceEnd;
    offset = loop->offset;
    return true;
}

bool ClipOps::setArrangementClipLoop(
    int32_t trackId, int32_t clipIndex, double begin, double end, double offset, double duration, bool checkpoint) {
    if (begin < 0.0 || !std::isfinite(begin) || !std::isfinite(end) || end <= begin || !std::isfinite(offset) ||
        !std::isfinite(duration) || duration <= 0.0)
        return false;
    const auto old = rt_.findTrackAuthoring(trackId);
    if (!old || clipIndex < 0) return false;
    const auto index = static_cast<size_t>(clipIndex);
    const bool midi = old->type() == TrackType::Instrument;
    if (index >= (midi ? old->midiClips.size() : old->clips.size())) return false;
    const double spb = rt_.transport_.samplesPerBeat();
    const double sr = rt_.transport_.sampleRate();
    const auto* map = rt_.tempoMap();
    const double start = midi ? old->midiClips[index].startBeat : old->clips[index].startBeat;
    const double previous =
        midi ? old->midiClips[index].lengthBeats : clip_helpers::audioDisplayLenBeats(old->clips[index], spb, sr, map);
    const double newEnd = start + duration;
    if (!std::isfinite(newEnd)) return false;
    if (checkpoint && duration > previous) {
        const size_t count = midi ? old->midiClips.size() : old->clips.size();
        for (size_t i = 0; i < count; ++i) {
            const double other = midi ? old->midiClips[i].startBeat : old->clips[i].startBeat;
            if (i != index && other >= start + previous && other < newEnd) return false;
        }
    }
    const auto& midiRegion = midi ? old->midiClips[index].loopRegion : std::optional<ClipLoopRegion>{};
    const auto* region = midi ? (midiRegion ? &*midiRegion : nullptr) : old->clips[index].audioLoopRegion();
    if (region && region->sourceBegin == begin && region->sourceEnd == end && region->offset == offset &&
        previous == duration)
        return true;
    auto next = rt_.cloneTrack(*old);
    if (midi) {
        auto& edited = next->midiClips.write()[index];
        edited.loopRegion = ClipLoopRegion{begin, end, offset};
        edited.lengthBeats = duration;
    } else {
        auto& edited = next->clips.write()[index];
        auto& loop = edited.editLoop();
        loop.region = ClipLoopRegion{begin, end, offset};
        loop.duration = duration;
    }
    if (checkpoint) rt_.pushUndo();
    rt_.republishWithTrackRaw(trackId, next);
    return true;
}

// Turns an arrangement clip's loop off: a MIDI clip keeps its length and plays its notes once
// from its start; an audio clip drops its loop metadata and returns to its underlying source
// region. A clip without a loop is left as it is.
bool ClipOps::clearArrangementClipLoop(int32_t trackId, int32_t clipIndex, bool checkpoint) {
    const auto old = rt_.findTrackAuthoring(trackId);
    if (!old || clipIndex < 0) return false;
    const auto index = static_cast<size_t>(clipIndex);
    if (old->type() == TrackType::Instrument) {
        if (index >= old->midiClips.size()) return false;
        if (!old->midiClips[index].loopRegion) return true;
        auto next = rt_.cloneTrack(*old);
        next->midiClips.write()[index].loopRegion.reset();
        if (checkpoint) rt_.pushUndo();
        rt_.republishWithTrackRaw(trackId, next);
        return true;
    }
    if (old->type() == TrackType::Audio) {
        if (index >= old->clips.size()) return false;
        if (!old->clips[index].loop) return true;
        auto next = rt_.cloneTrack(*old);
        next->clips.write()[index].loop.reset();
        if (checkpoint) rt_.pushUndo();
        rt_.republishWithTrackRaw(trackId, next);
        return true;
    }
    return false;
}

int32_t ClipOps::makeLoopOccurrenceUnique(int32_t trackId, int32_t clipIndex, double beat) {
    const auto old = rt_.findTrackAuthoring(trackId);
    if (!old || clipIndex < 0) return -1;
    const bool midi = old->type() == TrackType::Instrument;
    const auto index = static_cast<size_t>(clipIndex);
    if (index >= (midi ? old->midiClips.size() : old->clips.size())) return -1;
    const auto next = rt_.cloneTrack(*old);
    const auto split = [&](auto& clips, auto regionOf, auto durationOf, auto slice, auto setOffset) -> int32_t {
        const auto original = clips[index];
        const auto* region = regionOf(original);
        if (!region) return -1;
        const double duration = durationOf(original);
        const auto occurrence = region->occurrence(duration, beat - original.startBeat);
        if (!occurrence) return -1;
        const bool before = occurrence->instanceBegin > 0.0;
        const bool after = occurrence->instanceEnd < duration;
        if (!before && !after && original.sourceId == 0) return -1;

        uint64_t source = original.sourceId;
        if (before && after && source == 0) {
            std::set<uint64_t> used;
            for (const auto& track : rt_.authoring_->tracks) {
                for (const auto& clip : track->midiClips) used.insert(clip.sourceId);
                for (const auto& clip : track->clips) used.insert(clip.sourceId);
            }
            source = 1;
            while (used.contains(source)) ++source;
        }
        auto piece = [&](double begin, double end, uint64_t sourceId) {
            auto result = slice(original, original.startBeat + begin, original.startBeat + end);
            result.sourceId = sourceId;
            return result;
        };
        auto unique = piece(occurrence->instanceBegin, occurrence->instanceEnd, 0);
        setOffset(unique, occurrence->sourceBegin - region->sourceBegin);
        auto at = clips.begin() + clipIndex;
        if (before) {
            *at = piece(0.0, occurrence->instanceBegin, source);
            at = clips.insert(at + 1, std::move(unique));
        } else {
            *at = std::move(unique);
        }
        if (after) {
            auto rest = piece(occurrence->instanceEnd, duration, source);
            setOffset(rest, 0.0);
            clips.insert(at + 1, std::move(rest));
        }
        return clipIndex + (before ? 1 : 0);
    };
    const int32_t result =
        midi ? split(
                   next->midiClips.write(),
                   [](const MidiClip& c) -> const ClipLoopRegion* { return c.loopRegion ? &*c.loopRegion : nullptr; },
                   [](const MidiClip& c) { return c.lengthBeats; }, clip_helpers::midiSlice,
                   [](MidiClip& c, double offset) { c.loopRegion->offset = offset; })
             : split(
                   next->clips.write(), [](const AudioClip& c) { return c.audioLoopRegion(); },
                   [](const AudioClip& c) { return c.loop->duration; },
                   [&](const AudioClip& c, double begin, double end) {
                       return clip_helpers::audioSlice(
                           c, begin, end, rt_.transport_.samplesPerBeat(), rt_.transport_.sampleRate(), rt_.tempoMap());
                   },
                   [](AudioClip& c, double offset) { c.editLoop().region.offset = offset; });
    if (result < 0) return -1;
    rt_.pushUndo();
    rt_.republishWithTrackRaw(trackId, next);
    return result;
}

bool ClipOps::audioLoopTiming(
    int32_t trackId, int32_t clipIndex, double& offset, double& duration, int32_t& fades) const {
    const auto track = rt_.findTrackAuthoring(trackId);
    if (!track || clipIndex < 0 || static_cast<size_t>(clipIndex) >= track->clips.size()) return false;
    const auto& loop = track->clips[static_cast<size_t>(clipIndex)].loop;
    if (!loop || !loop->timing) return false;
    const auto& timing = loop->timing;
    offset = timing->offset;
    duration = timing->duration;
    fades = timing->fades;
    return true;
}

bool ClipOps::restoreAudioLoopTiming(
    int32_t trackId, int32_t clipIndex, double offset, double duration, int32_t fades) {
    const auto old = rt_.findTrackAuthoring(trackId);
    if (!old || clipIndex < 0 || static_cast<size_t>(clipIndex) >= old->clips.size() || !std::isfinite(offset) ||
        !std::isfinite(duration) || duration <= 0.0)
        return false;
    const auto index = static_cast<size_t>(clipIndex);
    if (!old->clips[index].loop) return false;
    auto next = rt_.cloneTrack(*old);
    next->clips.write()[index].editLoop().timing = AudioClip::LoopTiming{offset, duration, fades & 3};
    rt_.republishWithTrackRaw(trackId, next);
    return true;
}

bool ClipOps::restoreClipSourceId(int32_t trackId, int32_t clipIndex, uint64_t sourceId, bool checkpoint) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || clipIndex < 0) return false;
    const auto index = static_cast<size_t>(clipIndex);
    if (old->type() != TrackType::Audio && old->type() != TrackType::Instrument) return false;
    const bool midi = old->type() == TrackType::Instrument;
    if (index >= (midi ? old->midiClips.size() : old->clips.size())) return false;
    if ((midi ? old->midiClips[index].sourceId : old->clips[index].sourceId) == sourceId) return true;
    auto next = rt_.cloneTrack(*old);
    if (midi) next->midiClips.write()[index].sourceId = sourceId;
    else
        next->clips.write()[index].sourceId = sourceId;
    if (checkpoint) rt_.pushUndo();
    rt_.republishWithTrackRaw(trackId, next);
    return true;
}

bool ClipOps::setClipName(int32_t trackId, int32_t clipIndex, const std::string& name) {
    // A Session slot (SessionClip index, MIDI or audio): its name is the slot's.
    if (const int32_t scene = sessionSceneOfClip(clipIndex); scene >= 0)
        return rt_.session().setSessionClipName(trackId, scene, name);
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old) return false;
    auto nt = rt_.cloneTrack(*old);
    if (nt->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->midiClips.size())) return false;
        nt->midiClips.write()[static_cast<size_t>(clipIndex)].name = name;
    } else {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(nt->clips.size())) return false;
        nt->clips.write()[static_cast<size_t>(clipIndex)].name = name;
    }
    rt_.republishWithTrack(trackId, nt);
    return true;
}
int32_t ClipOps::clipName(int32_t trackId, int32_t clipIndex, char* out, int32_t cap) const {
    if (const int32_t scene = sessionSceneOfClip(clipIndex); scene >= 0) {
        std::string n;
        return rt_.session().sessionClipName(trackId, scene, n) ? copyStr(n, out, cap)
                                                                : copyStr(std::string(), out, cap);
    }
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t) return 0;
    if (t->type() == TrackType::Instrument) {
        if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->midiClips.size())) return 0;
        return copyStr(t->midiClips[static_cast<size_t>(clipIndex)].name, out, cap);
    }
    if (clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->clips.size())) return 0;
    return copyStr(t->clips[static_cast<size_t>(clipIndex)].name, out, cap);
}
bool ClipOps::setTrackName(int32_t trackId, const std::string& name) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old) return false;
    auto nt = rt_.cloneTrack(*old);
    nt->name = name;
    rt_.republishWithTrack(trackId, nt);
    return true;
}
int32_t ClipOps::trackName(int32_t trackId, char* out, int32_t cap) const {
    auto t = rt_.findTrackAuthoring(trackId);
    return t ? copyStr(t->name, out, cap) : 0;
}
bool ClipOps::setTrackColorIndex(int32_t trackId, int32_t colorIndex) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old) return false;
    auto nt = rt_.cloneTrack(*old);
    nt->colorIndex = colorIndex;
    rt_.republishWithTrack(trackId, nt);
    return true;
}
int32_t ClipOps::trackColorIndex(int32_t trackId) const {
    auto t = rt_.findTrackAuthoring(trackId);
    return t ? t->colorIndex : -1;
}
bool ClipOps::setTrackPianoFold(int32_t trackId, bool on) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old) return false;
    if (old->pianoFold == on) return true;
    auto nt = rt_.cloneTrack(*old);
    nt->pianoFold = on;
    rt_.republishWithTrackRaw(trackId, nt); // a view change, not an edit: no undo step
    return true;
}
int32_t ClipOps::trackPianoFold(int32_t trackId) const {
    auto t = rt_.findTrackAuthoring(trackId);
    return t ? (t->pianoFold ? 1 : 0) : -1;
}
bool ClipOps::setTrackEditLink(int32_t trackId, bool on) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Group) return false;
    if (old->editLink == on) return true; // no change, no undo step
    auto nt = rt_.cloneTrack(*old);
    nt->editLink = on;
    rt_.republishWithTrack(trackId, nt); // changes what edits do: an undo step (unlike pianoFold)
    return true;
}
int32_t ClipOps::trackEditLink(int32_t trackId) const {
    auto t = rt_.findTrackAuthoring(trackId);
    return t ? (t->editLink ? 1 : 0) : -1;
}

int32_t ClipOps::addMidiClip(int32_t trackId, double startBeat, double lengthBeats) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Instrument) return -1;
    auto nt = rt_.cloneTrack(*old);
    MidiClip c;
    c.startBeat = startBeat;
    c.lengthBeats = lengthBeats;
    nt->midiClips.write().push_back(c);
    const int32_t idx = static_cast<int32_t>(nt->midiClips.size()) - 1;
    rt_.republishWithTrack(trackId, nt);
    return idx;
}

bool ClipOps::setClipNotes(int32_t trackId, int32_t clipIndex, const NoteData* notes, int32_t count) {
    return replaceClipNotes(trackId, clipIndex, notes, count, true);
}

bool ClipOps::setClipNotesLive(int32_t trackId, int32_t clipIndex, const NoteData* notes, int32_t count) {
    // The UI seeds one undo checkpoint for the entire live gesture.
    return replaceClipNotes(trackId, clipIndex, notes, count, false);
}

bool ClipOps::replaceClipNotes(
    int32_t trackId, int32_t clipIndex, const NoteData* notes, int32_t count, bool checkpoint) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || clipIndex < 0 || clipIndex >= static_cast<int32_t>(old->midiClips.size())) return false;
    if (count < 0 || (count > 0 && !notes)) return false;
    const auto index = static_cast<size_t>(clipIndex);
    std::vector<Note> replacement;
    replacement.reserve(static_cast<size_t>(count));
    // Live pitch edits keep the clip's note order, including simultaneous unisons.
    const auto& previous = old->midiClips[index].notes;
    for (int32_t i = 0; i < count; ++i) {
        const auto slot = static_cast<size_t>(i);
        replacement.push_back(noteFromData(notes[i], slot < previous.size() ? &previous[slot] : nullptr));
    }

    const uint64_t sourceId = old->midiClips[index].sourceId;
    if (sourceId == 0) {
        auto next = rt_.cloneTrack(*old);
        next->midiClips.write()[index].notes.replace(std::move(replacement));
        if (checkpoint) rt_.pushUndo();
        rt_.republishWithTrackRaw(trackId, std::move(next));
        return true;
    }

    // Give every instance the same immutable note payload in one graph publication.
    const CowSlice<Note> shared(std::move(replacement));
    auto graph = std::make_shared<Graph>();
    inheritGraphLevel(*graph, *rt_.authoring_);
    graph->tracks.reserve(rt_.authoring_->tracks.size());
    const auto linked = [sourceId](const MidiClip& clip) { return clip.sourceId == sourceId; };
    for (const auto& track : rt_.authoring_->tracks) {
        if (!std::any_of(track->midiClips.begin(), track->midiClips.end(), linked)) {
            graph->tracks.push_back(track);
            continue;
        }
        auto next = rt_.cloneTrack(*track);
        for (auto& clip : next->midiClips.write())
            if (linked(clip)) clip.notes = shared;
        graph->tracks.push_back(std::move(next));
    }
    if (checkpoint) rt_.pushUndo();
    rt_.publishRaw(std::move(graph));
    return true;
}

int32_t ClipOps::getClipNotes(int32_t trackId, int32_t clipIndex, NoteData* out, int32_t maxNotes) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->midiClips.size())) return 0;
    const MidiClip& clip = t->midiClips[static_cast<size_t>(clipIndex)];
    const int32_t n = std::min<int32_t>(maxNotes, static_cast<int32_t>(clip.notes.size()));
    for (int32_t i = 0; i < n; ++i) noteToData(clip.notes[static_cast<size_t>(i)], out[i]);
    return n;
}

// ---- recorded MPE store ----------------------------------------------------------

int32_t ClipOps::storeNoteExpr(std::shared_ptr<const NoteExpr> e) {
    if (!e || e->empty()) return 0;
    std::lock_guard<std::mutex> lk(exprMx_);
    const int32_t id = nextExprId_++;
    exprStore_.emplace(id, std::move(e));
    return id;
}

int32_t ClipOps::createNoteExpr(const ExprPointData* points, int32_t count) {
    if (!points || count <= 0) return 0;
    auto e = std::make_shared<NoteExpr>();
    for (int32_t i = 0; i < count; ++i) {
        const auto& p = points[i];
        if (p.dim < 0 || p.dim == 3 || p.dim >= NoteExpr::storedDims || !std::isfinite(p.beat) ||
            !std::isfinite(p.value))
            continue;
        float v = p.value;
        if (p.dim == NoteExpr::routeDim) {
            if (v < 0 || v > 524287 || v != std::floor(v) || !dsp::NoteRoute{static_cast<int32_t>(v), 0}.valid())
                continue;
        } else if (p.dim != NoteExpr::settingsDim) {
            v = p.dim == ExprBend || p.dim > NoteExpr::routeDim ? std::clamp(v, -96.0f, 96.0f)
                                                                : std::clamp(v, 0.0f, 1.0f);
        }
        e->dim[p.dim].push_back({std::max(0.0f, p.beat), v});
    }
    for (auto& d : e->dim)
        std::stable_sort(d.begin(), d.end(), [](const ExprPoint& a, const ExprPoint& b) { return a.beat < b.beat; });
    return storeNoteExpr(std::move(e));
}

int32_t ClipOps::noteExprPoints(int32_t id, ExprPointData* out, int32_t maxPoints) const {
    std::shared_ptr<const NoteExpr> e;
    {
        std::lock_guard<std::mutex> lk(exprMx_);
        auto it = exprStore_.find(id);
        if (it == exprStore_.end()) return 0;
        e = it->second;
    }
    int32_t n = 0;
    for (int32_t d = 0; d < NoteExpr::storedDims; ++d)
        for (const auto& p : e->dim[d]) {
            if (out && n < maxPoints) out[n] = ExprPointData{d, p.beat, p.value};
            ++n;
        }
    return out ? std::min(n, maxPoints) : n;
}

Note ClipOps::noteFromData(const NoteData& d, const Note* previous) const {
    Note n;
    n.pitch = d.pitch;
    n.startBeat = d.startBeat;
    n.lengthBeats = d.lengthBeats;
    n.velocity = d.velocity;
    n.articulation = d.articulationId > 0 ? d.articulationId : 0;
    n.muted = d.muted;
    if (d.exprId > 0) {
        std::lock_guard<std::mutex> lk(exprMx_);
        auto it = exprStore_.find(d.exprId);
        if (it != exprStore_.end()) {
            n.exprId = d.exprId;
            n.expr = it->second;
            if (previous && previous->pitch == n.pitch && previous->startBeat == n.startBeat)
                n.playbackId = previous->playbackId;
            if (!n.playbackId && !n.expr->dim[NoteExpr::routeDim].empty()) {
                n.playbackId = nextPlaybackId_++;
                if (!nextPlaybackId_) ++nextPlaybackId_;
            }
        }
    }
    return n;
}

void ClipOps::noteToData(const Note& n, NoteData& d) {
    d.pitch = n.pitch;
    d.startBeat = n.startBeat;
    d.lengthBeats = n.lengthBeats;
    d.velocity = n.velocity;
    d.exprId = n.expr ? n.exprId : 0;
    d.articulationId = n.articulation;
    d.muted = n.muted;
}

// --- articulation maps (specs/085) ---------------------------------------------------------

namespace {
constexpr int32_t kMaxArticulationJson = 16 * 1024 * 1024; // the map file's own limit
}

bool ClipOps::setTrackArticulationMap(int32_t trackId, int32_t defaultId, const ArticulationEntryData* entries,
    int32_t entryCount, const ArticulationActionData* actions, int32_t actionCount, const char* json, int32_t jsonLen) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Instrument) return false;
    if (jsonLen < 0 || jsonLen > kMaxArticulationJson || (jsonLen > 0 && !json)) return false;
    // Sizes checked before anything is allocated for them; the rest is ArticulationTable::build's.
    if (entryCount < 0 || actionCount < 0 || entryCount > kArticulationMaxEntries ||
        actionCount > kArticulationMaxActions)
        return false;
    if ((entryCount > 0 && !entries) || (actionCount > 0 && !actions)) return false;
    std::vector<ArticulationEntry> e(static_cast<size_t>(entryCount));
    for (int32_t i = 0; i < entryCount; ++i) {
        const ArticulationEntryData& s = entries[i];
        e[static_cast<size_t>(i)] = {
            s.id, static_cast<ArticulationTrigger>(s.triggerMode), s.offsetMs, s.leadMs, s.actionStart, s.actionCount};
    }
    std::vector<ArticulationAction> a(static_cast<size_t>(actionCount));
    for (int32_t i = 0; i < actionCount; ++i) {
        const ArticulationActionData& s = actions[i];
        a[static_cast<size_t>(i)] = {static_cast<ArticulationActionKind>(s.kind), s.channel, s.data1, s.data2};
    }
    auto table = ArticulationTable::build(defaultId, e.data(), entryCount, a.data(), actionCount);
    if (!table) return false;
    auto nt = rt_.cloneTrack(*old);
    nt->articulationTable = std::move(table);
    nt->articulationMapJson = std::make_shared<const std::string>(json ? json : "", static_cast<size_t>(jsonLen));
    rt_.republishWithTrack(trackId, nt); // the clips' timelines are rebuilt as it publishes
    return true;
}

bool ClipOps::clearTrackArticulationMap(int32_t trackId) {
    auto old = rt_.findTrackAuthoring(trackId);
    if (!old || old->type() != TrackType::Instrument) return false;
    if (!old->articulationTable && !old->articulationMapJson) return true; // nothing to undo
    auto nt = rt_.cloneTrack(*old);
    nt->articulationTable = nullptr;
    nt->articulationMapJson = nullptr;
    rt_.republishWithTrack(trackId, nt);
    return true;
}

int32_t ClipOps::trackArticulationMapJson(int32_t trackId, char* out, int32_t maxLen) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || !t->articulationMapJson) return 0;
    const std::string& s = *t->articulationMapJson;
    const auto n = static_cast<int32_t>(s.size());
    if (out && maxLen >= n) std::memcpy(out, s.data(), s.size());
    return n;
}

std::shared_ptr<const ArticulationTable> ClipOps::trackArticulationTable(int32_t trackId) const {
    auto t = rt_.findTrackAuthoring(trackId);
    return t ? t->articulationTable : nullptr;
}

int32_t ClipOps::clipNoteCount(int32_t trackId, int32_t clipIndex) const {
    auto t = rt_.findTrackAuthoring(trackId);
    if (!t || clipIndex < 0 || clipIndex >= static_cast<int32_t>(t->midiClips.size())) return 0;
    return static_cast<int32_t>(t->midiClips[static_cast<size_t>(clipIndex)].notes.size());
}

} // namespace nota::detail
