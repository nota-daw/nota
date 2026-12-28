// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Transport / musical clock (AR-9). The single source of time. Owned and
// mutated by the audio thread; UI-visible state is mirrored into atomics that
// the UI polls.

#pragma once

#include <atomic>
#include <cstdint>

#include "core/TempoMap.h"
#include "core/EnginePrelude.h"

namespace nota::detail {

class MeterMap;

class Transport {
  public:
    void setSampleRate(double sr) {
        sampleRate_ = sr;
        fixedSpb_ = sampleRate_ * 60.0 / bpm_;
        ++presentationEpoch_;
    }
    double sampleRate() const { return sampleRate_; }

    // --- control (applied on the audio thread) ---
    void play() {
        if (!playing_) {
            ++presentationEpoch_;
            updatePastLoopEnd(); // Play from past the loop plays on (#981)
        }
        playing_ = true;
        publish();
    }
    // Stop returns the playhead to the start anchor (the last seeked / insert-marker
    // position), so the next Play begins where the user launched from — not where it
    // happened to halt. Classic transport behaviour.
    void stop() {
        ++presentationEpoch_;
        playing_ = false;
        playheadSamples_ = startAnchorSamples_;
        publish();
    }
    void setBpm(double bpm) {
        if (tempoHeld_) { // specs/146: the hand changes the speed, not the place
            if (bpm > 0 && bpm != bpm_) handOverTempo(nullptr, true, bpm);
            return;
        }
        if (bpm > 0 && bpm != bpm_) {
            bpm_ = bpm;
            fixedSpb_ = sampleRate_ * 60.0 / bpm_;
            ++presentationEpoch_;
        }
        publish();
    }
    // The flat tempo the attached graph is laid out for (specs/147). Right after attachTempoMap,
    // when no Tempo lane leads or is held. True when it changed.
    bool followFlatBpm(double bpm) {
        if (bpm == bpm_ || tempoHeld_ || map_) return false;
        setBpm(bpm);
        return true;
    }
    double bpm() const { return map_ || lastMap_ ? mappedBpm() : bpm_; }
    const TempoMap* tempoMap() const { return map_; }
    // Called only inside the graph render scope, before draining commands. No
    // previous map is dereferenced: its graph may already have been retired.
    // `held`: a hand leads although the Tempo lane exists, at `heldBpm` (specs/146).
    bool attachTempoMap(const TempoMap* map, bool held = false, double heldBpm = 0.0) {
        const bool changed = lastMap_ != map;
        if (held != tempoHeld_) {
            handOverTempo(map, held, heldBpm);
            return changed;
        }
        map_ = map;
        lastMap_ = map;
        if (changed) ++presentationEpoch_;
        return changed;
    }
    void detachTempoMap() { map_ = nullptr; }
    bool attachMeterMap(const MeterMap* map) {
        const bool changed = lastMeterMap_ != map;
        meterMap_ = lastMeterMap_ = map;
        return changed;
    }
    void detachMeterMap() { meterMap_ = nullptr; }
    bool hasTempoMap() const { return map_ != nullptr; }
    double samplesAtBeat(double beat) const { return map_ ? mappedSamplesAtBeat(beat) : beat * fixedSpb_; }
    double beatAtSamples(double sample) const { return map_ ? mappedBeatAtSamples(sample) : sample / fixedSpb_; }
    void setTimeSignature(int num, int denom) {
        if (num > 0 && denom > 0) {
            tsNum_ = num;
            tsDenom_ = denom;
        }
    }
    void setMetronome(bool on) { metronome_ = on; }
    void setLoop(bool enabled, double startBeat, double endBeat);
    // Seeking sets the insert marker: the playhead moves here and this becomes the
    // start anchor that Stop rewinds to and the next Play launches from.
    void seekBeats(double beat) {
        ++presentationEpoch_;
        playheadSamples_ = samplesAtBeat(beat);
        startAnchorSamples_ = playheadSamples_;
        updatePastLoopEnd();
        publish();
    }

