// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Engine — realtime render core: poll, block render, offline bounce, command/live-MIDI drain, per-track raw renderers, mixer processBlock, metronome & test tone. RT-hot; do not add allocations.

#include "Engine.h"
#include "ArticulationSchedule.h"
#include "RenderGraphExecutor.h"
#include "RenderRoutingPlan.h"
#include "TempoMap.h"
#include "TimelineIndex.h"
#include "dsp/core/AudioBufferView.h"
#include "dsp/core/RenderExecutor.h"
#include "dsp/core/ScopedNoDenormals.h"
#include "dsp/math/SimdAudio.h"
#include "devices/racks/DrumRack.h"
#include "devices/racks/MidiRack.h"
#include "ParamResolve.h"
#include "devices/racks/RackDevice.h"
#include "devices/racks/RackInstrument.h"
#include "bridge/PluginHostBridge.h"
#include "media/WarpStream.h"

#include <algorithm>
#include <array>
#include <bit>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <limits>

namespace nota {

namespace {
using render_detail::kTwoPi;
constexpr float kToneGain = 0.2f;
constexpr float kMetroGain = 0.5f;

// The master pan stage (specs/099): the project pan law with centre at unity (0 dB) — the
// track gains scaled by √2 — and no channel ever boosted above its input, so centre is
// bit-exact pass-through and a full pan never adds level.
inline render_detail::PanGains masterPanGains(float pan, PanLaw law) {
    if (pan == 0.0f) return {1.0f, 0.0f, 0.0f, 1.0f};
    render_detail::PanGains k = render_detail::computePanGains(pan, 1.0f, law);
    constexpr float kRoot2 = 1.41421356f;
    k = {std::min(1.0f, k.ll * kRoot2), k.lr * kRoot2, k.rl * kRoot2, std::min(1.0f, k.rr * kRoot2)};
    return k;
}

}  // namespace (reopened below)

// Master pan over one chunk (specs/099): gains ramp linearly from the last chunk's, so a
// pan change never steps; centre with nothing to ramp is skipped (bit-exact pass-through).
// After a seek, a start or a loop wrap (an export starts with one) masterPanSnap first sets
// the gains for where the playhead landed: there is nothing continuous to ramp from.
void Engine::masterPanSnap(float pan, PanLaw law) {
    const render_detail::PanGains g = masterPanGains(pan, law);
    masterPanG_[0] = g.ll, masterPanG_[1] = g.lr, masterPanG_[2] = g.rl, masterPanG_[3] = g.rr;
}

void Engine::masterPanStage(float* out, int32_t n, float pan, PanLaw law) {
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

namespace {

// Sort note events by sample offset; at ties, note-offs before note-ons so a
// same-block same-pitch retrigger releases the old voice before the new one.
inline bool midiEvLess(const MidiEv& a, const MidiEv& b) {
    return a.off < b.off || (a.off == b.off && !a.on && b.on);
}

// The engine's sustain pedal (#99) for an instrument without a damper of its own: while the
// pedal is down a released key's note-off waits in inst.pedalHeld; the pedal coming up sends
// them all, and striking a held key again releases it right before the new note-on.
inline bool pedalHolds(const Instrument& inst, int32_t pitch) {
    return pitch >= 0 && pitch < 128 && ((inst.pedalHeld[pitch >> 6].load(std::memory_order_relaxed) >> (pitch & 63)) & 1u);
}
// A note-off the pedal held, sent now with the release velocity its key-up carried.
inline void sendHeldNoteOff(Instrument& inst, int32_t pitch) {
    const uint8_t rv = inst.pedalRelVel[pitch].exchange(0, std::memory_order_relaxed);
    if (rv > 0) inst.noteOffVelocity(pitch, static_cast<float>(rv) / 127.0f);
    else
        inst.noteOff(pitch);
}
inline void sendNoteOn(Instrument& inst, int32_t pitch, float vel) {
    if (pedalHolds(inst, pitch)) {
        auto& h = inst.pedalHeld[pitch >> 6];
        h.store(h.load(std::memory_order_relaxed) & ~(uint64_t{1} << (pitch & 63)), std::memory_order_relaxed);
        sendHeldNoteOff(inst, pitch);
    }
    inst.noteOn(pitch, vel);
}
inline void sendNoteOff(Instrument& inst, int32_t pitch, float releaseVel = 0.0f) {
    if (inst.pedalDown.load(std::memory_order_relaxed) && pitch >= 0 && pitch < 128 && !inst.handlesSustain()) {
        auto& h = inst.pedalHeld[pitch >> 6];
        h.store(h.load(std::memory_order_relaxed) | (uint64_t{1} << (pitch & 63)), std::memory_order_relaxed);
        const long rv = std::lround(std::clamp(releaseVel, 0.0f, 1.0f) * 127.0f);
        inst.pedalRelVel[pitch].store(static_cast<uint8_t>(releaseVel > 0.0f ? std::max(1L, rv) : 0L), std::memory_order_relaxed);
        return;
    }
    if (releaseVel > 0.0f) inst.noteOffVelocity(pitch, releaseVel);
    else
        inst.noteOff(pitch);
}
inline void sendController(Instrument& inst, int32_t ctl, float value) {
    if (ctl == kCtlSustain && !inst.handlesSustain()) {
        const bool down = value >= 0.5f;
        inst.pedalDown.store(down, std::memory_order_relaxed);
        if (!down) {
            for (int32_t p = 0; p < 128; ++p)
                if (pedalHolds(inst, p)) sendHeldNoteOff(inst, p);
            inst.pedalHeld[0].store(0, std::memory_order_relaxed);
            inst.pedalHeld[1].store(0, std::memory_order_relaxed);
        }
    }
    inst.controller(ctl, value);
}

// Stop / jump: pedals left down and a bent wheel go back to rest (the chase that follows a jump
// sets them again where the clip has them).
inline void releaseHeldControllers(Instrument& inst) {
    for (int32_t ctl : {64, 65, 66, 67, 68, 69, static_cast<int32_t>(kCtlPitchWheel)}) {
        const float v = inst.deliveredCtl[ctl].load(std::memory_order_relaxed);
        if (std::isnan(v) || v == kCtlRest) continue;
        inst.deliveredCtl[ctl].store(kCtlRest, std::memory_order_relaxed);
        sendController(inst, ctl, kCtlRest);
    }
}

// One expression-wire value into an instrument: a controller (dim >= kCtlDimBase, pitch −1)
// or a note's / the instrument's expression. Controllers are remembered on the instrument for
// the stop reset.
inline void deliverExpr(Instrument& inst, int32_t pitch, int32_t dim, float value) {
    if (dim >= kCtlDimBase) {
        const int32_t ctl = dim - kCtlDimBase;
        if (ctl < 0 || ctl >= kCtlCount) return;
        inst.deliveredCtl[ctl].store(value, std::memory_order_relaxed);
        sendController(inst, ctl, value);
    } else {
        inst.noteExpression(pitch, dim, value);
    }
}

// Drive an instrument through one block: note events and clip-note expression merged by
// sample offset (notes first at a shared offset, so a note's opening expression lands on it),
// rendering the stretches in between (a hosted plug-in: the whole block at once, its events
// stamped with their offsets — see Instrument::takesTimedEvents). `live` runs once, before the first sample is rendered —
// after the offset-0 notes, where live input sits — to apply the block's live expression.
// An instrument switched off (#148) renders its first block off once more, without the block's
// events, fading what was sounding to silence, then releases every voice and held controller;
// after that it isn't rendered at all (no CPU) until it is switched back on, so `dst` stays
// silent. The MIDI before it keeps running. `beat` / `spb` / `rolling` is the clock the track's
// MIDI effects ran on, for the MIDI effects inside the instrument.
// One articulation event (specs/085) into the instrument, on its channel. Keyswitch notes bypass
// the engine's sustain pedal (sendNoteOn/Off): a switch is not a note the player holds.
inline void deliverArt(Instrument& inst, const ArtEv& e) {
    inst.eventChannel = e.channel;
    switch (e.kind) {
    case ArtEvKind::KeyOn: inst.keyswitchOn(e.data1, static_cast<float>(std::max<int>(1, e.data2)) / 127.0f); break;
    case ArtEvKind::KeyOff: inst.keyswitchOff(e.data1); break;
    case ArtEvKind::Control: inst.controller(e.data1, static_cast<float>(e.data2) / 127.0f); break;
    case ArtEvKind::Program: inst.programChange(e.data1); break;
    }
    inst.eventChannel = 0;
}

template <class Live>
bool playEvents(Instrument& inst, float* dst, int32_t frames, const MidiEv* evs, int n, const ExprEv* xev, int xn,
    const ArtEv* aev, int an, double beat, double spb, bool rolling, Live&& live) {
    const bool off = inst.bypassed();
    if (!off) inst.offSettled.store(false, std::memory_order_relaxed);
    else if (inst.offSettled.load(std::memory_order_relaxed)) {
        inst.tapSilence(frames); // the filter graph shows the silence, not the last sound
        return false;
    }
    if (off) n = xn = an = 0; // nothing new starts on the way out
    if (!off && n == 0 && xn == 0 && an == 0 && inst.isIdle() && !inst.needsIdleRender() &&
        !inst.requiresActiveProcessing()) {
        live();
        if (inst.isIdle()) {
            inst.tapSilence(frames);
            return false;
        }
    }
    if (inst.takesBlockMidi()) inst.blockMidi(evs, n, frames, beat, spb, rolling); // a rack's chain MIDI effects (#329)
    int32_t cursor = 0;
    bool liveDone = false;
    bool wroteAudio = false;
    auto renderChunk = [&](float* out, int32_t count) {
        inst.render(out, count);
        if (!inst.outputAlwaysSilent()) wroteAudio = true;
    };
    auto renderTo = [&](int32_t to) {
        if (to <= cursor) return;
        if (!liveDone) {
            live();
            liveDone = true;
        }
        renderChunk(&dst[cursor * 2], to - cursor);
        cursor = to;
    };
    // An instrument that takes timed events renders once: each event is stamped with its
    // offset instead of being rendered up to (#436). The order is the same either way.
    const bool timed = inst.takesTimedEvents();
    auto liveAt0 = [&] {
        if (liveDone) return;
        inst.eventOffset = 0;
        live();
        liveDone = true;
    };
    int k = 0, x = 0, a = 0;
    while (k < n || x < xn || a < an) {
        const int32_t nOff = k < n ? std::clamp(evs[k].off, 0, frames) : INT32_MAX;
        // -1 is the receiver's chased controller state immediately before
        // this block. Apply it before offset-0 key releases, at MIDI offset 0.
        const int32_t xOff = x < xn ? std::clamp(xev[x].off, -1, frames) : INT32_MAX;
        const int32_t aOff = a < an ? std::clamp(aev[a].off, 0, frames) : INT32_MAX;
        const int32_t at = std::max(0, std::min(std::min(nOff, xOff), aOff));
        if (timed) {
            if (at >= frames) break; // after the render, at the next block's start (as segmented)
            if (at > 0) liveAt0();   // live input sits after the offset-0 notes
            inst.eventOffset = at;
        } else {
            renderTo(at);
        }
        if (aOff <= nOff && aOff <= xOff) { // an articulation goes ahead of the note it selects
            deliverArt(inst, aev[a]);
            ++a;
        } else if (nOff <= xOff) {
            if (evs[k].on) sendNoteOn(inst, evs[k].pitch, evs[k].vel);
            else
                sendNoteOff(inst, evs[k].pitch, evs[k].vel);
            ++k;
        } else {
            deliverExpr(inst, xev[x].pitch, xev[x].dim, xev[x].value);
            ++x;
        }
    }
    liveAt0();
    if (timed) {
        inst.eventOffset = 0;
        renderChunk(dst, frames);
        cursor = frames;
        for (; a < an; ++a) deliverArt(inst, aev[a]); // end-of-block events: offset 0 of the next render
        for (; k < n; ++k)
            if (evs[k].on) sendNoteOn(inst, evs[k].pitch, evs[k].vel);
            else
                sendNoteOff(inst, evs[k].pitch);
        for (; x < xn; ++x) deliverExpr(inst, xev[x].pitch, xev[x].dim, xev[x].value);
    }
    renderTo(frames);
    if (off) {
        if (wroteAudio) {
            const float step = frames > 0 ? 1.0f / static_cast<float>(frames) : 1.0f;
            for (int32_t i = 0; i < frames; ++i) {
                const float g = 1.0f - static_cast<float>(i + 1) * step;
                dst[i * 2] *= g;
                dst[i * 2 + 1] *= g;
            }
        }
        inst.allNotesOff();
        releaseHeldControllers(inst);
        inst.offSettled.store(true, std::memory_order_relaxed);
    }
    if (wroteAudio) inst.tapOutput(dst, frames); // the card's filter graph spectrum (#531), while one is open
    else
        inst.tapSilence(frames);
    return wroteAudio;
}

} // namespace

void Engine::noteExprEvents(
    const Note& note, double onS, double offS, int32_t frames, double spb, ExprEv* out, int& n, int cap,
    const TempoMap* map, double sr, double sampleStart, double startBeat, double shift) {
    static constexpr int32_t kExprStep = 64; // ~1.3 ms at 48 kHz; the voices smooth between
    if (!note.expr || spb <= 0.0 || offS <= 0.0 || onS >= frames || offS <= onS) return;
    const int32_t first = static_cast<int32_t>(std::max(0.0, onS)); // the note-on's own offset
    const int32_t end = static_cast<int32_t>(std::min<double>(frames, offS));
    if (first >= frames) return;
    const NoteExpr& e = *note.expr;
    for (int32_t d = 0; d < kExprDims; ++d) {
        const auto& c = e.dim[d];
        if (c.empty()) continue;
        auto valueAt = [&](int32_t off) { return e.valueAt(d, map ? map->beatAt((sampleStart + off - shift) / sr) - startBeat : (off - onS) / spb); };
        if (n < cap) out[n++] = ExprEv{first, note.pitch, d, valueAt(first)};
        if (c.size() < 2) continue;
        // While the curve moves (one step past its last point, to land on it).
        const double moveFrom = (map ? map->secondsAt(startBeat + c.front().beat) * sr + shift - sampleStart : onS + c.front().beat * spb) - kExprStep;
        const double moveTo = (map ? map->secondsAt(startBeat + c.back().beat) * sr + shift - sampleStart : onS + c.back().beat * spb) + kExprStep;
        for (int32_t off = (first / kExprStep + 1) * kExprStep; off < end && n < cap; off += kExprStep)
            if (off >= moveFrom && off <= moveTo) out[n++] = ExprEv{off, note.pitch, d, valueAt(off)};
    }
}

void Engine::clipCtlEvents(const MidiClip& clip, double clipStartS, double clipEndS, double blockStart, int32_t frames,
    double spb, bool chase, ExprEv* out, int& n, int cap, const TempoMap* map, double sr, double sampleStart) {
    static constexpr int32_t kStep = 64; // as recorded MPE: the instrument smooths between
    if (clip.controllers.empty() || spb <= 0.0) return;
    const double b1 = blockStart + frames;
    const double from = std::max(blockStart, clipStartS), to = std::min(b1, clipEndS);
    if (to <= from) return;
    const int32_t first = static_cast<int32_t>(from - blockStart);
    const int32_t end = std::min(frames, static_cast<int32_t>(std::ceil(to - blockStart)));
    const bool entry =
        chase || (clipStartS >= blockStart - 0.5 && clipStartS < b1 - 0.5); // half-sample slack, as below
    auto beatAt = [&](double off) { return map ? map->beatAt((sampleStart + off) / sr) - clip.startBeat : (blockStart + off - clipStartS) / spb; };
    for (const auto& cp : clip.controllers) {
        if (!cp || cp->points.empty()) continue;
        const ControllerCurve& c = *cp;
        const int32_t dim = kCtlDimBase + c.ctl;
        const double firstBeat = c.points.front().beat;
        // Before a curve's first point it has no say: the controller keeps what it had.
        if (entry && beatAt(first) >= firstBeat - 1e-9 && n < cap)
            out[n++] = ExprEv{first, -1, dim, c.valueAt(beatAt(first))};
        // Recorded points sit on block starts (the capture is block-timed): place each on a whole
        // sample, with a hair of slack, so rounding never lets one fall between two blocks.
        const double minPtBeat = beatAt(first) - 1e-3;
        auto ptIt = std::lower_bound(c.points.begin(), c.points.end(), minPtBeat,
            [](const AutomationPoint& pt, double b) { return pt.beat < b; });
        for (; ptIt != c.points.end() && n < cap; ++ptIt) {
            const auto& p = *ptIt;
            const double rel = map ? map->secondsAt(clip.startBeat + p.beat) * sr - sampleStart : clipStartS + p.beat * spb - blockStart;
            const int64_t off = static_cast<int64_t>(std::floor(rel + 1e-6));
            if (off >= end || off >= frames) break;
            if (off >= first) out[n++] = ExprEv{static_cast<int32_t>(off), -1, dim, p.value};
        }
        if (!ctlIsSwitch(c.ctl) && c.movesIn(beatAt(first), beatAt(end)))
            for (int32_t off = (first / kStep + 1) * kStep; off < end && n < cap; off += kStep)
                if (beatAt(off) >= firstBeat) out[n++] = ExprEv{off, -1, dim, c.valueAt(beatAt(off))};
    }
}

void Engine::clipCtlEndResets(const MidiClip& clip, double clipStartS, double clipEndS, double blockStart,
    int32_t frames, ExprEv* out, int& n, int cap) {
    if (clip.controllers.empty() || clipEndS <= clipStartS || clipEndS < blockStart || clipEndS >= blockStart + frames)
        return;
    const double lenBeats = clip.lengthBeats;
    const int32_t off = static_cast<int32_t>(clipEndS - blockStart);
    for (const auto& cp : clip.controllers) {
        if (!cp || cp->points.empty() || n >= cap) continue;
        if (!ctlIsSwitch(cp->ctl) && cp->ctl != kCtlPitchWheel) continue;
        if (cp->points.front().beat > lenBeats || cp->valueAt(lenBeats) == kCtlRest) continue;
        out[n++] = ExprEv{off, -1, kCtlDimBase + cp->ctl, kCtlRest};
    }
}

// Runs the block's sorted note events through the track's MIDI FX chain (bypass =
// passthrough). Ping-pongs between evs and scratch (both size >= 1024); the final
// list is left in evs. beatStart is the block's beat position for the active clock.
int Engine::applyMidiEffects(
    Track& t, MidiEv* evs, int n, MidiEv* scratch, int32_t frames, double beatStart, double spb, bool playing,
    bool trackOutputOwnership) {
    MidiEv* a = evs;
    MidiEv* b = scratch;
    bool resetOutput = false;
    for (auto& md : t.midiEffects) {
        if (!md) continue;
        int outN = 0;
        auto* rack = trackOutputOwnership && md->midiKind() == MidiRack::kKind ? static_cast<MidiRack*>(md.get()) : nullptr;
        if (rack) rack->prepareGroupedOutput(t.liveHeld->midiKey.mask != 0);
        md->process(a, n, b, outN, 1024, frames, beatStart, spb, playing);
        if (rack) resetOutput |= rack->takeGroupedOutputReset();
        RoutingOutputScope::midi(md->outputActivity, outN);
        std::swap(a, b);
        n = outN;
    }
    if (resetOutput) t.liveHeld->resetMidiOutput();
    if (a != evs)
        for (int i = 0; i < n; ++i) evs[i] = a[i];
    return n;
}

// Map/CC routing: a MIDI effect (the arpeggiator) drives a target audio-device param
// on the same track from its per-step CC lane. Runs each block after the MIDI chain,
// before the device chain processes, so the modulation applies this block.
// An Arp grouped into a rack (a MIDI Effect Rack or an Instrument Rack chain) keeps driving
// its target, and a target grouped into a rack is reached through its nested address
// (specs/044); both walks read published snapshots only.
// The route comes from the published snapshot (Track::ccRoutes), never from the Arp's own fields:
// a group or rack edit retargets those before the new device order is published.
static void applyCcRoute(
    Track& t, const MidiDevice& md, const std::vector<RenderRoutingPlan::CompiledCcRouteEntry>* compiled) {
    Device* d = nullptr;
    int32_t pi = -1;
    if (compiled) {
        for (const auto& entry : *compiled) {
            if (entry.arp != &md) continue;
            const auto& ep = entry.target;
            pi = ep.paramIndex;
            if (pi < 0) return;
            if (ep.nested) {
                if (ep.rack && ep.rack->liveGeneration() == ep.expectedRackGen) d = ep.device;
                else d = resolveNested(t, ep.host, ep.chainUid, ep.slot).device;
            } else {
                d = ep.device;
            }
            break;
        }
    } else {
        const Track::CcRoute* rt = nullptr;
        for (auto& r : *t.ccRoutes)
            if (r.arp == &md) { rt = &r; break; }
        if (!rt) return;
        const int di = rt->dev;
        pi = rt->param;
        if (pi < 0) return;
        if (rt->uid) d = resolveNested(t, di, rt->uid, rt->slot).device;
        else if (di >= 0 && di < static_cast<int>(t.devices.size())) d = t.devices[di].get();
    }
    if (!d || pi >= d->paramCount()) return;
    const float mn = d->paramMin(pi), mx = d->paramMax(pi);
    const float mod = std::clamp(md.ccValue() * md.ccDepth(), 0.0f, 1.0f);
    d->setLiveParam(pi, mn + (mx - mn) * mod);
}

void Engine::applyMidiCcRouting(Track& t, const Graph* g, size_t trackIdx) {
    if (!t.ccRoutes) return;
    const auto* compiled =
        (g && g->routingPlan && trackIdx != SIZE_MAX) ? g->routingPlan->ccRoutesForTrack(trackIdx) : nullptr;
    for (auto& md : t.midiEffects) {
        if (!md) continue;
        applyCcRoute(t, *md, compiled);
        if (auto* r = md->asRack()) r->forEachChildMidi([&](MidiDevice& c) { applyCcRoute(t, c, compiled); });
    }
    if (auto* r = t.instrument ? t.instrument->asRack() : nullptr)
        r->forEachChildMidi([&](MidiDevice& c) { applyCcRoute(t, c, compiled); });
}

void Engine::poll() {
    if (audioRecording_) drainInputQueue(); // keep the capture buffer flowing while recording
    if (sessionPass_.active) { // #971: Session launches heard in the pass
        drainSessionPass();
        // The transport stopped under it (an MCP / API stop; the app ends the take first): the
        // pass ends there and is written. A performance-only pass is the whole take: it ends too.
        if (sessionPass_.stopped) {
            if (sessionPass_.performanceOnly) {
                setRecording(false); // as Record off: writes the pass, closes the take
            } else {
                foldRecordedTake();
                finishSessionPass(transport_.uiPositionBeats());
            }
        }
    }
    serviceSessionFollow();                 // scene follow + fixed-length session capture

    // Automation write/record (M9-C). Message thread: a transport stop ends any
    // latched gesture, and active gestures are sampled at the live playhead.
    {
        const bool playing = transport_.uiIsPlaying();
        const bool rec = autoRecord_.load(std::memory_order_relaxed);
        if (!playing && wasPlaying_) finishAllWrites(); // stop ends latched writes
        wasPlaying_ = playing;

        // Plugin-GUI gestures (M9-C): grabbing a knob in the plugin's own editor
        // begins/ends a write for that param, so it records (or overrides) just like
        // our own faders — a mouse gesture, so never latched. Instruments/devices are
        // stable across snapshots, so a copied track list stays valid while
        // begin/end republish.
        {
            auto snapshot = authoring_->tracks;
            for (auto& tptr : snapshot) {
                const int32_t tid = tptr->id();
                if (auto& inst = tptr->instrument) {
                    int gb = inst->takePluginGestureBegin();
                    if (gb >= 0) beginAutomationWrite(tid, 3, -1, -1, pluginParamId(tid, -1, gb).c_str(), false);
                    int ge = inst->takePluginGestureEnd();
                    if (ge >= 0) endAutomationWrite(tid, 3, -1, -1, pluginParamId(tid, -1, ge).c_str());
                }
                for (int32_t di = 0; di < static_cast<int32_t>(tptr->devices.size()); ++di) {
                    auto& d = tptr->devices[di];
                    if (!d) continue;
                    int gb = d->takePluginGestureBegin();
                    if (gb >= 0) beginAutomationWrite(tid, 3, di, -1, pluginParamId(tid, di, gb).c_str(), false);
                    int ge = d->takePluginGestureEnd();
                    if (ge >= 0) endAutomationWrite(tid, 3, di, -1, pluginParamId(tid, di, ge).c_str());
                }
            }
        }

        if (playing && rec && !activeWrites_.empty()) sampleAutomationWritesAt(transport_.uiPositionBeats());
    }

    foldRecordedTake();
}

void Engine::foldRecordedTake() {
    // Loop record replace (#29): read the audio thread's mark before draining, so every note of
    // an earlier pass queued ahead of it is in this batch.
    const int32_t replaceUpTo = replaceUpTo_.load(std::memory_order_acquire);
    RecordedNote rn;
    std::vector<RecordedNote> batch;
    while (recorded_.pop(rn))
        if (rn.epoch == takeEpoch_) batch.push_back(rn); // a discarded take's late notes go (specs/078)
    // Expression after the notes: a note's points were all queued before its note-off was.
    collectRecordedExpr();
    {
        RecordedCtl x;
        while (recordedCtl_.pop(x))
            if (x.epoch == takeEpoch_) ctlBatch_.push_back(x);
    } // controllers (specs/020)
    const bool ctlWork = !ctlBatch_.empty() || ctlStopPending_;
    const bool replacePending = replaceUpTo > appliedReplaceUpTo_ && recordSessionScene_ < 0;
    if (batch.empty() && !replacePending && !ctlWork) return;

    // Session-slot recording (M5-4): notes are already loop-local; each lane appends into its
    // slot (several slots record at once, specs/086).
    if (!midiLanes_.empty() && midiLanes_[0].scene >= 0) {
        if (batch.empty() && !ctlWork) return;
        std::vector<RecordedCtl> ctls = std::move(ctlBatch_);
        ctlBatch_.clear();
        const bool stop = ctlStopPending_;
        ctlStopPending_ = false;
        for (size_t k = 0; k < midiLanes_.size(); ++k)
            foldSessionLane(midiLanes_[k], static_cast<int32_t>(k), batch, ctls, stop);
        return;
    }

    // Arrangement: every MIDI take lane folds its own notes and controllers into its clip
    // (specs/086); the loop record replace covers the whole take.
    std::vector<RecordedCtl> ctls = std::move(ctlBatch_);
    ctlBatch_.clear();
    const bool stop = ctlStopPending_;
    ctlStopPending_ = false;
    for (size_t k = 0; k < midiLanes_.size(); ++k)
        foldMidiLane(midiLanes_[k], static_cast<int32_t>(k), batch, ctls, stop, replaceUpTo, replacePending);
    if (replacePending) appliedReplaceUpTo_ = replaceUpTo;
}

// A Session lane's share of a poll: its loop-local notes and controllers into its slot.
bool Engine::foldSessionLane(MidiTakeLane& l, int32_t lane, const std::vector<RecordedNote>& batch,
    const std::vector<RecordedCtl>& ctls, bool stop) {
    bool mine = stop;
    for (const auto& r : batch) mine = mine || r.lane == lane;
    for (const auto& x : ctls) mine = mine || x.lane == lane;
    auto st = l.trackId >= 0 && l.scene >= 0 && mine ? findTrackAuthoring(l.trackId) : nullptr;
    if (!st || l.scene >= static_cast<int32_t>(st->sessionSlots.size())) {
        for (const auto& r : batch)
            if (r.lane == lane) {
                Note gone;
                attachRecordedExpr(gone, exprKey(lane, r.pitch), r.startBeat, r.routedToken);
            }
        return false;
    }
    std::swap(ctlFold_, l.ctlFold);
    std::swap(takeCtls_, l.takeCtls);
    struct SwapBack {
        Engine& e;
        MidiTakeLane& l;
        ~SwapBack() {
            std::swap(e.ctlFold_, l.ctlFold);
            std::swap(e.takeCtls_, l.takeCtls);
        }
    } swapBack{*this, l};
    for (const auto& x : ctls)
        if (x.lane == lane) ctlBatch_.push_back(x);
    ctlStopPending_ = stop;
    auto nt = cloneTrack(*st);
    SessionSlot& s = nt->sessionSlots.write()[l.scene];
    const double L = s.lengthBeats > 0 ? s.lengthBeats : 4.0;
    for (auto& r : batch) {
        if (r.lane != lane) continue;
        Note n;
        n.pitch = r.pitch;
        n.startBeat = std::fmod(r.startBeat < 0 ? 0 : r.startBeat, L);
        n.lengthBeats = r.lengthBeats > 0.0 ? r.lengthBeats : 0.1;
        // Played on the count-in (#158): a slot has nothing before its start, so a note
        // released before the take began is dropped and one held into it starts there.
        if (r.startBeat < 0.0) {
            const double end = r.startBeat + r.lengthBeats;
            if (end <= 1e-9) {
                Note gone;
                attachRecordedExpr(gone, exprKey(lane, r.pitch), r.startBeat, r.routedToken);
                continue;
            }
            n.lengthBeats = end;
        }
        n.velocity = r.velocity;
        attachRecordedExpr(n, exprKey(lane, r.pitch), r.startBeat, r.routedToken);
        s.midi.notes.push_back(n);
    }
    foldRecordedCtl(s.midi, L);
    ctlStopPending_ = false;
    republishWithTrackRaw(l.trackId, nt); // grows the live take, not a new undo step
    return true;
}

// One lane's share of a poll: its notes, its controllers (and a pending stop) into its clip.
// The fold state of the lane is swapped into takeNotes_ / ctlFold_ / takeCtls_ for the work.
bool Engine::foldMidiLane(MidiTakeLane& l, int32_t lane, const std::vector<RecordedNote>& batch,
    const std::vector<RecordedCtl>& ctls, bool stop, int32_t replaceUpTo, bool replacePending) {
    bool mine = stop || replacePending;
    for (const auto& r : batch) mine = mine || r.lane == lane;
    for (const auto& x : ctls) mine = mine || x.lane == lane;
    auto t = l.trackId >= 0 && mine ? findTrackAuthoring(l.trackId) : nullptr;
    if (!t || l.clipIndex < 0 || l.clipIndex >= static_cast<int32_t>(t->midiClips.size())) {
        for (const auto& r : batch) // its curves go with its notes
            if (r.lane == lane) {
                Note gone;
                attachRecordedExpr(gone, exprKey(lane, r.pitch), r.startBeat, r.routedToken);
            }
        return false;
    }
    std::swap(takeNotes_, l.takeNotes);
    std::swap(ctlFold_, l.ctlFold);
    std::swap(takeCtls_, l.takeCtls);
    struct SwapBack {
        Engine& e;
        MidiTakeLane& l;
        ~SwapBack() {
            std::swap(e.takeNotes_, l.takeNotes);
            std::swap(e.ctlFold_, l.ctlFold);
            std::swap(e.takeCtls_, l.takeCtls);
        }
    } swapBack{*this, l};
    for (const auto& x : ctls)
        if (x.lane == lane) ctlBatch_.push_back(x);
    ctlStopPending_ = stop;

    auto nt = cloneTrack(*t);
    MidiClip& clip = nt->midiClips.write()[l.clipIndex];
    for (auto& r : batch) {
        if (r.lane != lane) continue;
        if (r.pass < replaceUpTo) { // its pass was already replaced: drop it (and its curves)
            Note gone;
            attachRecordedExpr(gone, exprKey(lane, r.pitch), r.startBeat, r.routedToken);
            continue;
        }
        // A note that began before the take's clip (played on the count-in, or a key held
        // when Record was pressed, #56) moves the clip's left edge back to it, keeping every
        // note where it is. Clips can't start before 1.1, so a note older than that keeps
        // its head before the clip's start (it sounds from the clip start).
        if (r.startBeat < clip.startBeat) {
            const double newStart = std::max(0.0, r.startBeat);
            const double delta = clip.startBeat - newStart;
            if (delta > 0.0) {
                for (auto& o : clip.notes) o.startBeat += delta;
                clip.lengthBeats += delta;
                clip.startBeat = newStart;
            }
        }
        Note n;
        n.pitch = r.pitch;
        n.startBeat = r.startBeat - clip.startBeat;
        n.lengthBeats = r.lengthBeats > 0.0 ? r.lengthBeats : 0.1;
        n.velocity = r.velocity;
        attachRecordedExpr(n, exprKey(lane, r.pitch), r.startBeat, r.routedToken);
        clip.notes.push_back(n);
        takeNotes_.push_back({r.pitch, r.startBeat, r.pass});
        // Grow the clip so freshly recorded notes fall inside it (gating in
        // renderInstrumentRaw drops notes past lengthBeats).
        const double end = n.startBeat + n.lengthBeats;
        if (end > clip.lengthBeats) clip.lengthBeats = end;
    }
    foldRecordedCtl(clip, 0.0);
    // Replace: remove the notes this take recorded on earlier passes — matched by pitch and
    // absolute start, so notes the clip held before the take (or the user drew) stay.
    if (replacePending) {
        auto& notes = clip.notes;
        for (size_t i = 0; i < notes.size();) {
            const double abs = clip.startBeat + notes[i].startBeat;
            auto it = std::find_if(takeNotes_.begin(), takeNotes_.end(), [&](const TakeNote& k) {
                return k.pass < replaceUpTo && k.pitch == notes[i].pitch && std::fabs(k.absStart - abs) < 1e-6;
            });
            if (it == takeNotes_.end()) {
                ++i;
                continue;
            }
            takeNotes_.erase(it);
            // It may be sounding right now (an earlier pass playing back): release its voice.
            Command c;
            c.type = CommandType::ReleaseNote;
            c.i0 = l.trackId;
            c.i1 = notes[i].pitch;
            commands_.push(c);
            notes.erase(notes.begin() + static_cast<std::ptrdiff_t>(i));
        }
        takeNotes_.erase(std::remove_if(takeNotes_.begin(), takeNotes_.end(),
                             [&](const TakeNote& k) { return k.pass < replaceUpTo; }),
            takeNotes_.end());
        // ...and the controller points those passes recorded (the whole pass is replaced).
        for (const TakeCtl& k : takeCtls_) {
            if (k.pass >= replaceUpTo) continue;
            const ControllerCurve* cur = clip.controller(k.ctl);
            if (!cur) continue;
            std::vector<AutomationPoint> pts;
            const double lb = k.absBeat - clip.startBeat;
            for (const auto& p : cur->points)
                if (std::fabs(p.beat - lb) > 1e-6) pts.push_back(p);
            clip.setController(k.ctl, std::move(pts));
        }
        takeCtls_.erase(
            std::remove_if(takeCtls_.begin(), takeCtls_.end(), [&](const TakeCtl& k) { return k.pass < replaceUpTo; }),
            takeCtls_.end());
    }
    republishWithTrackRaw(l.trackId, nt); // grows the live take, not a new undo step
    return true;
}

void Engine::collectRecordedExpr() {
    RecordedExpr x;
    while (recordedExpr_.pop(x)) {
        if (x.epoch != takeEpoch_) continue; // a discarded take's (specs/078)
        auto& curve = pendingExpr_[{exprKey(x.lane, x.pitch), x.startBeat, x.routedToken}].dim[x.dim]; // per lane (specs/086)
        if (!curve.empty() && x.beat <= curve.back().beat) curve.back().value = x.value; // same instant
        else
            curve.push_back({x.beat, x.value});
    }
}

// A finished recorded note takes the curve gathered for it, thinned to the points that shape
// it (a block-rate stream is far denser than the gesture needs) — or nothing when every
// dimension stayed neutral (an MPE controller announces a note's resting state too).
void Engine::attachRecordedExpr(Note& n, int32_t pitch, double startBeat, uint64_t token) {
    auto it = pendingExpr_.find({pitch, startBeat, token});
    if (it == pendingExpr_.end()) return;
    auto e = std::make_shared<NoteExpr>();
    static constexpr float kTol[kExprDims] = {0.03f, 0.01f, 0.01f}; // semitones / units
    for (int32_t d = 0; d < kExprDims; ++d) {
        const auto& src = it->second.dim[d];
        bool moved = false;
        for (const auto& p : src)
            if (std::fabs(p.value - kExprNeutral[d]) > kTol[d]) {
                moved = true;
                break;
            }
        if (moved) e->dim[d] = thinExprCurve(src, kTol[d]);
    }
    pendingExpr_.erase(it);
    if (e->empty()) return;
    n.expr = e;
    n.exprId = storeNoteExpr(e);
}

// --- recorded controllers (specs/020) -------------------------------------------
// The audio thread queues every controller sample of the take (RecordedCtl); each poll folds the
// new ones into the take's clip. A controller a pass moves is replaced over the range it touched
// — from its first point in the pass up to the pass end (the loop end, or the record stop) — so
// two passes of the mod wheel never interleave; the controllers a pass didn't move stay, and so
// do the notes (a pedal-only pass re-records only the pedal). The run since the last poll is
// thinned on its own, anchored on the range's last committed point, so a long take stays a
// handful of points per gesture as it grows.

void Engine::resetCtlFold() {
    for (auto& f : ctlFold_) f = CtlFold{};
    ctlBatch_.clear();
    takeCtls_.clear();
    for (auto& l : midiLanes_) {
        for (auto& f : l.ctlFold) f = CtlFold{};
        l.takeCtls.clear();
    }
    ctlStopPending_ = false;
    RecordedCtl x;
    while (recordedCtl_.pop(x)) {}
}

bool Engine::foldRecordedCtl(MidiClip& clip, double slotLen) {
    const bool slot = slotLen > 0.0;
    bool changed = false;
    for (const RecordedCtl& x : ctlBatch_) {
        if (x.ctl < 0) { // a loop pass ended: its ranges run to the loop end
            for (int32_t c = 0; c < kCtlCount; ++c) {
                CtlFold& f = ctlFold_[c];
                if (!f.open || f.pass != x.pass) continue;
                commitCtlRun(clip, c, slotLen, true);
                closeCtlRange(clip, c, x.beat - clip.startBeat, slotLen);
                f.open = false;
                changed = true;
            }
            continue;
        }
        if (x.ctl >= kCtlCount || ctlIsReserved(x.ctl)) continue;
        CtlFold& f = ctlFold_[x.ctl];
        // A Session take wraps at the slot's end: the range closes there and a new one opens.
        const bool wrapped = slot && f.open && x.beat < f.lastAbs - slotLen * 0.5;
        if (f.open && (f.pass != x.pass || wrapped)) {
            commitCtlRun(clip, x.ctl, slotLen, true);
            closeCtlRange(clip, x.ctl, slot ? slotLen : f.lastAbs - clip.startBeat, slotLen);
            f.open = false;
            changed = true;
        }
        if (!f.open) {
            f.open = true;
            f.pass = x.pass;
            f.startAbs = x.beat;
            f.hasCommitted = false;
            f.before = clip.controllerPtr(x.ctl);
        }
        f.lastAbs = x.beat;
        f.run.push_back(x);
    }
    ctlBatch_.clear();
    for (int32_t c = 0; c < kCtlCount; ++c)
        if (!ctlFold_[c].run.empty()) {
            commitCtlRun(clip, c, slotLen, false);
            changed = true;
        }
    if (ctlStopPending_) { // the take stopped: the open ranges end at the stop
        ctlStopPending_ = false;
        for (int32_t c = 0; c < kCtlCount; ++c) {
            CtlFold& f = ctlFold_[c];
            if (!f.open) continue;
            commitCtlRun(clip, c, slotLen, true); // the points held back for thinning
            closeCtlRange(
                clip, c, slot ? std::fmod(std::max(0.0, f.lastAbs), slotLen) : ctlStopAt_ - clip.startBeat, slotLen);
            f.open = false;
            changed = true;
        }
    }
    return changed;
}

void Engine::commitCtlRun(MidiClip& clip, int32_t ctl, double slotLen, bool final) {
    CtlFold& f = ctlFold_[ctl];
    if (f.run.empty()) return;
    const bool slot = slotLen > 0.0;
    // A controller moved before the take's clip (on the count-in) moves its left edge back to
    // it, like a pickup note does; never before 1.1.
    if (!slot) {
        double minAbs = f.run.front().beat;
        for (const auto& x : f.run) minAbs = std::min(minAbs, x.beat);
        if (minAbs < clip.startBeat) {
            const double newStart = std::max(0.0, minAbs);
            const double delta = clip.startBeat - newStart;
            if (delta > 0.0) {
                for (auto& o : clip.notes) o.startBeat += delta;
                clip.shiftControllers(delta);
                clip.lengthBeats += delta;
                clip.startBeat = newStart;
            }
        }
    }
    auto local = [&](double abs) { return slot ? std::fmod(std::max(0.0, abs), slotLen) : abs - clip.startBeat; };

    // The run on the take clock, after the range's last committed point (the thinning anchor).
    std::vector<AutomationPoint> pts;
    if (f.hasCommitted) pts.push_back(f.committed);
    for (const auto& x : f.run) {
        const AutomationPoint p{x.beat, ctlClamp(ctl, x.value), 0.0f};
        if (!pts.empty() && std::fabs(pts.back().beat - p.beat) < 1e-9) pts.back().value = p.value;
        else
            pts.push_back(p);
    }
    f.run.clear();
    const double loAbs = f.hasCommitted ? f.committed.beat : f.startAbs;
    const double hiAbs = pts.back().beat;
    std::vector<AutomationPoint> kept = ctlIsSwitch(ctl) ? dedupeSwitch(pts) : thinCtlCurve(pts, ctlThinTolerance(ctl));
    if (f.hasCommitted && !kept.empty() && std::fabs(kept.front().beat - f.committed.beat) < 1e-9)
        kept.erase(kept.begin());
    // A moving curve keeps its last segment back: the points after the last-but-one kept point
    // wait for the next poll, where the thinning may find them on one longer line.
    // (A long straight or steady stretch is committed at 512 points, so the tail stays small.)
    if (!final && !ctlIsSwitch(ctl) && pts.size() <= 512) {
        const double holdFrom = kept.size() >= 2
                                    ? kept[kept.size() - 2].beat
                                    : (f.hasCommitted ? f.committed.beat : -std::numeric_limits<double>::infinity());
        if (kept.size() >= 2) kept.pop_back();
        else
            kept.clear();
        for (const auto& p : pts)
            if (p.beat > holdFrom + 1e-12 || (kept.empty() && !f.hasCommitted))
                f.run.push_back(RecordedCtl{ctl, p.beat, p.value, f.pass});
        if (kept.empty()) return; // nothing settled yet; the range keeps growing
    }

    // Replace what the clip held over the range so far, then add the run.
    const double loL = local(loAbs), hiL = local(hiAbs);
    std::vector<AutomationPoint> out;
    if (const ControllerCurve* cur = clip.controller(ctl))
        for (const auto& p : cur->points) {
            const bool inRange = f.hasCommitted ? (p.beat > loL + 1e-9 && p.beat <= hiL + 1e-9)
                                                : (p.beat >= loL - 1e-9 && p.beat <= hiL + 1e-9);
            if (!inRange) out.push_back(p);
        }
    // The range's first commit steps out of the old curve: its value holds to just before.
    if (!f.hasCommitted && f.before && !f.before->points.empty() &&
        f.before->points.front().beat < loL - kCtlJunction) {
        const double j = loL - kCtlJunction;
        const bool junction = !kept.empty() && f.before->valueAt(j) != kept.front().value;
        // The last point before the range now ends its segment early: shorten its curve so the
        // stretch before the range keeps its values (#591).
        for (auto it = out.rbegin(); it != out.rend(); ++it)
            if (it->beat < loL - 1e-9) {
                it->curve = ctlPieceCurve(f.before->points, it->beat, junction ? j : loL);
                break;
            }
        if (junction) out.push_back({j, f.before->valueAt(j), 0.0f});
    }
    for (const auto& p : kept) {
        out.push_back({local(p.beat), p.value, 0.0f});
        takeCtls_.push_back({ctl, p.beat, f.pass});
    }
    if (!kept.empty()) {
        f.committed = kept.back();
        f.hasCommitted = true;
    }
    clip.setController(ctl, std::move(out));
    // Grow the clip so the controller's last move falls inside it (a pedal released late).
    if (!slot && hiL > clip.lengthBeats) clip.lengthBeats = hiL;
}

void Engine::flushCtlTake() {
    {
        RecordedCtl x;
        while (recordedCtl_.pop(x))
            if (x.epoch == takeEpoch_) ctlBatch_.push_back(x);
    }
    ctlStopPending_ = true;
    ctlStopAt_ = transport_.uiPositionBeats();
    if (!midiLanes_.empty() && midiLanes_[0].scene >= 0) { // every Session slot of the take (specs/086)
        std::vector<RecordedCtl> ctls = std::move(ctlBatch_);
        ctlBatch_.clear();
        ctlStopPending_ = false;
        for (size_t k = 0; k < midiLanes_.size(); ++k)
            foldSessionLane(midiLanes_[k], static_cast<int32_t>(k), {}, ctls, true);
    } else if (!midiLanes_.empty()) { // every MIDI take lane (specs/086)
        std::vector<RecordedCtl> ctls = std::move(ctlBatch_);
        ctlBatch_.clear();
        ctlStopPending_ = false;
        for (size_t k = 0; k < midiLanes_.size(); ++k)
            foldMidiLane(midiLanes_[k], static_cast<int32_t>(k), {}, ctls, true, 0, false);
    }
    resetCtlFold();
}

// End ctl's range at `atLocal` (clip-local): what the clip held between the range's last point
// and there is replaced too; where the old curve goes on past it, a junction point at `atLocal`
// hands back to it with the value it had there.
void Engine::closeCtlRange(MidiClip& clip, int32_t ctl, double atLocal, double slotLen) {
    CtlFold& f = ctlFold_[ctl];
    const ControllerCurve* cur = clip.controller(ctl);
    if (!cur || !f.hasCommitted) return;
    const double lastL =
        slotLen > 0.0 ? std::fmod(std::max(0.0, f.committed.beat), slotLen) : f.committed.beat - clip.startBeat;
    if (atLocal <= lastL + 1e-9) return;
    // The value the curve had there before this range replaced anything (rest when it had none).
    const float old = f.before && !f.before->points.empty() ? f.before->valueAt(atLocal) : kCtlRest;
    std::vector<AutomationPoint> out;
    bool after = false, at = false;
    for (const auto& p : cur->points) {
        if (p.beat > lastL + 1e-9 && p.beat < atLocal - 1e-9) continue;
        if (p.beat >= atLocal - 1e-9) after = true;
        if (std::fabs(p.beat - atLocal) < 1e-9) at = true;
        out.push_back(p);
    }
    if (after && !at) {
        // Hold the range's last value up to the junction, then hand back to the old curve.
        if (!ctlIsSwitch(ctl) && atLocal - kCtlJunction > lastL + 1e-9 && old != f.committed.value)
            out.push_back({atLocal - kCtlJunction, f.committed.value, 0.0f});
        // ...and from there on the old curve plays its own shape (#591).
        const float tail = f.before && !ctlIsSwitch(ctl)
                               ? ctlPieceCurve(f.before->points, atLocal, std::numeric_limits<double>::infinity())
                               : 0.0f;
        out.push_back({atLocal, old, tail});
    }
    clip.setController(ctl, std::move(out));
    f.before.reset();
}

// --- audio thread ----------------------------------------------------------

void Engine::render(float* out, float* cue, int32_t numFrames) {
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
    dsp::ScopedNoDenormals noDenormals;
    const auto t0 = std::chrono::steady_clock::now();
    deviceBlock_ = true; // a deadline, whatever the gap since the last block
    phaseNs_ = 0.0;
    {
        // External MIDI (specs/115): this block's first frame is heard now plus the output
        // latency, so the synth's notes are sent to land with Nota's own sound.
        const double rate = transport_.sampleRate() > 0.0 ? transport_.sampleRate() : 48000.0;
        const auto now = static_cast<uint64_t>(std::chrono::duration_cast<std::chrono::nanoseconds>(t0.time_since_epoch()).count());
        midiClock_.sampleRate.store(rate, std::memory_order_relaxed);
        midiClock_.realtime.store(true, std::memory_order_relaxed);
        midiClock_.blockNs.store(now + static_cast<uint64_t>(std::max(0, audioOutputLatencyFrames()) * 1e9 / rate),
            std::memory_order_relaxed);
        midiClock_.serial.fetch_add(1, std::memory_order_release);
    }
    processBlock(out, cue, numFrames);
    // The transport's rate, as mixGraph sizes by (a device-block render in tests has no device).
    if (phaseNs_ > 0.0 && numFrames > 0 && transport_.sampleRate() > 0.0)
        adjustPoolSizing((double)std::chrono::duration_cast<std::chrono::nanoseconds>(
                             std::chrono::steady_clock::now() - t0).count(),
            1e9 * numFrames / transport_.sampleRate());
    // DSP load = render time / block budget, smoothed (Phase 11). Live-device
    // path only; renderOffline stays untimed.
    const double sr = sampleRate();
    if (sr > 0.0 && numFrames > 0) {
        const double elapsed = std::chrono::duration<double>(std::chrono::steady_clock::now() - t0).count();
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
// sizing), and eases back toward the single-thread cost while phases take under half their time.
void Engine::adjustPoolSizing(double totalNs, double periodNs) {
    const double serial = std::max(0.0, totalNs - phaseNs_);
    serialNs_ += (serial - serialNs_) / 16.0;
    if (!rtParallel_) return;
    const double room = std::max(0.25 * periodNs, periodNs - serialNs_);
    const bool overrun = totalNs > periodNs && phaseNs_ > room && serial < periodNs;
    overrunShare_ += ((overrun ? 1.0 : 0.0) - overrunShare_) / 32.0;
    if (overrunShare_ > kOverrunShare) {
        sizeWorkNs_ = std::min(std::max(sizeWorkNs_, leafWorkNs_) * 5 / 4, std::max(parWorkNs_, leafWorkNs_));
        overrunShare_ = 0.0;
    } else if (phaseNs_ < 0.5 * room) {
        sizeWorkNs_ -= (sizeWorkNs_ - leafWorkNs_) / 64;
    }
}

void Engine::renderOffline(float* out, int32_t frames, double sampleRate) {
    if (sampleRate > 0.0) transport_.setSampleRate(sampleRate);
    renderOffline(out, frames);
}

void Engine::renderOffline(float* out, int32_t frames) {
    // Offline rendering re-prepares and processes the graph on the calling thread — with the
    // device live that would race the audio thread. Callers stop the backend first; enforce it.
    if (isRunning()) {
        std::fill(out, out + static_cast<size_t>(frames) * 2, 0.0f);
        return;
    }
    stopPreview(); // audition must never bleed into a bounce (M7-4a)
    if (transport_.sampleRate() <= 0) transport_.setSampleRate(44100.0);
    const double sr = transport_.sampleRate();
    // Re-prepare every node for the render rate ONCE, only when it actually changed (an export
    // bounces in chunks: re-preparing every chunk would reset each instrument/device/plugin's
    // DSP state and click at each block seam). This also re-rates the master + racks + MIDI FX
    // and reconfigures warp streams (their pitch/window sizes are baked from the device rate —
    // a higher export rate would otherwise play warped clips too fast).
    if (sr != preparedSR_) {
        propagateSampleRate(sr);
        reconfigureAllWarpStreams();
        recomputePdc();
        preparedSR_ = sr;
    }
    const int32_t need = std::clamp(frames, 1, kMaxBlock);
    if (need > preparedBlockCap_) ensureBlockCapacity(need);
    deviceBlock_ = false; // export/freeze: no deadline, every render thread
    // External MIDI (specs/115): an offline render counts frames, it doesn't run in real time —
    // messages are stamped on that count and sent at once (tests read them back).
    midiClock_.sampleRate.store(sr, std::memory_order_relaxed);
    midiClock_.realtime.store(false, std::memory_order_relaxed);
    midiClock_.blockNs.store(static_cast<uint64_t>(static_cast<double>(offlineFrames_) * 1e9 / sr), std::memory_order_relaxed);
    midiClock_.serial.fetch_add(1, std::memory_order_release);
    offlineFrames_ += static_cast<uint64_t>(std::max(0, frames));
    processBlock(out, nullptr, frames); // no Cue in a bounce (specs/089 FR-016)
}

void Engine::endCountIn() {
    countInActive_ = false;
    uiCountIn_.store(0.0, std::memory_order_relaxed);
    captureGate_.store(true, std::memory_order_relaxed);
}

// A Session take counted in (#158): its slot starts as the transport rolls, on that sample,
// rather than on the next launch quantum. No-op when no take is waiting.
void Engine::launchCountInSlot() {
    if (const int32_t sc = countInLaunchScene_.exchange(-1, std::memory_order_acq_rel); sc >= 0)
        if (auto* sp = recordSlotPlayer_.load(std::memory_order_acquire)) sp->requestLaunch(sc, 0.0);
}

void Engine::applyLaunchCancel(Graph* g, const Command& c) {
    if (!g) return;
    const uint64_t target = static_cast<uint64_t>(static_cast<uint32_t>(c.i0)) |
                            (static_cast<uint64_t>(static_cast<uint32_t>(c.i1)) << 32);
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

bool Engine::isUnderGroup(const Graph& g, const Track& t, int32_t groupId) {
    if (groupId < 0) return false;
    for (int32_t a = t.groupId(), hops = 0; a >= 0 && hops < 64; ++hops) {
        if (a == groupId) return true;
        int32_t parent = -1;
        for (auto& o : g.tracks)
            if (o->id() == a) {
                parent = o->groupId();
                break;
            }
        a = parent;
    }
    return false;
}

void Engine::drainCommands(Graph* g) {
    Command c;
    while (commands_.pop(c)) {
        switch (c.type) {
        case CommandType::SetToneEnabled: toneEnabled_ = (c.i0 != 0); break;
        case CommandType::SetFrequency: frequency_ = c.f0; break;
        case CommandType::TransportPlay:
            if (c.i0 > 0 && !transport_.isPlaying()) { // count-in first (i0 = bars)
                countInActive_ = true;
                countInPos_ = 0.0;
                countInTotal_ = static_cast<double>(c.i0) * std::max(1, transport_.beatsPerBar());
                lastCountInBeat_ = -1;
                uiCountIn_.store(countInTotal_, std::memory_order_relaxed);
                // Shut the capture here too, in command order: a Stop queued just before (a
                // retried take, #521) reopened the gate startCountIn() had shut.
                captureGate_.store(false, std::memory_order_release);
            } else {
                endCountIn();
                transport_.play();
                launchCountInSlot(); // Play pressed during a Session take's count-in
            }
            break;
        case CommandType::TransportStop:
            endCountIn();
            transport_.stop();
            if (hybrid_) hybrid_->invalidate(false);
            break;
        case CommandType::SetBpm:
            transport_.setBpm(c.d0);
            if (hybrid_) hybrid_->invalidate(false);
            break;
        case CommandType::SetTimeSignature: transport_.setTimeSignature(c.i0, c.i1); break;
        case CommandType::SetLoop:
            transport_.setLoop(c.i0 != 0, c.d0, c.d1);
            if (hybrid_) hybrid_->invalidate(false);
            break;
        case CommandType::SetMetronome: transport_.setMetronome(c.i0 != 0); break;
        case CommandType::ReleaseNote:
            if (c.i1 >= 0 && c.i1 < 128) {
                int k = 0, free = -1;
                while (k < 16 && releaseTrack_[k] != c.i0) {
                    if (free < 0 && releaseTrack_[k] < 0) free = k;
                    ++k;
                }
                if (k == 16) k = free >= 0 ? free : 0; // a full table reuses the first entry
                if (releaseTrack_[k] != c.i0) {
                    releaseTrack_[k] = c.i0;
                    for (auto& w : releasePitches_[k]) w = 0;
                }
                releasePitches_[k][c.i1 >> 5] |= 1u << (c.i1 & 31);
            }
            break;
        case CommandType::TrackNotesOff:
            if (notesOffCount_ < 8) notesOffTracks_[notesOffCount_++] = c.i0;
            break;
        case CommandType::CancelSessionLaunch: applyLaunchCancel(g, c); break;
        case CommandType::Seek:
            seekedWhileRolling_ |= transport_.isPlaying(); // a jump mid-playback, not Stop→Seek→Play
            transport_.seekBeats(c.d0);
            seekedThisBlock_ = true;
            if (hybrid_) hybrid_->invalidate(false);
            break;
        case CommandType::TakeRestart: // specs/078: the blocks from here belong to the retried take
            if ((c.i1 & 4) != 0) { // a take started normally: the current epoch, nothing waits
                rtTakeEpoch_ = static_cast<uint32_t>(c.i0);
                rtWaitScene_ = -1;
            } else if ((c.i1 & 2) != 0) { // a Session MIDI take: from when its slot relaunches
                rtPendingEpoch_ = static_cast<uint32_t>(c.i0);
                rtWaitScene_ = static_cast<int32_t>(c.d0);
            } else {
                rtTakeEpoch_ = static_cast<uint32_t>(c.i0);
                rtTakeRestart_ = true;
                rtWaitScene_ = -1;
            }
            if ((c.i1 & 1) != 0) captureGate_.store(true, std::memory_order_release);
            break;
        case CommandType::None: break;
        }
    }
}

// The live-recording preview (#56): copy the notes being held into the take (live input,
// then routed MIDI) behind the sequence counter — odd while writing, so a reader that sees an
// odd or changed value retries. Wait-free and fixed-size; an idle engine with an empty snapshot writes nothing.
void Engine::publishHeldSnapshot(double nowBeat) {
    const bool rec = recording_.load(std::memory_order_relaxed);
    if (!rec && heldCount_.load(std::memory_order_relaxed) == 0) return; // idle: already empty
    const uint32_t s = heldSeq_.load(std::memory_order_relaxed);
    heldSeq_.store(s + 1, std::memory_order_relaxed);
    std::atomic_thread_fence(std::memory_order_release);
    int32_t n = 0;
    if (rec) {
        auto put = [&](int32_t pitch, int32_t source, double start, float vel) {
            if (n >= kMaxHeldSnap) return;
            HeldSnapSlot& h = heldSnap_[n++];
            h.pitch.store(pitch, std::memory_order_relaxed);
            h.source.store(source, std::memory_order_relaxed);
            h.startBeat.store(start, std::memory_order_relaxed);
            h.velocity.store(vel, std::memory_order_relaxed);
        };
        const RtMidiLane& L = rtMidiLanes_[0]; // the preview shows the first lane's track
        for (int p = 0; p < 128; ++p)
            if (L.pendingActive[p]) put(p, 0, L.pendingStart[p], L.pendingVel[p]);
        for (int i = 0; i < L.routedNotes.size(); ++i) {
            const auto& note = L.routedNotes.at(i); put(note.pitch, 1, note.start, note.velocity);
        }
    }
    heldCount_.store(n, std::memory_order_relaxed);
    heldNow_.store(nowBeat, std::memory_order_relaxed);
    heldSeq_.store(s + 2, std::memory_order_release);
}

void Engine::drainLiveMidi(Graph* g, double blockStartBeat, bool playing) {
    liveCount_ = 0;
    liveExprCount_ = 0;
    liveReleaseCount_ = 0;
    const bool rec = recording_.load(std::memory_order_relaxed);

    // When recording into a Session slot, time notes against the slot's own loop
    // clock (localBeats holds this block's start position) instead of the global
    // transport, so overdubs land at the right spot in the loop. During a count-in the
    // transport holds still and notes are timed back from the take start (#56) — for a slot
    // take, back from the slot's start (#158).
    SessionPlayer* slot = recordSlotPlayer_.load(std::memory_order_acquire);
    const double slotLen = recordSlotLen_.load(std::memory_order_relaxed);
    const bool timed = playing || countInActive_; // the timeline has a position for an event
    const double nowBeat = slot ? (countInActive_     ? countInClockOffset()
                                      : slotLen > 0.0 ? std::fmod(slot->localBeats, slotLen)
                                                      : slot->localBeats)
                                : blockStartBeat + countInClockOffset();
    captureNow_ = nowBeat;

    // The take's MIDI lanes (specs/086): a track-addressed note (Nota Remote) records on its own
    // track's lane; ordinary live input on every lane whose MIDI input filter it passes.
    rtMidiLaneCount_ = std::clamp(midiLaneCount_.load(std::memory_order_acquire), 0, kMaxMidiTakeLanes);
    for (int32_t k = 0; k < rtMidiLaneCount_; ++k) {
        const int32_t tid = midiLaneTrack_[static_cast<size_t>(k)].load(std::memory_order_relaxed);
        RtMidiLane& L = rtMidiLanes_[static_cast<size_t>(k)];
        if (L.trackId != tid) { // another track's lane now (or closed): start clean
            L.clear();
            L.trackId = tid;
            rtLaneWasLive_[k] = false;
        }
        L.routedInput = false;
        if (g) for (const auto& track : g->tracks) if (track->id() == tid) {
            L.routedInput = track->midiSourceCount() > 0 || track->liveHeld->captureFanIn.hasSources(); break;
        }
        rtLaneFilter_[k] = midiLaneFilter_[static_cast<size_t>(k)].load();
        // The lane's clock: the take's (the first slot, or the transport); a Session slot that
        // joined the take (specs/086) times on its own loop and records once it plays.
        rtLaneNow_[k] = nowBeat;
        rtLaneSlotLen_[k] = slotLen;
        rtLaneSlot_[k] = slot != nullptr;
        rtLaneLive_[k] = true;
        const SessionLaneSlots* ls = laneSlotsHist_.live();
        SessionPlayer* lp = ls ? ls->player[static_cast<size_t>(k)] : nullptr;
        if (k > 0 && lp && lp != slot) {
            const double len = ls->len[static_cast<size_t>(k)];
            rtLaneSlot_[k] = true;
            rtLaneSlotLen_[k] = len;
            rtLaneLive_[k] = lp->playing.load(std::memory_order_relaxed) == ls->scene[static_cast<size_t>(k)];
            rtLaneNow_[k] = len > 0.0 ? std::fmod(lp->localBeats, len) : lp->localBeats;
        }
        rtLaneJustLive_[k] = rec && rtLaneLive_[k] && !rtLaneWasLive_[k];
        rtLaneWasLive_[k] = rec && rtLaneLive_[k];
        // The lane's input filter changed (specs/115 FR-005): as monitoring does, a note whose
        // every input is no longer listed ends now, and only that one.
        const MidiInputFilter& lf = rtLaneFilter_[k];
        if (L.ownersFilter.allMask != lf.allMask || L.ownersFilter.mask != lf.mask) {
            L.ownersFilter = lf;
            for (int p = 0; p < 128; ++p) {
                if (!L.pendingActive[p] || L.ownerN[p] == 0) continue;
                for (int o = L.ownerN[p] - 1; o >= 0; --o)
                    if (L.ownerSrc[p][o] != kTargetedOwner && !lf.accepts(L.ownerSrc[p][o], L.ownerCh[p][o]))
                        L.dropOwner(p, o);
                if (L.ownerN[p] == 0 && rec && timed) closeRecordedNote(k, p);
                else if (L.ownerN[p] == 0) L.pendingActive[p] = false;
            }
        }
    }
    // A retried Session MIDI take begins when its slot has relaunched: until then what is
    // played carries the old epoch and stays out (specs/078).
    if (rtWaitScene_ >= 0 && slot && slot->pendingSlot() != rtWaitScene_ &&
        slot->playing.load(std::memory_order_relaxed) == rtWaitScene_) {
        rtTakeEpoch_ = rtPendingEpoch_;
        rtTakeRestart_ = true;
        rtWaitScene_ = -1;
    }
    // A retry (TakeRestart) starts a fresh take even when this thread never saw recording off.
    const bool restarted = rtTakeRestart_;
    rtTakeRestart_ = false;
    const bool takeStarted = rec && (!prevRecording_ || restarted);
    // A retried take restarts from a playhead that jumped back: keys still held join it at its
    // start, not at a press beat from the take that was thrown away.
    routedSeedFromNow_ = restarted;
    if (rec != prevRecording_ || restarted) {
        if (!rec && prevRecording_) for (int k = 0; k < int(rtMidiLanes_.size()); ++k) {
            auto& L = rtMidiLanes_[k];
            for (int i = 0; i < L.routedNotes.size(); ++i) {
                const auto& note = L.routedNotes.at(i);
                RecordedNote rn{note.pitch, note.start, std::max(0.0, L.routedEnd - note.start), note.velocity, recordPass_};
                rn.lane = k; rn.routedToken = note.token; pushRecorded(rn);
            }
        }
        for (auto& L : rtMidiLanes_) L.clear();
    }
    if (takeStarted) { // a new take: pass 0, the loop record mode as set now
        recordPass_ = 0;
        passTriggered_ = false;
        passReplace_ = loopRecordReplace_.load(std::memory_order_relaxed);
        replaceUpTo_.store(0, std::memory_order_release);
    }
    prevRecording_ = rec;
    // Every live event plays at offset 0 and the render sorts offs ahead of ons at one
    // offset, so a pitch's on and off landing in the same block (a quick tap, a finger
    // sliding over pads, a phone's notes arriving in one Wi-Fi burst) would play
    // off-then-on and hang the note. A pitch's second event — and anything past the
    // block's capacity — waits for the next block, with everything queued behind it.
    uint32_t seen[4] = {};
    MidiEvent e;
    for (;;) {
        if (liveCarried_) {
            e = liveCarry_;
            liveCarried_ = false;
        } else if (!liveMidi_.pop(e) && !remoteMidi_.pop(e))
            break;
        if (e.expr >= 0) { // expression: keep the latest per (track, pitch, dim), never carried
            int k = 0;
            while (k < liveExprCount_ &&
                   (liveExpr_[k].pitch != e.pitch || liveExpr_[k].expr != e.expr || liveExpr_[k].trackId != e.trackId ||
                       liveExpr_[k].source != e.source || liveExpr_[k].channel != e.channel)) // per input (specs/086)
                ++k;
            if (k < liveExprCount_) liveExpr_[k].velocity = e.velocity;
            else if (liveExprCount_ < kMaxLiveExpr)
                liveExpr_[liveExprCount_++] = e;
            continue;
        }
        if (e.expr == kLiveReleaseExpr) { // a track disarmed: release, the keys stay down
            if (liveReleaseCount_ >= kMaxLiveRelease) {
                liveCarry_ = e;
                liveCarried_ = true;
                break;
            }
            liveRelease_[liveReleaseCount_++] = e.trackId;
            continue;
        }
        const bool valid = e.pitch >= 0 && e.pitch < 128;
        const uint32_t bit = valid ? 1u << (e.pitch & 31) : 0u;
        if (liveCount_ >= kMaxLive || (valid && (seen[e.pitch >> 5] & bit))) {
            liveCarry_ = e;
            liveCarried_ = true;
            break;
        }
        if (valid) seen[e.pitch >> 5] |= bit;
        liveEvents_[liveCount_++] = e;
        if (valid) { // keys down, recording or not (seeds a take started while they're held)
            liveDown_[e.pitch] = e.on;
            if (e.on) {
                livePressBeat_[e.pitch] = timed ? nowBeat : std::numeric_limits<double>::quiet_NaN();
                livePressVel_[e.pitch] = e.velocity;
                livePressTrack_[e.pitch] = e.trackId;
                livePressSource_[e.pitch] = e.source;
                livePressChannel_[e.pitch] = e.channel;
            }
        }
        if (rec && timed && valid)
            for (int32_t k = 0; k < rtMidiLaneCount_; ++k) {
                RtMidiLane& L = rtMidiLanes_[static_cast<size_t>(k)];
                const int p = e.pitch;
                // Who the note belongs to, by the rules monitoring plays it by (liveNotesFor): a
                // track-addressed event is the lane's own; two inputs on one key are one note,
                // started by the first press and ended by the last input to let go. A note the
                // lane holds ends on its off from an input that holds it, even if the lane's
                // input changed since.
                const int src = e.trackId >= 0 ? kTargetedOwner : e.source;
                const int owner = L.pendingActive[p] ? L.ownerOf(p, src, e.channel) : -1;
                if (!laneTakes(k, e) && (e.on || owner < 0)) continue;
                if (e.on) {
                    if (!rtLaneLive_[k]) continue; // its slot hasn't started yet
                    if (L.pendingActive[p]) {
                        // Already sounding for another input: that input joins the one note.
                        // The only holder pressing again restarts it, as the instrument hears.
                        if (owner < 0 || L.ownerN[p] > 1) {
                            L.addOwner(p, src, e.channel);
                            continue;
                        }
                        closeRecordedNote(k, p);
                    }
                    L.pendingActive[p] = true;
                    L.pendingStart[p] = rtLaneNow_[k];
                    L.pendingVel[p] = e.velocity;
                    L.ownerN[p] = 0;
                    L.addOwner(p, src, e.channel);
                    if (!rtLaneSlot_[k]) triggerPassReplace();
                } else if (L.pendingActive[p]) {
                    if (owner >= 0) L.dropOwner(p, owner);
                    else if (L.ownerN[p] > 0) continue; // let go on an input that doesn't hold it
                    if (L.ownerN[p] > 0) continue;       // another input still holds the key
                    closeRecordedNote(k, p);
                }
            }
    }
    // Keys still down once this block's events are in join a take that starts here, from
    // where they started: their press beat if the transport was rolling (or counting in),
    // else the take's first moment — the count-in's first beat, or the record start. A slot
    // take starts them at the slot's current position. Seeding after the drain keeps out a
    // key whose release was already queued when Record was pressed.
    // A slot that joined the take picks up the keys held when it starts recording, too.
    bool laneStarted = false;
    for (int32_t k = 0; k < rtMidiLaneCount_; ++k) laneStarted |= rtLaneJustLive_[k];
    if (takeStarted || laneStarted)
        for (int p = 0; p < 128; ++p) {
            if (!liveDown_[p]) continue;
            MidiEvent held{true, p, livePressVel_[p], livePressTrack_[p]};
            held.source = livePressSource_[p];
            held.channel = livePressChannel_[p];
            for (int32_t k = 0; k < rtMidiLaneCount_; ++k) {
                RtMidiLane& L = rtMidiLanes_[static_cast<size_t>(k)];
                if (L.pendingActive[p] || !rtLaneLive_[k] || !(takeStarted || rtLaneJustLive_[k]) || !laneTakes(k, held))
                    continue;
                L.pendingActive[p] = true;
                L.pendingStart[p] =
                    (rtLaneSlot_[k] || restarted || std::isnan(livePressBeat_[p])) ? rtLaneNow_[k] : livePressBeat_[p];
                L.pendingVel[p] = livePressVel_[p];
                L.ownerN[p] = 0;
                L.addOwner(p, held.trackId >= 0 ? kTargetedOwner : held.source, held.channel);
            }
        }
    if (rec && timed && liveExprCount_ > 0) captureLiveExpr(); // on each lane's clock

    // Recorded controllers (specs/020): the block's coalesced instrument-wide controllers that
    // reach the take, on the capture clock. A take starts with every controller already away
    // from rest (a pedal held down when Record is pressed), at the record start.
    // Each lane from the inputs its track listens to: a pedal held on one keyboard doesn't seed
    // the take of a track that plays from another (specs/086).
    if (rec && takeStarted) {
        for (int32_t c = 0; c < kCtlCount; ++c) {
            if (ctlIsReserved(c) || liveCtlTouch_[c].load(std::memory_order_relaxed) == 0) continue; // never moved
            for (int32_t k = 0; k < rtMidiLaneCount_; ++k) {
                if (rtMidiLanes_[static_cast<size_t>(k)].trackId < 0 || !rtLaneLive_[k] || rtMidiLanes_[k].routedInput) continue;
                const float v = laneStartCtl(k, c);
                if (v == kCtlRest) continue;
                RecordedCtl x{c, rtLaneSlot_[k] ? rtLaneNow_[k] : blockStartBeat, v, recordPass_};
                x.lane = k;
                pushRecordedCtl(x);
            }
        }
    }
    if (rec && timed)
        for (int i = 0; i < liveExprCount_; ++i) {
            const MidiEvent& e = liveExpr_[i];
            if (e.expr < kCtlDimBase) continue;
            for (int32_t k = 0; k < rtMidiLaneCount_; ++k) {
                if (!rtLaneLive_[k] || !laneTakes(k, e) || rtMidiLanes_[k].routedInput) continue;
                RecordedCtl x{e.expr - kCtlDimBase, rtLaneNow_[k], e.velocity, recordPass_};
                x.lane = k;
                pushRecordedCtl(x);
            }
        }
}

void Engine::closeRecordedNote(int32_t lane, int pitch) {
    RtMidiLane& L = rtMidiLanes_[static_cast<size_t>(lane)];
    if (!L.pendingActive[pitch]) return;
    double len = rtLaneNow_[lane] - L.pendingStart[pitch];
    if (rtLaneSlot_[lane] && len < 0.0) len += rtLaneSlotLen_[lane]; // wrapped past the loop end
    RecordedNote rn{pitch, L.pendingStart[pitch], len, L.pendingVel[pitch], recordPass_};
    rn.lane = lane;
    pushRecorded(rn);
    L.pendingActive[pitch] = false;
    L.ownerN[pitch] = 0;
}

// Does this block's lane `lane` record `e`? A track-addressed event only on its own track's
// lane; live input through the lane track's MIDI input filter (specs/086).
bool Engine::laneTakes(int32_t lane, const MidiEvent& e) const {
    const int32_t tid = rtMidiLanes_[static_cast<size_t>(lane)].trackId;
    if (tid < 0) return false;
    if (e.trackId >= 0) return e.trackId == tid;
    return rtLaneFilter_[lane].accepts(e.source, e.channel); // the same rule the track monitors by (FR-004)
}

float Engine::laneStartCtl(int32_t lane, int32_t ctl) const {
    const int32_t tid = rtMidiLanes_[static_cast<size_t>(lane)].trackId;
    const MidiInputFilter& f = rtLaneFilter_[lane];
    uint32_t best = 0;
    float v = kCtlRest;
    auto take = [&](const LiveCtlIn& in) {
        const uint32_t st = in.stamp.load(std::memory_order_relaxed);
        if (st <= best) return;
        best = st;
        v = in.value.load(std::memory_order_relaxed);
    };
    if (liveCtlTrack_[ctl].channel.load(std::memory_order_relaxed) == tid) take(liveCtlTrack_[ctl]);
    for (int32_t i = 0; i < kCtlInputs; ++i) {
        const int32_t src = i - 1; // as laneTakes: no device passes the all-inputs filter only
        const LiveCtlIn& in = liveCtlIn_[i][ctl];
        if (in.stamp.load(std::memory_order_relaxed) <= best) continue;
        if (!f.accepts(src, in.channel.load(std::memory_order_relaxed))) continue;
        take(in);
    }
    return v;
}

int32_t Engine::midiLaneOfRt(int32_t trackId) const {
    // Match the filters/clocks captured by drainLiveMidi for this block. A
    // concurrent authoring toggle must not pick an unsampled new take lane.
    if (!prevRecording_) return -1;
    for (int32_t k = 0; k < rtMidiLaneCount_; ++k)
        if (rtMidiLanes_[static_cast<size_t>(k)].trackId == trackId) return k;
    return -1;
}

// Recorded MPE: the block's (coalesced) live expression for a note being recorded becomes a
// point on that note's curve, timed from its start. Notes still held keep growing theirs; the
// message thread pairs them with the RecordedNote at note-off (poll). Audio thread.
void Engine::captureLiveExpr() {
    for (int i = 0; i < liveExprCount_; ++i) {
        const MidiEvent& e = liveExpr_[i];
        if (e.pitch < 0 || e.pitch > 127 || e.expr < 0 || e.expr >= kExprDims)
            continue; // instrument-wide: not per note
        for (int32_t k = 0; k < rtMidiLaneCount_; ++k) {
            const RtMidiLane& L = rtMidiLanes_[static_cast<size_t>(k)];
            if (!L.pendingActive[e.pitch] || !laneTakes(k, e)) continue;
            double off = rtLaneNow_[k] - L.pendingStart[e.pitch];
            if (rtLaneSlot_[k] && rtLaneSlotLen_[k] > 0.0 && off < 0.0) off += rtLaneSlotLen_[k]; // wrapped past the loop end
            RecordedExpr x{e.pitch, L.pendingStart[e.pitch], e.expr, static_cast<float>(std::max(0.0, off)), e.velocity};
            x.lane = k;
            pushRecordedExpr(x);
        }
    }
}

// Append a track's own note events (clips while playing + live input when armed/auditioned).
int Engine::gatherInstrumentNotes(
    Track& t, MidiEv* evs, int n, int32_t frames, double blockStart, double spb, bool playing, ExprEv* xev, int* xn) {
    if (playing) {
        const double tsr = transport_.sampleRate() > 0.0 ? transport_.sampleRate() : 44100.0;
        const double msToS = tsr / 1000.0;
        const double trackShiftS = t.midiOffsetMs() * msToS;
        const ArticulationTable* artTable = t.articulationTable.get();
        const bool mapped = transport_.hasTempoMap();
        const double seamEnd = mapped ? blockStart + seamEndSamples_ - transport_.playheadSamples() : seamEndSamples_;
        const TempoMap* tmap = transport_.tempoMap();
        const double tplay = transport_.playheadSamples();
        const bool unshifted = !artTable && trackShiftS == 0.0;
        const TimelineIndex* idx = (spb > 0.0) ? t.timelineIndex.get() : nullptr;

        auto gatherMode = [&]<bool Shifted, bool Mapped>() {
            auto appendNote = [&](const MidiClip& clip, double clipStart, double clipEnd, bool clipActive, bool hasVel,
                                  const Note& note) {
                double shiftS = 0.0;
                if constexpr (Shifted)
                    shiftS = artTable ? trackShiftS + articulationOffsetMs(artTable, note.articulation) * msToS
                                      : trackShiftS;
                if (note.startBeat >= clip.lengthBeats || note.startBeat + note.lengthBeats <= 0.0) return;
                auto at = [&](double clipBeat) {
                    if constexpr (Mapped) return renderSampleAtBeat(clip.startBeat + clipBeat, blockStart, spb);
                    else
                        return clipStart + clipBeat * spb;
                };
                const double nominalOn = at(std::max(0.0, note.startBeat));
                double nominalOff = at(note.startBeat + note.lengthBeats);
                if (nominalOff > clipEnd) nominalOff = clipEnd;
                const double onS = Shifted ? nominalOn + shiftS : nominalOn;
                const double offS = Shifted ? nominalOff + shiftS : nominalOff;
                float vel = note.velocity;
                if (hasVel) vel *= std::clamp(clip.velocityEnvelope.valueAt(note.startBeat), 0.0f, 1.0f);
                if (clipActive && onS >= blockStart && onS < blockStart + frames && n < 1024)
                    evs[n++] = {static_cast<int32_t>(onS - blockStart), true, note.pitch, vel,
                        static_cast<float>((offS - onS) / spb)};
                if (seamOffs_ && onS < seamEnd && offS >= seamEnd && n < 1024)
                    evs[n++] = {0, false, note.pitch, 0.0f};
                if (chaseNotes_ && clipActive && onS < blockStart && offS > blockStart && n < 1024)
                    evs[n++] = {0, true, note.pitch, vel};
                if (offS >= blockStart && offS < blockStart + frames && n < 1024)
                    evs[n++] = {static_cast<int32_t>(offS - blockStart), false, note.pitch, 0.0f};
                if (xev && note.expr && clipActive)
                    noteExprEvents(note, at(note.startBeat) + shiftS - blockStart, offS - blockStart, frames, spb,
                        xev, *xn, kMaxBlockExpr, tmap, tsr, tplay, clip.startBeat + note.startBeat, shiftS);
            };

            if (idx && !seamOffs_) {
                const double minShiftMs = t.midiOffsetMs() + idx->minArtOffsetMs();
                const double maxShiftMs = t.midiOffsetMs() + idx->maxArtOffsetMs();
                const double maxBps = Mapped ? (TimelineIndex::kMaxConservTempoBpm / 60.0) : (tsr / spb);
                const double maxBeatsPerMs = std::max(maxBps, tsr / spb) / 1000.0;
                const double padBefore = std::max(0.0, maxShiftMs) * maxBeatsPerMs + 0.05;
                const double padAfter = std::max(0.0, -minShiftMs) * maxBeatsPerMs + 0.05;
                const double b0 = (Mapped && tmap) ? tmap->beatAt(tplay / tsr) : blockStart / spb;
                const double b1 = (Mapped && tmap) ? tmap->beatAt((tplay + frames) / tsr) : (blockStart + frames) / spb;
                const double rawStart = std::min(b0, b1);
                const double rawEnd = std::max(b0, b1);
                const double qStart = rawStart - padBefore;
                const double qEnd = rawEnd + padAfter;

                if (xev) {
                    idx->forEachMidiClipInWindow(rawStart - 0.05, rawEnd + 0.05, -1.0, [&](int32_t ci) {
                        const MidiClip& clip = t.midiClips[static_cast<size_t>(ci)];
                        if (clip.active && !clip.controllers.empty())
                            clipCtlEndResets(clip, renderSampleAtBeat(clip.startBeat, blockStart, spb),
                                renderSampleAtBeat(clip.startBeat + clip.lengthBeats, blockStart, spb), blockStart,
                                frames, xev, *xn, kMaxBlockExpr);
                    });
                }
                idx->forEachMidiClipInWindow(qStart, qEnd, -1.0, [&](int32_t ci) {
                    const MidiClip& clip = t.midiClips[static_cast<size_t>(ci)];
                    const bool clipActive = clip.active;
                    const double clipStart = renderSampleAtBeat(clip.startBeat, blockStart, spb);
                    const double clipEnd = renderSampleAtBeat(clip.startBeat + clip.lengthBeats, blockStart, spb);
                    const bool hasVel = !clip.velocityEnvelope.points.empty();
                    idx->forEachNoteInClip(ci, qStart - clip.startBeat, qEnd - clip.startBeat, -1.0,
                        [&](int32_t noteIdx) {
                            appendNote(clip, clipStart, clipEnd, clipActive, hasVel,
                                clip.notes[static_cast<size_t>(noteIdx)]);
                        });
                    if (xev && clipActive && !clip.controllers.empty())
                        clipCtlEvents(clip, clipStart, clipEnd, blockStart, frames, spb, chaseNotes_, xev, *xn,
                            kMaxBlockExpr, tmap, tsr, tplay);
                });
            } else {
                for (const MidiClip& clip : t.midiClips.read()) {
                    const bool clipActive = clip.active;
                    const double clipStart = renderSampleAtBeat(clip.startBeat, blockStart, spb);
                    const double clipEnd = renderSampleAtBeat(clip.startBeat + clip.lengthBeats, blockStart, spb);
                    if (xev && clipActive && !clip.controllers.empty())
                        clipCtlEndResets(clip, clipStart, clipEnd, blockStart, frames, xev, *xn, kMaxBlockExpr);
                    const bool hasVel = !clip.velocityEnvelope.points.empty();
                    for (const Note& note : clip.notes)
                        appendNote(clip, clipStart, clipEnd, clipActive, hasVel, note);
                    if (xev && clipActive && !clip.controllers.empty())
                        clipCtlEvents(clip, clipStart, clipEnd, blockStart, frames, spb, chaseNotes_, xev, *xn,
                            kMaxBlockExpr, tmap, tsr, tplay);
                }
            }
        };
        if (mapped) {
            if (unshifted) gatherMode.template operator()<false, true>();
            else
                gatherMode.template operator()<true, true>();
        } else if (unshifted) {
            gatherMode.template operator()<false, false>();
        } else {
            gatherMode.template operator()<true, false>();
        }
    }
    // Notes a loop record replace removed from this track's take: release them (once), unless
    // the player is holding that key live.
    for (int k = 0; k < 16; ++k) {
        if (releaseTrack_[k] != t.id()) continue;
        for (int p = 0; p < 128 && n < 1024; ++p)
            if ((releasePitches_[k][p >> 5] >> (p & 31)) & 1u && !liveDown_[p]) evs[n++] = {0, false, p, 0.0f};
        for (auto& w : releasePitches_[k]) w = 0;
        releaseTrack_[k] = -1;
    }
    // Live notes reach a track when it's armed, or when it's the audition target
    // (so clicking a rack/drum pad plays it without arming/recording).
    // A track-addressed event (Nota Remote) plays only its own track.
    const bool takesUntargeted = t.armed() || t.id() == auditionTrackId_.load(std::memory_order_relaxed);
    return liveNotesFor(t, takesUntargeted, true, takesUntargeted, evs, n);
}

int Engine::liveNotesFor(const Track& t, bool untargeted, bool targeted, bool stillTakes, MidiEv* evs, int n) {
    Track::LiveHeld* held = t.liveHeld.get();
    // The input filter changed since the held notes were last checked (specs/115 FR-005): a note
    // whose every input is no longer listed ends now — the key may never come up on an input the
    // track still hears. A sustain pedal held on an input that is taken off goes up too, whether
    // or not keys are still down (unless a listed input still holds it). Notes another listed
    // input also holds, and other tracks' notes, are untouched.
    if (held && held->inputGen != t.midiInputGen()) {
        held->inputGen = t.midiInputGen();
        const MidiInputFilter f = t.midiInput();
        for (int p = 0; p < 128 && n < 1024; ++p) {
            if (!((held->bits[p >> 6] >> (p & 63)) & 1u)) continue;
            int k = 0;
            for (int o = 0; o < held->ownerN[p]; ++o) {
                const int8_t s = held->ownerSrc[p][o], c = held->ownerCh[p][o];
                if (f.accepts(s, c)) {
                    held->ownerSrc[p][k] = s;
                    held->ownerCh[p][k++] = c;
                }
            }
            if (k == 0 && held->ownerN[p] > 0) {
                held->bits[p >> 6] &= ~(1ull << (p & 63));
                evs[n++] = {0, false, p, 0.0f};
            }
            held->ownerN[p] = static_cast<uint8_t>(k);
        }
        bool pedalGone = false;
        for (size_t i = 0; i < held->pedalOwners.size(); ++i)
            for (int c = 0; c < 16; ++c)
                if (((held->pedalOwners[i] >> c) & 1u) && !f.accepts(static_cast<int>(i) - 1, c)) {
                    held->pedalOwners[i] = static_cast<uint16_t>(held->pedalOwners[i] & ~(1u << c));
                    pedalGone = true;
                }
        if (pedalGone && !held->pedalHeld()) held->pedalRelease = true; // sent with the block's live controllers
    }
    for (int i = 0; i < liveCount_ && n < 1024; ++i) {
        const MidiEvent& le = liveEvents_[i];
        // A note it is holding still ends with its own input's off, even if the filter would now
        // turn that input away (specs/086) — and only an input that holds it: the same key let go
        // on another keyboard isn't this note's. Two inputs on one key sound one note, ended by the
        // last to let go (specs/115).
        int owner = -1;
        if (!le.on && held && le.pitch >= 0 && le.pitch < 128 && ((held->bits[le.pitch >> 6] >> (le.pitch & 63)) & 1u))
            for (int o = 0; o < held->ownerN[le.pitch]; ++o)
                if (held->ownerSrc[le.pitch][o] == le.source && held->ownerCh[le.pitch][o] == le.channel) owner = o;
        if (le.trackId >= 0 ? !targeted || le.trackId != t.id()
                            : !untargeted || (!passesMidiInput(t, le) && owner < 0))
            continue;
        if (!held || le.trackId >= 0 || le.pitch < 0 || le.pitch >= 128) {
            evs[n++] = {0, le.on, le.pitch, le.velocity};
            continue;
        }
        const int p = le.pitch;
        const uint64_t bit = 1ull << (p & 63);
        auto& cnt = held->ownerN[p];
        if (le.on) {
            const bool sounding = (held->bits[p >> 6] & bit) != 0;
            int o = 0;
            while (o < cnt && !(held->ownerSrc[p][o] == le.source && held->ownerCh[p][o] == le.channel)) ++o;
            if (o == cnt) { // a new input on this key (the oldest makes room)
                if (cnt == Track::LiveHeld::kOwners) {
                    for (int m = 1; m < cnt; ++m) {
                        held->ownerSrc[p][m - 1] = held->ownerSrc[p][m];
                        held->ownerCh[p][m - 1] = held->ownerCh[p][m];
                    }
                    --cnt;
                }
                held->ownerSrc[p][cnt] = static_cast<int8_t>(le.source);
                held->ownerCh[p][cnt] = static_cast<int8_t>(le.channel);
                ++cnt;
            }
            held->bits[p >> 6] |= bit;
            if (sounding && cnt > 1) continue; // already sounding for another input: one note
            evs[n++] = {0, true, p, le.velocity};
        } else {
            if (owner >= 0) {
                for (int m = owner + 1; m < cnt; ++m) {
                    held->ownerSrc[p][m - 1] = held->ownerSrc[p][m];
                    held->ownerCh[p][m - 1] = held->ownerCh[p][m];
                }
                --cnt;
            } else if (cnt > 0) {
                continue; // let go on an input that doesn't hold it: not this note's off
            }
            if (cnt > 0) continue; // another input still holds the key
            held->bits[p >> 6] &= ~bit;
            evs[n++] = {0, false, p, le.velocity};
        }
    }
    // Disarmed with keys down (#366): release the live notes it was given, unless it takes
    // live input again (re-armed, or the audition target).
    if (held && held->release) {
        held->release = false;
        if (!stillTakes) {
            for (int h = 0; h < 2; ++h) {
                uint64_t bits = held->bits[h];
                held->bits[h] = 0;
                for (uint64_t b = bits; b; b &= b - 1) held->ownerN[h * 64 + std::countr_zero(b)] = 0;
                while (bits && n < 1024) {
                    evs[n++] = {0, false, h * 64 + std::countr_zero(bits), 0.0f};
                    bits &= bits - 1;
                }
            }
        }
    }
    return n;
}

bool Engine::takesLiveEvent(const Track& t, const MidiEvent& e) const {
    if (e.trackId >= 0) return e.trackId == t.id();
    return (t.armed() && passesMidiInput(t, e)) || t.id() == auditionTrackId_.load(std::memory_order_relaxed);
}

// An untargeted live event reaches an armed track only through its MIDI input filter
// (specs/086); the audition target (a pad clicked in a device) takes everything.
bool Engine::passesMidiInput(const Track& t, const MidiEvent& e) const {
    return t.id() == auditionTrackId_.load(std::memory_order_relaxed) || t.acceptsMidiFrom(e.source, e.channel);
}

// The note-offs of the notes MIDI In started on a track and no longer ends (#504), appended to
// evs at the block start; the note-ons of a new route at the same offset sort after them.


// Live expression bypasses the MIDI FX chain (it is keyed by the pitch the player holds) and
// reaches an instrument the way live notes do: through its own track, or through the track
// it takes its MIDI from.


// A track's own MIDI *output* for this block: its clips + live input, drum-rack swing, then
// its own MIDI FX chain. This is what feeds the track's instrument and, via routing, any
// destination it forwards to — so the FX (arp etc.) run exactly once per block.
int Engine::computeInstrumentMidi(Track& t, MidiEv* evs, int32_t frames, double blockStart, double spb, bool playing,
    bool arrangementActive, ExprEv* xev, int* xn, const Graph* g, size_t trackIdx, bool routingBookOnly) {
    // Arrangement clips gather only when the Arrangement is active; live input (armed/audition)
    // is independent, so a session-only jam still lets you play instruments live.
    if (xn) *xn = 0;
    int n = gatherInstrumentNotes(t, evs, 0, frames, blockStart, spb, playing && arrangementActive, xev, xn);
    std::sort(evs, evs + n, midiEvLess);
    if (routingBookOnly) return n;

    // Drum Rack swing + humanize: nudge note-on sample offsets. Off-beat 1/16 hits
    // are pushed late by swing; humanize adds a small random jitter. The instrument
    // already receives these at sample accuracy (segmented render below), so shaping
    // the offsets here is all it takes. Off-events keep their time (drum one-shots
    // ignore note length). Delays that would spill past the block clamp to its end.
    if (auto* dr = dynamic_cast<DrumRack*>(t.instrument.get())) {
        const float sw = dr->swing(), hz = dr->humanize();
        if ((sw > 0.0f || hz > 0.0f) && spb > 0.0) {
            static thread_local uint32_t rng = 0x9E3779B9u; // tracks may run on the render pool
            const double sixteenth = spb * 0.25; // samples per 1/16 note
            // Hits on one step move together: one jitter per moment, not per note. Jittered
            // apart, an open and a closed hat on one step (one choke group) landed in a random
            // order and the open one was cut on random passes (#644).
            int32_t stepAt = -1;
            double stepJitter = 0.0;
            for (int k = 0; k < n; ++k) {
                if (!evs[k].on) continue;
                double delay = 0.0;
                if (sw > 0.0f) {
                    const long idx = std::lround((blockStart + evs[k].off) / sixteenth);
                    if (idx & 1L) delay += (double)sw * sixteenth * 0.6; // up to 60% of a 1/16
                }
                if (hz > 0.0f) {
                    if (evs[k].off != stepAt) {
                        stepAt = evs[k].off;
                        rng = rng * 1664525u + 1013904223u;
                        stepJitter = ((rng >> 9) & 0xFFFF) / 65535.0; // 0..1
                    }
                    delay += stepJitter * (double)hz * sixteenth * 0.35;
                }
                evs[k].off = std::clamp(evs[k].off + (int32_t)std::llround(delay), 0, frames - 1);
            }
            std::sort(evs, evs + n, midiEvLess);
        }
    }

    RoutingOutputScope::midi(t.liveHeld->routingInputActivity, n);
    // MIDI FX chain (arpeggiator etc.): transform the note events before the
    // instrument. Driven by the transport beat when playing, else the device's own
    // clock. The chain may consume/generate events, so re-sort afterwards.
    if (!t.midiEffects.empty()) {
        MidiEv scratch[1024];
        n = applyMidiEffects(t, evs, n, scratch, frames, spb > 0.0 ? blockStart / spb : 0.0, spb, playing);
        applyMidiCcRouting(t, g, trackIdx);
        std::sort(evs, evs + n, midiEvLess);
    } else if (t.instrument && t.instrument->asRack())
        applyMidiCcRouting(t, g, trackIdx); // Arps grouped into the Instrument Rack's chains (specs/044)
    t.updateMidiCv(evs, n); // MIDI→CV modulators read the post-FX note stream
    return n;
}

// MIDI pre-pass: compute each instrument track's own post-FX MIDI output into its
// per-position buffer (rs_->blockMidi). Runs once per block so each track's MIDI FX advance once;
// the render pass then feeds instruments from these buffers (own + routed sources').
void Engine::prepareSessionMidi(Graph* g, int32_t frames, double blockStart, double spb, bool playing) {
        for (const auto& track : g->tracks) {
            auto& t = *track;
            if (t.type() == TrackType::Return || t.type() == TrackType::Group || !t.sessionPlayer) continue;
            auto& sp = *t.sessionPlayer;
            if (playing) sessionPreApply(t, frames / spb);
            if (sp.maybeApply(blockStart / spb, frames / spb,
                    launchQuant_.load(std::memory_order_relaxed), seamOffs_)) {
                if (t.instrument && t.midiSourceCount() == 0) {
                    t.instrument->allNotesOff();
                    releaseHeldControllers(*t.instrument);
                }
                if (t.midiSourceCount() == 0) t.liveHeld->forgetRouted();
                t.liveHeld->resetMidiOutput();
                for (auto& md : t.midiEffects) if (md) md->reset();
            }
        }

}

void Engine::computeBlockMidi(
    Graph* g, int32_t frames, double blockStart, double spb, bool playing, bool arrangementActive) {
    const size_t nt = g ? g->tracks.size() : 0;
    // AR-6: never allocate here — publishRaw pre-sizes the vectors (and
    // every inner buffer) for each graph swap before it goes live. The guard
    // below is unreachable in practice; it neutralizes counts so no stale
    // MIDI can replay instead of growing.
    const size_t have = std::min({rs_->blockMidi.size(), rs_->blockMidiN.size(), rs_->blockMidiStart.size(),
        rs_->blockExpr.size(), rs_->blockExprN.size()});
    if (have < nt) {
        for (size_t i = 0; i < have; ++i) {
            rs_->blockMidiN[i] = 0;
            rs_->blockMidiStart[i] = {};
            rs_->blockExprN[i] = 0;
        }
        return;
    }
    const bool hybridActive = hybrid_ && hybrid_->beginRtActive();
    for (size_t i = 0; i < nt; ++i) {
        rs_->blockMidiN[i] = 0;
        rs_->blockExprN[i] = 0;
        Track& t = *g->tracks[i];
        // Audio/Group/Return tracks have no outgoing MIDI book. In particular, do not
        // touch their large shared LiveHeld storage on the ordinary audio fast path.
        if (t.type() != TrackType::Instrument) {
            if (rs_->blockMidiStart[i].mask) rs_->blockMidiStart[i] = {};
            continue;
        }
        const bool workerOwnsInstrument = hybridActive && hybrid_->isRtBlockWorkerServed(i, t.id());
        if (workerOwnsInstrument && !t.midiEffects.empty()) continue; // a graph edit may still be reclaiming the worker
        // The worker caches audio ahead of this callback. Keep the source's
        // current note/controller book in audible time for a new MIDI cable.
        // Scheduling a track without MIDI FX doesn't step any shared processors.
        auto& output = *t.liveHeld;
        const uint64_t bypassRevision = output.requestedMidiBypassRevision.load(std::memory_order_acquire);
        if (output.renderedMidiPipelineRevision != t.midiPipelineRevision || output.renderedMidiBypassRevision != bypassRevision) {
            output.renderedMidiPipelineRevision = t.midiPipelineRevision;
            output.renderedMidiBypassRevision = bypassRevision;
            output.resetMidiOutput();
            for (auto& md : t.midiEffects) if (md) md->reset();
        }
        output.applyMidiOutputReset();
        output.blockOutputEpoch = output.outputEpoch;
        auto& held = t.liveHeld->midiKey;
        const bool sessionActive = t.sessionPlayer && t.sessionPlayer->playing.load(std::memory_order_relaxed) >= 0
            && !(t.frozen() && t.frozenBuf) && t.id() != freezeCaptureTrackId_.load(std::memory_order_relaxed);
        const bool timeline = playing && arrangementActive && !sessionActive;
        if (output.midiKeyArrangement && !timeline) {
            held = {};
            output.expressivePitches = {};
        }
        output.midiKeyArrangement = timeline;
        if (output.outputHasControls || output.outputStartHasControls) {
            output.outputControlStart = output.outputControl;
            output.outputControlStartSeen = output.outputControlSeen;
            output.outputStartHasControls = output.outputHasControls;
        }
        if (held.mask) output.outputVelocityStart = output.outputVelocity;
        output.snapshotOutputExpression();
        auto& buf = rs_->blockMidi[i];
        if (buf.size() < 1024) {
            rs_->blockMidiStart[i] = {};
            continue;
        } // unreachable: pre-sized
        auto& xbuf = rs_->blockExpr[i];
        if (xbuf.size() < static_cast<size_t>(kMaxBlockExpr)) {
            rs_->blockMidiStart[i] = {};
            continue;
        }
        rs_->blockMidiN[i] = sessionActive
            ? computeSessionMidi(t, buf.data(), frames, spb, xbuf.data(), rs_->blockExprN[i])
            : computeInstrumentMidi(t, buf.data(), frames, blockStart, spb, playing, arrangementActive,
                xbuf.data(), &rs_->blockExprN[i], g, i, workerOwnsInstrument);
        if (output.blockOutputEpoch != output.outputEpoch) {
            output.blockOutputEpoch = output.outputEpoch;
            output.outputStartHasControls = false;
            output.expressivePitchesStart = {};
        }
        // Live expression joins the same source-owned wire once; forwarding it
        // separately would bypass pedal ownership and duplicate routed CCs.
        int& xn = rs_->blockExprN[i];
        Track::LiveHeld& pedals = *t.liveHeld;
        // An input that held the pedal was taken off (liveNotesFor): the pedal goes up first,
        // through the same wire, so the instrument's sustain bookkeeping and routes see it.
        if (pedals.pedalRelease && xn < kMaxBlockExpr) {
            pedals.pedalRelease = false;
            xbuf[xn++] = {0, -1, kCtlDimBase + kCtlSustain, 0.0f};
        }
        for (int k = 0; k < liveExprCount_ && xn < kMaxBlockExpr; ++k) {
            const auto& e = liveExpr_[k];
            const bool takes = sessionActive
                ? sessionMidiMonitoring(t) && ((e.trackId < 0 && passesMidiInput(t, e)) || e.trackId == t.id())
                : takesLiveEvent(t, e);
            if (!takes) continue;
            if (e.expr == kCtlDimBase + kCtlSustain && e.trackId < 0)
                pedals.notePedal(e.source, e.channel, e.velocity >= 0.5f);
            xbuf[xn++] = {0, e.pitch, e.expr, e.velocity};
        }
        // Stable in-place ordering: no stable_sort temporary allocation on RT.
        for (int k = 1; k < xn; ++k) {
            const auto event = xbuf[k]; int at = k;
            while (at > 0 && xbuf[at - 1].off > event.off) { xbuf[at] = xbuf[at - 1]; --at; }
            xbuf[at] = event;
        }
        for (int k = 0; k < xn; ++k) {
            const int ctl = xbuf[k].dim - kCtlDimBase;
            if (ctl >= 0 && ctl < kCtlCount) {
                output.outputControl[ctl] = xbuf[k].value; output.outputControlSeen[ctl] = true;
                output.outputHasControls = true;
            }
        }
        // Keep the source's own post-FX held state even before a route is added,
        // so a new connection can chase keys already down without re-running FX.
        if (t.frozen() && t.frozenBuf) {
            rs_->blockMidiN[i] = xn = 0;
            if (held.mask) held = {};
            output.expressivePitches = {};
            output.expressivePitchesStart = {};
            if (rs_->blockMidiStart[i].mask) rs_->blockMidiStart[i] = {};
        } else {
            if (rs_->blockMidiN[i] > 0 || xn > 0)
                output.midiOutputSerial.fetch_add(1, std::memory_order_relaxed);
            if (held.mask || rs_->blockMidiStart[i].mask) rs_->blockMidiStart[i] = held;
            // Keep a post-FX per-pitch snapshot for a cable connected on the
            // next block. Same-offset notes precede their opening expression.
            int expression = 0;
            auto remember = [&](const ExprEv& ev) {
                if (ev.pitch >= 0 && ev.pitch < 128 && ev.dim >= 0 && ev.dim < kExprDims && held.held[ev.pitch])
                    output.rememberOutputExpression(ev.pitch, ev.dim, ev.value);
            };
            for (int k = 0; k < rs_->blockMidiN[i]; ++k) {
                const auto& ev = buf[k];
                while (expression < xn && xbuf[expression].off < ev.off) remember(xbuf[expression++]);
                if (ev.pitch < 0 || ev.pitch >= 128) continue;
                const bool wasHeld = held.held[ev.pitch] != 0;
                held.apply(ev);
                if (!wasHeld || !held.held[ev.pitch]) output.forgetOutputExpression(ev.pitch);
                if (ev.on && ev.vel > 0) output.outputVelocity[ev.pitch] = ev.vel;
            }
            while (expression < xn) remember(xbuf[expression++]);
        }
    }
}

// Read the source's MIDI pre-pass results while rendering the consumer. A keyed
// device receives events and the notes that were held before their first offset.
void Engine::feedMidiKey(Graph* g, Device& d, int32_t srcTrackId, bool measure) {
    if (!g) return;
    const size_t nt = std::min(g->tracks.size(), rs_->blockMidiN.size());
    auto feedAt = [&](size_t j) {
        const auto& source = *g->tracks[j];
        const bool playable = source.type() == TrackType::Instrument && !(source.frozen() && source.frozenBuf);
        if (measure && keyActivityBlock_ && playable && rs_->blockMidiN[j] > 0) d.keyActivity.observeMidi();
        d.setMidiKeyBlock({srcTrackId, rs_->blockMidi[j].data(), rs_->blockMidiN[j],
            playable ? &rs_->blockMidiStart[j] : nullptr, playable ? source.liveHeld->midiKey.mask : 0});
    };
    if (const RenderRoutingPlan* plan = g->routingPlan.get()) {
        const int32_t j = plan->findTrackIndex(srcTrackId);
        if (j >= 0 && static_cast<size_t>(j) < nt && g->tracks[static_cast<size_t>(j)] &&
            g->tracks[static_cast<size_t>(j)]->id() == srcTrackId) {
            feedAt(static_cast<size_t>(j));
            return;
        }
        d.setMidiKeyBlock({srcTrackId});
        return;
    }
    for (size_t j = 0; j < nt; ++j)
        if (g->tracks[j] && g->tracks[j]->id() == srcTrackId) {
            feedAt(j);
            return;
        }
    d.setMidiKeyBlock({srcTrackId});
}

// Renders the instrument's dry stereo (pre-fader) into `dst` (zeroed here) from this block's
// precomputed MIDI: the track's own post-FX output plus the post-FX output of any track routing
// its MIDI here (so a source's arp/MIDI-FX drive this instrument too). Fader/pan and the device
// chain are applied by the caller (processBlock).
void Engine::captureRoutedInputs(Graph* g, int32_t frames, double blockStart, double spb, bool playing) {
    // Once prepared, a receiver stays in this pass until deletion: disconnect/undo
    // must still close its owned notes. Projects that never routed MIDI skip it.
    if (!g->hasMidiCaptureMerge) return;
    for (const auto& track : g->tracks) {
        auto& t = *track;
        auto& state = *t.liveHeld;
        auto& merge = state.captureFanIn;
        auto* storage = merge.sources();
        if (!storage) continue;
        auto& held = storage->heldCapture;
        const int lane = midiLaneOfRt(t.id());
        // Keep incoming ownership even before REC/arming, so a held performance
        // can seed every receiver's take without a single global seed cache.
        const bool routed = t.midiSourceCount() > 0 || merge.hasSources() || held.size() > 0;
        if (!routed && liveExprCount_ == 0) continue;
        const bool live = routed && lane >= 0 && (playing || countInActive_) && spb > 0 && rtLaneLive_[lane];
        RtMidiLane* take = live ? &rtMidiLanes_[lane] : nullptr;
        const double now = take ? rtLaneSlot_[lane] ? rtLaneNow_[lane] : blockStart / spb + countInClockOffset() : 0;
        const bool begin = take && !take->routedLive;
        std::array<float, kCtlCount> initial{};
        if (begin) for (int c = 0; c < kCtlCount; ++c) {
            if (!ctlIsReserved(c) && !merge.local.stamps[c] && liveCtlTouch_[c].load(std::memory_order_relaxed)) {
                const float value = laneStartCtl(lane, c);
                if (value != kCtlRest) merge.control(merge.local, c, value, [](int, float) { return true; });
            }
            initial[c] = merge.effectiveControl(c);
        }
        auto recordExpression = [&](const MidiNoteBook::Note& note, double beat, int dim, float value) {
            double off = beat - note.start;
            if (rtLaneSlot_[lane] && off < 0) off += rtLaneSlotLen_[lane];
            RecordedExpr point{note.pitch, note.start, dim, static_cast<float>(std::max(0.0, off)), value};
            point.lane = lane; point.routedToken = note.token; pushRecordedExpr(point);
        };
        if (begin) {
            for (int i = 0; i < held.size(); ++i) {
                const auto& note = held.at(i);
                if (take->routedNotes.contains(note.token)) continue;
                const double start = rtLaneSlot_[lane] || routedSeedFromNow_ || std::isnan(note.start) ? now : note.start;
                take->routedNotes.add(note.pitch, start, note.velocity, note.token, note.origin);
            }
            // Views of the source state at the boundary precede this block's events.
            for (const auto& source : g->tracks) {
                const auto& out = *source->liveHeld;
                const MidiNoteBook::Origin origin{source->routingIdentity(), out.blockOutputEpoch};
                if (!t.hasMidiSource(source->id())) continue;
                for (size_t word = 0; word < out.expressivePitchesStart.size(); ++word)
                    for (uint64_t bits = out.expressivePitchesStart[word]; bits; bits &= bits - 1) {
                        const int pitch = static_cast<int>(word * 64 + std::countr_zero(bits));
                        const auto* note = take->routedNotes.latest(pitch, origin);
                        if (!note) continue;
                        const auto& values = out.outputExpressionStart[pitch];
                        for (int dim = 0; dim < kExprDims; ++dim)
                            if (values.dimensions & (uint8_t{1} << dim))
                                recordExpression(*note, now, dim, values.values[dim]);
                    }
            }
        }
        MidiEv notes[1024]; ExprEv expression[kMaxBlockExpr]; int n = 0, xn = 0;
        gatherMergedMidi(g, t, notes, n, expression, xn, blockStart, spb, playing, &merge);
        auto handleCurve = [&](int i) {
            if (!take) return;
            const auto& event = expression[i];
            const double beat = now + std::max(0, event.off) / spb;
            if (event.dim >= 0 && event.dim < kExprDims) {
                if (const auto* note = take->routedNotes.latest(event.pitch, captureOrigins_.expression[i]))
                    recordExpression(*note, beat, event.dim, event.value);
                return;
            }
            const int ctl = event.dim - kCtlDimBase;
            if (ctl < 0 || ctl >= kCtlCount || ctlIsReserved(ctl)) return;
            RecordedCtl value{ctl, beat, event.value, recordPass_}; value.lane = lane; pushRecordedCtl(value);
        };
        if (begin) for (int c = 0; c < kCtlCount; ++c) if (!ctlIsReserved(c) && initial[c] != kCtlRest) {
            RecordedCtl ctl{c, now, initial[c], recordPass_}; ctl.lane = lane; pushRecordedCtl(ctl);
        }
        int curve = 0;
        for (int i = 0; i < n; ++i) {
            const auto& event = notes[i];
            while (curve < xn && expression[curve].off < event.off) handleCurve(curve++);
            const double beat = take ? now + event.off / spb : 0;
            if (event.on) {
                const double press = (playing || countInActive_) && spb > 0
                    ? (blockStart + event.off) / spb + countInClockOffset() : std::numeric_limits<double>::quiet_NaN();
                const auto origin = captureOrigins_.notes[i];
                const auto token = held.add(event.pitch, press, event.vel, 0, origin);
                if (take && token) {
                    take->routedNotes.add(event.pitch, beat, event.vel, token, origin);
                    if (!rtLaneSlot_[lane]) triggerPassReplace();
                }
            } else {
                MidiNoteBook::Note released;
                if (!held.release(event.pitch, released)) continue;
                MidiNoteBook::Note recorded;
                if (take && take->routedNotes.remove(released.token, recorded)) {
                    double length = beat - recorded.start;
                    if (rtLaneSlot_[lane] && length < 0) length += rtLaneSlotLen_[lane];
                    RecordedNote rn{recorded.pitch, recorded.start, std::max(0.0, length), recorded.velocity, recordPass_};
                    rn.lane = lane; rn.routedToken = recorded.token; pushRecorded(rn);
                }
            }
        }
        if (!take) continue;
        while (curve < xn) handleCurve(curve++);
        take->routedLive = true;
        take->routedEnd = now + frames / spb;
    }
}

void Engine::gatherMergedMidi(Graph* g, Track& t, MidiEv* evs, int& n, ExprEv* xev, int& xn,
    double blockStart, double spb, bool playing, MidiFanIn* captureInput) {
    auto& live = *t.liveHeld;
    auto& merge = captureInput ? *captureInput : live.fanIn;
    if (!captureInput && live.routedInstUid != t.instrument->uid()) {
        merge.clear(); live.routedInstUid = t.instrument->uid();
    }
    merge.setMerged(t.midiSourceCount() > 0);
    int32_t at = 0;
    float duration = 0;
    bool initializing = true;
    std::array<bool, kCtlCount> initialControls{};
    std::array<float, kCtlCount> initialValues{};
    MidiNoteBook::Origin origin{};
    auto note = [&](int p, bool on, float value) {
        if (n >= 1024) return false;
        if (captureInput && on) captureOrigins_.notes[n] = origin;
        evs[n++] = {at, on, p, value, on ? duration : 0}; return true;
    };
    auto control = [&](int c, float value) {
        if (initializing) {
            initialControls[c] = true; initialValues[c] = value; return true;
        }
        if (xn >= kMaxBlockExpr) return false;
        xev[xn++] = {at, -1, kCtlDimBase + c, value}; return true;
    };
    auto captureExpression = [&](MidiFanIn::Owner& owner, int pitch, int dim, float value) {
        if (pitch < 0 || pitch >= 128 || dim < 0 || dim >= kExprDims || !owner.notes[pitch] || xn >= kMaxBlockExpr) return;
        captureOrigins_.expression[xn] = {owner.identity, owner.epoch};
        xev[xn++] = {at, pitch, dim, value};
    };
    auto perNote = [&](int pitch, int dim, float value) {
        if (captureInput) return true;
        if (initializing || xn >= kMaxBlockExpr) return false;
        xev[xn++] = {at, pitch, dim, value}; return true;
    };
    merge.drain(note, control);
    if (!captureInput && live.receiverLocalEpoch != live.blockOutputEpoch) {
        merge.remove(merge.local, note, control);
        live.receiverLocalEpoch = live.blockOutputEpoch;
    }
    auto* books = merge.sources();
    const size_t nt = std::min(g->tracks.size(), rs_->blockMidiN.size());
    // A snapshot may remove/reorder sources or restore an older list. Reconcile
    // by stable track identity, without touching another source's held pitches.
    if (books) for (auto& owner : books->owners) if (owner.track >= 0) {
        bool found = false;
        if (t.hasMidiSource(owner.track)) for (size_t j = 0; j < nt; ++j) {
            const auto& source = *g->tracks[j];
            if (source.id() == owner.track && source.routingIdentity() == owner.identity && source.liveHeld->blockOutputEpoch == owner.epoch
                && source.type() == TrackType::Instrument && !(source.frozen() && source.frozenBuf)) { found = true; break; }
        }
        if (!found) merge.remove(owner, note, control);
    }
    struct Stream {
        int note = 0, expression = 0; MidiFanIn::Owner* owner;
        const MidiEv* notes; int noteCount;
        const ExprEv* expressions; int expressionCount;
    };
    Stream streams[Track::kMaxMidiSources + 1];
    int count = 0;
    for (size_t j = 0; j < nt && count < Track::kMaxMidiSources + 1; ++j) {
        const auto& source = *g->tracks[j];
        const bool self = &source == &t;
        if (self && captureInput) continue;
        if (!self && (!books || !t.hasMidiSource(source.id()) || source.type() != TrackType::Instrument
                || (source.frozen() && source.frozenBuf))) continue;
        auto* owner = &merge.local;
        if (!self) {
            owner = nullptr;
            for (auto& book : books->owners)
                if (book.track == source.id() && book.identity == source.routingIdentity()
                    && book.epoch == source.liveHeld->blockOutputEpoch) { owner = &book; break; }
            if (!owner) {
                for (auto& book : books->owners) if (book.track < 0) { owner = &book; break; }
                if (!owner) continue; // checked authoring caps sources at 256
                owner->track = source.id(); owner->identity = source.routingIdentity();
                owner->epoch = source.liveHeld->blockOutputEpoch;
                origin = {owner->identity, owner->epoch};
                const auto& start = rs_->blockMidiStart[j];
                for (int p = 0; p < 128; ++p) for (uint16_t k = 0; k < start.held[p] && n < 1024; ++k)
                    merge.note(*owner, p, true, source.liveHeld->outputVelocityStart[p], note);
                {
                    const auto& output = *source.liveHeld;
                    for (size_t word = 0; word < output.expressivePitchesStart.size(); ++word)
                        for (uint64_t bits = output.expressivePitchesStart[word]; bits; bits &= bits - 1) {
                            const int pitch = static_cast<int>(word * 64 + std::countr_zero(bits));
                            const auto& state = output.outputExpressionStart[pitch];
                            for (int dim = 0; dim < kExprDims; ++dim) if (state.dimensions & (uint8_t{1} << dim)) {
                                if (captureInput) captureExpression(*owner, pitch, dim, state.values[dim]);
                                else merge.express(*owner, pitch, dim, state.values[dim], perNote);
                            }
                        }
                }
                for (int c = 0; c < kCtlCount; ++c) if (source.liveHeld->outputControlStartSeen[c])
                    merge.control(*owner, c, source.liveHeld->outputControlStart[c], control);
            }

        }
        streams[count++] = {0, 0, owner, rs_->blockMidi[j].data(), rs_->blockMidiN[j], rs_->blockExpr[j].data(), rs_->blockExprN[j]};
    }
    ExprEv localLive[kMaxLiveExpr];
    if (captureInput) {
        int localCount = 0;
        const int lane = midiLaneOfRt(t.id());
        for (int k = 0; k < liveExprCount_ && localCount < kMaxLiveExpr; ++k) {
            const auto& event = liveExpr_[k];
            if (event.expr >= kCtlDimBase && (lane >= 0 ? laneTakes(lane, event) : takesLiveEvent(t, event)))
                localLive[localCount++] = {0, event.pitch, event.expr, event.velocity};
        }
        if (localCount) streams[count++] = {0, 0, &merge.local, nullptr, 0, localLive, localCount};
    }
    // Reconcile a route replacement atomically: old pedal-up followed by a
    // newly chased pedal-down becomes one final state, with no transient up.
    for (int c = 0; c < kCtlCount && xn < kMaxBlockExpr; ++c) if (initialControls[c])
        xev[xn++] = {captureInput ? 0 : -1, -1, kCtlDimBase + c, initialValues[c]};
    initializing = false;
    if (!captureInput) merge.flushExpressions(perNote);
    // Merge by sample time, not track-list order. Note-offs precede note-ons,
    // followed by expressions at a tie. Every source's FX ran once in pre-pass.
    for (;;) {
        int best = -1, offset = INT32_MAX, priority = INT32_MAX;
        bool expression = false;
        for (int i = 0; i < count; ++i) {
            const auto& s = streams[i];
            if (s.note < s.noteCount) {
                const auto& e = s.notes[s.note];
                const int order = e.on ? 1 : 0;
                if (e.off < offset || (e.off == offset && order < priority)) {
                    best = i; offset = e.off; priority = order; expression = false;
                }
            }
            if (s.expression < s.expressionCount) {
                const auto& e = s.expressions[s.expression];
                if (e.off < offset) { best = i; offset = e.off; priority = 2; expression = true; }
            }
        }
        if (best < 0) break;
        auto& stream = streams[best]; at = offset;
        if (expression) {
            const auto& e = stream.expressions[stream.expression++];
            if (e.dim >= kCtlDimBase) merge.control(*stream.owner, e.dim - kCtlDimBase, e.value, control);
            else if (captureInput) captureExpression(*stream.owner, e.pitch, e.dim, e.value);
            else merge.express(*stream.owner, e.pitch, e.dim, e.value, perNote);
        } else {
            const auto& e = stream.notes[stream.note++];
            duration = e.dur;
            origin = {stream.owner->identity, stream.owner->epoch};
            merge.note(*stream.owner, e.pitch, e.on, e.vel, note);
            if (!captureInput) merge.flushExpression(e.pitch, perNote);
        }
    }
    if (!captureInput && t.instrument->bypassed()) merge.clear();
}

bool Engine::renderInstrumentRaw(
    Graph* g, Track& t, float* dst, int32_t frames, double blockStart, double spb, bool playing, size_t trackIdx) {
    for (int32_t i = 0; i < frames * 2; ++i) dst[i] = 0.0f;
    Instrument* inst = t.instrument.get();
    if (!inst) return false;
    inst->setTransport(spb > 0.0 ? blockStart / spb : 0.0, spb, playing); // generative synths (Pendulum)

    MidiEv evs[1024];
    int n = 0;
    ExprEv xev[kMaxBlockExpr];
    int xn = 0;
    if (g) {
        gatherMergedMidi(g, t, evs, n, xev, xn, blockStart, spb, playing);
    } else {
        n = computeInstrumentMidi(t, evs, frames, blockStart, spb, playing,
            arrangementActive_.load(std::memory_order_relaxed), xev, &xn); // fallback: no graph
    }

    if (!g) std::sort(evs, evs + n, midiEvLess);
    // The graph merger already emits time-ordered expressions. The detached
    // fallback also sorts in place without allocating a stable_sort buffer.
    if (!g) for (int k = 1; k < xn; ++k) {
        const auto event = xev[k]; int at = k;
        while (at > 0 && xev[at - 1].off > event.off) { xev[at] = xev[at - 1]; --at; }
        xev[at] = event;
    }

    // Articulation MIDI (specs/085): the track's own arrangement clips, past its MIDI FX, only to an
    // instrument that takes it. A stack array like the notes' (AR-6); overflow is dropped, never grown.
    ArtEv aev[kMaxBlockArt];
    int an = 0;
    if (t.articulationTable && playing && spb > 0.0 && arrangementActive_.load(std::memory_order_relaxed) &&
        inst->takesArticulations()) {
        ArticulationBlock ab;
        ab.frames = frames;
        ab.blockStart = blockStart;
        ab.spb = spb;
        ab.sampleRate = transport_.sampleRate();
        ab.tempoMap = transport_.tempoMap();
        if (ab.tempoMap) ab.blockStart = transport_.playheadSamples();
        ab.trackOffsetMs = t.midiOffsetMs();
        ab.chase = chaseNotes_;
        ab.chaseStart = articulationChaseStart_;
        ab.seamOffs = seamOffs_;
        ab.seamEnd = seamEndSamples_;
        an = scheduleArticulations(t.midiClips.read(), *t.articulationTable, ab, aev, kMaxBlockArt);
    }
    const bool wroteAudio = playEvents(*inst, dst, frames, evs, n, xev, xn, aev, an, spb > 0.0 ? blockStart / spb : 0.0, spb, playing, [&] {
        if (g) return;
        if (t.liveHeld && t.liveHeld->pedalRelease) {
            t.liveHeld->pedalRelease = false;
            deliverExpr(*inst, -1, kCtlDimBase + kCtlSustain, 0.0f);
        }
        for (int k = 0; k < liveExprCount_; ++k) {
            const auto& e = liveExpr_[k];
            if (!takesLiveEvent(t, e)) continue;
            if (t.liveHeld && e.expr == kCtlDimBase + kCtlSustain && e.trackId < 0)
                t.liveHeld->notePedal(e.source, e.channel, e.velocity >= 0.5f);
            deliverExpr(*inst, e.pitch, e.expr, e.velocity);
        }
    });
    if (!wroteAudio) return false;

    // MIDI clip volume envelope (M9 follow-up): scale the instrument output per
    // sample within each clip's time window (0..1 curve in clip-local beats).
    if (playing) {
        auto applyMidiClipEnv = [&](const MidiClip& clip) {
            if (!clip.active || clip.volumeEnvelope.points.empty()) return;
            const double clipStart = renderSampleAtBeat(clip.startBeat, blockStart, spb);
            const double clipEnd = renderSampleAtBeat(clip.startBeat + clip.lengthBeats, blockStart, spb);
            const bool mappedEnv = transport_.hasTempoMap();
            const double elapsed = transport_.playheadSamples();
            for (int32_t i = 0; i < frames; ++i) {
                const double p = blockStart + i;
                if (p < clipStart || p >= clipEnd) continue;
                const double beat = mappedEnv ? transport_.beatAtSamples(elapsed + i) - clip.startBeat : (p - clipStart) / spb;
                const float envGain = std::clamp(clip.volumeEnvelope.valueAt(beat), 0.0f, 1.0f);
                dst[i * 2] *= envGain;
                dst[i * 2 + 1] *= envGain;
            }
        };
        if (t.timelineIndex && spb > 0.0) {
            if (t.timelineIndex->hasAnyMidiVolumeEnvelope()) {
                const bool mappedEnv = transport_.hasTempoMap();
                const TempoMap* tmapEnv = transport_.tempoMap();
                const double srEnv = transport_.sampleRate() > 0.0 ? transport_.sampleRate() : 44100.0;
                const double elapsed = transport_.playheadSamples();
                const double b0 = (mappedEnv && tmapEnv) ? tmapEnv->beatAt(elapsed / srEnv) : blockStart / spb;
                const double b1 = (mappedEnv && tmapEnv) ? tmapEnv->beatAt((elapsed + frames) / srEnv) : (blockStart + frames) / spb;
                t.timelineIndex->forEachMidiEnvelopeClipInWindow(std::min(b0, b1) - 0.05, std::max(b0, b1) + 0.05,
                    [&](int32_t ci) { applyMidiClipEnv(t.midiClips[static_cast<size_t>(ci)]); });
            }
        } else {
            for (const MidiClip& clip : t.midiClips) applyMidiClipEnv(clip);
        }
    }
    return true;
}

// Renders the playing Session slot's MIDI (looped) through the instrument into
// `dst` (zeroed here), on its own loop clock. M5-2.
bool Engine::sessionMidiMonitoring(const Track& t) const {
    const auto& sp = *t.sessionPlayer;
    bool monitoring = recordSlotPlayer_.load(std::memory_order_acquire) == &sp;
    if (!monitoring && recording_.load(std::memory_order_relaxed)) // a slot that joined the take (specs/086)
        if (const SessionLaneSlots* ls = laneSlotsHist_.live())
            for (SessionPlayer* lp : ls->player) monitoring = monitoring || lp == &sp;
    return monitoring;
}

int Engine::computeSessionMidi(Track& t, MidiEv* evs, int32_t frames, double spb, ExprEv* xev, int& xn) {
    xn = 0;
    auto& sp = *t.sessionPlayer;
    const int32_t slot = sp.playing.load(std::memory_order_relaxed);
    if (slot < 0 || slot >= static_cast<int32_t>(t.sessionSlots.size()) || spb <= 0) return 0;
    const SessionSlot& s = t.sessionSlots[slot];
    if (!s.hasClip) return 0;
    const double L = s.lengthBeats > 0 ? s.lengthBeats : 4.0;
    const double p = sp.localBeats, db = frames / spb;
    int n = 0;
    const long i0 = static_cast<long>(std::floor(p / L));
    const float velGain = sp.gain;
    // The track's MIDI offset and each note's articulation offset (specs/085, T049), as in the
    // arrangement: the notes stay where they are, they sound shifted. A later shift can bring a note
    // of the previous pass into this block, so that pass is read too — only when something is late,
    // so a slot with no offset plays exactly as before.
    const double msToS = transport_.sampleRate() / 1000.0;
    const ArticulationTable* artTable = t.articulationTable.get();
    const double trackMs = t.midiOffsetMs();
    for (const Note& note : s.midi.notes) {
        if (note.startBeat < 0.0 || note.startBeat >= L) continue;
        const double shiftS = artTable ? (trackMs + articulationOffsetMs(artTable, note.articulation)) * msToS : trackMs * msToS;
        const double shiftBeats = shiftS / spb;
        // This note's on, off, or expression can reach the block from any pass whose shifted
        // lifetime overlaps it. Derive both bounds per note: offsets and long tails can span
        // arbitrarily many short loops, and the block itself may cross several loops.
        const long itLo = std::max(0L, static_cast<long>(std::floor((p - shiftBeats - note.startBeat - note.lengthBeats) / L)));
        long itHi = static_cast<long>(std::floor((p + db - shiftBeats - note.startBeat) / L));
        if (!s.loop) itHi = std::min(itHi, 0L);
        for (long it = itLo; it <= itHi; ++it) {
            const double onAbs = it * L + note.startBeat;
            const double offAbs = onAbs + note.lengthBeats;
            // Unshifted: the block test in beats, as always — the next block starts at exactly p + db,
            // so a note on the boundary falls in one block, never both or neither. Shifted: in samples.
            const bool onIn = shiftS == 0.0 ? onAbs >= p && onAbs < p + db
                                            : (onAbs - p) * spb + shiftS >= 0.0 && (onAbs - p) * spb + shiftS < frames;
            const bool offIn = shiftS == 0.0 ? offAbs >= p && offAbs < p + db
                                             : (offAbs - p) * spb + shiftS >= 0.0 && (offAbs - p) * spb + shiftS < frames;
            if (onIn && n < 1024)
                evs[n++] = {static_cast<int32_t>((onAbs - p) * spb + shiftS), true, note.pitch, note.velocity * velGain,
                    static_cast<float>(note.lengthBeats)};
            if (offIn && n < 1024)
                evs[n++] = {static_cast<int32_t>((offAbs - p) * spb + shiftS), false, note.pitch, 0.0f};
            if (note.expr)
                noteExprEvents(note, (onAbs - p) * spb + shiftS, (offAbs - p) * spb + shiftS, frames, spb, xev, xn,
                    kMaxBlockExpr);
        }
    }
    // The slot clip's controllers, per loop iteration: a release at each iteration's end, then
    // its values from the start of the next (specs/020).
    if (!s.midi.controllers.empty())
        for (long it = std::max(0L, i0 - 1); it <= i0 + 1; ++it) {
            if (!s.loop && it > 0) break;
            const double cs = (it * L - p) * spb, ce = ((it + 1) * L - p) * spb;
            clipCtlEndResets(s.midi, cs, ce, 0.0, frames, xev, xn, kMaxBlockExpr);
        }
    if (!s.midi.controllers.empty())
        for (long it = std::max(0L, i0 - 1); it <= i0 + 1; ++it) {
            if (!s.loop && it > 0) break;
            const double cs = (it * L - p) * spb, ce = ((it + 1) * L - p) * spb;
            clipCtlEvents(s.midi, cs, ce, 0.0, frames, spb, false, xev, xn, kMaxBlockExpr);
        }

    // Live monitoring while overdub-recording into this slot (M5-4).
    const bool monitoring = sessionMidiMonitoring(t);
    // A phone plays only its own track.
    n = liveNotesFor(t, monitoring, monitoring, monitoring && t.armed(), evs, n);

    std::sort(evs, evs + n, midiEvLess);

    RoutingOutputScope::midi(t.liveHeld->routingInputActivity, n);
    // MIDI FX chain (arpeggiator etc.) on the slot's own loop clock.
    if (!t.midiEffects.empty()) {
        MidiEv scratch[1024];
        n = applyMidiEffects(t, evs, n, scratch, frames, p, spb, true);
        applyMidiCcRouting(t);
        std::sort(evs, evs + n, midiEvLess);
    } else if (t.instrument && t.instrument->asRack())
        applyMidiCcRouting(t); // Arps grouped into the Instrument Rack's chains (specs/044)

    t.updateMidiCv(evs, n);
    return n;
}

void Engine::renderSessionSlotRaw(Track& t, float* dst, int32_t frames, double spb, Graph* g, double blockStart) {
    for (int32_t i = 0; i < frames * 2; ++i) dst[i] = 0.0f;
    Instrument* inst = t.instrument.get();
    auto& sp = *t.sessionPlayer;
    const int32_t slot = sp.playing.load(std::memory_order_relaxed);
    if (!inst || slot < 0 || slot >= static_cast<int32_t>(t.sessionSlots.size())) return;
    const SessionSlot& s = t.sessionSlots[slot];
    if (!s.hasClip) return;

    const double L = s.lengthBeats > 0 ? s.lengthBeats : 4.0;
    const double p = sp.localBeats;
    const double db = frames / spb;

    MidiEv evs[1024];
    int n = 0;
    ExprEv xev[kMaxBlockExpr];
    int xn = 0;
    const ArticulationTable* artTable = t.articulationTable.get();
    const bool monitoring = sessionMidiMonitoring(t);
    if (g) gatherMergedMidi(g, t, evs, n, xev, xn, blockStart, spb, true);
    else {
        n = computeSessionMidi(t, evs, frames, spb, xev, xn);
        for (int k = 1; k < xn; ++k) {
            const auto event = xev[k]; int at = k;
            while (at > 0 && xev[at - 1].off > event.off) { xev[at] = xev[at - 1]; --at; }
            xev[at] = event;
        }
    }

    // The monitored live expression, after the offset-0 notes (as in renderInstrumentRaw).
    // The slot's articulation MIDI (specs/085, T042), on the slot's own loop clock, past its MIDI FX.
    ArtEv aev[kMaxBlockArt];
    int an = 0;
    if (artTable && spb > 0.0 && inst->takesArticulations()) {
        ArticulationBlock ab;
        ab.frames = frames;
        ab.blockStart = p * spb;
        ab.spb = spb;
        ab.sampleRate = transport_.sampleRate();
        ab.trackOffsetMs = t.midiOffsetMs();
        // The first block after a launch (playedBeats resets at launch): what is in force where the
        // slot starts — its start, or the outgoing position for a legato launch — goes out, so a
        // switch whose lead falls before the launch isn't lost.
        ab.chase = sp.playedBeats.load(std::memory_order_relaxed) == 0.0;
        ab.releases = &sp.articulationReleases;
        ab.seamOffs = false;
        ab.seamEnd = 0.0;
        an = scheduleSlotArticulations(s.midi, L, s.loop, *artTable, ab, aev, kMaxBlockArt);
    } else if (sp.articulationReleases.count > 0 && inst->takesArticulations()) {
        an = scheduleArticulationReleases(sp.articulationReleases, frames, aev, kMaxBlockArt);
    }
    playEvents(*inst, dst, frames, evs, n, xev, xn, aev, an, p, spb, true, [&] { // the slot's own loop clock
        if (g || !monitoring) return;
        if (t.liveHeld && t.liveHeld->pedalRelease) {
            t.liveHeld->pedalRelease = false;
            deliverExpr(*inst, -1, kCtlDimBase + kCtlSustain, 0.0f);
        }
        for (int i = 0; i < liveExprCount_; ++i) {
            const MidiEvent& e = liveExpr_[i];
            if (!((e.trackId < 0 && passesMidiInput(t, e)) || e.trackId == t.id())) continue;
            if (t.liveHeld && e.expr == kCtlDimBase + kCtlSustain && e.trackId < 0)
                t.liveHeld->notePedal(e.source, e.channel, e.velocity >= 0.5f);
            deliverExpr(*inst, e.pitch, e.expr, e.velocity);
        }
    });
    sp.localBeats = p + db;
}

// Renders an audio track's playing Session slot (pre-fader): the slot's clip — the same
// clip model as the arrangement (region, warp, pitch, reverse, envelopes) — looped over the
// slot's length on the slot's own clock (S-06). A block that crosses the loop end renders
// in two pieces; a one-shot slot stops at the end.
void Engine::renderSessionAudioSlotRaw(Track& t, float* dst, int32_t frames, double spb) {
    for (int32_t i = 0; i < frames * 2; ++i) dst[i] = 0.0f;
    auto& sp = *t.sessionPlayer;
    const int32_t slot = sp.playing.load(std::memory_order_relaxed);
    if (slot < 0 || slot >= static_cast<int32_t>(t.sessionSlots.size()) || spb <= 0.0) return;
    const SessionSlot& s = t.sessionSlots[slot];
    if (!s.hasClip || !s.audio.sample) return;

    const double L = s.lengthBeats > 0 ? s.lengthBeats : 4.0;
    double p = sp.localBeats;
    int32_t done = 0;
    while (done < frames) {
        if (!s.loop && p >= L) break;
        double local = std::fmod(p, L);
        if (local < 0.0) local += L;
        const double toEnd = (L - local) * spb;
        int32_t seg = static_cast<int32_t>(std::min<double>(frames - done, std::ceil(toEnd - 1e-9)));
        if (seg <= 0) seg = 1;
        mixAudioClip(s.audio, dst + done * 2, seg, local * spb, spb, sp.gain, transport_);
        done += seg;
        p += seg / spb;
    }
    sp.localBeats += frames / spb;
}

// Renders a track's dry audio clips (pre-fader) into `dst` (zeroed here). Also drives
// Consolidate's offline bounce (consolidateRange) over a detached clip list.
void Engine::renderAudioClipsRaw(
    const std::vector<AudioClip>& clips, float* dst, int32_t frames, double blockStart, double spb) {
    for (int32_t i = 0; i < frames * 2; ++i) dst[i] = 0.0f;
    if (transport_.hasTempoMap()) {
        const double elapsed = transport_.playheadSamples();
        for (const AudioClip& clip : clips) mixAudioClip<true>(clip, dst, frames, elapsed, spb, 1.0f, transport_);
    } else
        for (const AudioClip& clip : clips) mixAudioClip(clip, dst, frames, blockStart, spb, 1.0f, transport_);
}

void Engine::renderTrackAudioClipsRaw(
    const Track& t, float* dst, int32_t frames, double blockStart, double spb) {
    if (!t.timelineIndex || spb <= 0.0) {
        renderAudioClipsRaw(t.clips.read(), dst, frames, blockStart, spb);
        return;
    }
    std::fill_n(dst, static_cast<size_t>(frames) * 2, 0.0f);
    const bool mapped = transport_.hasTempoMap();
    const TempoMap* tmap = transport_.tempoMap();
    const double sr = transport_.sampleRate() > 0.0 ? transport_.sampleRate() : 44100.0;
    const double elapsed = transport_.playheadSamples();
    const double b0 = (mapped && tmap) ? tmap->beatAt(elapsed / sr) : blockStart / spb;
    const double b1 = (mapped && tmap) ? tmap->beatAt((elapsed + frames) / sr) : (blockStart + frames) / spb;
    const double winStart = std::min(b0, b1);
    const double winEnd = std::max(b0, b1);
    const double maxBps = mapped ? (TimelineIndex::kMaxConservTempoBpm / 60.0) : (sr / spb);
    t.timelineIndex->forEachAudioClipInWindow(winStart, winEnd, maxBps, [&](int32_t ci) {
        const AudioClip& clip = t.clips[static_cast<size_t>(ci)];
        if (mapped) mixAudioClip<true>(clip, dst, frames, elapsed, spb, 1.0f, transport_);
        else mixAudioClip(clip, dst, frames, blockStart, spb, 1.0f, transport_);
    });
}

void Engine::renderTrackAudioClipsUnmapped(
    const Track& t, float* dst, int32_t frames, double blockStart, double spb, double sr) {
    std::fill_n(dst, static_cast<size_t>(frames) * 2, 0.0f);
    Transport clock;
    clock.setSampleRate(sr > 0.0 ? sr : 44100.0);
    if (spb > 0.0) clock.setBpm((clock.sampleRate() * 60.0) / spb);
    if (!t.timelineIndex || spb <= 0.0) {
        for (const AudioClip& clip : t.clips.read())
            mixAudioClip<false>(clip, dst, frames, blockStart, spb, 1.0f, clock, /*forceSyncFill=*/true);
        return;
    }
    const double b0 = blockStart / spb;
    const double b1 = (blockStart + frames) / spb;
    const double maxBps = clock.sampleRate() / spb;
    t.timelineIndex->forEachAudioClipInWindow(std::min(b0, b1), std::max(b0, b1), maxBps, [&](int32_t ci) {
        mixAudioClip<false>(t.clips[static_cast<size_t>(ci)], dst, frames, blockStart, spb, 1.0f, clock, true);
    });
}

void Engine::renderAnticipativeInstrumentBlock(Graph* g, Track& t, size_t trackIdx, float* dst, int32_t frames,
    double blockStart, double spb, double sr, MidiEv* midiScratch, ExprEv* exprScratch, ArtEv* artScratch) {
    std::fill_n(dst, static_cast<size_t>(frames) * 2, 0.0f);
    Instrument* inst = t.instrument.get();
    if (!inst || spb <= 0.0) return;
    inst->setTransport(blockStart / spb, spb, true);

    int n = 0;
    int xn = 0;
    const double tsr = sr > 0.0 ? sr : 44100.0;
    const double msToS = tsr / 1000.0;
    const double trackShiftS = t.midiOffsetMs() * msToS;
    const ArticulationTable* artTable = t.articulationTable.get();
    const TimelineIndex* idx = t.timelineIndex.get();

    auto processClip = [&](const MidiClip& clip, int32_t clipIdx, bool indexedNotes, double clipLocalStartB,
                           double clipLocalEndB) {
        const bool clipActive = clip.active;
        const double clipStart = clip.startBeat * spb;
        const double clipEnd = (clip.startBeat + clip.lengthBeats) * spb;
        const bool hasVel = !clip.velocityEnvelope.points.empty();
        auto handleNote = [&](const Note& note) {
            if (note.startBeat >= clip.lengthBeats || note.startBeat + note.lengthBeats <= 0.0) return;
            const double shiftS =
                artTable ? trackShiftS + articulationOffsetMs(artTable, note.articulation) * msToS : trackShiftS;
            const double onS = clipStart + std::max(0.0, note.startBeat) * spb + shiftS;
            const double offS = std::min(clipEnd, clipStart + (note.startBeat + note.lengthBeats) * spb) + shiftS;
            float vel = note.velocity;
            if (hasVel) vel *= std::clamp(clip.velocityEnvelope.valueAt(note.startBeat), 0.0f, 1.0f);
            if (clipActive && onS >= blockStart && onS < blockStart + frames && n < 1024)
                midiScratch[n++] = {static_cast<int32_t>(onS - blockStart), true, note.pitch, vel,
                    static_cast<float>((offS - onS) / spb)};
            if (offS >= blockStart && offS < blockStart + frames && n < 1024)
                midiScratch[n++] = {static_cast<int32_t>(offS - blockStart), false, note.pitch, 0.0f};
            if (note.expr && clipActive)
                noteExprEvents(note, clipStart + note.startBeat * spb + shiftS - blockStart, offS - blockStart, frames,
                    spb, exprScratch, xn, kMaxBlockExpr);
        };
        if (indexedNotes && idx) {
            idx->forEachNoteInClip(clipIdx, clipLocalStartB, clipLocalEndB, -1.0,
                [&](int32_t noteIdx) { handleNote(clip.notes[static_cast<size_t>(noteIdx)]); });
        } else {
            for (const Note& note : clip.notes) handleNote(note);
        }
        if (clipActive)
            clipCtlEvents(clip, clipStart, clipEnd, blockStart, frames, spb, false, exprScratch, xn, kMaxBlockExpr);
    };

    if (idx) {
        const double minShiftMs = t.midiOffsetMs() + idx->minArtOffsetMs();
        const double maxShiftMs = t.midiOffsetMs() + idx->maxArtOffsetMs();
        const double maxBeatsPerMs = (tsr / spb) / 1000.0;
        const double padBefore = std::max(0.0, maxShiftMs) * maxBeatsPerMs + 0.05;
        const double padAfter = std::max(0.0, -minShiftMs) * maxBeatsPerMs + 0.05;
        const double rawStart = blockStart / spb;
        const double rawEnd = (blockStart + frames) / spb;
        idx->forEachMidiClipInWindow(rawStart - 0.05, rawEnd + 0.05, -1.0, [&](int32_t ci) {
            const MidiClip& clip = t.midiClips[static_cast<size_t>(ci)];
            if (clip.active)
                clipCtlEndResets(clip, clip.startBeat * spb, (clip.startBeat + clip.lengthBeats) * spb, blockStart,
                    frames, exprScratch, xn, kMaxBlockExpr);
        });
        idx->forEachMidiClipInWindow(rawStart - padBefore, rawEnd + padAfter, -1.0, [&](int32_t ci) {
            const MidiClip& clip = t.midiClips[static_cast<size_t>(ci)];
            processClip(clip, ci, true, (rawStart - padBefore) - clip.startBeat, (rawEnd + padAfter) - clip.startBeat);
        });
    } else {
        for (const MidiClip& clip : t.midiClips)
            if (clip.active)
                clipCtlEndResets(clip, clip.startBeat * spb, (clip.startBeat + clip.lengthBeats) * spb, blockStart,
                    frames, exprScratch, xn, kMaxBlockExpr);
        for (size_t ci = 0; ci < t.midiClips.size(); ++ci)
            processClip(t.midiClips[ci], static_cast<int32_t>(ci), false, 0.0, 0.0);
    }

    std::sort(midiScratch, midiScratch + n, midiEvLess);
    if (!t.midiEffects.empty()) {
        MidiEv fxScratch[1024];
        n = applyMidiEffects(t, midiScratch, n, fxScratch, frames, blockStart / spb, spb, true, /*trackOutputOwnership=*/false);
        applyMidiCcRouting(t, g, trackIdx);
        std::sort(midiScratch, midiScratch + n, midiEvLess);
    } else if (t.instrument && t.instrument->asRack()) {
        applyMidiCcRouting(t, g, trackIdx);
    }
    std::stable_sort(exprScratch, exprScratch + xn, [](const ExprEv& a, const ExprEv& b) { return a.off < b.off; });

    int an = 0;
    if (artTable && inst->takesArticulations()) {
        ArticulationBlock ab;
        ab.frames = frames;
        ab.blockStart = blockStart;
        ab.spb = spb;
        ab.sampleRate = tsr;
        ab.trackOffsetMs = t.midiOffsetMs();
        an = scheduleArticulations(t.midiClips.read(), *artTable, ab, artScratch, kMaxBlockArt);
    }
    playEvents(*inst, dst, frames, midiScratch, n, exprScratch, xn, artScratch, an, blockStart / spb, spb, true, [] {});

    auto applyEnv = [&](const MidiClip& clip) {
        if (!clip.active || clip.volumeEnvelope.points.empty()) return;
        const double cs = clip.startBeat * spb;
        const double ce = (clip.startBeat + clip.lengthBeats) * spb;
        for (int32_t i = 0; i < frames; ++i) {
            const double p = blockStart + i;
            if (p < cs || p >= ce) continue;
            const float gEnv = std::clamp(clip.volumeEnvelope.valueAt((p - cs) / spb), 0.0f, 1.0f);
            dst[i * 2] *= gEnv;
            dst[i * 2 + 1] *= gEnv;
        }
    };
    if (idx && idx->hasAnyMidiVolumeEnvelope()) {
        const double b0 = blockStart / spb;
        const double b1 = (blockStart + frames) / spb;
        idx->forEachMidiEnvelopeClipInWindow(b0 - 0.05, b1 + 0.05,
            [&](int32_t ci) { applyEnv(t.midiClips[static_cast<size_t>(ci)]); });
    } else {
        for (const MidiClip& clip : t.midiClips) applyEnv(clip);
    }
}

// Consolidation owns this clock; rendering must neither attach to nor advance the live one.
void Engine::renderAudioClipsAt(const std::vector<AudioClip>& clips, float* dst, int32_t frames,
    const Transport& clock) {
    std::fill_n(dst, frames * 2, 0.0f);
    for (const AudioClip& clip : clips) {
        if (clock.hasTempoMap()) mixAudioClip<true>(clip, dst, frames, clock.playheadSamples(), clock.samplesPerBeat(), 1.0f, clock);
        else mixAudioClip(clip, dst, frames, clock.playheadSamples(), clock.samplesPerBeat(), 1.0f, clock);
    }
}

// One clip of renderAudioClipsRaw — shared with Session audio slots, which loop a clip on
// their own clock (renderSessionAudioSlotRaw).
template <bool mapped>
void Engine::mixAudioClip(
    const AudioClip& clip, float* dst, int32_t frames, double blockStart, double spb, float extraGain,
    const Transport& clock, bool forceSyncFill) {
    if (!clip.active) return; // deactivated clip (key 0): stays on the timeline but silent
    const double sr = clock.sampleRate();
    double startSamples;
    if constexpr (mapped) startSamples = clock.samplesAtBeat(clip.startBeat);
    else startSamples = clip.startBeat * spb;
    // Clip envelopes (M9 follow-up): 0..1 volume + -1..1 pan curves in clip-local
    // beats, applied per sample. Empty = fast path (no cost). Pan uses a balance
    // law (unity at centre) so it composes with the track's own pan stage.
    const bool hasVol = !clip.volumeEnvelope.points.empty();
    const bool hasPan = !clip.panEnvelope.points.empty();
    const bool hasAdsr = !clip.adsr.isIdentity();
    const bool hasEnv = hasVol || hasPan || hasAdsr;
    double lenBeats = 0.0; // played length (beats) for the ADSR release — set per path below
    auto applyEnv = [&](double p, float& l, float& r) {
        double b;
        if constexpr (mapped) b = clock.beatAtSamples(p) - clip.startBeat;
        else b = (p - startSamples) / spb;
        if (hasAdsr) {
            const float g = clip.adsr.gainAt(b, lenBeats);
            l *= g;
            r *= g;
        }
        if (hasVol) {
            const float g = std::clamp(clip.volumeEnvelope.valueAt(b), 0.0f, 1.0f);
            l *= g;
            r *= g;
        }
        if (hasPan) {
            const float pan = std::clamp(clip.panEnvelope.valueAt(b), -1.0f, 1.0f);
            if (pan > 0.0f) l *= (1.0f - pan);
            else if (pan < 0.0f)
                r *= (1.0f + pan);
        }
    };

    // Warped clips: copy straight from the offline stretch cache.
    // The cache holds the played window [warpPlayStart, warpPlayEndEff] pre-rendered
    // at the device rate, so there is no realtime stretch here — just a memcpy-cheap
    // read (no per-clip-start priming spike). The clip's on-timeline length is the
    // cache's frame count (both are warpPlayLen×spb once rebuilt for the tempo).
    const WarpCache* readyCache;
    if constexpr (mapped) readyCache = clip.tempoWarpCache();
    else readyCache = clip.warpCache.get();
    if (clip.warpEnabled && readyCache && readyCache->frames > 0) {
        const WarpCache& wc = *readyCache;
        bool reverseRead = clip.reversed;
        if constexpr (mapped) reverseRead = clip.reversed != clip.tempoWarp->reversed;
        // A stale cache (an edit's rebuild still running in the background) keeps playing,
        // clipped to the clip's new played length so it never spills past the clip's end.
        // Both edges sit on whole frames rounded from the timeline (not start + a rounded
        // length), so clips that meet — the halves of a split — leave no frame between them.
        const int64_t startF = std::llround(startSamples);
        double endAt;
        if constexpr (mapped) endAt = clock.samplesAtBeat(clip.startBeat + clip.warpPlayLen());
        else endAt = startSamples + clip.warpPlayLen() * spb;
        const int64_t endF = std::min<int64_t>(startF + wc.frames, std::llround(endAt));
        const double clipDeviceLen = static_cast<double>(endF - startF);
        if constexpr (mapped) lenBeats = clip.warpPlayLen();
        else lenBeats = clipDeviceLen / spb;
        const double ovStart = std::max(blockStart, static_cast<double>(startF));
        const double ovEnd = std::min(blockStart + frames, static_cast<double>(endF));
        if (ovEnd <= ovStart) return;
        const int32_t dstOff = static_cast<int32_t>(std::llround(ovStart - blockStart));
        const int32_t segLen = static_cast<int32_t>(std::llround(ovEnd - ovStart));
        if (segLen <= 0 || dstOff < 0 || dstOff + segLen > frames) return;
        const int64_t cacheBase = std::llround(ovStart) - startF; // 0-based into the cache
        const float* csamp = wc.data();
        const float g = clip.gain * extraGain;
        // A split fade is a few milliseconds of attack or release with the sustain left at
        // full level, so the body is unity. It is its own loop, with no envelope test and no
        // helper call: folding the test into the sample loop cost audio-warp-split +11%, and
        // a body loop that reloaded its pointers cost another +3.6%. The extra sample on
        // each edge covers a rounding step; a body sample it pulls in has sustain gain 1.
        // Every other clip takes the original loop below, unchanged.
        if (!mapped && hasAdsr && clip.adsr.sustain >= 1.0f && !hasVol && !hasPan) {
            int32_t head = 0, tail = segLen;
            if (clip.adsr.attack > 0.0) {
                const double n = startSamples + clip.adsr.attack * spb + 1.0 - ovStart; // j < n
                // Clamp in double before the narrowing cast. The span only covers this
                // block; a long attack must not overflow int32 on the way there.
                const double c = std::clamp(std::ceil(n), 0.0, static_cast<double>(segLen));
                head = static_cast<int32_t>(c);
            }
            if (clip.adsr.release > 0.0) {
                const double n = startSamples + clipDeviceLen - clip.adsr.release * spb - 1.0 - ovStart; // j > n
                const double c = std::clamp(std::floor(n) + 1.0, 0.0, static_cast<double>(segLen));
                tail = static_cast<int32_t>(c);
            }
            if (head > tail) head = tail = segLen; // edges overlap: the whole block fades
            for (int32_t j = 0; j < head; ++j) {
                const int64_t ci = reverseRead ? wc.frames - 1 - (cacheBase + j) : cacheBase + j;
                if (ci < 0 || ci >= wc.frames) continue;
                float l = csamp[ci * 2], r = csamp[ci * 2 + 1];
                applyEnv(ovStart + j, l, r);
                dst[(dstOff + j) * 2] += l * g;
                dst[(dstOff + j) * 2 + 1] += r * g;
            }
            for (int32_t j = head; j < tail; ++j) {
                const int64_t ci = reverseRead ? wc.frames - 1 - (cacheBase + j) : cacheBase + j;
                if (ci < 0 || ci >= wc.frames) continue;
                const float l = csamp[ci * 2], r = csamp[ci * 2 + 1];
                dst[(dstOff + j) * 2] += l * g;
                dst[(dstOff + j) * 2 + 1] += r * g;
            }
            for (int32_t j = tail; j < segLen; ++j) {
                const int64_t ci = reverseRead ? wc.frames - 1 - (cacheBase + j) : cacheBase + j;
                if (ci < 0 || ci >= wc.frames) continue;
                float l = csamp[ci * 2], r = csamp[ci * 2 + 1];
                applyEnv(ovStart + j, l, r);
                dst[(dstOff + j) * 2] += l * g;
                dst[(dstOff + j) * 2 + 1] += r * g;
            }
        } else {
            for (int32_t j = 0; j < segLen; ++j) {
                // Ordinary caches mirror their read index. Mapped caches already hold
                // the requested direction, baked into the source mapping before stretch.
                const int64_t ci = reverseRead ? wc.frames - 1 - (cacheBase + j) : cacheBase + j;
                if (ci < 0 || ci >= wc.frames) continue;
                float l = csamp[ci * 2], r = csamp[ci * 2 + 1];
                if (hasEnv) applyEnv(ovStart + j, l, r);
                dst[(dstOff + j) * 2] += l * g;
                dst[(dstOff + j) * 2 + 1] += r * g;
            }
        }
        return;
    }
    // Warp enabled but the cache isn't ready yet (a rebuild is pending after an
    // edit/tempo change): stay silent rather than fall through and play the clip
    // unwarped (wrong length/pitch) for the brief window until the cache publishes.
    if (clip.warpEnabled) return;

    // Unwarped clips resample at their natural rate with varispeed transpose
    // folded into the read ratio.
    if (!clip.sample) return;
    const SampleBuffer& sb = *clip.sample;
    const double ratio = sb.sourceSampleRate / sr * clip.pitchRatio();
    const int64_t len = clip.effectiveLength();
    const double clipDeviceLen = len / ratio;
    if constexpr (mapped) lenBeats = clock.beatAtSamples(startSamples + clipDeviceLen) - clip.startBeat;
    else lenBeats = clipDeviceLen / spb;

    const double blkLo = std::max(blockStart, startSamples);
    const double blkHi = std::min(blockStart + frames, startSamples + clipDeviceLen);
    if (!(blkHi > blkLo)) return;

    const bool allowSyncFill = forceSyncFill || !deviceBlock_;
    if (sb.isStreaming()) {
        auto posAt = [&](double p) {
            double s = clip.reversed ? clip.sourceOffsetFrames + (len - 1) - (p - startSamples) * ratio
                                     : clip.sourceOffsetFrames + (p - startSamples) * ratio;
            return std::max(clip.sourceOffsetFrames, s);
        };
        const int64_t fA = static_cast<int64_t>(posAt(blkLo));
        const int64_t fB = static_cast<int64_t>(posAt(blkHi - 1.0)) + 1;
        sb.source->preparePlaybackWindow(std::min(fA, fB), std::max(fA, fB), clip.reversed, allowSyncFill);
    }

    int32_t slotHint = -1;
    for (int32_t i = 0; i < frames; ++i) {
        const double p = blockStart + i;
        if (p < startSamples || p >= startSamples + clipDeviceLen) continue;
        // Reverse walks the source region from its last frame back to its first;
        // the interpolation is unchanged (srcPos is still a real source position).
        double srcPos = clip.reversed ? clip.sourceOffsetFrames + (len - 1) - (p - startSamples) * ratio
                                      : clip.sourceOffsetFrames + (p - startSamples) * ratio;
        if (srcPos < clip.sourceOffsetFrames) srcPos = clip.sourceOffsetFrames;
        const int64_t i0 = static_cast<int64_t>(srcPos);
        const double frac = srcPos - i0;
        float l0, r0, l1, r1;
        sb.readStereoFast(i0, slotHint, allowSyncFill, l0, r0);
        sb.readStereoFast(i0 + 1, slotHint, allowSyncFill, l1, r1);
        float l = static_cast<float>(l0 + (l1 - l0) * frac) * clip.gain * extraGain;
        float r = static_cast<float>(r0 + (r1 - r0) * frac) * clip.gain * extraGain;
        // Short edge fade (~3 ms) so a clip that starts/ends mid-waveform doesn't click.
        const float eg = static_cast<float>(
            audioClipEdgeGain(p - startSamples, clipDeviceLen, sr, clip.fadeHead, clip.fadeTail));
        l *= eg;
        r *= eg;
        applyEnv(p, l, r);
        dst[i * 2] += l;
        dst[i * 2 + 1] += r;
    }
}

// Freeze playback (M7): fill `dst` from the track's frozen buffer for this segment.
// The buffer is indexed by beat (frame = beat·frozenSpb), so it resolves correctly at
// any render sample rate (an export bounce at a different rate resamples for free).
void Engine::fillFrozen(Track& t, float* dst, int32_t frames, double blockStart, double spb) {
    const auto bufPtr = t.frozenBuf; // copy the shared_ptr (keeps it alive)
    if (!bufPtr || spb <= 0.0 || t.frozenSpb <= 0.0) {
        std::fill_n(dst, frames * 2, 0.0f);
        return;
    }
    const std::vector<float>& buf = *bufPtr;
    const int64_t n = static_cast<int64_t>(buf.size() / 2);
    const auto* timing = t.frozenTiming.get();
    const bool mappedClock = transport_.hasTempoMap();
    const double elapsed = transport_.playheadSamples();
    const double origin = timing && timing->map ? timing->map->secondsAt(timing->startBeat) * timing->sampleRate : 0.0;
    const bool sameMap = timing && timing->map && timing->map.get() == transport_.tempoMap();
    for (int32_t i = 0; i < frames; ++i) {
        const double beat = !sameMap && mappedClock ? transport_.beatAtSamples(elapsed + i) : (blockStart + i) / spb;
        const double srcF = timing && timing->map
            ? sameMap ? (elapsed + i) * timing->sampleRate / transport_.sampleRate() - origin
                : timing->map->secondsAt(beat) * timing->sampleRate - origin
            : (beat - (timing ? timing->startBeat : 0.0)) * t.frozenSpb;
        const int64_t i0 = static_cast<int64_t>(srcF);
        if (srcF < 0.0 || i0 >= n) {
            dst[i * 2] = 0.0f;
            dst[i * 2 + 1] = 0.0f;
            continue;
        }
        const int64_t i1 = (i0 + 1 < n) ? i0 + 1 : i0;
        const float fr = static_cast<float>(srcF - i0);
        dst[i * 2] = buf[i0 * 2] + (buf[i1 * 2] - buf[i0 * 2]) * fr;
        dst[i * 2 + 1] = buf[i0 * 2 + 1] + (buf[i1 * 2 + 1] - buf[i0 * 2 + 1]) * fr;
    }
}

// Is this track currently driven by a Session slot (which owns its own loop
// clock)? Such tracks are exempt from the transport-loop / stop voice flush.
static inline bool sessionActiveOf(const Track& t) {
    return t.sessionPlayer && t.sessionPlayer->playing.load(std::memory_order_relaxed) >= 0;
}

// The transport loop just wrapped (audio thread, #29). MIDI FX keep their pattern and pending
// offs across the seam instead of being reset. A take recording into the Arrangement splits each
// note held across the seam: the part played so far ends at the loop end, and the note carries
// on from the loop start (a key pressed just before the seam — a head under 1/64 beat — moves
// to the loop start whole). A Session slot take times notes on its own loop clock: untouched.
void Engine::onLoopWrap(Graph* g, double loopStartBeat, double loopEndBeat) {
    const double jump = loopStartBeat - loopEndBeat;
    if (rtPassSerial_ != 0) // #971: what plays ends at the loop end and goes on from its start
        if (const uint32_t ps = passSerial_.load(std::memory_order_acquire); ps == rtPassSerial_)
            pushPassEvent({LaunchEvent::Seam, 0, -1, loopEndBeat, loopStartBeat, 1.0f, ps});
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
        rn.lane = lane; rn.routedToken = token;
        if (head >= kMinHead) pushRecorded(rn);
        start = loopStartBeat;
    };
    for (int32_t k = 0; k < rtMidiLaneCount_; ++k) { // every lane of the take (specs/086)
        RtMidiLane& L = rtMidiLanes_[static_cast<size_t>(k)];
        for (int p = 0; p < 128; ++p)
            if (L.pendingActive[p]) split(k, p, L.pendingStart[p], L.pendingVel[p]);
        for (int i = 0; i < L.routedNotes.size(); ++i) {
            auto& note = L.routedNotes.at(i); split(k, note.pitch, note.start, note.velocity, note.token);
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
void Engine::triggerPassReplace() {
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
void Engine::processMasterChain(Graph& g, float* out, int32_t numFrames, double spb, int32_t nAnchors) {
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

size_t Engine::captureMasterMidi(const Graph& g, MasterMidiSlice* dst, MidiEv* events, size_t cursor, size_t capacity) {
    for (auto mask = renderSidechainSlots_.masterMidi; mask; mask &= mask - 1, ++dst) {
        const auto source = renderSidechainSlots_.keys[std::countr_zero(mask)].track;
        const int32_t index = g.routingPlan->findTrackIndex(source);
        const auto* track = index >= 0 ? g.tracks[static_cast<size_t>(index)].get() : nullptr;
        dst->playable = track && track->type() == TrackType::Instrument && !(track->frozen() && track->frozenBuf);
        dst->eventOffset = static_cast<uint32_t>(cursor);
        dst->count = 0;
        dst->endMask = 0;
        if (!dst->playable) continue;
        dst->start = rs_->blockMidiStart[index];
        dst->endMask = static_cast<int16_t>(track->liveHeld->midiKey.mask);
        const size_t count = std::min(static_cast<size_t>(rs_->blockMidiN[index]), capacity - cursor);
        if (count) std::copy_n(rs_->blockMidi[index].data(), count, events + cursor);
        dst->count = static_cast<uint16_t>(count);
        cursor += count;
    }
    return cursor;
}

void Engine::feedMasterKey(const Graph& g, Device& d, int32_t frames) {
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
            d.setMidiKeyBlock({key.source, masterMidiEvents_ + slice.eventOffset, slice.count,
                slice.playable ? &slice.start : nullptr, slice.endMask});
        } else d.setMidiKeyBlock({key.source});
        // A device that takes both (Shutter with MIDI pattern retrigger) still gets its audio
        // key below, as on a track: MIDI restarts the pattern, the audio drives the gate.
        // canSwitchSidechainSignal() is what reserves it a Master audio row too.
    }
    const float* input = key.part ? silentKey_.data() : nullptr;
    if (slot >= 0 && masterAudioKeys_) {
        const uint32_t pre = renderSidechainSlots_.masterPre, post = renderSidechainSlots_.masterPost;
        const uint32_t bit = uint32_t{1} << slot, below = bit - 1;
        if ((key.pre ? pre : post) & bit) {
            const size_t row = key.pre ? std::popcount(pre & below) : std::popcount(pre) + std::popcount(post & below);
            input = masterAudioKeys_ + row * masterAudioKeyStride_;
        }
    }
    d.setSidechain(input, frames);
    if (!d.wantsMidiKey()) observeAudioKey(d.keyActivity, input, frames);
    d.setSidechainLate(false);
}

void Engine::processMasterPiece(Graph& g, float* out, int32_t n, double spb, double s0, bool rolling, bool snap) {
    Track& master = *g.masterTrack;
    const bool mappedMaster = transport_.hasTempoMap();
    const bool lanes = !master.automation.empty();
    const double s1 = s0 + (rolling ? n : 0);
    double beat = 0.0, endBeat = 0.0, chunkSpb = spb;
    float pan = std::clamp(master.pan(), -1.0f, 1.0f), startPan = pan;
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
            applyMasterLanes(master, beat);
            // The pan stage ramps to the lane's value at the chunk's end, so a drawn
            // pan sweep is followed exactly, not one chunk late.
            if (const TrackLane* pl = g.routingPlan ? g.routingPlan->masterPanLane() : masterPanLane(master)) {
                startPan = std::clamp(pl->valueAt(beat), -1.0f, 1.0f);
                pan = std::clamp(pl->valueAt(endBeat), -1.0f, 1.0f);
            }
        }
    }
    for (auto& d : master.devices) {
        if (!d) continue;
        if (d->bypassed()) {
            RoutingOutputScope::audio(d->outputActivity, out, n);
            continue;
        }
        if (spb > 0.0) d->setTransport(beat, chunkSpb, rolling);
        feedMasterKey(g, *d, n);
        if (auto* rack = d->asRack(); rack && rack->hasSidechainChild())
            rack->forEachChildDevice([&](Device& child) { feedMasterKey(g, child, n); });
        d->process(out, n);
        RoutingOutputScope::audio(d->outputActivity, out, n);
    }
    if (snap) masterPanSnap(startPan, g.panLaw); // from where the playhead landed
    masterPanStage(out, n, pan, g.panLaw);
}

void Engine::processBlock(float* out, float* cue, int32_t numFrames) {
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
    const RoutingOutputScope outputScope(keyActivityBlock_);
    const SidechainSlots slots = g ? g->sidechainSlots : SidechainSlots{};
    for (int s = 0; s < kMaxRoutes; ++s) if (slots.keys[s] != renderSidechainSlots_.keys[s]) {
        // A reused slot must never expose its previous source's delayed audio.
        std::fill(routeBus_[s].begin(), routeBus_[s].end(), 0.0f);
        std::fill(routeBusPre_[s].begin(), routeBusPre_[s].end(), 0.0f);
    }
    renderSidechainSlots_ = slots;
    const bool tempoChanged = transport_.attachTempoMap(g ? g->tempoMap.get() : nullptr);
    struct TempoScope { Transport& t; ~TempoScope() { t.detachTempoMap(); } } tempoScope{transport_};
    if (tempoChanged && transport_.isPlaying()) seekedThisBlock_ = seekedWhileRolling_ = true;
    drainCommands(g);
    for (int32_t i = 0; i < numFrames * 2; ++i) out[i] = 0.0f;
    if (cue) std::fill(cue, cue + static_cast<size_t>(numFrames) * 2, 0.0f);

    const double sr = transport_.sampleRate();
    const double spb = transport_.samplesPerBeat();
    bool playing = transport_.isPlaying(); // flips to true mid-block when a count-in runs out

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
                    releaseHeldControllers(*tptr->instrument); // a clip's pedal / wheel (specs/020)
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
            pushPassEvent({LaunchEvent::Stop, 0, -1, rtPassEndBeat_, 0.0, 1.0f, ps});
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
    if (chase) {
        const double b = transport_.positionBeats() * transport_.timeSigDenom() / 4.0;
        const auto whole = static_cast<int64_t>(std::floor(b));
        lastBeatEmitted_ = b - whole < 1e-8 ? whole - 1 : whole;
        clickRemaining_ = 0;
    }
    renderWasPlaying_ = playing;

    // Split the block at loop boundaries so the loop is sample-accurate: nothing
    // past the loop end sounds, and the playhead lands exactly on loopStart so a
    // note at the loop start (beat 0) retriggers every cycle.
    int32_t done = 0;
    int32_t loopSeams[16];
    int32_t nLoopSeams = 0; // block offsets where the loop wrapped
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
    const size_t cvWrites = plan ? plan->masterCvLinks().size() : 0;
    const uint32_t masterPre = renderSidechainSlots_.masterPre, masterPost = renderSidechainSlots_.masterPost;
    const size_t keyCount = std::popcount(masterPre) + std::popcount(masterPost);
    const size_t midiKeyCount = std::popcount(renderSidechainSlots_.masterMidi);
    const size_t keyStride = static_cast<size_t>(numFrames) * 2;
    auto* masterTimeline = plan ? plan->masterTimeline() : nullptr;
    RenderRoutingPlan::MasterTimeline offlineTimeline;
    if (masterTimeline && !deviceBlock_ && (static_cast<size_t>(numFrames) > masterTimeline->segments.size()
        || keyCount * keyStride > masterTimeline->audioKeys.size())) {
        offlineTimeline.prepare(static_cast<size_t>(numFrames), cvWrites, keyCount, midiKeyCount);
        masterTimeline = &offlineTimeline;
    }
    if (masterTimeline && keyCount * keyStride > masterTimeline->audioKeys.size()) masterTimeline = nullptr;
    size_t masterSegments = 0, masterMidiCursor = 0;
    size_t masterCapacity = masterTimeline ? masterTimeline->segments.size() : 0;
    if (masterCapacity && cvWrites) masterCapacity = std::min(masterCapacity, masterTimeline->cv.size() / cvWrites);
    if (masterCapacity && midiKeyCount) masterCapacity = std::min(masterCapacity, masterTimeline->midi.size() / midiKeyCount);
    while (done < numFrames) {
        transport_.rejoinLoop(); // a clock change put a played-on playhead back in the loop
        if (playing && transport_.wrapsAtLoopEnd() && transport_.playheadSamples() >= transport_.loopEndSamples() - 0.5) {
            // No voice flush here: clip notes crossing the loop end get note-offs in the next
            // segment (seamOffs_), so live-held keys keep sounding and tails ring out (#29).
            seamEndSamples_ = transport_.playheadSamples();
            transport_.wrapToLoopStart();
            if (hybrid_) hybrid_->invalidate(false);
            if (spb > 0.0) onLoopWrap(g, transport_.beatAtSamples(transport_.loopStartSamples()), transport_.beatAtSamples(seamEndSamples_));
            lastBeatEmitted_ = static_cast<int64_t>(std::ceil(transport_.positionBeats() * transport_.timeSigDenom() / 4.0 - 1e-8)) - 1;
            seamOffs_ = true;
            chase = true;
            if (nLoopSeams < 16) loopSeams[nLoopSeams++] = done; // declick this seam below
        }
        int32_t seg = std::min(numFrames - done, kMaxBlock);
        if (playing && transport_.isLooping()) {
            const double toEnd = transport_.loopEndSamples() - transport_.playheadSamples();
            if (toEnd > 0.5 && toEnd < seg) seg = std::max(1, static_cast<int32_t>(std::lround(toEnd)));
        }
        // End the segment where the count-in runs out, so the transport rolls on that sample.
        if (countInActive_ && spb > 0.0) {
            const double left = (countInTotal_ - countInPos_) * spb * 4.0
                / std::max(1, transport_.timeSigDenom());
            if (left < seg) seg = std::max(1, static_cast<int32_t>(std::lround(left)));
        }
        const double segStart = transport_.playheadSamples();
        double localSpb = spb, musicalStart = segStart;
        if (transport_.hasTempoMap()) {
            const double beatStart = transport_.positionBeats();
            if (playing) {
                const auto& points = g->tempoMap->points;
                auto next = std::upper_bound(points.begin(), points.end(), beatStart + 1e-8,
                    [](double b, const auto& p) { return b < p.beat; });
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
            if (presentationFrames == 0) { presentationStart = segStart; presentationLead = done; }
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
                masterTimeline->midiEvents.data(), masterMidiCursor, masterTimeline->midiEvents.size());
        // #971: a running take reports the Session launches this segment applied — outside the
        // track loop, so the render path pays one load when no take runs.
        if (g && playing && localSpb > 0.0 && passSerial_.load(std::memory_order_relaxed) != 0)
            reportPassEvents(g, musicalStart / localSpb, seg / localSpb);
        chaseNotes_ = chase = seamOffs_ = false;
        bool countInDone = false;
        if (playing) renderMetronome(out + done * 2, seg, segStart);
        else if (countInActive_)
            countInDone = renderCountIn(out + done * 2, seg, spb);
        transport_.advanceBy(seg);
        done += seg;
        if (countInDone) {
            transport_.play();
            endCountIn();
            launchCountInSlot();
            // Let the metronome click the beat we launch on (not when starting mid-beat).
            const double b = transport_.positionBeats() * transport_.timeSigDenom() / 4.0;
            const int64_t fb = static_cast<int64_t>(std::floor(b));
            lastBeatEmitted_ = (b - fb < 1e-6) ? fb - 1 : fb;
            playing = chase = renderWasPlaying_ = true;
        }
    }

    // Declick each loop seam: the playhead jumps and sounding voices are cut at the
    // wrap, so the mix has a hard discontinuity there. Fade the mix down over the last
    // ~1.5 ms before the seam and up over the first ~1.5 ms after it — a tiny notch that
    // removes the click for instruments and audio alike, every cycle.
    if (nLoopSeams > 0) {
        const int32_t kD = std::max(8, std::min(96, static_cast<int32_t>(sr * 0.0015)));
        for (int32_t si = 0; si < nLoopSeams; ++si) {
            const int32_t s = loopSeams[si];
            const int32_t kb = std::min(kD, s), ka = std::min(kD, numFrames - s);
            for (int32_t m = 0; m < kb; ++m) { // fade out into the seam
                const double gN = 0.5 - 0.5 * std::cos(kTwoPi * 0.5 * (double)(kb - m) / (kb + 1));
                out[(s - kb + m) * 2] *= (float)gN;
                out[(s - kb + m) * 2 + 1] *= (float)gN;
            }
            for (int32_t m = 0; m < ka; ++m) { // fade in out of the seam
                const double gN = 0.5 - 0.5 * std::cos(kTwoPi * 0.5 * (double)(m + 1) / (ka + 1));
                out[(s + m) * 2] *= (float)gN;
                out[(s + m) * 2 + 1] *= (float)gN;
            }
        }
    }

    publishHeldSnapshot(captureNow_); // live + routed capture for this block done (#56)

    renderTone(out, numFrames);
    renderPreview(out, numFrames); // audition voice (M7-4a), pre-master

    // Master effect chain (post-mix, pre-fader) and master pan (specs/099): run the whole mix
    // through the master track's devices, then the pan stage, in kMaxBlock chunks so each
    // device sees at most a full block — and the master's own lanes (Pan, device params) are
    // read per chunk, as track lanes are per segment, however long the call (export).
    // Fast path: no devices, no lanes, centred and nothing ramping — the master is a wire, as it
    // was before the pan stage, and the per-block cost stays what it was (perf gate).
    if (keyActivityBlock_ && g && g->masterTrack)
        RoutingOutputScope::audio(g->masterTrack->liveHeld->routingInputActivity, out, numFrames);
    const bool masterWire = !g || !g->masterTrack ||
        (g->masterTrack->devices.empty() && g->masterTrack->automation.empty() && g->masterTrack->pan() == 0.0f &&
         masterPanG_[0] == 1.0f && masterPanG_[1] == 0.0f && masterPanG_[2] == 0.0f && masterPanG_[3] == 1.0f);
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
            processMasterPiece(*g, out + segment.off * 2, end - segment.off, spb,
                segment.samples, segment.rolling, segment.jump);
        }
        masterAudioKeys_ = nullptr;
        masterMidiKeys_ = nullptr;
        masterMidiEvents_ = nullptr;
    } else if (!masterWire) processMasterChain(*g, out, numFrames, spb, nAnchors);

    const float mv = masterVolume_.load(std::memory_order_relaxed);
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
        msqL += l * (double)l;
        msqR += r * (double)r;
        msLR += l * (double)r;
    }
    render_detail::stereoFold(masterStereoL_, masterStereoR_, masterStereoLR_, msqL, msqR, msLR, numFrames,
        cachedStereoBlockStep(numFrames, transport_.sampleRate()));
    masterPeakL_.store(mpkL, std::memory_order_relaxed);
    masterPeakR_.store(mpkR, std::memory_order_relaxed);
    transport_.publishPresentation(presentationStart, presentationFrames, presentationLead,
        deviceBlock_ && backend_ ? std::max(numFrames, backend_->bufferFrames()) : numFrames);
    masterRmsL_.store(render_detail::rmsFromSquareSum(msqL, numFrames), std::memory_order_relaxed);
    masterRmsR_.store(render_detail::rmsFromSquareSum(msqR, numFrames), std::memory_order_relaxed);
    if (g && g->masterTrack && !g->masterTrack->modulators.empty()) g->masterTrack->setMeter(mpkL, mpkR,
        render_detail::rmsFromSquareSum(msqL, numFrames), render_detail::rmsFromSquareSum(msqR, numFrames));
    cueSeg_ = nullptr;
    if (cue) finishCue(cue, numFrames);
    if (keyActivityBlock_ || completedKeyActivityBlock_.load(std::memory_order_relaxed)) {
        completedKeyActivityBlock_.store(keyActivityBlock_, std::memory_order_relaxed);
        completedKeyActivityRevision_.store(g ? g->routingRevision : 0, std::memory_order_release);
    }
}

// The Cue bus after every tap and click (specs/089): the Cue level, the same NaN / clip
// safety net as Main, and the Cue meter. Never through the master chain or master fader.
void Engine::finishCue(float* cue, int32_t numFrames) {
    const float gain = cueGain_.load(std::memory_order_relaxed);
    float pkL = 0.0f, pkR = 0.0f;
    double sqL = 0.0, sqR = 0.0;
    for (int32_t i = 0; i < numFrames; ++i) {
        float l = cue[i * 2] * gain;
        float r = cue[i * 2 + 1] * gain;
        if (!std::isfinite(l)) l = 0.0f;
        if (!std::isfinite(r)) r = 0.0f;
        l = std::clamp(l, -1.0f, 1.0f);
        r = std::clamp(r, -1.0f, 1.0f);
        cue[i * 2] = l;
        cue[i * 2 + 1] = r;
        pkL = std::max(pkL, std::fabs(l));
        pkR = std::max(pkR, std::fabs(r));
        sqL += l * (double)l;
        sqR += r * (double)r;
    }
    cuePeakL_.store(pkL, std::memory_order_relaxed);
    cuePeakR_.store(pkR, std::memory_order_relaxed);
    cueRmsL_.store(render_detail::rmsFromSquareSum(sqL, numFrames), std::memory_order_relaxed);
    cueRmsR_.store(render_detail::rmsFromSquareSum(sqR, numFrames), std::memory_order_relaxed);
}

// Fill `dst` with what a monitoring audio track hears: the hardware input pulled for this
// segment, or its source track's previous-block post-fader route tap. Guards against the
// obvious feedback loops (itself, master, or a group it sits inside) by staying silent.
void Engine::renderMonitorInput(Graph* g, const Track& t, float* dst, int32_t frames) {
    const int32_t src = t.recordInputSource();
    if (src == 0) {
        // The track's own column(s) of this segment's capture (specs/086); a mono pick sounds
        // in the middle (#340), a channel the layout doesn't carry is silent.
        const size_t w = static_cast<size_t>(std::max(layoutAudio_.count, 0));
        const int32_t cL = layoutAudio_.column(t.inputFirst());
        const int32_t cR = t.inputWidth() == 2 ? layoutAudio_.column(t.inputFirst() + 1) : cL;
        const float* in = monitorHwBuf_.data();
        for (int32_t i = 0; i < frames; ++i) {
            const size_t row = static_cast<size_t>(i) * w;
            dst[i * 2] = cL >= 0 ? in[row + static_cast<size_t>(cL)] : 0.0f;
            dst[i * 2 + 1] = cR >= 0 ? in[row + static_cast<size_t>(cR)] : 0.0f;
        }
        return;
    }
    std::fill_n(dst, frames * 2, 0.0f);
    if (src < 0 || src == t.id()) return;
    for (int32_t a = t.groupId(), hops = 0; a >= 0 && hops < 64; ++hops) { // ancestor group?
        if (a == src) return;
        int32_t parent = -1;
        for (auto& o : g->tracks)
            if (o->id() == a) {
                parent = o->groupId();
                break;
            }
        a = parent;
    }
    // The source's post-fader tap, `monitorLag_` frames behind: a continuous stream (#563).
    const int32_t slot = renderRouteSlotForTrack(src);
    if (slot < 0 || trackTapRingTrack_[slot] != src) return; // routed this segment: silent once
    const float* ring = trackTapRing_[slot].data();
    constexpr int64_t mask = kTrackTapRingFrames - 1;
    const int64_t from = trackTapRingPos_ - monitorLag_; // before the first lag: the ring's zeros
    for (int32_t i = 0; i < frames; ++i) {
        const size_t k = static_cast<size_t>((from + i) & mask) * 2;
        dst[i * 2] = ring[k];
        dst[i * 2 + 1] = ring[k + 1];
    }
    // A lag that just changed crossfades from the old read position, so the change neither
    // skips nor repeats frames audibly. The old position stays inside what has been written
    // (see advanceMonitorLag), so both reads are real signal.
    if (monitorFadePos_ >= monitorFadeLen_) return;
    const int64_t old = trackTapRingPos_ - monitorLagFrom_;
    const int32_t n = std::min(frames, monitorFadeLen_ - monitorFadePos_);
    for (int32_t i = 0; i < n; ++i) {
        const float w = static_cast<float>(monitorFadePos_ + i) / static_cast<float>(monitorFadeLen_);
        const size_t k = static_cast<size_t>((old + i) & mask) * 2;
        dst[i * 2] = w * dst[i * 2] + (1.0f - w) * ring[k];
        dst[i * 2 + 1] = w * dst[i * 2 + 1] + (1.0f - w) * ring[k + 1];
    }
}

// The monitoring lag for this segment (#563): never shorter than the segment, so a read never
// reaches frames not yet written. It grows at once and shrinks to the longest segment of the
// last second, so an export's long chunks or a larger buffer don't keep their latency for good.
void Engine::advanceMonitorLag(int32_t frames) {
    const int32_t was = monitorLag_;
    int32_t lag = std::max(was, frames);
    if (frames > monitorLagPeak_) monitorLagPeak_ = frames;
    monitorLagWindow_ += frames;
    const double sr = transport_.sampleRate() > 0 ? transport_.sampleRate() : 44100.0;
    if (static_cast<double>(monitorLagWindow_) >= sr) {
        if (monitorLagPeak_ < lag) lag = monitorLagPeak_;
        monitorLagPeak_ = 0;
        monitorLagWindow_ = 0;
    }
    if (lag == was) return;
    monitorLag_ = lag;
    // Crossfade from the old read position (~10 ms). Shrinking, the old position is further
    // back: written. Growing, it runs into unwritten frames `was` frames into this segment, so
    // the fade ends there. From nothing (the first segment) there is nothing to fade from.
    const int32_t fade = static_cast<int32_t>(0.010 * sr);
    monitorLagFrom_ = was;
    monitorFadePos_ = 0;
    monitorFadeLen_ = lag < was ? fade : std::min(fade, was);
}

// Append this segment's post-fader taps to the monitoring rings (#563). A slot that now mirrors
// another source starts from silence rather than the old source's frames.
void Engine::publishTrackTapRings(int32_t frames) {
    const int32_t n = renderSidechainSlots_.count;
    const int32_t limit = std::max(n, trackTapRingHighWater_);
    if (limit > 0) {
        constexpr int64_t mask = kTrackTapRingFrames - 1;
        int32_t newHigh = 0;
        for (int32_t s = 0; s < limit; ++s) {
            const int32_t id = s < n ? renderSidechainSlots_.keys[s].track : -1;
            if (id < 0) {
                trackTapRingTrack_[s] = -1;
                continue;
            }
            const uint64_t part = renderSidechainSlots_.keys[s].part;
            if (part != 0) { // monitoring hears whole tracks only
                trackTapRingTrack_[s] = -1;
                continue;
            }
            newHigh = s + 1;
            float* ring = trackTapRing_[s].data();
            if (trackTapRingTrack_[s] != id) {
                std::fill_n(ring, static_cast<size_t>(kTrackTapRingFrames) * 2, 0.0f);
                trackTapRingTrack_[s] = id;
            }
            const float* tap = routeBusNext_[s].data();
            for (int32_t i = 0; i < frames; ++i) {
                const size_t k = static_cast<size_t>((trackTapRingPos_ + i) & mask) * 2;
                ring[k] = tap[i * 2];
                ring[k + 1] = tap[i * 2 + 1];
            }
        }
        trackTapRingHighWater_ = newHigh;
    }
    trackTapRingPos_ += frames;
    if (monitorFadePos_ < monitorFadeLen_) monitorFadePos_ = std::min(monitorFadeLen_, monitorFadePos_ + frames);
}

// Per-leaf DSP for Pass 1 : render the track's dry stereo (pre-fader,
// pre-device) into dst. Per-track state only (plus read-only shared) —
// bit-identical in pool tasks and inline. Session clocks (shared followRng_)
// advance in the serial pre-pass, never here.
bool Engine::renderLeafDry(Track& t, float* dst, const LeafWork& w, Graph* g, int32_t frames, double blockStart,
    double spb, bool playing, const TransportInfo& ti, bool arrangementActive, size_t trackIdx) {
    const RoutingOutputScope outputScope(keyActivityBlock_);
    // 1) Render the track's dry stereo (pre-fader).
    switch (w.path) {
    case LeafPath::Frozen: fillFrozen(t, dst, frames, blockStart, spb); return true;
    case LeafPath::Monitor: renderMonitorInput(g, t, dst, frames); return true;
    case LeafPath::SessionInst:
        feedInstrumentKeys(g, t, frames); // a Session clip plays the same instrument: its keys too
        feedPartTaps(t); // a Session clip plays the same pads: their keys too (specs/050)
        renderSessionSlotRaw(t, dst, frames, spb, g, blockStart);
        if (t.instrument) {
            RoutingOutputScope::audio(t.instrument->outputActivity, dst, frames);
            t.instrument->setPartTaps(nullptr, 0);
        }
        sessionPostRender(t, frames / spb);
        return true;
    case LeafPath::SessionAudio:
        renderSessionAudioSlotRaw(t, dst, frames, spb);
        sessionPostRender(t, frames / spb);
        return true;
    case LeafPath::Instrument: {
        if (t.instrument) {
            t.instrument->setTransportInfo(ti); // hosted-plugin sync
            feedInstrumentKeys(g, t, frames);
        }
        feedPartTaps(t);
        const bool wroteAudio = renderInstrumentRaw(g, t, dst, frames, blockStart, spb, playing, trackIdx);
        if (t.instrument) {
            RoutingOutputScope::audio(t.instrument->outputActivity, dst, frames);
            t.instrument->setPartTaps(nullptr, 0);
        }
        return wroteAudio;
    }
    case LeafPath::AudioClips: renderTrackAudioClipsRaw(t, dst, frames, blockStart, spb); return true;
    case LeafPath::Tail: std::fill_n(dst, frames * 2, 0.0f); return false; // the chain alone rings on
    case LeafPath::Skip: return false; // unreachable (pre-pass filters Skip out)
    }
    return true;
}

// Parts of a track's instrument that keys listen to (specs/050): hand it where each one's Pre /
// Post goes this block (it copies the table; a block may render in pieces). The Next buses are
// written by this track alone, so the parallel leaf render stays race-free. Audio thread.
void Engine::feedPartTaps(const Track& t) {
    if (!t.instrument) return;
    Instrument::PartTap taps[kMaxRoutes];
    int32_t nTaps = 0;
    for (int32_t s = 0, n = renderSidechainSlots_.count; s < n; ++s) {
        if (renderSidechainSlots_.keys[s].track != t.id()) continue;
        const uint64_t part = renderSidechainSlots_.keys[s].part;
        if (part != 0) taps[nTaps++] = {part, routeBusPreNext_[s].data(), routeBusNext_[s].data()};
    }
    t.instrument->setPartTaps(taps, nTaps);
}

// The key buffer for a consumer: its route slot's tap, nullptr for none — or, for a part key
// whose part is gone (specs/050), silence: a detector handed nullptr keys off its own input,
// and the key is shown as missing, not as Internal. This block's tap once the source has
// written it (routeFresh_, #676), else the previous block's.
const float* Engine::keyBuffer(int32_t src, uint64_t part, bool pre, int32_t consumerTrack) const {
    const int32_t s = renderRouteSlotFor(src, part);
    if (s >= 0) {
        if (routeFresh_[s] && !(renderSidechainSlots_.previousMask(consumerTrack) & (uint32_t{1} << s)))
            return pre ? routeBusPreNext_[s].data() : routeBusNext_[s].data();
        return pre ? routeBusPre_[s].data() : routeBus_[s].data();
    }
    return part != 0 ? silentKey_.data() : nullptr;
}

// Hand a device its sidechain key for this block (the source track's signal, pre- or post-FX
// tap: this block's when the source rendered first, see keyBuffer) or its MIDI key; a rack
// passes keys on to its chain children, each with its own source (specs/044). Audio thread.
void Engine::observeAudioKey(RoutingInputActivity& activity, const float* input, int32_t frames) {
    if (!keyActivityBlock_ || !input) return;
    activity.observeAudio(keyActivityBlock_, simd_audio::peakAbs(input, frames * 2));
}

void Engine::feedDeviceKey(Graph* g, Device& d, int32_t ownTrackId, int32_t frames, bool measure) {
    const auto key = sidechainSettings(*g, d);
    const int32_t src = key.source;
    d.setRenderedSidechain(src, key.gain, key.mix);
    const float* input = src >= 0 ? keyBuffer(src, key.part, key.pre != 0, ownTrackId) : nullptr;
    d.setSidechain(input, frames);
    if (measure && input && !d.wantsMidiKey()) observeAudioKey(d.keyActivity, input, frames);
    const int32_t slot = renderRouteSlotFor(src, key.part);
    d.setSidechainLate(slot >= 0 && (!routeFresh_[slot] || (renderSidechainSlots_.previousMask(ownTrackId) & (uint32_t{1} << slot))));
    if (src >= 0 && d.wantsMidiKey()) feedMidiKey(g, d, src, measure);
    else if (d.wantsOwnMidiKey()) feedMidiKey(g, d, ownTrackId, false);
    else if (d.wantsMidiKey()) d.setMidiKeyBlock({});
    if (auto* r = d.asRack()) feedRackChildKeys(g, *r, ownTrackId, frames, measure);
}

// React (Nota Flux): hand a listening instrument its source track's post-fader signal (see
// keyBuffer) just before it renders; and the keyed devices and instruments inside an Instrument
// Rack's chains theirs (specs/044). Audio thread.
void Engine::feedInstrumentKeys(Graph* g, Track& t, int32_t frames) {
    if (!t.instrument) return;
    const auto key = sidechainSettings(*g, *t.instrument);
    t.instrument->setRenderedSidechain(key.source);
    const float* input = key.source >= 0 ? keyBuffer(key.source, key.part, false, t.id()) : nullptr;
    t.instrument->setSidechain(input, frames);
    if (input) observeAudioKey(t.instrument->keyActivity, input, frames);
    if (auto* r = t.instrument->asRack()) feedRackChildKeys(g, *r, t.id(), frames);
}

void Engine::feedRackChildKeys(Graph* g, const RackCore& r, int32_t ownTrackId, int32_t frames, bool measure) {
    if (!r.hasSidechainChild()) return;
    r.forEachChildDevice([&](Device& c) {
        if (!c.bypassed() && !c.asRack()) feedDeviceKey(g, c, ownTrackId, frames, measure);
    });
    r.forEachChildInstrument([&](Instrument& i) {
        const auto key = sidechainSettings(*g, i);
        i.setRenderedSidechain(key.source);
        const float* input = key.source >= 0 ? keyBuffer(key.source, key.part, false, ownTrackId) : nullptr;
        i.setSidechain(input, frames);
        if (measure && input) observeAudioKey(i.keyActivity, input, frames);
        if (auto* nested = i.asRack()) feedRackChildKeys(g, *nested, ownTrackId, frames, measure);
    });
}

void Engine::mixGraph(Graph* g, float* out, int32_t frames, double blockStart, double elapsedStart, bool playing,
    double spb) {
    if (g->mainAudio) mixMainAudio(g, out, frames, blockStart, elapsedStart, playing, spb);
    else RenderGraphExecutor::mixGraph(*this, g, out, frames, blockStart, elapsedStart, playing, spb);
}

// Explicit main destinations retain their prepared dependency graph. The default
// Group/Return route uses the shared parent executor below.
void Engine::mixMainAudio(Graph* g, float* out, int32_t frames, double blockStart, double elapsedStart, bool playing, double spb) {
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
        const float stereoA = cachedStereoBlockStep(frames, srLaw); // Stereo Map averages (specs/008)
        RenderGraphExecutor::beginHybridSegment(*this, g, frames, blockStart, spb, srLaw, playing);

        // Automation (M9): read-mode block-rate eval — write each active lane's
        // value into its target atomic before the mix reads it. Always runs (also
        // when stopped: the playhead is static, so scrub shows automation too).
        if (spb > 0.0) applyAutomation(g, blockStart / spb, (blockStart + frames) / spb);

        // CV modulation (Phase 3): drive modulated device params to base∘mod for this
        // segment. The device atomic holds the live modulated value continuously (no
        // restore), so the UI shows the movement smoothly; the base lives in the link.
        if (spb > 0.0) {
            const double srMod = transport_.sampleRate() > 0 ? transport_.sampleRate() : 44100.0;
            updateModulators(g, blockStart / spb, elapsedStart / srMod, frames / srMod); // stateful + Math
            applyModulation(g, blockStart / spb, elapsedStart / srMod);
        }

        // Transport snapshot for this segment: pushed to every instrument/device
        // before it runs so hosted plugins drive their own tempo-synced behaviour off
        // the DAW clock (AudioPlayHead). Built-ins ignore it; racks forward to children.
        const TransportInfo ti = transport_.transportInfo(transport_.hasTempoMap() ? transport_.playheadSamples() : blockStart);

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
        pullMonitorInput(frames);
        advanceMonitorLag(frames); // a monitored track's lag, before any track reads it (#563)
        constexpr int kMaxFeeds = 16;
        int32_t feedIds[kMaxFeeds];
        int numFeeds = 0;
        if (recSrc > 0) feedIds[numFeeds++] = recSrc;
        for (auto& t : g->tracks)
            if (t->type() == TrackType::Audio && t->monitor() && t->recordInputSource() > 0 && numFeeds < kMaxFeeds)
                feedIds[numFeeds++] = t->recordInputSource();
        auto feedsMonitor = [&](int32_t id) {
            for (int i = 0; i < numFeeds; ++i)
                if (feedIds[i] == id) return true;
            return false;
        };
        bool anySolo = false;
        int32_t numReturns = 0;
        for (auto& t : g->tracks) {
            if (t->solo()) anySolo = true;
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
                m |= grpT[si]->mute();
                fm |= grpT[si]->mute() && !(cueOn && grpT[si]->cue());
                s |= grpT[si]->solo();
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
            if (t.solo()) return true;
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
        captureRoutedInputs(g, frames, blockStart, spb, playing);
        // Only a device holding a HeldMidiKeyReader wants its key while silent: with none, a
        // silent track's chain is not walked at all (audio-tails-8 in the perf gate).
        const bool silentKeys = heldMidiKeysRead();
        const auto feedSilentMidiKeys = [&](Track& t) {
            if (!silentKeys) return;
            const auto feed = [&](Device& d) {
                const auto key = sidechainSettings(*g, d); const int32_t source = key.source;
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
            if (capTrackId >= 0) for (auto it = plan.order.rbegin(); it != plan.order.rend(); ++it)
                for (const auto& edge : plan.nodes[*it].edges)
                    if (edge.to < ntracks && rs_->mainCapture[edge.to]) rs_->mainCapture[*it] = 1;
            // A soloed receiving bus hears its sources; a soloed source can reach its
            // receiving buses without making those buses' own clips audible.
            for (auto it = plan.order.rbegin(); it != plan.order.rend(); ++it)
                for (const auto& edge : plan.nodes[*it].edges)
                    if (edge.to < ntracks && rs_->mainOwnSolo[edge.to]) rs_->mainOwnSolo[*it] = 1;
            std::copy_n(rs_->mainOwnSolo.data(), ntracks, rs_->mainSolo.data());
            for (size_t i : plan.order) for (const auto& edge : plan.nodes[i].edges)
                if (edge.to < ntracks && rs_->mainSolo[i]) rs_->mainSolo[edge.to] = 1;
        }
        for (size_t li = 0; li < ntracks; ++li) {
            Track& t = *g->tracks[li];
            LeafWork& w = rs_->leafWork[li];
            w = LeafWork{};
            if (t.type() == TrackType::Return) continue; // return buses run in pass 2
            if (t.type() == TrackType::Group) continue;  // group submixes run in pass 1.5
            w.t = &t;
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

            const bool sessionActive = t.sessionPlayer && !frozenActive && !capturing && !monitoring
                && t.sessionPlayer->playing.load(std::memory_order_relaxed) >= 0;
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
                    sessionPostRender(t, frames / spb);
                }
                t.tailQuiet() = -1; // muted: its tail is gone, not saved for the unmute
                // An External MIDI track's synth would keep sounding what the clips started:
                // let it go once, on going silent (specs/115 FR-010).
                if (t.instrument && t.instrument->kind() == ExternalMidi::kKind && !t.externalSilentFlushed) {
                    static_cast<ExternalMidi&>(*t.instrument).flushFromAudio();
                    t.externalSilentFlushed = true;
                }
                if (!frozenActive) feedSilentMidiKeys(t);
                t.setMeter(0, 0, 0, 0);
                t.stereoFold(0, 0, 0, frames, stereoA);
                continue;
            }
            t.sessionSilentReleased = false;
            t.externalSilentFlushed = false;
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
            } else if ((g->mainAudio && g->mainAudio->nodes[li].incoming) || (t.tailQuiet() >= 0 && RenderGraphExecutor::hasLiveDevices(t))) {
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
                    if (!c.bypassed() && !c.asRack()) { auto key = sidechainSettings(*g, c); add(key.source, key.part); }
                });
                r.forEachChildInstrument([&](Instrument& i) { auto key = sidechainSettings(*g, i); add(key.source, key.part);
                    if (auto* nested = i.asRack()) self(self, *nested); });
            };
            if (t.instrument && (w.path == LeafPath::Instrument || w.path == LeafPath::SessionInst)) {
                auto key = sidechainSettings(*g, *t.instrument); add(key.source, key.part);
                if (auto* r = t.instrument->asRack()) children(children, *r);
            }
            if (!w.frozenActive)
                for (auto& d : t.devices)
                    if (d && !d->bypassed()) {
                        auto key = sidechainSettings(*g, *d); add(key.source, key.part);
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
            if (!offline) RenderGraphExecutor::prepareHybridLeaves(*this, g, frames, blockStart, capTrackId, recSrc, parallelOk);
            int totalJobs = 0, completedJobs = 0;
            int64_t poolPhaseNs = 0;
            for (size_t i = 0; i < ntracks; ++i) {
                const Track& t = *g->tracks[i];
                LeafWork& w = rs_->leafWork[i];
                const bool group = t.type() == TrackType::Group, bus = group || t.type() == TrackType::Return;
                const int gi = group ? slotOf(t.id()) : -1;
                const bool muted = group ? gi < 0 || grpFeedMute[gi] : t.mute() && !(cueOn && t.cue());
                w.preRendered = bus ? !muted : w.path != LeafPath::Skip; // active for this immutable segment
                w.eligible = w.preRendered && parallelOk && !w.capturing && !w.hybridServed && !w.hybridDropTick
                    && RenderGraphExecutor::canProcessTrackParallel(t);
                if (w.eligible) ++totalJobs;
            }
            const auto parallel = RenderGraphExecutor::beginParallelSegment(*this, frames, srLaw, totalJobs, offline);
            const auto executorHost = pool_->executorHost();
            auto renderMainNode = [&](size_t li, int wid) {
                Track& t = *g->tracks[li];
                LeafWork& w = rs_->leafWork[li];
                const auto& node = plan.nodes[li];
                const bool bus = t.type() == TrackType::Group || t.type() == TrackType::Return;
                const auto start = !offline ? std::chrono::steady_clock::now() : std::chrono::steady_clock::time_point{};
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
                RenderGraphExecutor::processDeviceChain(*this, g, t, post, wid, frames, blockStart, spb, playing, ti,
                    !bus && w.frozenActive);
                if (!offline) w.workNs = std::chrono::duration_cast<std::chrono::nanoseconds>(
                    std::chrono::steady_clock::now() - start).count();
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
                        const auto start = !offline ? std::chrono::steady_clock::now() : std::chrono::steady_clock::time_point{};
                        auto job = [&](int wid, int index) { renderMainNode(rs_->mainDispatch[static_cast<size_t>(index)], wid); };
                        if (dispatchCount == 1) job(pool_->workerCount(), 0);
                        else {
                            const int helpers = parallel.helpers <= 0 ? parallel.helpers : std::min(parallel.helpers, dispatchCount - 1);
                            pool_->dispatch(dispatchCount, [&](int wid, int index) { job(wid, index); }, helpers);
                        }
                        if (!offline) poolPhaseNs += std::chrono::duration_cast<std::chrono::nanoseconds>(
                            std::chrono::steady_clock::now() - start).count();
                    }
                    for (size_t i = 0; i < readyCount; ++i) {
                        const size_t li = rs_->mainReady[i];
                        const auto& w = rs_->leafWork[li];
                        if (w.preRendered && !w.eligible && !w.hybridServed && !w.hybridDropTick) renderMainNode(li, pool_->workerCount());
                    }
                }
                // Only this serial pass writes merge destinations, route taps, Cue,
                // freeze and recording queues. Reducing in prepared order keeps
                // serial and parallel renders sample-identical.
                for (size_t ready = 0; ready < readyCount; ++ready) {
                    const size_t li = rs_->mainReady[ready];
                    rs_->mainDone[li] = 1;
                    const auto& node = plan.nodes[li];
                    for (const auto& edge : node.edges) if (edge.to < ntracks) --rs_->mainPending[edge.to];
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
                        if (node.ownDelay) { std::fill_n(scratch_.data(), stride, 0.0f); node.ownDelay->process(scratch_.data(), frames); }
                        for (const auto& edge : node.edges) if (edge.delay) {
                            std::fill_n(scratch_.data(), stride, 0.0f); edge.delay->process(scratch_.data(), frames);
                        }
                        fresh(); continue;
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
                            freezeCaptureBuf_[c * 2] = post[f * 2]; freezeCaptureBuf_[c * 2 + 1] = post[f * 2 + 1];
                        }
                        freezeCursor_ = c;
                    }
                    if (cueOn && t.cue()) simd_audio::addStereoScaled(cueSeg_, post, 1.0f, 1.0f, frames);
                    const bool cueOnly = bus ? t.mute() : w.cueOnly;
                    const bool toMix = bus ? !cueOnly : w.toMix && !cueOnly;
                    const float vol = t.volume(), pan = std::clamp(t.pan(), -1.0f, 1.0f);
                    if (group) {
                        // Grouping remains unity at centre; receiving audio tracks keep the
                        // normal channel pan law, independently of their visual group membership.
                        simd_audio::scaleStereo(mixTmp_.data(), post,
                            (pan <= 0 ? 1.0f : 1.0f - pan) * vol, (pan >= 0 ? 1.0f : 1.0f + pan) * vol, frames);
                    } else {
                        const render_detail::PanStage ps(pan, vol, panLawTo_, panLawFrom_, panLawPos_, panLawStep);
                        if (!ps.cross) simd_audio::scaleStereo(mixTmp_.data(), post, ps.to.ll, ps.to.rr, frames);
                        else for (int32_t f = 0; f < frames; ++f)
                            ps.apply(f, post[f * 2], post[f * 2 + 1], mixTmp_[f * 2], mixTmp_[f * 2 + 1]);
                    }
                    if (routeSlot >= 0 && !tapMuted && !cueOnly)
                        simd_audio::addStereoScaled(routeBusNext_[routeSlot].data(), mixTmp_.data(), 1.0f, 1.0f, frames);
                    const bool tapRec = recSrc > 0 && t.id() == recSrc && !tapMuted && !cueOnly;
                    int64_t dropped = 0;
                    if (tapRec) for (int32_t f = 0; f < frames; ++f)
                        if (!internalQueue_.push(InputFrame{mixTmp_[f * 2], mixTmp_[f * 2 + 1]})) ++dropped;
                    if (dropped) inputDroppedFrames_.fetch_add(dropped, std::memory_order_relaxed);
                    for (const auto& edge : node.edges) {
                        bool outsideCuedAncestor = false;
                        for (int parent = slotOf(t.groupId()), hops = 0; parent >= 0 && hops < kMaxGroups; ++hops) {
                            if (cueOn && grpT[parent]->mute() && grpT[parent]->cue()) {
                                const bool inside = edge.to < ntracks && (g->tracks[edge.to]->id() == grpId[parent]
                                    || isUnderGroup(*g, *g->tracks[edge.to], grpId[parent]));
                                if (!inside) { outsideCuedAncestor = true; break; }
                            }
                            parent = slotOf(grpParent[parent]);
                        }
                        const bool captureEdge = rs_->mainCapture[li] && edge.to < ntracks && rs_->mainCapture[edge.to]
                            && !tapMuted && !cueOnly;
                        const bool emit = (toMix || captureEdge) && !outsideCuedAncestor;
                        const float gain = !emit ? 0.0f : edge.sendBus < 0 ? 1.0f : t.send(edge.sendBus);
                        // Always clock a prepared delay (also at level zero) so reopening a
                        // connection cannot replay audio held from before it was disconnected.
                        simd_audio::scaleStereo(scratch_.data(), mixTmp_.data(), gain, gain, frames);
                        if (edge.delay) edge.delay->process(scratch_.data(), frames);
                        float* destination = edge.to == ntracks ? out : leafBase(edge.to, stride) + stride;
                        if (emit) simd_audio::addStereoScaled(destination, scratch_.data(), 1.0f, 1.0f, frames);
                    }
                    if (!bus) {
                        if (w.path == LeafPath::Tail && !node.incoming) {
                            auto& quiet = t.tailQuiet();
                            if (simd_audio::peakAbs(post, frames * 2) > kTailFloor) quiet = 0;
                            else quiet += frames;
                            if (quiet > 0) {
                                if (RenderGraphExecutor::canSleepTail(t, quiet, static_cast<int64_t>(kTailQuietSeconds * srLaw))
                                    || quiet >= static_cast<int64_t>(kTailMaxQuietSeconds * srLaw)) quiet = -1;
                            }
                        } else if (node.incoming || w.path == LeafPath::AudioClips || w.path == LeafPath::SessionAudio || w.path == LeafPath::Monitor)
                            t.tailQuiet() = 0;
                    }
                    if (toMix && !tapMuted) {
                        float pkL = 0, pkR = 0;
                        double sqL = 0, sqR = 0, sLR = 0;
                        for (int32_t f = 0; f < frames; ++f) {
                            const float l = mixTmp_[f * 2], r = mixTmp_[f * 2 + 1];
                            pkL = std::max(pkL, std::fabs(l)); pkR = std::max(pkR, std::fabs(r));
                            sqL += l * (double)l; sqR += r * (double)r; sLR += l * (double)r;
                        }
                        t.stereoFold(sqL, sqR, sLR, frames, stereoA);
                        t.setMeter(pkL, pkR, static_cast<float>(std::sqrt(sqL / frames)), static_cast<float>(std::sqrt(sqR / frames)));
                    } else { t.setMeter(0, 0, 0, 0); t.stereoFold(0, 0, 0, frames, stereoA); }
                    fresh();
                }
                completed += readyCount;
            }
            RenderGraphExecutor::endParallelSegment(*this, parallel, poolPhaseNs, completedJobs);
        }
        RenderGraphExecutor::finalizeRoutingSegment(*this, out, frames, recSrc, panLawStep);
    }
}

