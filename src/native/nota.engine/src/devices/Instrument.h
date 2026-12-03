// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Instrument interface (M2). A stable, audio-thread-owned object shared across
// graph snapshots (its voice state must survive structural edits). The engine
// drives it with sample-accurate note events by rendering in segments between
// events (see Engine::processBlock).

#pragma once

#include "RoutingInputActivity.h"

#include <algorithm>
#include <atomic>
#include <cstdint>
#include <limits>
#include <memory>
#include <string>
#include <vector>

#include "devices/EditorPreview.h"
#include "dsp/core/DeviceTelemetry.h"
#include "dsp/core/SilenceGate.h"
#include "engine/MidiController.h"
#include "engine/NoteExpression.h"
#include "engine/TransportInfo.h"

namespace nota {

struct MidiEv;
struct AutomationLane;

class RackCore;

class Instrument {
  public:
    RoutingInputActivity outputActivity;
    RoutingInputActivity keyActivity; // transient input telemetry
    // The rack behind this device, if it is one (specs/044): a virtual call where the audio
    // thread walks rack chains every block, instead of a dynamic_cast per device.
    virtual const RackCore* asRack() const { return nullptr; }
    virtual ~Instrument() {
        if (countedNeverSleep_.exchange(false, std::memory_order_acq_rel))
            dsp::gNeverSleepDevices.fetch_sub(1, std::memory_order_relaxed);
    }

    virtual void setSampleRate(double sr) = 0;

    // Pre-allocate scratch capacity for blocks up to `frames` (non-RT preparation; no-op by default).
    virtual void ensureBlockCapacity(int32_t /*frames*/) {}

    // MIDI effects inside the instrument (an Instrument Rack chain's, issue #329). An instrument
    // that wants the block's notes up front says so; the engine then hands it the block's sorted
    // events once, with the clock the track's own MIDI effects ran on (the arrangement's, or a
    // Session slot's loop), before driving it event by event as usual. The loop seam shifts
    // their clock like the track's own MIDI effects; allNotesOff flushes them.
    virtual bool takesBlockMidi() const { return false; }
    virtual void blockMidi(const MidiEv* /*evs*/, int /*n*/, int32_t /*frames*/, double /*beatStart*/, double /*spb*/,
        bool /*playing*/) {}
    virtual void midiTimeJump(double /*deltaBeats*/) {}

    // A hosted plug-in places events inside a block itself (its MIDI buffer is sample-accurate)
    // and pays a fixed cost per render call, so the engine renders it once per block instead of
    // in segments between events (#436): before each event it sets eventOffset to the event's
    // sample offset within the next render(). Outside that it stays 0. Audio thread only.
    virtual bool takesTimedEvents() const { return false; }
    int32_t eventOffset = 0;
    // The MIDI channel of the next event, like eventOffset: 0 = the default (channel 1), 1..16 an
    // articulation's explicit channel (specs/085). The engine sets it before an articulation action
    // and puts it back to 0 after. Only a hosted plug-in reads it. Audio thread only.
    int32_t eventChannel = 0;
    // A MIDI program change (an articulation action, specs/085), 0..127, at eventOffset on
    // eventChannel. Built-in instruments have no programs and ignore it.
    virtual void programChange(int32_t /*program*/) {}
    // Whether articulation MIDI (keyswitch notes, controllers, programs) is meant for this
    // instrument (specs/085, FR-024). A built-in would play a keyswitch as a note, so it says no
    // and the engine sends it nothing; a hosted plug-in, or a rack holding one, says yes.
    virtual bool takesArticulations() const { return false; }
    // An articulation's keyswitch note (specs/085), at eventOffset on eventChannel. A plain
    // instrument takes it as a note; a rack hands it straight to the chains that take
    // articulations, past its zones, mono and chain MIDI effects — a switch is not a note to play.
    virtual void keyswitchOn(int32_t pitch, float velocity) { noteOn(pitch, velocity); }
    virtual void keyswitchOff(int32_t pitch) { noteOff(pitch); }

    // Note events (applied at segment boundaries by the engine for sample accuracy, or at
    // eventOffset — see takesTimedEvents).
    virtual void noteOn(int32_t pitch, float velocity) = 0;
    virtual void noteOff(int32_t pitch) = 0;
    // A note-off that carries its release velocity (0..1, from a MIDI note-off message); one
    // that doesn't use it gets a plain noteOff. Clip notes and keys without one send noteOff.
    virtual void noteOffVelocity(int32_t pitch, float /*velocity*/) { noteOff(pitch); }
    virtual void allNotesOff() = 0;

