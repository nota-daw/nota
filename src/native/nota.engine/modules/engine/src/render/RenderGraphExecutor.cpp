// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// RenderGraphExecutor — parallel wave execution and deterministic bus reduction.

#include "render/RenderGraphExecutor.h"
#include "render/RenderAutomationClock.h"
#include "render/RenderMixerAutomation.h"
#include "render/RenderParameterAutomation.h"
#include "render/RenderGraphContext.h"

#include "model/Track.h"
#include "model/EngineTypes.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/Instrument.h"
#include "nota/devices/racks/RackCore.h"
#include "nota/dsp/rt/AudioSpan.h"
#include "nota/dsp/rt/PlanarStereoBuffer.h"
#include "nota/dsp/rt/RenderExecutor.h"
#include "core/EnginePrelude.h"
#include "core/EngineRuntime.h"
#include "recording/RecordingOps.h"
#include "render/RenderTypes.h"
#include "session/SessionOps.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "render/RenderRoutingPlan.h"

#include <algorithm>
#include <array>
#include <optional>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::detail {

using namespace render_detail;

uint32_t RenderGraphExecutor::collectChainSidechainNeeds(
    const EngineRuntime& eng, const Graph& g, const Track& t, bool includeInstrument, bool includeDevices) {
    uint32_t mask = 0;
    auto add = [&](int32_t src, uint64_t part) {
        if (src < 0) return;
        const int32_t s = eng.renderRouteSlotFor(src, part);
        if (s >= 0 && s < kMaxRoutes) mask |= (uint32_t{1} << s);
    };
    auto walkRackChildren = [&](const RackCore& r) {
        if (!r.hasSidechainChild()) return;
        r.forEachChildDevice([&](Device& c) {
            if (!c.bypassed() && !c.asRack()) {
                const auto key = eng.sidechainSettings(g, c);
                add(key.source, key.part);
            }
        });
        r.forEachChildInstrument([&](Instrument& i) {
            {
                const auto key = eng.sidechainSettings(g, i);
                add(key.source, key.part);
            }
        });
    };
    if (includeInstrument && t.instrument) {
        {
            const auto key = eng.sidechainSettings(g, *t.instrument);
            add(key.source, key.part);
        }
        if (const auto* r = t.instrument->asRack()) walkRackChildren(*r);
    }
    if (includeDevices) {
        for (const auto& d : t.devices)
            if (d && !d->bypassed()) {
                {
                    const auto key = eng.sidechainSettings(g, *d);
                    add(key.source, key.part);
                }
                if (const auto* r = d->asRack()) walkRackChildren(*r);
            }
    }
    return mask;
}

void RenderGraphExecutor::runLeafDeviceList(EngineRuntime& eng, Graph* g, Track& t, float* buf, int32_t wid,
    int32_t frames, double blockStart, double spb, bool playing, const TransportInfo& ti,
    dsp::PlanarStereoBuffer* overridePlanar) {
    // The activity probe runs for a moment after a UI request: an ordinary block never touches its
    // thread-local stamp (perf gate).
    std::optional<RoutingOutputScope> outputScope;
    if (eng.keyActivityBlock_) outputScope.emplace(overridePlanar ? 0 : eng.keyActivityBlock_);
    // Ahead-rendered tracks have no device automation and use their own clock.
    std::optional<RenderParameterAutomation> automation;
    if (!overridePlanar && playing && spb > 0.0 && !t.automation.empty()) {
        const double start = eng.transport_.hasTempoMap() ? eng.transport_.playheadSamples() : blockStart;
        automation.emplace(g, t, automationRenderClock(eng.transport_, start, spb, playing));
    }
    const auto* automationContext = automation ? automation->context() : nullptr;
    const int32_t nd = static_cast<int32_t>(t.devices.size());
    dsp::PlanarStereoBuffer* planar = nullptr;
    if (overridePlanar && overridePlanar->readyFor(frames)) {
        planar = overridePlanar;
    } else if (wid >= 0 && eng.rs_ && static_cast<size_t>(wid) < eng.rs_->workerPlanarCount &&
               eng.rs_->workerPlanar[static_cast<size_t>(wid)].readyFor(frames)) {
        planar = &eng.rs_->workerPlanar[static_cast<size_t>(wid)];
    }

    const auto run = [&](Device& d) {
        eng.feedDeviceKey(g, d, t.id(), frames, overridePlanar == nullptr);
        if (spb > 0.0) d.setTransport(blockStart / spb, spb, playing);
        d.setTransportInfo(ti);
        if (automationContext) d.processWithAutomation(buf, frames, *automationContext, 0);
        else
            d.process(buf, frames);
        if (d.hasSavedKeys()) d.clearSavedKeys();
        if (eng.keyActivityBlock_) RoutingOutputScope::audio(d.outputActivity, buf, frames);
    };
    // One that plays the track's clips is where its sound begins, wherever it stands (specs/155).
    const Device* clipDevice = nullptr;
    if (eng.ara_.used())
        if (auto* d = araPlayingDevice(t); d != nullptr) {
            run(*d);
            clipDevice = d;
        }

    for (int32_t i = 0; i < nd; ++i) {
        auto& d = t.devices[static_cast<size_t>(i)];
        if (!d || d.get() == clipDevice) continue;
        if (d->bypassed()) {
            if (eng.keyActivityBlock_) RoutingOutputScope::audio(d->outputActivity, buf, frames);
            continue;
        }

        if (planar && d->prefersPlanar()) {
            int32_t activePlanar = 0;
            int32_t end = i;
            for (; end < nd; ++end) {
                const auto& cand = t.devices[static_cast<size_t>(end)];
                if (!cand || cand->bypassed() || cand.get() == clipDevice) continue;
                if (!cand->prefersPlanar()) break;
                ++activePlanar;
            }
            if (activePlanar >= 2) {
                planar->deinterleaveFrom(buf, frames);
                const dsp::PlanarAudioSpan span = planar->span(frames);
                for (int32_t k = i; k < end; ++k) {
                    auto& dk = t.devices[static_cast<size_t>(k)];
                    if (!dk || dk.get() == clipDevice) continue;
                    if (dk->bypassed()) {
                        if (eng.keyActivityBlock_)
                            RoutingOutputScope::planar(dk->outputActivity, planar->left(), planar->right(), frames);
                        continue;
                    }
                    eng.feedDeviceKey(g, *dk, t.id(), frames, overridePlanar == nullptr);
                    if (spb > 0.0) dk->setTransport(blockStart / spb, spb, playing);
                    dk->setTransportInfo(ti);
                    if (automationContext) dk->processPlanarWithAutomation(span, frames, *automationContext, 0);
                    else
                        dk->processPlanar(span, frames);
                    if (dk->hasSavedKeys()) dk->clearSavedKeys();
                    if (eng.keyActivityBlock_)
                        RoutingOutputScope::planar(dk->outputActivity, planar->left(), planar->right(), frames);
                }
                planar->interleaveTo(buf, frames);
                i = end - 1;
                continue;
            }
        }

        run(*d);
    }
}

