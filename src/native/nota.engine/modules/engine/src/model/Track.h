// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Audio track + clip model (M1). A Track is a stable object referenced by id;
// its mix parameters are atomics written by the UI thread and read by the audio
// thread. Its clip list is immutable once published in a graph snapshot
// (structural edits build a new snapshot — see Graph.h / AR-5).

#pragma once

#include "core/EnginePrelude.h"

#include "model/ArticulationTable.h"
#include "model/ArticulationSchedule.h"
#include "nota/dsp/primitives/CompensationDelay.h"
#include "model/MidiClip.h"
#include "automation/Modulation.h"
#include "session/SessionPlayer.h"
#include "model/TrackContent.h"
#include "nota/io/audio/AudioIoTypes.h" // kMaxInputChannels
#include "model/MidiInputFilter.h"
#include "model/MidiFanIn.h"
#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <memory>
#include <optional>
#include <utility>
#include <string>
#include <vector>

namespace nota::dsp {
struct AraVersion;
}

namespace nota::detail {

using io::audio::kMaxInputChannels;

class TimelineIndex;

// Per-clip ADSR amplitude shape for audio clips, in PLAYED time (clip-local beats, so it
// follows trims/reverse the way the ear hears the clip). Attack ramps 0→1 from the clip
// start when a decay follows, and straight to the sustain level when decay is 0, so a
// split that cleared the decay does not click. Decay falls 1→sustain, sustain holds, and
// release fades to 0 over the last `release` beats before the clip end. The release
// multiplies the ADS stage, so on a clip shorter than A+D+R the stages overlap smoothly
// instead of jumping. The default
// (0, 0, 1, 0) is the identity: the sample plays its full length at full level.
struct ClipAdsr {
    double attack = 0.0;  // beats
    double decay = 0.0;   // beats
    float sustain = 1.0f; // 0..1 linear gain
    double release = 0.0; // beats
    // How far each stage bends, -1..1: the shape of an automation segment's curve (positive
    // reaches the stage's end level sooner). 0 is a straight line.
    float attackCurve = 0.0f, decayCurve = 0.0f, releaseCurve = 0.0f;

    // Values in range, and no curve left on a stage without length.
    ClipAdsr sanitized() const;
    bool isIdentity() const { return attack <= 0.0 && decay <= 0.0 && sustain >= 1.0f && release <= 0.0; }

    // Gain at clip-local beat `t` of a clip `len` beats long.
    float gainAt(double t, double len) const;
};

// A placed audio clip. `startBeat` is the musical anchor on the timeline; the
// audio itself plays at its natural rate (no time-stretch in MVP — AR/Non-Goal).
struct AudioClip {
    std::shared_ptr<SampleBuffer> sample;
    uint64_t sourceId = 0;           // project-scoped link group, independent of the sample buffer
    std::string name;                // user-facing clip name (empty = default)
    double startBeat = 0.0;          // timeline position (beats)
    double sourceOffsetFrames = 0.0; // start offset into the sample
    int64_t lengthFrames = 0;        // clip length in *source* frames (0 = whole sample)
    bool active = true;              // clip deactivate (key 0): false = stays but silent
    float gain = 1.0f;
    float pitchSemitones = 0.0f; // varispeed transpose (no warp): also scales duration
    // Reverse (non-destructive): the played region is read back-to-front. The source and
    // the warp cache stay in file order — only the read direction flips — so toggling it
    // is free (no re-decode, no cache rebuild) and it composes with gain/pitch/warp.
    // Trims, splits and range carves mirror so the audible head/tail follow the edit.
    bool reversed = false;
    // Warp (time-stretch to tempo). When enabled, `warpCache` (below) holds the played
    // window pre-stretched at the current tempo/device rate and the audio thread copies
    // it straight (pitch baked in). Rebuilt on tempo/pitch/mode/marker/window/SR change.
    // Off => varispeed via pitchSemitones (above).
    bool warpEnabled = false;
    WarpMode warpMode = WarpMode::Complex;
    double warpBeats = 0.0; // full warped material length (beats) = last marker's beat
    // source↔beat anchors (≥2 when warped). The clip's copies share them until one is written, so
    // that an edit doesn't allocate them again for every clip of the track.
    CowSlice<WarpMarker> warpMarkers;
    // Warp off keeps the markers (#310) so turning it back on restores them. They stay valid
    // only for the unwarped region they were made for: a split or trim with warp off moves
    // the region, and re-enabling then seeds fresh markers instead. -1 = no off-state stamp.
    double warpOffRegionOffset = -1.0;
    int64_t warpOffRegionLength = -1;
    // Played sub-window of the warp (trim). Beats within [0, warpBeats];
    // the clip plays [warpPlayStart, warpPlayEndEff()] placed at startBeat. 0/0 => whole
    // warp (default, back-compat). Trimming leaves warpBeats/markers untouched.
    double warpPlayStart = 0.0;
    double warpPlayEnd = 0.0; // 0 = to warpBeats
    // Offline stretch cache: the played window pre-rendered to a
    // device-rate buffer on the authoring thread. The audio thread copies straight
    // from it — no realtime stretcher, no per-clip-start priming spike. Immutable +
    // shared across snapshots; rebuilt on tempo/pitch/mode/marker/window/SR change.
    // Null when warp is off (or while a rebuild is pending).
    std::shared_ptr<const WarpCache> warpCache;
    // Tempo-map stretch (specs/086): one pointer so an unmapped clip stays small to copy.
    struct TempoWarp {
        std::shared_ptr<const WarpCache> cache;
        std::shared_ptr<const class TempoMap> map; // the map it was built for (identity)
        double startBeat = -1.0;                   // the clip start it was built for
        bool reversed = false;                     // direction was baked before mapped stretching
    };
    std::shared_ptr<const TempoWarp> tempoWarp;
    // The tempo was just taken over by hand (specs/146) and the flat stretch is still being
    // built: the mapped one plays on until it lands, off the new tempo but not silent.
    bool playsMappedStretch() const { return !warpCache && tempoWarp; }
    const WarpCache* tempoWarpCache() const { return tempoWarp ? tempoWarp->cache.get() : nullptr; }
    // Time mapping keeps the clip's prior playback timebase while changing its
    // position on the musical ruler. A null map represents the original flat tempo.
    struct RetainedTiming {
        std::shared_ptr<const class TempoMap> map;
        double originalStartBeat;
        double flatBpm;
        double startSeconds;
        double endSeconds;
        const SampleBuffer* sample;
        double sourceOffsetFrames;
        int64_t lengthFrames;
        float pitchSemitones;
        bool warpEnabled;
        double warpPlayStart, warpPlayEnd, warpBeats;
        std::vector<WarpMarker> markers;
    };
    std::shared_ptr<const RetainedTiming> retainedTiming;
    double retainedStartBeat = 0.0;
    std::shared_ptr<const RetainedTiming> captureTiming(std::shared_ptr<const class TempoMap> map,
        double originalStartBeat, double flatBpm, double startSeconds, double endSeconds) const {
        return std::make_shared<const RetainedTiming>(RetainedTiming{std::move(map), originalStartBeat, flatBpm,
            startSeconds, endSeconds, sample.get(), sourceOffsetFrames, lengthFrames, pitchSemitones, warpEnabled,
            warpPlayStart, warpPlayEnd, warpBeats, warpMarkers.read()});
    }
    bool retainedGeometryChanged() const {
        const auto* t = retainedTiming.get();
        return t && (retainedStartBeat != startBeat || t->sample != sample.get() ||
                        t->sourceOffsetFrames != sourceOffsetFrames || t->lengthFrames != lengthFrames ||
                        t->pitchSemitones != pitchSemitones || t->warpEnabled != warpEnabled ||
                        t->warpPlayStart != warpPlayStart || t->warpPlayEnd != warpPlayEnd ||
                        t->warpBeats != warpBeats || t->markers != warpMarkers.read());
    }
    const std::shared_ptr<const class TempoMap>& warpTimingMap(
        const std::shared_ptr<const class TempoMap>& projectMap) const {
        return retainedTiming ? retainedTiming->map : projectMap;
    }
    double warpTimingStart() const { return retainedTiming ? retainedTiming->originalStartBeat : loopAnchor(); }
    double warpTimingSamplesPerBeat(double projectSpb, double sampleRate) const {
        return retainedTiming ? sampleRate * 60.0 / retainedTiming->flatBpm : projectSpb;
    }
    // Clip volume envelope (M9 follow-up): breakpoints in clip-local beats, value
    // 0..1, multiplying the per-sample output. Empty = no envelope (fast path).
    AutomationLane volumeEnvelope;
    // Clip pan envelope (M9 follow-up): value -1..1 (balance law, unity at centre),
    // applied per sample after the volume envelope. Empty = no envelope.
    AutomationLane panEnvelope;
    // ADSR amplitude shape (identity by default). Applied per sample with the envelopes.
    ClipAdsr adsr;
    // The take this clip plays a section of (specs/067), 0 = none. Drives the take lanes'
    // highlight and flatten only; playback never looks at it.
    int32_t takeId = 0;
    // The edited version an ARA plug-in on the track has of it (specs/155); shared with the parts
    // split off the clip. Null: no such plug-in ever had it. Settled on publish (AraOps).
    std::shared_ptr<dsp::AraVersion> ara;
    // The ends that join the clip meeting them (bit 1 head, bit 2 tail): take sections of one
    // recording, or a join that outlived its takes (flatten, delete). Kept while the clips
    // meet, silent or not, so deactivating a side does not lose it; the project saves it
    // (nota_clip_joined_edges). Derived when the track is published (settleTakeJoins).
    uint8_t joinedEdges = 0;
    // Edge fades (~3 ms) at the played ends: off at a join both sides of which play, so the
    // comp does not dip to silence there. Derived with joinedEdges, read by playback only.
    bool fadeHead = true;
    bool fadeTail = true;

