// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// EngineRuntime::mixMainAudio — the explicit main-output DAG (specs/115): tracks whose main output
// goes somewhere other than the default Group/Return/Master route render in dependency order.

#include "render/RenderGraphExecutor.h"
#include "render/RenderGraphContext.h"

#include "model/Track.h"
#include "model/Graph.h"
#include "model/EngineTypes.h"
#include "model/MainAudioPlan.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/Instrument.h"
#include "nota/devices/racks/RackCore.h"
#include "nota/dsp/rt/RenderExecutor.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "core/EnginePrelude.h"
#include "core/EngineRuntime.h"
#include "core/Transport.h"
#include "recording/RecordingOps.h"
#include "session/SessionOps.h"
#include "render/RenderHelpers.h"
#include "render/RenderRoutingPlan.h"
#include "render/SoloSpread.h"
#include "render/HybridBufferController.h"
#include "render/RenderAutomationClock.h"
#include "render/RenderMixerAutomation.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::detail {

using namespace render_detail;

// Explicit main destinations retain their prepared dependency graph. The default
// Group/Return route uses the shared parent executor below.
void EngineRuntime::mixMainAudio(
    Graph* g, float* out, int32_t frames, double blockStart, double elapsedStart, bool playing, double spb) {
    {
        // Pan law (specs/006): a change of the live law starts a 10 ms crossfade of the pan
        // gains; flipping back mid-fade reverses it from where it is, so nothing jumps. A law
        // that came with a load / reset is taken at once (nothing of the old project sounds).
        if (panLawSnap_.exchange(false, std::memory_order_acq_rel)) {
            panLawFrom_ = panLawTo_ = g->panLaw;
            panLawPos_ = 1.0f;
        } else if (g->panLaw != panLawTo_) {
            if (panLawPos_ < 1.0f && g->panLaw == panLawFrom_) {
                std::swap(panLawFrom_, panLawTo_);
                panLawPos_ = 1.0f - panLawPos_;
            } else {
                panLawFrom_ = panLawTo_;
                panLawTo_ = g->panLaw;
                panLawPos_ = 0.0f;
            }
        }
        const double srLaw = transport_.sampleRate() > 0 ? transport_.sampleRate() : 44100.0;
        const float panLawStep = static_cast<float>(1.0 / (0.010 * srLaw));
        const auto mixerClock = automationRenderClock(transport_, elapsedStart, spb, playing);
        const float stereoA = cachedStereoBlockStep(frames, srLaw); // Stereo Map averages (specs/008)
        if (hybrid_ && deviceBlock_)
            RenderGraphExecutor::beginHybridSegment(*this, g, frames, blockStart, spb, srLaw, playing);

        // Automation (M9): read-mode block-rate eval — write each active lane's
        // value into its target atomic before the mix reads it. Always runs (also
        // when stopped: the playhead is static, so scrub shows automation too).
        if (spb > 0.0 && g->hasAutomation)
            automation().applyAutomation(g, blockStart / spb, (blockStart + frames) / spb);

        // CV modulation (Phase 3): drive modulated device params to base∘mod for this
        // segment. The device atomic holds the live modulated value continuously (no
        // restore), so the UI shows the movement smoothly; the base lives in the link.
        if (spb > 0.0 && (g->hasModulators || g->hasCvLinks))
            automation().renderModulation(g, blockStart / spb, elapsedStart, frames, srLaw);

        // Transport snapshot for this segment: pushed to every instrument/device
        // before it runs so hosted plugins drive their own tempo-synced behaviour off
        // the DAW clock (AudioPlayHead). Built-ins ignore it; racks forward to children.
        const TransportInfo ti =
            transport_.transportInfo(transport_.hasTempoMap() ? transport_.playheadSamples() : blockStart);

        // Internal resampling (record from another track/send/master): tap the source's
        // post-fader output into the input ring while a take is rolling.
        // Shut while counting in, and while a retried take waits for its TakeRestart (specs/078).
        const uint32_t capEp = captureEpoch_.load(std::memory_order_acquire); // before the gate
        const int32_t recSrc = (countInActive_ || !captureGate_.load(std::memory_order_acquire))
                                   ? 0
                                   : internalRecordSource_.load(std::memory_order_relaxed);
        if (recSrc != 0) markCaptureEpoch(rtCaptureEpoch_, capEp, /*hardware=*/false);

        // Live input monitoring: this segment's hardware input (shared by every track
        // monitoring it), and the set of tracks whose output some monitoring track hears —
        // those keep rendering while solo-gated, feeding only their route tap / record tap.
        recorder().pullMonitorInput(frames);
        advanceMonitorLag(frames); // a monitored track's lag, before any track reads it (#563)
        constexpr int kMaxFeeds = 16;
        int32_t feedIds[kMaxFeeds];
        int numFeeds = 0;
        if (recSrc > 0) feedIds[numFeeds++] = recSrc;
        for (auto& t : g->tracks)
            if (t->type() == TrackType::Audio && t->monitorActs() && t->recordInputSource() > 0 && numFeeds < kMaxFeeds)
                feedIds[numFeeds++] = t->recordInputSource();
        auto feedsMonitor = [&](int32_t id) {
            for (int i = 0; i < numFeeds; ++i)
                if (feedIds[i] == id) return true;
            return false;
        };
        bool anySolo = false;
        int32_t numReturns = 0;
        for (auto& t : g->tracks) {
            if (t->soloActs()) anySolo = true;
            if (t->type() == TrackType::Return) ++numReturns;
        }
        if (numReturns > kMaxReturns) numReturns = kMaxReturns;
        for (int b = 0; b < numReturns; ++b) // clear send buses for this block (M6-1)
            std::fill_n(returnBus_[b].data(), frames * 2, 0.0f);
        // Phase B/D: clear this block's route-write buffers (post + pre) for active slots.
        // None holds this block's signal yet (#676): every slot, so one claimed mid-block
        // never hands out a Next bus nobody cleared.
        std::fill_n(routeFresh_, kMaxRoutes, false);
        for (int s = 0, n = renderSidechainSlots_.count; s < n; ++s)
            if (renderSidechainSlots_.keys[s].track >= 0) {
                std::fill_n(routeBusNext_[s].data(), frames * 2, 0.0f);
                std::fill_n(routeBusPreNext_[s].data(), frames * 2, 0.0f);
            }

        // Group submix setup: discover Group tracks, their effective (ancestor-folded)
        // mute/solo, and depth. Leaves fold into their parent group's bus (else master);
        // groups are then processed deepest-first so children land before their parent.
        Track* grpT[kMaxGroups];
        int32_t grpId[kMaxGroups], grpParent[kMaxGroups], grpDepth[kMaxGroups];
        bool grpMuteE[kMaxGroups], grpSoloE[kMaxGroups];
        // Cue (specs/089): grpFeedMute is the mute that silences a group's children — a cued
        // group's own mute isn't one (its children keep feeding its Cue tap; the group alone
        // stays out of its parent). Without cued groups it equals grpMuteE.
        bool grpFeedMute[kMaxGroups];
        int numGroups = 0, maxDepth = 0;
        for (auto& tptr : g->tracks) {
            if (tptr->type() != TrackType::Group || numGroups >= kMaxGroups) continue;
            grpT[numGroups] = tptr.get();
            grpId[numGroups] = tptr->id();
            grpParent[numGroups] = tptr->groupId();
            ++numGroups;
        }
        auto slotOf = [&](int32_t id) -> int {
            if (id < 0) return -1;
            for (int i = 0; i < numGroups; ++i)
                if (grpId[i] == id) return i;
            return -1;
        };
        const bool cueOn = cueSeg_ != nullptr;
        for (int i = 0; i < numGroups; ++i) {
            bool m = false, s = false, fm = false;
            int depth = 0;
            for (int32_t a = grpId[i]; a >= 0;) { // walk self + ancestor groups
                int si = slotOf(a);
                if (si < 0) break;
                m |= grpT[si]->off || grpT[si]->mute();
                fm |= grpT[si]->off || (grpT[si]->mute() && !(cueOn && grpT[si]->cue()));
                s |= grpT[si]->heardInSolo();
                ++depth;
                a = grpParent[si];
            }
            grpMuteE[i] = m;
            grpFeedMute[i] = fm;
            grpSoloE[i] = s;
            grpDepth[i] = depth;
            if (depth > maxDepth) maxDepth = depth;
        }
        for (int i = 0; i < numGroups; ++i) std::fill_n(groupBus_[i].data(), frames * 2, 0.0f);
        // A leaf's effective mute/solo folds in any ancestor group's flag.
        auto leafMute = [&](Track& t) {
            if (t.mute()) return true;
            int s = slotOf(t.groupId());
            return s >= 0 && grpFeedMute[s];
        };
        auto leafSolo = [&](Track& t) {
            if (t.heardInSolo()) return true;
            int s = slotOf(t.groupId());
            return s >= 0 && grpSoloE[s];
        };

        // Session vs Arrangement (M5): when the Arrangement isn't active (a session-only jam),
        // tracks with no launched session clip stay silent instead of playing their timeline.
        const bool arrangementActive = arrangementActive_.load(std::memory_order_relaxed);

        prepareSessionMidi(g, frames, blockStart, spb, playing);

        // MIDI pre-pass: each instrument track's post-FX output for this block, so the render
        // below can feed instruments their own notes plus any routed-in source's notes.
        computeBlockMidi(g, frames, blockStart, spb, playing, arrangementActive);
        if (g->hasMidiCaptureMerge) captureRoutedInputs(g, frames, blockStart, spb, playing);
        // Only a device holding a HeldMidiKeyReader wants its key while silent: with none, a
        // silent track's chain is not walked at all (audio-tails-8 in the perf gate).
        const bool silentKeys = heldMidiKeysRead();
        const auto feedSilentMidiKeys = [&](Track& t) {
            if (!silentKeys) return;
            const auto feed = [&](Device& d) {
                const auto key = sidechainSettings(*g, d);
                const int32_t source = key.source;
                d.setRenderedSidechain(source, key.gain, key.mix);
                if (source >= 0 && d.wantsMidiKeyWhenSilent() && !d.bypassed()) feedMidiKey(g, d, source);
            };
            for (auto& d : t.devices)
                if (d && !d->bypassed()) {
                    feed(*d);
                    if (auto* rack = d->asRack()) rack->forEachChildDevice(feed);
                }
        };

        // Pass 1: leaf tracks -> parent group bus (or master), tapping post-fader sends.
        //
        // DSP-heavy eligible leaves render in parallel via pool_ (each
        // into its worker's scratch); a serial accumulate in track order keeps
        // the mix bit-identical (same elementwise ops, same order). Shared
        // writers (record queues are SPSC), hardware monitoring and hosted
        // plugins stay on the verbatim serial path.
        const size_t ntracks = g->tracks.size();
        // Per-track render storage (two halves: dry + post). Falls back to
        // all-serial when undersized (unreachable: sized per graph swap).
        const size_t stride = (size_t)frames * 2;
        const bool parallelOk = rs_->leafBuf.size() >= ntracks * stride * 2 && (uint64_t)frames * 2 <= mixTmp_.size() &&
                                rs_->leafWork.size() >= ntracks;
        if (!parallelOk || rs_->mainReady.size() < ntracks || rs_->mainDispatch.size() < ntracks) return;
        const int32_t capTrackId = freezeCaptureTrackId_.load(std::memory_order_relaxed);
        if (g->mainAudio) {
            const auto& plan = *g->mainAudio;
            for (size_t i = 0; i < ntracks; ++i) {
                rs_->mainOwnSolo[i] = leafSolo(*g->tracks[i]);
                rs_->mainCapture[i] = g->tracks[i]->id() == capTrackId;
            }
            if (capTrackId >= 0)
                for (auto it = plan.order.rbegin(); it != plan.order.rend(); ++it)
                    for (const auto& edge : plan.nodes[*it].edges)
                        if (edge.to < ntracks && rs_->mainCapture[edge.to]) rs_->mainCapture[*it] = 1;
            spreadSolo(plan, ntracks, rs_->mainOwnSolo.data(), rs_->mainSolo.data());
        }
        for (size_t li = 0; li < ntracks; ++li) {
            Track& t = *g->tracks[li];
            LeafWork& w = rs_->leafWork[li];
            w = LeafWork{};
            if (t.type() == TrackType::Return) continue; // return buses run in pass 2
            if (t.type() == TrackType::Group) continue;  // group submixes run in pass 1.5
            w.t = &t;
            if (t.off) { // specs/153: before every reason a silent track still renders
                restOffTrack(t);
                t.stereoFold(0, 0, 0, frames, stereoA);
                continue;
            }
            t.liveHeld->offReleased = false;
            // Freeze (M7): a frozen track plays its captured buffer instead of the live
            // instrument + device chain (sounds only while rolling, like an audio clip).
            const bool frozenActive = t.frozen() && t.frozenBuf;
            // While this track is being frozen, render + capture it regardless of the
            // mixer mute/solo gate (freeze captures the sound the track makes, not the mix)
            // — otherwise a soloed sibling would punch silent gaps into the buffer.
            const bool capturing = (t.id() == capTrackId);
            const bool audible = !leafMute(t) && (!anySolo || (g->mainAudio ? rs_->mainSolo[li] != 0 : leafSolo(t)));
            // Soloing a monitoring (or recording) track must not silence what it listens to.
            const bool feeding = !audible && !leafMute(t) && (feedsMonitor(t.id()) || rs_->mainCapture[li]);
            // A sidechain source keeps rendering for its taps when muted or solo-gated, the way a
            // console's pre-fader send outlives the channel mute: a vocoder's voice track can be
            // muted (or the pad soloed) and still drive the bands. Its post-fader tap is silent
            // while it is muted.
            const bool keying = !audible && trackFeedsRoute(t.id()); // whole track or a part (specs/050)
            const bool postTapMuted = keying && leafMute(t);
            // Input monitoring (Monitor "In"): the track plays its record-input source live
            // in place of its clips — hardware input this segment, or the source track's
            // post-fader tap from the previous one. Master (-1) would feed back: silent.
            const bool monitoring = !frozenActive && !capturing && t.type() == TrackType::Audio && t.monitor();
            // Cue (specs/089): a cued track is heard in Cue before its fader, mute and solo, so a
            // muted or solo-gated one still renders — for the Cue tap only.
            const bool cueing = cueOn && t.cue();

            const bool sessionActive = t.sessionPlayer && !frozenActive && !capturing && !monitoring &&
                                       t.sessionPlayer->playing.load(std::memory_order_relaxed) >= 0;
            // An External MIDI synth is heard through hardware: a track that can't be heard sends it
            // nothing, and going quiet releases what it holds (specs/115 FR-010). Its MIDI still feeds
            // the tracks that take it (the MIDI pre-pass), and a key still renders here.
            if (t.instrument && t.instrument->kind() == ExternalMidi::kKind)
                static_cast<ExternalMidi&>(*t.instrument).setSilenced(!audible);
            if (!audible && !capturing && !feeding && !keying && !cueing) {
                // Silent this block, but a playing slot keeps its place in the loop, so it is
                // in time again when the track is unmuted (and follow actions keep counting).
                if (sessionActive) {
                    // The clip moves on without its note-offs reaching the instrument: release
                    // what it holds, or a note crossed while silent would sound on after unmute.
                    // Once, on going silent: a hosted plug-in queues each release until it renders.
                    if (t.instrument && !t.sessionSilentReleased) {
                        t.instrument->allNotesOff();
                        if (t.liveHeld) t.liveHeld->forgetRouted(); // #504
                    }
                    // Those voices were flushed; an old latching release must not survive the
                    // silent interval and cut a new momentary hold after mute/solo is lifted.
                    t.sessionPlayer->articulationReleases.count = 0;
                    t.sessionSilentReleased = true;
                    t.sessionPlayer->localBeats += frames / spb;
                    session().sessionPostRender(t, frames / spb);
                }
                t.tailQuiet() = -1; // muted: its tail is gone, not saved for the unmute
                if (!frozenActive) feedSilentMidiKeys(t);
                followSilentPedals(g, t);
                t.setMeter(0, 0, 0, 0);
                t.stereoFold(0, 0, 0, frames, stereoA);
                continue;
            }
            t.sessionSilentReleased = false;
            w.audible = audible;
            w.capturing = capturing;
            w.feeding = feeding;
            w.toMix = audible || capturing; // false: render only for the taps
            w.postTapMuted = postTapMuted;
            w.monitoring = monitoring;
            w.cue = cueing;
            w.cueOnly = cueing && !audible && !capturing && !feeding && !keying;
            w.frozenActive = frozenActive;
            w.sessionActive = sessionActive;

            // Render-path selection (same condition chain as the old inline loop).
            if (frozenActive) {
                if (!playing) {
                    t.setMeter(0, 0, 0, 0);
                    t.stereoFold(0, 0, 0, frames, stereoA);
                    continue;
                } // frozen sounds only while rolling
                w.path = LeafPath::Frozen;
            } else if (w.monitoring) {
                w.path = LeafPath::Monitor;
            } else if (sessionActive && t.type() == TrackType::Instrument) {
                w.path = LeafPath::SessionInst;
            } else if (sessionActive && t.type() == TrackType::Audio) {
                w.path = LeafPath::SessionAudio;
            } else if (t.type() == TrackType::Instrument) {
                w.path = LeafPath::Instrument;
            } else if (playing && arrangementActive) {
                w.path = LeafPath::AudioClips;
            } else if ((g->mainAudio && g->mainAudio->nodes[li].incoming) ||
                       (t.tailQuiet() >= 0 && RenderGraphExecutor::hasLiveDevices(t))) {
                w.path = LeafPath::Tail; // its effects ring out on silence (#449)
            } else {
                t.tailQuiet() = -1;
                feedSilentMidiKeys(t);
                t.setMeter(0, 0, 0, 0);
                t.stereoFold(0, 0, 0, frames, stereoA);
                continue;
            } // stopped / session-only audio track, its tail played out: nothing to do

            // Destination: this leaf's parent group's submix bus, else the master mix.
            const int destSlot = slotOf(t.groupId());
            w.dest = destSlot >= 0 ? groupBus_[destSlot].data() : out;
            const int32_t routeSlot = renderRouteSlotForTrack(t.id()); // Phase B: this track is a sidechain source?
            w.route = routeSlot >= 0 ? routeBusNext_[routeSlot].data() : nullptr;
            w.anySend = false; // post-fader send taps (M6-1)
            for (int b = 0; b < numReturns; ++b) {
                w.sends[b] = t.send(b);
                if (w.sends[b] != 0.0f) w.anySend = true;
            }
            w.tapRec = (recSrc > 0 && t.id() == recSrc); // internal resampling source
            // Under a group that is muted but cued (specs/089) the leaf only feeds that group's
            // Cue tap: its sends, sidechain tap and record tap stay as silent as the mute made them.
            if (destSlot >= 0 && grpMuteE[destSlot] && !grpFeedMute[destSlot]) {
                w.anySend = false;
                w.tapRec = false;
                w.postTapMuted = true;
            }
        }

        auto leafKeyNeeds = [&](const Track& t, const LeafWork& w) {
            uint32_t mask = 0;
            auto add = [&](int32_t src, uint64_t part) {
                if (src < 0) return;
                const int32_t s = renderRouteSlotFor(src, part);
                if (s >= 0) mask |= 1u << s;
            };
            auto children = [&](auto&& self, const RackCore& r) -> void { // as feedRackChildKeys hands them out
                r.forEachChildDevice([&](Device& c) {
                    if (!c.bypassed() && !c.asRack()) {
                        auto key = sidechainSettings(*g, c);
                        add(key.source, key.part);
                    }
                });
                r.forEachChildInstrument([&](Instrument& i) {
                    auto key = sidechainSettings(*g, i);
                    add(key.source, key.part);
                    if (auto* nested = i.asRack()) self(self, *nested);
                });
            };
            if (t.instrument && (w.path == LeafPath::Instrument || w.path == LeafPath::SessionInst)) {
                auto key = sidechainSettings(*g, *t.instrument);
                add(key.source, key.part);
                if (auto* r = t.instrument->asRack()) children(children, *r);
            }
            if (!w.frozenActive)
                for (auto& d : t.devices)
                    if (d && !d->bypassed()) {
                        auto key = sidechainSettings(*g, *d);
                        add(key.source, key.part);
                        if (auto* r = d->asRack()) children(children, *r);
                    }
            return mask;
        };
        if (g->mainAudio) {
            const auto& plan = *g->mainAudio;
            // The post half is each track's incoming sum until it runs; afterwards it
            // holds that track's post-FX output. The DAG never writes back to a rendered
            // track. All storage and delay rings were prepared on the message thread.
            for (size_t i = 0; i < ntracks; ++i) {
                std::fill_n(leafBase(i, stride) + stride, stride, 0.0f);
                rs_->mainPending[i] = plan.nodes[i].incomingCount;
                rs_->mainDone[i] = 0;
                rs_->leafWork[i].keyNeeds = leafKeyNeeds(*g->tracks[i], rs_->leafWork[i]);
            }
            const bool offline = !deviceBlock_;
            if (!offline)
                RenderGraphExecutor::prepareHybridLeaves(*this, g, frames, blockStart, capTrackId, recSrc, parallelOk);
            int totalJobs = 0, completedJobs = 0;
            int64_t poolPhaseNs = 0;
            for (size_t i = 0; i < ntracks; ++i) {
                const Track& t = *g->tracks[i];
                LeafWork& w = rs_->leafWork[i];
                const bool group = t.type() == TrackType::Group, bus = group || t.type() == TrackType::Return;
                const int gi = group ? slotOf(t.id()) : -1;
                const bool muted = group ? gi < 0 || grpFeedMute[gi] : t.mute() && !(cueOn && t.cue());
                w.preRendered = bus ? !muted : w.path != LeafPath::Skip; // active for this immutable segment
                w.eligible = w.preRendered && parallelOk && !w.capturing && !w.hybridServed && !w.hybridDropTick &&
                             render_detail::canProcessTrackParallel(t);
                if (w.eligible) ++totalJobs;
            }
            const auto parallel = RenderGraphExecutor::beginParallelSegment(*this, frames, srLaw, totalJobs, offline);
            const auto executorHost = pool_->executorHost();
            auto renderMainNode = [&](size_t li, int wid) {
                Track& t = *g->tracks[li];
                LeafWork& w = rs_->leafWork[li];
                const auto& node = plan.nodes[li];
                const bool bus = t.type() == TrackType::Group || t.type() == TrackType::Return;
                const auto start =
                    !offline ? std::chrono::steady_clock::now() : std::chrono::steady_clock::time_point{};
                w.wid = wid;
                float* pre = leafBase(li, stride);
                float* post = pre + stride;
                if (bus) std::fill_n(pre, stride, 0.0f);
                else {
                    renderLeafDry(t, pre, w, g, frames, blockStart, spb, playing, ti, arrangementActive, li);
                    if (anySolo && !rs_->mainOwnSolo[li] && w.toMix && !w.capturing && !w.feeding && !w.cue)
                        std::fill_n(pre, stride, 0.0f);
                }
                if (node.ownDelay) node.ownDelay->process(pre, frames);
                // Frozen PCM is the captured post-FX sum, including incoming
                // routes. Adding the live sum would print those sources twice.
                if (!w.frozenActive) simd_audio::addStereoScaled(pre, post, 1.0f, 1.0f, frames);
                std::copy_n(pre, stride, post);
                RenderGraphExecutor::processDeviceChain(
                    *this, g, t, post, wid, frames, blockStart, spb, playing, ti, !bus && w.frozenActive);
                if (!offline)
                    w.workNs =
                        std::chrono::duration_cast<std::chrono::nanoseconds>(std::chrono::steady_clock::now() - start)
                            .count();
            };
            for (size_t completed = 0; completed < ntracks;) {
                if (!plan.valid) break;
                size_t fallback = ntracks, readyCount = 0;
                uint32_t freshMask = 0;
                for (int slot = 0, n = renderSidechainSlots_.count; slot < n; ++slot)
                    if (routeFresh_[slot]) freshMask |= 1u << slot;
                // A wave reads only taps published by earlier waves. Feedback keys
                // explicitly read the prior segment; a main/key scheduling conflict
                // falls back to one main-ready node, also using its previous key.
                for (size_t candidate : plan.order) {
                    if (rs_->mainDone[candidate] || rs_->mainPending[candidate] != 0) continue;
                    if (fallback == ntracks) fallback = candidate;
                    const uint32_t previous = renderSidechainSlots_.previousMask(g->tracks[candidate]->id());
                    if ((rs_->leafWork[candidate].keyNeeds & ~previous & ~freshMask) == 0)
                        rs_->mainReady[readyCount++] = candidate;
                }
                if (!readyCount && fallback != ntracks) rs_->mainReady[readyCount++] = fallback;
                if (!readyCount) break;
                int dispatchCount = 0;
                for (size_t i = 0; i < readyCount; ++i) {
                    const size_t li = rs_->mainReady[i];
                    if (rs_->leafWork[li].eligible) {
                        rs_->mainDispatch[static_cast<size_t>(dispatchCount++)] = li;
                        rs_->parIdx[static_cast<size_t>(completedJobs++)] = static_cast<int>(li);
                    }
                }
                {
                    // Reuse the parent's nested rack/voice executor only for a lone
                    // node: concurrent tracks must not contend on its shared SubSlot.
                    const bool allowSub = readyCount == 1 && (offline || rtParallel_) && pool_->workerCount() > 0;
                    const dsp::RenderExecutor::ScopedHost scope(&executorHost, allowSub);
                    if (dispatchCount > 0) {
                        const auto start =
                            !offline ? std::chrono::steady_clock::now() : std::chrono::steady_clock::time_point{};
                        auto job = [&](int wid, int index) {
                            renderMainNode(rs_->mainDispatch[static_cast<size_t>(index)], wid);
                        };
                        if (dispatchCount == 1) job(pool_->workerCount(), 0);
                        else {
                            const int helpers = parallel.helpers <= 0 ? parallel.helpers
                                                                      : std::min(parallel.helpers, dispatchCount - 1);
                            pool_->dispatch(dispatchCount, [&](int wid, int index) { job(wid, index); }, helpers);
                        }
                        if (!offline)
                            poolPhaseNs += std::chrono::duration_cast<std::chrono::nanoseconds>(
                                std::chrono::steady_clock::now() - start)
                                               .count();
                    }
                    for (size_t i = 0; i < readyCount; ++i) {
                        const size_t li = rs_->mainReady[i];
                        const auto& w = rs_->leafWork[li];
                        if (w.preRendered && !w.eligible && !w.hybridServed && !w.hybridDropTick)
                            renderMainNode(li, pool_->workerCount());
                    }
                }
                // Only this serial pass writes merge destinations, route taps, Cue,
                // freeze and recording queues. Reducing in prepared order keeps
                // serial and parallel renders sample-identical.
                for (size_t ready = 0; ready < readyCount; ++ready) {
                    const size_t li = rs_->mainReady[ready];
                    rs_->mainDone[li] = 1;
                    const auto& node = plan.nodes[li];
                    for (const auto& edge : node.edges)
                        if (edge.to < ntracks) --rs_->mainPending[edge.to];
                    Track& t = *g->tracks[li];
                    LeafWork& w = rs_->leafWork[li];
                    const bool group = t.type() == TrackType::Group;
                    const bool ret = t.type() == TrackType::Return;
                    const bool bus = group || ret;
                    const int gi = group ? slotOf(t.id()) : -1;
                    const bool run = w.preRendered;
                    const int routeSlot = renderRouteSlotForTrack(t.id());
                    auto fresh = [&] {
                        // Part taps are populated by their instrument along with its track.
                        for (int slot = 0, n = renderSidechainSlots_.count; slot < n; ++slot)
                            if (renderSidechainSlots_.keys[slot].track == t.id()) routeFresh_[slot] = true;
                    };
                    if (!run) {
                        if (node.ownDelay) {
                            std::fill_n(scratch_.data(), stride, 0.0f);
                            node.ownDelay->process(scratch_.data(), frames);
                        }
                        for (const auto& edge : node.edges)
                            if (edge.delay) {
                                std::fill_n(scratch_.data(), stride, 0.0f);
                                edge.delay->process(scratch_.data(), frames);
                            }
                        fresh();
                        continue;
                    }
                    float* pre = leafBase(li, stride);
                    float* post = pre + stride;
                    const bool tapMuted = bus ? (group ? grpMuteE[gi] : t.mute()) : w.postTapMuted;
                    if (routeSlot >= 0 && !(bus && tapMuted))
                        simd_audio::addStereoScaled(routeBusPreNext_[routeSlot].data(), pre, 1.0f, 1.0f, frames);
                    if (!offline && w.hybridEligible && !w.hybridServed && !w.hybridDropTick && hybrid_)
                        hybrid_->handoffToWorkerAfterRtBlock(li, t.id(), blockStart + frames);
                    if (!bus && w.capturing) {
                        int64_t c = freezeCursor_;
                        for (int32_t f = 0; f < frames && c < freezeCapFrames_; ++f, ++c) {
                            freezeCaptureBuf_[c * 2] = post[f * 2];
                            freezeCaptureBuf_[c * 2 + 1] = post[f * 2 + 1];
                        }
                        freezeCursor_ = c;
                    }
                    if (cueOn && t.cue()) simd_audio::addStereoScaled(cueSeg_, post, 1.0f, 1.0f, frames);
                    const bool cueOnly = bus ? t.mute() : w.cueOnly;
                    const bool toMix = bus ? !cueOnly : w.toMix && !cueOnly;
                    const float vol = t.volume(), pan = std::clamp(t.pan(), -1.0f, 1.0f);
                    if (!renderMixerAutomation(t, mixerClock, post, mixTmp_.data(), frames,
                            {vol, pan, panLawTo_, panLawFrom_, panLawPos_, panLawStep})) {
                        if (group) {
                            // Grouping remains unity at centre, in either pan law.
                            simd_audio::scaleStereo(mixTmp_.data(), post, (pan <= 0 ? 1.0f : 1.0f - pan) * vol,
                                (pan >= 0 ? 1.0f : 1.0f + pan) * vol, frames);
                        } else {
                            const render_detail::PanStage ps(pan, vol, panLawTo_, panLawFrom_, panLawPos_, panLawStep);
                            if (!ps.cross) simd_audio::scaleStereo(mixTmp_.data(), post, ps.to.ll, ps.to.rr, frames);
                            else
                                for (int32_t f = 0; f < frames; ++f)
                                    ps.apply(f, post[f * 2], post[f * 2 + 1], mixTmp_[f * 2], mixTmp_[f * 2 + 1]);
                        }
                    }
                    if (routeSlot >= 0 && !tapMuted && !cueOnly)
                        simd_audio::addStereoScaled(
                            routeBusNext_[routeSlot].data(), mixTmp_.data(), 1.0f, 1.0f, frames);
                    const bool tapRec = recSrc > 0 && t.id() == recSrc && !tapMuted && !cueOnly;
                    int64_t dropped = 0;
                    if (tapRec)
                        for (int32_t f = 0; f < frames; ++f)
                            if (!internalQueue_.push(InputFrame{mixTmp_[f * 2], mixTmp_[f * 2 + 1]})) ++dropped;
                    if (dropped) inputDroppedFrames_.fetch_add(dropped, std::memory_order_relaxed);
                    const auto sendLanes = t.automation.empty() ? render_detail::SendLanes{}
                                                                : render_detail::playingSendLanes(
                                                                      *g, static_cast<int32_t>(li), mixerClock);
                    for (const auto& edge : node.edges) {
                        bool outsideCuedAncestor = false;
                        for (int parent = slotOf(t.groupId()), hops = 0; parent >= 0 && hops < kMaxGroups; ++hops) {
                            if (cueOn && grpT[parent]->mute() && grpT[parent]->cue()) {
                                const bool inside =
                                    edge.to < ntracks && (g->tracks[edge.to]->id() == grpId[parent] ||
                                                             isUnderGroup(*g, *g->tracks[edge.to], grpId[parent]));
                                if (!inside) {
                                    outsideCuedAncestor = true;
                                    break;
                                }
                            }
                            parent = slotOf(grpParent[parent]);
                        }
                        const bool captureEdge = rs_->mainCapture[li] && edge.to < ntracks &&
                                                 rs_->mainCapture[edge.to] && !tapMuted && !cueOnly;
                        const bool emit = (toMix || captureEdge) && !outsideCuedAncestor;
                        const float gain = !emit ? 0.0f : edge.sendBus < 0 ? 1.0f : t.send(edge.sendBus);
                        // Always clock a prepared delay (also at level zero) so reopening a
                        // connection cannot replay audio held from before it was disconnected.
                        const TrackLane* lane =
                            emit && edge.sendBus >= 0 ? sendLanes[static_cast<size_t>(edge.sendBus)] : nullptr;
                        if (lane)
                            render_detail::renderSendLane(
                                *lane, mixerClock, mixTmp_.data(), scratch_.data(), frames, false);
                        else
                            simd_audio::scaleStereo(scratch_.data(), mixTmp_.data(), gain, gain, frames);
                        if (edge.delay) edge.delay->process(scratch_.data(), frames);
                        float* destination = edge.to == ntracks ? out : leafBase(edge.to, stride) + stride;
                        if (emit) simd_audio::addStereoScaled(destination, scratch_.data(), 1.0f, 1.0f, frames);
                    }
                    if (!bus) {
                        if (w.path == LeafPath::Tail && !node.incoming) {
                            auto& quiet = t.tailQuiet();
                            if (simd_audio::peakAbs(post, frames * 2) > kTailFloor) quiet = 0;
                            else
                                quiet += frames;
                            if (quiet > 0) {
                                if (RenderGraphExecutor::canSleepTail(
                                        t, quiet, static_cast<int64_t>(kTailQuietSeconds * srLaw)) ||
                                    quiet >= static_cast<int64_t>(kTailMaxQuietSeconds * srLaw))
                                    quiet = -1;
                            }
                        } else if (node.incoming || w.path == LeafPath::AudioClips ||
                                   w.path == LeafPath::SessionAudio || w.path == LeafPath::Monitor)
                            t.tailQuiet() = 0;
                    }
                    if (toMix && !tapMuted) {
                        float pkL = 0, pkR = 0;
                        double sqL = 0, sqR = 0, sLR = 0;
                        for (int32_t f = 0; f < frames; ++f) {
                            const float l = mixTmp_[f * 2], r = mixTmp_[f * 2 + 1];
                            pkL = std::max(pkL, std::fabs(l));
                            pkR = std::max(pkR, std::fabs(r));
                            sqL += l * (double)l;
                            sqR += r * (double)r;
                            sLR += l * (double)r;
                        }
                        t.stereoFold(sqL, sqR, sLR, frames, stereoA);
                        t.setMeter(pkL, pkR, static_cast<float>(std::sqrt(sqL / frames)),
                            static_cast<float>(std::sqrt(sqR / frames)));
                    } else {
                        t.setMeter(0, 0, 0, 0);
                        t.stereoFold(0, 0, 0, frames, stereoA);
                    }
                    fresh();
                }
                completed += readyCount;
            }
            RenderGraphExecutor::endParallelSegment(*this, parallel, poolPhaseNs, completedJobs);
        }
        RenderGraphExecutor::finalizeRoutingSegment(*this, *g, out, frames, recSrc, panLawStep);
    }
}

} // namespace nota::detail