    // --- queries ---
    double samplesPerBeat() const { return map_ || lastMap_ ? sampleRate_ * 60.0 / bpm() : fixedSpb_; }
    double positionBeats() const { return !map_ && lastMap_ ? uiPositionBeats() : beatAtSamples(playheadSamples_); }
    double playheadSamples() const { return playheadSamples_; }
    bool isPlaying() const { return playing_; }
    bool metronomeEnabled() const { return metronome_; }
    int beatsPerBar() const { return tsNum_; }

    // Advance the clock by `frames` (no loop wrap — processBlock splits blocks at
    // loop boundaries and calls wrapToLoopStart() at the wrap, so looping is
    // sample-accurate and the playhead lands exactly on loopStart).
    void advanceBy(int32_t frames);
    // Reset the playhead to the loop start (called at a sample-accurate wrap).
    void wrapToLoopStart() {
        playheadSamples_ = samplesAtBeat(loopStartBeat_);
        uiLoopWraps_.store(uiLoopWraps_.load(std::memory_order_relaxed) + 1, std::memory_order_relaxed);
        std::atomic_thread_fence(std::memory_order_release); // counted before the playhead shows it
        publish();
    }

    bool isLooping() const { return loopEnabled_; }
    // The loop wraps the playhead only when it rolls into the loop end. Launched (or seeked,
    // or the loop moved) to at or past the loop end, it plays on past it (#981) — the loop
    // takes over again once a seek puts the playhead before its end.
    bool wrapsAtLoopEnd() const { return loopEnabled_ && !pastLoopEnd_; }
    // A tempo, tempo-map or sample-rate change keeps the sample position, so it can put a
    // playhead that played on past the loop back before its end: the loop takes it again.
    // Only ever cleared here, never set — a playhead that rolled into the end still wraps.
    // The render loop calls it at each segment start (inside the render scope, where the
    // tempo map may be read), so every kind of clock change is covered in one place.
    void rejoinLoop() {
        if (pastLoopEnd_ && playheadSamples_ < loopEndSamples() - 0.5) pastLoopEnd_ = false;
    }
    double loopStartSamples() const { return samplesAtBeat(loopStartBeat_); }
    double loopEndSamples() const { return samplesAtBeat(loopEndBeat_); }
    int timeSigDenom() const { return tsDenom_; }
    struct ClickPosition {
        double localPulse;
        int64_t firstPulse;
        int pulsesPerBar;
        bool custom = false;
        uint64_t accents = 0;

        int accentAt(int64_t local) const {
            const auto subdivision = local % pulsesPerBar;
            return custom ? static_cast<int>((accents >> (subdivision * 2)) & 3) : subdivision == 0 ? 2 : 1;
        }
    };
    ClickPosition clickPosition(double beat) const {
        return meterMap_ ? mappedClickPosition(beat) : ClickPosition{beat * tsDenom_ / 4.0, 0, tsNum_};
    }

    // Per-block transport snapshot for hosted plugins (AudioPlayHead sync). Built
    // from this block's start position (samples); everything else is live state.
    // Audio thread, called by the engine right before each track renders.
    TransportInfo transportInfo(double blockStartSamples) const;

    // Atomic mirror for the UI (poll these; never touch the private fields).
    double uiPositionBeats() const { return uiBeats_.load(std::memory_order_relaxed); }
    // How often the loop has wrapped the playhead: tells a wrap from a seek back. Read after
    // uiPositionBeats(), it counts at least every wrap that position has been through.
    uint32_t uiLoopWraps() const {
        std::atomic_thread_fence(std::memory_order_acquire);
        return uiLoopWraps_.load(std::memory_order_relaxed);
    }
    bool uiIsPlaying() const { return uiPlaying_.load(std::memory_order_relaxed); }
    // The transport plays on past the loop end (#981): a running loop take must stop folding.
    bool uiPastLoopEnd() const { return uiPastLoopEnd_.load(std::memory_order_relaxed); }
    // The beat it began playing on from (a seek or Play target): where a loop take's audio
    // stops belonging to the loop.
    double uiPastLoopFromBeats() const { return uiPastLoopFrom_.load(std::memory_order_relaxed); }
    double uiBpm() const { return uiBpm_.load(std::memory_order_relaxed); }
    // Where Stop rewinds to / Play launched from (the insert marker), in beats.
    double uiAnchorBeats() const { return uiAnchorBeats_.load(std::memory_order_relaxed); }