bool RenderGraphExecutor::instrumentHasBlockInput(const MixContext& ctx, const Track& t, size_t trackPos) {
    if (ctx.eng.liveExprCount_ > 0) return true;
    const auto& blockMidiN = ctx.eng.rs_->blockMidiN;
    const auto& blockExprN = ctx.eng.rs_->blockExprN;
    if (trackPos < blockMidiN.size() && blockMidiN[trackPos] > 0) return true;
    if (trackPos < blockExprN.size() && blockExprN[trackPos] > 0) return true;
    if (!midiEffectsIdle(t)) return true;

    const auto& held = t.liveHeld;
    if (t.midiSourceCount() > 0 || (held && held->fanIn.hasSources())) return true;
    if (t.articulationTable && ctx.playing && ctx.arrangementActive && t.instrument &&
        t.instrument->takesArticulations())
        return true;
    return false;
}

bool RenderGraphExecutor::instrumentLeafCanSkip(
    const MixContext& ctx, const Track& t, size_t trackPos, bool capturing) {
    if (capturing || trackRequiresActiveProcessing(t, ctx.anyOpenEditor, ctx.anyNeverSleep)) return false;
    if (t.instrument) {
        if (t.instrument->bypassed()) {
            if (!t.instrument->offSettled.load(std::memory_order_relaxed)) return false;
        } else {
            if (!t.instrument->isIdle() || t.instrument->needsIdleRender()) return false;
            if (t.instrument->acceptsSidechain() && ctx.eng.sidechainSettings(*ctx.g, *t.instrument).source >= 0)
                return false;
        }
    }
    if (chainRest(t) != ChainRest::Settled) return false;
    return !instrumentHasBlockInput(ctx, t, trackPos);
}