// The click goes to Main, Cue or both (specs/089), at kMetroGain × the click level. A click
// to Cue skips the master chain and fader; without a Cue buffer (offline) it writes nothing.
void Engine::renderClick(float* out, float* cue, int32_t i, int clickLen, double sr, int32_t dest, float gain) {
    if (clickRemaining_ <= 0) return;
    const float env = static_cast<float>(clickRemaining_) / static_cast<float>(clickLen);
    const float s = static_cast<float>(std::sin(clickPhase_)) * env * kMetroGain * gain;
    if (dest != 1) {
        out[i * 2] += s;
        out[i * 2 + 1] += s;
    }
    if (dest != 0 && cue) {
        cue[i * 2] += s;
        cue[i * 2 + 1] += s;
    }
    clickPhase_ += kTwoPi * clickFreq_ / sr;
    if (clickPhase_ >= kTwoPi) clickPhase_ -= kTwoPi;
    --clickRemaining_;
}

void Engine::renderMetronome(float* out, int32_t numFrames, double blockStartSamples) {
    if (!transport_.metronomeEnabled()) return;
    const double sr = transport_.sampleRate();
    const int beatsPerBar = transport_.beatsPerBar();
    const int clickLen = static_cast<int>(0.03 * sr);
    const int32_t dest = clickDest_.load(std::memory_order_relaxed);
    const float gain = clickGain_.load(std::memory_order_relaxed);

    for (int32_t i = 0; i < numFrames; ++i) {
        const double p = blockStartSamples + i;
        if (p >= 0.0) {
            const int64_t beat = static_cast<int64_t>(transport_.beatAtSamples(p) * transport_.timeSigDenom() / 4.0 + 1e-10);
            if (beat != lastBeatEmitted_) {
                lastBeatEmitted_ = beat;
                clickRemaining_ = clickLen;
                clickPhase_ = 0.0;
                clickFreq_ = (beat % beatsPerBar == 0) ? 1500.0 : 1000.0;
            }
        }
        renderClick(out, cueSeg_, i, clickLen, sr, dest, gain);
    }
}

