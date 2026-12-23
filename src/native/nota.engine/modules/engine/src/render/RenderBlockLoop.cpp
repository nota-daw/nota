// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// EngineRuntime — realtime render core: poll, block render, offline bounce, command/live-MIDI drain, per-track raw renderers, mixer processBlock, metronome & test tone. RT-hot; do not add allocations.

#include "clips/ClipOps.h"
#include <nota/math/Constants.h>
#include "core/EngineRuntime.h"
#include "session/SessionOps.h"
#include "model/Graph.h"
#include "model/SidechainRouting.h"
#include "model/Track.h"
#include "model/EngineTypes.h"
#include "core/Transport.h"
#include "render/RenderHelpers.h"
#include "render/RenderAutomationClock.h"
#include "render/RenderParameterAutomation.h"
#include "render/RenderGraphExecutor.h"
#include "render/RenderRoutingPlan.h"
#include "core/TempoMap.h"
#include "model/TimelineIndex.h"
#include "core/EnginePrelude.h"
#include "session/SessionPlayer.h"
#include "session/SessionPass.h"
#include "io/MidiOutService.h"
#include "nota/dsp/rt/AutomationRender.h"
#include "nota/dsp/rt/AutomationTypes.h"
#include "render/RenderTypes.h"
#include "session/SessionTypes.h"
#include "nota/devices/racks/RackCore.h"
#include "nota/customdevice/CustomDeviceApi.h"

#include <algorithm>
#include <array>
#include <bit>
#include <limits>
#include <optional>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::detail {

namespace {

bool hasMasterVolumeLane(const Graph& graph, double spb) {
    return spb > 0.0 && !graph.masterVolume.points.empty() && !graph.masterVolume.suppressRead;
}

float renderMasterPanLane(
    float* out, int32_t frames, const TrackLane& lane, const dsp::AutomationRenderClock& clock, PanLaw law) {
    dsp::AutomationRenderCursor curve(lane.points);
    float lastPan = std::clamp(curve.valueAt(clock.beatAtOffset(0)), -1.0f, 1.0f);
    auto gains = masterPanGains(lastPan, law);
    for (int32_t i = 0; i < frames; ++i) {
        const float pan = std::clamp(curve.valueAt(clock.beatAtOffset(i)), -1.0f, 1.0f);
        if (pan != lastPan) {
            gains = masterPanGains(pan, law);
            lastPan = pan;
        }
        const float l = out[i * 2], r = out[i * 2 + 1];
        out[i * 2] = gains.ll * l + gains.lr * r;
        out[i * 2 + 1] = gains.rl * l + gains.rr * r;
    }
    return lastPan;
}

void renderMasterVolumeLane(
    float* out, int32_t frames, const dsp::AutomationLane& lane, const dsp::AutomationRenderClock& clock) {
    dsp::AutomationRenderCursor curve(lane.points);
    for (int32_t i = 0; i < frames; ++i) {
        const float gain = std::clamp(curve.valueAt(clock.beatAtOffset(i)), 0.0f, 2.0f);
        out[i * 2] *= gain;
        out[i * 2 + 1] *= gain;
    }
}

// The fade is indexed by distance from the transport wrap across callback boundaries.
void applyLoopFade(float* stereo, int32_t frame, int32_t distance, int32_t length) {
    const float gain =
        static_cast<float>(0.5 - 0.5 * std::cos(nota::math::tau<double> * 0.5 * distance / (length + 1)));
    stereo[2 * frame] *= gain;
    stereo[2 * frame + 1] *= gain;
}

} // namespace

// Master pan over one chunk (specs/099): gains ramp linearly from the last chunk's, so a
// pan change never steps; centre with nothing to ramp is skipped (bit-exact pass-through).
// After a seek, a start or a loop wrap (an export starts with one) masterPanSnap first sets
// the gains for where the playhead landed: there is nothing continuous to ramp from.
void EngineRuntime::masterPanSnap(float pan, PanLaw law) {
    const render_detail::PanGains g = masterPanGains(pan, law);
    masterPanG_[0] = g.ll, masterPanG_[1] = g.lr, masterPanG_[2] = g.rl, masterPanG_[3] = g.rr;
}

void EngineRuntime::masterPanStage(float* out, int32_t n, float pan, PanLaw law) {
    const render_detail::PanGains to = masterPanGains(pan, law);
    float* f = masterPanG_;
    const bool same = f[0] == to.ll && f[1] == to.lr && f[2] == to.rl && f[3] == to.rr;
    if (same && to.ll == 1.0f && to.lr == 0.0f && to.rl == 0.0f && to.rr == 1.0f) return;
    const float inv = n > 0 ? 1.0f / static_cast<float>(n) : 1.0f;
    for (int32_t i = 0; i < n; ++i) {
        const float x = same ? 1.0f : static_cast<float>(i + 1) * inv;
        const float ll = f[0] + (to.ll - f[0]) * x, lr = f[1] + (to.lr - f[1]) * x;
        const float rl = f[2] + (to.rl - f[2]) * x, rr = f[3] + (to.rr - f[3]) * x;
        const float inL = out[i * 2], inR = out[i * 2 + 1];
        out[i * 2] = ll * inL + lr * inR;
        out[i * 2 + 1] = rl * inL + rr * inR;
    }
    f[0] = to.ll, f[1] = to.lr, f[2] = to.rl, f[3] = to.rr;
}

