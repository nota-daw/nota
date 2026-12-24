// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// Receiver-owned MIDI books. Storage grows only on the authoring thread;
// all reconciliation and event methods below run on the audio thread.
#pragma once

#include "core/EnginePrelude.h"
#include "model/MidiNoteBook.h"

#include <array>
#include <atomic>
#include <bit>
#include <cstdint>
#include <limits>
#include <memory>

namespace nota::detail {

class MidiFanIn {
  public:
    static constexpr int kSources = 256;
    struct PitchExpression {
        uint32_t noteOrder = 0;
        uint8_t mask = 0;
        std::array<float, kExprDims> values{};
    };
    struct Owner {
        int32_t track = -1;
        uint64_t identity = 0;
        uint64_t epoch = 0;
        std::array<uint16_t, 128> notes{};
        std::array<PitchExpression, 128> expression{};
        std::array<float, kCtlCount> controls{};
        std::array<uint16_t, 6> channelPedals{}; // CC64-69, one bit per explicitly addressed channel
        std::array<uint64_t, kCtlCount> stamps{};
    };
    struct Sources {
        std::array<Owner, kSources> owners;
        MidiNoteBook heldCapture;
    };

    // One-time lazy publication, independent of graph versions. Never replace
    // or free this allocation while the owning LiveHeld can be rendered.
    void prepare() {
        if (sources_.load(std::memory_order_acquire)) return;
        storage_ = std::make_unique<Sources>();
        sources_.store(storage_.get(), std::memory_order_release);
    }
    Sources* sources() { return sources_.load(std::memory_order_acquire); }
    bool hasSources() {
        if (auto* s = sources())
            for (auto& o : s->owners)
                if (o.track >= 0) return true;
        return false;
    }
    float effectiveControl(int ctl) const { return effective_[ctl]; }
    bool pendingOutput() const { return pending_ || pendingChannelUps_; } // offs or controllers a full buffer held back
    bool pendingExpression() const { return (pendingPitches_[0] | pendingPitches_[1]) != 0; }
    void setMerged(bool enabled) { enabled_ = enabled; } // audio thread, from its graph snapshot
    Owner local;

    // Existing voice flush sites call this too. Keep allocated storage and the
    // authoring publication pointer intact; only audio-owned state is reset.
    void clear() {
        local = {};
        if (auto* s = sources())
            for (auto& owner : s->owners)
                if (owner.track >= 0) owner = {};
        totals_.fill(0);
        voices_.fill(0);
        pendingOff_.fill(0);
        effective_.fill(0);
        pendingControl_.fill(false);
        channelHolds_ = {};
        channelUps_ = {};
        pendingChannelUps_ = false;
        pending_ = false;
        serial_ = 0;
        enabled_ = false;
        expressionOwner_.fill(nullptr);
        pendingExpression_.fill(0);
        pendingPitches_.fill(0);
        noteOrder_ = 0;
    }

    template <class Note, class Control> void drain(Note&& note, Control&& control) {
        if (!pending_) return; // the usual block: nothing was held back by a full buffer
        bool left = false;
        for (int p = 0; p < 128; ++p) {
            while (pendingOff_[p]) {
                if (!note(p, false, 0.0f)) break;
                --pendingOff_[p];
            }
            left = left || pendingOff_[p];
        }
        for (int c = 0; c < kCtlCount; ++c) {
            if (pendingControl_[c] && control(c, effective_[c])) pendingControl_[c] = false;
            left = left || pendingControl_[c];
        }
        pending_ = left;
    }

    template <class Emit> void note(Owner& owner, int pitch, bool on, float velocity, Emit&& emit) {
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
            if (!own) owner.expression[pitch].mask = 0;
            owner.expression[pitch].noteOrder = ++noteOrder_;
            chooseExpressionOwner(pitch, &owner);
            ++voices_[pitch];
            ++own;
            ++totals_[pitch];
        } else {
            if (!own) {
                if (!merged) emit(pitch, false, velocity); // preserve ordinary track semantics
                return;
            }
            --own;
            --totals_[pitch];
            if (!own && expressionOwner_[pitch] == &owner) chooseExpressionOwner(pitch, mostRecentOwner(pitch));
            if (!merged || totals_[pitch] == 0) releaseVoices(pitch, velocity, !merged && totals_[pitch] > 0, emit);
        }
    }

