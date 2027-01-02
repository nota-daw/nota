// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// CV modulation (Phase 3, Modular editor). A Modulator is a modulation *source*
// living on a track (Phase 3 ships the LFO); a CvLink wires one to a built-in
// device parameter on the same track with a signed depth and a combine mode.
//
// Settings are atomics so the UI can tweak rate/depth/etc. without republishing the graph
// (like device params); shapes, patterns, tables and curves are immutable and replaced with the
// snapshot. What a modulator or cable remembers between control steps lives in a running state
// that every snapshot of it shares (specs/170).

#pragma once

#include "automation/ModFields.h"
#include "automation/ModShape.h"
#include "nota/engine/ModulationTypes.h"

#include <array>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <limits>
#include <memory>
#include <optional>

namespace nota::detail {

// LFO, envelope follower (AR, follows audio level), MIDI→CV (velocity/gate/note),
// and ADSR (gated by MIDI notes). Env / MIDI / ADSR output the smoothed `envValue`.
// LFO, Random (a new value each step) and Steps (a pattern) share one cycle (specs/170).
// Macro (kind 4): a manual knob; output = its `depth` value. Math (kind 5): two CV
// inputs (other modulators) combined by an op.
// Scope (kind 6): a monitor — samples a CV input into a rolling history buffer for
// the UI to draw; passes the input through as its output.
enum class ModulatorKind : int32_t {
    LFO = 0,
    EnvFollower = 1,
    MidiToCv = 2,
    Adsr = 3,
    Macro = 4,
    Math = 5,
    Scope = 6,
    Random = 7,
    Steps = 8
};
inline constexpr int32_t kModulatorKinds = 9;
enum class ModRetrigger : int32_t { Off = 0, Note = 1, NoteRandom = 2, Song = 3 };
enum class StepMode : int32_t { Hold = 0, Gate = 1, Trigger = 2 };

// Scope history (specs/047): one (value, time step) pair per audio block. 8192 blocks hold
// the longest 8 s window down to 64-frame blocks at 48 kHz.
inline constexpr int kScopeLen = 8192;
struct ScopeSample {
    float value;
    float deltaSeconds;
};
static_assert(std::atomic<ScopeSample>::is_always_lock_free);

struct ScopeHistory {
    std::atomic<ScopeSample> samples[kScopeLen]{};
    std::atomic<int64_t> write{0}; // entries written so far (audio thread)
};
enum class CvMode : int32_t { Add = 0, Multiply = 1, Override = 2 };
enum class MathOp : int32_t { Add = 0, Subtract = 1, Multiply = 2, Invert = 3, Scale = 4, Min = 5, Max = 6 };

// What an automation lane may drive on a node, over the range of the node's own control (specs/164).
// Empty for a field that only shows, wires or picks the clock.
struct ModFieldRange {
    float min = 0.0f, max = 1.0f;
};
std::optional<ModFieldRange> modulatorFieldRange(ModulatorKind kind, ModField field);

// Process-local identities survive structural copies/undo. The owning track's
// boundary identity distinguishes duplication/reset; never serialize these ids.
inline uint64_t nextModulationIdentity() {
    static std::atomic<uint64_t> next{1};
    return next.fetch_add(1, std::memory_order_relaxed);
}

// What a modulator remembers between control steps. Only the render writes it; the atomics are what
// the UI reads too.
struct ModulatorState {
    std::atomic<uint64_t> moved{0}; // one bit for each field cables drive
    uint64_t nextMoved = 0;
    bool ratePushed = false; // a cable that is not silent drives the rate
    std::array<std::atomic<float>, kModFieldCount> live{};
    std::atomic<float> out{0.0f};
    std::atomic<double> place{0.0}; // cycles so far, Phase included
    std::atomic<bool> ran{false};

    // The cycles at this step when a lane drives the rate (specs/164); NaN: its own clock.
    std::atomic<double> laneCycles{std::numeric_limits<double>::quiet_NaN()};
    double laneOffset = 0.0; // how far cables have moved the cycle off the lane; until the song starts again