void EngineRuntime::render(float* out, float* cue, int32_t numFrames) {
    // Counted before the suspend check (both seq_cst, paired with start()): once start() has
    // suspended rendering and seen the count at zero, no render can be inside the graph.
    rendersInFlight_.fetch_add(1, std::memory_order_seq_cst);
    struct Leave {
        std::atomic<int32_t>& n;
        ~Leave() { n.fetch_sub(1, std::memory_order_release); }
    } leave{rendersInFlight_};
    // start() is still re-preparing the nodes on the control thread: output silence.
    if (renderSuspended_.load(std::memory_order_seq_cst)) {
        std::fill(out, out + static_cast<size_t>(numFrames) * 2, 0.0f);
        if (cue) std::fill(cue, cue + static_cast<size_t>(numFrames) * 2, 0.0f);
        return;
    }
    ScopedNoDenormals noDenormals;
    const auto t0 = std::chrono::steady_clock::now();
    deviceBlock_ = true; // a deadline, whatever the gap since the last block
    phaseNs_ = 0.0;
    phaseLanes_ = 1;
    // Only an External MIDI instance reads the clock: with none, a block publishes nothing (perf gate).
    if (ExternalMidi::liveCount() != 0) {
        // External MIDI (specs/115): this block's first frame is heard now plus the output
        // latency, so the synth's notes are sent to land with Nota's own sound.
        const double rate = transport_.sampleRate() > 0.0 ? transport_.sampleRate() : 48000.0;
        const auto now =
            static_cast<uint64_t>(std::chrono::duration_cast<std::chrono::nanoseconds>(t0.time_since_epoch()).count());
        midiClock_.sampleRate.store(rate, std::memory_order_relaxed);
        midiClock_.realtime.store(true, std::memory_order_relaxed);
        midiClock_.blockNs.store(now + static_cast<uint64_t>(std::max(0, io_.audioOutputLatencyFrames()) * 1e9 / rate),
            std::memory_order_relaxed);
        midiClock_.serial.fetch_add(1, std::memory_order_release);
    }
    processBlock(out, cue, numFrames);
    const auto t1 = std::chrono::steady_clock::now();
    // The transport's rate, as mixGraph sizes by (a device-block render in tests has no device).
    if (phaseNs_ > 0.0 && numFrames > 0 && transport_.sampleRate() > 0.0)
        adjustPoolSizing(static_cast<double>(std::chrono::duration_cast<std::chrono::nanoseconds>(t1 - t0).count()),
            1e9 * numFrames / transport_.sampleRate());
    // DSP load = render time / block budget, smoothed (Phase 11). Live-device
    // path only; renderOffline stays untimed.
    const double sr = io_.sampleRate();
    if (sr > 0.0 && numFrames > 0) {
        const double elapsed = std::chrono::duration<double>(t1 - t0).count();
        const double load = elapsed / (numFrames / sr);
        const float prev = cpuLoad_.load(std::memory_order_relaxed);
        cpuLoad_.store(static_cast<float>(prev * 0.9 + load * 0.1), std::memory_order_relaxed);
    }
}

// After a device callback that rendered leaves: what the callback spent outside them (its
// serial work), and — while the pool runs — its sizing (see mixGraph).
// The parallel phase has the buffer less the callback's serial work (serial tracks, groups,
// returns, the master): that is its time. The sizing grows by a quarter when callbacks keep
// coming in late with the phase over its time — the work grew while the pool ran — a share,
// smoothed over ~32 blocks, past kOverrunShare. A callback that made its deadline doesn't count,
// however its time split: a late wake-up or a preempted thread stretches the phase or the
// serial part for a block, and more threads only make that likelier. A phase that overran
// while the serial work alone made the callback late doesn't count either: helpers can't
// shorten that. The sizing never passes the pool's own over-reading task time (the old
// sizing), and eases back toward the single-thread cost while phases would take under half their
// time on one thread fewer. A phase is short because of the threads it ran on: easing whenever
// it took under half its time shed a thread, the next phases overran, the sizing grew again —
// a late callback every 30-40 under a steady overload.
void EngineRuntime::adjustPoolSizing(double totalNs, double periodNs) {
    const double serial = std::max(0.0, totalNs - phaseNs_);
    serialNs_ += (serial - serialNs_) / 16.0;
    if (!rtParallel_) return;
    const double room = std::max(0.25 * periodNs, periodNs - serialNs_);
    const bool overrun = totalNs > periodNs && phaseNs_ > room && serial < periodNs;
    overrunShare_ += ((overrun ? 1.0 : 0.0) - overrunShare_) / 32.0;
    if (overrunShare_ > kOverrunShare) {
        sizeWorkNs_ = std::min(std::max(sizeWorkNs_, leafWorkNs_) * 5 / 4, std::max(parWorkNs_, leafWorkNs_));
        overrunShare_ = 0.0;
    } else if (phaseNs_ * phaseLanes_ / std::max(1, phaseLanes_ - 1) < 0.5 * room) {
        const int64_t floorNs = std::min(leafWorkNs_, parWorkNs_);
        if (sizeWorkNs_ > floorNs) sizeWorkNs_ -= (sizeWorkNs_ - floorNs) / 64;
    } else if (!overrun && overrunShare_ < 0.5 * kOverrunShare) {
        const int64_t ceilNs = std::max(leafWorkNs_, parWorkNs_);
        if (sizeWorkNs_ > ceilNs) sizeWorkNs_ -= (sizeWorkNs_ - ceilNs) / 16;
    }
}

void EngineRuntime::renderOffline(float* out, int32_t frames, double sampleRate) {
    if (sampleRate > 0.0) transport_.setSampleRate(sampleRate);
    renderOffline(out, frames);
}

void EngineRuntime::renderOffline(float* out, int32_t frames) {
    // Offline rendering re-prepares and processes the graph on the calling thread — with the
    // device live that would race the audio thread. Callers stop the backend first; enforce it.
    if (io_.isRunning()) {
        std::fill(out, out + static_cast<size_t>(frames) * 2, 0.0f);
        return;
    }
    io_.stopPreview(); // audition must never bleed into a bounce (M7-4a)
    // A slow block offline is not a dropout: custom devices must not fault on it (FR-026).
    const customdevice::OfflineRenderGuard offline;
    if (transport_.sampleRate() <= 0) transport_.setSampleRate(44100.0);
    const double sr = transport_.sampleRate();
    // Re-prepare every node for the render rate ONCE, only when it actually changed (an export
    // bounces in chunks: re-preparing every chunk would reset each instrument/device/plugin's
    // DSP state and click at each block seam). This also re-rates the master + racks + MIDI FX
    // and reconfigures warp streams (their pitch/window sizes are baked from the device rate —
    // a higher export rate would otherwise play warped clips too fast).
    if (sr != preparedSR_) {
        propagateSampleRate(sr);
        clips().reconfigureAllWarpStreams();
        devices().recomputePdc();
        preparedSR_ = sr;
    }
    const int32_t need = std::clamp(frames, 1, kMaxBlock);
    if (need > preparedBlockCap_) ensureBlockCapacity(need);
    deviceBlock_ = false; // export/freeze: no deadline, every render thread
    // External MIDI (specs/115): an offline render counts frames, it doesn't run in real time —
    // messages are stamped on that count and sent at once (tests read them back).
    if (ExternalMidi::liveCount() != 0) {
        midiClock_.sampleRate.store(sr, std::memory_order_relaxed);
        midiClock_.realtime.store(false, std::memory_order_relaxed);
        midiClock_.blockNs.store(
            static_cast<uint64_t>(static_cast<double>(offlineFrames_) * 1e9 / sr), std::memory_order_relaxed);
        midiClock_.serial.fetch_add(1, std::memory_order_release);
    }
    offlineFrames_ += static_cast<uint64_t>(std::max(0, frames));
    processBlock(out, nullptr, frames); // no Cue in a bounce (specs/089 FR-016)
}