    // Loop metadata is allocated only for looping clips and shared by immutable snapshots.
    struct LoopTiming {
        double offset;
        double duration;
        int32_t fades;
    };
    struct LoopState {
        ClipLoopRegion region{};
        double duration = 0.0;
        std::optional<LoopTiming> timing;
    };
    std::shared_ptr<const LoopState> loop;
    LoopState& editLoop() {
        auto edited = loop ? std::make_shared<LoopState>(*loop) : std::make_shared<LoopState>();
        loop = edited;
        return *edited;
    }
    const ClipLoopRegion* audioLoopRegion() const { return loop ? &loop->region : nullptr; }
    double loopAnchor() const { return loop && loop->timing ? startBeat - loop->timing->offset : startBeat; }
    int64_t effectiveLength() const;
    // Played warp window (beats). Default (0/0) is the whole warp [0, warpBeats].
    double warpPlayEndEff() const { return warpPlayEnd > 0.0 ? std::min(warpPlayEnd, warpBeats) : warpBeats; }
    double warpPlayLen() const { return std::max(0.0, warpPlayEndEff() - warpPlayStart); }
    // Playback speed multiplier from the transpose (2^(semitones/12)). >1 plays
    // faster + higher-pitched over fewer beats; <1 slower + lower over more beats.
    double pitchRatio() const { return std::pow(2.0, static_cast<double>(pitchSemitones) / 12.0); }
};

// The short edge fade (~3 ms) an unwarped clip plays at an end that asks for one, so a clip
// that starts or ends mid-waveform doesn't click: the gain `into` device frames into a clip
// `len` device frames long at device rate `sr`. A take join turns the shared end off
// (AudioClip::fadeHead / fadeTail). Flatten (specs/067) bakes the fades the section played with.
inline double audioClipEdgeGain(double into, double len, double sr, bool fadeHead = true, bool fadeTail = true) {
    const double edge = std::min(3.0 * sr / 1000.0, len * 0.5);
    if (edge <= 1.0) return 1.0;
    double eg = 1.0;
    if (fadeHead && into < edge) eg = into / edge;
    else if (fadeTail && into > len - edge)
        eg = (len - into) / edge;
    return std::clamp(eg, 0.0, 1.0);
}

// One pass of an Arrangement audio loop recording (specs/067), kept so it can be comped.
// Every take of one recording has a loop-length buffer whose frame 0 sits at the loop start
// (originBeat), so a frame inside a take is the same point of the loop in every take. The
// track plays ordinary clips (the comp); a take is never played directly.
struct AudioTake {
    std::shared_ptr<SampleBuffer> sample;
    int32_t id = 0;     // engine-unique; comp clips carry it in AudioClip::takeId
    int32_t number = 0; // "Take N" on its track, in recording order
    int32_t group = 0;  // the loop recording it came from
    double originBeat = 0.0;
    double sourceOffsetFrames = 0.0; // the range the pass recorded, inside `sample`
    int64_t lengthFrames = 0;
    // Beats per frame of `sample` that the take and its comp sections are laid out with: the
    // tempo's mapping when they were placed. A tempo change re-places both (placeTakesForTempo).
    double beatsPerFrame = 0.0;
    std::shared_ptr<const class TempoMap> tempoMap;
    std::shared_ptr<dsp::AraVersion> ara; // the edits its sections have (specs/155)
    double beatAtFrame(double frame) const;
    double frameAtBeat(double beat) const;
};

// A Session-view clip slot (M5). One per scene on each track. Holds a MIDI clip
// (instrument tracks) or a captured audio take (audio tracks, M5-4); the type is
// implied by the track type. Immutable in a snapshot.
// Follow actions (Session P0): what a slot does once it has played followBeats.
enum class FollowAction : int32_t { None = 0, Stop, Again, Previous, Next, First, Last, Any, Other, Jump };
// How a slot reacts to its launch button: Trigger starts, Gate plays while held, Toggle
// starts / stops, Repeat retriggers at the launch quantum while held.
enum class LaunchMode : int32_t { Trigger = 0, Gate, Toggle, Repeat };

// A slot's next fresh take (#503, specs/106): Global follows the Session record length, Open
// records until stopped, Fixed records bars + beats of the meter in effect when it starts.
enum class SlotTakeMode : int32_t { Global = 0, Open = 1, Fixed = 2 };
struct NextTakeLength {
    SlotTakeMode mode = SlotTakeMode::Global;
    int32_t bars = 0, beats = 0; // Fixed only
    bool operator==(const NextTakeLength&) const = default;
};

// What a fresh take landing in a slot launches (#481, specs/111): nothing, the next scene, or a
// chosen scene — once per landed take, on the global launch quantum (quantBeats < 0) or its own.
enum class LandingAction : int32_t { Off = 0, NextScene = 1, Scene = 2 };
struct LandingRule {
    LandingAction action = LandingAction::Off;
    int32_t scene = 0;        // Scene only
    double quantBeats = -1.0; // <0 = as a manual scene launch, 0 = at once
    bool operator==(const LandingRule&) const = default;
};

struct SessionSlot {
    bool hasClip = false;
    // Which clip this is: new for every clip that lands in a slot, kept through edits of it and by
    // Undo. The audio thread reports it, so a pass knows what a slot held when it played (#1024).
    // 0 = not numbered. Never serialized.
    uint32_t contentId = 0;
    MidiClip midi;            // instrument tracks: notes relative to slot start
    AudioClip audio;          // audio tracks: captured sample, looped over lengthBeats (M5-4)
    double lengthBeats = 4.0; // loop length