void RenderGraphExecutor::initGroupsAndBuses(MixContext& ctx) {
    EngineRuntime& eng = ctx.eng;
    Graph* g = ctx.g;
    const RenderRoutingPlan* plan = ctx.plan;
    const size_t ntracks = g->tracks.size();

    // A reclaimed Graph address can be reused; the publication stamp also invalidates
    // index-to-slot caches when the allocator returns the same pointer for a new graph.
    if (eng.rs_->cachedRouteGraph != g || eng.rs_->cachedRoutingRevision != g->routingRevision.load()) {
        eng.rs_->cachedRouteGraph = g;
        eng.rs_->cachedRoutingRevision = g->routingRevision.load();
        const size_t cap = std::min(ntracks, eng.rs_->trackRouteSlot.size());
        for (size_t i = 0; i < cap; ++i)
            eng.rs_->trackRouteSlot[i] = g->tracks[i] ? eng.renderRouteSlotForTrack(g->tracks[i]->id()) : -1;
    }

    eng.recorder().pullMonitorInput(ctx.frames);
    eng.advanceMonitorLag(ctx.frames);

    const int32_t recSrc = (eng.countInActive_ || !eng.captureGate_.load(std::memory_order_acquire))
                               ? 0
                               : eng.internalRecordSource_.load(std::memory_order_relaxed);
    ctx.recSrc = recSrc;
    const uint32_t capEp = eng.captureEpoch_.load(std::memory_order_acquire);
    if (recSrc != 0) eng.markCaptureEpoch(eng.rtCaptureEpoch_, capEp, /*hardware=*/false);
    if (recSrc > 0) ctx.feedIds[ctx.numFeeds++] = recSrc;

    if (plan) {
        for (int32_t ai : plan->audioTrackIndices()) {
            Track* t = g->tracks[static_cast<size_t>(ai)].get();
            if (t && t->monitorActs() && t->recordInputSource() > 0 && ctx.numFeeds < 16)
                ctx.feedIds[ctx.numFeeds++] = t->recordInputSource();
        }
        ctx.numReturns = plan->returnCount();
        for (const auto& t : g->tracks)
            if (t->soloActs()) {
                ctx.anySolo = true;
                break;
            }
    } else {
        for (const auto& t : g->tracks) {
            if (t->type() == TrackType::Audio && t->monitorActs() && t->recordInputSource() > 0 && ctx.numFeeds < 16)
                ctx.feedIds[ctx.numFeeds++] = t->recordInputSource();
            if (t->soloActs()) ctx.anySolo = true;
            if (t->type() == TrackType::Return) ++ctx.numReturns;
        }
    }
    if (ctx.numReturns > kMaxReturns) ctx.numReturns = kMaxReturns;

    eng.busState_.returns.beginBlock(static_cast<size_t>(ctx.numReturns), ctx.frames,
        [&](size_t b) { std::fill_n(eng.returnBus_[b].data(), ctx.frames * 2, 0.0f); });

    ctx.nRoutes = eng.renderSidechainSlots_.count;
    if (ctx.nRoutes > 0) {
        std::fill_n(eng.routeFresh_, ctx.nRoutes, false);
        for (int s = 0; s < ctx.nRoutes; ++s)
            if (eng.renderSidechainSlots_.keys[static_cast<size_t>(s)].track >= 0) {
                std::fill_n(eng.routeBusNext_[static_cast<size_t>(s)].data(), ctx.frames * 2, 0.0f);
                std::fill_n(eng.routeBusPreNext_[static_cast<size_t>(s)].data(), ctx.frames * 2, 0.0f);
            }
    }

    auto& gw = eng.rs_->groupWork;
    if (plan) {
        ctx.numGroups = std::min<int32_t>(kMaxGroups, plan->groupCount());
        ctx.maxGroupDepth = plan->maxGroupDepth();
        for (int i = 0; i < ctx.numGroups; ++i) {
            const auto& gs = plan->groupSlot(i);
            auto& bw = gw[static_cast<size_t>(i)];
            bw = {};
            bw.track = gs.track;
            bw.trackIndex = gs.trackIndex;
            bw.busIndex = i;
            bw.parentGroupSlot = gs.parentGroupSlot;
            bw.level = gs.depth;
            bool m = false, s = false, fm = false;
            for (int8_t k = 0; k < gs.ancestorCount; ++k) {
                const Track* gt = plan->groupSlot(gs.ancestors[static_cast<size_t>(k)]).track;
                m |= gt->off || gt->mute();
                fm |= gt->off || (gt->mute() && !(ctx.cueOn && gt->cue()));
                s |= gt->heardInSolo();
            }
            bw.mute = m;
            bw.feedMute = fm;
            bw.solo = s;
        }
    } else {
        for (size_t i = 0; i < ntracks; ++i) {
            Track* tptr = g->tracks[i].get();
            if (tptr->type() != TrackType::Group || ctx.numGroups >= kMaxGroups) continue;
            auto& bw = gw[static_cast<size_t>(ctx.numGroups)];
            bw = {};
            bw.track = tptr;
            bw.trackIndex = static_cast<int32_t>(i);
            bw.busIndex = ctx.numGroups;
            ++ctx.numGroups;
        }
        for (int i = 0; i < ctx.numGroups; ++i) {
            auto& bw = gw[static_cast<size_t>(i)];
            bw.parentGroupSlot = ctx.groupSlotOf(bw.track->groupId());
            bool m = false, s = false, fm = false;
            int depth = 0;
            for (int32_t a = bw.track->id(); a >= 0;) {
                const int si = ctx.groupSlotOf(a);
                if (si < 0) break;
                const Track* gt = gw[static_cast<size_t>(si)].track;
                m |= gt->off || gt->mute();
                fm |= gt->off || (gt->mute() && !(ctx.cueOn && gt->cue()));
                s |= gt->heardInSolo();
                ++depth;
                a = gt->groupId();
            }
            bw.mute = m;
            bw.feedMute = fm;
            bw.solo = s;
            bw.level = depth;
            if (depth > ctx.maxGroupDepth) ctx.maxGroupDepth = depth;
        }
    }

    eng.busState_.groups.beginBlock(static_cast<size_t>(ctx.numGroups), ctx.frames,
        [&](size_t i) { std::fill_n(eng.groupBus_[i].data(), ctx.frames * 2, 0.0f); });
}