    std::array<float, kModFieldCount> next{};
    // cycles = anchor + (position - anchorAt) * rate, or / rate when synced: unchanged, a plain
    // function of the position; re-anchored when the rate changes, so the cycle carries on.
    double anchor = 0.0, anchorAt = 0.0, beat = 0.0, time = 0.0;
    float rate = 0.0f;
    bool synced = false;
    double cycles = 0.0;                // when it does not follow the song
    std::atomic<int64_t> firstStep{0};  // added to the step number, so each retrigger brings new random values
    std::atomic<int64_t> glideStep{-1}; // the step that glides from glideFrom, not from the step before it
    std::atomic<float> glideFrom{0.0f};
    float raw = 0.0f;
    uint32_t hits = 0;
    int32_t notes = 0;
    LfoSmoothed smoothed;
};

struct CableState {
    std::atomic<bool> moved{false};
    std::atomic<bool> pushed{false}; // a cable that is not silent drives the depth
    std::atomic<float> depth{0.0f}, source{0.0f};
    float next = 0.0f;
    bool nextMoved = false;
};

struct Modulator {
    uint64_t identity = nextModulationIdentity();
    int32_t id = 0;
    ModulatorKind kind = ModulatorKind::LFO;
    mutable std::atomic<int32_t> waveform{0};       // 0 sine · 1 tri · 2 saw · 3 square · 4 random (S&H)
    mutable std::atomic<int32_t> tempoSync{1};      // 1 = beats/cycle, 0 = free Hz
    mutable std::atomic<float> rateHz{1.0f};        // free-run rate
    mutable std::atomic<float> rateSyncBeats{0.5f}; // beats per cycle when synced (0.5 = 1/8)
    mutable std::atomic<float> depth{1.0f};         // 0..1 output amplitude (Math: gain 0..2)
    mutable std::atomic<float> phase01{0.0f};       // 0..1 phase offset
    mutable std::atomic<float> attackMs{10.0f};     // env follower / ADSR rise time
    mutable std::atomic<float> releaseMs{120.0f};   // env follower / ADSR fall time
    mutable std::atomic<float> decayMs{200.0f};     // ADSR decay time
    mutable std::atomic<float> sustain{0.7f};       // ADSR sustain level 0..1
    mutable std::atomic<float> envValue{0.0f};      // runtime: current envelope 0..1
    mutable std::atomic<int32_t> adsrStage{0};      // runtime: 0 idle, 1 A, 2 D, 3 S, 4 R
    mutable std::atomic<int32_t> prevGate{0};       // runtime: last gate (edge detection)
    mutable std::atomic<int32_t> inputA{-1};        // Math: source modulator ids
    mutable std::atomic<int32_t> inputB{-1};
    mutable std::atomic<float> mathOffset{0.0f};       // Math: Scale offset
    mutable std::atomic<float> outValue{0.0f};         // runtime: this block's output (read by links + Math)
    mutable std::atomic<float> scopeWindowMs{1000.0f}; // Scope view settings (UI-only, saved)
    mutable std::atomic<int32_t> scopeSync{0};
    mutable std::atomic<float> scopeWindowBeats{4.0f};
    mutable std::atomic<int32_t> scopeZoom{1};
    mutable std::atomic<int32_t> scopeTrigger{0};
    mutable std::atomic<float> scopeHeight{76.0f};
    // Scope: rolling history, allocated on the message thread for Scope nodes only and
    // shared by the track's snapshot copies (so the trace survives a republish). The
    // audio thread only writes into it.
    std::shared_ptr<ScopeHistory> scope;
    mutable std::array<std::atomic<float>, kModFieldCount - kFirstCycleField> cycle; // fields 19 and up
    std::shared_ptr<const engine::ModulatorShape> shape;                             // null: the plain one
    engine::ModulatorTable table;
    std::shared_ptr<ModulatorState> state;

    void pushScope(float v, float dt) const {
        if (!scope) return;
        const int64_t w = scope->write.load(std::memory_order_relaxed);
        scope->samples[w & (kScopeLen - 1)].store({v, dt}, std::memory_order_release);
        scope->write.store(w + 1, std::memory_order_release);
    }
    // Copy the newest entries oldest→newest into `values` (and `dts` when non-null);
    // returns the count written (at most cap, and at most what has been recorded).
    int32_t readScope(float* values, float* dts, int32_t cap) const;