    template <class Emit> void express(Owner& owner, int pitch, int dim, float value, Emit&& emit) {
        if (pitch < 0 || pitch >= 128 || dim < 0 || dim >= kExprDims) {
            emit(pitch, dim, value);
            return;
        }
        if (owner.notes[pitch]) {
            auto& state = owner.expression[pitch];
            state.values[dim] = value;
            state.mask |= uint8_t{1} << dim;
        }
        if (!enabled_ || (owner.notes[pitch] && expressionOwner_[pitch] == &owner)) {
            if (!emit(pitch, dim, value) && owner.notes[pitch]) markExpression(pitch, uint8_t{1} << dim);
        }
    }

    template <class Emit> void flushExpression(int pitch, Emit&& emit) {
        if (pitch < 0 || pitch >= 128 || !pendingExpression_[pitch]) return;
        auto* owner = expressionOwner_[pitch];
        if (!owner) {
            clearExpression(pitch);
            return;
        }
        const auto& state = owner->expression[pitch];
        for (int dim = 0; dim < kExprDims; ++dim) {
            const uint8_t bit = uint8_t{1} << dim;
            if ((pendingExpression_[pitch] & bit) &&
                emit(pitch, dim, state.mask & bit ? state.values[dim] : kExprNeutral[dim]))
                pendingExpression_[pitch] &= ~bit;
        }
        if (!pendingExpression_[pitch]) clearExpression(pitch);
    }

    template <class Emit> void flushExpressions(Emit&& emit) {
        for (size_t word = 0; word < pendingPitches_.size(); ++word)
            for (uint64_t bits = pendingPitches_[word]; bits; bits &= bits - 1)
                flushExpression(static_cast<int>(word * 64 + std::countr_zero(bits)), emit);
    }

    // A source can hold each addressed pedal once. An up reaches the receiver only
    // after the last holder on that channel lets go, including route removal.
    template <class Emit> void channelControl(Owner& owner, int ctl, int channel, float value, Emit&& emit) {
        if (ctl < 64 || ctl > 69 || channel < 1 || channel > 16) {
            emit();
            return;
        }
        const int p = ctl - 64, ch = channel - 1;
        const auto bit = static_cast<uint16_t>(1u << ch);
        auto& held = owner.channelPedals[p];
        auto& count = channelHolds_[p][ch];
        if (value >= 0.5f) {
            if (!emit()) return;
            if (!(held & bit)) ++count;
            held |= bit;
            channelUps_[p] &= ~bit;
        } else {
            if (held & bit) --count;
            held &= ~bit;
            if (!count && !emit()) {
                channelUps_[p] |= bit;
                pendingChannelUps_ = true;
            }
        }
    }

    template <class Emit> void drainChannelUps(Emit&& emit) {
        if (!pendingChannelUps_) return;
        for (int p = 0; p < 6; ++p) {
            auto& bits = channelUps_[p];
            while (bits) {
                const int ch = std::countr_zero(bits);
                if (!emit(p + 64, ch + 1)) return;
                bits &= bits - 1;
            }
        }
        pendingChannelUps_ = false;
    }

    template <class Emit> void control(Owner& owner, int ctl, float value, Emit&& emit) {
        if (ctl < 0 || ctl >= kCtlCount) return;
        owner.controls[ctl] = value;
        owner.stamps[ctl] = ++serial_;
        float next = value;
        if (ctl == kCtlSustain && enabled_) next = pedalDown() ? 1.0f : 0.0f;
        if (next != effective_[ctl] || !enabled_) {
            effective_[ctl] = next;
            pendingControl_[ctl] = !emit(ctl, next);
            pending_ = pending_ || pendingControl_[ctl];
        }
    }