void EngineRuntime::endCountIn() {
    countInActive_ = false;
    uiCountIn_.store(0.0, std::memory_order_relaxed);
    captureGate_.store(true, std::memory_order_relaxed);
}

// A Session take counted in (#158): its slot starts as the transport rolls, on that sample,
// rather than on the next launch quantum. No-op when no take is waiting.
void EngineRuntime::launchCountInSlot() {
    if (const int32_t sc = countInLaunchScene_.exchange(-1, std::memory_order_acq_rel); sc >= 0)
        if (auto* sp = recordSlotPlayer_.load(std::memory_order_acquire)) sp->requestLaunch(sc, 0.0);
}

void EngineRuntime::applyLaunchCancel(Graph* g, const Command& c) {
    if (!g) return;
    const uint64_t target =
        static_cast<uint64_t>(static_cast<uint32_t>(c.i0)) | (static_cast<uint64_t>(static_cast<uint32_t>(c.i1)) << 32);
    // A whole-scene cancel spares a scene launch that has started on any track (clips may have their
    // own quanta), so a scene never ends up half launched; the whole batch is drained before any
    // track applies its request, so every target sees the same answer. A slot cancel (d1 = 0) is the
    // performer's choice for that slot and withdraws it either way.
    if (const int32_t gen = SessionPlayer::genOf(target); gen > 0 && c.d1 != 0.0)
        for (auto& t : g->tracks)
            if (t->sessionPlayer && t->sessionPlayer->appliedGen.load(std::memory_order_relaxed) == gen) return;
    const int32_t trackId = static_cast<int32_t>(c.d0);
    for (auto& t : g->tracks)
        if (t->id() == trackId) {
            if (t->sessionPlayer) t->sessionPlayer->withdraw(target);
            return;
        }
}

static inline bool sessionActiveOf(const Track& t) {
    return t.sessionPlayer && t.sessionPlayer->playing.load(std::memory_order_relaxed) >= 0;
}

// The transport loop just wrapped (audio thread, #29). MIDI FX keep their pattern and pending
// offs across the seam instead of being reset. A take recording into the Arrangement splits each
// note held across the seam: the part played so far ends at the loop end, and the note carries
// on from the loop start (a key pressed just before the seam — a head under 1/64 beat — moves
// to the loop start whole). A Session slot take times notes on its own loop clock: untouched.
void EngineRuntime::onLoopWrap(Graph* g, double loopStartBeat, double loopEndBeat) {
    const double jump = loopStartBeat - loopEndBeat;
    if (rtPassSerial_ != 0) // #971: what plays ends at the loop end and goes on from its start
        if (const uint32_t ps = passSerial_.load(std::memory_order_acquire); ps == rtPassSerial_)
            session().pushPassEvent({LaunchEvent::Seam, 0, -1, loopEndBeat, loopStartBeat, 1.0f, ps});
    if (g)
        for (auto& tptr : g->tracks)
            if (tptr && tptr->instrument && !sessionActiveOf(*tptr)) {
                for (auto& md : tptr->midiEffects)
                    if (md) md->timeJump(jump);
                tptr->instrument->midiTimeJump(jump); // MIDI effects in a rack's chains (#329)
            }

    if (!recording_.load(std::memory_order_relaxed) || recordSlotPlayer_.load(std::memory_order_acquire)) return;
    constexpr double kMinHead = 1.0 / 64.0;
    auto split = [&](int32_t lane, int32_t pitch, double& start, float vel, uint64_t token = 0) {
        const double head = loopEndBeat - start;
        RecordedNote rn{pitch, start, head, vel, recordPass_};
        rn.lane = lane;
        rn.routedToken = token;
        if (head >= kMinHead) pushRecorded(rn);
        start = loopStartBeat;
    };
    for (int32_t k = 0; k < rtMidiLaneCount_; ++k) { // every lane of the take (specs/086)
        RtMidiLane& L = rtMidiLanes_[static_cast<size_t>(k)];
        for (int p = 0; p < 128; ++p)
            if (L.pendingActive[p]) split(k, p, L.pendingStart[p], L.pendingVel[p]);
        for (int i = 0; i < L.routedNotes.size(); ++i) {
            auto& note = L.routedNotes.at(i);
            split(k, note.pitch, note.start, note.velocity, note.token);
        }
        for (int i = 0; i < L.routedWaitingN; ++i) {
            auto& note = L.routedWaiting[static_cast<size_t>(i)];
            split(k, note.pitch, note.start, note.velocity, note.token);
        }
        // Controllers being replaced over a range stop at the pass end (specs/020).
        RecordedCtl x{-1, loopEndBeat, 0.0f, recordPass_};
        x.lane = k;
        pushRecordedCtl(x);
    }
    // A new pass of the take: the continuations above belong to it (they don't trigger a
    // replace — only a fresh note does), and it takes the loop record mode set right now.
    ++recordPass_;
    passTriggered_ = false;
    passReplace_ = loopRecordReplace_.load(std::memory_order_relaxed);
}

// Replace mode: the first fresh note of a pass after the first removes the take's earlier
// passes. Published once per pass; collectRecorded reads it before draining recorded_, so every
// earlier-pass note queued before it is in hand.
void EngineRuntime::triggerPassReplace() {
    if (!passReplace_ || passTriggered_ || recordPass_ <= 0) return;
    passTriggered_ = true;
    replaceUpTo_.store(recordPass_, std::memory_order_release);
}

