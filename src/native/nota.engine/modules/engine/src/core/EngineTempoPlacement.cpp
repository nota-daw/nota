// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Where audio sits after a change of the flat BPM (specs/147). A clip with Warp off plays at its
// own rate, so it keeps its place in seconds and its beat moves instead. A Tempo lane edit does
// the same through its map (deriveTempoMap).

#include "core/EngineRuntime.h"

#include <algorithm>
#include <memory>
#include <utility>

namespace nota::detail {

namespace {

bool keepsTime(const AudioClip& c) {
    return !c.warpEnabled && !c.retainedTiming;
}

// A frozen print is read by beat. One that holds only unwarped clips is read by seconds from now
// on, at the tempo it played at until this change.
bool printKeepsTime(const Track& t) {
    return t.type() == TrackType::Audio && t.frozen() && t.frozenBuf &&
           (!t.frozenTiming || t.frozenTiming->playbackBpm == 0.0) && !t.clips.empty() &&
           std::none_of(t.clips.begin(), t.clips.end(), [](const AudioClip& c) { return c.warpEnabled; });
}

} // namespace

// Everything a clip counts in beats follows its sound.
bool EngineRuntime::scaleClipBeats(AudioClip& c, double ratio) {
    if (!keepsTime(c)) return false;
    c.startBeat *= ratio;
    for (auto* lane : {&c.volumeEnvelope, &c.panEnvelope})
        for (auto& p : lane->points) p.beat *= ratio;
    c.adsr.attack *= ratio;
    c.adsr.decay *= ratio;
    c.adsr.release *= ratio;
    if (c.loop) {
        auto& loop = c.editLoop();
        for (double* beats : {&loop.region.sourceBegin, &loop.region.sourceEnd, &loop.region.offset, &loop.duration})
            *beats *= ratio;
        if (loop.timing) {
            loop.timing->offset *= ratio;
            loop.timing->duration *= ratio;
        }
    }
    return true;
}

void EngineRuntime::placeAudioForBpm(Graph& g, double bpm) const {
    const double ratio = bpm / g.flatBpm;
    // While a hand leads over the Tempo lane, clips wait on their beats for the lane (specs/146).
    // Audio with a retained time plays by seconds even then, so its beat always follows.
    const bool moves = !g.tempoHeld && ratio != 1.0;
    for (auto& track : g.tracks) {
        const bool print = moves && printKeepsTime(*track);
        const bool clips = std::any_of(track->clips.begin(), track->clips.end(),
            [&](const AudioClip& c) { return c.retainedTiming || (moves && keepsTime(c)); });
        if (!print && !clips && (!moves || track->takes.empty())) continue;
        auto t = cloneTrack(*track);
        if (print) {
            auto timing = t->frozenTiming ? *t->frozenTiming : Track::FrozenTiming{};
            if (timing.sampleRate <= 0.0) timing.sampleRate = transport_.sampleRate();
            timing.playbackMap = nullptr;
            timing.playbackBpm = g.flatBpm;
            t->frozenTiming = std::make_shared<const Track::FrozenTiming>(std::move(timing));
        }
        if (clips)
            for (auto& c : t->clips.write()) {
                if (c.retainedTiming) c.retainedStartBeat = c.startBeat = c.retainedTiming->startSeconds * bpm / 60.0;
                else if (moves)
                    scaleClipBeats(c, ratio);
            }
        // Takes are natural-rate recordings too, whatever their sections are set to.
        if (moves && !t->takes.empty())
            for (auto& take : t->takes.write()) {
                take.originBeat *= ratio;
                take.tempoMap = nullptr;
                if (!take.sample) continue;
                const double rate = take.sample->sourceSampleRate;
                take.beatsPerFrame = bpm / 60.0 / (rate > 0.0 ? rate : transport_.sampleRate());
            }
        track = std::move(t);
        g.routingPlan.reset();
    }
}

std::shared_ptr<Track> EngineRuntime::trackAtBpm(const std::shared_ptr<Track>& t, double from, double to) const {
    if (!t || from <= 0.0 || to <= 0.0 || from == to) return t;
    Graph g;
    g.flatBpm = from;
    g.tracks.push_back(t);
    placeAudioForBpm(g, to);
    return g.tracks.front();
}

} // namespace nota::detail
