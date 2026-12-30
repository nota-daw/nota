// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// MidiRack implementation — routing notes into chains, running each chain's MIDI effects,
// and merging their output (see MidiRack.h).

#include "nota/devices/racks/MidiRack.h"
#include "RackRender.h"
#include "common/DeviceMath.h"
#include "nota/dsp/rt/AutomationRender.h"
#include "nota/dsp/rt/AutomationTypes.h"

#include <algorithm>
#include <atomic>
#include <array>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <string>
#include <memory>
#include <vector>

namespace nota::devices {

namespace {

// Block order: by sample offset, a note-off before a note-on at the same offset (so a
// retriggered pitch ends before it starts again).
bool before(const MidiEv& a, const MidiEv& b) {
    if (a.off != b.off) return a.off < b.off;
    return !a.on && b.on;
}

} // namespace

MidiRack::~MidiRack() = default;

MidiRack::MidiRack() {
    addChain(-1); // a new rack starts with one empty chain
    setRackMerge(true);
    setRackThru(true);
}

const char* MidiRack::paramName(int32_t index) const {
    if (index < 0 || index >= kNumMacros) return "";
    auto& buf = const_cast<std::array<char[24], kNumMacros>&>(paramNames_)[static_cast<size_t>(index)];
    const std::string n = macroName(index); // message thread (editors, automation lanes)
    std::snprintf(buf, sizeof(buf), "%s", n.c_str());
    return buf;
}

std::shared_ptr<MidiDevice> MidiRack::clone() const {
    std::vector<uint8_t> blob;
    if (!tryGetState(blob)) return nullptr;
    auto r = std::make_shared<MidiRack>();
    r->setRates(sampleRate_, maxBlock_);
    r->deserialize(blob.data(), static_cast<int32_t>(blob.size()));
    r->setBypassed(bypassed());
    return r;
}

bool MidiRack::isNeutralWrapper() const {
    const auto* st = live();
    return st && isNeutralWrapper(*st);
}

bool MidiRack::isNeutralWrapper(const RackState& st) const {
    if (bypassed() || st.chains.size() != 1 || rackMode() != 0 || !rackThru() || !rackMerge()) return false;
    const auto& z = *st.chains.front().ctl;
    constexpr auto order = std::memory_order_relaxed;
    return !z.mute.load(order) && z.transpose.load(order) == 0 && z.velScale.load(order) == 1.0f &&
           z.keyLo.load(order) == 0 && z.keyHi.load(order) == 127 && z.velLo.load(order) == 0 &&
           z.velHi.load(order) == 127;
}

void MidiRack::prepareGroupedOutput(bool trackHasHeldOutput) {
    if (!groupedProcessors_) return;
    if (rt_->structure == 0 || !trackHasHeldOutput) rt_->inheritedOutput = trackHasHeldOutput;
}

bool MidiRack::takeGroupedOutputReset() {
    const bool required = rt_->resetInheritedOutput;
    rt_->resetInheritedOutput = false;
    return required;
}

uint64_t MidiRack::structureOf(const RackState& st) const {
    // Chains and their MIDI effects, by identity: a fork for an undoable edit shares the
    // devices, so it keeps the signature; adding, removing or moving anything changes it.
    uint64_t h = 1469598103934665603ull ^ static_cast<uint64_t>(st.chains.size());
    for (const auto& c : st.chains) {
        h = (h ^ static_cast<uint64_t>(c.midiDevices.size())) * 1099511628211ull;
        for (const auto& d : c.midiDevices) h = (h ^ reinterpret_cast<uintptr_t>(d.get())) * 1099511628211ull;
    }
    return h;
}

void MidiRack::emitMerged(const MidiEv& ev, MidiEv* out, int& nOut, int maxOut) {
    auto& rt = *rt_;
    const int32_t p = std::clamp(ev.pitch, 0, 127);
    if (ev.on) {
        // Merge: a pitch already sounding from another source isn't started again.
        if (rackMerge() && rt.held[p] > 0) {
            if (rt.held[p] < 255) ++rt.held[p];
            return;
        }
        rt.heldRoute[p] = ev.route;
        if (rt.held[p] < 255) ++rt.held[p];
    } else {
        if (rt.held[p] == 0) return; // nothing of ours sounds there
        --rt.held[p];
        if (rackMerge() && rt.held[p] > 0) return; // another source still holds it
    }
    if (nOut < maxOut) {
        out[nOut] = ev;
        if (!ev.on && rackMerge()) out[nOut].route = rt.heldRoute[p];
        ++nOut;
    }
}

void MidiRack::cutAll(const RackState& st, MidiEv* out, int& nOut, int maxOut) {
    auto& rt = *rt_;
    rt.resetInheritedOutput |= rt.inheritedOutput;
    rt.inheritedOutput = false;
    for (int32_t p = 0; p < 128; ++p) {
        while (rt.held[p] > 0) {
            if (nOut < maxOut) out[nOut++] = MidiEv{0, false, p, 0.0f, 0.0f, rt.heldRoute[p]};
            if (rackMerge()) rt.held[p] = 0;
            else
                --rt.held[p];
        }
        rt.route[p] = 0;
        rt.thru[p] = false;
    }
    rt.clearOut();
    for (const auto& c : st.chains)
        for (const auto& d : c.midiDevices)
            if (d) d->reset();
}

void MidiRack::process(const MidiEv* in, int nIn, MidiEv* out, int& nOut, int maxOut, int32_t frames, double beatStart,
    double spb, bool playing) {
    processBlock(in, nIn, out, nOut, maxOut, frames, beatStart, spb, playing, nullptr, 0);
}

void MidiRack::processWithAutomation(const MidiEv* in, int nIn, MidiEv* out, int& nOut, int maxOut, int32_t frames,
    double beatStart, double spb, bool playing, const dsp::AutomationRenderContext& automation, int32_t offset) {
    bool hasRackMacros = false;
    automation.visit(
        *this, &hasRackMacros, [](void* flag, const dsp::AutomationLane&) { *static_cast<bool*>(flag) = true; });
    if (!hasRackMacros || frames <= 0) {
        processBlock(in, nIn, out, nOut, maxOut, frames, beatStart, spb, playing, &automation, offset);
        return;
    }
    nOut = 0;
    std::array<MidiEv, kMaxEvents> sliceIn{};
    std::array<MidiEv, kMaxEvents> sliceOut{};
    for (int32_t off = 0; off < frames;) {
        const int32_t sub = rack_render::applyRackMacros(*this, *this, &automation, offset + off, frames - off);
        const int sliceNIn =
            rack_render::sliceMidiPiece(in, nIn, off, sub, frames, sliceIn.data(), static_cast<int>(sliceIn.size()));
        int sliceNOut = 0;
        const int remOut = std::max(0, maxOut - nOut);
        const int pieceMaxOut = std::min(remOut, static_cast<int>(sliceOut.size()));
        processBlock(sliceIn.data(), sliceNIn, sliceOut.data(), sliceNOut, pieceMaxOut, sub,
            automation.clock.beatAtOffset(offset + off), automation.clock.pieceSamplesPerBeat(offset + off, sub),
            playing, &automation, offset + off);
        for (int i = 0; i < sliceNOut && nOut < maxOut; ++i) {
            MidiEv ev = sliceOut[static_cast<size_t>(i)];
            ev.off = std::clamp(ev.off + off, 0, frames - 1);
            out[nOut++] = ev;
        }
        off += sub;
    }
}

void MidiRack::processBlock(const MidiEv* in, int nIn, MidiEv* out, int& nOut, int maxOut, int32_t frames,
    double beatStart, double spb, bool playing, const dsp::AutomationRenderContext* automation, int32_t offset) {
    nOut = 0;
    const auto done = renderScope();
    RackState* st = live();
    if (!st) {
        for (int i = 0; i < nIn && nOut < maxOut; ++i) out[nOut++] = in[i];
        return;
    }
    auto& rt = *rt_;
    if (bypassed()) {
        // Switching off ends what the chains started (a transposed or generated pitch wouldn't
        // get its note-off from the raw input); then the notes pass untouched, counted, so
        // switching on again can end those.
        if (!rt.bypassed) {
            cutAll(*st, out, nOut, maxOut);
            rt.bypassed = true;
        }
        for (int i = 0; i < nIn && nOut < maxOut; ++i) {
            uint8_t& h = rt.rawHeld[std::clamp(in[i].pitch, 0, 127)];
            if (in[i].on) {
                rt.rawRoute[std::clamp(in[i].pitch, 0, 127)] = in[i].route;
                if (h < 255) ++h;
            } else if (h > 0) {
                --h;
            }
            out[nOut++] = in[i];
        }
        return;
    }
    if (rt.bypassed) {
        for (int32_t p = 0; p < 128; ++p)
            for (; rt.rawHeld[p] > 0; --rt.rawHeld[p])
                if (nOut < maxOut) out[nOut++] = MidiEv{0, false, p, 0.0f, 0.0f, rt.rawRoute[p]};
        rt.bypassed = false;
    }

    // A different set of chains or devices: end what this rack holds rather than guess.
    const uint64_t sig = structureOf(*st);
    if (sig != rt.structure) {
        if (rt.structure != 0) cutAll(*st, out, nOut, maxOut);
        rt.structure = sig;
    }

    const int32_t nChains = std::min<int32_t>(static_cast<int32_t>(st->chains.size()), kMaxChains);
    bool anySolo = false;
    for (int32_t c = 0; c < nChains; ++c)
        if (st->chains[static_cast<size_t>(c)].ctl->solo.load(std::memory_order_relaxed)) anySolo = true;
    const bool select = rackMode() == 2;
    const bool releasesInheritedNotes = rt.inheritedOutput && nChains == 1;
    constexpr int16_t kInheritedRelease = -2;
    const int32_t selector = static_cast<int32_t>(std::lround(chainSelect() * 127.0f));

    // 1. Route the input in time order (a note-off before a note-on at the same sample): a
    //    note-on goes to every chain that takes it; its note-off follows it to the same chains,
    //    whatever changed in between — and a key struck again keeps the new note's route.
    int nPool = 0;
    auto pool = [&](const MidiEv& ev, int16_t chain) {
        if (nPool < kPoolEvents) {
            pool_[nPool] = Tagged{ev, chain, nPool};
            ++nPool;
        }
    };
    const int nEv = std::min(nIn, static_cast<int>(kMaxEvents));
    for (int i = 0; i < nEv; ++i) order_[i] = static_cast<uint16_t>(i);
    std::sort(order_, order_ + nEv, [in](uint16_t x, uint16_t y) {
        if (before(in[x], in[y])) return true;
        if (before(in[y], in[x])) return false;
        return x < y;
    });
    for (int k = 0; k < nEv; ++k) {
        const int i = order_[k];
        const MidiEv& ev = in[i];
        const int32_t p = std::clamp(ev.pitch, 0, 127);
        if (ev.on) {
            const int32_t v = std::clamp(static_cast<int32_t>(std::lround(ev.vel * 127.0f)), 0, 127);
            uint16_t mask = 0;
            for (int32_t c = 0; c < nChains; ++c) {
                const auto& z = *st->chains[static_cast<size_t>(c)].ctl;
                constexpr auto r = std::memory_order_relaxed;
                if (z.mute.load(r) || (anySolo && !z.solo.load(r))) continue;
                if (p < z.keyLo.load(r) || p > z.keyHi.load(r) || v < z.velLo.load(r) || v > z.velHi.load(r)) continue;
                if (select && (selector < z.selLo.load(r) || selector > z.selHi.load(r))) continue;
                mask |= static_cast<uint16_t>(1u << c);
            }
            rt.route[p] |= mask; // a second note-on before the note-off: one note-off ends both
            evMask_[i] = mask;
            if (mask == 0 && rackThru()) {
                rt.thru[p] = true;
                pool(ev, -1);
            }
        } else {
            // The note-off goes where its note-on went, even if the key comes back in this block.
            evMask_[i] = rt.route[p];
            if (!evMask_[i] && !rt.thru[p] && releasesInheritedNotes) evMask_[i] = 1;
            rt.route[p] = 0;
            if (rt.thru[p]) {
                rt.thru[p] = false;
                pool(ev, -1);
            }
        }
    }

    // 2. Each chain: its share of the input through its MIDI effects, then transpose and
    //    velocity scale on the way out.
    for (int32_t c = 0; c < nChains; ++c) {
        auto& chain = st->chains[static_cast<size_t>(c)];
        const uint16_t bit = static_cast<uint16_t>(1u << c);
        int n = 0;
        for (int k = 0; k < nEv; ++k)
            if (evMask_[order_[k]] & bit) bufA_[n++] = in[order_[k]];
        MidiEv* a = bufA_;
        MidiEv* b = bufB_;
        for (auto& d : chain.midiDevices) {
            if (!d) continue;
            int m = 0;
            rack_render::processMidi(*d, a, n, b, m, kMaxEvents, frames, beatStart, spb, playing, automation, offset);
            RoutingOutputScope::midi(d->outputActivity, m);
            std::swap(a, b);
            n = m;
        }
        const int32_t tr = chain.ctl->transpose.load(std::memory_order_relaxed);
        const float vs = chain.ctl->velScale.load(std::memory_order_relaxed);
        float activity = chain.ctl->meter.load(std::memory_order_relaxed) * 0.85f;
        for (int i = 0; i < n; ++i) {
            MidiEv ev = a[i];
            const int32_t src = std::clamp(ev.pitch, 0, 127);
            if (ev.on) {
                if (vs <= 0.0f) continue; // Volume at 0: this chain sends nothing
                const int32_t q = std::clamp(src + tr, 0, 127);
                if (rt.outPitch[c][src] >= 0) { // a retrigger: end the one it replaces
                    MidiEv off = ev;
                    off.on = false;
                    off.pitch = rt.outPitch[c][src];
                    pool(off, static_cast<int16_t>(c));
                }
                rt.outPitch[c][src] = static_cast<int8_t>(q);
                ev.pitch = q;
                ev.vel = std::clamp(ev.vel * vs, 1.0f / 127.0f, 1.0f);
                activity = 1.0f;
            } else {
                const int32_t q = rt.outPitch[c][src];
                if (q < 0) {
                    // The moved effect still owns this output pitch. Let the
                    // release through if there is no output owned by this rack.
                    if (releasesInheritedNotes) pool(ev, kInheritedRelease);
                    continue;
                }
                rt.outPitch[c][src] = -1;
                ev.pitch = q;
            }
            pool(ev, static_cast<int16_t>(c));
        }
        chain.ctl->meter.store(activity, std::memory_order_relaxed);
    }

    // 3. Merge in time order.
    std::sort(pool_, pool_ + nPool, [](const Tagged& x, const Tagged& y) {
        if (before(x.ev, y.ev)) return true;
        if (before(y.ev, x.ev)) return false;
        return x.seq < y.seq;
    });
    for (int i = 0; i < nPool; ++i) {
        const auto& tagged = pool_[i];
        if (tagged.chain != kInheritedRelease) {
            emitMerged(tagged.ev, out, nOut, maxOut);
        } else if (!rt.held[std::clamp(tagged.ev.pitch, 0, 127)] && nOut < maxOut) {
            out[nOut++] = tagged.ev;
        }
    }
}

void MidiRack::reset() {
    auto& rt = *rt_;
    std::memset(rt.route, 0, sizeof(rt.route));
    std::memset(rt.thru, 0, sizeof(rt.thru));
    std::memset(rt.held, 0, sizeof(rt.held));
    std::memset(rt.rawHeld, 0, sizeof(rt.rawHeld));
    rt.inheritedOutput = rt.resetInheritedOutput = false;
    rt.clearOut();
    RackState* st = live();
    if (!st) return;
    for (auto& c : st->chains)
        for (auto& d : c.midiDevices)
            if (d) d->reset();
}

void MidiRack::timeJump(double deltaBeats) {
    RackState* st = live();
    if (!st) return;
    for (auto& c : st->chains)
        for (auto& d : c.midiDevices)
            if (d) d->timeJump(deltaBeats);
}

bool MidiRack::isIdle() const {
    if (hasPendingRetire()) return false;
    const auto& rt = *rt_;
    for (uint8_t h : rt.held)
        if (h > 0) return false;
    for (uint8_t h : rt.rawHeld)
        if (h > 0) return false;
    RackState* st = live();
    if (!st) return true;
    for (const auto& c : st->chains)
        if (!chainMidiDevicesIdle(c)) return false;
    return true;
}

} // namespace nota::devices