    // Per-note expression (MPE, see NoteExpression.h): dim is an ExprDim — ExprBend in
    // semitones, ExprPressure 0..1, ExprSlide 0..1 (0.5 = neutral). pitch −1 addresses the
    // whole instrument (a master-channel pitch wheel, channel pressure, CC74); there ExprBend
    // is the wheel normalized −1..+1 and the instrument scales it by its own bend range.
    // The engine applies these at segment boundaries, after the note-ons at the same offset,
    // so a note's initial expression lands right after the note-on that starts it.
    // A note-on resets that note's expression. Default: ignored (see supportsMpe).
    virtual void noteExpression(int32_t /*pitch*/, int32_t /*dim*/, float /*value*/) {}
    // True when noteExpression does something — the UI shows the MPE badge for it.
    virtual bool supportsMpe() const { return false; }

    // An instrument-wide MIDI controller (specs/020, MidiController.h): ctl 0..127 a CC,
    // kCtlPitchWheel, kCtlChannelPressure; value normalised (CC 0..1, wheel −1..+1). Applied
    // like expression, at segment boundaries. Default: the controllers every built-in already
    // understands go to the instrument-wide expression (wheel, pressure, CC74 slide, CC64
    // sustain — which instruments read as down at >= 0.5); the rest are ignored. A hosted
    // plug-in overrides this to receive every controller as the MIDI message itself.
    // The last value the engine delivered per controller (NaN = none since creation), kept on
    // the instrument because it outlives graph snapshots. Audio thread only: the stop reset
    // and "send on change" read it.
    // Relaxed atomics so a test / meter can read them from the message thread.
    std::atomic<float> deliveredCtl[kCtlCount];
    // Fold (specs/022): the Devices panel draws the instrument as a narrow strip. A view flag
    // saved with the project; message thread only.
    bool folded = false;
    // The preset this instrument was loaded from (specs/048): an engine preset tag index,
    // 0 = none. Message thread only.
    int32_t presetTag = 0;
    // Editor preview (specs/046): a hosted plug-in's window as it last looked, drawn behind
    // its card. Saved with the project; message thread only, like `folded`.
    EditorPreview editorPreview;
    Instrument();
    virtual void controller(int32_t ctl, float value);

    // The sustain pedal for instruments without a damper of their own (#99): while CC64 is
    // down the engine holds back their note-offs and sends them when it comes up, and a
    // re-struck held key is released right before it sounds again (Engine_Render.cpp,
    // playEvents / deliverExpr). An instrument that models the pedal itself (Keys, Mosaic, a
    // hosted plug-in) or ignores it on purpose (drums) returns true and is left alone.
    virtual bool handlesSustain() const { return false; }
    // True while every note it plays ends on its own (a sample that isn't looped), so a
    // note-off would only cut the sound short. A Drum Rack pad then plays its hit as a
    // one-shot, however short the MIDI note (#312); anything that would ring forever
    // without a note-off (a looped sample, a synth) still gets it.
    virtual bool playsOneShot() const { return false; }
    // The note-off a one-shot pad held back. The note still plays through, but if the
    // instrument stops playing one-shots mid-note (its loop turned on), it releases then
    // instead of ringing on.
    virtual void noteOffHeldBack(int32_t /*pitch*/) {}
    // The engine's damper state for this instrument. Written on the audio thread only; relaxed
    // atomics because a rack edit forks the rack on the message thread and carries them over.
    std::atomic<bool> pedalDown{false};
    std::atomic<uint64_t> pedalHeld[2] = {0, 0}; // released keys the pedal is holding, one bit per pitch
    std::atomic<uint8_t> pedalRelVel[128] = {}; // their release velocities (×127, 0 = none sent)

    // Add `frames` of interleaved stereo into `out`. Continues current voices.
    virtual void render(float* out, int32_t frames) = 0;

    // The card's on/off switch (#148). Off = the engine stops rendering the instrument (it
    // fades out over one block and releases its voices); its settings, the MIDI effects
    // before it and the audio effects after it are untouched. Atomic: set from the message
    // thread, read on the audio thread. offSettled is the audio thread's own note that the
    // fade-out has run.
    bool bypassed() const { return bypassed_.load(std::memory_order_relaxed); }
    void setBypassed(bool b) { bypassed_.store(b, std::memory_order_relaxed); }
    std::atomic<bool> offSettled{false}; // relaxed, like pedalDown