    // Clip properties (Session P0). Message thread writes them on a clone; the audio
    // thread reads only the POD fields of the published snapshot.
    std::string name;   // empty = "<track> <scene>" in the UI
    int32_t color = -1; // track-palette index, -1 = the track's colour
    LaunchMode launchMode = LaunchMode::Trigger;
    double quantBeats = -1.0;    // <0 = the global launch quantum
    bool legato = false;         // launch at the outgoing slot's position
    bool loop = true;            // false = one-shot: stops after lengthBeats
    float velocityAmount = 0.0f; // 0..1: how far launch velocity scales the clip
    FollowAction followA = FollowAction::None;
    FollowAction followB = FollowAction::None;
    int32_t chanceA = 100, chanceB = 0; // relative weights, 0..100
    double followBeats = 0.0;           // 0 = after one pass (lengthBeats)
    int32_t jumpScene = 0;              // FollowAction::Jump target
    bool followBypass = false;          // hold the Follow actions without changing them (#499)
    bool stopButton = true;             // an EMPTY slot stops its track on scene launch
    NextTakeLength nextTake;            // belongs to the slot, kept (hidden) under a clip (#503)
    LandingRule landing;                // what a fresh take landing here launches; kept like nextTake (#481)
};

// Scene metadata (Session P0). Graph-level, one per scene row; kept in step with sceneCount.
struct SceneInfo {
    std::string name;
    int32_t color = -1;             // track-palette index, -1 = neutral
    double tempo = 0.0;             // >0: launching the scene sets the tempo
    int32_t sigNum = 0, sigDen = 0; // >0: launching the scene sets the time signature
    bool follow = false;            // launch the next scene after followBeats
    double followBeats = 32.0;
};

enum class TrackType { Audio, Instrument, Return, Group };

// Maximum number of return (aux/send) buses (M6-1). Each track carries a fixed
// atomic send level per bus, so send routing is RT-safe and allocation-free.
inline constexpr int kMaxReturns = 4;

class Track {
  public:
    struct LiveHeld; // below
    explicit Track(int32_t id, TrackType type = TrackType::Audio)
        : Track(id, type, std::make_shared<SessionPlayer>()) {}
    Track(int32_t id, TrackType type, const std::shared_ptr<SessionPlayer>& player)
        : sessionPlayer(player), id_(id), type_(type) {}
    // A graph clone: the existing player and live-note state, so an edit allocates neither.
    Track(int32_t id, TrackType type, const std::shared_ptr<SessionPlayer>& player, std::shared_ptr<LiveHeld> held)
        : liveHeld(std::move(held)), sessionPlayer(player), id_(id), type_(type) {}

    int32_t id() const { return id_; }
    uint64_t routingIdentity() const { return routingIdentity_; }
    void inheritRoutingIdentity(const Track& from) { routingIdentity_ = from.routingIdentity_; }
    TrackType type() const { return type_; }

    // UI-thread setters (atomic) — read on the audio thread, no locks.
    void setVolume(float v) { volume_.store(v, std::memory_order_relaxed); }
    void setPan(float p) { pan_.store(p, std::memory_order_relaxed); }
    void setMute(bool m) { mute_.store(m, std::memory_order_relaxed); }
    void setSolo(bool s) { solo_.store(s, std::memory_order_relaxed); }
    // Solo safe (specs/156): heard while other tracks are soloed; silences nothing by itself.
    void setSoloSafe(bool s) { soloSafe_.store(s, std::memory_order_relaxed); }
    void setMuteBeforeSolo(bool m) { muteBeforeSolo_.store(m, std::memory_order_relaxed); }
    void setArmed(bool a) { armed_.store(a, std::memory_order_relaxed); }
    // In Cue (specs/089): the track's post-device, pre-fader signal also goes to the Cue bus.
    void setCue(bool c) { cue_.store(c, std::memory_order_relaxed); }