void RenderGraphExecutor::classifyLeaves(MixContext& ctx, int32_t* slotLeaf, int32_t& outMaxLevel) {
    EngineRuntime& eng = ctx.eng;
    Graph* g = ctx.g;
    const size_t ntracks = g->tracks.size();
    const auto& gw = eng.rs_->groupWork;
    const bool recArmed = eng.recording_.load(std::memory_order_relaxed);
    const size_t stride = static_cast<size_t>(ctx.frames) * 2;
    ctx.parallelOk = eng.rs_->leafBuf.size() >= ntracks * stride * 2 &&
                     static_cast<uint64_t>(ctx.frames) * 2 <= eng.mixTmp_.size() && eng.rs_->leafWork.size() >= ntracks;
    // Latch the solo-inline decision once before classification so runLeafWaves executes inline
    // without touching worker queues even if a sleeping worker wakes between classify and dispatch.
    ctx.soloInline = !ctx.offline && !eng.rtParallel_ && eng.pool_->allAsleep();

    auto leafMute = [&](size_t li, const Track& t) {
        if (t.mute()) return true;
        const int s = ctx.plan ? ctx.plan->leafParentGroupSlot(li) : ctx.groupSlotOf(t.groupId());
        return s >= 0 && gw[static_cast<size_t>(s)].feedMute;
    };
    auto leafSolo = [&](size_t li, const Track& t) {
        if (t.heardInSolo()) return true;
        const int s = ctx.plan ? ctx.plan->leafParentGroupSlot(li) : ctx.groupSlotOf(t.groupId());
        return s >= 0 && gw[static_cast<size_t>(s)].solo;
    };
    // Only a device holding a HeldMidiKeyReader wants its key while silent: with none, a
    // silent track's chain is not walked at all (audio-tails-8 in the perf gate).
    const bool silentKeys = heldMidiKeysRead();
    auto feedSilentMidiKeys = [&](Track& t) {
        if (!silentKeys) return;
        const auto feed = [&](Device& d) {
            const auto key = eng.sidechainSettings(*g, d);
            const int32_t source = key.source;
            d.setRenderedSidechain(source, key.gain, key.mix);
            if (source >= 0 && d.wantsMidiKeyWhenSilent() && !d.bypassed()) eng.feedMidiKey(g, d, source);
        };
        for (auto& d : t.devices)
            if (d && !d->bypassed()) {
                feed(*d);
                if (auto* rack = d->asRack(); rack && rack->hasSidechainChild()) rack->forEachChildDevice(feed);
            }
    };

    for (size_t li = 0; li < ntracks; ++li) {
        Track& t = *g->tracks[li];
        LeafWork& w = eng.rs_->leafWork[li];
        auto markSkipped = [&] {
            w.t = nullptr;
            w.path = LeafPath::Skip;
            w.level = 0;
            w.keyNeeds = 0;
            w.preRendered = false;
            w.hybridEligible = false;
            w.hybridServed = false;
            w.hybridDropTick = false;
        };
        if (t.type() == TrackType::Return || t.type() == TrackType::Group) {
            markSkipped();
            continue;
        }
        if (t.off) { // specs/153: before every reason a silent track still renders
            eng.restOffTrack(t);
            t.stereoFold(0, 0, 0, ctx.frames, ctx.stereoA);
            ctx.markFresh(t.id());
            markSkipped();
            continue;
        }
        t.liveHeld->offReleased = false;

        const bool frozenActive = t.frozen() && t.frozenBuf;
        const bool capturing = (t.id() == ctx.capTrackId);
        // Internal track-recording source: its leaf feeds internalQueue_ every block, silent
        // ones included, or the take loses the skipped frames and everything lands early.
        const bool recSource = (ctx.recSrc > 0 && t.id() == ctx.recSrc);
        const bool audible = !leafMute(li, t) && (!ctx.anySolo || leafSolo(li, t));
        const bool feeding = !audible && !leafMute(li, t) && ctx.feedsMonitor(t.id());
        const bool keying = !audible && eng.trackFeedsRoute(t.id());
        const bool postTapMuted = keying && leafMute(li, t);
        const bool monitoring = !frozenActive && !capturing && t.type() == TrackType::Audio && t.monitor();
        const bool cueing = ctx.cueOn && t.cue();

        bool sessionActive = false;
        if (auto& sp = t.sessionPlayer) {
            sessionActive =
                !frozenActive && !capturing && !monitoring && sp->playing.load(std::memory_order_relaxed) >= 0;
        }
        const bool keepEditorAlive = !frozenActive && trackHasOpenEditor(t, ctx.anyOpenEditor);
        // An External MIDI synth is heard through hardware: a track that can't be heard sends it
        // nothing, and going quiet releases what it holds (specs/115 FR-010). Its MIDI still feeds
        // the tracks that take it (the MIDI pre-pass), and a key still renders here.
        if (t.instrument && t.instrument->kind() == ExternalMidi::kKind)
            static_cast<ExternalMidi&>(*t.instrument).setSilenced(!audible);
        if (!audible && !capturing && !feeding && !keying && !cueing && !keepEditorAlive && !recSource) {
            if (sessionActive) {
                if (t.instrument && !t.sessionSilentReleased) {
                    t.instrument->allNotesOff();
                    if (t.liveHeld) t.liveHeld->forgetRouted();
                }
                t.sessionPlayer->articulationReleases.count = 0;
                t.sessionSilentReleased = true;
                t.sessionPlayer->localBeats += ctx.frames / ctx.spb;
                eng.session().sessionPostRender(t, ctx.frames / ctx.spb);
            }
            t.tailQuiet() = -1;
            if (!frozenActive) feedSilentMidiKeys(t);
            eng.followSilentPedals(g, t);
            t.setMeter(0, 0, 0, 0);
            t.stereoFold(0, 0, 0, ctx.frames, ctx.stereoA);
            markSkipped();
            continue;
        }

        t.sessionSilentReleased = false;
        LeafPath path = LeafPath::Skip;
        if (frozenActive) {
            if (!ctx.playing) {
                t.setMeter(0, 0, 0, 0);
                t.stereoFold(0, 0, 0, ctx.frames, ctx.stereoA);
                markSkipped();
                continue;
            }
            path = LeafPath::Frozen;
        } else if (monitoring) {
            path = LeafPath::Monitor;
        } else if (sessionActive && t.type() == TrackType::Instrument) {
            path = LeafPath::SessionInst;
        } else if (sessionActive && t.type() == TrackType::Audio) {
            path = LeafPath::SessionAudio;
        } else if (t.type() == TrackType::Instrument) {
            if (instrumentLeafCanSkip(ctx, t, li, capturing || recSource)) {
                t.tailQuiet() = -1;
                feedSilentMidiKeys(t);
                t.setMeter(0, 0, 0, 0);
                t.stereoFold(0, 0, 0, ctx.frames, ctx.stereoA);
                markSkipped();
                continue;
            }
            path = LeafPath::Instrument;
        } else if (ctx.playing && ctx.arrangementActive) {
            path = LeafPath::AudioClips;
        } else if (trackRequiresActiveProcessing(t, ctx.anyOpenEditor, ctx.anyNeverSleep) ||
                   (t.tailQuiet() >= 0 && hasLiveDevice(t))) {
            path = LeafPath::Tail;
        } else {
            t.tailQuiet() = -1;
            feedSilentMidiKeys(t);
            t.setMeter(0, 0, 0, 0);
            t.stereoFold(0, 0, 0, ctx.frames, ctx.stereoA);
            markSkipped();
            continue;
        }

        w.t = &t;
        w.path = path;
        w.audible = audible;
        w.capturing = capturing;
        w.feeding = feeding;
        w.toMix = audible || capturing;
        w.monitoring = monitoring;
        w.frozenActive = frozenActive;
        w.sessionActive = sessionActive;
        w.cue = cueing;
        w.cueOnly = cueing && !audible && !capturing && !feeding && !keying;
        w.postTapMuted = postTapMuted;
        w.wid = -1;
        w.workNs = 0;
        w.keyNeeds = 0;
        w.level = 0;
        w.preRendered = false;
        w.tapsDone = false;
        w.copyPost = true;
        w.drySilent = false;
        w.postSilent = false;
        w.hybridEligible = false;
        w.hybridServed = false;
        w.hybridDropTick = false;
        w.vol = 1.0f;
        w.pan = 0.0f;

        const int destSlot = ctx.plan ? ctx.plan->leafParentGroupSlot(li) : ctx.groupSlotOf(t.groupId());
        w.destSlot = static_cast<int8_t>(destSlot);
        w.dest = destSlot >= 0 ? eng.groupBus_[static_cast<size_t>(destSlot)].data() : ctx.out;
        const int32_t routeSlot = (audible || keying || feeding) ? ctx.cachedRouteSlot(li, t.id()) : -1;
        w.route = routeSlot >= 0 ? eng.routeBusNext_[static_cast<size_t>(routeSlot)].data() : nullptr;
        w.anySend = false;
        const int nRet = std::min(ctx.numReturns, kMaxReturns);
        w.sendLanes = {};
        if (!t.automation.empty())
            w.sendLanes = render_detail::playingSendLanes(*ctx.g, static_cast<int32_t>(li), ctx.automationClock);
        for (int b = 0; b < nRet; ++b) {
            w.sends[b] = t.send(b);
            if (w.sends[b] != 0.0f || w.sendLanes[static_cast<size_t>(b)]) w.anySend = true;
        }
        w.tapRec = recSource;
        if (destSlot >= 0 && gw[static_cast<size_t>(destSlot)].mute && !gw[static_cast<size_t>(destSlot)].feedMute) {
            w.anySend = false;
            w.tapRec = false;
            w.postTapMuted = true;
        }

        bool eligible = ctx.parallelOk;
        const int32_t srcId = t.midiFromTrackId();
        if (srcId >= 0 && eng.midiLaneOfRt(t.id()) >= 0 && (ctx.playing || eng.countInActive_) && recArmed &&
            ctx.spb > 0.0)
            eligible = false;
        if (srcId >= 0 && t.armed()) eligible = false;
        if (eligible && !ctx.soloInline && !canProcessTrackParallel(t)) eligible = false;
        w.eligible = eligible;
    }

    outMaxLevel = 0;
    if (ctx.nRoutes > 0) {
        for (int s = 0; s < ctx.nRoutes; ++s) slotLeaf[s] = -1;
        for (size_t li = 0; li < ntracks; ++li) {
            LeafWork& w = eng.rs_->leafWork[li];
            if (!w.t || w.path == LeafPath::Skip) continue;
            for (int s = 0; s < ctx.nRoutes; ++s)
                if (eng.renderSidechainSlots_.keys[s].track == w.t->id()) slotLeaf[s] = static_cast<int>(li);
        }
        if (ctx.parallelOk) {
            if (ctx.plan) {
                for (int32_t si : ctx.plan->sidechainConsumerLeaves()) {
                    LeafWork& w = eng.rs_->leafWork[static_cast<size_t>(si)];
                    if (w.t && w.path != LeafPath::Skip) {
                        const bool inst = w.path == LeafPath::Instrument || w.path == LeafPath::SessionInst;
                        w.keyNeeds = collectChainSidechainNeeds(eng, *ctx.g, *w.t, inst, !w.frozenActive);
                    }
                }
            } else {
                for (size_t li = 0; li < ntracks; ++li) {
                    LeafWork& w = eng.rs_->leafWork[li];
                    if (w.t && w.path != LeafPath::Skip) {
                        const bool inst = w.path == LeafPath::Instrument || w.path == LeafPath::SessionInst;
                        w.keyNeeds = collectChainSidechainNeeds(eng, *ctx.g, *w.t, inst, !w.frozenActive);
                    }
                }
            }
            for (int pass = 0; pass < kMaxKeyLevels; ++pass) {
                bool changed = false;
                for (size_t li = 0; li < ntracks; ++li) {
                    LeafWork& w = eng.rs_->leafWork[li];
                    if (w.keyNeeds == 0) continue;
                    for (int s = 0; s < ctx.nRoutes; ++s) {
                        const int p = slotLeaf[s];
                        if (!((w.keyNeeds >> s) & 1u) || p < 0 || p == static_cast<int>(li)) continue;
                        const int nl = eng.rs_->leafWork[static_cast<size_t>(p)].level + 1;
                        if (nl > w.level && nl <= kMaxKeyLevels) {
                            w.level = nl;
                            changed = true;
                        }
                    }
                }
                if (!changed) break;
            }
            for (size_t li = 0; li < ntracks; ++li) outMaxLevel = std::max(outMaxLevel, eng.rs_->leafWork[li].level);
        }
    }

    if (!ctx.offline)
        prepareHybridLeaves(eng, ctx.g, ctx.frames, ctx.blockStart, ctx.capTrackId, ctx.recSrc, ctx.parallelOk);
}