    // ---- output tap (#531) ------------------------------------------------------
    // The card's filter graph draws the spectrum of what the instrument plays. The audio
    // thread writes its mono sum into a ring only while a reader has asked recently
    // (tapBlocks_ counts blocks down from each read), so with no graph on screen it costs a
    // relaxed load per block. Relaxed atomics: the picture tolerates a torn block.
    static constexpr int kTapLen = 4096; // a power of two
    void tapOutput(const float* stereo, int32_t frames) {
        if (tapBlocks_.load(std::memory_order_relaxed) <= 0) return;
        tapBlocks_.fetch_sub(1, std::memory_order_relaxed);
        const uint32_t w = tapW_.load(std::memory_order_relaxed);
        for (int32_t i = 0; i < frames; ++i)
            tap_[(w + static_cast<uint32_t>(i)) & (kTapLen - 1)].store(0.5f * (stereo[i * 2] + stereo[i * 2 + 1]),
                std::memory_order_relaxed);
        tapW_.store(w + static_cast<uint32_t>(frames), std::memory_order_release);
    }
    // A block the instrument doesn't render (switched off): silence, so a reader doesn't
    // take the last sound before the switch for fresh output.
    void tapSilence(int32_t frames) {
        if (tapBlocks_.load(std::memory_order_relaxed) <= 0) return;
        tapBlocks_.fetch_sub(1, std::memory_order_relaxed);
        const uint32_t w = tapW_.load(std::memory_order_relaxed);
        for (int32_t i = 0; i < frames; ++i) tap_[(w + static_cast<uint32_t>(i)) & (kTapLen - 1)].store(0.0f, std::memory_order_relaxed);
        tapW_.store(w + static_cast<uint32_t>(frames), std::memory_order_release);
    }
    // The newest `maxN` output samples, oldest first (message thread); keeps the tap on.
    int32_t readOutput(float* out, int32_t maxN) const {
        if (!out || maxN <= 0) return 0;
        tapBlocks_.store(kTapHoldBlocks, std::memory_order_relaxed);
        const int32_t n = std::min<int32_t>(maxN, kTapLen);
        const uint32_t w = tapW_.load(std::memory_order_acquire);
        for (int32_t i = 0; i < n; ++i)
            out[i] = tap_[(w - static_cast<uint32_t>(n) + static_cast<uint32_t>(i)) & (kTapLen - 1)].load(std::memory_order_relaxed);
        return n;
    }

    // Musical transport for generative instruments (e.g. Nota Pendulum): the engine
    // calls this once per block before render() with the block's start beat,
    // samples-per-beat and whether the transport is rolling. Others ignore it.
    virtual void setTransport(double /*beatStart*/, double /*samplesPerBeat*/, bool /*playing*/) {}

    // Block-rate transport snapshot (tempo/position/play state/loop), pushed by the
    // engine right before render so hosted plugins can sync (AudioPlayHead). Built-ins
    // ignore it; a rack forwards it to its chain instruments/devices. Audio thread.
    virtual void setTransportInfo(const TransportInfo&) {}

    // --- Sidechain input ("React"): an instrument may listen to another track's
    // signal as a modulation source (Nota Flux). Mirrors the Device sidechain API.
    // The engine hands the source track's previous-block, post-fader interleaved
    // stereo just before render; a nullptr means "no source this block". Audio thread.
    void setRenderedSidechain(int32_t source) { scRenderedSource_.store(source, std::memory_order_relaxed); }
    int32_t renderedSidechainSource() const {
        const auto source = scRenderedSource_.load(std::memory_order_relaxed);
        return source == -2 ? sidechainSourceTrackId() : source;
    }
    virtual bool acceptsSidechain() const { return false; }
    virtual int32_t sidechainSourceTrackId() const { return -1; }
    virtual void setSidechainSourceTrackId(int32_t /*trackId*/) {}
    virtual void setSidechain(const float* /*interleaved*/, int32_t /*frames*/) {}
    // The part of the source track's instrument React listens to (specs/050), 0 = the whole
    // track; see Device::sidechainPart. Read by the engine.
    uint64_t sidechainPart() const { return scPart_.load(std::memory_order_relaxed); }
    void setSidechainPart(uint64_t part) { scPart_.store(part, std::memory_order_relaxed); }