// The master section when the master is more than a wire (specs/099): devices, lanes and the
// pan stage, per chunk. Out of line on purpose: inlined into processBlock it took the
// registers of the output loop below it (the perf gate's GCC build spilled the clamp bound
// there, two loads a sample).
#if defined(__GNUC__) || defined(__clang__)
[[gnu::noinline]]
#elif defined(_MSC_VER)
__declspec(noinline)
#endif
void EngineRuntime::processMasterChain(Graph& g, float* out, int32_t numFrames, double spb, int32_t nAnchors) {
    const SegAnchor* const anchors = segAnchors_;
    int32_t ai = 0;
    for (int32_t off = 0; off < numFrames;) {
        while (ai + 1 < nAnchors && anchors[ai + 1].off <= off) ++ai;
        const SegAnchor& an = anchors[ai];
        const int32_t pieceEnd = ai + 1 < nAnchors ? anchors[ai + 1].off : numFrames;
        const int32_t n = std::min({numFrames - off, kMaxBlock, pieceEnd - off});
        const bool snap = an.jump && off == an.off; // first chunk after a seek / start / wrap
        const double s0 = an.samples + (an.rolling ? off - an.off : 0);
        processMasterPiece(g, out + off * 2, n, spb, s0, an.rolling, snap);
        off += n;
    }
}