void RenderGraphExecutor::processDeviceChain(EngineRuntime& eng, Graph* g, Track& t, float* buf, int32_t wid,
    int32_t frames, double blockStart, double spb, bool playing, const TransportInfo& ti, bool frozenActive,
    dsp::PlanarStereoBuffer* overridePlanar) {
    if (!overridePlanar && !frozenActive && eng.keyActivityBlock_ && t.type() != TrackType::Instrument)
        t.liveHeld->routingInputActivity.observeAudio(eng.keyActivityBlock_, simd_audio::peakAbs(buf, frames * 2));
    if (!frozenActive && !t.devices.empty())
        runLeafDeviceList(eng, g, t, buf, wid, frames, blockStart, spb, playing, ti, overridePlanar);
    if (!g->mainAudio && !frozenActive && t.pdc && !t.pdc->isIdle()) t.pdc->process(buf, frames);
}

void RenderGraphExecutor::mixGraph(EngineRuntime& eng, Graph* g, float* out, int32_t frames, double blockStart,
    double elapsedStart, bool playing, double spb) {
    if (eng.panLawSnap_.exchange(false, std::memory_order_acq_rel)) {
        eng.panLawFrom_ = eng.panLawTo_ = g->panLaw;
        eng.panLawPos_ = 1.0f;
    } else if (g->panLaw != eng.panLawTo_) {
        if (eng.panLawPos_ < 1.0f && g->panLaw == eng.panLawFrom_) {
            std::swap(eng.panLawFrom_, eng.panLawTo_);
            eng.panLawPos_ = 1.0f - eng.panLawPos_;
        } else {
            eng.panLawFrom_ = eng.panLawTo_;
            eng.panLawTo_ = g->panLaw;
            eng.panLawPos_ = 0.0f;
        }
    }

    const double srLaw = eng.transport_.sampleRate() > 0 ? eng.transport_.sampleRate() : 44100.0;
    const auto clock = automationRenderClock(eng.transport_, elapsedStart, spb, playing);
    if (eng.hybrid_ && eng.deviceBlock_) beginHybridSegment(eng, g, frames, blockStart, spb, srLaw, playing);
    if (spb > 0.0) {
        if (g->hasAutomation) eng.automation().applyAutomation(g, blockStart / spb, (blockStart + frames) / spb);
        if (g->hasModulators || g->hasCvLinks)
            eng.automation().renderModulation(g, blockStart / spb, elapsedStart, frames, srLaw);
    }

    MixContext ctx{eng};
    ctx.g = g;
    ctx.plan = g->routingPlan.get();
    ctx.out = out;
    ctx.frames = frames;
    ctx.blockStart = blockStart;
    ctx.playing = playing;
    ctx.spb = spb;
    if (g->hasAutomation) ctx.automationClock = clock;
    ctx.sr = srLaw;
    ctx.cueOn = eng.cueSeg_ != nullptr;
    ctx.arrangementActive = eng.arrangementActive_.load(std::memory_order_relaxed);
    ctx.offline = !eng.deviceBlock_;
    ctx.anyOpenEditor = dsp::anyOpenPluginEditor();
    ctx.anyNeverSleep = dsp::anyNeverSleepDevice();
    ctx.stereoA = eng.cachedStereoBlockStep(frames, srLaw);
    ctx.panLawStep = static_cast<float>(1.0 / (0.010 * srLaw));
    ctx.capTrackId = eng.freezeCaptureTrackId_.load(std::memory_order_relaxed);
    ctx.ti = eng.transport_.transportInfo(eng.transport_.hasTempoMap() ? eng.transport_.playheadSamples() : blockStart);
    ctx.execHost = eng.pool_->executorHost();

    initGroupsAndBuses(ctx);
    eng.prepareSessionMidi(g, frames, blockStart, spb, playing);
    eng.computeBlockMidi(g, frames, blockStart, spb, playing, ctx.arrangementActive);
    if (g->hasMidiCaptureMerge) eng.captureRoutedInputs(g, frames, blockStart, spb, playing);

    int32_t slotLeaf[kMaxRoutes];
    int32_t maxLevel = 0;
    classifyLeaves(ctx, slotLeaf, maxLevel);
    // A lone offline leaf has no sibling tracks to parallelize against; skipping the
    // wave scratch avoids an 8 KB pre/post copy while sub-parallelism still fans out.
    if (ctx.offline && g->tracks.size() == 1 && maxLevel == 0) ctx.parallelOk = false;
    if (ctx.parallelOk) runLeafWaves(ctx, slotLeaf, maxLevel);
    reduceLeavesAndMeterInputs(ctx, slotLeaf);
    runGroupWaves(ctx);
    runReturnWaves(ctx);
    finalizeMixBlock(ctx);
}