    // --- Parts (specs/050): an instrument with several sounding parts — a Drum Rack's pads, an
    // Instrument Rack's chains (first level), Nota Rhythm's voices — lets a sidechain key listen
    // to one of them. A part has a stable id (survives reorder / insert / delete of others; 0 is
    // never a part) and a current index. Message thread, except setPartTaps.
    virtual int32_t partCount() const { return 0; }
    virtual uint64_t partId(int32_t /*index*/) const { return 0; }
    virtual int32_t partIndex(uint64_t /*id*/) const { return -1; }
    virtual std::string partName(int32_t /*index*/) const { return {}; }
    // Audio thread, right before a block's renders: the parts keys listen to this block and
    // where their signal goes. pre = the part before its own inserts, post = after its inserts
    // and its gain / pan, before the instrument sums it (stereo interleaved, the whole block,
    // ADDED into). The instrument copies the table; the engine clears it with (nullptr, 0).
    struct PartTap {
        uint64_t part;
        float* pre;
        float* post;
    };
    virtual void setPartTaps(const PartTap* /*taps*/, int32_t /*n*/) {}

    // The copy a multi-part instrument keeps. A block may render in several pieces (split at
    // MIDI events), so it also tracks where in the block the next piece starts: take(frames)
    // returns that offset and moves past the piece.
    class PartTaps {
      public:
        static constexpr int32_t kMax = 16; // == the engine's route pool
        void set(const PartTap* taps, int32_t n) {
            n_ = taps ? std::min(n, kMax) : 0;
            for (int32_t i = 0; i < n_; ++i) taps_[i] = taps[i];
            pos_ = 0;
        }
        bool any() const { return n_ > 0; }
        const PartTap* find(uint64_t part) const {
            for (int32_t i = 0; i < n_; ++i)
                if (taps_[i].part == part) return &taps_[i];
            return nullptr;
        }
        int32_t count() const { return n_; }
        const PartTap& at(int32_t i) const { return taps_[i]; }
        int32_t take(int32_t frames) {
            const int32_t p = pos_;
            pos_ += frames;
            return p;
        }

      private:
        PartTap taps_[kMax] = {};
        int32_t n_ = 0;
        int32_t pos_ = 0;
    };

    // Reported processing latency, for PDC (M3-7). 0 for built-ins.
    virtual int32_t latencySamples() const { return 0; }

    // Sleep contract : see Device::isIdle. An idle instrument
    // with no MIDI this block can skip rendering entirely. Defaults never-idle.
    virtual bool hasTail() const { return false; }
    virtual bool isIdle() const { return false; }
    // True when a sleeping instrument still needs render() called for cheap phase/clock continuity.
    virtual bool needsIdleRender() const { return false; }
    // True when render() is guaranteed to emit only silence in its current state (e.g. an idle
    // instrument or an unpopulated sample player with no sounding voices).
    virtual bool outputAlwaysSilent() const { return isIdle(); }
    virtual bool requiresActiveProcessing() const {
        return sleepMode() == dsp::PluginSleepMode::Never || editorOpen();
    }
    virtual void wake() {}
    virtual void setSleepMode(dsp::PluginSleepMode mode) {
        sleepMode_.store(mode, std::memory_order_release);
        const bool never = (mode == dsp::PluginSleepMode::Never);
        const bool prev = countedNeverSleep_.exchange(never, std::memory_order_acq_rel);
        if (prev != never) dsp::gNeverSleepDevices.fetch_add(never ? 1 : -1, std::memory_order_relaxed);
        wake();
    }
    virtual dsp::PluginSleepMode sleepMode() const {
        return sleepMode_.load(std::memory_order_relaxed);
    }

    // Currently sounding voice count, for a synth editor's voice meter. -1 = the
    // instrument doesn't expose one. Message-thread read of an audio-thread snapshot.
    virtual int32_t activeVoiceCount() const { return -1; }

    // Currently held notes (MIDI pitches), for generative editors that visualise the
    // input chord (e.g. Nota Pendulum). Writes up to maxN into out and returns the count
    // written; 0 = the instrument doesn't expose one. Message-thread read of a snapshot.
    virtual int32_t heldNotes(int32_t* /*out*/, int32_t /*maxN*/) const { return 0; }

    // Live visual telemetry (e.g. a harmonic spectrum for an FM editor). Writes up to
    // maxN floats into out and returns the count written; 0 = no scope. Message-thread
    // read of an audio-thread snapshot (the instrument keeps its own analysis buffer).
    virtual int32_t scopeRead(float* /*out*/, int32_t /*maxN*/) const { return 0; }