// Count-in clicks: same voice as the metronome, accent on each bar's first beat. Sounds
// regardless of the metronome switch; the transport is stopped meanwhile.
bool Engine::renderCountIn(float* out, int32_t numFrames, double spb) {
    const double sr = transport_.sampleRate();
    const int beatsPerBar = std::max(1, transport_.beatsPerBar());
    const int clickLen = static_cast<int>(0.03 * sr);
    // countInPos_ is expressed in the signature's beat unit so 6/8 clicks six
    // eighth notes while recorded pickup positions remain quarter-note beats.
    const double inc = spb > 0.0 ? transport_.timeSigDenom() / (4.0 * spb) : 0.0;
    const int32_t dest = clickDest_.load(std::memory_order_relaxed);
    const float gain = clickGain_.load(std::memory_order_relaxed);

    for (int32_t i = 0; i < numFrames; ++i) {
        if (countInPos_ < countInTotal_) {
            const int64_t beat = static_cast<int64_t>(countInPos_ + 1e-9);
            if (beat != lastCountInBeat_) {
                lastCountInBeat_ = beat;
                clickRemaining_ = clickLen;
                clickPhase_ = 0.0;
                clickFreq_ = (beat % beatsPerBar == 0) ? 1500.0 : 1000.0;
            }
        }
        renderClick(out, cueSeg_, i, clickLen, sr, dest, gain);
        countInPos_ += inc;
    }
    uiCountIn_.store(std::max(0.0, countInTotal_ - countInPos_), std::memory_order_relaxed);
    return inc <= 0.0 || countInPos_ >= countInTotal_ - 0.5 * inc;
}

