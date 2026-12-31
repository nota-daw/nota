// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// EngineRuntime — realtime render core: poll, block render, offline bounce, command/live-MIDI drain, per-track raw renderers, mixer processBlock, metronome & test tone. RT-hot; do not add allocations.

#include "core/EngineRuntime.h"
#include <nota/dsp/MidiTypes.h>
#include "model/Track.h"
#include "model/MidiClip.h"
#include "model/EngineTypes.h"
#include "model/ArticulationTable.h"
#include "render/RenderHelpers.h"
#include "render/RenderAutomationClock.h"
#include "render/RenderParameterAutomation.h"
#include "model/ArticulationSchedule.h"
#include "render/RenderGraphExecutor.h"
#include "render/RenderRoutingPlan.h"
#include "core/TempoMap.h"
#include "model/TimelineIndex.h"
#include "core/EnginePrelude.h"
#include "nota/devices/ExternalMidi.h"
#include "nota/devices/racks/DrumRack.h"
#include "model/ParamResolve.h"
#include "session/SessionPlayer.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <bit>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <limits>
#include <optional>
#include <vector>

namespace nota::detail {

namespace {
// A receiver that never took a MIDI route has no source books and plays only its own pre-pass
// stream. The same fan-in calls the general merge makes for that one stream, in the same order,
// without its per-source setup (perf gate). False: the general merge has work to do.
bool gatherOwnMidi(Track& t, const MidiEv* notes, int noteCount, const ExprEv* exprs, int exprCount, MidiEv* evs,
    int& n, ExprEv* xev, int& xn) {
    auto& live = *t.liveHeld;
    auto& merge = live.fanIn;
    if (merge.sources() || t.midiSourceCount() > 0 || merge.pendingOutput() || merge.pendingExpression() ||
        live.routedInstUid != t.instrument->uid() || live.receiverLocalEpoch != live.blockOutputEpoch)
        return false;
    merge.setMerged(false);
    if (noteCount == 0 && exprCount == 0) { // most blocks play nothing new (perf gate)
        if (t.instrument->bypassed()) merge.clear();
        return true;
    }
    int32_t at = 0;
    float duration = 0;
    dsp::NoteRoute route{};
    auto note = [&](int p, bool on, float value) {
        if (n >= 1024) return false;
        evs[n++] = {at, on, p, value, on ? duration : 0, route};
        return true;
    };
    auto expression = [&](int pitch, int dim, float value) {
        if (xn >= kMaxBlockExpr) return false;
        xev[xn++] = {at, pitch, dim, value, route};
        return true;
    };
    auto control = [&](int c, float value) { return expression(-1, kCtlDimBase + c, value); };
    // Notes go first at a tie, as in the general merge.
    for (int k = 0, x = 0; k < noteCount || x < exprCount;) {
        if (x < exprCount && (k >= noteCount || exprs[x].off < notes[k].off)) {
            const auto& e = exprs[x++];
            route = e.route;
            at = e.off;
            if (e.outputChannel) {
                merge.channelControl(merge.local, e.dim - kCtlDimBase, e.outputChannel, e.value, [&] {
                    if (xn >= kMaxBlockExpr) return false;
                    xev[xn++] = e;
                    return true;
                });
            } else if (e.dim >= kCtlDimBase)
                merge.control(merge.local, e.dim - kCtlDimBase, e.value, control);
            else
                merge.express(merge.local, e.pitch, e.dim, e.value, expression);
        } else {
            const auto& e = notes[k++];
            at = e.off;
            duration = e.dur;
            route = e.route;
            merge.note(merge.local, e.pitch, e.on, e.vel, note);
            merge.flushExpression(e.pitch, expression);
        }
    }
    if (t.instrument->bypassed()) merge.clear();
    return true;
}
} // namespace

// Append a track's own note events (clips while playing + live input when armed/auditioned).
int EngineRuntime::gatherInstrumentNotes(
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
        // Controllers the track's automation lanes drive: their clip data is not played (FR-017).
        const CtlSet ctlSkip = automatedCtls(t.automation);

        auto gatherMode = [&]<bool Shifted, bool Mapped, bool Looping>() {
            auto appendNote = [&]<bool LoopOccurrence = false, bool SeamOnly = false>(const MidiClip& clip,
                                  double clipStart, double clipEnd, bool clipActive, bool hasVel, const Note& note,
                                  double sourceBegin, double sourceEnd, double timelineOrigin) {
                double shiftS = 0.0;
                if constexpr (Shifted)
                    shiftS = artTable ? trackShiftS + articulationOffsetMs(artTable, note.articulation) * msToS
                                      : trackShiftS;
                if (note.muted || note.startBeat >= sourceEnd || note.startBeat + note.lengthBeats <= sourceBegin)
                    return;
                auto at = [&](double clipBeat) {
                    if constexpr (Mapped) return renderSampleAtBeat(timelineOrigin + clipBeat, blockStart, spb);
                    else
                        return clipStart + (clipBeat - sourceBegin) * spb;
                };
                const double nominalOn = at(std::max(sourceBegin, note.startBeat));
                double nominalOff = at(note.startBeat + note.lengthBeats);
                if (nominalOff > clipEnd) nominalOff = clipEnd;
                const double onS = Shifted ? nominalOn + shiftS : nominalOn;
                const double offS = Shifted ? nominalOff + shiftS : nominalOff;
                if constexpr (SeamOnly) {
                    if (onS < seamEnd && offS >= seamEnd && n < 1024)
                        evs[n++] = {0, false, note.pitch, 0.0f, 0.0f, note.route()};
                    return;
                }
                float vel = note.velocity;
                if (hasVel) vel *= std::clamp(clip.velocityEnvelope.valueAt(note.startBeat), 0.0f, 1.0f);
                if (clipActive && onS >= blockStart && onS < blockStart + frames && n < 1024)
                    evs[n++] = {static_cast<int32_t>(onS - blockStart), true, note.pitch, vel,
                        static_cast<float>((offS - onS) / spb), note.route()};
                if constexpr (!LoopOccurrence)
                    if (seamOffs_ && onS < seamEnd && offS >= seamEnd && n < 1024)
                        evs[n++] = {0, false, note.pitch, 0.0f, 0.0f, note.route()};
                if (chaseNotes_ && clipActive && onS < blockStart && offS > blockStart && n < 1024)
                    evs[n++] = {0, true, note.pitch, vel, 0.0f, note.route()};
                if (offS >= blockStart && offS < blockStart + frames && n < 1024)
                    evs[n++] = {static_cast<int32_t>(offS - blockStart), false, note.pitch, 0.0f, 0.0f, note.route()};
                if (xev && note.expr && clipActive)
                    noteExprEvents(note, at(note.startBeat) + shiftS - blockStart, offS - blockStart, frames, spb, xev,
                        *xn, kMaxBlockExpr, tmap, tsr, tplay, timelineOrigin + note.startBeat, shiftS);
            };

            [[maybe_unused]] auto appendLoop = [&]<bool SeamOnly = false>(
                                                   const MidiClip& clip, double qStart, double qEnd) {
                double cursor = std::max(0.0, qStart - clip.startBeat);
                const double limit = qEnd - clip.startBeat;
                const bool hasVel = !clip.velocityEnvelope.points.empty();
                // Bound the work even if a source interval is shorter than a sample.
                for (int i = 0; i < 1024 && cursor < limit && n < 1024; ++i) {
                    const auto span = clip.loopRegion->occurrence(clip.lengthBeats, cursor);
                    if (!span) break;
                    const double start = clip.startBeat + span->instanceBegin;
                    const double end = clip.startBeat + span->instanceEnd;
                    const double sourceEnd = span->sourceBegin + (span->instanceEnd - span->instanceBegin);
                    const double startSample = renderSampleAtBeat(start, blockStart, spb);
                    const double endSample = renderSampleAtBeat(end, blockStart, spb);
                    for (const Note& note : clip.notes)
                        appendNote.template operator()<true, SeamOnly>(clip, startSample, endSample, clip.active,
                            hasVel, note, span->sourceBegin, sourceEnd, start - span->sourceBegin);
                    cursor = span->instanceEnd;
                }
            };
            double minArtMs = idx ? idx->minArtOffsetMs() : 0.0;
            double maxArtMs = idx ? idx->maxArtOffsetMs() : 0.0;
            if constexpr (Looping && Shifted) {
                if (seamOffs_ && !idx && artTable) {
                    for (const auto& entry : artTable->entries()) {
                        minArtMs = std::min(minArtMs, entry.offsetMs);
                        maxArtMs = std::max(maxArtMs, entry.offsetMs);
                    }
                }
            }
            const double minShiftMs = t.midiOffsetMs() + minArtMs;
            const double maxShiftMs = t.midiOffsetMs() + maxArtMs;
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

            if (idx && !seamOffs_) {

                if (xev) {
                    idx->forEachMidiClipInWindow(rawStart - 0.05, rawEnd + 0.05, -1.0, [&](int32_t ci) {
                        const MidiClip& clip = t.midiClips[static_cast<size_t>(ci)];
                        if (clip.active && !clip.controllers.empty())
                            clipCtlEndResets(clip, renderSampleAtBeat(clip.startBeat, blockStart, spb),
                                renderSampleAtBeat(clip.startBeat + clip.lengthBeats, blockStart, spb), blockStart,
                                frames, xev, *xn, kMaxBlockExpr, &ctlSkip);
                    });
                }
                idx->forEachMidiClipInWindow(qStart, qEnd, -1.0, [&](int32_t ci) {
                    const MidiClip& clip = t.midiClips[static_cast<size_t>(ci)];
                    if constexpr (Looping) {
                        if (clip.loopRegion) {
                            appendLoop(clip, qStart, qEnd);
                            return;
                        }
                    }
                    const bool clipActive = clip.active;
                    const double clipStart = renderSampleAtBeat(clip.startBeat, blockStart, spb);
                    const double clipEnd = renderSampleAtBeat(clip.startBeat + clip.lengthBeats, blockStart, spb);
                    const bool hasVel = !clip.velocityEnvelope.points.empty();
                    const Note* notes = clip.notes.data();
                    idx->forEachNoteInClip(
                        ci, qStart - clip.startBeat, qEnd - clip.startBeat, -1.0, [&](int32_t noteIdx) {
                            appendNote(clip, clipStart, clipEnd, clipActive, hasVel,
                                notes[static_cast<size_t>(noteIdx)], 0.0, clip.lengthBeats, clip.startBeat);
                        });
                    if (xev && clipActive && !clip.controllers.empty())
                        clipCtlEvents(clip, clipStart, clipEnd, blockStart, frames, spb, chaseNotes_, xev, *xn,
                            kMaxBlockExpr, tmap, tsr, tplay, &ctlSkip);
                });
            } else {
                for (const MidiClip& clip : t.midiClips.read()) {
                    if constexpr (Looping) {
                        if (clip.loopRegion) {
                            if (seamOffs_ && clip.active) {
                                // The old repeat can be far from the new playhead. Only
                                // release crossing notes here, then chase the new window.
                                const double seamBeat = transport_.beatAtSamples(seamEndSamples_);
                                appendLoop.template operator()<true>(clip, seamBeat - padBefore, seamBeat + padAfter);
                            }
                            appendLoop(clip, qStart, qEnd);
                            continue;
                        }
                    }
                    const bool clipActive = clip.active;
                    const double clipStart = renderSampleAtBeat(clip.startBeat, blockStart, spb);
                    const double clipEnd = renderSampleAtBeat(clip.startBeat + clip.lengthBeats, blockStart, spb);
                    if (xev && clipActive && !clip.controllers.empty())
                        clipCtlEndResets(
                            clip, clipStart, clipEnd, blockStart, frames, xev, *xn, kMaxBlockExpr, &ctlSkip);
                    const bool hasVel = !clip.velocityEnvelope.points.empty();
                    for (const Note& note : clip.notes)
                        appendNote(
                            clip, clipStart, clipEnd, clipActive, hasVel, note, 0.0, clip.lengthBeats, clip.startBeat);
                    if (xev && clipActive && !clip.controllers.empty())
                        clipCtlEvents(clip, clipStart, clipEnd, blockStart, frames, spb, chaseNotes_, xev, *xn,
                            kMaxBlockExpr, tmap, tsr, tplay, &ctlSkip);
                }
            }
        };
        auto dispatch = [&]<bool Looping>() {
            if (mapped) {
                if (unshifted) gatherMode.template operator()<false, true, Looping>();
                else
                    gatherMode.template operator()<true, true, Looping>();
            } else if (unshifted) {
                gatherMode.template operator()<false, false, Looping>();
            } else {
                gatherMode.template operator()<true, false, Looping>();
            }
        };
        // Published tracks carry the flag in their timeline index. Keep the ordinary
        // note scanner specialized so loop windows do not affect its inner loops.
        const bool looping = idx ? idx->hasMidiLoops()
                                 : std::any_of(t.midiClips.begin(), t.midiClips.end(),
                                       [](const MidiClip& clip) { return clip.loopRegion.has_value(); });
        if (looping) dispatch.template operator()<true>();
        else
            dispatch.template operator()<false>();
    }
    // Notes a loop record replace removed from this track's take: release them (once), unless
    // the player is holding that key live.
    for (int k = 0; k < 16; ++k) {
        if (releaseTrack_[k] != t.id()) continue;
        for (int p = 0; p < 128 && n < 1024; ++p)
            if ((releasePitches_[k][p >> 5] >> (p & 31)) & 1u && !liveDown_[p]) evs[n++] = {0, false, p, 0.0f, 0.0f};
        for (auto& w : releasePitches_[k]) w = 0;
        releaseTrack_[k] = -1;
    }
    // Live notes reach a track when it's armed, or when it's the audition target
    // (so clicking a rack/drum pad plays it without arming/recording).
    // A track-addressed event (Nota Remote) plays only its own track.
    const bool takesUntargeted = t.armed() || t.id() == auditionTrackId_.load(std::memory_order_relaxed);
    return liveNotesFor(t, takesUntargeted, true, takesUntargeted, evs, n);
}