void EngineRuntime::processBlock(float* out, float* cue, int32_t numFrames) {
    // Every audio-thread read of recordSlotPlayer_ happens inside this block (count-in launch,
    // live MIDI, capture), so this scope keeps the player it points at alive.
    const SnapshotHistory<SessionPlayer>::RenderScope recordSlotScope(recordSlotHist_);
    const SnapshotHistory<SessionLaneSlots>::RenderScope laneSlotScope(laneSlotsHist_); // specs/086
    const SnapshotHistory<Graph>::RenderScope graphScope(graphHist_);
    Graph* g = graphHist_.live();
    if (keyActivityRequested_.load(std::memory_order_relaxed) &&
        keyActivityRequested_.exchange(false, std::memory_order_relaxed))
        keyActivityFramesLeft_ = static_cast<int32_t>(std::clamp(transport_.sampleRate(), 8000.0, 384000.0) / 4);
    keyActivityBlock_ = 0;
    if (keyActivityFramesLeft_ > 0) {
        if (++nextKeyActivityBlock_ == 0) ++nextKeyActivityBlock_;
        keyActivityBlock_ = nextKeyActivityBlock_;
        keyActivityFramesLeft_ -= numFrames;
    }
    // The activity probe runs for a moment after a UI request: an ordinary block never touches its
    // thread-local stamp (perf gate).
    std::optional<RoutingOutputScope> outputScope;
    if (keyActivityBlock_) outputScope.emplace(keyActivityBlock_);
    // The slot table changes only with a publication: an ordinary block neither copies nor compares it.
    if (g != slotsGraph_ || (g && g->routingRevision.load() != slotsRevision_)) {
        slotsGraph_ = g;
        slotsRevision_ = g ? g->routingRevision.load() : 0;
        const SidechainSlots slots = g ? g->sidechainSlots : SidechainSlots{};
        for (int s = 0; s < kMaxRoutes; ++s)
            if (slots.keys[s] != renderSidechainSlots_.keys[s]) {
                // A reused slot must never expose its previous source's delayed audio.
                std::fill(routeBus_[s].begin(), routeBus_[s].end(), 0.0f);
                std::fill(routeBusPre_[s].begin(), routeBusPre_[s].end(), 0.0f);
            }
        renderSidechainSlots_ = slots;
    }
    const bool tempoChanged = transport_.attachTempoMap(
        g ? g->tempoMap.get() : nullptr, g && g->tempoHeld, heldBpm_.load(std::memory_order_relaxed));
    if (g && !g->tempoMap && !g->tempoHeld && transport_.followFlatBpm(g->flatBpm) && hybrid_)
        hybrid_->invalidate(false);
    const bool meterChanged = transport_.attachMeterMap(g ? g->meterMap.get() : nullptr);
    struct TempoScope {
        Transport& t;
        ~TempoScope() {
            t.detachTempoMap();
            t.detachMeterMap();
        }
    } tempoScope{transport_};
    if (tempoChanged && transport_.isPlaying()) seekedThisBlock_ = seekedWhileRolling_ = true;
    drainCommands(g);
    for (int32_t i = 0; i < numFrames * 2; ++i) out[i] = 0.0f;
    if (cue) std::fill(cue, cue + static_cast<size_t>(numFrames) * 2, 0.0f);

    const double sr = transport_.sampleRate();
    const double spb = transport_.samplesPerBeat();
    bool playing = transport_.isPlaying(); // flips to true mid-block when a count-in runs out
    const auto previewRegion = previewRegion_.load(std::memory_order_relaxed);
    if (playing || countInActive_ || previewRegion < 0) {
        if (previewRegion >= 0) setClickPreview(-1);
        previewBar_ = -1;
    }

    drainLiveMidi(g, transport_.positionBeats(), playing);

    // The graph, then this block's scratch: publishRaw publishes the scratch first, so it
    // always fits the graph seen here. Both held until their scopes end the render epoch.
    const SnapshotHistory<RenderScratch>::RenderScope scratchScope(scratchHist_);
    rs_ = scratchHist_.live();

    auto flushArrangementVoices = [&] {
        if (g)
            for (auto& tptr : g->tracks)
                if (tptr->instrument && !sessionActiveOf(*tptr)) {
                    tptr->liveHeld->resetMidiOutput();
                    tptr->instrument->allNotesOff();
                    if (tptr->liveHeld) tptr->liveHeld->forgetRouted(); // #504
                    releaseHeldControllers(*tptr->instrument);          // a clip's pedal / wheel (specs/020)
                    for (auto& md : tptr->midiEffects)
                        if (md) md->reset(); // flush arp held/pending
                }
    };
    // Flush stuck instrument voices on a play→stop edge (pause/stop), or on a seek while
    // rolling: otherwise a held note keeps ringing forever since its note-off never arrives.
    const bool seeked = seekedThisBlock_, seekedRolling = seekedWhileRolling_;
    seekedThisBlock_ = seekedWhileRolling_ = false;
    if ((!playing && renderWasPlaying_) || (playing && renderWasPlaying_ && seekedRolling)) flushArrangementVoices();
    // #971: the transport stopped under a running pass — what played ends here; a new roll
    // re-reports what plays then.
    if (!playing && renderWasPlaying_ && rtPassSerial_ != 0) {
        if (const uint32_t ps = passSerial_.load(std::memory_order_acquire); ps == rtPassSerial_)
            session().pushPassEvent({LaunchEvent::Stop, 0, -1, rtPassEndBeat_, 0.0, 1.0f, ps});
        rtPassSerial_ = 0;
    }
    // A device moved between tracks (specs/043): the moved instrument's held notes, or the
    // voices an arp drove on the track it left, stop here, on the thread that owns them.
    if (g)
        for (int32_t k = 0; k < notesOffCount_; ++k)
            for (auto& tptr : g->tracks)
                if (tptr->id() == notesOffTracks_[k]) {
                    // A moved MIDI effect invalidates the source's post-FX notes
                    // and controllers too. Receivers reconcile this epoch before
                    // consuming the new stream, including muted/capture receivers.
                    tptr->liveHeld->resetMidiOutput();
                    if (tptr->instrument) {
                        tptr->instrument->allNotesOff();
                        releaseHeldControllers(*tptr->instrument);
                        if (tptr->liveHeld) tptr->liveHeld->forgetRouted(); // #504
                    }
                    for (auto& md : tptr->midiEffects)
                        if (md) md->reset();
                }
    notesOffCount_ = 0;
    // Tracks disarmed with keys down (#366): they release on this render.
    if (g)
        for (int k = 0; k < liveReleaseCount_; ++k)
            for (auto& tptr : g->tracks)
                if (tptr->id() == liveRelease_[k] && tptr->liveHeld) tptr->liveHeld->release = true;
    // Note chase: when playback starts, the playhead jumps (seek) or the loop wraps, clip
    // notes that began before the playhead but are still held get re-triggered at the
    // jump point — otherwise a note you start in the middle of stays silent.
    bool chase = playing && (!renderWasPlaying_ || seeked);
    if (chase || meterChanged) {
        const auto position = transport_.clickPosition(transport_.positionBeats());
        const double b = position.localPulse;
        const auto whole = static_cast<int64_t>(std::floor(b));
        lastBeatEmitted_ = position.firstPulse + (b - static_cast<double>(whole) < 1e-8 ? whole - 1 : whole);
        if (chase) {
            clickRemaining_ = 0;
            clickSampleId_ = 0;
        }
    }
    renderWasPlaying_ = playing;

    // Split the block at loop boundaries so the loop is sample-accurate: nothing
    // past the loop end sounds, and the playhead lands exactly on loopStart so a
    // note at the loop start (beat 0) retriggers every cycle.
    int32_t done = 0;
    const int32_t fadeFrames = std::clamp(static_cast<int32_t>(sr * 0.0015), 8, 96);
    if (seeked || !playing) loopFadeInRemaining_ = 0;
    if (seeked || chase || !g || !g->hasCvLinks) cvFramesRemaining_ = 0;
    double presentationStart = transport_.playheadSamples();
    int32_t presentationFrames = 0, presentationLead = 0;
    // Where each segment starts on the timeline (specs/099): the master section runs after this
    // loop and reads its lanes / tempo from these, so a loop wrap or a count-in ending inside the
    // block puts each master chunk at the beat that actually sounded there. `jump`: the playhead
    // got there by a seek, a start or a wrap (the master pan snaps instead of ramping).
    // (a member, not a local: a compiler that zero-fills locals would clear it every block)
    SegAnchor* const anchors = segAnchors_;
    int32_t nAnchors = 0;
    const RenderRoutingPlan* plan = g ? g->routingPlan.get() : nullptr;
    auto* masterTimeline = plan ? plan->masterTimeline() : nullptr;
    // A plan has a master timeline only when something feeds the master (CV, audio or MIDI
    // keys): an ordinary block counts and sizes nothing here (perf gate).
    size_t cvWrites = 0, keyCount = 0, midiKeyCount = 0, keyStride = 0, masterCapacity = 0;
    uint32_t masterPre = 0, masterPost = 0;
    // Built only for an offline block larger than the plan prepared: an ordinary block
    // constructs and destroys none of its buffers (perf gate).
    std::optional<RenderRoutingPlan::MasterTimeline> offlineTimeline;
    if (masterTimeline) {
        cvWrites = plan->masterCvLinks().size();
        masterPre = renderSidechainSlots_.masterPre;
        masterPost = renderSidechainSlots_.masterPost;
        keyCount = std::popcount(masterPre) + std::popcount(masterPost);
        midiKeyCount = std::popcount(renderSidechainSlots_.masterMidi);
        keyStride = static_cast<size_t>(numFrames) * 2;
        if (!deviceBlock_ && (static_cast<size_t>(numFrames) > masterTimeline->segments.size() ||
                                 keyCount * keyStride > masterTimeline->audioKeys.size())) {
            offlineTimeline.emplace().prepare(static_cast<size_t>(numFrames), cvWrites, keyCount, midiKeyCount);
            masterTimeline = &*offlineTimeline;
        }
        if (keyCount * keyStride > masterTimeline->audioKeys.size() ||
            static_cast<size_t>(numFrames) * midiKeyCount > masterTimeline->wheelSamples.size())
            masterTimeline = nullptr;
        masterCapacity = masterTimeline ? masterTimeline->segments.size() : 0;
        if (masterCapacity && cvWrites) masterCapacity = std::min(masterCapacity, masterTimeline->cv.size() / cvWrites);
        if (masterCapacity && midiKeyCount)
            masterCapacity = std::min(masterCapacity, masterTimeline->midi.size() / midiKeyCount);
    }
    size_t masterSegments = 0, masterMidiCursor = 0;
    while (done < numFrames) {
        transport_.rejoinLoop(); // a clock change put a played-on playhead back in the loop
        if (playing && transport_.wrapsAtLoopEnd() &&
            transport_.playheadSamples() >= transport_.loopEndSamples() - 0.5) {
            // No voice flush here: clip notes crossing the loop end get note-offs in the next
            // segment (seamOffs_), so live-held keys keep sounding and tails ring out (#29).
            seamEndSamples_ = transport_.playheadSamples();
            transport_.wrapToLoopStart();
            if (hybrid_) hybrid_->invalidate(false);
            if (spb > 0.0)
                onLoopWrap(g, transport_.beatAtSamples(transport_.loopStartSamples()),
                    transport_.beatAtSamples(seamEndSamples_));
            const auto position = transport_.clickPosition(transport_.positionBeats());
            lastBeatEmitted_ = position.firstPulse + static_cast<int64_t>(std::ceil(position.localPulse - 1e-8)) - 1;
            seamOffs_ = true;
            chase = true;
            loopFadeInRemaining_ = fadeFrames;
        }
        int32_t seg = std::min(numFrames - done, kMaxBlock);
        if (playing && transport_.isLooping()) {
            const double toEnd = transport_.loopEndSamples() - transport_.playheadSamples();
            if (toEnd > 0.5 && toEnd < seg) seg = std::max(1, static_cast<int32_t>(std::lround(toEnd)));
        }
        // End the segment where the count-in runs out, so the transport rolls on that sample.
        if (countInActive_ && spb > 0.0) {
            const double left = (countInTotal_ - countInPos_) * spb * 4.0 / countInDenominator_;
            if (left < seg) seg = std::max(1, static_cast<int32_t>(std::lround(left)));
        }
        const double segStart = transport_.playheadSamples();
        double localSpb = spb, musicalStart = segStart;
        if (g && g->hasCvLinks) {
            if (chase || !cvFramesRemaining_) {
                cvControlSample_ = segStart;
                cvFramesRemaining_ = kCvControlFrames;
            }
            seg = std::min(seg, cvFramesRemaining_);
        }
        if (transport_.hasTempoMap()) {
            const double beatStart = transport_.positionBeats();
            if (playing) {
                const auto& points = g->tempoMap->points;
                auto next = std::upper_bound(
                    points.begin(), points.end(), beatStart + 1e-8, [](double b, const auto& p) { return b < p.beat; });
                if (next != points.end()) {
                    const double until = transport_.samplesAtBeat(next->beat) - segStart;
                    if (until > .5 && until < seg) seg = std::max(1, static_cast<int32_t>(std::ceil(until)));
                }
                const double beatEnd = transport_.beatAtSamples(segStart + seg);
                if (beatEnd > beatStart) localSpb = seg / (beatEnd - beatStart);
            }
            musicalStart = beatStart * localSpb;
        }
        if (playing) {
            if (presentationFrames == 0) {
                presentationStart = segStart;
                presentationLead = done;
            }
            presentationFrames += seg;
        }
        if (nAnchors < kMaxSegAnchors && (nAnchors == 0 || chase || playing != anchors[nAnchors - 1].rolling))
            anchors[nAnchors++] = {done, segStart, playing, chase};
        chaseNotes_ = chase;
        if (chase) articulationChaseStart_ = transport_.hasTempoMap() ? segStart : musicalStart;
        cueSeg_ = cue ? cue + done * 2 : nullptr; // this segment of the Cue bus (specs/089)
        if (masterTimeline && (keyCount || midiKeyCount || done > 0 || seg < numFrames)) {
            if (masterSegments < masterCapacity) {
                masterTimeline->segments[masterSegments] = {done, segStart, playing, chase};
                if (cvWrites) {
                    masterCvCapture_ = masterTimeline->cv.data() + masterSegments * cvWrites;
                    std::fill_n(masterCvCapture_, cvWrites, std::numeric_limits<float>::quiet_NaN());
                }
                ++masterSegments;
            } else {
                // Only an oversized device callback with more than kMaxBlock separate
                // segments can reach this. Fall back to legacy Master block processing.
                masterTimeline = nullptr;
                masterSegments = 0;
            }
        }
        if (g && sr > 0.0) mixGraph(g, out + done * 2, seg, musicalStart, segStart, playing, localSpb);
        if (g && g->hasCvLinks) cvFramesRemaining_ -= seg;
        masterCvCapture_ = nullptr;
        if (masterTimeline && keyCount) {
            // The segment reducer has swapped the completed source taps into the read bus.
            float* dst = masterTimeline->audioKeys.data() + done * 2;
            auto save = [&](uint32_t mask, const auto& buses) {
                while (mask) {
                    const int slot = std::countr_zero(mask);
                    std::copy_n(buses[slot].data(), seg * 2, dst);
                    dst += keyStride;
                    mask &= mask - 1;
                }
            };
            save(masterPre, routeBusPre_);
            save(masterPost, routeBus_);
        }
        if (masterTimeline && midiKeyCount)
            masterMidiCursor = captureMasterMidi(*g, masterTimeline->midi.data() + (masterSegments - 1) * midiKeyCount,
                masterTimeline->midiEvents.data(), masterMidiCursor, masterTimeline->midiEvents.size(),
                masterTimeline->wheelSamples.data() + static_cast<size_t>(done) * midiKeyCount, seg);
        // #971: a running take reports the Session launches this segment applied — outside the
        // track loop, so the render path pays one load when no take runs.
        if (g && playing && localSpb > 0.0 && passSerial_.load(std::memory_order_relaxed) != 0)
            session().reportPassEvents(g, musicalStart / localSpb, seg / localSpb);
        chaseNotes_ = chase = seamOffs_ = false;
        bool countInDone = false;
        if (playing) renderMetronome(g, out + done * 2, seg, segStart);
        else if (countInActive_)
            countInDone = renderCountIn(g, out + done * 2, seg, spb);
        else if (previewRegion >= 0)
            renderClickPreview(g, out + done * 2, seg, spb, previewRegion);
        if (playing && transport_.wrapsAtLoopEnd()) {
            const double untilWrap = transport_.loopEndSamples() - segStart;
            if (untilWrap <= seg + fadeFrames) {
                const int32_t seam = static_cast<int32_t>(std::lround(untilWrap));
                for (int32_t i = std::max(0, seam - fadeFrames); i < std::min(seg, seam); ++i)
                    applyLoopFade(out + done * 2, i, seam - i, fadeFrames);
            }
        }
        const int32_t fadeIn = std::min(seg, loopFadeInRemaining_);
        for (int32_t i = 0; i < fadeIn; ++i)
            applyLoopFade(out + done * 2, i, fadeFrames - loopFadeInRemaining_ + i + 1, fadeFrames);
        loopFadeInRemaining_ -= fadeIn;
        transport_.advanceBy(seg);
        done += seg;
        if (countInDone) {
            transport_.play();
            endCountIn();
            launchCountInSlot();
            // Let the metronome click the beat we launch on (not when starting mid-beat).
            const auto position = transport_.clickPosition(transport_.positionBeats());
            const double b = position.localPulse;
            const int64_t fb = static_cast<int64_t>(std::floor(b));
            lastBeatEmitted_ = position.firstPulse + ((b - static_cast<double>(fb) < 1e-6) ? fb - 1 : fb);
            playing = chase = renderWasPlaying_ = true;
        }
    }

    publishHeldSnapshot(captureNow_); // live + routed capture for this block done (#56)

    renderTone(out, numFrames);

    // Master effect chain (post-mix, pre-fader) and master pan (specs/099): run the whole mix
    // through the master track's devices, then the pan stage, in kMaxBlock chunks so each
    // device sees at most a full block. Master gain and pan read the clock for each sample
    // inside these chunks, including across seeks and loop wraps.
    // Fast path: no devices, no lanes, centred and nothing ramping — the master is a wire, as it
    // was before the pan stage, and the per-block cost stays what it was (perf gate).
    if (keyActivityBlock_ && g && g->masterTrack)
        RoutingOutputScope::audio(g->masterTrack->liveHeld->routingInputActivity, out, numFrames);
    const bool renderMasterVolume = g && g->masterTrack && hasMasterVolumeLane(*g, spb);
    const bool masterWire =
        !g || !g->masterTrack ||
        (!renderMasterVolume && g->masterTrack->devices.empty() && g->masterTrack->automation.empty() &&
            g->masterTrack->pan() == 0.0f && masterPanG_[0] == 1.0f && masterPanG_[1] == 0.0f &&
            masterPanG_[2] == 0.0f && masterPanG_[3] == 1.0f);
    if (masterSegments) {
        for (size_t i = 0; i < masterSegments; ++i) {
            const auto& segment = masterTimeline->segments[i];
            const int32_t end = i + 1 < masterSegments ? masterTimeline->segments[i + 1].off : numFrames;
            if (cvWrites) replayMasterCv(*plan, masterTimeline->cv.data() + i * cvWrites);
            if (keyCount) {
                masterAudioKeys_ = masterTimeline->audioKeys.data() + segment.off * 2;
                masterAudioKeyStride_ = keyStride;
            }
            if (midiKeyCount) {
                masterMidiKeys_ = masterTimeline->midi.data() + i * midiKeyCount;
                masterMidiEvents_ = masterTimeline->midiEvents.data();
            }
            processMasterPiece(
                *g, out + segment.off * 2, end - segment.off, spb, segment.samples, segment.rolling, segment.jump);
        }
        masterAudioKeys_ = nullptr;
        masterMidiKeys_ = nullptr;
        masterMidiEvents_ = nullptr;
    } else if (!masterWire)
        processMasterChain(*g, out, numFrames, spb, nAnchors);

    float mv = renderMasterVolume ? 1.0f : masterVolume_.load(std::memory_order_relaxed);
    // Audition voice (M7-4a, #1226): after the master devices, pan and fader, so a preview
    // sounds at its own level whatever is on the master. It still goes through the safety
    // net and the output meter below. renderPreview runs every block (it ends the epoch).
    if (io_.isPreviewActive() && mv != 1.0f) {
        for (int32_t i = 0; i < numFrames * 2; ++i) out[i] *= mv;
        mv = 1.0f;
    }
    io_.renderPreview(out, numFrames);
    float mpkL = 0.0f, mpkR = 0.0f;
    double msqL = 0.0, msqR = 0.0, msLR = 0.0; // msLR: Stereo Map (specs/008)
    for (int32_t i = 0; i < numFrames; ++i) {
        // Master safety net: a NaN slips straight through std::clamp (every compare
        // with NaN is false, so clamp returns it unchanged) and hits the speakers as
        // full-scale noise. Squash any non-finite sample to silence *before* clamping
        // so a single bad value from a device/feedback path can't blast the output.
        float l = out[i * 2] * mv;
        float r = out[i * 2 + 1] * mv;
        if (!std::isfinite(l)) l = 0.0f;
        if (!std::isfinite(r)) r = 0.0f;
        l = std::clamp(l, -1.0f, 1.0f);
        r = std::clamp(r, -1.0f, 1.0f);
        out[i * 2] = l;
        out[i * 2 + 1] = r;
        const float al = std::fabs(l), ar = std::fabs(r);
        if (al > mpkL) mpkL = al;
        if (ar > mpkR) mpkR = ar;
        msqL += l * static_cast<double>(l);
        msqR += r * static_cast<double>(r);
        msLR += l * static_cast<double>(r);
    }
    render_detail::stereoFold(masterStereoL_, masterStereoR_, masterStereoLR_, msqL, msqR, msLR, numFrames,
        cachedStereoBlockStep(numFrames, transport_.sampleRate()));
    masterPeakL_.store(mpkL, std::memory_order_relaxed);
    masterPeakR_.store(mpkR, std::memory_order_relaxed);
    transport_.publishPresentation(presentationStart, presentationFrames, presentationLead,
        deviceBlock_ && io_.backend_ ? std::max(numFrames, io_.backend_->bufferFrames()) : numFrames);
    masterRmsL_.store(render_detail::rmsFromSquareSum(msqL, numFrames), std::memory_order_relaxed);
    masterRmsR_.store(render_detail::rmsFromSquareSum(msqR, numFrames), std::memory_order_relaxed);
    if (g && g->masterTrack && !g->masterTrack->modulators.empty())
        g->masterTrack->setMeter(mpkL, mpkR, render_detail::rmsFromSquareSum(msqL, numFrames),
            render_detail::rmsFromSquareSum(msqR, numFrames));
    cueSeg_ = nullptr;
    if (cue) finishCue(cue, numFrames);
    if (keyActivityBlock_ || completedKeyActivityBlock_.load(std::memory_order_relaxed)) {
        completedKeyActivityBlock_.store(keyActivityBlock_, std::memory_order_relaxed);
        completedKeyActivityRevision_.store(g ? g->routingRevision.load() : 0, std::memory_order_release);
    }
}