void RenderGraphExecutor::beginHybridSegment(
    EngineRuntime& eng, Graph* g, int32_t frames, double blockStart, double spb, double sampleRate, bool playing) {
    if (eng.hybrid_ && eng.deviceBlock_) {
        const bool hybridPool = eng.pool_ && eng.pool_->workerCount() > 0;
        eng.hybrid_->beginRtBlock(g, blockStart, frames, spb, sampleRate,
            playing && eng.arrangementActive_.load(std::memory_order_relaxed) && !eng.countInActive_,
            eng.transport_.isLooping(), eng.transport_.loopStartSamples(), eng.transport_.loopEndSamples(), hybridPool);
    }
}
// Shared segment publication for the default and explicit-main DAGs (specs/115): the internal
// capture, previous-block taps, sidechain bus swap and pan-law progress, in one place.
void RenderGraphExecutor::finalizeRoutingSegment(
    EngineRuntime& eng, const Graph& g, float* out, int32_t frames, int32_t recordSource, float panLawStep) {
    if (recordSource == -1) {
        int64_t recDropped = 0;
        for (int32_t i = 0; i < frames; ++i)
            if (!eng.internalQueue_.push(InputFrame{out[i * 2], out[i * 2 + 1]})) ++recDropped;
        if (recDropped) eng.inputDroppedFrames_.fetch_add(recDropped, std::memory_order_relaxed);
    } else if (recordSource > 0) {
        // A take of a track that is off records silence, not nothing (specs/153): frames left out
        // would land the rest of the take early.
        for (const auto& t : g.tracks)
            if (t->id() == recordSource && t->off) {
                int64_t recDropped = 0;
                for (int32_t i = 0; i < frames; ++i)
                    if (!eng.internalQueue_.push(InputFrame{0.0f, 0.0f})) ++recDropped;
                if (recDropped) eng.inputDroppedFrames_.fetch_add(recDropped, std::memory_order_relaxed);
                break;
            }
    }

    eng.publishTrackTapRings(frames);
    for (int s = 0, n = eng.renderSidechainSlots_.count; s < n; ++s)
        if (eng.renderSidechainSlots_.keys[static_cast<size_t>(s)].track >= 0) {
            eng.routeBus_[static_cast<size_t>(s)].swap(eng.routeBusNext_[static_cast<size_t>(s)]);
            eng.routeBusPre_[static_cast<size_t>(s)].swap(eng.routeBusPreNext_[static_cast<size_t>(s)]);
        }

    if (eng.panLawPos_ < 1.0f)
        eng.panLawPos_ = std::min(1.0f, eng.panLawPos_ + panLawStep * static_cast<float>(frames));
}

