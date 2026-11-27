// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Receiver-owned MIDI books. Storage grows only on the authoring thread;
// all reconciliation and event methods below run on the audio thread.
#pragma once

#include "MidiController.h"
#include "MidiNoteBook.h"
#include <array>
#include <atomic>
#include <cstdint>
#include <limits>
#include <memory>

namespace nota {

class MidiFanIn {
public:
    static constexpr int kSources = 256;
    struct Owner {
        int32_t track = -1;
        uint64_t identity = 0;
        uint64_t epoch = 0;
        std::array<uint16_t, 128> notes{};
        std::array<float, kCtlCount> controls{};
        std::array<uint64_t, kCtlCount> stamps{};
    };
    struct Sources { std::array<Owner, kSources> owners; MidiNoteBook heldCapture; };

    // One-time lazy publication, independent of graph versions. Never replace
    // or free this allocation while the owning LiveHeld can be rendered.
    void prepare() {
        if (sources_.load(std::memory_order_acquire)) return;
        storage_ = std::make_unique<Sources>();
        sources_.store(storage_.get(), std::memory_order_release);
    }
    Sources* sources() { return sources_.load(std::memory_order_acquire); }
    bool hasSources() {
        if (auto* s = sources()) for (auto& o : s->owners) if (o.track >= 0) return true;
        return false;
    }
    float effectiveControl(int ctl) const { return effective_[ctl]; }
    void setMerged(bool enabled) { enabled_ = enabled; } // audio thread, from its graph snapshot
    Owner local;

    // Existing voice flush sites call this too. Keep allocated storage and the
    // authoring publication pointer intact; only audio-owned state is reset.
    void clear() {
        local = {};
        if (auto* s = sources()) for (auto& owner : s->owners) if (owner.track >= 0) owner = {};
        totals_.fill(0); voices_.fill(0); pendingOff_.fill(0);
        effective_.fill(0); pendingControl_.fill(false); serial_ = 0; enabled_ = false;
    }

    template <class Note, class Control>
    void drain(Note&& note, Control&& control) {
        for (int p = 0; p < 128; ++p) while (pendingOff_[p]) {
            if (!note(p, false, 0.0f)) break;
            --pendingOff_[p];
        }
        for (int c = 0; c < kCtlCount; ++c)
            if (pendingControl_[c] && control(c, effective_[c])) pendingControl_[c] = false;
    }

    template <class Emit>
    void note(Owner& owner, int pitch, bool on, float velocity, Emit&& emit) {
        if (pitch < 0 || pitch >= 128) return;
        auto& own = owner.notes[pitch];
        const bool merged = enabled_;
        if (on) {
            while (pendingOff_[pitch]) {
                if (!emit(pitch, false, 0.0f)) return;
                --pendingOff_[pitch];
            }
            if (own == std::numeric_limits<uint16_t>::max()) return;
            // Do not claim an event dropped by the bounded destination buffer.
            // Keep every source's articulation/velocity. The final key owner
            // releases all emitted voices, including hosts with per-on voices.
            if (!emit(pitch, true, velocity)) return;
            ++voices_[pitch];
            ++own; ++totals_[pitch];
        } else {
            if (!own) {
                if (!merged) emit(pitch, false, velocity); // preserve ordinary track semantics
                return;
            }
            --own; --totals_[pitch];
            if (!merged || totals_[pitch] == 0) releaseVoices(pitch, velocity, !merged && totals_[pitch] > 0, emit);
        }
    }

    template <class Emit>
    void control(Owner& owner, int ctl, float value, Emit&& emit) {
        if (ctl < 0 || ctl >= kCtlCount) return;
        owner.controls[ctl] = value;
        owner.stamps[ctl] = ++serial_;
        float next = value;
        if (ctl == kCtlSustain && enabled_) next = pedalDown() ? 1.0f : 0.0f;
        if (next != effective_[ctl] || !enabled_) {
            effective_[ctl] = next;
            pendingControl_[ctl] = !emit(ctl, next);
        }
    }

    template <class Note, class Control>
    void remove(Owner& owner, Note&& note, Control&& control) {
        for (int p = 0; p < 128; ++p) if (owner.notes[p]) {
            totals_[p] -= owner.notes[p]; owner.notes[p] = 0;
            if (totals_[p] == 0) releaseVoices(p, 0, false, note);
        }
        auto oldStamps = owner.stamps;
        owner = {};
        for (int c = 0; c < kCtlCount; ++c) if (oldStamps[c]) {
            float next = 0;
            uint64_t stamp = 0;
            auto inspect = [&](const Owner& o) {
                if (o.stamps[c] > stamp) { stamp = o.stamps[c]; next = o.controls[c]; }
            };
            inspect(local);
            if (auto* s = sources()) for (const auto& o : s->owners) if (o.track >= 0) inspect(o);
            if (c == kCtlSustain && enabled_) next = pedalDown() ? 1.0f : 0.0f;
            if (next != effective_[c]) { effective_[c] = next; pendingControl_[c] = !control(c, next); }
        }
    }

private:
    bool pedalDown() {
        if (local.stamps[kCtlSustain] && local.controls[kCtlSustain] >= 0.5f) return true;
        if (auto* s = sources()) for (const auto& o : s->owners)
            if (o.track >= 0 && o.stamps[kCtlSustain] && o.controls[kCtlSustain] >= 0.5f) return true;
        return false;
    }
    template <class Emit>
    void releaseVoices(int p, float velocity, bool one, Emit&& emit) {
        uint32_t count = one ? std::min(voices_[p], 1u) : voices_[p];
        voices_[p] -= count;
        while (count) {
            if (!emit(p, false, velocity)) { pendingOff_[p] += count; break; }
            --count;
        }
    }
    std::unique_ptr<Sources> storage_;
    std::atomic<Sources*> sources_{nullptr};
    std::array<uint32_t, 128> totals_{}, voices_{}, pendingOff_{};
    std::array<float, kCtlCount> effective_{};
    std::array<bool, kCtlCount> pendingControl_{};
    uint64_t serial_ = 0;
    bool enabled_ = false;
};

} // namespace nota