int EngineRuntime::liveNotesFor(const Track& t, bool untargeted, bool targeted, bool stillTakes, MidiEv* evs, int n) {
    Track::LiveHeld* held = t.liveHeld.get();
    // The inputs reopened and an index now names another device: a held owner's index may be a
    // different keyboard now, so its key and pedals end rather than pass as the new one's. The
    // no-device owner (-1: the computer keyboard, the UI) keeps its notes.
    if (const uint32_t layout = midiSourceLayoutGen_.load(std::memory_order_acquire);
        held && held->sourceLayoutGen != layout) {
        held->sourceLayoutGen = layout;
        for (int p = 0; p < 128 && n < 1024; ++p) {
            if (!((held->bits[p >> 6] >> (p & 63)) & 1u)) continue;
            int k = 0;
            for (int o = 0; o < held->ownerN[p]; ++o)
                if (held->ownerSrc[p][o] < 0) {
                    held->ownerSrc[p][k] = held->ownerSrc[p][o];
                    held->ownerCh[p][k++] = held->ownerCh[p][o];
                }
            if (k == 0 && held->ownerN[p] > 0) {
                held->bits[p >> 6] &= ~(1ull << (p & 63));
                evs[n++] = {0, false, p, 0.0f};
            }
            held->ownerN[p] = static_cast<uint8_t>(k);
        }
        for (int pedal = 0; pedal < 3; ++pedal) {
            auto& owners = held->pedalOwners[static_cast<size_t>(pedal)];
            bool pedalGone = false;
            for (size_t i = 1; i < owners.size(); ++i) {
                pedalGone = pedalGone || owners[i] != 0;
                owners[i] = 0;
            }
            if (pedalGone && !held->pedalHeld(pedal))
                held->pedalRelease = static_cast<uint8_t>(held->pedalRelease | (1u << pedal));
        }
    }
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
        for (int pedal = 0; pedal < 3; ++pedal) {
            auto& owners = held->pedalOwners[static_cast<size_t>(pedal)];
            bool pedalGone = false;
            for (size_t i = 0; i < owners.size(); ++i)
                for (int c = 0; c < 16; ++c)
                    if (((owners[i] >> c) & 1u) && !f.accepts(static_cast<int>(i) - 1, c)) {
                        owners[i] = static_cast<uint16_t>(owners[i] & ~(1u << c));
                        pedalGone = true;
                    }
            // sent with the block's live controllers
            if (pedalGone && !held->pedalHeld(pedal))
                held->pedalRelease = static_cast<uint8_t>(held->pedalRelease | (1u << pedal));
        }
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
        if (le.trackId >= 0 ? !targeted || le.trackId != t.id() : !untargeted || (!passesMidiInput(t, le) && owner < 0))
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
    // Disarmed with keys or pedals down (#366): release what it was given, unless it takes
    // live input again (re-armed, or the audition target).
    if (held && held->release) {
        held->release = false;
        if (!stillTakes) {
            for (int h = 0; h < 2; ++h) {
                uint64_t bits = held->bits[h];
                held->bits[h] = 0;
                for (uint64_t b = bits; b; b &= b - 1) held->ownerN[h * 64 + std::countr_zero(b)] = 0;
                while (bits && n < 1024) {
                    evs[n++] = {0, false, h * 64 + std::countr_zero(bits), 0.0f, 0.0f};
                    bits &= bits - 1;
                }
            }
            // The pedals those inputs hold go up too: their own release won't reach this track (#1405).
            for (int pedal = 0; pedal < 3; ++pedal)
                if (held->pedalHeld(pedal))
                    held->pedalRelease = static_cast<uint8_t>(held->pedalRelease | (1u << pedal));
            held->pedalOwners = {};
        }
    }
    return n;
}