    template <class Note, class Control> void remove(Owner& owner, Note&& note, Control&& control) {
        for (int p = 0; p < 128; ++p)
            if (owner.notes[p]) {
                totals_[p] -= owner.notes[p];
                owner.notes[p] = 0;
                if (expressionOwner_[p] == &owner) chooseExpressionOwner(p, mostRecentOwner(p));
                if (totals_[p] == 0) releaseVoices(p, 0, false, note);
            }
        for (int p = 0; p < 6; ++p)
            for (auto bits = owner.channelPedals[p]; bits; bits &= bits - 1) {
                const int ch = std::countr_zero(bits);
                if (--channelHolds_[p][ch] == 0) {
                    channelUps_[p] |= static_cast<uint16_t>(1u << ch);
                    pendingChannelUps_ = true;
                }
            }
        auto oldStamps = owner.stamps;
        owner = {};
        for (int c = 0; c < kCtlCount; ++c)
            if (oldStamps[c]) {
                float next = 0;
                uint64_t stamp = 0;
                auto inspect = [&](const Owner& o) {
                    if (o.stamps[c] > stamp) {
                        stamp = o.stamps[c];
                        next = o.controls[c];
                    }
                };
                inspect(local);
                if (auto* s = sources())
                    for (const auto& o : s->owners)
                        if (o.track >= 0) inspect(o);
                if (c == kCtlSustain && enabled_) next = pedalDown() ? 1.0f : 0.0f;
                if (next != effective_[c]) {
                    effective_[c] = next;
                    pendingControl_[c] = !control(c, next);
                    pending_ = pending_ || pendingControl_[c];
                }
            }
    }

  private:
    Owner* mostRecentOwner(int pitch) {
        if (!totals_[pitch]) return nullptr;
        auto* winner = local.notes[pitch] ? &local : nullptr;
        if (auto* storage = sources())
            for (auto& candidate : storage->owners)
                if (candidate.notes[pitch] &&
                    (!winner || candidate.expression[pitch].noteOrder > winner->expression[pitch].noteOrder))
                    winner = &candidate;
        return winner;
    }

    void markExpression(int pitch, uint8_t dimensions) {
        if (!dimensions) return;
        pendingExpression_[pitch] |= dimensions;
        pendingPitches_[pitch / 64] |= uint64_t{1} << (pitch % 64);
    }

    void clearExpression(int pitch) {
        pendingExpression_[pitch] = 0;
        pendingPitches_[pitch / 64] &= ~(uint64_t{1} << (pitch % 64));
    }

    // The instrument API addresses pitch, not a source/channel voice. Each
    // pitch uses the latest still-held owner, with its own stored expression.
    void chooseExpressionOwner(int pitch, Owner* next) {
        const auto* previous = expressionOwner_[pitch];
        expressionOwner_[pitch] = next;
        if (!next) {
            clearExpression(pitch);
            return;
        }
        if (enabled_ || (previous && previous != &local))
            markExpression(pitch, next->expression[pitch].mask | (previous ? previous->expression[pitch].mask : 0));
    }

    bool pedalDown() {
        if (local.stamps[kCtlSustain] && local.controls[kCtlSustain] >= 0.5f) return true;
        if (auto* s = sources())
            for (const auto& o : s->owners)
                if (o.track >= 0 && o.stamps[kCtlSustain] && o.controls[kCtlSustain] >= 0.5f) return true;
        return false;
    }
    template <class Emit> void releaseVoices(int p, float velocity, bool one, Emit&& emit) {
        uint32_t count = one ? std::min(voices_[p], 1u) : voices_[p];
        voices_[p] -= count;
        while (count) {
            if (!emit(p, false, velocity)) {
                pendingOff_[p] += count;
                pending_ = true;
                break;
            }
            --count;
        }
    }
    std::unique_ptr<Sources> storage_;
    std::atomic<Sources*> sources_{nullptr};
    std::array<uint32_t, 128> totals_{}, voices_{}, pendingOff_{};
    std::array<float, kCtlCount> effective_{};
    std::array<std::array<uint16_t, 16>, 6> channelHolds_{};
    std::array<uint16_t, 6> channelUps_{};
    bool pendingChannelUps_ = false;
    std::array<bool, kCtlCount> pendingControl_{};
    bool pending_ = false; // any pendingOff_ / pendingControl_ set: drain() has work
    std::array<Owner*, 128> expressionOwner_{};
    std::array<uint8_t, 128> pendingExpression_{};
    std::array<uint64_t, 2> pendingPitches_{};
    uint32_t noteOrder_ = 0;
    uint64_t serial_ = 0;
    bool enabled_ = false;
};

} // namespace nota::detail