void Engine::renderTone(float* out, int32_t numFrames) {
    const double sr = transport_.sampleRate();
    const float target = toneEnabled_ ? 1.0f : 0.0f;
    if (sr <= 0.0 || (target == 0.0f && toneLevel_ == 0.0f)) {
        tonePhase_ = 0.0;
        return;
    }
    const double inc = kTwoPi * static_cast<double>(frequency_) / sr;
    const float step = static_cast<float>(1.0 / (sr * 0.01)); // ~10 ms fade in/out
    for (int32_t i = 0; i < numFrames; ++i) {
        toneLevel_ = target > toneLevel_ ? std::min(target, toneLevel_ + step) : std::max(target, toneLevel_ - step);
        const float s = static_cast<float>(std::sin(tonePhase_)) * kToneGain * toneLevel_;
        out[i * 2] += s;
        out[i * 2 + 1] += s;
        tonePhase_ += inc;
        if (tonePhase_ >= kTwoPi) tonePhase_ -= kTwoPi;
    }
}

// #436: an instrument that takes timed events (a hosted plug-in) renders once per block, each
// event stamped with its offset, in the same order the segmented render delivers them; an
// instrument that doesn't is still rendered in segments with every event at offset 0.
bool Engine::timedEventsSelfTest() {
    struct Probe final : Instrument {
        bool timed = false;
        std::vector<int32_t> renders;                // frames per render() call
        std::vector<std::array<int32_t, 4>> events; // kind (1 on, 0 off, 2 ctl, 3 live), pitch, offset, renders so far
        bool takesTimedEvents() const override { return timed; }
        void setSampleRate(double) override {}
        void noteOn(int32_t p, float) override { events.push_back({1, p, eventOffset, (int32_t)renders.size()}); }
        void noteOff(int32_t p) override { events.push_back({0, p, eventOffset, (int32_t)renders.size()}); }
        void allNotesOff() override {}
        void controller(int32_t ctl, float) override {
            events.push_back({2, ctl, eventOffset, (int32_t)renders.size()});
        }
        void render(float*, int32_t frames) override { renders.push_back(frames); }
    };
    constexpr int32_t frames = 64;
    // Off before on at a shared offset (midiEvLess order); the last note-off sits on the block's end.
    const MidiEv evs[] = {{0, true, 60, 1.0f}, {10, false, 60, 0.0f}, {10, true, 62, 1.0f}, {frames, false, 62, 0.0f}};
    const ExprEv xev[] = {{20, -1, kCtlDimBase + 1, 0.5f}};
    float dst[frames * 2] = {};
    auto run = [&](Probe& p) {
        playEvents(p, dst, frames, evs, 4, xev, 1, nullptr, 0, 0.0, 0.0, false,
            [&] { p.events.push_back({3, -1, p.eventOffset, (int32_t)p.renders.size()}); });
    };
    using E = std::array<int32_t, 4>;

    Probe timed;
    timed.timed = true;
    run(timed);
    const std::vector<E> wantTimed = {
        {1, 60, 0, 0}, {3, -1, 0, 0}, {0, 60, 10, 0}, {1, 62, 10, 0}, {2, 1, 20, 0}, {0, 62, 0, 1}};
    if (timed.renders != std::vector<int32_t>{frames} || timed.events != wantTimed || timed.eventOffset != 0)
        return false;

    Probe seg;
    run(seg);
    const std::vector<E> wantSeg = {
        {1, 60, 0, 0}, {3, -1, 0, 0}, {0, 60, 0, 1}, {1, 62, 0, 1}, {2, 1, 0, 2}, {0, 62, 0, 3}};
    return seg.renders == std::vector<int32_t>{10, 10, 44} && seg.events == wantSeg;
}