// The Cue bus after every tap and click (specs/089): the Cue level, the same NaN / clip
// safety net as Main, and the Cue meter. Never through the master chain or master fader.
void EngineRuntime::mixGraph(
    Graph* g, float* out, int32_t frames, double blockStart, double elapsedStart, bool playing, double spb) {
    if (g->mainAudio) mixMainAudio(g, out, frames, blockStart, elapsedStart, playing, spb);
    else
        RenderGraphExecutor::mixGraph(*this, g, out, frames, blockStart, elapsedStart, playing, spb);
}

// The click goes to Main, Cue or both (specs/089), at kMetroGain × the click level. A click
// to Cue skips the master chain and fader; without a Cue buffer (offline) it writes nothing.

// The MIDI keys the Master chain reads this block (specs/115): each keyed source's pre-pass
// events, copied before the deferred Master processing so a later graph edit can't move them.
size_t EngineRuntime::captureMasterMidi(const Graph& g, MasterMidiSlice* dst, MidiEv* events, size_t cursor,
    size_t capacity, float* wheel, int32_t frames) {
    for (auto mask = renderSidechainSlots_.masterMidi; mask; mask &= mask - 1, ++dst, wheel += frames) {
        const auto source = renderSidechainSlots_.keys[std::countr_zero(mask)].track;
        const int32_t index = g.routingPlan->findTrackIndex(source);
        const auto* track = index >= 0 ? g.tracks[static_cast<size_t>(index)].get() : nullptr;
        dst->playable = track && track->type() == TrackType::Instrument && !(track->frozen() && track->frozenBuf);
        dst->eventOffset = static_cast<uint32_t>(cursor);
        dst->count = 0;
        dst->endMask = 0;
        dst->wheel = nullptr;
        if (!dst->playable) continue;
        if (const float* row = rs_->blockWheel[static_cast<size_t>(index)]) {
            std::copy_n(row, frames, wheel);
            dst->wheel = wheel;
        }
        dst->start = rs_->blockMidiStart[static_cast<size_t>(index)];
        dst->endMask = static_cast<int16_t>(track->liveHeld->midiKey.mask);
        const size_t count =
            std::min(static_cast<size_t>(rs_->blockMidiN[static_cast<size_t>(index)]), capacity - cursor);
        if (count) std::copy_n(rs_->blockMidi[static_cast<size_t>(index)].data(), count, events + cursor);
        dst->count = static_cast<uint16_t>(count);
        cursor += count;
    }
    return cursor;
}