    // Instrument identity, for project save (M7-6): 0 = built-in Synth,
    // 1 = built-in Sampler, 2 = built-in Physical (Nota Physical),
    // -1 = hosted plugin / unknown. Message thread only.
    virtual int32_t kind() const { return -1; }

    // True when rendering this instrument runs a hosted plugin instance - the instrument
    // itself, or one nested in it (a rack's chains). Audio thread safe.
    virtual bool hostsPlugin() const { return kind() < 0; }

    // Same exclusive-per-block worker contract as Device::supportsParallelRender.
    // Unknown hosted instruments and hosted-containing racks remain serial.
    virtual bool supportsParallelRender() const { return !hostsPlugin(); }

    // False when what this instrument does in a block has to happen in that block's own time,
    // never ahead of it on the hybrid buffer's worker: External MIDI stamps its messages with the
    // current device block's clock, so rendered early its synth would hear them early.
    virtual bool supportsAheadRender() const { return true; }

    // Human-readable name (built-in "Synth"/"Sampler", or the hosted plugin's name).
    // Used to label the track. Message thread only.
    virtual const char* displayName() const { return "Instrument"; }

    // Stable plugin identifier for project save (M7-6c); empty for built-ins.
    // Hosted plugins return juce PluginDescription::createIdentifierString().
    // Message thread only.
    virtual std::string pluginIdentifier() const { return {}; }

    // A hosted plug-in loads after it is inserted (#979, specs/113): 0 loaded (or not a hosted
    // plug-in), 1 waiting for another plug-in, 2 loading, 3 not responding, 4 couldn't load;
    // the reason code (nota_device_plugin_load_reason_code) says why, with its argument (a
    // plug-in's name, the format's message). Actions: 1 keep waiting, 2 give up, 3 try again,
    // 4 abandon (the instrument left the project while it loaded). Message thread.
    virtual int32_t pluginLoadState() const { return 0; }
    virtual int32_t pluginLoadReasonCode() const { return 0; }
    virtual std::string pluginLoadReasonArg() const { return {}; }
    virtual void pluginLoadAction(int32_t /*action*/) {}

    // Native editor GUI (M3-4). No-op for built-in instruments; hosted plugins
    // open/hide their editor window. Must be called on the message thread.
    virtual void openEditor() {}
    virtual void closeEditor() {}
    // Whether the editor window is on screen (hidden by its close button counts as closed; audio-thread safe).
    virtual bool editorOpen() const { return false; }
    virtual void setEditorOpenForTest(bool /*open*/) {}

    // Opaque plugin state (M3-5), for project save/restore. Empty for built-ins.
    // Message thread only.
    virtual std::vector<uint8_t> getState() const { return {}; }
    virtual void setState(const uint8_t* data, int32_t size) {
        (void)data;
        (void)size;
    }

    // UI command channel for editors that manage state beyond the plugin params —
    // e.g. a drum machine's step patterns / voice selection. id/iarg/farg are
    // instrument-specific. Default no-op. Message thread.
    virtual void action(int32_t /*id*/, int32_t /*iarg*/, float /*farg*/) {}
    // The structural state those actions edit (Nota Twin's sequencer patterns), as bytes. When an
    // instrument has one, the engine records every action that changes it as an undo step and
    // undo hands the old bytes back through setEditState — no new instrument is published, so
    // sounding notes go on. Empty = the actions aren't undoable. Message thread.
    virtual std::vector<uint8_t> editState() const { return {}; }
    virtual void setEditState(const uint8_t* /*data*/, int32_t /*size*/) {}