// Hybrid buffering for this segment's leaves: which take a pre-rendered chunk, which run live.
// A leaf with incoming main audio, or on a capture path, always runs live (specs/115).
void RenderGraphExecutor::prepareHybridLeaves(EngineRuntime& eng, Graph* g, int32_t frames, double blockStart,
    int32_t captureTrack, int32_t recordSource, bool buffersReady) {
    const size_t ntracks = g->tracks.size(), stride = static_cast<size_t>(frames) * 2;
    if (!eng.hybrid_ || !eng.hybrid_->beginRtActive()) return;
    int32_t liveCount = 0;
    int32_t antCount = 0;
    for (size_t li = 0; li < ntracks; ++li) {
        LeafWork& w = eng.rs_->leafWork[li];
        const Track* tr = g->tracks[li].get();
        if (!tr || tr->type() == TrackType::Group || tr->type() == TrackType::Return) continue;
        if (!w.t || w.path == LeafPath::Skip) {
            ++liveCount;
            eng.hybrid_->reclaimOwnershipRt(li, tr->id());
            continue;
        }
        const bool canAnt =
            (w.path == LeafPath::AudioClips || w.path == LeafPath::Instrument || w.path == LeafPath::Frozen);
        const bool feedsKey = eng.trackFeedsRoute(w.t->id());
        bool feedsMidiKey = false;
        for (const auto& other : g->tracks) {
            if (other && other->hasMidiSource(w.t->id())) {
                feedsMidiKey = true;
                break;
            }
        }
        const bool incoming = g->mainAudio && g->mainAudio->nodes[li].incoming && !w.frozenActive;
        const bool capturingPath = g->mainAudio && eng.rs_->mainCapture[li];
        if (canAnt && !incoming && !capturingPath &&
            eng.hybrid_->isTrackAnticipativeEligible(
                *g, *w.t, captureTrack, recordSource, w.keyNeeds, feedsKey || feedsMidiKey)) {
            w.hybridEligible = true;
            ++antCount;
            if (buffersReady) {
                float* base = eng.leafBase(li, stride);
                bool dropTick = false;
                if (eng.hybrid_->tryConsumePreRendered(li, w.t->id(), blockStart, frames, base + stride, dropTick)) {
                    w.hybridServed = true;
                    w.preRendered = true;
                    w.eligible = false;
                    std::copy_n(base + stride, stride, base);
                } else if (dropTick) {
                    eng.hybrid_->noteDropRt();
                    w.hybridDropTick = true;
                    w.preRendered = true;
                    w.eligible = false;
                    std::fill_n(base, stride * 2, 0.0f);
                }
            }
        } else {
            ++liveCount;
            if (!eng.hybrid_->reclaimOwnershipRt(li, w.t->id()) && buffersReady) {
                // Never run a live processor concurrently with an in-flight
                // anticipative chunk. Reclaim is nonblocking on the callback.
                eng.hybrid_->noteDropRt();
                w.hybridDropTick = true;
                w.preRendered = true;
                w.eligible = false;
                std::fill_n(eng.leafBase(li, stride), stride * 2, 0.0f);
            }
        }
    }
    eng.hybrid_->setTrackCountsRt(liveCount, antCount);
}