    float volume() const { return volume_.load(std::memory_order_relaxed); }
    float pan() const { return pan_.load(std::memory_order_relaxed); }
    bool mute() const { return mute_.load(std::memory_order_relaxed); }
    bool solo() const { return solo_.load(std::memory_order_relaxed); }
    bool soloSafe() const { return soloSafe_.load(std::memory_order_relaxed); }
    bool muteBeforeSolo() const { return muteBeforeSolo_.load(std::memory_order_relaxed); }
    bool armed() const { return armed_.load(std::memory_order_relaxed); }
    bool cue() const { return cue_.load(std::memory_order_relaxed); }

    // specs/153: what a mix, a take or live input sees. A track that is off keeps its solo, arm
    // and monitor settings, and none of them acts until it is on again.
    bool soloActs() const { return !off && solo(); }
    // While something is soloed: this track stays in the mix by its own solo or solo safe.
    bool heardInSolo() const { return !off && (solo() || soloSafe()); }
    bool armActs() const { return !off && armed(); }
    bool monitorActs() const { return !off && monitor(); }
    // Whether the track's own notes go out as MIDI: not while it is off or plays a frozen print.
    bool sendsMidi() const { return !off && !(frozen() && frozenBuf); }

    // MIDI → CV (modular editor): the track's latest MIDI-derived control values,
    // updated from the post-FX note stream each block (see computeInstrumentMidi) and
    // read by MIDI→CV modulators. Transient (audio-thread state, not snapshot-copied).
    void updateMidiCv(const MidiEv* evs, int n);
    float midiVelocity() const { return midiVel_.load(std::memory_order_relaxed); }
    float midiNoteNorm() const { return midiNote_.load(std::memory_order_relaxed); }
    int32_t noteOns() const { return liveHeld->noteOns.load(std::memory_order_relaxed); }
    bool midiGate() const { return midiHeld_.load(std::memory_order_relaxed) > 0; }

    // A silent Session track released its instrument's notes on going silent (#343), so it
    // isn't sent again every block. Audio thread only.
    bool sessionSilentReleased = false;

    // Effects on an audio track ring out after the track stops sounding (#449): -1 when there
    // is no tail to play, else how long (frames) the chain's output has been silent. Set to 0
    // by every block the track plays; the chain then runs on silence until its devices have
    // settled (see EngineRuntime::kTailQuietSeconds). Audio thread only; shared by every version of
    // the track (edits, undo), so an edit while a tail rings doesn't cut it. Kept in LiveHeld
    // (below) so a clone shares one allocation rather than making a second.
    int64_t& tailQuiet() { return liveHeld->tailQuiet; }