    // Hosted-plugin parameter automation (M9-B). Values are normalized 0..1 and
    // identified by a stable string paramID (the index is version-unstable).
    // Built-ins expose none; plugin adapters surface their JUCE parameters.
    // count/id/name/indexOf are message-thread; get/set are called block-rate on
    // the audio thread by Engine::applyAutomation (see ARCHITECTURE.md § Automation).
    virtual int32_t pluginParamCount() const { return 0; }
    virtual std::string pluginParamId(int32_t index) const {
        (void)index;
        return {};
    }
    virtual std::string pluginParamName(int32_t index) const {
        (void)index;
        return {};
    }
    virtual float pluginParamGet(int32_t index) const {
        (void)index;
        return 0.0f;
    }
    // The plugin's own display text for the current value ("-12.0 dB"), and its default
    // (normalized). Message thread; empty / 0 when the device has no such param.
    virtual std::string pluginParamText(int32_t index) const {
        (void)index;
        return {};
    }
    virtual float pluginParamDefault(int32_t index) const {
        (void)index;
        return 0.0f;
    }
    virtual void pluginParamSet(int32_t index, float normalized) {
        (void)index;
        (void)normalized;
    }
    // Exact-time automation (specs/100): applyAutomation sets a lane's value at the block start
    // (pluginParamSet above), then hands the lane itself here with the block's span in beats, so
    // a param that switches something at a musical moment (a Rhythm bank, a Twin pattern) can
    // read the lane at that moment instead — the same at every block size. `lane` is valid only
    // during the call: copy what is needed (ParamLaneSteps), never keep it. Audio thread.
    virtual void pluginParamLane(int32_t index, const AutomationLane& lane, double beatFrom, double beatTo) {
        (void)index;
        (void)lane;
        (void)beatFrom;
        (void)beatTo;
    }
    virtual int32_t pluginParamIndexOfId(const std::string& id) const {
        (void)id;
        return -1;
    }
    // A stepped param (specs/100): how many values it takes — 0 for a continuous one, n ≥ 2 for
    // the values k / (n − 1) — and the name of value k ("A", "Pattern"; "" for none), so an
    // automation lane can draw and snap to its levels. Message thread.
    virtual int32_t pluginParamSteps(int32_t index) const {
        (void)index;
        return 0;
    }
    virtual std::string pluginParamStepText(int32_t index, int32_t step) const {
        (void)index;
        (void)step;
        return {};
    }
    // "Learn" (M9-B3): index of the parameter last moved in the plugin's own GUI
    // since the previous call, or -1. Consume-once (returns then clears).
    virtual int32_t lastTouchedPluginParam() { return -1; }
    // Automation write (M9-C): index of a parameter whose GUI gesture just began /
    // ended in the plugin's own editor, or -1. Consume-once. Lets Touch/Latch record
    // when the user grabs a knob in the plugin window.
    virtual int32_t takePluginGestureBegin() { return -1; }
    virtual int32_t takePluginGestureEnd() { return -1; }

    // Deep copy for track duplication (M9-follow-up). Built-ins are cloned by the
    // engine from `kind()`; hosted plugins re-instantiate here (fresh DSP instance +
    // copied state). Returns nullptr if the engine should handle it. Message thread.
    virtual std::shared_ptr<Instrument> clone() const { return nullptr; }

    // Which instrument this is, for the UI's per-card state (specs/043): every new instrument
    // (added, swapped in, copied, cloned) gets a fresh value; an edit that forks the object (a
    // rack) keeps it with adoptUid, and undo brings back the object with its own. Message thread.
    uint64_t uid() const { return uid_; }
    void adoptUid(const Instrument& from) { uid_ = from.uid_; }

    // Per-instrument CPU telemetry (on-demand clock gating on the audio thread).
    dsp::TelemetryMode telemetryMode() const noexcept { return telemetry_.mode(); }
    virtual void setTelemetryMode(dsp::TelemetryMode mode) { telemetry_.setMode(mode); }
    void observeTelemetry() const noexcept { telemetry_.observe(); }
    float telemetryCpuLoad() const noexcept { return telemetry_.cpuLoad(); }

  protected:
    dsp::DeviceTelemetry::ScopedBlockTimer blockTimer(int32_t frames, double sampleRate, double smoothing = 0.1) noexcept {
        return dsp::DeviceTelemetry::ScopedBlockTimer(telemetry_, frames, sampleRate, smoothing);
    }
    float readScopeCpuLoad() const noexcept { return telemetry_.observeAndReadCpu(); }
    void resetTelemetry() noexcept { telemetry_.reset(); }

  private:
    mutable dsp::DeviceTelemetry telemetry_;
    std::atomic<dsp::PluginSleepMode> sleepMode_{dsp::PluginSleepMode::Auto};
    std::atomic<bool> countedNeverSleep_{false};
    static uint64_t nextUid() {
        static std::atomic<uint64_t> next{1};
        return next.fetch_add(1, std::memory_order_relaxed);
    }
    std::atomic<bool> bypassed_{false};
    uint64_t uid_ = nextUid();
    std::atomic<int32_t> scRenderedSource_{-2};
    std::atomic<uint64_t> scPart_{0};

  private:
    static constexpr int kTapHoldBlocks = 400; // ≈ 1 s at 128-frame blocks after the last read
    std::atomic<float> tap_[kTapLen] = {};
    std::atomic<uint32_t> tapW_{0};
    mutable std::atomic<int32_t> tapBlocks_{0};
};

} // namespace nota