bool EngineRuntime::takesLiveEvent(const Track& t, const MidiEvent& e) const {
    if (t.off) return false; // specs/153: neither the keyboard nor an event addressed to it
    if (e.trackId >= 0) return e.trackId == t.id();
    return (t.armed() && passesMidiInput(t, e)) || t.id() == auditionTrackId_.load(std::memory_order_relaxed);
}

// A silent External MIDI track skipped this block (muted, solo-gated, keying nothing): its synth
// hears nothing, but the pedals pressed or let go meanwhile still decide what an unmute presses
// again. With a graph the pedals go through the merge's controller ownership as when audible, so
// a pedal another MIDI source still holds stays down. Notes are not booked as voices in the merge
// (the synth never hears them), but a key held from before the mute and let go meanwhile leaves
// it. The instrument is silenced, so only its pedal state changes.
void EngineRuntime::followSilentPedals(Graph* g, Track& t) {
    if (!t.instrument || t.instrument->kind() != devices::ExternalMidi::kKind) return;
    Instrument& inst = *t.instrument;
    const auto pedal = [](int32_t ctl) { return ctl == kCtlSustain || ctl == 66 || ctl == 67; };
    if (g && t.liveHeld) {
        auto& merge = t.liveHeld->fanIn;
        merge.setMerged(t.midiSourceCount() > 0);
        auto* books = merge.sources();
        const auto emit = [&](int ctl, float value) {
            if (pedal(ctl)) deliverExpr(inst, -1, kCtlDimBase + ctl, value);
            return true;
        };
        const auto discard = [](int, bool, float) { return true; };
        // Each source's pedals from this block's pre-pass, under the owner the merge already
        // knows it by (a source the merge hasn't met yet is chased in full on the unmute).
        const size_t nt = std::min(g->tracks.size(), rs_->blockExprN.size());
        for (size_t j = 0; j < nt; ++j) {
            const auto& source = *g->tracks[j];
            MidiFanIn::Owner* owner = nullptr;
            if (&source == &t) {
                owner = &merge.local;
            } else if (books && t.hasMidiSource(source.id())) {
                for (auto& book : books->owners)
                    if (book.track == source.id() && book.identity == source.routingIdentity() &&
                        book.epoch == source.liveHeld->blockOutputEpoch) {
                        owner = &book;
                        break;
                    }
            }
            if (!owner) continue;
            const ExprEv* expression = rs_->blockExpr[j].data();
            for (int k = 0; k < rs_->blockExprN[j]; ++k) {
                const int ctl = expression[k].dim - kCtlDimBase;
                if (!pedal(ctl)) continue;
                if (expression[k].outputChannel)
                    merge.channelControl(*owner, ctl, expression[k].outputChannel, expression[k].value, [&] {
                        deliverExpr(inst, -1, expression[k].dim, expression[k].value, expression[k].outputChannel);
                        return true;
                    });
                else
                    merge.control(*owner, ctl, expression[k].value, emit);
            }
            // A key an owner held from before the mute and lets go meanwhile leaves the book, so
            // it can't hold a note on its pitch after the unmute. The synth's own notes already
            // ended when it went silent, so the merge's Note Offs go nowhere.
            const MidiEv* notes = rs_->blockMidi[j].data();
            for (int k = 0; k < rs_->blockMidiN[j]; ++k)
                if (!notes[k].on) merge.note(*owner, notes[k].pitch, false, notes[k].vel, discard);
        }
        return;
    }
    if (t.liveHeld) t.liveHeld->takePedalReleases([&](int cc) { deliverExpr(inst, -1, kCtlDimBase + cc, 0.0f); });
    for (int k = 0; k < liveExprCount_; ++k) {
        const auto& e = liveExpr_[k];
        if (pedal(e.expr - kCtlDimBase) && takesLiveEvent(t, e))
            deliverExpr(inst, -1, e.expr, e.velocity, e.outputChannel);
    }
}