    // Publish once per completed block; readers may skip a frame, never delay audio.
    void publishPresentation(double startSamples, int32_t playingFrames, int32_t leadingFrames, int32_t windowFrames);
    bool presentationSnapshot(TransportSnapshot& out) const;

  private:
    void publish();
    // Change who sets the tempo, or a held tempo, keeping the playhead and the launch position
    // on their beats. Only inside the render scope: `map` is read.
    void handOverTempo(const TempoMap* map, bool held, double bpm);
    void updatePastLoopEnd() {
        pastLoopEnd_ = loopEnabled_ && playheadSamples_ >= loopEndSamples() - 0.5;
        if (pastLoopEnd_) pastLoopFromSamples_ = playheadSamples_; // a Play, seek or loop move: playing on from here
    }
    // Keep map searches out of these small fixed-clock accessors, so callers can
    // inline the ordinary arithmetic without pulling in the compiled-map lookup.
    double mappedBpm() const;
    double mappedSamplesAtBeat(double beat) const;
    double mappedBeatAtSamples(double sample) const;

    double sampleRate_ = 44100.0;
    double bpm_ = 120.0;
    double fixedSpb_ = 22050.0;         // fixed tempo: recompute only on sample-rate/BPM changes
    const TempoMap* map_ = nullptr;     // only dereferenced during a protected render
    const TempoMap* lastMap_ = nullptr; // identity only, never dereferenced
    bool tempoHeld_ = false;
    const MeterMap* meterMap_ = nullptr;
    const MeterMap* lastMeterMap_ = nullptr; // identity only
    ClickPosition mappedClickPosition(double beat) const;
    int tsNum_ = 4, tsDenom_ = 4;
    bool playing_ = false;
    double playheadSamples_ = 0.0;
    double startAnchorSamples_ = 0.0; // launch position Stop rewinds to (insert marker)
    bool loopEnabled_ = false;
    bool pastLoopEnd_ = false; // the playhead got past the loop end without rolling into it
    double loopStartBeat_ = 0.0, loopEndBeat_ = 0.0;
    bool metronome_ = false;

    std::atomic<double> uiBeats_{0.0};
    std::atomic<uint32_t> uiLoopWraps_{0};
    std::atomic<double> uiBpm_{120.0};
    std::atomic<bool> uiPlaying_{false};
    std::atomic<bool> uiPastLoopEnd_{false};
    std::atomic<double> uiPastLoopFrom_{0.0};
    double pastLoopFromSamples_ = 0.0;
    std::atomic<double> uiAnchorBeats_{0.0};

    // Atomic payloads avoid data races even when a reader overlaps the writer.
    // A bounded version check rejects mixed blocks. Release/acquire on each field
    // makes observing any new payload also expose the writer's odd sequence.
    std::atomic<uint32_t> presentationSequence_{0};
    std::atomic<double> presentationStart_{0.0}, presentationEnd_{0.0}, presentationBpm_{120.0};
    std::atomic<double> presentationLoopStart_{0.0}, presentationLoopEnd_{0.0};
    std::atomic<double> presentationDuration_{0.0}, presentationDelay_{0.0};
    std::atomic<int64_t> presentationStamp_{0};
    std::atomic<int32_t> presentationPlaying_{0}, presentationLooping_{0};
    // Audio-thread history spans a hardware period when WASAPI batches smaller
    // client callbacks. Control discontinuities reset it before any interpolation.
    uint64_t presentationEpoch_ = 0, presentationPublishedEpoch_ = 0;
    int64_t presentationFrames_ = 0;
    double presentationOrigin_ = 0.0;
};

} // namespace nota::detail