    // The untargeted live notes (keyboard, MIDI) the track was given and not yet the note-off
    // of, and whether it was disarmed with them down (#366): released on its next render.
    // Shared by every version of the track (edits, undo) and with no other track, so it
    // follows the track whatever happens to its instrument. Audio thread only.
    struct LiveHeld {
        RoutingInputActivity routingInputActivity; // shared telemetry for the track boundary
        MidiFanIn fanIn;
        MidiFanIn captureFanIn; // input capture is independent of instrument voices/mute/bypass
        std::array<float, kCtlCount> outputControl{}, outputControlStart{};
        std::array<bool, kCtlCount> outputControlSeen{}, outputControlStartSeen{};
        bool outputHasControls = false;
        bool outputStartHasControls = false;
        // Audio thread: the track is off and what it held was released (specs/153). Shared by the track's
        // versions and cleared while it is on, so a redo that brings an off version back releases again.
        bool offReleased = false;
        // Audio thread: the instrument the track's controller lanes were last played to (specs/020);
        // another one (swapped in while playing) is sent every lane's held value once. Identity only.
        const void* laneCtlInstrument = nullptr;
        uint64_t outputEpoch = 0, blockOutputEpoch = 0, receiverLocalEpoch = 0;
        bool pendingOutputReset = false;
        uint64_t renderedMidiPipelineRevision = 0, renderedMidiBypassRevision = 0;
        std::atomic<int32_t> noteOns{0};           // restarts a modulator on Note (specs/170)
        std::atomic<uint64_t> midiOutputSerial{0}; // post-FX event blocks, read by Modular
        std::atomic<uint64_t> requestedMidiBypassRevision{0};
        std::array<float, 128> outputVelocity{}, outputVelocityStart{};
        std::array<uint64_t, 2> outputVelocityChanged{}; // pitches whose velocity the start lacks
        // Copy only the velocities the last block changed: the start then matches the output.
        void snapshotOutputVelocity() {
            if (!(outputVelocityChanged[0] | outputVelocityChanged[1])) return; // nothing played (perf gate)
            for (size_t word = 0; word < outputVelocityChanged.size(); ++word)
                for (uint64_t bits = outputVelocityChanged[word]; bits; bits &= bits - 1) {
                    const size_t pitch = word * 64 + std::countr_zero(bits);
                    outputVelocityStart[pitch] = outputVelocity[pitch];
                }
            outputVelocityChanged = {};
        }
        void setOutputVelocity(int pitch, float velocity) {
            outputVelocity[static_cast<size_t>(pitch)] = velocity;
            outputVelocityChanged[static_cast<size_t>(pitch) / 64] |= uint64_t{1} << (pitch % 64);
        }
        struct OutputExpression {
            uint8_t dimensions = 0;
            std::array<float, kExprDims> values{};
        };
        std::array<OutputExpression, 128> outputExpression{}, outputExpressionStart{};
        std::array<uint64_t, 2> expressivePitches{}, expressivePitchesStart{};
        void snapshotOutputExpression() {
            expressivePitchesStart = expressivePitches;
            if (!(expressivePitches[0] | expressivePitches[1])) return; // nothing expressive held (perf gate)
            for (size_t word = 0; word < expressivePitches.size(); ++word)
                for (uint64_t bits = expressivePitches[word]; bits; bits &= bits - 1) {
                    const size_t pitch = word * 64 + std::countr_zero(bits);
                    outputExpressionStart[pitch] = outputExpression[pitch];
                }
        }
        void rememberOutputExpression(int pitch, int dim, float value) {
            auto& state = outputExpression[pitch];
            const auto bit = uint64_t{1} << (pitch % 64);
            if (!(expressivePitches[pitch / 64] & bit)) state.dimensions = 0;
            expressivePitches[pitch / 64] |= bit;
            state.dimensions |= uint8_t{1} << dim;
            state.values[dim] = value;
        }
        void forgetOutputExpression(int pitch) { expressivePitches[pitch / 64] &= ~(uint64_t{1} << (pitch % 64)); }
        uint64_t bits[2] = {0, 0};
        // Where each held note came from (its off must too): up to four inputs per pitch (two
        // keyboards on one key sound one note, ended by the last to let go — specs/115).
        static constexpr int kOwners = 4;
        int8_t ownerSrc[128][kOwners] = {}, ownerCh[128][kOwners] = {};
        uint8_t ownerN[128] = {};
        uint32_t inputGen = 0;        // the track's input generation the owners were last checked against
        uint32_t sourceLayoutGen = 0; // the MIDI input index layout the owners were recorded under
        // Who holds this track's pedals down (sustain CC64, sostenuto CC66, soft CC67): per pedal
        // and input (0 = no device, 1 + s = MIDI source s) a bit per channel, kept apart from held
        // keys so a pedal still down after its keys went up is ended when its input is taken off
        // (specs/115 FR-005). pedalRelease (a bit per pedal) asks the block's live-controller pass
        // to send those pedals up through the instrument's controller path.
        static constexpr std::array<int, 3> kPedalControllers{64, 66, 67};
        static constexpr int pedalIndex(int controller) {
            return controller == 64 ? 0 : controller == 66 ? 1 : controller == 67 ? 2 : -1;
        }
        using PedalOwners = std::array<std::array<uint16_t, 17>, 3>;
        PedalOwners pedalOwners{};
        uint8_t pedalRelease = 0;
        // Returns whether the instrument should hear this value: a pedal let go on one input
        // while another still holds it down stays down (one pedal must not cancel another).
        // Shared with the take lanes (RtMidiLane), so a recording keeps the pedal monitoring played.
        static bool notePedalIn(PedalOwners& owners, int controller, int source, int channel, bool down) {
            const int pedal = pedalIndex(controller);
            if (pedal < 0 || source < -1 || source >= 16 || channel < 0 || channel > 15) return true;
            auto& m = owners[static_cast<size_t>(pedal)][static_cast<size_t>(source + 1)];
            m = static_cast<uint16_t>(down ? m | (1u << channel) : m & ~(1u << channel));
            return down || !pedalHeldIn(owners, pedal);
        }
        static bool pedalHeldIn(const PedalOwners& owners, int pedal) {
            for (uint16_t m : owners[static_cast<size_t>(pedal)])
                if (m) return true;
            return false;
        }
        bool notePedal(int controller, int source, int channel, bool down) {
            return notePedalIn(pedalOwners, controller, source, channel, down);
        }
        bool pedalHeld(int pedal) const { return pedalHeldIn(pedalOwners, pedal); }
        // The pedals an input change let go, once each: emit(controller) per pedal, then cleared.
        template <class Emit> void takePedalReleases(Emit&& emit) {
            if (!pedalRelease) return;
            for (int pedal = 0; pedal < 3; ++pedal)
                if ((pedalRelease >> pedal) & 1u) emit(kPedalControllers[static_cast<size_t>(pedal)]);
            pedalRelease = 0;
        }
        bool release = false;
        int64_t tailQuiet = -1; // see tailQuiet() above
        // Which instrument owns the receiver's delivered MIDI books. Structural
        // rack forks keep this uid; replacing the instrument starts fresh.
        uint64_t routedInstUid = 0; // the instrument those notes sound on (Instrument::uid)
        void forgetRouted() {
            fanIn.clear(); // the voices were ended elsewhere
        }
        MidiKeyNotes midiKey; // post-MIDI-FX, shared across edits to the track
        // Changes with every edit of midiKey, unique across books, so a block-start copy of an
        // unchanged book is skipped (perf gate). 0: never changed, so empty.
        uint64_t midiKeySerial = 0;
        void touchMidiKey() {
            static std::atomic<uint64_t> clock{0};
            midiKeySerial = clock.fetch_add(1, std::memory_order_relaxed) + 1;
        }
        void clearMidiKey() {
            if (!midiKey.mask) return;
            midiKey = {};
            touchMidiKey();
            publishSounding({});
        }
        // The pitches midiKey holds, for the UI to draw (specs/151): bit = pitch % 64. Written by the
        // audio thread only when the set changes; a reader may see one word a block older than the other.
        std::array<std::atomic<uint64_t>, 2> sounding{};
        std::array<uint64_t, 2> soundingBits() const {
            return {sounding[0].load(std::memory_order_relaxed), sounding[1].load(std::memory_order_relaxed)};
        }
        void publishSounding(const std::array<uint64_t, 2>& now) {
            for (size_t word = 0; word < sounding.size(); ++word)
                if (sounding[word].load(std::memory_order_relaxed) != now[word])
                    sounding[word].store(now[word], std::memory_order_relaxed);
        }
        bool midiKeyArrangement = false;
        void resetMidiOutput() {
            ++outputEpoch;
            pendingOutputReset = true;
            applyMidiOutputReset();
        }
        void deferMidiOutputReset() {
            ++outputEpoch;
            pendingOutputReset = true;
        }
        void applyMidiOutputReset() {
            if (!pendingOutputReset) return;
            pendingOutputReset = false;
            clearMidiKey();
            expressivePitches = {};
            outputControlSeen.fill(false);
            outputHasControls = false;
        }
    };
    std::shared_ptr<LiveHeld> liveHeld = std::make_shared<LiveHeld>();

    // Metering (M6-2): post-fader block peak/RMS per channel. Written by the
    // audio thread each block, read by the UI. Transient — not copied across
    // snapshots (a freshly cloned track just re-populates on the next block).
    void setMeter(float pkL, float pkR, float rmsL, float rmsR);
    float meterPeakL() const { return mPeakL_.load(std::memory_order_relaxed); }
    float meterPeakR() const { return mPeakR_.load(std::memory_order_relaxed); }
    float meterRmsL() const { return mRmsL_.load(std::memory_order_relaxed); }
    float meterRmsR() const { return mRmsR_.load(std::memory_order_relaxed); }