// An untargeted live event reaches an armed track only through its MIDI input filter
// (specs/086); the audition target (a pad clicked in a device) takes everything.
bool EngineRuntime::passesMidiInput(const Track& t, const MidiEvent& e) const {
    return t.id() == auditionTrackId_.load(std::memory_order_relaxed) || t.acceptsMidiFrom(e.source, e.channel);
}

// A track's own MIDI *output* for this block: its clips + live input, drum-rack swing, then
// its own MIDI FX chain. This is what feeds the track's instrument and, via routing, any
// destination it forwards to — so the FX (arp etc.) run exactly once per block.
int EngineRuntime::computeInstrumentMidi(Track& t, MidiEv* evs, int32_t frames, double blockStart, double spb,
    bool playing, bool arrangementActive, ExprEv* xev, int* xn, const Graph* g, size_t trackIdx, bool routingBookOnly) {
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
    if (auto* dr = t.instrument ? t.instrument->asDrumRack() : nullptr) {
        const float sw = dr->swing(), hz = dr->humanize();
        if ((sw > 0.0f || hz > 0.0f) && spb > 0.0) {
            static thread_local uint32_t rng = 0x9E3779B9u; // tracks may run on the render pool
            const double sixteenth = spb * 0.25;            // samples per 1/16 note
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
                    if (idx & 1L) delay += static_cast<double>(sw) * sixteenth * 0.6; // up to 60% of a 1/16
                }
                if (hz > 0.0f) {
                    if (evs[k].off != stepAt) {
                        stepAt = evs[k].off;
                        rng = rng * 1664525u + 1013904223u;
                        stepJitter = ((rng >> 9) & 0xFFFF) / 65535.0; // 0..1
                    }
                    delay += stepJitter * static_cast<double>(hz) * sixteenth * 0.35;
                }
                evs[k].off = std::clamp(evs[k].off + static_cast<int32_t>(std::llround(delay)), 0, frames - 1);
            }
            std::sort(evs, evs + n, midiEvLess);
        }
    }

    RoutingOutputScope::midi(t.liveHeld->routingInputActivity, n);
    // MIDI FX chain (arpeggiator etc.): transform the note events before the
    // instrument. Driven by the transport beat when playing, else the device's own
    // clock. The chain may consume/generate events, so re-sort afterwards.
    if (!t.midiEffects.empty()) {
        std::optional<RenderParameterAutomation> automation;
        if (g && playing && spb > 0.0 && !t.automation.empty()) {
            const double start = transport_.hasTempoMap() ? transport_.playheadSamples() : blockStart;
            automation.emplace(g, t, automationRenderClock(transport_, start, spb, playing));
        }
        MidiEv scratch[1024];
        n = applyMidiEffects(t, evs, n, scratch, frames, spb > 0.0 ? blockStart / spb : 0.0, spb, playing, true,
            automation ? automation->context() : nullptr);
        applyMidiCcRouting(t, g, trackIdx);
        std::sort(evs, evs + n, midiEvLess);
    } else if (t.instrument && t.instrument->asRack())
        applyMidiCcRouting(t, g, trackIdx); // Arps grouped into the Instrument Rack's chains (specs/044)
    t.updateMidiCv(evs, n);                 // MIDI→CV modulators read the post-FX note stream
    return n;
}

// MIDI pre-pass: compute each instrument track's own post-FX MIDI output into its
// per-position buffer (rs_->blockMidi). Runs once per block so each track's MIDI FX advance once;
// the render pass then feeds instruments from these buffers (own + routed sources').
void EngineRuntime::prepareSessionMidi(Graph* g, int32_t frames, double blockStart, double spb, bool playing) {
    for (const auto& track : g->tracks) {
        auto& t = *track;
        if (t.type() == TrackType::Return || t.type() == TrackType::Group || !t.sessionPlayer) continue;
        auto& sp = *t.sessionPlayer;
        if (playing) session().sessionPreApply(t, frames / spb);
        if (sp.maybeApply(blockStart / spb, frames / spb, launchQuant_.load(std::memory_order_relaxed), seamOffs_)) {
            if (t.instrument && t.midiSourceCount() == 0) {
                t.instrument->allNotesOff();
                releaseHeldControllers(*t.instrument);
            }
            if (t.midiSourceCount() == 0) t.liveHeld->forgetRouted();
            t.liveHeld->resetMidiOutput();
            for (auto& md : t.midiEffects)
                if (md) md->reset();
        }
    }
}

// A track that is off (specs/153): what it held is released once, then it costs nothing. The
// instrument hears the release even where the MIDI pre-pass is skipped, so no note is left
// sounding for the moment it comes back.
void EngineRuntime::restOffTrack(Track& t) {
    t.setMeter(0, 0, 0, 0);
    if (t.liveHeld->offReleased) return;
    t.liveHeld->offReleased = true;
    t.tailQuiet() = -1;
    if (t.instrument) {
        if (t.instrument->kind() == devices::ExternalMidi::kKind)
            static_cast<devices::ExternalMidi&>(*t.instrument).setSilenced(true);
        t.instrument->allNotesOff();
        releaseHeldControllers(*t.instrument);
    }
    if (t.sessionPlayer) t.sessionPlayer->articulationReleases.count = 0;
    if (t.type() != TrackType::Instrument) return;
    auto& live = *t.liveHeld;
    live.forgetRouted();
    live.resetMidiOutput();
    live.applyMidiOutputReset();
    live.clearMidiKey();
    live.expressivePitches = {};
    live.expressivePitchesStart = {};
    live.outputHasControls = live.outputStartHasControls = false;
    for (auto& md : t.midiEffects)
        if (md) md->reset();
}

