// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// EngineRuntime free types: lock-free queue payloads/aliases, undo
// model and control events shared between the EngineRuntime core, ABI layer and
// audio/MIDI threads.

#pragma once

#include "core/EnginePrelude.h"

#include "model/Graph.h"
#include <nota/dsp/MidiTypes.h>

#include <cstdint>
#include <memory>
#include <type_traits>
#include <utility>
#include <vector>

namespace nota::detail {

// trackId -1 = ordinary live input (armed / audition tracks); >= 0 = addressed to that
// one track whatever its arm state (a Nota Remote phone playing its own track).
// expr ≥ 0 makes it a per-note expression (an ExprDim, NoteExpression.h) carrying its value
// in `velocity`; pitch −1 then addresses the whole instrument.
struct MidiEvent {
    bool on;
    int32_t pitch;
    float velocity;
    int32_t trackId = -1;
    int32_t expr = -1;
    // Where it came from (specs/086): a hardware MIDI source index and its channel (0-15);
    // -1 = computer keyboard, gamepad, Nota Remote or the UI — those reach "All inputs" only.
    int8_t source = -1;
    int8_t channel = 0;
    int8_t outputChannel = 0; // 1-16 for targeted CC, zero keeps instrument routing.
};
using MidiQueue = SpscRingBuffer<MidiEvent, 1024>;

// Recorded note (audio -> message), lock-free up-queue. startBeat is absolute.
// pass: the loop pass of the take the note started in (0 without a loop; a note held across
// the loop seam is split, its continuation starting the next pass) — loop record mode (#29).
struct RecordedNote {
    int32_t pitch;
    double startBeat;
    double lengthBeats;
    float velocity;
    int32_t pass = 0;
    uint32_t epoch = 0;       // take attempt it belongs to (specs/078): stamped by the audio thread
    int32_t lane = 0;         // the MIDI take lane (track) it records into (specs/086)
    uint64_t routedToken = 0; // simultaneous routed notes may share the pitch and onset
};
using RecordedQueue = SpscRingBuffer<RecordedNote, 1024>;
// A recorded note's expression sample (audio -> message): the note is identified by its pitch
// and start (as its RecordedNote will carry them), `beat` is the offset from that start.
struct RecordedExpr {
    int32_t pitch;
    double startBeat;
    int32_t dim;
    float beat;
    float value;
    uint32_t epoch = 0; // take attempt (specs/078)
    int32_t lane = 0;   // MIDI take lane (specs/086)
    uint64_t routedToken = 0;
};
using RecordedExprQueue = SpscRingBuffer<RecordedExpr, 1u << 14>;
// A recorded controller sample (audio -> message): at an absolute beat of the take (a Session
// take: loop-local), in loop pass `pass`. ctl -1 is a pass-end marker at `beat` (the loop end):
// controllers still being replaced over a range stop there (specs/020, FR-021).
struct RecordedCtl {
    int32_t ctl;
    double beat;
    float value;
    int32_t pass;
    uint32_t epoch = 0; // take attempt (specs/078)
    int32_t lane = 0;   // MIDI take lane (specs/086)
};
using RecordedCtlQueue = SpscRingBuffer<RecordedCtl, 1u << 14>;
// A clip note's expression at a sample offset of the block (the render pass replays these).
// Trivially default-constructible on purpose, like dsp::MidiEv: the render loop keeps
// kMaxBlockExpr-entry arrays of these on the stack for every track every block.
struct ExprEv {
    ExprEv() = default;
    constexpr ExprEv(
        int32_t offset, int32_t key, int32_t dimension, float v, dsp::NoteRoute routing = {}, int8_t channel = 0)
        : off(offset), pitch(key), dim(dimension), value(v), route(routing), outputChannel(channel) {}
    int32_t off;
    int32_t pitch;
    int32_t dim;
    float value;
    dsp::NoteRoute route;
    int8_t outputChannel; // 1-16 for targeted CC, zero keeps instrument routing.
};
static_assert(std::is_trivially_default_constructible_v<ExprEv>);

// Captured input frame (input thread -> message), lock-free up-queue (M4-3).
struct InputFrame {
    float l;
    float r;
};
using InputQueue = SpscRingBuffer<InputFrame, 1u << 17>;   // ~3 s at 44.1 kHz — headroom for UI-thread drain stalls
using MonitorQueue = SpscRingBuffer<InputFrame, 1u << 14>; // input thread -> audio thread (live monitoring)

// Incoming MIDI control event surfaced to the UI for MIDI-learn (MIDI thread ->
// message thread, lock-free up-queue). kind: 0 = control-change, 1 = note-on.
// For CC, number is the controller and value its 0..127 data; for notes, number
// is the pitch and value the velocity. The engine still routes notes to instruments.
struct ControlEvent {
    int32_t kind;
    int32_t channel;
    int32_t number;
    int32_t value;
};

// Value undo (specs/009, specs/016): volume / pan / master volume live in atomics outside the
// graph, and device parameters live in Device objects that cloned tracks share — restoring
// an older graph restores neither. Their undo steps carry values instead of a snapshot. They
// share one history with the structural snapshots (UndoEntry), which keeps the order of all
// edits. Send levels live in the same atomics and have steps of their own (specs/166). Parameter
// kinds address (track, device index, parameter index): DeviceParam an audio
// effect, MidiDeviceParam a MIDI effect, PluginParam a normalized hosted-plugin / built-in
// instrument parameter (deviceIndex -1 = the instrument).
enum class MixKind : int32_t {
    TrackVolume = 0,
    TrackPan = 1,
    MasterVolume = 2,
    DeviceParam = 3,
    MidiDeviceParam = 4,
    PluginParam = 5,
    PresetTag = 6,   // a device's preset tag (specs/048): deviceIndex as above, paramIndex = the surface
    DeviceNotes = 7, // an EQ-8's band labels and notes (specs/049): the value indexes EngineRuntime::noteStates_
    TrackSend = 8,   // deviceIndex = the return's track id (specs/166); beginMixGesture takes the bus
    InstrumentEdit =
        9, // a track instrument's edit state (Instrument::editState): the value indexes EngineRuntime::noteStates_
    // A rack chain instrument's whole state (params too, which have no undo target of their own
    // there): the value indexes EngineRuntime::noteStates_; deviceIndex the rack, paramIndex the chain.
    InstrumentState = 10,
    ModulatorParam = 11, // a CV node's field (specs/164): deviceIndex = the modulator's id, paramIndex = the ModField
    // A control of one chain of the track's rack, a Drum Rack's pad (specs/167): deviceIndex = the chain's uid
    // (beginMixGesture takes its place), paramIndex = a PadControl, or a parameter of its instrument from 0.
    PadParam = 12,
    CableDepth = 13, // deviceIndex = the cable's number
};
enum class PadControl : int32_t { Gain = -2, Pan = -3, Tune = -4, Decay = -5 };
struct MixTarget {
    MixKind kind;
    int32_t trackId; // trackId ignored for MasterVolume
    int32_t deviceIndex = -1;
    int32_t paramIndex = -1; // parameter kinds only
};
struct MixChange {
    MixKind kind;
    int32_t trackId;
    float before;
    float after;
    int32_t deviceIndex = -1;
    int32_t paramIndex = -1; // parameter kinds only
};
struct RoutingSendChange {
    int32_t sourceId, returnId; // stable track identities within this project's history, not bus slots
    float before, after;
};
struct UndoEntry {
    std::shared_ptr<Graph> graph; // the state to restore; null for a mix-only step
    std::vector<MixChange> mix;   // empty for a structural step; one change per target
    bool take = false;            // a take's own checkpoint (specs/078): a retry drops its graph
    bool wasTake = false;         // was one, until part of the take was kept (a track disarmed)
    std::vector<RoutingSendChange> routingSends;
    // Connectivity at checkpoint time, kept separately from undo-free live levels.
    std::vector<std::pair<int32_t, int32_t>> routingSendSnapshot;
    bool hasRoutingSendSnapshot = false;
};
struct OpenMixGesture {
    int32_t handle;
    std::vector<MixChange> targets;
    uint64_t pushCountAtBegin;
    size_t stackSizeAtBegin;
};
using ControlEventQueue = SpscRingBuffer<ControlEvent, 1024>;

} // namespace nota::detail