    // Stereo measurement (specs/008): running averages (τ ≈ 0.3 s) of L², R² and L·R of
    // the post-fader, post-pan signal — the Stereo Map derives level, balance, width and
    // correlation from them. Audio thread writes, UI reads; transient like the meter.
    void setStereo(float l, float r, float lr);
    float stereoL() const { return stereoL_.load(std::memory_order_relaxed); }
    float stereoR() const { return stereoR_.load(std::memory_order_relaxed); }
    float stereoLR() const { return stereoLR_.load(std::memory_order_relaxed); }
    // Fold one block (sums of L², R², L·R over `frames`) in with step `a` (τ ≈ 0.3 s).
    void stereoFold(double sqL, double sqR, double sLR, int32_t frames, float a);

    // Send levels to return buses (M6-1), post-fader. `bus` is a return slot
    // 0..kMaxReturns-1. Atomic (continuous UI control, like the fader).
    void setSend(int32_t bus, float level) {
        if (bus >= 0 && bus < kMaxReturns) send_[bus].store(level, std::memory_order_relaxed);
    }
    float send(int32_t bus) const {
        return (bus >= 0 && bus < kMaxReturns) ? send_[bus].load(std::memory_order_relaxed) : 0.0f;
    }

    // Return-bus identity (M6-1): >=0 for return tracks, giving the bus slot they
    // read; -1 for regular tracks. Set once at creation.
    int32_t returnIndex() const { return returnIndex_; }
    void setReturnIndex(int32_t i) { returnIndex_ = i; }

    // Group membership: the id of the parent Group track this track belongs to, or -1 for
    // top-level. A track of type Group can itself be nested inside another Group (its own
    // groupId points at the parent). Structural (message-thread) field, like returnIndex_.
    int32_t groupId() const { return groupId_; }
    void setGroupId(int32_t id) { groupId_ = id; }

    // Structural main output. Legacy follows group membership (or Master); None leaves
    // sends, sidechain taps and metering alive while disconnecting only the main cable.
    static constexpr int32_t kMainLegacy = -2, kMainNone = -1;
    int32_t mainOutput() const { return mainOutput_; }
    void setMainOutput(int32_t id) { mainOutput_ = id; }

    // Record input source for an audio track (internal resampling): 0 = hardware input
    // (default), -1 = master bus, >0 = another track's post-fader output (by id). Atomic
    // (audio thread reads it while capturing).
    int32_t recordInputSource() const { return recordInputSource_.load(std::memory_order_relaxed); }
    void setRecordInputSource(int32_t s) { recordInputSource_.store(s, std::memory_order_relaxed); }

    // The hardware input an audio track takes (#340, specs/086): device channel `first`
    // (0-based) alone — a mono source, heard and recorded in the middle — or the stereo pair
    // first/first+1 (`first` even). Only the hardware input: an internal source is always
    // stereo. Kept when the device lacks the channel (the track then hears nothing).
    // Atomic: the audio thread reads it while monitoring.
    static constexpr int32_t kInputStereo = 0, kInputMono1 = 1, kInputMono2 = 2; // the old 0/1/2 picks
    int32_t inputFirst() const { return inputFirst_.load(std::memory_order_relaxed); }
    int32_t inputWidth() const { return inputWidth_.load(std::memory_order_relaxed); }
    // False for a width other than 1/2, an odd stereo first or a channel out of range.
    static bool validInput(int32_t first, int32_t width) {
        return first >= 0 && (width == 1 || width == 2) && first + width <= kMaxInputChannels &&
               (width == 1 || first % 2 == 0);
    }
    bool setInput(int32_t first, int32_t width) {
        if (!validInput(first, width)) return false;
        inputFirst_.store(first, std::memory_order_relaxed);
        inputWidth_.store(width, std::memory_order_relaxed);
        return true;
    }
    // The old three-value pick: 0 = pair 1/2, 1 = input 1, 2 = input 2; -1 for any other pick.
    int32_t inputChannels() const {
        const int32_t f = inputFirst(), w = inputWidth();
        if (f == 0 && w == 2) return kInputStereo;
        if (w == 1 && f == 0) return kInputMono1;
        if (w == 1 && f == 1) return kInputMono2;
        return -1;
    }
    void setInputChannels(int32_t c) {
        if (c == kInputMono1) setInput(0, 1);
        else if (c == kInputMono2)
            setInput(1, 1);
        else
            setInput(0, 2);
    }

    // Input monitoring (audio tracks, Ableton's Monitor "In"): while on, the track plays its
    // record-input source live — hardware input, or another track's / return's post-fader
    // output — through its own devices + fader instead of its clips, transport rolling or not.
    bool monitor() const { return monitor_.load(std::memory_order_relaxed); }
    void setMonitor(bool m) { monitor_.store(m, std::memory_order_relaxed); }

    // MIDI routing: send this instrument track's note events (clips + live input) to
    // another instrument track's instrument as well. -1 = off. The destination reads
    // this while rendering, so it's atomic. One hop only (not transitive).
    int32_t midiFromTrackId() const { return midiFromTrackId_.load(std::memory_order_relaxed); }
    void setMidiFromTrackId(int32_t id) { midiFromTrackId_.store(id, std::memory_order_relaxed); }
    // Structural route data: only set on an unpublished authoring clone. The scalar remains
    // the first source for legacy callers; rendering uses the full list for Global fan-in.
    static constexpr int32_t kMaxMidiSources = 256;
    int32_t midiSourceCount() const {
        return midiSources_.empty() ? (midiFromTrackId() >= 0 ? 1 : 0) : static_cast<int32_t>(midiSources_.size());
    }
    int32_t midiSourceAt(int32_t index) const {
        if (index < 0 || index >= midiSourceCount()) return -1;
        return midiSources_.empty() ? midiFromTrackId() : midiSources_[index];
    }
    bool hasMidiSource(int32_t source) const {
        if (source < 0) return false;
        return midiSources_.empty() ? midiFromTrackId() == source
                                    : std::find(midiSources_.begin(), midiSources_.end(), source) != midiSources_.end();
    }
    void setMidiSources(const std::vector<int32_t>& sources) {
        midiSources_ = sources;
        setMidiFromTrackId(sources.empty() ? -1 : sources.front());
    }
    void copyMidiSourcesFrom(const Track& from) { midiSources_ = from.midiSources_; }