void EngineRuntime::computeBlockMidi(
    Graph* g, int32_t frames, double blockStart, double spb, bool playing, bool arrangementActive) {
    const size_t nt = g ? g->tracks.size() : 0;
    // AR-6: never allocate here — publishRaw pre-sizes the vectors (and
    // every inner buffer) for each graph swap before it goes live. The guard
    // below is unreachable in practice; it neutralizes counts so no stale
    // MIDI can replay instead of growing.
    const size_t have = std::min({rs_->blockMidi.size(), rs_->blockMidiN.size(), rs_->blockMidiStart.size(),
        rs_->blockExpr.size(), rs_->blockExprN.size()});
    std::fill_n(rs_->blockWheel.begin(), have, nullptr);
    if (have < nt) {
        for (size_t i = 0; i < have; ++i) {
            rs_->blockMidiN[i] = 0;
            rs_->blockMidiStart[i] = {};
            rs_->blockMidiStartSerial[i] = 0;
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
            rs_->blockMidiStartSerial[i] = 0;
            continue;
        }
        const bool workerOwnsInstrument = hybridActive && hybrid_->isRtBlockWorkerServed(i, t.id());
        if (workerOwnsInstrument && !t.midiEffects.empty()) continue; // a graph edit may still be reclaiming the worker
        if (t.off) { // specs/153: no notes, no MIDI effects, nothing held for a receiver to follow
            restOffTrack(t);
            if (rs_->blockMidiStart[i].mask) rs_->blockMidiStart[i] = {};
            rs_->blockMidiStartSerial[i] = 0;
            continue;
        }
        // The worker caches audio ahead of this callback. Keep the source's
        // current note/controller book in audible time for a new MIDI cable.
        // Scheduling a track without MIDI FX doesn't step any shared processors.
        auto& output = *t.liveHeld;
        const uint64_t bypassRevision = output.requestedMidiBypassRevision.load(std::memory_order_acquire);
        if (output.renderedMidiPipelineRevision != t.midiPipelineRevision ||
            output.renderedMidiBypassRevision != bypassRevision) {
            output.renderedMidiPipelineRevision = t.midiPipelineRevision;
            output.renderedMidiBypassRevision = bypassRevision;
            output.resetMidiOutput();
            for (auto& md : t.midiEffects)
                if (md) md->reset();
        }
        output.applyMidiOutputReset();
        output.blockOutputEpoch = output.outputEpoch;
        auto& held = t.liveHeld->midiKey;
        const bool sessionActive = t.sessionPlayer && t.sessionPlayer->playing.load(std::memory_order_relaxed) >= 0 &&
                                   !(t.frozen() && t.frozenBuf) &&
                                   t.id() != freezeCaptureTrackId_.load(std::memory_order_relaxed);
        const bool timeline = playing && arrangementActive && !sessionActive;
        if (output.midiKeyArrangement && !timeline) {
            output.clearMidiKey();
            output.expressivePitches = {};
        }
        output.midiKeyArrangement = timeline;
        if (output.outputHasControls || output.outputStartHasControls) {
            output.outputControlStart = output.outputControl;
            output.outputControlStartSeen = output.outputControlSeen;
            output.outputStartHasControls = output.outputHasControls;
        }
        output.snapshotOutputVelocity();
        output.snapshotOutputExpression();
        auto& buf = rs_->blockMidi[i];
        if (buf.size() < 1024) {
            rs_->blockMidiStart[i] = {};
            rs_->blockMidiStartSerial[i] = 0;
            continue;
        } // unreachable: pre-sized
        auto& xbuf = rs_->blockExpr[i];
        if (xbuf.size() < static_cast<size_t>(kMaxBlockExpr)) {
            rs_->blockMidiStart[i] = {};
            rs_->blockMidiStartSerial[i] = 0;
            continue;
        }
        rs_->blockMidiN[i] = sessionActive
                                 ? computeSessionMidi(t, buf.data(), frames, spb, xbuf.data(), rs_->blockExprN[i])
                                 : computeInstrumentMidi(t, buf.data(), frames, blockStart, spb, playing,
                                       arrangementActive, xbuf.data(), &rs_->blockExprN[i], g, i, workerOwnsInstrument);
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
        pedals.takePedalReleases([&](int cc) {
            if (xn < kMaxBlockExpr) xbuf[xn++] = {0, -1, kCtlDimBase + cc, 0.0f};
        });
        // The track's MIDI controller lanes (specs/020) join its outgoing wire while rolling, so an
        // instrument that plays this track's MIDI hears them as it would the clip's controllers they
        // replace — only when the value changes, as the lane reaches the own instrument (FR-015).
        // An instrument swapped in while playing hasn't heard the lanes' held values: it gets them once.
        const bool laneInstSwapped = playing && output.laneCtlInstrument != t.instrument.get();
        if (playing) output.laneCtlInstrument = t.instrument.get();
        if (playing && spb > 0.0)
            for (const TrackLane& lane : t.automation) {
                if (lane.target != AutomationTarget::MidiController || lane.points.empty() || lane.suppressRead)
                    continue;
                const int32_t ctl = lane.paramIndex;
                if (ctl < 0 || ctl >= kCtlCount || ctlIsReserved(ctl) || xn >= kMaxBlockExpr) continue;
                const float v = ctlClamp(ctl, lane.valueAt(blockStart / spb));
                if (output.outputControlSeen[ctl] && output.outputControl[ctl] == v && !laneInstSwapped) continue;
                xbuf[xn++] = {0, -1, kCtlDimBase + ctl, v};
            }
        for (int k = 0; k < liveExprCount_ && xn < kMaxBlockExpr; ++k) {
            const auto& e = liveExpr_[k];
            const bool takes = sessionActive ? sessionTakesLiveEvent(t, e) : takesLiveEvent(t, e);
            if (!takes) continue;
            if (e.trackId < 0 && !pedals.notePedal(e.expr - kCtlDimBase, e.source, e.channel, e.velocity >= 0.5f))
                continue; // another input still holds this pedal down
            xbuf[xn++] = {0, e.pitch, e.expr, e.velocity, {}, e.outputChannel};
        }
        if (xn > 1) sortExpressionEvents(xbuf.data(), xn);
        for (int k = 0; k < xn; ++k) {
            if (xbuf[k].outputChannel) continue; // never chase a channel-specific CC on the default channel
            const int ctl = xbuf[k].dim - kCtlDimBase;
            if (ctl >= 0 && ctl < kCtlCount) {
                output.outputControl[ctl] = xbuf[k].value;
                output.outputControlSeen[ctl] = true;
                output.outputHasControls = true;
            }
        }
        // Preserve sample offsets when a wheel moves inside a block. Centered sources
        // without wheel events never touch the sample storage.
        const float initialWheel = output.outputStartHasControls && output.outputControlStartSeen[kCtlPitchWheel]
                                       ? output.outputControlStart[kCtlPitchWheel]
                                       : 0.f;
        if ((initialWheel != 0 || xn > 0) && frames <= rs_->frameCapacity) {
            float* row = rs_->wheelSamples.data() + i * static_cast<size_t>(rs_->frameCapacity);
            float value = initialWheel;
            int pos = 0;
            for (size_t k = 0; k < static_cast<size_t>(xn); ++k) {
                if (xbuf[k].dim != kCtlDimBase + kCtlPitchWheel) continue;
                const int next = std::clamp(xbuf[k].off, pos, frames);
                std::fill(row + pos, row + next, value);
                value = xbuf[k].value;
                pos = next;
            }
            if (pos || value != 0) {
                std::fill(row + pos, row + frames, value);
                rs_->blockWheel[i] = row;
            }
        }
        // Keep the source's own post-FX held state even before a route is added,
        // so a new connection can chase keys already down without re-running FX.
        if (t.frozen() && t.frozenBuf) {
            rs_->blockMidiN[i] = xn = 0;
            output.clearMidiKey();
            output.expressivePitches = {};
            output.expressivePitchesStart = {};
            if (rs_->blockMidiStart[i].mask) rs_->blockMidiStart[i] = {};
            rs_->blockMidiStartSerial[i] = 0;
        } else {
            if (rs_->blockMidiN[i] > 0 || xn > 0) output.midiOutputSerial.fetch_add(1, std::memory_order_relaxed);
            // The start is the book before this block's events. Copied only when the book
            // changed since the slot last took it (a slot may hold another track after an edit).
            if (rs_->blockMidiStartSerial[i] != output.midiKeySerial) {
                rs_->blockMidiStart[i] = held;
                rs_->blockMidiStartSerial[i] = output.midiKeySerial;
            }
            if (rs_->blockMidiN[i] > 0) output.touchMidiKey();
            // Keep a post-FX per-pitch snapshot for a cable connected on the
            // next block. Same-offset notes precede their opening expression.
            int expression = 0;
            auto remember = [&](const ExprEv& ev) {
                if (ev.pitch >= 0 && ev.pitch < 128 && ev.dim >= 0 && ev.dim < kExprDims && held.held[ev.pitch])
                    output.rememberOutputExpression(ev.pitch, ev.dim, ev.value);
            };
            auto sounding = output.soundingBits();
            for (int k = 0; k < rs_->blockMidiN[i]; ++k) {
                const auto& ev = buf[k];
                while (expression < xn && xbuf[expression].off < ev.off) remember(xbuf[expression++]);
                if (ev.pitch < 0 || ev.pitch >= 128) continue;
                const bool wasHeld = held.held[ev.pitch] != 0;
                held.apply(ev);
                const auto bit = uint64_t{1} << (ev.pitch % 64);
                auto& word = sounding[static_cast<size_t>(ev.pitch) / 64];
                word = held.held[ev.pitch] ? word | bit : word & ~bit;
                if (!wasHeld || !held.held[ev.pitch]) output.forgetOutputExpression(ev.pitch);
                if (ev.on && ev.vel > 0) output.setOutputVelocity(ev.pitch, ev.vel);
            }
            while (expression < xn) remember(xbuf[expression++]);
            if (rs_->blockMidiN[i] > 0) output.publishSounding(sounding);
        }
    }
}