    bool cycles() const {
        return kind == ModulatorKind::LFO || kind == ModulatorKind::Random || kind == ModulatorKind::Steps;
    }
    const engine::ModulatorShape& shapeData() const { return shape ? *shape : plainShape(); }
    void startAs(ModulatorKind k); // the settings a new one of this kind has
    void detach();                 // a copy that shares nothing with what it was copied from
    bool synced() const { return tempoSync.load(std::memory_order_relaxed) != 0; }
    // A field as its cables move it, or its own value.
    float live(ModField f) const {
        const auto i = static_cast<size_t>(f);
        return state->moved.load(std::memory_order_relaxed) >> i & 1 ? state->live[i].load(std::memory_order_relaxed)
                                                                     : get(f);
    }
    float rate() const;                           // Hz, or beats when synced
    void outputRange(float& lo, float& hi) const; // what the output can reach
    LfoShape lfoShape(bool moving) const;         // moving: with what cables do to it

    Modulator();
    Modulator(const Modulator& o) { *this = o; }
    Modulator& operator=(const Modulator& o);

    float get(ModField f) const;
    void set(ModField f, float v) const;
    engine::ModulatorSettings settings() const;
    void applySettings(const engine::ModulatorSettings& settings) const;

    // Math: combine two input values by the op (op = waveform field, gain = depth field).
    float mathEval(float a, float b) const;

    // Envelope follower: smooth the source level toward `envValue` with attack/release
    // (called once per audio block from the engine; `dt` = block seconds).
    void updateEnv(float level, double dt) const;

    // ADSR: a gated A/D/S/R envelope. `gate` = a note is held; on its rising edge the
    // envelope attacks, on its falling edge it releases. Exponential stage approaches.
    void updateAdsr(bool gate, double dt) const;

    // Env / MIDI→CV / ADSR: unipolar envValue*depth. Macro: its knob. The rest: what the last
    // control step left.
    float output() const;
};

// CV source kind for a link: a modulator, or another parameter's value (param → param
// cross-automation). Param sources live on the link's owner track (same-track for now).
enum class CvSourceKind : int32_t { Modulator = 0, Param = 1 };
// What the link modulates: a built-in insert-effect param, the instrument (plugin
// param, targetDevice = -1), a MIDI-FX param (targetDevice = chain index), a modulator's field
// (targetDevice = its id, targetParam = ModField) or a cable's depth (targetDevice = its number).
enum class CvTargetKind : int32_t { Device = 0, Instrument = 1, MidiFx = 2, Modulator = 3, Cable = 4 };
constexpr bool isInnerTarget(int32_t kind) {
    return kind >= static_cast<int32_t>(CvTargetKind::Modulator);
}

struct CvLink {
    uint64_t identity = nextModulationIdentity();
    int32_t number = 0;        // the track's name for it: saved, and what a cable into it points at
    int32_t sourceKind = 0;    // CvSourceKind
    int32_t sourceModId = 0;   // Modulator source
    int32_t sourceDevice = -1; // Param source: device + param on the owner track
    int32_t sourceParam = -1;
    int32_t targetKind = 0;    // CvTargetKind
    int32_t targetTrack = -1;  // target track id (-1 = the owner track)
    int32_t targetDevice = -1; // insert-effect / MIDI-FX index on the target track
    int32_t targetParam = -1;
    // A source or target grouped into a rack (specs/044): sourceDevice / targetDevice is then
    // the rack's address on its track (ParamPath host) and these name the chain child; the
    // kinds keep naming the child's param surface. 0 = track level as before.
    uint64_t sourceOuterUid = 0, targetOuterUid = 0; // supported Drum Rack inside an Instrument Rack chain
    uint64_t sourceChainUid = 0;
    int32_t sourceSlot = -1;
    uint64_t targetChainUid = 0;
    int32_t targetSlot = -1;
    mutable std::atomic<float> depth{1.0f}; // -1..1
    mutable std::atomic<int32_t> mode{0};   // CvMode
    // The target param's *base* value (the centre the modulation swings around). The
    // device atomic holds the live modulated value; the UI edits this base instead.
    mutable std::atomic<float> base{0.0f};
    std::shared_ptr<const engine::CvCurve> curve; // null: linear
    std::shared_ptr<CableState> state;

    void detach();
    float liveDepth() const {
        return (state->moved.load(std::memory_order_relaxed) ? state->depth : depth).load(std::memory_order_relaxed);
    }

    CvLink();
    CvLink(const CvLink& o) { *this = o; }
    CvLink& operator=(const CvLink& o);
};

} // namespace nota::detail