    // MIDI input filter (specs/086, specs/115): every input on a set of channels, or a list of
    // ports each with its own channels (MidiInputFilter). Read by the audio thread; a change bumps
    // midiInputGen, and the render then ends the held notes whose input no longer passes.
    static constexpr int32_t kMidiAllInputs = MidiInputFilter::kAllInputs;
    MidiInputFilter midiInput() const { return midiIn_.load(); }
    void setMidiInput(const MidiInputFilter& f) {
        midiIn_.store(f);
        // Unique across every version of every track: a clone (an edit, undo) never reuses the
        // number its LiveHeld last checked against.
        static std::atomic<uint32_t> next{0};
        midiInGen_.store(next.fetch_add(1, std::memory_order_relaxed) + 1, std::memory_order_release);
    }
    void setMidiInput(int32_t source, int32_t channel) { setMidiInput(MidiInputFilter::legacy(source, channel)); }
    uint32_t midiInputGen() const { return midiInGen_.load(std::memory_order_acquire); }
    // A clone for an edit takes the same filter and the same generation: nothing changed, so the
    // render has no held notes to re-check (and the edit pays no counter).
    void copyMidiInputFrom(const Track& t) {
        midiIn_.store(t.midiIn_.load());
        midiInGen_.store(t.midiInGen_.load(std::memory_order_relaxed), std::memory_order_release);
        midiInputAll = t.midiInputAll;
        midiInputAllChannels = t.midiInputAllChannels;
        if (!t.midiInputRoutes.empty()) midiInputRoutes = t.midiInputRoutes;
    }
    // specs/086's view of it: the first listed source (kMidiAllInputs, or −1 = none connected) and its channel.
    int32_t midiInputSource() const { return midiInput().legacySource(); }
    int32_t midiInputChannel() const { return midiInput().legacyChannel(); }
    // An event from `source` (-1: not hardware) on `channel` (0-15) passes the filter.
    bool acceptsMidiFrom(int32_t source, int32_t channel) const { return midiIn_.accepts(source, channel); }

    // The saved input list by port uid (specs/115), which the engine resolves to source indices
    // whenever MIDI ports come and go. Empty with all = true: every input. Message thread.
    struct InputRoute {
        std::string uid;
        std::string name; // as it was when picked: shown while the port is missing (FR-006)
        uint16_t channels = MidiInputFilter::kAllChannels;
    };
    bool midiInputAll = true;
    uint16_t midiInputAllChannels = MidiInputFilter::kAllChannels;
    std::vector<InputRoute> midiInputRoutes;
    // Track-level MIDI playback offset in milliseconds (negative = notes play earlier). Applied by
    // the scheduler to arrangement clip notes only; the stored note positions never move. Atomic:
    // written on the message thread, read on the audio thread.
    double midiOffsetMs() const { return midiOffsetMs_.load(std::memory_order_relaxed); }
    void setMidiOffsetMs(double ms) { midiOffsetMs_.store(ms, std::memory_order_relaxed); }

    // Freeze (M7): when frozen, the render substitutes `frozenBuf` (this track's
    // post-device, PRE-fader audio, captured offline over the whole arrangement) for
    // the live instrument + device chain — the fader/pan/sends/mute/solo still run
    // live. The buffer is indexed by beat via `frozenSpb` (frame = beat·frozenSpb) so
    // it stays aligned when the render sample rate changes (e.g. an export bounce).
    bool frozen() const { return frozen_.load(std::memory_order_relaxed); }
    void setFrozen(bool f) { frozen_.store(f, std::memory_order_relaxed); }

    // Immutable after publish (only touched while building a snapshot via .write()).
    CowSlice<AudioClip> clips;                          // audio tracks
    CowSlice<AudioTake> takes;                          // audio loop-recording passes (specs/067), recording order
    CowSlice<MidiClip> midiClips;                       // instrument tracks
    std::shared_ptr<const TimelineIndex> timelineIndex; // O(log N) interval index built in publishRaw()
    // Articulation map (specs/085), instrument tracks: the compiled table the scheduler reads and
    // the map itself as the UI's JSON (saved with the project, restored by undo). Both immutable
    // and shared between snapshots; an edit swaps them as a pair. Null = no map.
    std::shared_ptr<const ArticulationTable> articulationTable;
    std::shared_ptr<const std::string> articulationMapJson;
    CowSlice<SessionSlot> sessionSlots; // Session view, one per scene (M5)
    CowSlice<TrackLane> automation;     // parameter automation lanes (M9)

    // CV modulation (Phase 3, Modular editor). Sources + edges to device params.
    // Config lives in atomics (live-tweakable); add/remove is structural (CoW clone).
    CowSlice<Modulator> modulators;
    CowSlice<CvLink> cvLinks;

    void sealContent() noexcept {
        clips.seal();
        takes.seal();
        midiClips.seal();
        sessionSlots.seal();
        automation.seal();
        modulators.seal();
        cvLinks.seal();
    }
    // Where each Arp on this track (top level or in a rack chain) sends its CC lane, as published
    // with this snapshot: the audio thread reads the route from here, so a new device order and
    // the targets that fit it go live together (an Arp is shared by every snapshot and keeps
    // its own fields only as the authoring copy). Filled from the Arps when a fresh track object
    // is published (ccRoutesDirty), never on a published one; undo / redo copy a restored
    // snapshot's routes back onto its Arps. specs/044.
    struct CcRoute {
        const MidiDevice* arp = nullptr;
        int32_t dev = -2;
        uint64_t uid = 0;
        int32_t slot = -1;
        int32_t param = -1;
    };
    // Out of line and only when some Arp has a target: every edit clones a track, and a bigger
    // track made small edits measurably costlier (the edit-path gate).
    std::unique_ptr<std::vector<CcRoute>> ccRoutes;
    bool ccRoutesDirty = true;
    int32_t nextModId = 1; // monotonic modulator-id source
    int32_t nextCvId = 1;  // and the cables' numbers

    // UI metadata (message thread only; never read by the audio thread). `name` is the
    // user-facing track name (empty = fall back to a default); `colorIndex` is a palette
    // slot (-1 = auto: assign by position).
    std::string name;
    int32_t colorIndex = -1;
    bool pianoFold = false; // piano roll Fold (specs/045): the editor shows the folded rows
    bool editLink = false;  // group Link (specs/076): the app links the group's tracks for arming
                            // and clip edits; group tracks only, never read by the audio thread