// Read the source's MIDI pre-pass results while rendering the consumer. A keyed
// device receives events and the notes that were held before their first offset.
void EngineRuntime::feedMidiKey(Graph* g, Device& d, int32_t srcTrackId, bool measure) {
    if (!g) return;
    const size_t nt = std::min(g->tracks.size(), rs_->blockMidiN.size());
    auto feedAt = [&](size_t j) {
        const auto& source = *g->tracks[j];
        const bool playable = source.type() == TrackType::Instrument && source.sendsMidi();
        if (measure && keyActivityBlock_ && playable && rs_->blockMidiN[j] > 0) d.keyActivity.observeMidi();
        d.feedMidiKeyBlock(
            {srcTrackId, rs_->blockMidi[j].data(), rs_->blockMidiN[j], playable ? &rs_->blockMidiStart[j] : nullptr,
                playable ? source.liveHeld->midiKey.mask : 0, playable ? rs_->blockWheel[j] : nullptr});
    };
    if (const RenderRoutingPlan* plan = g->routingPlan.get()) {
        const int32_t j = plan->findTrackIndex(srcTrackId);
        if (j >= 0 && static_cast<size_t>(j) < nt && g->tracks[static_cast<size_t>(j)] &&
            g->tracks[static_cast<size_t>(j)]->id() == srcTrackId) {
            feedAt(static_cast<size_t>(j));
            return;
        }
        d.feedMidiKeyBlock({srcTrackId});
        return;
    }
    for (size_t j = 0; j < nt; ++j)
        if (g->tracks[j] && g->tracks[j]->id() == srcTrackId) {
            feedAt(j);
            return;
        }
    d.feedMidiKeyBlock({srcTrackId});
}

