// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// EngineRuntime — clips an ARA plug-in plays (specs/155): their gain, fades and envelopes, which
// the plug-in knows nothing about, for it to be scaled by. Audio thread.

#include "ara/AraClipGeometry.h"
#include "ara/AraOps.h"
#include "core/EngineRuntime.h"
#include "core/TempoMap.h"
#include "core/Transport.h"
#include "model/Track.h"
#include "nota/dsp/AraContracts.h"
#include "nota/dsp/Device.h"
#include "render/RenderHelpers.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <optional>

namespace nota::detail {

dsp::IAraPlayer* EngineRuntime::araPlayerFor(const Track& t) const noexcept {
    if (!ara_.used()) return nullptr;
    auto* d = araPlayingDevice(t);
    return d != nullptr ? d->araPlayer() : nullptr;
}

bool EngineRuntime::araPlays(const AudioClip& clip, const dsp::IAraPlayer& player) noexcept {
    return clip.ara && clip.ara->owner == player.playerId() &&
           clip.ara->state.load(std::memory_order_acquire) == dsp::AraClipState::Playing && araCanPlay(clip);
}

void EngineRuntime::mixAraClipGain(const AudioClip& clip, float* gain, int32_t frames, double blockStart, double spb,
    const Transport& clock) noexcept {
    if (!clip.active || !clip.sample || spb <= 0.0) return;
    const double sr = clock.sampleRate();
    const bool mapped = clock.hasTempoMap();
    const auto* kept = clip.retainedTiming.get();
    const auto atBeat = [&](double beat) { return mapped ? clock.samplesAtBeat(beat) : beat * spb; };
    const auto localBeat = [&](double sample) {
        if (kept && !clip.loop)
            return kept->map ? kept->map->beatAt(sample / sr) - kept->originalStartBeat
                             : (sample / sr - kept->startSeconds) * kept->flatBpm / 60.0;
        return (mapped ? clock.beatAtSamples(sample) : sample / spb) - clip.startBeat;
    };

    const double start = kept && !clip.loop ? kept->startSeconds * sr : atBeat(clip.startBeat);
    double end = 0.0;
    if (clip.loop) end = atBeat(clip.startBeat + clip.loop->duration);
    else if (clip.warpEnabled)
        end = kept ? kept->endSeconds * sr : atBeat(clip.startBeat + clip.warpPlayLen());
    else
        end = start +
              static_cast<double>(clip.effectiveLength()) * sr / (clip.sample->sourceSampleRate * clip.pitchRatio());
    if (end <= blockStart || start >= blockStart + frames || end <= start) return;

    const auto* timing = clip.loop && clip.loop->timing ? &*clip.loop->timing : nullptr;
    const double length = timing ? timing->duration : clip.loop ? clip.loop->duration : localBeat(end);
    const double fadeStart = timing ? atBeat(clip.loopAnchor()) : start;
    const double fadeEnd = timing ? atBeat(clip.loopAnchor() + timing->duration) : end;
    const bool edges = clip.loop || !clip.warpEnabled; // a warped clip has none, as in mixAudioClip
    const bool head = timing ? (timing->fades & 1) != 0 : clip.fadeHead;
    const bool tail = timing ? (timing->fades & 2) != 0 : clip.fadeTail;
    const bool shaped = !clip.adsr.isIdentity();
    const bool hasVolume = !clip.volumeEnvelope.points.empty();
    const bool hasPan = !clip.panEnvelope.points.empty();
    std::optional<ClipLoopSpan> round;
    for (int32_t i = 0; i < frames; ++i) {
        const double p = blockStart + i;
        if (p < start || p >= end) continue;
        float g = clip.gain;
        if (edges) g *= static_cast<float>(audioClipEdgeGain(p - fadeStart, fadeEnd - fadeStart, sr, head, tail));
        float pan = 0.0f;
        if (shaped || hasVolume || hasPan) {
            const double local = std::max(0.0, localBeat(p));
            double phase = local;
            if (clip.loop && (hasVolume || hasPan)) {
                if (!round || local >= round->instanceEnd)
                    round = clip.loop->region.occurrence(clip.loop->duration, local);
                if (round) phase = round->sourceBegin + local - round->instanceBegin;
            }
            if (shaped) g *= clip.adsr.gainAt(local + (timing ? timing->offset : 0.0), length);
            if (hasVolume) g *= std::clamp(clip.volumeEnvelope.valueAt(phase), 0.0f, 1.0f);
            if (hasPan) pan = std::clamp(clip.panEnvelope.valueAt(phase), -1.0f, 1.0f);
        }
        gain[i * 2] += g * (1.0f - std::max(0.0f, pan));
        gain[i * 2 + 1] += g * (1.0f + std::min(0.0f, pan));
    }
}

} // namespace nota::detail