    // Deactivated tracks (specs/153). `active` is the track's own saved state; `off` is what the
    // audio thread reads: this track or a group above it isn't active. Derived in publishRaw and
    // never changed on a published track.
    bool active = true;
    bool off = false;

    // Stable across snapshots (voice/DSP state must survive structural edits).
    std::shared_ptr<Instrument> instrument; // instrument tracks
    uint64_t midiPipelineRevision = 0;      // immutable published chain order/identity, compared by the MIDI prepass
    std::vector<std::shared_ptr<MidiDevice>> midiEffects; // MIDI FX chain, before the instrument
    std::vector<std::shared_ptr<Device>> devices;         // insert effect chain (M3)

    // Plugin-delay compensation (M3-7). Shared across snapshots (state persists).
    std::shared_ptr<dsp::CompensationDelay> pdc = std::make_shared<dsp::CompensationDelay>();

    // Session playback (M5-2). Shared across snapshots (position/state persists).
    std::shared_ptr<SessionPlayer> sessionPlayer; // constructor accepts the existing player for graph clones

    // Freeze buffer (M7): interleaved stereo PCM (null = not frozen), captured at
    // `frozenSpb` samples-per-beat. Shared across snapshots; only replaced on a
    // (un)freeze structural edit, so the audio thread reads it lock-free like `instrument`.
    std::shared_ptr<const std::vector<float>> frozenBuf;
    double frozenSpb = 0.0;
    int32_t frozenRoutingLatency = -1; // baked cumulative samples; -1 = legacy blob
    double frozenLatencyRate = 0.0;
    struct FrozenTiming {
        std::shared_ptr<const class TempoMap> map;
        double sampleRate = 0.0;
        double startBeat = 0.0;
        // A remap keeps the conversion the frozen audio used immediately before
        // the edit. Null playbackMap with positive playbackBpm is a flat basis.
        std::shared_ptr<const class TempoMap> playbackMap;
        double playbackBpm = 0.0;
    };
    std::shared_ptr<const FrozenTiming> frozenTiming; // immutable capture clock, not the current project map

  private:
    int32_t id_;
    TrackType type_;
    inline static std::atomic<uint64_t> nextRoutingIdentity_{1};
    uint64_t routingIdentity_ = nextRoutingIdentity_.fetch_add(1, std::memory_order_relaxed);
    std::atomic<float> volume_{1.0f};
    std::atomic<float> pan_{0.0f}; // -1 (L) .. +1 (R)
    std::atomic<bool> mute_{false};
    std::atomic<bool> solo_{false};
    std::atomic<bool> soloSafe_{false};
    std::atomic<bool> muteBeforeSolo_{false}; // Mute temporarily overridden by Solo (issue #419)
    std::atomic<bool> armed_{false};
    std::atomic<bool> cue_{false};
    std::atomic<float> midiVel_{0.0f};  // MIDI→CV: last note-on velocity 0..1
    std::atomic<float> midiNote_{0.0f}; // last note pitch, normalized 0..1
    std::atomic<int32_t> midiHeld_{0};  // held-note count (gate = >0)
    std::atomic<float> mPeakL_{0.0f};
    std::atomic<float> mPeakR_{0.0f};
    std::atomic<float> mRmsL_{0.0f};
    std::atomic<float> mRmsR_{0.0f};
    std::atomic<float> stereoL_{0.0f}, stereoR_{0.0f}, stereoLR_{0.0f}; // specs/008
    std::atomic<float> send_[kMaxReturns] = {};                         // per-return send levels (0 default)
    int32_t returnIndex_ = -1;                                          // >=0 for return tracks
    int32_t groupId_ = -1;                                              // parent Group track id, or -1 (top-level)
    int32_t mainOutput_ = kMainLegacy;
    std::atomic<int32_t> recordInputSource_{0}; // 0 hardware, -1 master, >0 source track id
    std::atomic<int32_t> inputFirst_{0};        // hardware input (#340, specs/086)
    std::atomic<int32_t> inputWidth_{2};
    std::atomic<bool> monitor_{false};      // live input monitoring (audio tracks)
    std::atomic<double> midiOffsetMs_{0.0}; // track MIDI playback offset (ms)
    static_assert(
        std::atomic<double>::is_always_lock_free, "the audio thread reads midiOffsetMs_: it must not take a lock");
    std::atomic<int32_t> midiFromTrackId_{-1}; // -1 off, >0 forward MIDI to this track id
    std::vector<int32_t> midiSources_;
    AtomicMidiInputFilter midiIn_; // MIDI input filter (specs/086, specs/115)
    std::atomic<uint32_t> midiInGen_{0};
    std::atomic<bool> frozen_{false}; // M7: play frozenBuf instead of the live chain
};

// Audio clips are addressed by index: >= 0 is an arrangement clip, <= kSessionClipBase is
// the audio take in a Session slot (scene = kSessionClipBase - index). The clip editing API
// (warp, region, pitch, gain, envelopes, peaks) takes either, so a slot edits like a clip.
uint32_t nextSlotContentId(); // message thread
inline constexpr int32_t kSessionClipBase = -2;
inline int32_t sessionSceneOfClip(int32_t clipIndex) {
    return clipIndex <= kSessionClipBase ? kSessionClipBase - clipIndex : -1;
}
inline int32_t sessionClipIndex(int32_t scene) {
    return kSessionClipBase - scene;
}

const AudioClip* audioClipRef(const Track& t, int32_t clipIndex);
AudioClip* audioClipWrite(Track& t, int32_t clipIndex);

// A send lane with points connects its return whatever the level is now (specs/166): the lane may
// start at 0, and playback may be passing through it. Overridden or not, so a hand on the fader does
// not rebuild the routing. returnId -1 = to any return.
inline bool hasSendLane(const Track& t, int32_t returnId = -1) {
    for (const TrackLane& lane : t.automation)
        if (lane.target == AutomationTarget::Send && !lane.points.empty() && !lane.suppressRead &&
            (returnId < 0 || lane.returnId == returnId))
            return true;
    return false;
}

// Whether `t` sends to `ret`, for routing: a level above 0, or a lane that plays.
inline bool sendConnected(const Track& t, const Track& ret) {
    return ret.type() == TrackType::Return && ret.returnIndex() >= 0 &&
           (t.send(ret.returnIndex()) != 0 || hasSendLane(t, ret.id()));
}

} // namespace nota::detail