// Renders the instrument's dry stereo (pre-fader) into `dst` (zeroed here) from this block's
// precomputed MIDI: the track's own post-FX output plus the post-FX output of any track routing
// its MIDI here (so a source's arp/MIDI-FX drive this instrument too). Fader/pan and the device
// chain are applied by the caller (processBlock).
void EngineRuntime::captureRoutedInputs(Graph* g, int32_t frames, double blockStart, double spb, bool playing) {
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
        if (begin)
            for (int c = 0; c < kCtlCount; ++c) {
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
            point.lane = lane;
            point.routedToken = note.token;
            pushRecordedExpr(point);
        };
        if (begin) {
            for (int i = 0; i < held.size(); ++i) {
                const auto& note = held.at(i);
                if (take->routedNotes.contains(note.token)) continue;
                const double start =
                    rtLaneSlot_[lane] || routedSeedFromNow_ || std::isnan(note.start) ? now : note.start;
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
        MidiEv notes[1024];
        ExprEv expression[kMaxBlockExpr];
        int n = 0, xn = 0;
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
            RecordedCtl value{ctl, beat, event.value, recordPass_};
            value.lane = lane;
            pushRecordedCtl(value);
        };
        if (begin)
            for (int c = 0; c < kCtlCount; ++c)
                if (!ctlIsReserved(c) && initial[c] != kCtlRest) {
                    RecordedCtl ctl{c, now, initial[c], recordPass_};
                    ctl.lane = lane;
                    pushRecordedCtl(ctl);
                }
        int curve = 0;
        for (int i = 0; i < n; ++i) {
            const auto& event = notes[i];
            while (curve < xn && expression[curve].off < event.off) handleCurve(curve++);
            const double beat = take ? now + event.off / spb : 0;
            if (event.on) {
                const double press = (playing || countInActive_) && spb > 0
                                         ? (blockStart + event.off) / spb + countInClockOffset()
                                         : std::numeric_limits<double>::quiet_NaN();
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
                    // The player's own key on this pitch still sounds the merged voice: the
                    // routed note ends when that key does.
                    if (take->localHolds(recorded.pitch) && take->routedWaitingN < RtMidiLane::kRoutedWaiting) {
                        take->routedWaiting[static_cast<size_t>(take->routedWaitingN++)] = recorded;
                        continue;
                    }
                    double length = beat - recorded.start;
                    if (rtLaneSlot_[lane] && length < 0) length += rtLaneSlotLen_[lane];
                    RecordedNote rn{
                        recorded.pitch, recorded.start, std::max(0.0, length), recorded.velocity, recordPass_};
                    rn.lane = lane;
                    rn.routedToken = recorded.token;
                    pushRecorded(rn);
                    // The player's own note on this pitch, let go earlier, ends with the merged voice.
                    const int p = recorded.pitch;
                    if (p >= 0 && p < 128 && ((take->localWaits[static_cast<size_t>(p >> 6)] >> (p & 63)) & 1u) &&
                        !take->routedHolds(p))
                        closeRecordedNote(lane, p);
                }
            }
        }
        if (!take) continue;
        while (curve < xn) handleCurve(curve++);
        take->routedLive = true;
        take->routedEnd = now + frames / spb;
    }
}

void EngineRuntime::gatherMergedMidi(Graph* g, Track& t, MidiEv* evs, int& n, ExprEv* xev, int& xn, double blockStart,
    double spb, bool playing, MidiFanIn* captureInput, size_t selfIndex) {
    auto& live = *t.liveHeld;
    auto& merge = captureInput ? *captureInput : live.fanIn;
    const uint64_t instUid = t.instrument ? t.instrument->uid() : 0;
    if (!captureInput && live.routedInstUid != instUid) {
        merge.clear();
        live.routedInstUid = instUid;
    }
    merge.setMerged(t.midiSourceCount() > 0);
    int32_t at = 0;
    float duration = 0;
    dsp::NoteRoute route{};
    bool initializing = true;
    // Controllers a route change chases, kept as bits: an ordinary block sets none, so it
    // neither clears nor walks a per-controller array (perf gate).
    std::array<uint64_t, (kCtlCount + 63) / 64> initialControls{};
    std::array<float, kCtlCount> initialValues;
    MidiNoteBook::Origin origin{};
    auto note = [&](int p, bool on, float value) {
        if (n >= 1024) return false;
        if (captureInput && on) captureOrigins_.notes[n] = origin;
        evs[n++] = {at, on, p, value, on ? duration : 0, route};
        return true;
    };
    auto control = [&](int c, float value) {
        if (initializing) {
            initialControls[static_cast<size_t>(c) / 64] |= uint64_t{1} << (c % 64);
            initialValues[static_cast<size_t>(c)] = value;
            return true;
        }
        if (xn >= kMaxBlockExpr) return false;
        xev[xn++] = {at, -1, kCtlDimBase + c, value};
        return true;
    };
    auto captureExpression = [&](MidiFanIn::Owner& owner, int pitch, int dim, float value) {
        if (pitch < 0 || pitch >= 128 || dim < 0 || dim >= kExprDims || !owner.notes[pitch] || xn >= kMaxBlockExpr)
            return;
        captureOrigins_.expression[xn] = {owner.identity, owner.epoch};
        xev[xn++] = {at, pitch, dim, value, route};
    };
    auto perNote = [&](int pitch, int dim, float value) {
        if (captureInput) return true;
        if (initializing || xn >= kMaxBlockExpr) return false;
        xev[xn++] = {at, pitch, dim, value, route};
        return true;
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
    if (books)
        for (auto& owner : books->owners)
            if (owner.track >= 0) {
                bool found = false;
                if (t.hasMidiSource(owner.track))
                    for (size_t j = 0; j < nt; ++j) {
                        const auto& source = *g->tracks[j];
                        if (source.id() == owner.track && source.routingIdentity() == owner.identity &&
                            source.liveHeld->blockOutputEpoch == owner.epoch &&
                            source.type() == TrackType::Instrument && source.sendsMidi()) {
                            found = true;
                            break;
                        }
                    }
                if (!found) merge.remove(owner, note, control);
            }
    struct Stream { // trivially constructible: the array below costs nothing until a source fills it
        int note, expression;
        MidiFanIn::Owner* owner;
        const MidiEv* notes;
        int noteCount;
        const ExprEv* expressions;
        int expressionCount;
    };
    Stream streams[Track::kMaxMidiSources + 1];
    int count = 0;
    // A receiver that never took a route reads only its own stream: no walk over every track for
    // every track (perf gate mix-32). The caller's index is a hint, checked before it is trusted.
    size_t first = 0;
    if (!books && !captureInput && selfIndex < nt && g->tracks[selfIndex].get() == &t) first = selfIndex;
    for (size_t j = first; j < nt && count < Track::kMaxMidiSources + 1; ++j) {
        const auto& source = *g->tracks[j];
        const bool self = &source == &t;
        if (self && captureInput) continue;
        if (!self &&
            (!books || !t.hasMidiSource(source.id()) || source.type() != TrackType::Instrument || !source.sendsMidi()))
            continue;
        auto* owner = &merge.local;
        if (!self) {
            owner = nullptr;
            for (auto& book : books->owners)
                if (book.track == source.id() && book.identity == source.routingIdentity() &&
                    book.epoch == source.liveHeld->blockOutputEpoch) {
                    owner = &book;
                    break;
                }
            if (!owner) {
                for (auto& book : books->owners)
                    if (book.track < 0) {
                        owner = &book;
                        break;
                    }
                if (!owner) continue; // checked authoring caps sources at 256
                owner->track = source.id();
                owner->identity = source.routingIdentity();
                owner->epoch = source.liveHeld->blockOutputEpoch;
                origin = {owner->identity, owner->epoch};
                const auto& start = rs_->blockMidiStart[j];
                for (int p = 0; p < 128; ++p)
                    for (uint16_t k = 0; k < start.held[p] && n < 1024; ++k)
                        merge.note(*owner, p, true, source.liveHeld->outputVelocityStart[p], note);
                {
                    const auto& output = *source.liveHeld;
                    for (size_t word = 0; word < output.expressivePitchesStart.size(); ++word)
                        for (uint64_t bits = output.expressivePitchesStart[word]; bits; bits &= bits - 1) {
                            const int pitch = static_cast<int>(word * 64 + std::countr_zero(bits));
                            const auto& state = output.outputExpressionStart[pitch];
                            for (int dim = 0; dim < kExprDims; ++dim)
                                if (state.dimensions & (uint8_t{1} << dim)) {
                                    if (captureInput) captureExpression(*owner, pitch, dim, state.values[dim]);
                                    else
                                        merge.express(*owner, pitch, dim, state.values[dim], perNote);
                                }
                        }
                }
                for (int c = 0; c < kCtlCount; ++c)
                    if (source.liveHeld->outputControlStartSeen[c])
                        merge.control(*owner, c, source.liveHeld->outputControlStart[c], control);
            }
        }
        streams[count++] = {
            0, 0, owner, rs_->blockMidi[j].data(), rs_->blockMidiN[j], rs_->blockExpr[j].data(), rs_->blockExprN[j]};
        if (!books) break; // without books no other track is a source: this was the receiver's own
    }
    ExprEv localLive[kMaxLiveExpr];
    if (captureInput) {
        int localCount = 0;
        const int lane = midiLaneOfRt(t.id());
        for (int k = 0; k < liveExprCount_ && localCount < kMaxLiveExpr; ++k) {
            const auto& event = liveExpr_[k];
            if (event.expr >= kCtlDimBase && (lane >= 0 ? laneTakes(lane, event) : takesLiveEvent(t, event))) {
                localLive[localCount++] = {0, event.pitch, event.expr, event.velocity, {}, event.outputChannel};
            }
        }
        if (localCount) streams[count++] = {0, 0, &merge.local, nullptr, 0, localLive, localCount};
    }
    // Reconcile a route replacement atomically: old pedal-up followed by a
    // newly chased pedal-down becomes one final state, with no transient up.
    for (size_t word = 0; word < initialControls.size(); ++word)
        for (uint64_t bits = initialControls[word]; bits && xn < kMaxBlockExpr; bits &= bits - 1) {
            const int c = static_cast<int>(word * 64 + std::countr_zero(bits));
            xev[xn++] = {captureInput ? 0 : -1, -1, kCtlDimBase + c, initialValues[static_cast<size_t>(c)]};
        }
    merge.drainChannelUps([&](int ctl, int channel) {
        if (xn >= kMaxBlockExpr) return false;
        xev[xn++] = {captureInput ? 0 : -1, -1, kCtlDimBase + ctl, 0.0f, {}, static_cast<int8_t>(channel)};
        return true;
    });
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
                    best = i;
                    offset = e.off;
                    priority = order;
                    expression = false;
                }
            }
            if (s.expression < s.expressionCount) {
                const auto& e = s.expressions[s.expression];
                if (e.off < offset) {
                    best = i;
                    offset = e.off;
                    priority = 2;
                    expression = true;
                }
            }
        }
        if (best < 0) break;
        auto& stream = streams[best];
        at = offset;
        if (expression) {
            const auto& e = stream.expressions[stream.expression++];
            route = e.route;
            if (e.outputChannel) {
                merge.channelControl(*stream.owner, e.dim - kCtlDimBase, e.outputChannel, e.value, [&] {
                    if (xn >= kMaxBlockExpr) return false;
                    xev[xn++] = e;
                    return true;
                });
            } else if (e.dim >= kCtlDimBase)
                merge.control(*stream.owner, e.dim - kCtlDimBase, e.value, control);
            else if (captureInput)
                captureExpression(*stream.owner, e.pitch, e.dim, e.value);
            else
                merge.express(*stream.owner, e.pitch, e.dim, e.value, perNote);
        } else {
            const auto& e = stream.notes[stream.note++];
            duration = e.dur;
            route = e.route;
            origin = {stream.owner->identity, stream.owner->epoch};
            merge.note(*stream.owner, e.pitch, e.on, e.vel, note);
            if (!captureInput) merge.flushExpression(e.pitch, perNote);
        }
    }
    if (!captureInput && t.instrument && t.instrument->bypassed()) merge.clear();
}