// The parallel render pool's sizing for one segment of `jobs` independent leaves (the explicit
// main DAG, specs/115): the same rules runLeafWaves applies to its waves.
RenderGraphExecutor::ParallelSegment RenderGraphExecutor::beginParallelSegment(
    EngineRuntime& eng, int32_t frames, double sampleRate, int jobs, bool offline) {
    const double periodNs = 1e9 * frames / std::max(1.0, sampleRate);
    const double roomNs = std::max(0.25 * periodNs, periodNs - eng.serialNs_);
    int helpers = -1;
    if (!offline) {
        helpers = 0;
        if (eng.rtParallel_ && (eng.rtParallelLeftNs_ -= periodNs) <= 0) {
            if (static_cast<double>(eng.parWorkNs_) <= roomNs * kRtExitHysteresis) {
                eng.rtParallel_ = false;
                // Cap seeded solo work below roomNs so the probe window can measure solo cost before re-tripping.
                eng.leafWorkNs_ = std::min(eng.parWorkNs_, static_cast<int64_t>(roomNs * 0.85));
                eng.rtOverBudgetStreak_ = 0;
                eng.rtProbeLeftNs_ = kRtProbeSeconds * 1e9;
            } else {
                eng.rtParallelLeftNs_ = eng.rtHoldNs_;
            }
        }
        if (eng.rtParallel_) {
            const double work = static_cast<double>(std::max(eng.leafWorkNs_, eng.sizeWorkNs_));
            const double target = kRtSizeLoad * roomNs;
            int threads = static_cast<int>(std::ceil(work / target));
            const double peak = std::min(work, static_cast<double>(eng.leafPeakNs_));
            if (peak > 0.0) {
                const int available = std::min(jobs, eng.pool_->workerCount() + 1);
                if (peak < target) {
                    const double needed = std::ceil((work - peak) / (target - peak));
                    threads = std::max(threads, static_cast<int>(std::min(static_cast<double>(available), needed)));
                } else {
                    threads = std::max(threads, available);
                }
            }
            if (jobs <= eng.pool_->workerCount() + 1 && static_cast<double>(eng.parWorkNs_) > jobs * target * 0.5)
                threads = jobs;
            helpers = std::clamp(threads - 1, 1, std::max(1, jobs - 1));
            eng.phaseLanes_ = std::max(eng.phaseLanes_, helpers + 1);
        }
    }
    return {offline, frames, sampleRate, roomNs, helpers};
}

void RenderGraphExecutor::endParallelSegment(
    EngineRuntime& eng, const ParallelSegment& segment, int64_t phaseNs, int jobs) {
    if (segment.offline || jobs <= 0) return;
    const double roomNs = segment.roomNs;
    int64_t work = 0;
    int64_t peak = 0;
    bool alone = true;
    for (int j = 0; j < jobs; ++j) {
        const LeafWork& w = eng.rs_->leafWork[static_cast<size_t>(eng.rs_->parIdx[static_cast<size_t>(j)])];
        work += w.workNs;
        peak = std::max(peak, w.workNs);
        alone = alone && w.wid == eng.pool_->workerCount();
    }
    eng.leafPeakNs_ += (peak - eng.leafPeakNs_) / 16;
    eng.phaseNs_ += static_cast<double>(phaseNs);
    if (eng.rtParallel_) {
        eng.parWorkNs_ += (work - eng.parWorkNs_) / 16;
        return;
    }
    if (alone) {
        // Clamp isolated preemption spikes so 1-2 stalled blocks don't poison solo EWMA above roomNs.
        const int64_t cappedWork = std::min<int64_t>(work, static_cast<int64_t>(1.25 * roomNs));
        eng.leafWorkNs_ += (cappedWork - eng.leafWorkNs_) / 16;
        eng.rtOverBudgetStreak_ = static_cast<double>(work) > roomNs ? eng.rtOverBudgetStreak_ + 1 : 0;
    }
    const bool overBudget = static_cast<double>(work) > roomNs;
    const bool probeMissed =
        eng.rtProbeLeftNs_ > 0 &&
        (eng.rtOverBudgetStreak_ >= 2 || (overBudget && static_cast<double>(eng.leafWorkNs_) >= roomNs * 0.90));
    const bool streakTrip = eng.rtOverBudgetStreak_ >= 4 ||
                            (eng.rtOverBudgetStreak_ >= 3 && static_cast<double>(eng.leafWorkNs_) >= roomNs * 0.90);
    if (probeMissed || streakTrip || (alone && static_cast<double>(eng.leafWorkNs_) > roomNs)) {
        if (probeMissed) eng.rtHoldNs_ = std::min(2.0 * eng.rtHoldNs_, kRtMaxHoldSeconds * 1e9);
        eng.rtParallel_ = true;
        eng.rtParallelLeftNs_ = eng.rtHoldNs_;
        eng.rtProbeLeftNs_ = 0;
        eng.rtOverBudgetStreak_ = 0;
        const int64_t seedWork = std::max(eng.leafWorkNs_, std::min<int64_t>(work, static_cast<int64_t>(4.0 * roomNs)));
        eng.parWorkNs_ = seedWork;
        eng.sizeWorkNs_ = seedWork;
        eng.overrunShare_ = 0.0;
    } else if (eng.rtProbeLeftNs_ > 0 &&
               (eng.rtProbeLeftNs_ -= segment.frames / std::max(1.0, segment.sampleRate) * 1e9) <= 0) {
        eng.rtHoldNs_ = kRtHoldSeconds * 1e9;
    }
}

bool RenderGraphExecutor::hasLiveDevices(const Track& track) {
    return render_detail::hasLiveDevice(track);
}
bool RenderGraphExecutor::canSleepTail(const Track& track, int64_t quiet, int64_t threshold) {
    if (render_detail::trackRequiresActiveProcessing(track)) return false;
    const auto rest = render_detail::chainRest(track);
    return rest == render_detail::ChainRest::Settled ||
           (rest == render_detail::ChainRest::Opaque && quiet >= threshold);
}

} // namespace nota::detail