// specs/085: the articulation scheduler, block by block at exact samples, and delivery through
// playEvents. Returns 0 on success, else the number of the first check that failed.
int32_t Engine::articulationSelfTest() {
    constexpr double sr = 48000.0, spb = 24000.0; // 120 BPM
    constexpr int32_t B = 512;
    using AK = ArticulationActionKind;
    // 1 Long: latching, keyswitches 24/1 + 35/1 + CC58=81. 2 Legato: latching, CC58=76, lead 30 ms,
    // offset -150 ms. 3 Pizz: momentary, keyswitch 30/127, channel 2. Default = 1.
    const ArticulationAction actions[] = {
        {AK::Keyswitch, 0, 24, 1}, {AK::Keyswitch, 0, 35, 1}, {AK::ControlChange, 0, 58, 81},
        {AK::ControlChange, 0, 58, 76},
        {AK::Keyswitch, 2, 30, 127},
    };
    const ArticulationEntry entries[] = {
        {1, ArticulationTrigger::Latching, 0.0, 0.0, 0, 3},
        {2, ArticulationTrigger::Latching, -150.0, 30.0, 3, 1},
        {3, ArticulationTrigger::Momentary, 0.0, 0.0, 4, 1},
    };
    auto table = ArticulationTable::build(1, entries, 3, actions, 5);
    if (!table) return 1;

    auto makeClip = [&](std::vector<std::pair<double, int32_t>> notes, double len = 1.0) {
        MidiClip c;
        c.startBeat = 0.0;
        c.lengthBeats = 8.0;
        for (auto [beat, art] : notes) {
            Note n;
            n.pitch = 60;
            n.startBeat = beat;
            n.lengthBeats = len;
            n.articulation = art;
            c.notes.push_back(n);
        }
        c.articulations = buildArticulationTimeline(c, table);
        return c;
    };
    // Beat 0 Long, beat 1 Long again (no new switch), beat 2 Legato, beat 3 Pizz (momentary),
    // beat 4 a note with no articulation (the default: Long again, a change from Legato).
    std::vector<MidiClip> clips{makeClip({{0.0, 1}, {1.0, 1}, {2.0, 2}, {3.0, 3}, {4.0, 0}})};

    struct Abs {
        double at;
        ArtEvKind kind;
        int d1, d2, ch;
    };
    // Play [from, to) in blocks; the first block is a chase when `chase`.
    auto play = [&](double from, double to, double trackMs, bool chase, std::vector<Abs>& got, int* dropped = nullptr) {
        ArtEv buf[kMaxBlockArt];
        for (double s = from; s < to; s += B) {
            ArticulationBlock b{B, s, spb, sr, trackMs, chase && s == from, false, 0.0};
            b.chaseStart = chase ? from : -1.0;
            int d = 0;
            const int n = scheduleArticulations(clips, *table, b, buf, kMaxBlockArt, &d);
            if (dropped) *dropped += d;
            for (int i = 0; i < n; ++i) got.push_back({s + buf[i].off, buf[i].kind, buf[i].data1, buf[i].data2, buf[i].channel});
        }
    };
    auto count = [](const std::vector<Abs>& v, ArtEvKind k, int d1) {
        int c = 0;
        for (auto& e : v) c += e.kind == k && e.d1 == d1;
        return c;
    };
    auto at = [](const std::vector<Abs>& v, ArtEvKind k, int d1, int d2 = -1) {
        for (auto& e : v)
            if (e.kind == k && e.d1 == d1 && (d2 < 0 || e.d2 == d2)) return e.at;
        return -1.0;
    };

    // ---- a straight run from the start ----
    std::vector<Abs> run;
    play(0.0, 6 * spb, 0.0, true, run);
    // 2: Long at 0 in map order — key 24, key 35, CC58=81 — and its keys released 20 ms later.
    if (run.size() < 3 || run[0].at != 0.0 || run[0].kind != ArtEvKind::KeyOn || run[0].d1 != 24 || run[1].d1 != 35 ||
        run[2].kind != ArtEvKind::Control || run[2].d1 != 58 || run[2].d2 != 81)
        return 2;
    if (at(run, ArtEvKind::KeyOff, 24) != 960.0 || at(run, ArtEvKind::KeyOff, 35) != 960.0) return 3;
    // 4: the second Long note sends nothing (still in force): Long's keys go out twice in all — at
    // beat 0 and again at beat 4 where the default (Long) follows Legato.
    if (count(run, ArtEvKind::KeyOn, 24) != 2) return 4;
    // 5: Legato: offset -150 ms and lead 30 ms → 48000 − 7200 − 1440 = 39360.
    if (at(run, ArtEvKind::Control, 58, 76) != 39360.0) return 5;
    // 6: Pizz is momentary on channel 2: pressed with its note (beat 3), released at its end.
    double pOn = -1, pOff = -1;
    for (auto& e : run)
        if (e.d1 == 30 && e.ch == 2) (e.kind == ArtEvKind::KeyOn ? pOn : pOff) = e.at;
    if (pOn != 72000.0 || pOff != 96000.0) return 6;
    // 7: the default after Legato: Long again at beat 4.
    if (at(run, ArtEvKind::Control, 58, 81) != 0.0) return 7; // first one at 0 …
    {
        int n81 = 0;
        for (auto& e : run) n81 += e.kind == ArtEvKind::Control && e.d1 == 58 && e.d2 == 81 && e.at == 96000.0;
        if (n81 != 1) return 7; // … and one at beat 4
    }
    // 8: nothing else: 2 × Long (3 actions + 2 releases), Legato (1), Pizz (on + off).
    if (run.size() != 2 * 5 + 1 + 2) return 8;

    // ---- a track offset moves every switch with the notes ----
    std::vector<Abs> shifted;
    play(0.0, 6 * spb, -100.0, true, shifted);
    if (at(shifted, ArtEvKind::Control, 58, 76) != 39360.0 - 4800.0) return 9;
    double sOn = -1;
    for (auto& e : shifted)
        if (e.d1 == 30 && e.kind == ArtEvKind::KeyOn) sOn = e.at;
    if (sOn != 72000.0 - 4800.0) return 10;

    // ---- a seek into the Legato phrase: what is in force goes out once, at the landing ----
    std::vector<Abs> seek;
    const double land = 2.5 * spb; // 60000: past Legato's switch (39360), before Pizz
    play(land, land + 4 * B, 0.0, true, seek);
    if (seek.size() != 1 || seek[0].at != land || seek[0].kind != ArtEvKind::Control || seek[0].d2 != 76) return 11;
    // 12: without a chase, nothing is re-sent mid-phrase.
    std::vector<Abs> quiet;
    play(land, land + 4 * B, 0.0, false, quiet);
    if (!quiet.empty()) return 12;
    // 13: landing inside a held momentary note chases its switch too.
    std::vector<Abs> inPizz;
    play(3.5 * spb, 3.5 * spb + B, 0.0, true, inPizz);
    if (count(inPizz, ArtEvKind::KeyOn, 30) != 1 || at(inPizz, ArtEvKind::KeyOn, 30) != 3.5 * spb) return 13;

    // ---- a loop wrap onto a change at the loop start: no stale chase ahead of it ----
    {
        std::vector<Abs> wrap;
        ArtEv buf[kMaxBlockArt];
        ArticulationBlock b{B, 4 * spb, spb, sr, 0.0, true, true, 6 * spb}; // looping 4..6, just wrapped
        const int n = scheduleArticulations(clips, *table, b, buf, kMaxBlockArt);
        for (int i = 0; i < n; ++i) wrap.push_back({b.blockStart + buf[i].off, buf[i].kind, buf[i].data1, buf[i].data2, buf[i].channel});
        // 14: Long's change lands on the block's first sample; the chase (Legato, in force before) is skipped.
        if (count(wrap, ArtEvKind::Control, 58) != 1 || at(wrap, ArtEvKind::Control, 58, 81) != 4 * spb) return 14;
    }
    // 15: a seam lets go of a key pressed just before it.
    {
        std::vector<MidiClip> one{makeClip({{0.0, 1}})};
        ArtEv buf[kMaxBlockArt];
        ArticulationBlock b{B, 0.0, spb, sr, 0.0, false, true, 100.0}; // the key went down at 0, the seam came at 100
        const int n = scheduleArticulations(one, *table, b, buf, kMaxBlockArt);
        int offsAt0 = 0;
        for (int i = 0; i < n; ++i) offsAt0 += buf[i].kind == ArtEvKind::KeyOff && buf[i].off == 0;
        if (offsAt0 != 2) return 15;
    }
    // 16: releases sort before presses at the same sample.
    {
        std::vector<MidiClip> tight{makeClip({{0.0, 1}, {0.04, 3}}, 0.01)}; // Pizz 20 ms in = Long's release
        ArtEv buf[kMaxBlockArt];
        ArticulationBlock b{2048, 0.0, spb, sr, 0.0, false, false, 0.0};
        const int n = scheduleArticulations(tight, *table, b, buf, kMaxBlockArt);
        int firstOn = -1, lastOff = -1;
        for (int i = 0; i < n; ++i)
            if (buf[i].off == 960) {
                if (buf[i].kind == ArtEvKind::KeyOff) lastOff = i;
                else if (firstOn < 0) firstOn = i;
            }
        if (firstOn < 0 || lastOff < 0 || lastOff > firstOn) return 16;
    }
    // 17: a full buffer drops and counts, never overruns.
    {
        ArtEv small[2];
        int dropped = 0;
        ArticulationBlock b{B, 0.0, spb, sr, 0.0, false, false, 0.0};
        const int n = scheduleArticulations(clips, *table, b, small, 2, &dropped);
        if (n != 2 || dropped != 1) return 17;
    }
    // 18: an inactive clip sends nothing.
    {
        std::vector<MidiClip> off = clips;
        off[0].active = false;
        ArtEv buf[kMaxBlockArt];
        ArticulationBlock b{B, 0.0, spb, sr, 0.0, true, false, 0.0};
        if (scheduleArticulations(off, *table, b, buf, kMaxBlockArt) != 0) return 18;
    }

    // ---- delivery: ahead of the note at the same offset, on its channel, channel reset after ----
    struct Probe final : Instrument {
        std::vector<std::array<int32_t, 5>> events; // kind (1 on, 0 off, 2 cc, 3 program), d1, d2, offset, channel
        bool articulations = false;
        bool takesTimedEvents() const override { return true; }
        bool takesArticulations() const override { return articulations; }
        void setSampleRate(double) override {}
        void noteOn(int32_t p, float v) override { events.push_back({1, p, (int32_t)std::lround(v * 127.0f), eventOffset, eventChannel}); }
        void noteOff(int32_t p) override { events.push_back({0, p, 0, eventOffset, eventChannel}); }
        void allNotesOff() override {}
        void controller(int32_t c, float v) override { events.push_back({2, c, (int32_t)std::lround(v * 127.0f), eventOffset, eventChannel}); }
        void programChange(int32_t p) override { events.push_back({3, p, 0, eventOffset, eventChannel}); }
        void noteExpression(int32_t p, int32_t, float v) override {
            events.push_back({4, p, (int32_t)std::lround(v * 127.0f), eventOffset, eventChannel});
        }
        void render(float*, int32_t) override {}
    };
    Probe p;
    if (p.takesArticulations()) return 19; // the default is no: a built-in never gets keyswitches
    const MidiEv evs[] = {{100, true, 60, 0.5f}};
    const ArtEv aev[] = {{100, 0, ArtEvKind::KeyOn, 0, 24, 1}, {100, 1, ArtEvKind::Control, 5, 58, 81}, {100, 2, ArtEvKind::Program, 0, 12, 0}};
    float dst[B * 2] = {};
    playEvents(p, dst, B, evs, 1, nullptr, 0, aev, 3, 0.0, spb, true, [] {});
    using E5 = std::array<int32_t, 5>;
    const std::vector<E5> want = {{1, 24, 1, 100, 0}, {2, 58, 81, 100, 5}, {3, 12, 0, 100, 0}, {1, 60, 64, 100, 0}};
    if (p.events != want) return 20;
    if (p.eventChannel != 0) return 21;

    // 22: changing only a note's articulation makes the published timeline stale (publishRaw
    // rebuilds it), and the rebuilt one switches there.
    {
        MidiClip c = makeClip({{0.0, 1}, {1.0, 1}});
        MidiClip edited = c;
        edited.notes[1].articulation = 2;
        if (articulationNotesKey(c) == articulationNotesKey(edited)) return 22;
        if (!articulationTimelineCurrent(c, table) || articulationTimelineCurrent(edited, table)) return 22;
        auto rebuilt = buildArticulationTimeline(edited, table);
        if (rebuilt->changes.size() != 2 || rebuilt->changes[1].entryId != 2) return 22;
    }

    // ---- Session slots (T042): the slot's clip looped every 2 beats on its own clock ----
    {
        MidiClip slot = makeClip({{0.0, 1}, {1.0, 2}}); // Long at 0, Legato at 1, each pass
        constexpr double L = 2.0;
        auto playSlot = [&](bool loop, double from, double to, std::vector<Abs>& got) {
            ArtEv buf[kMaxBlockArt];
            for (double s = from; s < to; s += B) {
                ArticulationBlock b{B, s, spb, sr, 0.0, false, false, 0.0};
                const int n = scheduleSlotArticulations(slot, L, loop, *table, b, buf, kMaxBlockArt);
                for (int i = 0; i < n; ++i) // the last block runs past `to`: count only what falls before it
                    if (s + buf[i].off < to) got.push_back({s + buf[i].off, buf[i].kind, buf[i].data1, buf[i].data2, buf[i].channel});
            }
        };
        std::vector<Abs> looped;
        playSlot(true, 0.0, 3 * L * spb, looped);
        // 23: each pass switches to Long at its start and to Legato (−150 ms, lead 30 ms) after —
        // three passes, three of each, at their places (Legato: pass k at k·48000 + 24000 − 8640).
        int longs = 0, legatos = 0;
        bool placed = true;
        for (auto& e : looped) {
            if (e.kind == ArtEvKind::KeyOn && e.d1 == 24) { ++longs; placed &= std::fmod(e.at, L * spb) == 0.0; }
            if (e.kind == ArtEvKind::Control && e.d2 == 76) { ++legatos; placed &= std::fmod(e.at, L * spb) == 24000.0 - 8640.0; }
        }
        if (longs != 3 || legatos != 3 || !placed) return 23;
        // 24: a one-shot slot plays its single pass.
        std::vector<Abs> once;
        playSlot(false, 0.0, 3 * L * spb, once);
        if (count(once, ArtEvKind::KeyOn, 24) != 1 || count(once, ArtEvKind::Control, 58) != 2) return 24;
        // 25: a launch sends the switch whose lead falls before it, and an early switch reaches back
        // across the loop end. Legato on beat 0 (−150 ms, lead 30 ms) and Long on beat 1 of each pass:
        // the launch block's chase sends Legato at 0; after that, each pass's Legato goes out at the
        // end of the pass before (k·48000 − 8640) and its Long at k·48000 + 24000.
        MidiClip early = makeClip({{0.0, 2}, {1.0, 1}});
        std::vector<Abs> back;
        ArtEv buf[kMaxBlockArt];
        for (double s = 0.0; s < 2 * L * spb; s += B) {
            ArticulationBlock b{B, s, spb, sr, 0.0, s == 0.0, false, 0.0};
            const int n = scheduleSlotArticulations(early, L, true, *table, b, buf, kMaxBlockArt);
            for (int i = 0; i < n; ++i)
                if (s + buf[i].off < 2 * L * spb) back.push_back({s + buf[i].off, buf[i].kind, buf[i].data1, buf[i].data2, buf[i].channel});
        }
        std::vector<double> legatoAt, longAt;
        for (auto& e : back) {
            if (e.kind == ArtEvKind::Control && e.d2 == 76) legatoAt.push_back(e.at);
            if (e.kind == ArtEvKind::KeyOn && e.d1 == 24) longAt.push_back(e.at);
        }
        if (legatoAt != std::vector<double>{0.0, L * spb - 8640.0, 2 * L * spb - 8640.0} ||
            longAt != std::vector<double>{24000.0, L * spb + 24000.0})
            return 25;
    }

    // 26: a chase in a block shorter than 20 ms lets go exactly 20 ms later, in a subsequent block.
    {
        std::vector<Abs> got;
        const double land = 0.5 * spb; // inside the first Long phrase
        play(land, land + 3 * B, 0.0, true, got);
        if (count(got, ArtEvKind::KeyOn, 24) != 1 || count(got, ArtEvKind::KeyOff, 24) != 1 ||
            at(got, ArtEvKind::KeyOn, 24) != land || at(got, ArtEvKind::KeyOff, 24) != land + 960.0) return 26;
    }

    // 27: overlapping clips share the instrument's state. Clip A: Long at beats 0 and 2; clip B:
    // Legato at beat 1. Beat 2's Long must be sent again — B changed the articulation in between.
    {
        std::vector<MidiClip> overlap{makeClip({{0.0, 1}, {2.0, 1}}), makeClip({{1.0, 2}})};
        std::vector<Abs> got;
        ArtEv buf[kMaxBlockArt];
        for (double s = 0.0; s < 3 * spb; s += B) {
            ArticulationBlock b{B, s, spb, sr, 0.0, s == 0.0, false, 0.0};
            const int n = scheduleArticulations(overlap, *table, b, buf, kMaxBlockArt);
            for (int i = 0; i < n; ++i) got.push_back({s + buf[i].off, buf[i].kind, buf[i].data1, buf[i].data2, buf[i].channel});
        }
        int longs = 0, legatos = 0;
        for (auto& e : got) {
            longs += e.kind == ArtEvKind::Control && e.d2 == 81;
            legatos += e.kind == ArtEvKind::Control && e.d2 == 76;
        }
        if (longs != 2 || legatos != 1 || at(got, ArtEvKind::Control, 58, 81) != 0.0) return 27;
    }

    // 28: two overlapping momentary notes on the same key: the shorter one ending doesn't let go of
    // the key the longer one still holds. Pizz (key 30, channel 2) 3.0–5.0 and 3.5–3.75 beats.
    {
        MidiClip c;
        c.startBeat = 0.0;
        c.lengthBeats = 8.0;
        for (auto [start, len] : {std::pair{3.0, 2.0}, std::pair{3.5, 0.25}}) {
            Note n;
            n.pitch = 60;
            n.startBeat = start;
            n.lengthBeats = len;
            n.articulation = 3;
            c.notes.push_back(n);
        }
        c.articulations = buildArticulationTimeline(c, table);
        std::vector<MidiClip> one{c};
        std::vector<Abs> got;
        ArtEv buf[kMaxBlockArt];
        for (double s = 0.0; s < 6 * spb; s += B) {
            ArticulationBlock b{B, s, spb, sr, 0.0, false, false, 0.0};
            const int n = scheduleArticulations(one, *table, b, buf, kMaxBlockArt);
            for (int i = 0; i < n; ++i) got.push_back({s + buf[i].off, buf[i].kind, buf[i].data1, buf[i].data2, buf[i].channel});
        }
        int earlyOff = 0, finalOff = 0;
        for (auto& e : got)
            if (e.kind == ArtEvKind::KeyOff && e.d1 == 30) {
                earlyOff += e.at == 3.75 * spb;
                finalOff += e.at == 5.0 * spb;
            }
        if (earlyOff != 0 || finalOff != 1) return 28;
    }

    // 29: a short slot with a large offset: a one-beat loop (24000 samples = 500 ms) with a +1500 ms
    // momentary articulation — each pass's switch lands three passes later and must not be lost.
    {
        const ArticulationAction late[] = {{AK::Keyswitch, 0, 40, 100}};
        const ArticulationEntry lateE[] = {{1, ArticulationTrigger::Momentary, 1500.0, 0.0, 0, 1}};
        auto lateTable = ArticulationTable::build(0, lateE, 1, late, 1);
        if (!lateTable) return 29;
        MidiClip slot;
        slot.lengthBeats = 1.0;
        Note n;
        n.pitch = 60;
        n.startBeat = 0.0;
        n.lengthBeats = 0.25;
        n.articulation = 1;
        slot.notes.push_back(n);
        slot.articulations = buildArticulationTimeline(slot, lateTable);
        std::vector<double> ons;
        ArtEv buf[kMaxBlockArt];
        for (double s = 0.0; s < 6 * spb; s += B) {
            ArticulationBlock b{B, s, spb, sr, 0.0, false, false, 0.0};
            const int cnt = scheduleSlotArticulations(slot, 1.0, true, *lateTable, b, buf, kMaxBlockArt);
            for (int i = 0; i < cnt; ++i)
                if (buf[i].kind == ArtEvKind::KeyOn && s + buf[i].off < 6 * spb) ons.push_back(s + buf[i].off);
        }
        // Passes 0, 1, 2 land at 72000, 96000, 120000; pass 3 would land at 144000, past the window.
        if (ons != std::vector<double>{72000.0, 96000.0, 120000.0}) return 29;

        // 30: a 31.25 ms loop requires looking 48 passes back for this same offset. Its release
        // must also survive. Read just the block containing the first on, then the first off.
        slot.lengthBeats = 0.0625;
        slot.notes[0].lengthBeats = 0.03125;
        slot.articulations = buildArticulationTimeline(slot, lateTable);
        for (bool release : {false, true}) {
            const double due = 72000.0 + (release ? 750.0 : 0.0);
            ArticulationBlock b{B, due - 100, spb, sr, 0.0, false, false, 0.0};
            const int cnt = scheduleSlotArticulations(slot, 0.0625, true, *lateTable, b, buf, kMaxBlockArt);
            if (cnt != 1 || buf[0].off != 100 || buf[0].kind != (release ? ArtEvKind::KeyOff : ArtEvKind::KeyOn)) return 30;
        }
    }

    // 31: different momentary articulations in separate clips can hold the same explicit key.
    {
        ArticulationAction keys[] = {{AK::Keyswitch, 2, 30, 100}, {AK::Keyswitch, 2, 30, 100}};
        const ArticulationEntry entries[] = {{1, ArticulationTrigger::Momentary, 0, 0, 0, 1},
            {2, ArticulationTrigger::Momentary, 0, 0, 1, 1}};
        for (bool defaultChannel : {false, true}) {
            keys[0].channel = defaultChannel ? 0 : 2;
            keys[1].channel = defaultChannel ? 1 : 2;
            auto shared = ArticulationTable::build(0, entries, 2, keys, 2);
            auto a = makeClip({{0.0, 1}}, 2.0), b = makeClip({{0.5, 2}}, 0.5);
            a.articulations = buildArticulationTimeline(a, shared);
            b.articulations = buildArticulationTimeline(b, shared);
            ArtEv buf[kMaxBlockArt];
            ArticulationBlock block{B, spb - 100, spb, sr};
            if (scheduleArticulations({a, b}, *shared, block, buf, kMaxBlockArt) != 0) return 31;
            block.blockStart = 2 * spb - 100;
            const int cnt = scheduleArticulations({a, b}, *shared, block, buf, kMaxBlockArt);
            if (cnt != 1 || buf[0].off != 100 || buf[0].kind != ArtEvKind::KeyOff || buf[0].channel != keys[0].channel) return 31;
        }
    }

    // Exercise Session rendering itself, capturing the events delivered to a timed instrument.
    auto slotEngine = std::make_unique<Engine>();
    slotEngine->transport_.setSampleRate(sr);
    Track track(1, TrackType::Instrument);
    auto probe = std::make_shared<Probe>();
    track.instrument = probe;
    track.sessionSlots.write().resize(1);
    track.sessionPlayer->playing.store(0);
    auto& slot = track.sessionSlots.write()[0];
    slot.hasClip = true;
    slot.lengthBeats = 1.0;
    Note note;
    note.startBeat = 0.5;
    note.lengthBeats = 0.25;
    note.articulation = 1;
    auto expr = std::make_shared<NoteExpr>();
    expr->dim[ExprPressure] = {{0.0f, 0.25f}, {0.25f, 0.75f}};
    note.expr = expr;
    slot.midi.notes = {note};
    // 32: both positive and negative track + articulation offsets move opening expression with
    // its note. It starts at 0.25 pressure at the note-on, never partway through the curve.
    for (double offset : {-100.0, 100.0}) {
        const ArticulationEntry entry{1, ArticulationTrigger::Latching, offset, 0, 0, 0};
        track.articulationTable = ArticulationTable::build(0, &entry, 1, nullptr, 0);
        track.setMidiOffsetMs(offset);
        track.sessionPlayer->localBeats = offset < 0 ? 0.09375 : 0.890625;
        probe->events.clear();
        slotEngine->renderSessionSlotRaw(track, dst, B, spb);
        const int32_t at = offset < 0 ? 150 : 225;
        const E5 on{1, 60, 102, at, 0}, pressure{4, 60, 32, at, 0};
        if (std::find(probe->events.begin(), probe->events.end(), on) == probe->events.end() ||
            std::find(probe->events.begin(), probe->events.end(), pressure) == probe->events.end()) return 32;
    }
    // 33: a note release more than one pass after its start must still reach the instrument.
    track.articulationTable.reset();
    track.setMidiOffsetMs(0);
    slot.midi.notes[0].expr.reset();
    slot.midi.notes[0].startBeat = 0;
    slot.midi.notes[0].lengthBeats = 3;
    track.sessionPlayer->localBeats = 3.0 - 0.015625;
    probe->events.clear();
    slotEngine->renderSessionSlotRaw(track, dst, B, spb);
    if (std::find(probe->events.begin(), probe->events.end(), E5{0, 60, 0, 375, 0}) == probe->events.end()) return 33;

    // 34: even one-frame render segments preserve the full chased-key hold.
    {
        ArtEv buf[kMaxBlockArt];
        const double land = 0.5 * spb;
        ArticulationBlock b{1, land, spb, sr, 0.0, true};
        b.chaseStart = land;
        if (scheduleArticulations(clips, *table, b, buf, kMaxBlockArt) != 3) return 34;
        b.chase = false;
        b.blockStart = land + 960;
        const int cnt = scheduleArticulations(clips, *table, b, buf, kMaxBlockArt);
        if (cnt != 2 || buf[0].kind != ArtEvKind::KeyOff || buf[0].off != 0 || buf[1].kind != ArtEvKind::KeyOff) return 34;
    }
    // 35: launch and legato launch restore a pre-launch switch through the real Session renderer,
    // and its release reaches the next block rather than being shortened to this block.
    {
        const ArticulationAction key{AK::Keyswitch, 0, 24, 100};
        const ArticulationEntry entry{1, ArticulationTrigger::Latching, 0, 30, 0, 1};
        track.articulationTable = ArticulationTable::build(0, &entry, 1, &key, 1);
        slot.midi.notes[0].lengthBeats = 1;
        slot.midi.articulations = buildArticulationTimeline(slot.midi, track.articulationTable);
        probe->articulations = true;
        for (bool legato : {false, true}) {
            track.sessionPlayer->localBeats = legato ? 0.5 : 0.0;
            track.sessionPlayer->requestLaunch(0, 0, legato);
            if (!track.sessionPlayer->maybeApply(0, B / spb, 0)) return 35;
            probe->events.clear();
            slotEngine->renderSessionSlotRaw(track, dst, B, spb);
            if (std::find(probe->events.begin(), probe->events.end(), E5{1, 24, 100, 0, 0}) == probe->events.end()) return 35;
            track.sessionPlayer->publish(B / spb);
            probe->events.clear();
            slotEngine->renderSessionSlotRaw(track, dst, B, spb);
            if (std::find(probe->events.begin(), probe->events.end(), E5{0, 24, 0, 448, 0}) == probe->events.end()) return 35;
        }
    }
    // 36: Session releases count rendered frames, even when tempo changes between the press and
    // release at a nonzero legato position. Check both faster and slower tempo, natural switches,
    // and clearing the map while the key is held. Every release still lands at frame 960.
    {
        const ArticulationAction keys[] = {{AK::Keyswitch, 0, 24, 100}, {AK::Keyswitch, 0, 25, 100}};
        const ArticulationEntry entries[] = {{1, ArticulationTrigger::Latching, 0, 0, 0, 1},
            {2, ArticulationTrigger::Latching, 0, 0, 1, 1}};
        const auto mapped = ArticulationTable::build(0, entries, 2, keys, 2);
        slot.midi.notes = makeClip({{0.0, 1}, {0.5, 2}}, 0.25).notes;
        slot.midi.articulations = buildArticulationTimeline(slot.midi, mapped);
        for (bool chase : {false, true})
            for (double nextSpb : {spb / 2, spb * 2})
                for (bool clearMap : {false, true}) {
                    track.articulationTable = mapped;
                    track.sessionPlayer->localBeats = chase ? 8.125 : 8.0;
                    track.sessionPlayer->requestLaunch(0, 0, true);
                    if (!track.sessionPlayer->maybeApply(0, B / spb, 0)) return 36;
                    if (!chase) track.sessionPlayer->playedBeats.store(1.0); // normal beat-8 switch, not a chase
                    probe->events.clear();
                    slotEngine->renderSessionSlotRaw(track, dst, B, spb);
                    if (std::count(probe->events.begin(), probe->events.end(), E5{1, 24, 100, 0, 0}) != 1 ||
                        track.sessionPlayer->articulationReleases.count != 1) return 36;
                    track.sessionPlayer->publish(B / spb);
                    if (clearMap) track.articulationTable.reset();
                    probe->events.clear();
                    slotEngine->renderSessionSlotRaw(track, dst, B, nextSpb);
                    if (std::count(probe->events.begin(), probe->events.end(), E5{0, 24, 0, 448, 0}) != 1 ||
                        track.sessionPlayer->articulationReleases.count != 0) return 36;
                }
    }
    // 37: a bounded pending queue never presses a key whose release can't be retained. Due offs
    // have priority, and an output buffer too small for them carries the rest to the next block.
    {
        std::vector<ArticulationAction> keys;
        for (int i = 0; i <= kMaxBlockArt; ++i) keys.push_back({AK::Keyswitch, 1 + i / 128, i % 128, 100});
        const ArticulationEntry entry{1, ArticulationTrigger::Latching, 0, 0, 0, static_cast<int32_t>(keys.size())};
        auto many = ArticulationTable::build(0, &entry, 1, keys.data(), static_cast<int32_t>(keys.size()));
        MidiClip clip = makeClip({{0.0, 1}});
        clip.articulations = buildArticulationTimeline(clip, many);
        ArticulationReleaseState pending;
        ArticulationBlock b{1, 0, spb, sr};
        b.releases = &pending;
        ArtEv buf[kMaxBlockArt];
        int dropped = 0;
        if (scheduleSlotArticulations(clip, 8, true, *many, b, buf, kMaxBlockArt, &dropped) != kMaxBlockArt ||
            dropped != 1 || pending.count != kMaxBlockArt) return 37;
        if (scheduleArticulationReleases(pending, 960, buf, kMaxBlockArt) != kMaxBlockArt || pending.count != 0) return 37;
        for (int i = 0; i < kMaxBlockArt; ++i)
            if (buf[i].kind != ArtEvKind::KeyOff || buf[i].off != 959 || buf[i].channel != keys[i].channel ||
                buf[i].data1 != keys[i].data1) return 37;
        pending.pending[0] = {0, 2, 30};
        pending.pending[1] = {0, 3, 31};
        pending.count = 2;
        if (scheduleArticulationReleases(pending, 1, buf, 1) != 1 || pending.count != 1 || buf[0].data1 != 30) return 37;
        if (scheduleArticulationReleases(pending, 1, buf, 1) != 1 || pending.count != 0 || buf[0].data1 != 31) return 37;
        track.sessionPlayer->articulationReleases.count = 1;
        track.sessionPlayer->requestLaunch(0, 0, true);
        if (!track.sessionPlayer->maybeApply(0, 1, 0) || track.sessionPlayer->articulationReleases.count != 0) return 37;
        track.sessionPlayer->articulationReleases.count = 1;
        track.sessionPlayer->requestStopNow();
        if (!track.sessionPlayer->maybeApply(0, 1, 0) || track.sessionPlayer->articulationReleases.count != 0) return 37;
    }
    // 38: mute/solo gating flushes an old latching hold. Its obsolete release must never resume
    // after unmuting and cut a new momentary hold of the same key.
    for (bool soloGate : {false, true}) {
        auto engine = std::make_unique<Engine>();
        const int id = engine->addInstrumentTrack(), other = engine->addAudioTrack();
        auto target = engine->cloneTrack(*engine->findTrackAuthoring(id));
        auto capture = std::make_shared<Probe>();
        capture->articulations = true;
        target->instrument = capture;
        const ArticulationAction key{AK::Keyswitch, 0, 24, 100};
        const ArticulationEntry entries[] = {{1, ArticulationTrigger::Latching, 0, 0, 0, 1},
            {2, ArticulationTrigger::Momentary, 0, 0, 0, 1}};
        target->articulationTable = ArticulationTable::build(0, entries, 2, &key, 1);
        auto& slots = target->sessionSlots.write();
        slots.resize(1);
        auto& clip = slots[0];
        clip.hasClip = true;
        clip.lengthBeats = 4;
        clip.midi.notes = makeClip({{0.0, 1}, {0.046875, 2}}, 1.0).notes; // momentary starts at frame 1125
        engine->republishWithTrack(id, target);
        engine->setLaunchQuant(0);
        engine->transportPlay();
        engine->launchSlot(id, 0);
        engine->renderOffline(dst, B, sr); // first 512 frames: latching key has 448 frames left
        if (target->sessionPlayer->articulationReleases.count != 1) return 38;
        if (soloGate) engine->setTrackSolo(other, true); else engine->setTrackMute(id, true);
        engine->renderOffline(dst, 256, sr); // the mute flushes voices; the slot still advances
        if (soloGate) engine->setTrackSolo(other, false); else engine->setTrackMute(id, false);
        capture->events.clear();
        engine->renderOffline(dst, B, sr); // momentary key at offset 357, obsolete off would be 448
        if (target->sessionPlayer->articulationReleases.count != 0 ||
            std::count(capture->events.begin(), capture->events.end(), E5{1, 24, 100, 357, 0}) != 1 ||
            std::any_of(capture->events.begin(), capture->events.end(), [](const E5& e) { return e[0] == 0 && e[1] == 24; })) return 38;
    }
    // 39: a rack hands a keyswitch to its plug-in chains even behind a chain MIDI effect, on its
    // channel and ahead of the note; a built-in chain gets none.
    {
        auto rack = std::make_shared<RackInstrument>();
        rack->setSampleRate(sr);
        auto plug = std::make_shared<Probe>();
        plug->articulations = true;
        auto builtin = std::make_shared<Probe>();
        const int32_t pc = rack->addChainInstrument(plug);
        rack->addChainInstrument(builtin);
        if (rack->addChainMidiDevice(pc, 4) < 0) return 39; // Velocity: a pass-through MIDI effect
        if (!rack->takesBlockMidi() || !rack->takesArticulations()) return 39;
        const MidiEv on[] = {{100, true, 60, 0.5f}};
        const ArtEv ks[] = {{100, 0, ArtEvKind::KeyOn, 2, 24, 100}};
        playEvents(*rack, dst, B, on, 1, nullptr, 0, ks, 1, 0.0, spb, true, [] {});
        const auto plugOn = [&](int32_t pitch) {
            return std::find_if(plug->events.begin(), plug->events.end(),
                [&](const E5& e) { return e[0] == 1 && e[1] == pitch; }) - plug->events.begin();
        };
        const auto ksAt = plugOn(24), noteAt = plugOn(60);
        if (ksAt >= (std::ptrdiff_t)plug->events.size() || plug->events[ksAt][4] != 2) return 39;
        if (noteAt >= (std::ptrdiff_t)plug->events.size() || noteAt < ksAt) return 39;
        if (std::any_of(builtin->events.begin(), builtin->events.end(), [](const E5& e) { return e[1] == 24; })) return 39;
        if (plug->eventChannel != 0) return 39;
        // The keyswitch's release reaches the plug-in too, and the note it selected plays on.
        const ArtEv ksOff[] = {{10, 0, ArtEvKind::KeyOff, 2, 24, 0}};
        plug->events.clear();
        playEvents(*rack, dst, B, nullptr, 0, nullptr, 0, ksOff, 1, 0.0, spb, true, [] {});
        if (plug->events != std::vector<E5>{{0, 24, 0, 0, 2}}) return 39;
    }
    return 0;
}

} // namespace nota