bool EngineRuntime::renderInstrumentRaw(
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
        const bool own = trackIdx < std::min(g->tracks.size(), rs_->blockMidiN.size()) &&
                         g->tracks[trackIdx].get() == &t &&
                         gatherOwnMidi(t, rs_->blockMidi[trackIdx].data(), rs_->blockMidiN[trackIdx],
                             rs_->blockExpr[trackIdx].data(), rs_->blockExprN[trackIdx], evs, n, xev, xn);
        if (!own) gatherMergedMidi(g, t, evs, n, xev, xn, blockStart, spb, playing, nullptr, trackIdx);
    } else {
        n = computeInstrumentMidi(t, evs, frames, blockStart, spb, playing,
            arrangementActive_.load(std::memory_order_relaxed), xev, &xn); // fallback: no graph
    }

    if (!g) std::sort(evs, evs + n, midiEvLess);
    if (!g) sortExpressionEvents(xev, xn);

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
    std::optional<RenderParameterAutomation> automation;
    if (g && playing && spb > 0.0 && !t.automation.empty()) {
        const double start = transport_.hasTempoMap() ? transport_.playheadSamples() : blockStart;
        automation.emplace(g, t, automationRenderClock(transport_, start, spb, playing));
    }
    const bool wroteAudio = playEvents(
        *inst, dst, frames, evs, n, xev, xn, aev, an, spb > 0.0 ? blockStart / spb : 0.0, spb, playing,
        [&] {
            if (g) return;
            if (t.liveHeld)
                t.liveHeld->takePedalReleases([&](int cc) { deliverExpr(*inst, -1, kCtlDimBase + cc, 0.0f); });
            for (int k = 0; k < liveExprCount_; ++k) {
                const auto& e = liveExpr_[k];
                if (!takesLiveEvent(t, e)) continue;
                if (t.liveHeld && e.trackId < 0 &&
                    !t.liveHeld->notePedal(e.expr - kCtlDimBase, e.source, e.channel, e.velocity >= 0.5f))
                    continue; // another input still holds this pedal down
                deliverExpr(*inst, e.pitch, e.expr, e.velocity, e.outputChannel);
            }
        },
        automation ? automation->context() : nullptr);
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
                const double beat =
                    mappedEnv ? transport_.beatAtSamples(elapsed + i) - clip.startBeat : (p - clipStart) / spb;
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
                const double b1 =
                    (mappedEnv && tmapEnv) ? tmapEnv->beatAt((elapsed + frames) / srEnv) : (blockStart + frames) / spb;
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

} // namespace nota::detail