// A Master device's key (specs/115): the audio key rows and MIDI slices captured for this block.
void EngineRuntime::feedMasterKey(const Graph& g, Device& d, int32_t frames) {
    if (d.bypassed()) return;
    const bool wantsKey = d.acceptsSidechain() || d.wantsMidiKey();
    if (!wantsKey && !d.hostsPlugin()) return;
    const auto key = sidechainSettings(g, d);
    d.setRenderedSidechain(key.source, key.gain, key.mix);
    if (!wantsKey) return;
    const int32_t slot = renderRouteSlotFor(key.source, key.part);
    if (d.wantsMidiKey()) {
        const auto mask = renderSidechainSlots_.masterMidi;
        if (slot >= 0 && masterMidiKeys_ && (mask & (uint32_t{1} << slot))) {
            const auto& slice = masterMidiKeys_[std::popcount(mask & ((uint32_t{1} << slot) - 1))];
            if (keyActivityBlock_ && slice.count) d.keyActivity.observeMidi();
            d.feedMidiKeyBlock({key.source, masterMidiEvents_ + slice.eventOffset, slice.count,
                slice.playable ? &slice.start : nullptr, slice.endMask, slice.wheel});
        } else
            d.feedMidiKeyBlock({key.source});
        // A device that takes both (Shutter with MIDI pattern retrigger) still gets its audio
        // key below, as on a track: MIDI restarts the pattern, the audio drives the gate.
        // canSwitchSidechainSignal() is what reserves it a Master audio row too.
    }
    const float* input = key.part ? silentKey_.data() : nullptr;
    if (slot >= 0 && masterAudioKeys_) {
        const uint32_t pre = renderSidechainSlots_.masterPre, post = renderSidechainSlots_.masterPost;
        const uint32_t bit = uint32_t{1} << slot, below = bit - 1;
        if ((key.pre ? pre : post) & bit) {
            const size_t row = key.pre ? static_cast<size_t>(std::popcount(pre & below))
                                       : static_cast<size_t>(std::popcount(pre) + std::popcount(post & below));
            input = masterAudioKeys_ + row * masterAudioKeyStride_;
        }
    }
    d.feedSidechain(input, frames);
    if (!d.wantsMidiKey()) observeAudioKey(d.keyActivity, input, frames);
    d.setSidechainLate(false);
}

// One piece of the Master chain between transport anchors: lanes, devices (with their keys)
// and the pan stage.
void EngineRuntime::processMasterPiece(
    Graph& g, float* out, int32_t n, double spb, double s0, bool rolling, bool snap) {
    Track& master = *g.masterTrack;
    const bool mappedMaster = transport_.hasTempoMap();
    const bool lanes = !master.automation.empty();
    const double s1 = s0 + (rolling ? n : 0);
    double beat = 0.0, endBeat = 0.0, chunkSpb = spb;
    const float manualPan = std::clamp(master.pan(), -1.0f, 1.0f);
    const TrackLane* panLane = nullptr;
    const auto clock = automationRenderClock(transport_, s0, spb, rolling);
    if (spb > 0.0) {
        if (mappedMaster) {
            beat = transport_.beatAtSamples(s0);
            endBeat = transport_.beatAtSamples(s1);
            chunkSpb = endBeat > beat ? n / (endBeat - beat) : spb;
        } else { // fixed tempo: the exact spb, so synced devices never see rounding as a tempo change
            beat = s0 / spb;
            endBeat = s1 / spb;
        }
        if (lanes) {
            automation().applyMasterLanes(g, beat);
            panLane = g.routingPlan ? g.routingPlan->masterPanLane() : automation().masterPanLane(master);
        }
    }
    std::optional<RenderParameterAutomation> automation;
    if (rolling && spb > 0.0 && lanes && !master.devices.empty()) automation.emplace(&g, master, clock);
    const auto* automationContext = automation ? automation->context() : nullptr;
    for (auto& d : master.devices) {
        if (!d) continue;
        if (d->bypassed()) {
            if (keyActivityBlock_) RoutingOutputScope::audio(d->outputActivity, out, n);
            continue;
        }
        if (spb > 0.0) d->setTransport(beat, chunkSpb, rolling);
        feedMasterKey(g, *d, n);
        if (auto* rack = d->asRack(); rack && rack->hasSidechainChild()) {
            d->markHasSavedKeys();
            rack->forEachChildDevice([&](Device& child) { feedMasterKey(g, child, n); });
        }
        if (automationContext) {
            d->setTransportInfo(transport_.transportInfo(s0));
            d->processWithAutomation(out, n, *automationContext, 0);
        } else {
            d->process(out, n);
        }
        if (d->hasSavedKeys()) d->clearSavedKeys();
        if (keyActivityBlock_) RoutingOutputScope::audio(d->outputActivity, out, n);
    }
    if (panLane) {
        masterPanSnap(renderMasterPanLane(out, n, *panLane, clock, g.panLaw), g.panLaw);
    } else {
        if (snap) masterPanSnap(manualPan, g.panLaw);
        masterPanStage(out, n, manualPan, g.panLaw);
    }
    if (hasMasterVolumeLane(g, spb)) renderMasterVolumeLane(out, n, g.masterVolume, clock);
}

} // namespace nota::detail
