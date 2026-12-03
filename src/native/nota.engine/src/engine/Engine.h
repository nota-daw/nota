// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// M1/M2 engine: transport, an immutable audio graph of audio + instrument
// tracks, a mixer, metronome, audio-file playback, and sample-accurate MIDI
// (built-in synth/sampler, live input, recording). Structural edits happen on
// the message thread and publish a new graph snapshot (Graph.h); the audio
// thread reads the current snapshot once per block and never allocates or
// locks (AR-6).

#pragma once

#include "audio_io/GamepadInput.h"
#include "audio_io/AudioBackend.h"
#include "audio_io/AudioConfig.h"
#include "audio_io/AudioInput.h"
#include "CommandQueue.h"
#include "dsp/core/AudioBufferView.h"
#include "dsp/core/DeviceTelemetry.h"
#include "dsp/core/RtAttributes.h"
#include "engine/AudioThreadPool.h"
#include "engine/CaptureRing.h"
#include "engine/RenderBusState.h"
#include "engine/SessionPass.h"
#include "engine/SnapshotHistory.h"
#include "EngineTypes.h" // queue payloads, undo model, control events (from this header)
#include "Graph.h"
#include "audio_io/MidiConfig.h"
#include "audio_io/MidiInput.h"
#include "audio_io/MidiOutput.h"
#include "engine/MidiOutService.h"
#include "audio_io/MidiParser.h"
#include "audio_io/MpeInput.h"
#include "engine/MidiSurface.h"
#include "audio_io/GamepadInput.h"
#include "media/SampleBuffer.h"
#include "engine/HybridBufferController.h"
#include "Transport.h"
#include "nota/nota_engine.h" // NotaNoteData
#include "devices/instruments/AuroraTable.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <deque>
#include <functional>
#include <cmath>
#include <limits>
#include <list>
#include <memory>
#include <map>
#include <mutex>
#include <unordered_map>
#include <string>
#include <thread>
#include <tuple>
#include <vector>

namespace nota {

class WavetableSynth;

// Live MIDI event (UI/CoreMIDI -> audio), lock-free down-queue.
class RackCore;       // shared rack guts (RackInstrument / RackDevice; see RackCore.h)
class ClipWarpStream; // offline warp-cache builder (WarpStream.h); held by unique_ptr in wb_
class RenderGraphExecutor;
struct MasterMidiSlice;
class HybridBufferController;

class Engine {
    friend class RenderGraphExecutor;
    friend class HybridBufferController;
  public:
    Engine();
    ~Engine();

    bool start();
    void stop();
    double sampleRate() const { return backend_ ? backend_->sampleRate() : 0.0; }
    bool isRunning() const { return backend_ && backend_->isRunning(); }
    // One block through the device callback's path, without a device (tests/benchmarks).
    void renderDeviceBlock(float* out, int32_t frames) { render(out, nullptr, frames); }
    // The same with the Cue bus (specs/089): `cue` may be null.
    void renderDeviceBlock(float* main, float* cue, int32_t frames) { render(main, cue, frames); }

    // --- output routing (specs/089) ---
    // Main and Cue's output pairs. Kept across device restarts and pushed to every backend
    // after it starts; takes effect on the next callback. False for an invalid routing.
    bool setOutputRouting(const OutputRouting& r);
    const OutputRouting& outputRouting() const { return outputRouting_; }
    // The open device's output channels (a test device when one is set).
    int32_t outputChannelCount() const;
    std::string outputChannelName(int32_t index) const;
    // kRoutingMainFellBack | kRoutingCueUnavailable for the routing against the open device.
    int32_t outputRoutingState() const;
    void setTestOutputDevice(int32_t channels) { outputTestChannels_ = std::max(0, channels); } // tests

    // --- audio device settings (M7-1) ---
    // The chosen device/rate/buffer live in config_ (persisted to audio.json)
    // and are applied on start(). Enumeration + apply are thin passthroughs.
    const AudioConfig& audioConfig() const { return config_; }
    void setAudioOutputDevice(const std::string& uid);
    void setAudioInputDevice(const std::string& uid);
    void setAudioSampleRate(double sr);
    void setAudioBufferFrames(int32_t frames);
    void setAudioWasapiExclusive(bool on); // Windows/WASAPI only
    // Persist current config and restart the backend so it takes effect.
    bool applyAudioConfig();
    // True if the last backend start() requested WASAPI exclusive mode but the
    // device refused it and the backend fell back to shared mode. Always false
    // on platforms without exclusive mode. Read after applyAudioConfig() / start().
    bool audioExclusiveFallback() const { return backend_ ? backend_->exclusiveFallback() : false; }
    bool audioSilentFallback() const { return backend_ ? backend_->silentFallback() : false; }
    int32_t bufferFrames() const { return backend_ ? backend_->bufferFrames() : 0; }

    // --- ASIO (Windows; specs/049) ---
    // Staged like the rest of the config; applyAudioConfig() persists and restarts. Off
    // Windows the setters change nothing (the native backend is the only system).
    void setAudioSystem(AudioSystem system);
    void setAsioDriver(const std::string& clsid, const std::string& name);
    void setAsioPair(bool input, int32_t firstChannel);
    // What actually runs: Wasapi after a failed ASIO start fell back (FR-011).
    AudioSystem activeAudioSystem() const { return activeSystem_; }
    // Why the last ASIO start failed ("" if it didn't, or ASIO wasn't asked for).
    const std::string& audioFallbackReason() const { return audioFallbackReason_; }
    // Device event since the last call (0 none, 1 reset requested, 2 driver failed).
    // A driver that stopped calling back makes the next start skip ASIO once (FR-011).
    int32_t pollAudioDeviceEvent();
    int32_t audioInputLatencyFrames() const { return backend_ ? backend_->inputLatencyFrames() : 0; }
    int32_t audioOutputLatencyFrames() const { return backend_ ? backend_->outputLatencyFrames() : 0; }

    // Where a hardware take really starts once the device's round-trip latency is taken
    // out (research R7): `latencyFrames` earlier, in device frames. A take that would
    // start before beat 0 stays at 0 and drops its first frames instead (`trimFrames`).
    static double latencyCompensatedStart(double startBeat, int32_t latencyFrames, double samplesPerBeat,
                                          double* trimFrames);

    // --- MIDI device settings (M7-2) ---
    // Which inputs the engine listens to; persisted as a blocklist of disabled
    // uids in midi.json (empty = all on). Setters stage midiConfig_; apply
    // reopens the CoreMIDI port (no audio-backend restart needed).
    const MidiConfig& midiConfig() const { return midiConfig_; }
    void setMidiInputEnabled(const std::string& uid, bool enabled);
    bool midiInputEnabled(const std::string& uid) const;
    // MPE input (MpeInput.h): channels per MPE zones, and the member channels' default bend
    // range in semitones. Staged like the inputs; applyMidiConfig persists + reconnects.
    void setMpe(bool enabled, int32_t bendRange) {
        midiConfig_.mpe = enabled;
        midiConfig_.mpeBendRange = std::clamp(bendRange, 1, 96);
    }
    bool applyMidiConfig();

    // MIDI-learn: drain up to `max` incoming CC/note-on events captured since the
    // last call into `out`. Returns the count written. Called from the UI tick.
    int32_t pollControlEvents(ControlEvent* out, int32_t max);

    // --- control surfaces (specs/051) ---
    // Connected inputs (real, then test ports) with their paired outputs. Rebuilt on every
    // call; the strings stay valid until the next one. Message thread.
    const std::vector<MidiInput::PortInfo>& midiPorts();
    const std::vector<MidiInput::PortInfo>& midiPortRows() const { return midiPortRows_; } // last midiPorts()
    // Every MIDI output (specs/115), then the test ports' outputs. Message thread; the rows stay
    // valid until the next call.
    const std::vector<MidiOutput::Destination>& midiOutputPorts();
    const std::vector<MidiOutput::Destination>& midiOutputRows() const { return midiOutputRows_; }
    bool setMidiClaims(const MidiClaimEntry* claims, int32_t count) { return midiSurface_.setClaims(claims, count); }
    void setMidiLearnListening(bool on) { midiSurface_.setLearnListening(on); }
    int32_t pollSurfaceEvents(SurfaceEvent* out, int32_t max) { return midiSurface_.pollEvents(out, max); }
    uint32_t surfaceDropped() const { return midiSurface_.dropped(); }
    int32_t pollMidiSysex(int32_t* outSource, uint8_t* out, int32_t cap) {
        return midiSurface_.pollSysex(outSource, out, cap);
    }
    // Sends to the output with `outputUid` (opened on first use); an identity request opens
    // the SysEx window of every input paired with that output. Message thread.
    bool midiSend(const std::string& outputUid, const uint8_t* data, int32_t len);
    // Test ports (MCP controller_inject): a virtual input + loopback output. Message thread.
    int32_t addTestMidiPort(const std::string& name);
    bool injectTestMidi(int32_t source, const uint8_t* data, int32_t len);
    int32_t takeTestMidiSent(int32_t source, uint8_t* out, int32_t cap);
    // specs/115 test hooks. Remove: the port's input and output go away as if unplugged (adding
    // it again by name brings both back on the same source). Read: drain the messages sent to
    // its output, each with the time it was due (ns on the engine's render clock).
    bool removeTestMidiPort(const std::string& name);
    int32_t readTestMidiOutput(const std::string& name, uint8_t* bytes, int32_t bytesCap, uint64_t* dueNs,
        int32_t* lens, int32_t maxMsgs);
    // Called by whoever delivers to a "test:" output (the MIDI out thread, midiSend): false when
    // there is no such port or it is removed. Any thread but the audio thread.
    bool deliverTestMidi(const std::string& outputUid, const uint8_t* data, int32_t len, uint64_t dueNs);
    // Test ports coming and going, added to MidiInput::portsGeneration (nota_midi_ports_generation).
    static uint32_t testPortsGeneration();

    // --- gamepad input (live note source) ---
    // The pad runs on its own IOKit thread and queues button edges; the UI
    // polls them and turns them into note_on/note_off calls (same path as the
    // computer keyboard). Start/stop mirror the engine lifecycle.
    void startGamepadInput();
    void stopGamepadInput();
    int32_t gamepadCount() const;
    void gamepadInfo(int32_t i, const char** outUid, const char** outName) const;
    int32_t pollGamepadEvents(GamepadInput::ButtonEvent* out, int32_t max);
    int32_t gamepadAxisValues(int32_t pad, int32_t* out, int32_t max) const;

    // --- audio preview / audition (M7-4a) ---
    // Decode a file and mix it into the live output without a track, so the
    // browser can audition samples. One preview at a time.
    bool previewFile(const std::string& path, double startSeconds = 0.0);
    void stopPreview();
    void setPreviewLoop(bool on) { previewLoop_.store(on, std::memory_order_relaxed); }
    void setPreviewGain(float g) { previewGain_.store(g < 0.0f ? 0.0f : g, std::memory_order_relaxed); }
    double previewPosition() const { return previewPosSec_.load(std::memory_order_relaxed); }
    bool isPreviewActive() const { return previewActive_.load(std::memory_order_relaxed); }
    bool previewSelfTest(); // feed a synthetic buffer, render offline, no device
    // Preset audition: rendered buffers (see Audition.h) kept by key in a small LRU, so
    // stepping back through a list replays without a re-render. Message thread.
    void auditionStore(const std::string& key, std::shared_ptr<SampleBuffer> buf);
    bool auditionCached(const std::string& key) const;
    bool previewCached(const std::string& key, double startSeconds); // false = not cached
    // The last `n` (≤ kPreviewScope) mono samples the preview voice played, oldest first.
    int32_t previewScope(float* out, int32_t n) const;
    static constexpr int32_t kPreviewScope = 4096;

    // --- xrun / dropout telemetry (M7-8) ---
    // The backend's overload listener bumps this off the RT thread; the UI polls
    // the running total each tick and surfaces a non-fatal message.
    void notifyXrun() { xruns_.fetch_add(1, std::memory_order_relaxed); }
    int32_t xrunCount() const { return xruns_.load(std::memory_order_relaxed); }
    bool xrunSelfTest(); // device-free: notifyXrun bumps the count by one
    bool graphRetireSelfTest(); // device-free: a replaced graph is freed two renders later

    // --- DSP load (Phase 11): RT render time / block budget, smoothed 0..1 ---
    float cpuLoad() const { return cpuLoad_.load(std::memory_order_relaxed); }

    // --- built-in device CPU telemetry mode (message thread writes, RT reads atomically) ---
    void setTelemetryMode(dsp::TelemetryMode mode);
    dsp::TelemetryMode telemetryMode() const { return telemetryMode_.load(std::memory_order_relaxed); }
    // Parallel render threads (the audio thread helps too): n < 0 = default, 0 = none.
    // Device stopped only (message thread); false while it runs.
    bool setRenderThreads(int n);
    int renderThreads() const { return pool_->workerCount(); }
    double renderThreadsCpuSeconds() const { return pool_->workersCpuSeconds(); }

    // --- Streaming disk audio sources & hybrid anticipative buffering (Phase 6, #1050) ---
    void setStreamThresholdBytes(int64_t bytes);
    int64_t streamThresholdBytes() const { return streamThresholdBytes_.load(std::memory_order_acquire); }
    void setSampleLoadPolicy(SampleLoadPolicy policy);
    SampleLoadPolicy sampleLoadPolicy() const {
        return static_cast<SampleLoadPolicy>(sampleLoadPolicy_.load(std::memory_order_acquire));
    }
    AudioDecodeOptions decodeOptions() const noexcept {
        return {sampleLoadPolicy(), streamThresholdBytes()};
    }
    bool isSampleStreaming(int64_t sampleId) const;
    void streamingStats(NotaStreamingStats& out) const;

    void setHybridBufferingMode(HybridBufferMode mode);
    HybridBufferMode hybridBufferingMode() const {
        return hybrid_ ? hybrid_->mode() : HybridBufferMode::Off;
    }
    HybridBufferStats hybridStats() const {
        return hybrid_ ? hybrid_->stats() : HybridBufferStats{};
    }

    // --- parameter automation (M9) ---
    // Device-free: interpolation + block-rate apply write the target atomic.
    bool automationSelfTest();
    int32_t tempoLaneSelfTest(); // specs/099: master Tempo lane -> tempo map; 0 = pass, else the failed check
    int32_t masterAutomationSelfTest(); // specs/099: master Pan / device lanes; 0 = pass, else the failed check
    bool automationCurveSelfTest(); // M9-D: per-segment curvature shaping

    // --- CV modulation (Phase 3, Modular editor) ---
    // Modulator sources (LFO) + edges to built-in device params on the same track.
    // Add/remove are structural (clone + republish); field/depth/mode edits hit the
    // live object's atomics. Applied block-rate in mixGraph around the mix (base is
    // the device atomic, restored each block so the UI keeps seeing it).
    int32_t addModulator(int32_t trackId, int32_t kind);
    bool removeModulator(int32_t trackId, int32_t modId);
    int32_t modulatorCount(int32_t trackId) const;
    int32_t modulatorIdAt(int32_t trackId, int32_t index) const;
    int32_t modulatorKind(int32_t trackId, int32_t modId) const;
    float modulatorGet(int32_t trackId, int32_t modId, int32_t field) const;
    void modulatorSet(int32_t trackId, int32_t modId, int32_t field, float value);
    float modulatorValue(int32_t trackId, int32_t modId) const;                            // live output for viz
    int32_t modulatorScope(int32_t trackId, int32_t modId, float* values, float* dts, int32_t cap) const; // CV scope history, newest cap entries
    int32_t setRoutingCv(int32_t owner, uint64_t linkId, const NotaCvRoute& route);
    uint64_t routingCvId(int32_t owner, int32_t index) const;
    bool removeRoutingCv(int32_t owner, uint64_t linkId);
    bool setRoutingModInput(int32_t track, int32_t target, int32_t field, int32_t source);
    int32_t addCvLink(int32_t trackId, int32_t modId, int32_t device, int32_t param);
    // Cross-track: the modulator lives on trackId; the target param is on targetTrack
    // (-1 = trackId itself). The link is owned by the modulator's track.
    int32_t addCvLinkTo(int32_t trackId, int32_t modId, int32_t targetTrack, int32_t device, int32_t param);
    // Param → param: a source param (srcDevice/srcParam on trackId) drives a target param.
    int32_t addCvLinkFromParam(int32_t trackId, int32_t srcDevice, int32_t srcParam, int32_t targetTrack,
        int32_t targetDevice, int32_t targetParam);
    // Target kind (0 device, 1 instrument, 2 MIDI-FX) variants for modulator/param sources.
    int32_t addCvLinkToTarget(int32_t trackId, int32_t modId, int32_t targetKind, int32_t targetTrack,
        int32_t targetDevice, int32_t targetParam);
    int32_t addCvLinkFromParamToTarget(int32_t trackId, int32_t srcDevice, int32_t srcParam, int32_t targetKind,
        int32_t targetTrack, int32_t targetDevice, int32_t targetParam);
    bool paramModulated(int32_t targetKind, int32_t trackId, int32_t device, int32_t param) const;
    bool removeCvLink(int32_t trackId, int32_t index);
    int32_t cvLinkCount(int32_t trackId) const;
    int32_t cvLinkSource(int32_t trackId, int32_t index) const;
    int32_t cvLinkSourceKind(int32_t trackId, int32_t index) const;
    int32_t cvLinkSourceDevice(int32_t trackId, int32_t index) const;
    int32_t cvLinkSourceParam(int32_t trackId, int32_t index) const;
    int32_t cvLinkTargetKind(int32_t trackId, int32_t index) const;
    int32_t cvLinkTargetTrack(int32_t trackId, int32_t index) const;
    int32_t cvLinkDevice(int32_t trackId, int32_t index) const;
    int32_t cvLinkParam(int32_t trackId, int32_t index) const;
    float cvLinkDepth(int32_t trackId, int32_t index) const;
    int32_t cvLinkMode(int32_t trackId, int32_t index) const;
    float cvLinkBase(int32_t trackId, int32_t index) const; // modulation centre value
    void setCvLinkDepth(int32_t trackId, int32_t index, float depth);
    void setCvLinkMode(int32_t trackId, int32_t index, int32_t mode);
    void setCvLinkBase(int32_t trackId, int32_t index, float base);
    bool deviceParamModulated(int32_t trackId, int32_t device, int32_t param) const;
    bool modulationSelfTest();
    bool rackSelfTest();       // Instrument Rack: chains sum, macros map, blob round-trips
    bool rackDeviceSelfTest(); // Audio Effect Rack: pass-through, parallel sum, blob round-trips
    bool timedEventsSelfTest(); // #436: a hosted plug-in renders once per block, events at their offsets
    int32_t articulationSelfTest(); // specs/085: articulation scheduling + delivery; 0 = pass, else the failed check
    bool drumRackSelfTest();   // Drum Rack: notes route only to the matching pad chain
    // Lane CRUD — structural (snapshot + undo). addAutomationLane returns the lane
    // index, reusing an existing lane on the same target. get/set use the ABI point
    // struct; getAutomationPoints(out=null) returns the count.
    int32_t addAutomationLane(int32_t trackId, int32_t target, int32_t deviceIndex, int32_t paramIndex);
    int32_t automationLaneCount(int32_t trackId) const;
    bool automationLaneInfo(int32_t trackId, int32_t laneIndex, int32_t* outTarget, int32_t* outDeviceIndex,
        int32_t* outParamIndex, int32_t* outPointCount) const;
    int32_t getAutomationPoints(int32_t trackId, int32_t laneIndex, NotaAutomationPoint* out, int32_t cap) const;
    bool setAutomationPoints(int32_t trackId, int32_t laneIndex, const NotaAutomationPoint* pts, int32_t count);
    bool setAutomationPointsLive(int32_t trackId, int32_t laneIndex, const NotaAutomationPoint* pts, int32_t count);
    bool setAutomationPointsImpl(
        int32_t trackId, int32_t laneIndex, const NotaAutomationPoint* pts, int32_t count, bool undoCheckpoint);
    bool removeAutomationLane(int32_t trackId, int32_t laneIndex);

    // Master-volume automation (graph-level, not tied to a track). One lane applied
    // to the master gain in applyAutomation; persisted in `.nota` v5.
    int32_t masterVolumeAutomationCount() const;
    int32_t getMasterVolumeAutomation(NotaAutomationPoint* out, int32_t cap) const;
    // live: no undo checkpoint (a drag's later moves — the first write checkpointed).
    bool setMasterVolumeAutomation(const NotaAutomationPoint* pts, int32_t count, bool live = false);

    // Per-clip volume envelope (M9 follow-up): 0..1 curve in clip-local beats that
    // multiplies the audio clip's output. get(out=null) returns the point count.
    int32_t getAudioClipVolumeEnvelope(int32_t trackId, int32_t clipIndex, NotaAutomationPoint* out, int32_t cap) const;
    bool setAudioClipVolumeEnvelope(int32_t trackId, int32_t clipIndex, const NotaAutomationPoint* pts, int32_t count);
    int32_t getAudioClipPanEnvelope(int32_t trackId, int32_t clipIndex, NotaAutomationPoint* out, int32_t cap) const;
    bool setAudioClipPanEnvelope(int32_t trackId, int32_t clipIndex, const NotaAutomationPoint* pts, int32_t count);
    // MIDI clip envelopes (kind: 0 = velocity, 1 = volume; 0..1 in clip-local beats).
    int32_t getMidiClipEnvelope(
        int32_t trackId, int32_t clipIndex, int32_t kind, NotaAutomationPoint* out, int32_t cap) const;
    bool setMidiClipEnvelope(
        int32_t trackId, int32_t clipIndex, int32_t kind, const NotaAutomationPoint* pts, int32_t count);
    // Clip controller curves (specs/020). slot: false = arrangement clip `index`, true = the
    // Session slot of scene `index`. set: count 0 removes the curve; one undo step.
    int32_t ctlList(int32_t trackId, bool slot, int32_t index, int32_t* out, int32_t cap) const;
    int32_t ctlGet(int32_t trackId, bool slot, int32_t index, int32_t ctl, NotaAutomationPoint* out, int32_t cap) const;
    bool ctlSet(int32_t trackId, bool slot, int32_t index, int32_t ctl, const NotaAutomationPoint* pts, int32_t count);
    float deliveredController(int32_t trackId, int32_t ctl) const;
    int32_t midiCtlSelfTest();

    // --- hosted-plugin parameter automation (M9-B) ---
    // deviceIndex < 0 = the track's instrument; otherwise the effect at that index.
    // Params are normalized 0..1, identified by a stable string paramId.
    bool pluginAutomationSelfTest(); // device-free structural check
    int32_t pluginParamCount(int32_t trackId, int32_t deviceIndex) const;
    std::string pluginParamId(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;
    // A param index saved before a built-in's layout grew (Nota Twin, #531), as it is today.
    int32_t pluginParamIndexFromV1(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;
    std::string pluginParamName(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;
    std::string pluginParamText(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;
    float pluginParamDefault(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;
    int32_t pluginParamSteps(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;       // specs/100
    std::string pluginParamStepText(int32_t trackId, int32_t deviceIndex, int32_t paramIndex, int32_t step) const;
    float pluginParamGet(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;
    void pluginParamSet(int32_t trackId, int32_t deviceIndex, int32_t paramIndex, float normalized);
    int32_t pluginParamIndexOfId(int32_t trackId, int32_t deviceIndex, const std::string& id) const;
    int32_t lastTouchedPluginParam(int32_t trackId, int32_t deviceIndex); // "Learn" (M9-B3)
    // Add (or reuse) a PluginParam lane; resolves paramId -> current index now.
    int32_t addPluginAutomationLane(int32_t trackId, int32_t deviceIndex, const char* paramId);
    std::string automationLaneParamId(int32_t trackId, int32_t laneIndex) const;
    // Nested addresses for save / load (specs/044): a path is (chain index, slot) in the rack at
    // the lane's / link's / Arp target's device index; chain index -1 = track level.
    bool automationLanePath(int32_t trackId, int32_t laneIndex, int32_t* chainIndex, int32_t* slot) const;
    int32_t addNestedAutomationLane(int32_t trackId, int32_t target, int32_t host, int32_t chainIndex, int32_t slot,
        int32_t paramIndex, const char* paramId);
    bool cvLinkPath(int32_t trackId, int32_t index, int32_t* srcChain, int32_t* srcSlot, int32_t* tgtChain,
        int32_t* tgtSlot) const;
    int32_t addNestedCvLink(int32_t trackId, int32_t sourceKind, int32_t modId, int32_t srcDev, int32_t srcChain,
        int32_t srcSlot, int32_t srcParam, int32_t targetKind, int32_t targetTrack, int32_t targetDevice,
        int32_t tgtChain, int32_t tgtSlot, int32_t targetParam);
    bool midiEffectCcDestPath(int32_t trackId, int32_t index, int32_t* chainIndex, int32_t* slot) const;
    bool setMidiEffectCcDestPath(int32_t trackId, int32_t index, int32_t chainIndex, int32_t slot);
    // The uid of chain `chainIndex` of the rack at `host` on trackId (0 if none), and back.
    uint64_t nestedChainUid(int32_t trackId, int32_t host, int32_t chainIndex) const;
    // What lives on chain children and must survive save / load outside the rack blob, whose
    // track ids and chain uids don't (specs/044): an Arp's CC target (dest as device, chain
    // index, slot) and a child's sidechain key (slot >= 0 a device, -1 the chain instrument).
    // The setters edit the live child like the track-level ones (no undo; project load).
    bool rackChainMidiCcDest(int32_t t, int32_t host, int32_t chain, int32_t idx, int32_t* dev, int32_t* destChain,
        int32_t* destSlot, int32_t* param, float* depth) const;
    bool rackChainMidiSetCcDest(int32_t t, int32_t host, int32_t chain, int32_t idx, int32_t dev, int32_t destChain,
        int32_t destSlot, int32_t param, float depth);
    bool rackChainAcceptsSidechain(int32_t t, int32_t host, int32_t chain, int32_t slot) const; // #643
    bool rackChainSidechain(int32_t t, int32_t host, int32_t chain, int32_t slot, int32_t* src, int32_t* tapPre,
        float* gainDb, float* mix) const;
    int32_t rackChainSetSidechain(int32_t t, int32_t host, int32_t chain, int32_t slot, int32_t src, int32_t tapPre,
        float gainDb, float mix);
    bool rackChainSidechainPart(int32_t t, int32_t host, int32_t chain, int32_t slot, int32_t* part) const;
    int32_t rackChainSetSidechainPart(int32_t t, int32_t host, int32_t chain, int32_t slot, int32_t part);
    int32_t rackChainSetKey(int32_t t, int32_t host, int32_t chain, int32_t slot, int32_t src, int32_t part,
        int32_t tapPre, float gainDb, float mix);
    int32_t nestedChainIndex(int32_t trackId, int32_t host, uint64_t uid) const;

    // --- automation write / record (M9-C) ---
    // There are no record modes. Lanes always play back; recording is contextual:
    // with the transport record engaged, a control gesture writes into that target's
    // lane. begin/end bracket the gesture — a mouse gesture stops writing on release,
    // a latching one (hardware knob / MIDI / gamepad) keeps writing until the
    // transport stops. With record off, touching a parameter that already carries
    // automation *overrides* its lane so the hand leads, until reenableAutomation().
    // Sampling happens in poll() while playing; suppressRead lets the control lead.
    void setAutomationRecord(bool on);
    bool automationRecord() const { return autoRecord_.load(std::memory_order_relaxed); }
    void beginAutomationWrite(
        int32_t trackId, int32_t target, int32_t deviceIndex, int32_t paramIndex, const char* paramId, bool latch);
    void endAutomationWrite(
        int32_t trackId, int32_t target, int32_t deviceIndex, int32_t paramIndex, const char* paramId);
    void reenableAutomation(); // hand the overridden lanes back to playback
    bool automationOverridden() const { return !overrides_.empty(); }
    bool automationWriteSelfTest();       // device-free: touch, latch, override/re-enable
    bool automationDeviceRemapSelfTest(); // lanes follow their device on move/remove

    // --- debug oscillator (M0) ---
    void setToneEnabled(bool enabled);
    void setFrequency(float hz);

    // --- transport (M1) ---
    void transportPlay();
    void transportStop();
    // Count-in: N bars of clicks before the transport rolls (0 = off). Only a user Play
    // (transportPlayCountIn) and a Record from stop use it — exports / freezes / session
    // launches roll immediately. The clicks sound whether or not the metronome is on.
    void setCountInBars(int32_t bars) { countInBars_.store(std::clamp(bars, 0, 8), std::memory_order_relaxed); }
    // Loop record mode (#29): false = overdub (every loop pass adds to the take), true = replace
    // (the first fresh note of a pass removes what earlier passes of this take recorded).
    // Arrangement MIDI takes only; latched by the audio thread at take start and at each wrap.
    void setLoopRecordReplace(bool on) { loopRecordReplace_.store(on, std::memory_order_relaxed); }
    bool loopRecordReplace() const { return loopRecordReplace_.load(std::memory_order_relaxed); }
    int32_t countInBars() const { return countInBars_.load(std::memory_order_relaxed); }
    void transportPlayCountIn();
    // Beats of count-in still to click (0 = not counting in). UI poll.
    double countInBeatsRemaining() const { return uiCountIn_.load(std::memory_order_relaxed); }
    // Session vs Arrangement (M5): the Arrangement is "active" when the main Play (or an
    // arrangement record) started it. Launching a Session clip starts the clock WITHOUT
    // activating the Arrangement, so non-session tracks stay silent (session-only jam).
    // backToArrangement stops every session clip and hands all tracks back to the timeline.
    bool arrangementActive() const { return arrangementActive_.load(std::memory_order_relaxed); }
    void backToArrangement();
    // False (nothing changes) while the master Tempo lane drives the tempo (specs/099).
    bool setBpm(double bpm);
    double bpm() const;
    void setTimeSignature(int num, int denom);
    void setLoop(bool enabled, double startBeat, double endBeat);
    void setMetronome(bool on);
    void seekBeats(double beat);
    double positionBeats() const { return transport_.uiPositionBeats(); }
    bool transportSnapshot(NotaTransportSnapshot& out) const { return transport_.presentationSnapshot(out); }
    bool isPlaying() const { return transport_.uiIsPlaying(); }
    // Message-thread mirror of the loop region (for UI display; the audio thread
    // gets the range via the command queue).
    bool loopEnabled() const { return loopEnabled_; }
    double loopStart() const { return loopStart_; }
    double loopEnd() const { return loopEnd_; }

    // --- mixer ---
    void setMasterVolume(float v) { masterVolume_.store(v, std::memory_order_relaxed); }
    // Master pan (specs/099), -1..1: the master track's pan, applied after the master chain.
    void setMasterPan(float p) { setTrackPan(kMasterTrackId, std::clamp(p, -1.0f, 1.0f)); }
    float masterPan() const;
    // Reserved id for the master effect chain (not a real track in the graph list). The
    // device/name/colour ops accept it via findTrackAuthoring, so the UI drives the master
    // chain through the same path as any track. Large so it never collides with real ids.
    static constexpr int32_t kMasterTrackId = 1000000;
    int32_t masterTrackId() const { return kMasterTrackId; }

    // --- structural edits: audio (M1) ---
    int32_t addAudioTrack();
    int32_t addAudioClip(int32_t trackId, const std::string& path, double startBeat);
    // Places an already-decoded buffer (background import) — no disk I/O on this thread.
    int32_t addAudioClipBuffer(int32_t trackId, std::shared_ptr<SampleBuffer> sample, double startBeat);
    // Paste Bounced Audio: places device-rate interleaved-stereo PCM on an audio track at
    // startBeat as a new (unwarped) clip, overwriting whatever it covers. One undo step.
    // Returns the clip index, or -1 (not an audio track / empty buffer).
    int32_t pasteAudioFrames(
        int32_t trackId, const float* interleaved, int64_t frames, double startBeat, const std::string& name);
    void setTrackVolume(int32_t trackId, float v);
    void setTrackPan(int32_t trackId, float p);
    void setTrackMute(int32_t trackId, bool m);
    void setTrackSolo(int32_t trackId, bool s);
    // Cue (specs/089): any number of tracks; their post-device, pre-fader signals sum into the
    // Cue bus at the Cue level. Never changes Main. trackCue: 1 / 0, -1 for no such track.
    bool setTrackCue(int32_t trackId, bool on);
    int32_t trackCue(int32_t trackId) const;
    void setCueVolume(float gain) { cueGain_.store(std::clamp(gain, 0.0f, 2.0f), std::memory_order_relaxed); }
    float cueVolume() const { return cueGain_.load(std::memory_order_relaxed); }
    void cueMeter(float& pkL, float& pkR, float& rmsL, float& rmsR) const {
        pkL = cuePeakL_.load(std::memory_order_relaxed);
        pkR = cuePeakR_.load(std::memory_order_relaxed);
        rmsL = cueRmsL_.load(std::memory_order_relaxed);
        rmsR = cueRmsR_.load(std::memory_order_relaxed);
    }
    // Where the metronome and count-in clicks go (0 Main, 1 Cue, 2 both) and their level.
    void setClickDestination(int32_t d) { clickDest_.store(std::clamp(d, 0, 2), std::memory_order_relaxed); }
    int32_t clickDestination() const { return clickDest_.load(std::memory_order_relaxed); }
    void setClickVolume(float gain) { clickGain_.store(std::clamp(gain, 0.0f, 2.0f), std::memory_order_relaxed); }
    int32_t trackCount() const;
    // Track lifecycle (context menu). duplicateTrack deep-copies everything
    // (mixer, sends, clips, session, automation, fresh instrument/devices —
    // plugins re-instantiate with state) and inserts the copy after the source;
    // returns the new id (or -1). removeTrack drops it. Both checkpoint undo.
    int32_t duplicateTrack(int32_t trackId);
    // A new last regular track built like trackId: the same instrument, MIDI effects, devices,
    // mixer and sends, but no clips, Session clips or automation, top level, default name and
    // colour, not armed. Where clips dragged below the last track land (#301). New id or -1
    // (unknown id, a return, a group, or an instrument / device that didn't copy). Checkpoints undo.
    int32_t addTrackLike(int32_t trackId);
    bool removeTrack(int32_t trackId);
    // Reorders a non-return track to toIndex within the regular (non-return) track list;
    // returns/master keep their slots. Checkpoints undo. No-op for return tracks.
    bool moveTrack(int32_t trackId, int32_t toIndex);

    // --- freeze (M7) --------------------------------------------------------
    // Freezing bounces a track's post-device, pre-fader audio to a buffer and plays
    // it back instead of the live instrument+device chain (CPU relief); the mixer
    // strip stays live. beginFreeze allocates + arms the capture — the CALLER must
    // have the backend stopped and then pump renderOffline() for the returned frame
    // count (the capture is filled inside mixGraph). endFreeze publishes the frozen
    // track; cancelFreeze aborts without freezing. Not undoable (a view toggle).
    int64_t beginFreeze(int32_t trackId, double lengthBeats, double tailSec = 2.0, double startBeat = 0.0); // capture frames, or 0 on failure
    void endFreeze(int32_t trackId);
    void cancelFreeze();
    // Paste Bounced Audio (⌘⇧V): copies the armed capture's rendered frames into out (up to
    // capFrames, interleaved stereo) and disarms it WITHOUT freezing the track — a one-shot
    // bounce of the track's post-device, pre-fader sound. Returns the frames copied.
    int64_t takeFreezeCapture(float* out, int64_t capFrames);
    void unfreeze(int32_t trackId); // drop the buffer, go back to live
    bool trackFrozen(int32_t trackId) const;
    // Opaque frozen-audio blob for project save/restore (header + interleaved PCM).
    // get copies up to `cap` bytes and returns the full size (out=NULL probes size);
    // set restores + marks the track frozen. Empty when the track isn't frozen.
    int32_t freezeGetState(int32_t trackId, uint8_t* out, int32_t cap) const;
    void freezeSetState(int32_t trackId, const uint8_t* data, int32_t size);

    // --- track groups (submix buses) ---
    // A Group track sums its child tracks (leaves or nested groups) and runs them through
    // its own device chain + fader/pan before the master. Membership is the child's groupId.
    int32_t addGroupTrack();                              // empty top-level group
    int32_t createGroup(const int32_t* ids, int32_t n);   // group these tracks; returns group id
    bool ungroup(int32_t groupId);                        // dissolve; children reparent up one level
    bool setTrackGroup(int32_t trackId, int32_t groupId); // move track into groupId (-1 = top-level)
    enum class MainOutputResult : int32_t { Ok, InvalidSource, InvalidDestination, IncompatibleDestination, Cycle };
    MainOutputResult setTrackMainOutput(int32_t trackId, int32_t destination);
    int32_t trackMainOutput(int32_t trackId) const;

    // Multi-track ops (arrangement header multi-selection). A set expands to every descendant
    // of each group in it and keeps engine order; each op is one snapshot / undo step.
    // duplicateTracks inserts the copies after the set's last member, members keeping their
    // own groups; removeTracks drops the whole set. Unknown ids are ignored.
    int32_t duplicateTracks(const int32_t* ids, int32_t n, int32_t* outIds, int32_t cap); // -> copies made, -1 none
    bool removeTracks(const int32_t* ids, int32_t n);

    // --- send/return buses (M6-1) ---
    int32_t addReturnTrack();                                     // aux bus: device chain -> master
    void setTrackSend(int32_t trackId, int32_t bus, float level); // authoring: atomic level, prepared topology on zero crossings
    bool setTrackSendConnections(int32_t trackId, const std::vector<std::pair<int32_t, float>>& sends);
    float trackSend(int32_t trackId, int32_t bus) const;
    int32_t returnTrackCount() const;                // number of return buses in use
    int32_t trackReturnIndex(int32_t trackId) const; // bus slot for a return track, else -1
    // Waveform buckets: min/max pairs, plus each bucket's RMS when outRms is given.
    int32_t getClipPeaks(
        int32_t trackId, int32_t clipIndex, float* outMinMax, int32_t maxPoints, float* outRms = nullptr) const;
    int32_t getClipSourcePeaks(
        int32_t trackId, int32_t clipIndex, float* outMinMax, int32_t maxPoints, float* outRms = nullptr) const;
    int32_t getClipWarpFullPeaks(
        int32_t trackId, int32_t clipIndex, float* outMinMax, int32_t maxPoints, float* outRms = nullptr) const;
    int32_t getClipWarpPeaksRange(int32_t trackId, int32_t clipIndex, double beat0, double beat1, float* outMinMax,
        int32_t maxPoints, float* outRms = nullptr) const;
    int32_t getClipSourcePeaksRange(int32_t trackId, int32_t clipIndex, double frame0, double frame1, float* outMinMax,
        int32_t maxPoints, float* outRms = nullptr) const;

    // --- incremental warp-cache build (project load, with a progress bar) ---
    void setDeferWarpBuild(bool defer);       // load path: skip cache builds, fill them via warpBuildStep
    int64_t warpBuildStep(int32_t maxFrames); // build ~maxFrames of warped audio; returns frames remaining
    int64_t warpBuildRemainingFrames() const; // frames of warped audio still needing a cache (progress)
    // Background build (editor edits, imports, project load): installs a finished cache and
    // starts the next stale clip on a worker thread. Never blocks; returns frames remaining.
    int64_t warpBuildPoll();

    // --- arrangement geometry (M4) ---
    bool trackInfo(int32_t index, NotaTrackInfo* out) const;
    bool clipInfo(int32_t trackId, int32_t clipIndex, NotaClipInfo* out) const;

    // --- Session view (M5) ---
    void setLaunchQuant(double beats);
    void launchSlot(int32_t trackId, int32_t scene); // quantized; empty slot = stop track
    // Launch every track's slot in this row (empty = stop that track). quantOverride >= 0: every
    // slot of this launch waits for that quantum instead of its own / the global one (#481).
    void launchScene(int32_t scene, bool fromFollow = false, double quantOverride = -1.0);
    void stopSlot(int32_t trackId);
    void stopScene(int32_t scene); // stop tracks whose playing/queued slot is this row
    void stopAllSession();
    // Withdraw a queued launch before its boundary (#480): the track (or the row) carries on as if
    // it had never been asked. False when nothing of it is queued — it started or never was.
    bool cancelSlotLaunch(int32_t trackId, int32_t scene); // trackId may be a group
    bool cancelSceneLaunch(int32_t scene);
    // Whether a launch waits (#480): a track's launch of `scene` (also a queued restart), or a row
    // — a queued slot launch in it, or its scene launch with nothing of it started yet.
    bool sessionSlotLaunchQueued(int32_t trackId, int32_t scene) const;
    bool sessionSceneQueued(int32_t scene) const;
    void recordSessionSlot(int32_t trackId, int32_t scene); // M5-4: launch + overdub-record MIDI into the slot
    // Stop one recording slot (specs/086): with other slots still recording only its lane lands
    // and loops back; the last one ends the take as stopSessionRecord() does.
    void stopSessionRecordSlot(int32_t trackId);
    bool sessionSlotRecording(int32_t trackId, int32_t scene) const;
    void stopSessionRecord();                               // stop recording; the slot keeps playing
    // M5-6: move clips between Session and Arrangement (MIDI, instrument tracks).
    int32_t sessionSlotToArrangement(int32_t trackId, int32_t scene, double startBeat); // -> new clip index or -1
    // The running take's Session spans so far, for the Arrangement to draw (#971); count, fills up to cap.
    int32_t sessionPassSpans(NotaPassSpan* out, int32_t cap) const;
    bool arrangementClipToSession(int32_t trackId, int32_t clipIndex, int32_t scene);
    bool arrangementAudioClipToSession(int32_t trackId, int32_t clipIndex, int32_t scene); // audio clip -> session slot
    int32_t sceneCount() const;
    bool clearSessionSlot(int32_t trackId, int32_t scene); // empty a slot (stops it if playing)
    int32_t addScene();                                    // append a scene; returns its index
    bool removeScene(int32_t scene);                       // drop a scene row (keeps at least one)
    bool addSessionMidiClip(int32_t trackId, int32_t scene, double lengthBeats);
    double sessionSlotLength(int32_t trackId, int32_t scene) const; // loop length in beats, 0 if none (M5-5)
    bool setSessionSlotLength(int32_t trackId, int32_t scene, double lengthBeats); // change loop length (M5-5)
    float sessionSlotGain(int32_t trackId, int32_t scene) const;                   // audio-slot playback gain
    bool setSessionSlotGain(int32_t trackId, int32_t scene, float gain);
    int32_t sessionSlotState(int32_t trackId, int32_t scene) const; // 0 empty, 1 filled (M5-1)
    bool setSessionNotes(int32_t trackId, int32_t scene, const NotaNoteData* notes, int32_t count);
    int32_t getSessionNotes(int32_t trackId, int32_t scene, NotaNoteData* out, int32_t maxNotes) const;
    int32_t sessionNoteCount(int32_t trackId, int32_t scene) const;
    // Session P0: clip + scene properties, scene/slot editing, follow, fixed-length capture.
    bool sessionClipProps(int32_t trackId, int32_t scene, NotaSessionClipProps* out) const;
    bool setSessionClipProps(int32_t trackId, int32_t scene, const NotaSessionClipProps& p);
    bool sessionClipName(int32_t trackId, int32_t scene, std::string& out) const;
    bool setSessionClipName(int32_t trackId, int32_t scene, const std::string& name);
    bool sessionSlotStopButton(int32_t trackId, int32_t scene) const;
    bool setSessionSlotStopButton(int32_t trackId, int32_t scene, bool on);
    // A slot's next-take length (#503, specs/106) and the beats a fresh take into it would get
    // now (0 = open-ended).
    bool sessionSlotTakeLength(int32_t trackId, int32_t scene, NextTakeLength& out) const;
    bool setSessionSlotTakeLength(int32_t trackId, int32_t scene, const NextTakeLength& v);
    double sessionSlotTakeBeats(int32_t trackId, int32_t scene) const;
    // A slot's landing rule (#481, specs/111): what a fresh take landing in it launches.
    bool sessionSlotLandingRule(int32_t trackId, int32_t scene, LandingRule& out) const;
    bool setSessionSlotLandingRule(int32_t trackId, int32_t scene, const LandingRule& v);
    bool copySessionSlot(int32_t srcTrack, int32_t srcScene, int32_t dstTrack, int32_t dstScene);
    bool sceneProps(int32_t scene, NotaSceneProps* out) const;
    bool setSceneProps(int32_t scene, const NotaSceneProps& p);
    bool sceneName(int32_t scene, std::string& out) const;
    bool setSceneName(int32_t scene, const std::string& name);
    int32_t insertScene(int32_t at);
    int32_t duplicateScene(int32_t scene);
    int32_t captureScene(int32_t at);
    bool moveScene(int32_t from, int32_t to);
    void launchSlotVel(int32_t trackId, int32_t scene, float velocity);
    void releaseSlot(int32_t trackId, int32_t scene);
    void trackBackToArrangement(int32_t trackId);
    int32_t sessionPlayingSlot(int32_t trackId) const;
    double sessionSlotPosition(int32_t trackId) const;
    double launchQuant() const { return launchQuant_.load(std::memory_order_relaxed); }
    void setSessionFollow(bool on) { sessionFollow_.store(on, std::memory_order_relaxed); }
    bool sessionFollow() const { return sessionFollow_.load(std::memory_order_relaxed); }
    void setSessionRecordLength(double beats) { sessionRecordLen_ = beats > 0.0 ? beats : 0.0; }
    double sessionRecordLength() const { return sessionRecordLen_; }
    int32_t recordSessionScene(int32_t scene);
    bool sessionRecordTarget(int32_t* trackId, int32_t* scene, double* elapsed) const;
    int32_t sessionSlotPeaks(int32_t trackId, int32_t scene, float* outMinMax, int32_t maxPoints) const;
    bool takeSceneTempoChange(double* bpm, int32_t* num, int32_t* den); // once per applied scene tempo

    // --- clip editing (M4-2) ---
    bool moveClip(int32_t trackId, int32_t clipIndex, double newStartBeat);
    // Move a clip to another same-type track at newStartBeat (instrument→instrument
    // or audio→audio; atomic — both tracks change in one publish). Same-track falls
    // back to moveClip.
    bool moveClipToTrack(int32_t srcTrackId, int32_t clipIndex, int32_t sourceTrackId, double newStartBeat);
    // Group move (multi-selection drag): every clip moves at once, so a moved clip only
    // carves the clips that stay put — never another member of the group. Clips that stay
    // on their track keep their index; cross-track ones are appended to the destination.
    // All-or-nothing validation, one undo step; lastPlaced() reports each clip's new
    // (trackId, clipIndex) in request order.
    struct ClipMoveReq {
        int32_t srcTrackId;
        int32_t clipIndex;
        int32_t dstTrackId;
        double newStartBeat;
    };
    bool moveClipBlock(const std::vector<ClipMoveReq>& moves);
    bool trimClip(int32_t trackId, int32_t clipIndex, double newStartBeat, double newLengthBeats);
    // Grid resize for an audio clip (grid-relative): warped clips (or unwarped
    // clips dragged past their source length) stretch to newLengthBeats; unwarped
    // clips within source bounds trim. Auto-enables warp when a stretch is needed.
    bool resizeAudioClip(int32_t trackId, int32_t clipIndex, double newStartBeat, double newLengthBeats);
    bool setClipSourceRegion(int32_t trackId, int32_t clipIndex, double offsetFrames, int64_t lengthFrames);
    bool setClipWarpTrim(int32_t trackId, int32_t clipIndex, double playStart, double playEnd);
    int32_t splitClip(int32_t trackId, int32_t clipIndex, double atBeat); // -> new clip index or -1
    int32_t duplicateClip(int32_t trackId, int32_t clipIndex);            // -> new clip index or -1
    bool deleteClip(int32_t trackId, int32_t clipIndex);

    // Time-range clip ops (arrangement time-selection). Both split clips at the range
    // boundaries so only the covered content is affected, in one undo step. No ripple.
    // deleteClipsInRange carves [start,end) out of every listed track; withAutomation also
    // clears the automation under the carved slices (what copyRange captured with them).
    // duplicateRange copies that slice to [end, end+(end-start)) and returns the range
    // length (>0), or -1.
    bool deleteClipsInRange(const std::vector<int32_t>& trackIds, double start, double end,
                            bool withAutomation = false);
    double duplicateRange(const std::vector<int32_t>& trackIds, double start, double end);
    // insertTime opens a `len`-beat gap at `at` across the whole arrangement (every track and
    // the master): clips crossing `at` are cut, everything at or after it — clips and
    // automation — moves right. Insert Silence leaves the gap empty (automation holds its value
    // at `at`); duplicate=true (Duplicate Time) fills it with a copy of [at-len, at). One undo
    // step. False when nothing moved.
    bool insertTime(double at, double len, bool duplicate);
    // splitClipsAtRange cuts every listed track's clips at both `start` and `end` (keeping
    // all content) so the covered slice becomes its own clip(s). One undo step; no ripple.
    bool splitClipsAtRange(const std::vector<int32_t>& trackIds, double start, double end);
    // Writes the short split fade onto every join where two audio clips abut and at least
    // one of them is selected. Raises a shorter edge up to the default length; never
    // shortens a longer one. One undo step. False when nothing changed (MIDI, a gap, or
    // the fades are already at least that long). Runs even when split fades are off.
    bool fadeTouchingSplits(const std::vector<std::pair<int32_t, int32_t>>& sel);
    // Automatic fade on splitClip / splitClipsAtRange. Default on. An app preference.
    void setSplitFades(bool on) { splitFades_ = on; }
    bool splitFades() const { return splitFades_; }
    // consolidateRange (Consolidate, ⌘J) replaces every listed track's content in
    // [start,end) with ONE clip spanning the range; the parts of clips outside it survive.
    // MIDI merges the covered notes (tails cut by a clip end stay cut, velocity envelopes
    // baked into the notes, volume envelopes stitched into one). Audio renders what the
    // covered clips play — gain, pitch, warp, edge fades, clip envelopes — into a new
    // sample (warped when any source was, so it keeps following tempo). Deactivated
    // clips contribute silence. One undo step; lastPlaced() reports the new clips.
    bool consolidateRange(const std::vector<int32_t>& trackIds, double start, double end);

    // Automation-follows-clips (req 8.3). When unlocked (default), moving a clip carries the
    // track automation in its span with it: same-track moves take everything; cross-track moves
    // take only the common params (Volume/Pan) and leave device/plugin automation on the source
    // (their indices are positional). setAutomationLock(true) freezes envelopes in place.
    void setAutomationLock(bool locked) { automationLock_ = locked; }
    bool automationLock() const { return automationLock_; }
    // True when the last cross-track move left device/plugin automation behind on the source
    // (so the UI can say so, req 8.3.4). Reset at the start of each move.
    bool lastMoveKeptDeviceAutomation() const { return lastMoveKeptDeviceAuto_; }

    // Clip clipboard (copy/cut/paste, incl. cross-track). copyClip stores a clone of
    // the clip; pasteClip inserts it into a type-matching track at (or after) atBeat,
    // shifting right so it never overlaps an existing clip. clipboardClipKind: -1 empty,
    // 0 audio, 1 midi.
    bool copyClip(int32_t trackId, int32_t clipIndex);
    // Cut = copy (clip + its automation) then remove both the clip and the track
    // automation lying in the clip's span. Delete leaves automation untouched.
    bool cutClip(int32_t trackId, int32_t clipIndex);
    int32_t pasteClip(int32_t sourceTrackId, double atBeat); // -> new clip index or -1
    int32_t clipboardClipKind() const;

    // Block clip clipboard (multi-selection copy/cut/paste + duplicate). A "block" is a
    // set of clips across tracks captured with their track ids, beats relative to the
    // block start, and each clip's automation. Paste re-lands the whole block onto the
    // same tracks at atBeat, preserving the internal geometry; duplicate places it right
    // after itself. Overlap is avoided by shifting the WHOLE block by one shared delta so
    // relative positions never change. Each op is a single undo step. lastPlaced() reports
    // the (trackId, clipIndex) of every clip the last paste/duplicate created, so the UI
    // can re-select them.
    bool copyClipBlock(const std::vector<std::pair<int32_t, int32_t>>& sel);
    bool cutClipBlock(const std::vector<std::pair<int32_t, int32_t>>& sel);
    int32_t pasteClipBlock(double atBeat, int32_t sourceTrackId);                   // -> clips pasted
    double duplicateClipBlock(const std::vector<std::pair<int32_t, int32_t>>& sel); // -> block length (>0), or -1
    // Range copy/cut (arrangement time-selection ⌘C / ⌘X): the slice of every listed track's
    // clips inside [start,end) becomes the block clipboard, beats relative to `start` (so a
    // leading gap is kept), each slice with its automation. Copy leaves the project alone;
    // cut then carves the range and its automation out (one undo step). A range block
    // pastes in overwrite mode — it replaces what it lands on, like a range duplicate.
    bool copyRange(const std::vector<int32_t>& trackIds, double start, double end);
    bool cutRange(const std::vector<int32_t>& trackIds, double start, double end);
    int32_t clipboardBlockCount() const { return static_cast<int32_t>(clipboardBlock_.size()); }
    const std::vector<std::pair<int32_t, int32_t>>& lastPlaced() const { return lastPlaced_; }

    // Arrangement -> Session for a set of clips (a multi-selection, or the block clipboard
    // remapped so its top track lands on destTrackId like a paste). Each track's clips, in
    // time order, fill consecutive slots from startScene; startScene -1 picks the first scene
    // row where every slot needed is empty. Scene rows run out -> new ones are appended. A
    // clip whose track has no slots is skipped. One undo step. Returns the first scene row
    // filled, or -1 when nothing landed.
    int32_t arrangementClipsToSession(const std::vector<std::pair<int32_t, int32_t>>& sel, int32_t startScene);
    int32_t pasteClipBlockToSession(int32_t destTrackId, int32_t startScene);
    // Session -> Arrangement for a set of slots (trackId, scene): every track's slots, in scene
    // order, land back to back from atBeat, all tracks starting together. The block is placed
    // like a paste — shifted right as a whole until it overlaps nothing — and, with
    // destTrackId >= 0, remapped so its top track lands there. One undo step; lastPlaced()
    // reports the new clips. Returns the number of clips placed.
    int32_t sessionSlotsToArrangement(
        const std::vector<std::pair<int32_t, int32_t>>& slots, double atBeat, int32_t destTrackId);

    // Clip / track UI metadata (name + track colour). Names are user-facing; colorIndex
    // is a palette slot (-1 = auto). clipName/trackName write into out (up to cap-1 chars
    // + NUL) and return the full length.
    bool setClipName(int32_t trackId, int32_t clipIndex, const std::string& name);
    int32_t clipName(int32_t trackId, int32_t clipIndex, char* out, int32_t cap) const;
    bool setTrackName(int32_t trackId, const std::string& name);
    int32_t trackName(int32_t trackId, char* out, int32_t cap) const;
    bool setTrackColorIndex(int32_t trackId, int32_t colorIndex);
    int32_t trackColorIndex(int32_t trackId) const;
    // Piano roll Fold (specs/045): a per-track view flag, saved with the project.
    bool setTrackPianoFold(int32_t trackId, bool on);
    int32_t trackPianoFold(int32_t trackId) const; // 1 / 0, -1 unknown track
    bool setTrackEditLink(int32_t trackId, bool on); // group tracks only (specs/076); undoable
    int32_t trackEditLink(int32_t trackId) const;    // 1 / 0, -1 unknown track

    // Track clipboard (copy/cut/paste). copyTracks stores fully independent clones of the
    // expanded set (a group brings its children); pasteTracks inserts fresh copies (new ids +
    // cloned DSP) after afterTrackId inside its group — or top-level after the last regular
    // track when afterTrackId is -1 — with group links inside the set following the copies.
    // copyTrack / pasteTrack are the single-track forms. Cut = copy + removeTracks.
    bool copyTrack(int32_t trackId);
    int32_t pasteTrack(); // -> first new track id, or -1
    bool copyTracks(const int32_t* ids, int32_t n);
    int32_t pasteTracks(int32_t afterTrackId, int32_t* outIds, int32_t cap); // -> tracks pasted, -1 none
    bool hasTrackClipboard() const;

    // --- project load (M7-6) ---
    // Clear the whole session to an empty project (stop transport, drop all
    // tracks, reset track-id counter and undo/redo). Message thread only.
    void reset();
    // Instrument identity for save: 0=Synth, 1=Sampler, -1=plugin/unknown,
    // -2=track has no instrument (audio/return). Message thread only.
    int32_t trackInstrumentKind(int32_t trackId) const;
    int64_t trackInstrumentId(int32_t trackId) const; // nota_track_instrument_id (specs/043)
    uint64_t routingMidiOutputSerial(int32_t trackId, uint64_t identity) const;
    uint64_t routingObjectId(int32_t trackId, int32_t rackAddress, int32_t chain, int32_t kind, int32_t slot) const;
    SidechainSettings sidechainSettings(const Graph& g, const Device& d) const;
    SidechainSettings sidechainSettings(const Graph& g, const Instrument& i) const;
    void prepareSidechainRouting(Graph& g) const;
    void copySidechainSettings(const Device& src, Device& dst) const;
    void copySidechainSettings(const Instrument& src, Instrument& dst) const;
    void copyRackSidechainSettings(const RackCore& src, const RackCore& dst) const;
    int32_t setSidechainSettings(Device* d, Instrument* i, const SidechainSettings& settings, bool checkpoint);
    int32_t addressedSidechainKind(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot) const;
    int32_t setAddressedSidechain(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot,
        int32_t source, int32_t part, int32_t pre, float gain, float mix);
    bool addressedSidechain(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot,
        SidechainSettings& settings) const;
    void requestKeyActivity() noexcept { keyActivityRequested_.store(true, std::memory_order_relaxed); }
    void addressedKeyActivity(int32_t track, int32_t rack, int32_t chain, int32_t kind, int32_t slot,
        uint64_t identity, float& peak, uint64_t& midi) const;
    void addressedOutputActivity(int32_t track, int32_t rack, int32_t chain, int32_t kind, int32_t slot,
        uint64_t identity, float& peak, uint64_t& midi) const;
    bool sidechainConsumer(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot,
        Device*& d, Instrument*& i) const;

    bool trackInstrumentSupportsMpe(int32_t trackId) const; // per-note expression (MPE)
    // Built-in device kind for save (see Device::builtinKind), or -1 for a
    // hosted plugin. Message thread only.
    int32_t trackDeviceBuiltinKind(int32_t trackId, int32_t deviceIndex) const;
    int64_t trackDeviceId(int32_t trackId, int32_t deviceIndex) const; // nota_track_device_id (#540)
    // Stable plugin identifier of a track's instrument / effect (M7-6c), or ""
    // if it isn't a hosted plugin. Message thread only.
    std::string trackInstrumentPluginId(int32_t trackId) const;
    std::string trackDevicePluginId(int32_t trackId, int32_t deviceIndex) const;

    // --- audio persistence (M7-6b) ---
    // Full geometry of an audio clip (false if the clip isn't audio).
    bool audioClipInfo(int32_t trackId, int32_t clipIndex, NotaAudioClipInfo* out) const;
    bool setClipGain(int32_t trackId, int32_t clipIndex, float gain);           // audio clip runtime gain
    bool clipAdsr(int32_t trackId, int32_t clipIndex, NotaClipAdsr* out) const; // audio clip ADSR
    bool setClipAdsr(int32_t trackId, int32_t clipIndex, const NotaClipAdsr& adsr);
    bool setClipActive(int32_t trackId, int32_t clipIndex, bool active);    // clip deactivate (key 0): audio+MIDI
    bool setClipPitch(int32_t trackId, int32_t clipIndex, float semitones); // audio clip varispeed transpose
    bool setClipReverse(int32_t trackId, int32_t clipIndex, bool reversed); // audio clip plays back-to-front
    bool setClipWarp(int32_t trackId, int32_t clipIndex, bool enabled, int32_t mode); // toggle/mode + rebuild cache
    // Detect tempo, enable warp, snap length to grid; returns the BPM used (0 = failed).
    // knownBpm > 0 skips detection (the background import already measured it).
    double autoWarpClip(int32_t trackId, int32_t clipIndex, double knownBpm = 0.0);
    double beatWarpClip(int32_t trackId,
        int32_t
            clipIndex); // Beats mode: detect transients, pin grid-snapped markers at each hit; returns detected BPM (0 = failed)
    bool setClipWarpLength(int32_t trackId, int32_t clipIndex, double beats); // warped clip target length
    bool setClipWarpMarkers(
        int32_t trackId, int32_t clipIndex, const double* srcFrames, const double* beats, int32_t count);
    int32_t clipWarpMarkers(
        int32_t trackId, int32_t clipIndex, double* outSrc, double* outBeat, int32_t maxCount) const;
    // Add an audio clip with restored offset/length/gain. Returns clip index or -1.
    int32_t addAudioClipEx(int32_t trackId, const std::string& path, double startBeat, double sourceOffsetFrames,
        int64_t lengthFrames, float gain);
    // Decoded-sample metadata / raw interleaved read, keyed by sample id.
    bool sampleInfo(int64_t sampleId, NotaSampleInfo* out) const;
    // Copies up to `cap` interleaved floats into `out`; returns the total count
    // (frames*channels). Pass out=null to query the size.
    int64_t sampleRead(int64_t sampleId, float* out, int64_t cap) const;
    // Built-in Sampler settings (false if the track's instrument isn't a Sampler).
    bool samplerInfo(int32_t trackId, NotaSamplerInfo* out) const;
    bool grainInfo(int32_t trackId, NotaSamplerInfo* out) const;                 // Nota Grain sample id/root
    int32_t grainPlayPositions(int32_t trackId, float* out, int32_t maxN) const; // live grain read positions (0..1)
    int32_t instrumentVoiceCount(int32_t trackId) const; // active synth voices, or -1 if unsupported
    int32_t instrumentHeldNotes(int32_t trackId, int32_t* out,
        int32_t maxN) const;                                 // held chord pitches (Nota Pendulum)
    int32_t liveHeldNotes(int32_t* out, int32_t maxN) const; // currently-pressed live-input pitches (keyboard + MIDI)
    int32_t instrumentScope(int32_t trackId, float* out,
        int32_t maxN) const;
    // The newest instrument output samples (mono), for the card's filter graph (#531).
    int32_t instrumentOutput(int32_t trackId, float* out, int32_t maxN) const; // live viz telemetry (Nota Operator spectrum)
    // Captured session audio take (false if the slot has no audio).
    bool sessionAudioSlotInfo(int32_t trackId, int32_t scene, NotaSessionAudioSlot* out) const;
    // Load a file into a session audio slot (looped over lengthBeats). Returns false on failure.
    bool addSessionAudioClip(int32_t trackId, int32_t scene, const std::string& path, double lengthBeats,
        double sourceOffsetFrames, int64_t lengthFrames, float gain);
    // Drop a whole audio file into a session slot (M7-5): decodes, auto-computes
    // the loop length in beats at the current tempo. False if track/file invalid.
    bool addSessionAudioFile(int32_t trackId, int32_t scene, const std::string& path);

    // --- structural edits: instruments & MIDI (M2) ---
    int32_t addInstrumentTrack();     // built-in Nota Synth
    int32_t addPhysicalSynthTrack();  // built-in Nota Physical
    int32_t addWavetableSynthTrack(); // built-in Nota Aurora
    int32_t addVoltSynthTrack();      // built-in Nota Volt (virtual analog)
    int32_t addBassSynthTrack();      // built-in Nota Bass (bass synthesizer)
    int32_t addPendulumSynthTrack();  // built-in Nota Pendulum (generative keys)
    int32_t addOperatorSynthTrack();  // built-in Nota Operator (4-op FM)
    int32_t addGrainSynthTrack();     // built-in Nota Grain (granular)
    int32_t addFluxSynthTrack();      // built-in Nota Flux (vector-morph, sidechain React)
    int32_t addRhythmSynthTrack();    // built-in Nota Rhythm (drum machine, kind 12)
    int32_t addMonolithTrack();       // built-in Nota Monolith (mono Model-D synth, kind 13)
    int32_t addPentadTrack();         // built-in Nota Pentad (5-voice Prophet-5 poly, kind 14)
    int32_t addConsortTrack();        // built-in Nota Consort (paraphonic semi-modular, kind 15)
    int32_t addKeysTrack();           // built-in Nota Keys (modelled electric piano, kind 16)
    int32_t addMosaicTrack();         // built-in Nota Mosaic (multisample instrument, kind 17)
    int32_t addTwinTrack();           // built-in Nota Twin (two-part morphing analog poly, kind 18)
    // Nota Mosaic's program (see Mosaic.h): set parses + starts loading, get returns the text.
    bool mosaicSetProgram(int32_t trackId, const std::string& text, bool checkpoint);
    std::string mosaicProgram(int32_t trackId) const;
    bool mosaicStatus(int32_t trackId, NotaMosaicStatus* out) const;
    int64_t mosaicZoneSampleId(int32_t trackId, int32_t zone) const;
    void instrumentAction(int32_t trackId, int32_t id, int32_t iarg, float farg);       // UI editing channel
    // Nota Aurora custom wavetables (specs/053). setTable with checkpoint publishes a
    // fresh Aurora holding the table (one undo step; sounding notes stop), without it the
    // live one takes it in place (a project load). Source and missing are in place, no undo.
    bool auroraSetTable(int32_t trackId, int32_t osc, std::shared_ptr<const AuroraTable> t, bool checkpoint);
    bool auroraClearTable(int32_t trackId, int32_t osc);
    bool auroraSetSource(int32_t trackId, int32_t osc, bool custom, bool checkpoint);
    bool auroraSetMissing(int32_t trackId, int32_t osc, const std::string& name);
    std::shared_ptr<const WavetableSynth> auroraOf(int32_t trackId) const; // null unless an Aurora
    void instrumentActionUndoable(Instrument& inst, int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t id,
        int32_t iarg, float farg); // the action, plus its undo step when the edit state changed
    bool instrumentSetStateUndoable(int32_t trackId, int32_t deviceIndex, int32_t chain, const uint8_t* data,
        int32_t size); // chain -1: the track's instrument; else that chain of the rack at deviceIndex
    Instrument* editStateInstrument(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    void pushInstrumentEdit(int32_t trackId, int32_t deviceIndex, int32_t chain, std::vector<uint8_t> before,
        std::vector<uint8_t> after, MixKind kind = MixKind::InstrumentEdit);
    bool recordInstrumentState(int32_t trackId, int32_t deviceIndex, int32_t chain, const uint8_t* before, int32_t size);
    bool setRhythmVoiceSample(int32_t trackId, int32_t voice, const std::string& path); // Phase 2
    bool rhythmVoiceInfo(int32_t trackId, int32_t voice, NotaSamplerInfo* out) const;   // sample id per voice
    int32_t rhythmVoiceSource(int32_t trackId, int32_t voice) const;                    // 0 Synth, 1 Sample
    // Nota Rhythm per-voice insert chains (built-in devices) + the kit label.
    int32_t rhythmVoiceDeviceCount(int32_t trackId, int32_t voice) const;
    int32_t rhythmAddVoiceDevice(int32_t trackId, int32_t voice, int32_t kind);
    bool rhythmRemoveVoiceDevice(int32_t trackId, int32_t voice, int32_t dev);
    bool rhythmMoveVoiceDevice(int32_t trackId, int32_t voice, int32_t from, int32_t to);
    Device* rhythmVoiceDevice(int32_t trackId, int32_t voice, int32_t dev) const;
    void rhythmVoiceDeviceParamSet(int32_t trackId, int32_t voice, int32_t dev, int32_t param, float value);
    std::string rhythmKitName(int32_t trackId) const;
    void setRhythmKitName(int32_t trackId, const std::string& name);
    // Nota Rhythm macros: names + mappings (the values are the macro1..8 plugin params).
    std::string rhythmMacroName(int32_t trackId, int32_t macro) const;
    void setRhythmMacroName(int32_t trackId, int32_t macro, const std::string& name);
    int32_t rhythmAddMacroMapping(
        int32_t trackId, int32_t macro, int32_t voice, int32_t device, int32_t param, float lo, float hi);
    int32_t rhythmMacroMappingCount(int32_t trackId) const;
    bool rhythmMacroMappingInfo(int32_t trackId, int32_t index, int32_t& macro, int32_t& voice, int32_t& device,
        int32_t& param, float& lo, float& hi, int32_t& curve) const;
    bool rhythmRemoveMacroMapping(int32_t trackId, int32_t index);
    bool rhythmSetMacroMappingRange(int32_t trackId, int32_t index, float lo, float hi);
    bool rhythmSetMacroMappingCurve(int32_t trackId, int32_t index, int32_t curve);
    void rhythmClearMacros(int32_t trackId);
    bool setTrackGrainSample(int32_t trackId, const std::string& path, int32_t rootNote);
    bool setTrackGrainRoot(int32_t trackId, int32_t rootNote);
    int32_t addSamplerTrack(const std::string& path, int32_t rootNote, bool loop);
    int32_t addSamplerInstrumentTrack(); // empty Sampler (sample loaded later)
    bool setTrackSamplerSample(int32_t trackId, const std::string& path, int32_t rootNote);
    bool setTrackSamplerRoot(int32_t trackId, int32_t rootNote);
    float samplerPlayPosition(int32_t trackId) const; // 0..1 of the sample, -1 = silent

    // --- hosted plugins (M3-3) ---
    int32_t addPluginInstrumentTrack(int32_t catalogIndex); // new track, plugin as instrument
    bool setTrackInstrumentPlugin(int32_t trackId, int32_t catalogIndex);
    bool setTrackBuiltinInstrument(int32_t trackId, int32_t kind);       // replace with a built-in synth
    // External MIDI (specs/115): a track that plays a synth over a MIDI output. Setting the
    // destination makes a new instance (one undo step); the old one, leaving the graph, releases
    // its notes at its output. uid "" = no destination; channel 1-16, or 0 = Keep channels.
    int32_t addExternalMidiTrack();
    bool setExternalMidi(int32_t trackId, const std::string& uid, int32_t channel, const std::string& name = {},
        const std::string& roleId = {});
    // The instance itself (message thread), for the destination's name and role; null if not External MIDI.
    std::shared_ptr<const ExternalMidi> externalMidiAt(int32_t trackId) const;
    int32_t externalMidiStatus(int32_t trackId) const; // 0 none, 1 sending, 2 unavailable, -1 not External MIDI
    uint32_t externalMidiDropped(int32_t trackId) const;
    // Project MIDI output roles (specs/115 US4), in the graph so undo restores them. Set: the
    // whole table (one undo step). Rebind: the role's output, and every External MIDI track that
    // follows it to that output (channels kept), in one publish — refused (false) while the
    // transport plays (FR-015) or for an unknown role.
    const std::vector<MidiOutputRole>& midiRoles() const {
        static const std::vector<MidiOutputRole> kNone;
        return authoring_->midiRoles ? *authoring_->midiRoles : kNone;
    }
    bool setMidiRoles(std::vector<MidiOutputRole> roles);
    bool rebindMidiRole(const std::string& roleId, const std::string& uid, const std::string& name);
    int32_t addTrackEffectPlugin(int32_t trackId, int32_t catalogIndex); // returns device index or -1
    // Hosted plug-ins load after they are inserted (#979, specs/113). Message thread.
    // servicePluginLoads attaches loaded plug-ins (then realigns PDC and resolves plug-in-param
    // lanes made while they loaded) and returns how many devices' load state changed;
    // waitPluginLoads services until nothing is loading or `timeoutMs` passed, returning how
    // many still load. deviceIndex -1 is the track's instrument.
    int32_t servicePluginLoads();
    int32_t waitPluginLoads(int32_t timeoutMs);
    int32_t devicePluginLoadState(int32_t trackId, int32_t deviceIndex, int32_t* reasonCode, std::string* reasonArg) const;
    bool devicePluginLoadAction(int32_t trackId, int32_t deviceIndex, int32_t action);
    int32_t trackDeviceCount(int32_t trackId) const;
    // Offline analysis (audio→MIDI): an audio clip's played region, mono. out==null → frame count.
    int32_t clipAudioMono(int32_t trackId, int32_t clipIndex, float* out, int32_t maxFrames, double* outSr) const;

    // --- built-in devices + generic params (M4-4/5) ---
    int32_t addTrackBuiltinDevice(int32_t trackId, int32_t kind); // 0=EQ, 1=Compressor
    bool moveDevice(int32_t trackId, int32_t fromIndex, int32_t toIndex);
    bool removeDevice(int32_t trackId, int32_t deviceIndex);
    // Device clipboard (#238): copy a full clone of an audio / MIDI effect (every param, its
    // state blob, bypass, sidechain key; a rack or plug-in copies itself), paste a clone of it
    // into a chain at atIndex (-1 = the end) as one undo step. Paste returns the new index or
    // -1. deviceClipboardKind: 0 empty, 1 audio effect, 2 MIDI effect, 3 instrument (below).
    bool copyDevice(int32_t trackId, int32_t deviceIndex);
    bool copyMidiEffect(int32_t trackId, int32_t index);
    int32_t deviceClipboardKind() const;
    int32_t pasteDevice(int32_t trackId, int32_t atIndex);
    int32_t pasteMidiEffect(int32_t trackId, int32_t atIndex);
    // A clone of the device right after it (one undo step), clipboard untouched. Returns its index or -1.
    int32_t duplicateDevice(int32_t trackId, int32_t deviceIndex);
    int32_t duplicateMidiEffect(int32_t trackId, int32_t index);
    // The instrument on the same clipboard (specs/043): copy keeps a full clone (cloneInstrument:
    // params, state, a rack's chains / pads / macros, a plug-in's state, bypass) and empties the
    // other two families; deviceClipboardKind() is 3 then. Paste replaces the track's instrument
    // with a fresh clone, one undo step: 0 done, -1 nothing to paste, -2 not an instrument
    // track, -3 the clone failed.
    bool copyInstrument(int32_t trackId);
    int32_t pasteInstrument(int32_t trackId);
    // Several devices on the clipboard (specs/044): clones of the given MIDI effects, the
    // instrument and audio effects, in chain order; one device fills the single clipboard as
    // before. Returns the count, or -1. Paste puts every entry the track can take in one undo
    // step — MIDI effects at midiAt, the instrument replacing the track's, audio effects at
    // fxAt (-1 = the end) — and reports the skipped ones; -1 empty, -3 a clone failed.
    int32_t copyDevices(int32_t trackId, const int32_t* midiIdx, int32_t midiN, bool withInstrument,
        const int32_t* fxIdx, int32_t fxN);
    int32_t deviceClipboardCount() const;
    int32_t pasteDevices(int32_t trackId, int32_t midiAt, int32_t fxAt, int32_t* outSkipped);
    // The same into chain c of the rack at (trackId, rack): the entries its sections take (an
    // instrument, a rack, a plug-in into a MIDI Effect Rack are skipped), keys dropped, one undo
    // step. Returns the number pasted (>= 0) and the first new index in each section (-1 none),
    // or -1 bad address / nothing on the clipboard, -3 a clone failed.
    int32_t rackChainPasteDevices(int32_t trackId, int32_t rack, int32_t chain, int32_t midiAt, int32_t fxAt,
        int32_t* outSkipped, int32_t* outFirstMidi, int32_t* outFirstFx);
    // The one place a track's instrument is swapped (Replace, Paste, the built-in / plug-in
    // setters): the old instrument's editor closes, one undo step.
    bool replaceTrackInstrument(int32_t trackId, std::shared_ptr<Instrument> inst);
    // Move (keepSource false) or copy a device to another track, both tracks in one published
    // graph and one undo step (specs/043). family: 0 audio effect, 1 MIDI effect, 2 the
    // instrument (index ignored; it replaces dst's and a move removes the source track).
    // atIndex: -1 = the end of dst's section. A move takes the device's automation lanes along;
    // a copy takes none. Returns the new index (0 for the instrument), -1 bad address or
    // dst == src, -2 dst can't take the family, -3 the clone failed. outFlags (may be null):
    // kTransferSidechainCleared / kTransferLinksDropped / kTransferSourceRemoved.
    static constexpr int32_t kTransferSidechainCleared = 1, kTransferLinksDropped = 2, kTransferSourceRemoved = 4;
    int32_t transferDevice(int32_t srcTrackId, int32_t family, int32_t index, int32_t dstTrackId, int32_t atIndex,
                           bool keepSource, int32_t* outFlags);
    const char* deviceName(int32_t trackId, int32_t deviceIndex) const;
    int32_t deviceScope(int32_t trackId, int32_t deviceIndex, float* out, int32_t maxSamples) const;
    // Interactive-device command channel + per-layer waveform (the looper).
    void deviceAction(int32_t trackId, int32_t deviceIndex, int32_t id, int32_t iarg, float farg);
    int32_t deviceLayerWave(int32_t trackId, int32_t deviceIndex, int32_t layer, float* out, int32_t maxSamples) const;
    // Opaque device state blob (looper PCM etc.) for project save/restore.
    int32_t deviceGetState(int32_t trackId, int32_t deviceIndex, uint8_t* out, int32_t cap) const;
    void deviceSetState(int32_t trackId, int32_t deviceIndex, const uint8_t* data, int32_t size);
    // Load an auxiliary file into a device (the Chamber's user IR) / read its resource text.
    bool deviceLoadFile(int32_t trackId, int32_t deviceIndex, const std::string& path);
    std::string deviceText(int32_t trackId, int32_t deviceIndex, int32_t id) const;
    // EQ-8 band labels and notes (specs/049). set replaces one band's label and note (cleaned
    // to their limits) as one undo step; false when the device isn't an EQ-8, the band is out
    // of range or nothing changed. get: which 0 = label, 1 = note ("" when none).
    bool setEqBandText(int32_t trackId, int32_t deviceIndex, int32_t band, const std::string& label,
        const std::string& note);
    std::string eqBandText(int32_t trackId, int32_t deviceIndex, int32_t band, int32_t which) const;
    int32_t deviceParamCount(int32_t trackId, int32_t deviceIndex) const;
    const char* deviceParamName(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;
    float deviceParamMin(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;
    float deviceParamMax(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;
    float deviceGetParam(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;
    void deviceSetParam(int32_t trackId, int32_t deviceIndex, int32_t paramIndex, float value);
    // Factory-default param values (double-click reset). Built-ins → a fresh instance's
    // value; hosted plugins → the current value (no reset).
    float deviceParamDefault(int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;
    float instrumentParamDefault(int32_t trackId, int32_t paramIndex) const;
    float builtinDeviceParamDefault(int32_t kind, int32_t paramIndex) const;
    float midiEffectParamDefault(int32_t trackId, int32_t index, int32_t paramIndex) const;
    // Live gain reduction (dB) of a dynamics device (built-in Compressor); 0 otherwise.
    float deviceGainReduction(int32_t trackId, int32_t deviceIndex) const;
    // Sidechain / signal routing (Phase B): point a device's detector at another
    // track's signal. sourceTrackId -1 clears it. Re-derives the routing table.
    void setDeviceSidechainSource(int32_t trackId, int32_t deviceIndex, int32_t sourceTrackId);
    int32_t deviceSidechainSource(int32_t trackId, int32_t deviceIndex) const;
    bool deviceAcceptsSidechain(int32_t trackId, int32_t deviceIndex) const; // Phase C
    // Sidechain shaping (Phase D): detector gain (dB), dry/wet mix (0..1), tap point (0 post, 1 pre).
    void setDeviceSidechainGain(int32_t trackId, int32_t deviceIndex, float db);
    float deviceSidechainGain(int32_t trackId, int32_t deviceIndex) const;
    void setDeviceSidechainMix(int32_t trackId, int32_t deviceIndex, float mix);
    float deviceSidechainMix(int32_t trackId, int32_t deviceIndex) const;
    void setDeviceSidechainTapPre(int32_t trackId, int32_t deviceIndex, int32_t pre);
    int32_t deviceSidechainTapPre(int32_t trackId, int32_t deviceIndex) const;
    // Instrument sidechain ("React", Nota Flux): point a listening instrument at another
    // track's signal. sourceTrackId -1 clears it. Re-derives the routing table.
    void setInstrumentSidechainSource(int32_t trackId, int32_t sourceTrackId);
    int32_t instrumentSidechainSource(int32_t trackId) const;
    bool instrumentAcceptsSidechain(int32_t trackId) const;
    void recomputeRouting(); // message thread: assign route-bus slots to source tracks
    // Sidechain sub-sources (specs/050). Parts are addressed by their current index on the
    // source track's instrument (-1 = the whole track); the key keeps the part's stable id.
    // Set: 0 done, -1 bad address / part, -2 no free route (the key is left as it was).
    // Get: *part -1 whole track, -2 the keyed part is gone (the key is silent).
    int32_t trackPartCount(int32_t trackId) const;
    std::string trackPartName(int32_t trackId, int32_t index) const;
    int32_t setDeviceSidechainKey(int32_t trackId, int32_t deviceIndex, int32_t sourceTrackId, int32_t part);
    bool deviceSidechainKey(int32_t trackId, int32_t deviceIndex, int32_t* source, int32_t* part) const;
    int32_t setInstrumentSidechainKey(int32_t trackId, int32_t sourceTrackId, int32_t part);
    bool instrumentSidechainKey(int32_t trackId, int32_t* source, int32_t* part) const;
    int32_t sidechainRoutesFree() const;
    static constexpr int32_t kSidechainRoutes = 16; // == kMaxRoutes (private)
    bool sidechainRouteInUse(int32_t sourceTrackId, int32_t part) const;
    // A key's part as an index on its source track now (-1 whole track, -2 gone), and back
    // (index -1 → 0; an index that isn't a part → no value). Message thread.
    int32_t partIndexOf(int32_t sourceTrackId, uint64_t part) const;
    bool partIdAt(int32_t sourceTrackId, int32_t index, uint64_t* part) const;
    template <typename Consumer>
    int32_t applySidechainKey(Consumer& c, int32_t src, uint64_t part, bool routed = true);
    // Open/close a hosted plugin's native GUI. deviceIndex < 0 = the instrument;
    // otherwise the effect at that chain position. Message thread only.
    void openTrackEditor(int32_t trackId, int32_t deviceIndex);
    void closeTrackEditor(int32_t trackId, int32_t deviceIndex);
    bool trackEditorOpen(int32_t trackId, int32_t deviceIndex) const;
    // Editor preview (specs/046): the picture of a plug-in's window kept on the device.
    // Message thread only; set returns false for an unknown track / index.
    EditorPreview trackEditorPreview(int32_t trackId, int32_t deviceIndex) const;
    bool setTrackEditorPreview(int32_t trackId, int32_t deviceIndex, EditorPreview p);
    // Plugin state (M3-5). getPluginState writes up to `cap` bytes into `out`
    // (pass out=null to query size) and returns the full state size.
    int32_t getPluginState(int32_t trackId, int32_t deviceIndex, uint8_t* out, int32_t cap) const;
    bool setPluginState(int32_t trackId, int32_t deviceIndex, const uint8_t* data, int32_t size);
    // Device bypass (M3-6). Atomic on the stable Device — no snapshot republish.
    // deviceIndex -1 is the instrument's on/off switch (#148).
    void setTrackDeviceBypassed(int32_t trackId, int32_t deviceIndex, bool bypassed);
    bool trackDeviceBypassed(int32_t trackId, int32_t deviceIndex) const;
    // Auto-sleep policy (Phase 2): deviceIndex == -1 targets the instrument; >= 0 an insert.
    bool setPluginSleepMode(int32_t trackId, int32_t deviceIndex, int32_t mode);
    int32_t pluginSleepMode(int32_t trackId, int32_t deviceIndex) const;
    static int32_t pluginEditorSleepSelftest(int32_t catalogIndex);
    // Device fold (specs/022): a view flag on the device; deviceIndex -1 = the instrument.
    void setTrackDeviceFolded(int32_t trackId, int32_t deviceIndex, bool folded);
    bool trackDeviceFolded(int32_t trackId, int32_t deviceIndex) const;
    // Plugin delay compensation (M3-7).
    int32_t trackLatencySamples(int32_t trackId) const;

    // --- MIDI effects (before the instrument): a parallel chain of MidiDevice ---
    int32_t addTrackMidiEffect(int32_t trackId, int32_t kind); // 0 = Arp; returns index or -1
    bool moveMidiEffect(int32_t trackId, int32_t fromIndex, int32_t toIndex);
    bool removeMidiEffect(int32_t trackId, int32_t index);
    int32_t trackMidiEffectCount(int32_t trackId) const;
    int32_t midiEffectKind(int32_t trackId, int32_t index) const; // midiKind(), -1 if none
    int32_t midiEffectLastIn(int32_t trackId,
        int32_t index) const; // last remapped note-on IN value (Scale pitch / Velocity vel), -1 = none
    int32_t midiEffectLastOut(int32_t trackId, int32_t index) const; // last remapped note-on OUT value, -1 = none
    int32_t midiEffectScope(int32_t trackId, int32_t index, float* out,
        int32_t maxN) const;                                             // float scope (Nota Velocity in/out pairs)
    void midiEffectCommand(int32_t trackId, int32_t index, int32_t cmd); // editor command (Nota Arp: 1 = restart)
    // Opaque state blob of a MIDI effect (the MIDI Effect Rack: its whole structure). Setting
    // it swaps in a restored copy, so the old one stays on the undo stack when checkpoint.
    std::vector<uint8_t> midiEffectGetState(int32_t trackId, int32_t index) const;
    bool midiEffectSetState(int32_t trackId, int32_t index, const uint8_t* data, int32_t size, bool checkpoint);
    const char* midiEffectName(int32_t trackId, int32_t index) const;
    int32_t midiEffectParamCount(int32_t trackId, int32_t index) const;
    const char* midiEffectParamName(int32_t trackId, int32_t index, int32_t paramIndex) const;
    float midiEffectParamMin(int32_t trackId, int32_t index, int32_t paramIndex) const;
    float midiEffectParamMax(int32_t trackId, int32_t index, int32_t paramIndex) const;
    float midiEffectGetParam(int32_t trackId, int32_t index, int32_t paramIndex) const;
    void midiEffectSetParam(int32_t trackId, int32_t index, int32_t paramIndex, float value);
    void setMidiEffectBypassed(int32_t trackId, int32_t index, bool bypassed);
    bool midiEffectBypassed(int32_t trackId, int32_t index) const;
    void setMidiEffectFolded(int32_t trackId, int32_t index, bool folded);
    bool midiEffectFolded(int32_t trackId, int32_t index) const;
    // Map/CC routing: the effect's CC lane modulates an audio-device param on the track.
    void setMidiEffectCcDest(int32_t trackId, int32_t index, int32_t destDevice, int32_t destParam);
    void setMidiEffectCcDepth(int32_t trackId, int32_t index, float depth);
    int32_t midiEffectCcDestDevice(int32_t trackId, int32_t index) const;
    int32_t midiEffectCcDestParam(int32_t trackId, int32_t index) const;
    float midiEffectCcDepth(int32_t trackId, int32_t index) const;

    // --- Instrument / Audio-Effect Rack (nested device containers) ---
    // A rack (RackInstrument on an instrument track, or RackDevice in a device
    // chain) hosts N parallel chains + 8 macros. Address it with (trackId,
    // deviceIndex): deviceIndex < 0 = the track's instrument rack, >= 0 = the
    // effect-rack device at that chain position. Structural edits publish the
    // rack's own snapshot (thread-safe); they're outside engine undo in v1.
    int32_t addInstrumentRackTrack(); // new track, one default Synth chain
    int32_t addDrumRackTrack();       // new track, empty Drum Rack (pads added in UI)
    // Adds a chain whose instrument is a Sampler loaded from `path` (decoded here —
    // RackCore can't decode audio; the sample rides the rack blob). Returns the
    // chain index or -1. Used for drum pads / sampler chains dropped from the browser.
    int32_t rackAddSamplerChain(
        int32_t trackId, int32_t deviceIndex, const std::string& path, int32_t rootNote, bool loop);
    bool rackSetChainSamplerSample(
        int32_t trackId, int32_t deviceIndex, int32_t chain, const std::string& path, int32_t rootNote);
    // Hosted plugins inside a rack (VST3/AU): instrument as a new chain, or effect
    // into an existing chain. catalogIndex is the browser catalog entry. Returns
    // the new chain / device index, or -1.
    int32_t rackAddPluginInstrumentChain(int32_t trackId, int32_t deviceIndex, int32_t catalogIndex);
    int32_t rackAddPluginChainDevice(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t catalogIndex);
    RackCore* rackCoreAt(int32_t trackId, int32_t deviceIndex) const; // null if not a rack
    // specs/044: lanes, CV links and Arp CC targets that point into the rack at (trackId, host)
    // follow an edit of its chain children. map(chainUid, slot) gives the new (chainUid, slot);
    // a chainUid of 0 drops the reference. No undo step of its own: part of the rack edit.
    using NestedMap = std::function<std::pair<uint64_t, int32_t>(uint64_t, int32_t)>;
    void remapNestedAfterRackEdit(int32_t trackId, int32_t host, const NestedMap& map);
    // The rack to apply an undoable edit to (#236): a fork of the rack at (trackId,
    // deviceIndex), republished in its track as one undo step. Null if not a rack.
    RackCore* rackForEdit(int32_t trackId, int32_t deviceIndex);
    // ⌘G on a contiguous run of devices (#257, #328): one new rack in their place holding the
    // instances themselves (nothing restarts), lanes / CV links / Arp CC targets / sidechain
    // keys following them into its chain, one undo step. Audio effects only → Audio Effect Rack
    // at fxFirst; MIDI effects only → MIDI Effect Rack at midiFirst; with the instrument → an
    // Instrument Rack as the track's instrument, chain 0 = MIDI effects → instrument → audio
    // effects (the MIDI run must end at the last MIDI effect, the audio run start at 0).
    // Returns the rack's address (effect index, -1 instrument, kMidiRackBase - i), or a
    // reason: -2 bad run, -3 not contiguous / MIDI + audio without the instrument, -4 a rack in
    // the run, -5 a plug-in the rack can't host, -6 an instrument a chain can't hold,
    // -7 not an instrument track.
    int32_t groupDevices(int32_t trackId, int32_t midiFirst, int32_t midiCount, bool withInstrument,
        int32_t fxFirst, int32_t fxCount);
    // ⌘⇧G: a one-chain rack (family 0 effect at index, 1 MIDI effect at index, 2 the
    // instrument) back into its chain's devices, references following them. Returns how many
    // came out, or -2 not a rack, -3 two or more chains, -4 a Drum Rack, -5 an Instrument
    // Rack chain without an instrument. *outDropped: bit 0 macro mappings, bit 1 chain mix.
    int32_t ungroupRack(int32_t trackId, int32_t family, int32_t index, int32_t* outDropped);
    int32_t wrapDeviceInRack(int32_t trackId, int32_t deviceIndex);
    int32_t unwrapRack(int32_t trackId, int32_t deviceIndex);
    // A reference to a parameter owner on one track, one shape for every kind of pointer
    // (automation lane, CV link source / target, Arp CC target): fam 0 audio effect, 1 MIDI
    // effect, 2 the instrument (idx -1); a chain uid + slot when it points into the rack at
    // (fam, idx). fam -1 = not a device reference; a map returning fam -2 drops it.
    struct DeviceRef {
        int32_t fam = -1;
        int32_t idx = -1;
        uint64_t uid = 0;
        int32_t slot = -1;
    };
    using DeviceRefMap = std::function<DeviceRef(const DeviceRef&)>;
    // Group / Ungroup: rewrite every reference into trackId through map and publish nt with
    // the rewritten links of every track as one undo step.
    // fresh: a rack Group just built, whose Arps were rewritten already.
    void publishWithRefMap(int32_t trackId, std::shared_ptr<Track> nt, const DeviceRefMap& map, const RackCore* fresh = nullptr);
    // An Arp's CC target through map; a changed Arp becomes a clone (shared with undo snapshots).
    // Retarget an Arp's authoring copy; the route goes live with the next published track.
    void rewriteArpRef(MidiDevice& m, const DeviceRefMap& map);
    // The same for Arps inside the track's racks (a MIDI Effect Rack, the Instrument Rack's
    // chains): a rack holding one to change is forked into nt with clones in its chains.
    void rewriteRackArps(Track& nt, const DeviceRefMap& map, const RackCore* fresh = nullptr);
    // Drum Rack pad note per chain (-1 = all notes; instrument/effect racks ignore it).
    int32_t rackChainTriggerNote(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    void rackSetChainTriggerNote(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t note);
    std::string rackChainName(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    void rackSetChainName(int32_t trackId, int32_t deviceIndex, int32_t chain, const std::string& name);
    int32_t rackChainCount(int32_t trackId, int32_t deviceIndex) const;
    int32_t rackDuplicateChain(int32_t trackId, int32_t deviceIndex, int32_t chain);
    // One undo step for edits the rack takes in place (a chain mix, the mode, the selector, a
    // macro value): fork the rack now, sharing its children and held notes, so the edits that
    // follow land on the fork and Undo brings back the rack as it was.
    bool rackCheckpoint(int32_t trackId, int32_t deviceIndex);
    // Rack chain devices on the shared device clipboard (specs/042). Copy fills clipDevice_ /
    // clipMidi_; Paste inserts a fresh clone at `at` (−1 = the end) and returns its index or
    // −1 nothing / bad address, −2 wrong family for the section, −3 a rack inside a rack,
    // −5 a MIDI effect past the Instrument Rack's 16 MIDI chains. A pasted audio effect loses
    // its sidechain key. Duplicate inserts a clone right after; MoveTo moves a device to the end
    // of another chain of the same rack, mappings and all. Each edit is one rack fork.
    bool rackChainDeviceCopy(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t index);
    bool rackChainMidiCopy(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t index);
    int32_t rackChainDevicePaste(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t at);
    int32_t rackChainMidiPaste(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t at);
    int32_t rackChainDeviceDuplicate(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t index);
    int32_t rackChainMidiDuplicate(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t index);
    int32_t rackChainDeviceMoveTo(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t index, int32_t toChain);
    int32_t rackChainMidiMoveTo(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t index, int32_t toChain);
    bool deviceClipboardSidechain() const;
    // A chain's identity for a window that must follow it while chains move: a number every new
    // chain takes and every fork of the rack keeps (nested edits too), changed when the chain's
    // instrument is swapped for another; 0 for a bad address.
    int64_t rackChainId(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    // Load a sample into a chain's Nota Grain (a factory Grain preset's source), one undo step.
    bool rackChainGrainSetSample(int32_t trackId, int32_t deviceIndex, int32_t chain, const std::string& path, int32_t rootNote);
    // A MIDI Effect Rack is addressed as deviceIndex kMidiRackBase − its MIDI effect index.
    static constexpr int32_t kMidiRackBase = -1000;
    // A Drum Rack in chain c of the track's Instrument Rack is addressed as kNestedRackBase − c
    // (racks nest one level, specs/041). Below the MIDI-rack range: test it first.
    static constexpr int32_t kNestedRackBase = -100000;
    static bool isNestedRack(int32_t deviceIndex) { return deviceIndex <= kNestedRackBase; }
    // Whether a chain of the rack at (trackId, deviceIndex) may take instrument `kind`.
    bool rackKindAllowed(int32_t trackId, int32_t deviceIndex, int32_t kind) const;
    // Nota Mosaic as a chain instrument (specs/041), mirroring mosaicSetProgram & co. for a
    // track: checkpoint = an undoable edit (a fresh Mosaic swaps into a fork of the rack).
    bool rackChainMosaicSetProgram(
        int32_t trackId, int32_t deviceIndex, int32_t chain, const std::string& text, bool checkpoint);
    std::string rackChainMosaicProgram(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    bool rackChainMosaicStatus(int32_t trackId, int32_t deviceIndex, int32_t chain, NotaMosaicStatus* out) const;
    int64_t rackChainMosaicZoneSampleId(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t zone) const;
    // Chain MIDI effects (MIDI Effect Rack chains; Instrument Rack chains, #329).
    int32_t rackChainMidiCount(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    int32_t rackAddChainMidi(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t kind);
    bool rackRemoveChainMidi(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t index);
    bool rackMoveChainMidi(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t from, int32_t to);
    MidiDevice* rackChainMidiAt(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t index) const;
    // A chain MIDI effect's param, moving a CV link's base on it (specs/044).
    void rackChainMidiParamSet(int32_t trackId, int32_t rack, int32_t chain, int32_t index, int32_t param, float value);
    void rackSetChainMidiBypassed(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t index, bool b);
    void rackChainSelectRange(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t& lo, int32_t& hi) const;
    void rackSetChainSelectRange(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t lo, int32_t hi);
    int32_t rackChainTranspose(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    void rackSetChainTranspose(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t st);
    float rackChainVelScale(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    void rackSetChainVelScale(int32_t trackId, int32_t deviceIndex, int32_t chain, float v);
    bool rackMerge(int32_t trackId, int32_t deviceIndex) const;
    void rackSetMerge(int32_t trackId, int32_t deviceIndex, bool on);
    bool rackThru(int32_t trackId, int32_t deviceIndex) const;
    void rackSetThru(int32_t trackId, int32_t deviceIndex, bool on);
    bool rackMono(int32_t trackId) const;
    void rackSetMono(int32_t trackId, bool on);
    int32_t rackAddChain(int32_t trackId, int32_t deviceIndex, int32_t instKind); // 0=Synth, 2=Physical, <0=none
    bool rackRemoveChain(int32_t trackId, int32_t deviceIndex, int32_t chain);
    bool rackSetChainInstrument(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t instKind);
    int32_t rackChainInstrumentKind(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    const char* rackChainInstrumentName(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    int32_t rackChainInstrumentParamCount(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    std::string rackChainInstrumentParamName(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t param) const;
    std::string rackChainInstrumentParamId(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t param) const;
    float rackChainInstrumentParamGet(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t param) const;
    void rackChainInstrumentParamSet(
        int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t param, float normalized);
    float rackChainInstrumentParamDefault(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t param) const;
    // Live telemetry of a chain instrument (same surface as instrumentScope/… for a track
    // instrument) — lets its pop-out editor animate its graphs/keys.
    int32_t rackChainInstrumentScope(
        int32_t trackId, int32_t deviceIndex, int32_t chain, float* out, int32_t maxN) const;
    int32_t rackChainInstrumentVoiceCount(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    int32_t rackChainInstrumentHeldNotes(
        int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t* out, int32_t maxN) const;
    void rackChainInstrumentAction(
        int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t id, int32_t iarg, float farg);
    // Chain instrument GUI + preset capture (hosted plugins): open the native editor,
    // read the stable identifier + opaque state. Message thread.
    void rackOpenChainInstrumentEditor(int32_t trackId, int32_t deviceIndex, int32_t chain);
    void rackOpenChainDeviceEditor(int32_t trackId, int32_t deviceIndex, int32_t chain,
        int32_t dev); // hosted-plugin effect GUI
    std::string rackChainInstrumentPluginId(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    int32_t rackChainInstrumentGetState(
        int32_t trackId, int32_t deviceIndex, int32_t chain, uint8_t* out, int32_t cap) const;
    // Built-in Sampler in a chain (false / -1 if the chain instrument isn't a Sampler).
    bool rackChainSamplerInfo(int32_t trackId, int32_t deviceIndex, int32_t chain, NotaSamplerInfo* out) const;
    bool rackSetChainSamplerRoot(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t rootNote);
    float rackChainSamplerPlayPosition(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    int32_t rackChainDeviceCount(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    int32_t rackAddChainDevice(int32_t trackId, int32_t deviceIndex, int32_t chain,
        int32_t deviceKind); // 0=EQ..4=Utility
    bool rackRemoveChainDevice(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev);
    bool rackMoveChainDevice(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t from, int32_t to);
    const char* rackChainDeviceName(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev) const;
    int32_t rackChainDeviceBuiltinKind(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev) const;
    int32_t rackChainDeviceParamCount(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev) const;
    const char* rackChainDeviceParamName(
        int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev, int32_t param) const;
    float rackChainDeviceParamMin(
        int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev, int32_t param) const;
    float rackChainDeviceParamMax(
        int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev, int32_t param) const;
    float rackChainDeviceParamGet(
        int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev, int32_t param) const;
    void rackChainDeviceParamSet(
        int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev, int32_t param, float value);
    void rackSetChainDeviceBypassed(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev, bool bypassed);
    bool rackChainDeviceBypassed(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev) const;
    // Live telemetry of a chain device (same surface as deviceScope/deviceText/… for a top-level
    // device) — lets the chain device's pop-out card draw its meters/curves.
    float rackChainDeviceGainReduction(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev) const;
    int32_t rackChainDeviceScope(
        int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev, float* out, int32_t maxSamples) const;
    int32_t rackChainDeviceLayerWave(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev, int32_t layer,
        float* out, int32_t maxSamples) const;
    std::string rackChainDeviceText(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev, int32_t id) const;
    void rackChainDeviceAction(
        int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t dev, int32_t id, int32_t iarg, float farg);
    void rackSetChainGain(int32_t trackId, int32_t deviceIndex, int32_t chain, float v);
    void rackSetChainPan(int32_t trackId, int32_t deviceIndex, int32_t chain, float v);
    void rackSetChainMute(int32_t trackId, int32_t deviceIndex, int32_t chain, bool b);
    void rackSetChainSolo(int32_t trackId, int32_t deviceIndex, int32_t chain, bool b);
    float rackChainGain(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    float rackChainPan(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    bool rackChainMute(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    bool rackChainSolo(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    float rackMacroGet(int32_t trackId, int32_t deviceIndex, int32_t macro) const;
    void rackMacroSet(int32_t trackId, int32_t deviceIndex, int32_t macro, float v);
    int32_t rackAddMacroMapping(int32_t trackId, int32_t deviceIndex, int32_t macro, int32_t chain,
        int32_t targetDevice, int32_t paramIndex, float rangeMin, float rangeMax);
    int32_t rackMappingCount(int32_t trackId, int32_t deviceIndex) const;
    bool rackMappingInfo(int32_t trackId, int32_t deviceIndex, int32_t index, int32_t& macro, int32_t& chain,
        int32_t& targetDevice, int32_t& paramIndex, float& rangeMin, float& rangeMax) const;
    bool rackRemoveMapping(int32_t trackId, int32_t deviceIndex, int32_t index);
    // Instrument-Rack extras (mockup 2p): key/velocity zones, per-chain meter, named
    // macros, rack output (volume/glide), macro-map range/curve editing.
    void rackChainZone(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t& keyLo, int32_t& keyHi,
        int32_t& velLo, int32_t& velHi) const;
    void rackSetChainZone(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t keyLo, int32_t keyHi,
        int32_t velLo, int32_t velHi);
    float rackChainMeter(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    std::string rackMacroName(int32_t trackId, int32_t deviceIndex, int32_t macro) const;
    void rackSetMacroName(int32_t trackId, int32_t deviceIndex, int32_t macro, const std::string& name);
    float rackVolume(int32_t trackId, int32_t deviceIndex) const;
    void rackSetVolume(int32_t trackId, int32_t deviceIndex, float v);
    float rackGlide(int32_t trackId, int32_t deviceIndex) const;
    void rackSetGlide(int32_t trackId, int32_t deviceIndex, float v);
    bool rackSetMappingRange(int32_t trackId, int32_t deviceIndex, int32_t index, float rangeMin, float rangeMax);
    int32_t rackMappingCurve(int32_t trackId, int32_t deviceIndex, int32_t index) const;
    bool rackSetMappingCurve(int32_t trackId, int32_t deviceIndex, int32_t index, int32_t curve);
    // Drum Rack per-pad shaping (choke group / tune semitones / decay 0..1) + kit swing/humanize.
    void rackSetChainChoke(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t group);
    int32_t rackChainChoke(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    void rackSetChainTune(int32_t trackId, int32_t deviceIndex, int32_t chain, int32_t semitones);
    int32_t rackChainTune(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    void rackSetChainDecay(int32_t trackId, int32_t deviceIndex, int32_t chain, float v);
    float rackChainDecay(int32_t trackId, int32_t deviceIndex, int32_t chain) const;
    void rackSetSwing(int32_t trackId, int32_t deviceIndex, float v);
    float rackSwing(int32_t trackId, int32_t deviceIndex) const;
    void rackSetHumanize(int32_t trackId, int32_t deviceIndex, float v);
    float rackHumanize(int32_t trackId, int32_t deviceIndex) const;
    // Audio Effect Rack routing + output stage (mode / dry-wet / gain=rackVolume / pdc / chain selector).
    void rackSetMode(int32_t trackId, int32_t deviceIndex, int32_t mode);
    int32_t rackMode(int32_t trackId, int32_t deviceIndex) const;
    void rackSetDryWet(int32_t trackId, int32_t deviceIndex, float v);
    float rackDryWet(int32_t trackId, int32_t deviceIndex) const;
    void rackSetPdc(int32_t trackId, int32_t deviceIndex, bool on);
    bool rackPdc(int32_t trackId, int32_t deviceIndex) const;
    void rackSetChainSelect(int32_t trackId, int32_t deviceIndex, float v);
    float rackChainSelect(int32_t trackId, int32_t deviceIndex) const;
    void rackSetSelFollow(int32_t trackId, int32_t deviceIndex, bool on);
    bool rackSelFollow(int32_t trackId, int32_t deviceIndex) const;
    float rackLiveSelector(int32_t trackId, int32_t deviceIndex) const;
    // Level metering (M6-2). Post-fader block peak/RMS per channel, updated on
    // the audio thread. Reads the live graph (== authoring graph between edits).
    bool trackMeter(int32_t trackId, float& peakL, float& peakR, float& rmsL, float& rmsR) const;
    int32_t readTrackMeters(NotaTrackMeterEntry* out, int32_t capacity) const;
    void masterMeter(float& peakL, float& peakR, float& rmsL, float& rmsR) const;
    int32_t addMidiClip(int32_t trackId, double startBeat, double lengthBeats);
    bool setClipNotes(int32_t trackId, int32_t clipIndex, const NotaNoteData* notes, int32_t count);
    // Same, but a LIVE update with no undo checkpoint — for a piano-roll drag pushing every
    // frame so playback follows instantly. The UI seeds one undo entry at the gesture start.
    bool setClipNotesLive(int32_t trackId, int32_t clipIndex, const NotaNoteData* notes, int32_t count);
    int32_t getClipNotes(int32_t trackId, int32_t clipIndex, NotaNoteData* out, int32_t maxNotes) const;
    int32_t clipNoteCount(int32_t trackId, int32_t clipIndex) const;
    // Recorded MPE store (MidiClip.h NoteExpr): immutable curves under stable ids, shared by
    // every note that refers to them. Message thread (guarded, so any thread may read).
    int32_t createNoteExpr(const NotaExprPoint* points, int32_t count);
    int32_t storeNoteExpr(std::shared_ptr<const NoteExpr> e);
    int32_t noteExprPoints(int32_t id, NotaExprPoint* out, int32_t maxPoints) const;
    // NotaNoteData <-> Note, resolving / reporting the expression id.
    Note noteFromData(const NotaNoteData& d) const;
    static void noteToData(const Note& n, NotaNoteData& d);

    // --- live MIDI, arming, recording (M2) ---
    void setTrackArmed(int32_t trackId, bool armed);
    // Record input source for an audio track (internal resampling): 0 = hardware input,
    // -1 = master bus, >0 = another track's post-fader output (by id).
    void setTrackRecordInput(int32_t trackId, int32_t source);
    int32_t trackRecordInput(int32_t trackId) const;
    void setTrackInputChannels(int32_t trackId, int32_t channels); // Track::kInputStereo / kInputMono1 / kInputMono2
    int32_t trackInputChannels(int32_t trackId) const;             // -1 for a pick the old values can't name
    // Hardware input pick (specs/086): device channel `first` (0-based), width 1 or 2.
    bool setTrackInput(int32_t trackId, int32_t first, int32_t width);
    int32_t trackInput(int32_t trackId) const; // first | (width << 8); -1 for a non-audio track
    bool trackInputAvailable(int32_t trackId) const;
    // The capture device's input channels (opened for monitoring / recording, or probed).
    int32_t inputChannelCount() const;
    std::string inputChannelName(int32_t index) const;
    int32_t probeAudioInput(); // open the device just to read its channels
    // Inputs switched off on the Audio I/O page (specs/086): a take skips a track on one.
    void setDisabledInputs(const int32_t* channels, int32_t count);
    void setTestInputDevice(int32_t channels); // tests: a pretend device, names "Test N"
    // Tests: feed `channels`-wide device frames to the record ring as the input thread would
    // (layout columns gathered), whatever the taps say.
    void pushInputFramesForTestN(const float* interleaved, int32_t frames, int32_t channels);
    void feedInputForTest(const float* interleaved, int32_t frames, int32_t channels); // push in chunks + drain
    // MIDI input (specs/086): feed a message as hardware source `source` would; the source
    // index of a connected input by uid (-1: not connected); an instrument track's filter.
    void pushMidiForTest(int32_t source, int32_t status, int32_t channel, int32_t d1, int32_t d2) {
        onMidiMessage(source, status, channel, d1, d2);
    }
    int32_t midiSourceOfUid(const std::string& uid) const;
    bool setTrackMidiInput(int32_t trackId, int32_t source, int32_t channel);
    // By uid ("" = All inputs): kept on the track, re-resolved when the inputs re-open; a
    // device not connected leaves the track receiving nothing from hardware until it is.
    bool setTrackMidiInputUid(int32_t trackId, const std::string& uid, int32_t channel);
    std::string trackMidiInputUid(int32_t trackId) const;
    // specs/115: every input on a set of channels, or a list of ports each on its own channels.
    bool setTrackMidiInputs(int32_t trackId, bool all, uint16_t allChannels, std::vector<Track::InputRoute> routes);
    // The saved list (message thread): all, the channels for all, and the routes by uid.
    std::shared_ptr<const Track> trackForMidiInput(int32_t trackId) const { return findTrackAuthoring(trackId); }
    std::string uidOfMidiSource(int32_t source) const; // "" when no open port has that index
    MidiInputFilter resolveMidiInput(const Track& t) const;
    void publishTrackMidiInput(Track& t, const MidiInputFilter& f);
    void resolveAllMidiInputs(); // ports came or went: every track picks its list up again by uid
    int32_t trackMidiInputSource(int32_t trackId) const;
    int32_t trackMidiInputChannel(int32_t trackId) const;
    // Input monitoring (audio tracks): hear the record-input source live through the track.
    void setTrackMonitor(int32_t trackId, bool on);
    bool trackMonitor(int32_t trackId) const;
    void pushMonitorFramesForTest(const float* interleavedStereo, int32_t frames); // feed the hw monitor ring
    void setMonitorInputForTest(double sampleRate, int32_t blockFrames); // the pushed frames' rate + callback size, #563
    // Device-free: under a shared input clock (ASIO) one driver block rendered in two segments
    // (a loop boundary) reaches monitoring whole — the rest of the block isn't trimmed as stale.
    bool monitorSharedClockSelfTest();
    // MIDI routing: forward an instrument track's MIDI to another instrument track (-1 = off).
    void setTrackMidiSource(int32_t trackId, int32_t sourceTrackId);
    bool setTrackMidiSources(int32_t trackId, const std::vector<int32_t>& sources);
    int32_t trackMidiSourceCount(int32_t trackId) const;
    int32_t trackMidiSourceAt(int32_t trackId, int32_t index) const;
    int32_t trackMidiSource(int32_t trackId) const;
    // Track-level MIDI playback offset (ms, negative = earlier). Not destructive: note positions
    // are unchanged; the scheduler shifts them. Clamped to +-2000 ms.
    void setTrackMidiOffsetMs(int32_t trackId, double ms);
    double trackMidiOffsetMs(int32_t trackId) const;
    // Articulation map (specs/085): validated, one undo step each; publishRaw rebuilds the clips'
    // timelines. False (nothing changed) on any invalid input — see nota_track_set_articulation_map.
    bool setTrackArticulationMap(int32_t trackId, int32_t defaultId, const NotaArticulationEntry* entries,
        int32_t entryCount, const NotaArticulationAction* actions, int32_t actionCount, const char* json, int32_t jsonLen);
    bool clearTrackArticulationMap(int32_t trackId);
    int32_t trackArticulationMapJson(int32_t trackId, char* out, int32_t maxLen) const;
    std::shared_ptr<const ArticulationTable> trackArticulationTable(int32_t trackId) const; // tests
    // Live notes (computer keyboard, gamepad, MIDI). Producers on different threads
    // serialize on liveMidiMx_; the audio thread only pops (AR-6).
    // source/channel (specs/086): a hardware MIDI source index and its channel 0-15; -1 for
    // the computer keyboard, gamepad, Remote and UI.
    void noteOn(int32_t pitch, float velocity, int32_t source = -1, int32_t channel = 0);
    void noteOff(int32_t pitch, float releaseVelocity = 0.0f, int32_t source = -1, int32_t channel = 0); // 0 = none
    // Per-note expression for live notes (MPE, NoteExpression.h): dim = ExprDim, pitch −1 =
    // the whole instrument. Reaches the same tracks as live notes do.
    void noteExpression(int32_t pitch, int32_t dim, float value, int32_t source = -1, int32_t channel = 0);
    // Instrument-wide MIDI controller (specs/020, MidiController.h), live: like a note, to the
    // armed / audition tracks (or one track), and recorded when the take records. Any thread.
    void controller(int32_t ctl, float value, int32_t source = -1, int32_t channel = 0);
    void trackController(int32_t trackId, int32_t ctl, float value);
    // Live notes addressed to one track (Nota Remote). Callable from any thread: producers
    // serialize on remoteMidiMx_; the audio thread only pops (AR-6).
    void trackNoteOn(int32_t trackId, int32_t pitch, float velocity);
    void trackNoteOff(int32_t trackId, int32_t pitch, float releaseVelocity = 0.0f); // 0 = none
    void trackNoteExpression(int32_t trackId, int32_t pitch, int32_t dim, float value);
    // Audition target: live notes also reach this track even when it isn't armed
    // (for clicking rack/drum pads). -1 = none. Lock-free.
    void setAuditionTrack(int32_t trackId) { auditionTrackId_.store(trackId, std::memory_order_relaxed); }
    void setRecording(bool on);
    // Discard the take in progress and record it again (#185, specs/078). Returns 0 nothing
    // was recording, 1 Arrangement take retried, 2 Session slot take retried, -1 discarded but
    // recording could not start again. Message thread.
    int32_t retryTake();
    bool isRecording() const { return recording_.load(std::memory_order_relaxed) || audioRecording_; }
    // Why the last setRecording(true) did (not) start: 0 ok, 1 no armed track, 2 audio input failed.
    int32_t recordStartStatus() const { return recordStartStatus_; }
    void poll(); // message thread: materialise recorded notes/audio

    // --- audio input recording (M4-3) ---
    bool startAudioRecording(int32_t trackId); // opens the input device; false if unavailable
    bool startAudioRecordingLanes(const std::vector<int32_t>& trackIds); // one take on several tracks (specs/086)
    void stopAudioRecording();                 // materialise the captured clip
    bool isAudioRecording() const { return audioRecording_; }
    // Live audio-capture geometry so the UI can draw a growing take (M-fix): the
    // armed track id and the beat where the take began. Zero id => not capturing.
    int32_t audioRecordTrackId() const { return audioRecording_ ? audioRecordTrackId_ : 0; }
    double audioRecordStartBeat() const { return audioRecordStartBeat_; }
    // Length (beats) captured so far, so the live take draws a box that grows by the
    // real recorded duration (monotonic) instead of following the looping playhead.
    double audioRecordLengthBeats(int32_t trackId = 0) const; // 0 = the first lane
    // Live min/max peaks over the in-progress capture buffer so the take can draw
    // a growing waveform (not just a flat box). 0 when not capturing. UI-thread
    // only — serialised with poll()'s drain, which is the sole writer.
    int32_t audioRecordPeaks(float* outMinMax, int32_t maxPoints, int32_t trackId = 0) const; // 0 = the first lane
    // Every track the audio take records (lane order); the tracks the last take start skipped.
    int32_t audioRecordingTracks(int32_t* out, int32_t cap) const;
    int32_t recordSkipped(int32_t* trackIds, int32_t* reasons, int32_t cap) const;
    // Notes held into the in-progress MIDI take (live-recording preview, #56). Lock-free
    // read of the audio thread's per-block snapshot; take geometry from the message thread.
    int32_t recordHeldNotes(
        NotaRecordHeldNote* out, int32_t maxN, int32_t* trackId, int32_t* sessionScene, double* nowBeat) const;
    void pushInputFramesForTest(const float* interleavedStereo, int32_t frames); // feed the ring without a device
    bool audioRecordSelfTest();        // ring -> accumulate -> clip, no device
    bool sessionAudioRecordSelfTest(); // ring -> slot.audio -> looped playback, no device (M5-4)

    // --- take lanes (specs/067, Engine_Takes.cpp) ---
    int32_t takeCount(int32_t trackId) const;
    bool takeInfo(int32_t trackId, int32_t index, NotaTakeInfo* out) const;
    int32_t takePeaks(int32_t trackId, int32_t index, float* outMinMax, int32_t maxPoints) const;
    bool compTake(int32_t trackId, int32_t takeId, double startBeat, double endBeat); // one undo step
    bool deleteTake(int32_t trackId, int32_t takeId);                                   // one undo step
    bool flattenTakes(int32_t trackId);                                                 // one undo step
    int32_t clipTakeId(int32_t trackId, int32_t clipIndex) const;
    int32_t restoreTake(int32_t trackId, const std::string& path, int32_t number, int32_t group, double originBeat,
                        double sourceOffsetFrames, int64_t lengthFrames); // project load, no undo entry
    bool setClipTakeId(int32_t trackId, int32_t clipIndex, int32_t takeId); // project load, no undo entry
    // The ends of an arrangement audio clip that play without the edge fade (bit 1 head, bit 2
    // tail): a take join, or one a flatten kept. Saved with the project, because a join whose
    // takes are gone cannot be derived again.
    int32_t clipJoinedEdges(int32_t trackId, int32_t clipIndex) const;
    // Project load, no undo entry: the saved clipJoinedEdges of the track's first `count`
    // clips. A join comes back only where both clips still meet (settleTakeJoins).
    bool restoreJoinedEdges(int32_t trackId, const int32_t* edges, int32_t count);
    // A loop take through the real capture path (ring -> drain -> stop), no device.
    bool takeRecordTest(int32_t trackId, const float* interleavedStereo, int32_t frames, double startBeat);
    // The same through the multi-channel ring: `channels`-wide device frames, the track's own pick.
    bool takeRecordTestN(int32_t trackId, const float* interleaved, int32_t channels, int32_t frames, double startBeat);
    int32_t takeRecordTestArmed(const float* interleaved, int32_t channels, int32_t frames, double startBeat,
        int32_t disarmTrackId = 0, int32_t disarmAtFrame = -1);
    // One device block as the input thread hands it over (#521): the gate, the epoch marker, the ring.
    void inputBlockForTest(const float* interleaved, int32_t frames, int32_t channels) {
        if (interleaved && frames > 0 && channels > 0) onInputBlock(interleaved, frames, channels);
    }
    bool takeRecordTestImpl(int32_t trackId, const float* interleaved, int32_t channels, int32_t frames, double startBeat,
        int32_t first, int32_t width);

    // --- undo/redo (M6-6) ---
    // Every structural edit publishes a fresh, immutable Graph snapshot, so the
    // previous authoring_ is already a complete restore point. Undo/redo just
    // swap the authoring/live pointer between retained snapshots (audio sample
    // buffers are shared via shared_ptr, so a snapshot costs only metadata).
    // Scope: structural graph edits (arrangement sections included, specs/016), plus volume /
    // pan / master volume (specs/009) and device-parameter (specs/016) steps made through
    // value gestures. Mute, solo, sends, bypass and the transport are not covered.
    bool undo();
    bool redo();
    bool canUndo() const { return !undoStack_.empty(); }
    bool canRedo() const { return !redoStack_.empty(); }
    // Undo group: every checkpoint pushed between begin and end collapses into one undo
    // step (the state before the first edit), so a compound UI edit — e.g. swapping a
    // device in place as add + move + remove — undoes with one step. Nests; an end
    // without a begin is ignored.
    void beginUndoGroup();
    void endUndoGroup();
    // Forget the undo/redo history: the current state becomes the baseline (a freshly
    // built default project). Message thread only.
    void clearUndoHistory();

    // --- value gestures (specs/009 volume / pan, specs/016 device parameters) ---
    // begin records the targets' values; end pushes ONE undo step with the values that
    // changed (none → no step), merged into a structural checkpoint pushed meanwhile
    // (automation recording). The plain setters never record. An unlatched automation-write
    // touch on a parameter (every on-screen control's press / release) opens and closes one
    // for that parameter. Message thread only.
    int32_t beginMixGesture(const MixTarget* targets, int32_t count); // handle > 0, or 0
    void endMixGesture(int32_t handle);                               // unknown handle: no-op
    float masterVolume() const { return masterVolume_.load(std::memory_order_relaxed); }
    // Device-free: a mix step for a track that no longer exists is passed over — undo/redo
    // continue with the next step (FR-010; unreachable through the public edits, which keep
    // a removal above the steps of its track). Clears the history.
    bool mixUndoSelfTest();

    // --- Stereo Map measurements (specs/008) ---
    // Rows for every non-group track (track order) and the master, derived from the running
    // L², R², L·R averages. Returns the total row count; fills up to `cap`. Message thread.
    int32_t stereoMeasures(NotaStereoMeasure* out, int32_t cap) const;

    // --- project pan law (specs/006) ---
    // Graph-level, so undo/redo restore it. checkpoint = false for load / the new-project
    // baseline. False for an unknown law; a no-op (no undo step) if unchanged. Message thread.
    bool setPanLaw(PanLaw law, bool checkpoint);
    // Arrangement sections (specs/016): project-level, replaced as a whole. checkpoint =
    // one undo step (an identical list makes none); false = baseline (project load).
    void setSections(std::vector<Section> sections, bool checkpoint);
    // Tempo map from the master Tempo lane (specs/099). Run on every publish of a new edit
    // (not undo/redo: a restored snapshot already holds its matching map): rebuilds
    // `g.tempoMap` when the lane differs from what the map was compiled from, and keeps the
    // unwarped clips and takes of tracks this edit did not touch at their physical time.
    void deriveTempoMap(Graph& g) const;
    // The master Tempo lane, or nullptr.
    static const TrackLane* masterTempoLane(const Graph& g);
    bool tempoAutomated() const;
    const TempoMap* tempoMap() const { return authoring_ ? authoring_->tempoMap.get() : nullptr; }
    double beatToSeconds(double beat) const { return tempoMap() ? tempoMap()->secondsAt(beat) : beat * 60.0 / authoringBpm_; }
    double secondsToBeat(double seconds) const { return tempoMap() ? tempoMap()->beatAt(seconds) : seconds * authoringBpm_ / 60.0; }
    // Section edits that carry the arrangement with them (specs/073). `index` is into the
    // start-sorted list. Each is one undo step over clips (cut at the edges), automation (every
    // track, the master track, master volume), take lanes and the sections; the playhead stays.
    // False — nothing changed — for an index out of range, a section that overlaps another, a
    // target inside an overlap, or a no-op. moveSection inserts the section at boundary
    // `toBoundary` (0..count: before section k, or after the last), shifting the sections in
    // between by its length; duplicate inserts a copy right after it and delete removes it,
    // both rippling the rest of the song.
    bool moveSection(int32_t index, int32_t toBoundary);
    bool duplicateSectionWithContent(int32_t index);
    bool deleteSectionWithContent(int32_t index);
    // True when section `index`'s span intersects another section's (with-content edits are
    // unavailable for it).
    bool sectionOverlaps(int32_t index) const;
    const std::vector<Section>& sections() const {
        static const std::vector<Section> none;
        return authoring_ ? authoring_->sections : none;
    }
    PanLaw panLaw() const { return authoring_ ? authoring_->panLaw : PanLaw::Balance; }

    // --- offline render (tests / export) ---
    void renderOffline(float* out, int32_t frames);
    // Render at a specific sample rate (WAV export, M6-4). Sets the transport
    // sample rate first, so the backend must be stopped before calling.
    void renderOffline(float* out, int32_t frames, double sampleRate);

  private:
    // audio thread
    void render(float* main, float* cue, int32_t numFrames);
    void processBlock(float* out, float* cue, int32_t numFrames); // cue may be null (offline)
    // Mixes the graph for one contiguous musical segment (no loop wrap inside):
    // automation + solo + send buses + track pass + return pass. processBlock
    // splits a block at loop boundaries and calls this per segment.
    void mixGraph(Graph* g, float* out, int32_t frames, double blockStartSamples, double elapsedStartSamples,
        bool playing, double spb);
    void mixMainAudio(Graph* g, float* out, int32_t frames, double blockStart, double elapsedStart, bool playing, double spb);
    void renderMonitorInput(Graph* g, const Track& t, float* dst, int32_t frames); // live input monitoring
    void drainCommands(Graph* g);
    // #480: withdraw the queued Session launches cancels aimed at (CancelSessionLaunch), on the
    // audio thread while it drains commands — before any track reaches its boundary.
    void applyLaunchCancel(Graph* g, const Command& c);
    // Is `t` inside group `groupId` (at any depth)? Walks the parent ids; no allocation.
    static bool isUnderGroup(const Graph& g, const Track& t, int32_t groupId);
    void drainLiveMidi(Graph* g, double blockStartBeat, bool playing);
    // Renders raw MIDI + expression into dst and returns true if non-silent output may have been produced.
    bool renderInstrumentRaw(
        Graph* g, Track& t, float* dst, int32_t frames, double blockStart, double spb, bool playing,
        size_t trackIdx = SIZE_MAX);
    // Append a track's own note events (its MIDI clips while playing + live input when armed/
    // auditioned) to evs; returns the new count. Shared by a track's own render and by MIDI
    // routing (a destination gathers its sources' notes the same way).
    int gatherInstrumentNotes(Track& t, MidiEv* evs, int n, int32_t frames, double blockStart, double spb, bool playing,
        ExprEv* xev = nullptr, int* xn = nullptr);
    // A track's own post-MIDI-FX events (gather + drum swing + its MIDI FX chain), run once.
    int computeInstrumentMidi(Track& t, MidiEv* evs, int32_t frames, double blockStart, double spb, bool playing,
        bool arrangementActive, ExprEv* xev = nullptr, int* xn = nullptr, const Graph* g = nullptr,
        size_t trackIdx = SIZE_MAX, bool routingBookOnly = false);
    void prepareSessionMidi(Graph* g, int32_t frames, double blockStart, double spb, bool playing);
    int computeSessionMidi(Track& t, MidiEv* evs, int32_t frames, double spb, ExprEv* xev, int& xn);
    bool sessionMidiMonitoring(const Track& t) const;
    // Pre-pass: fill rs_->blockMidi/blockMidiN for Arrangement and Session instruments.
    void computeBlockMidi(
        Graph* g, int32_t frames, double blockStart, double spb, bool playing, bool arrangementActive);
    void gatherMergedMidi(Graph* g, Track& t, MidiEv* evs, int& n, ExprEv* xev, int& xn,
        double blockStart, double spb, bool playing, MidiFanIn* captureInput = nullptr);
    // Serial routed capture reuses these source identities in emitted-event order.
    struct {
        std::array<MidiNoteBook::Origin, 1024> notes;
        std::array<MidiNoteBook::Origin, 1024> expression;
    } captureOrigins_;
    void captureRoutedInputs(Graph* g, int32_t frames, double blockStart, double spb, bool playing);
    // Hand a MIDI-keyed device its source track's notes for this block (from rs_->blockMidi).
    void feedMidiKey(Graph* g, Device& d, int32_t srcTrackId, bool measure = true);
    // Sidechain / MIDI key for a device and, for a rack, its chain children (specs/044).
    void feedDeviceKey(Graph* g, Device& d, int32_t ownTrackId, int32_t frames, bool measure = true);
    void feedInstrumentKeys(Graph* g, Track& t, int32_t frames);
    void feedRackChildKeys(Graph* g, const RackCore& r, int32_t ownTrackId, int32_t frames, bool measure = true);
    void observeAudioKey(RoutingInputActivity& activity, const float* input, int32_t frames);
    std::atomic<bool> keyActivityRequested_{false};
    std::atomic<uint32_t> completedKeyActivityBlock_{0};
    std::atomic<uint64_t> completedKeyActivityRevision_{0};
    uint32_t keyActivityBlock_ = 0, nextKeyActivityBlock_ = 0;
    int32_t keyActivityFramesLeft_ = 0;
    void renderSessionSlotRaw(Track& t, float* dst, int32_t frames, double spb, Graph* g = nullptr, double blockStart = 0);
    // Session P0 (audio thread): queue a follow action / Repeat retrigger before the launch
    // request applies, and after rendering advance the player + end a one-shot slot.
    void sessionPreApply(Track& t, double blockBeats);
    void sessionPostRender(Track& t, double blockBeats);
    int32_t followTarget(const Track& t, int32_t cur, FollowAction a);
    uint32_t followRng_ = 0x9E3779B9u; // audio-thread RNG for follow-action chance / Any / Other
    int applyMidiEffects(
        Track& t, MidiEv* evs, int n, MidiEv* scratch, int32_t frames, double beatStart, double spb, bool playing,
        bool trackOutputOwnership = true);
    void applyMidiCcRouting(Track& t, const Graph* g = nullptr, size_t trackIdx = SIZE_MAX);
    void renderSessionAudioSlotRaw(Track& t, float* dst, int32_t frames, double spb); // M5-4
    void renderAudioClipsRaw(
        const std::vector<AudioClip>& clips, float* dst, int32_t frames, double blockStart, double spb);
    void renderTrackAudioClipsRaw(const Track& t, float* dst, int32_t frames, double blockStart, double spb);
    void renderTrackAudioClipsUnmapped(
        const Track& t, float* dst, int32_t frames, double blockStart, double spb, double sr);
    void renderAnticipativeInstrumentBlock(Graph* g, Track& t, size_t trackIdx, float* dst, int32_t frames,
        double blockStart, double spb, double sr, MidiEv* midiScratch, ExprEv* exprScratch, ArtEv* artScratch);
    void renderAudioClipsAt(const std::vector<AudioClip>& clips, float* dst, int32_t frames,
        const Transport& clock);
    // Consolidate (audio): bounce the clips covering [start,end) into one new clip.
    AudioClip consolidateAudioClips(const std::vector<AudioClip>& clips, double start, double end);
    // Freeze playback (M7): fill dst with the track's frozen buffer for this segment,
    // sampling by beat (frame = beat·frozenSpb) with linear interpolation.
    void fillFrozen(Track& t, float* dst, int32_t frames, double blockStart, double spb);
    void renderMetronome(float* out, int32_t numFrames, double blockStartSamples);
    // Click the count-in for numFrames and advance it; true once it has run out.
    bool renderCountIn(float* out, int32_t numFrames, double spb);
    void endCountIn();        // audio thread: drop the count-in state and reopen the capture gate
    void launchCountInSlot(); // audio thread: start the Session slot a count-in was waiting for
    void renderClick(float* out, float* cue, int32_t i, int clickLen, double sr, int32_t dest,
        float gain);                                  // one sample of the click voice, Main and/or Cue
    void finishCue(float* cue, int32_t numFrames);    // Cue level, safety net, meter (specs/089)
    void renderTone(float* out, int32_t numFrames);
    // M9: eval lanes -> target atomics. beatEnd (< beat = beat) is the block's end, for the
    // instruments that read a lane at their own steps (pluginParamLane, specs/100).
    void applyAutomation(Graph* g, double beat, double beatEnd = -1.0);
    void applyMasterLanes(Track& master, double beat); // specs/099: the master's lanes, per master chunk
    static const TrackLane* masterPanLane(const Track& master); // the playing master Pan lane, or null
    void masterPanStage(float* out, int32_t frames, float pan, PanLaw law); // specs/099, audio thread
    void masterPanSnap(float pan, PanLaw law); // the stage's gains jump to `pan` (no ramp)
    void processMasterPiece(Graph& g, float* out, int32_t frames, double spb, double sample, bool playing, bool snap);
    void processMasterChain(Graph& g, float* out, int32_t numFrames, double spb, int32_t nAnchors); // specs/099
    void replayMasterCv(const RenderRoutingPlan& plan, const float* values);
    const float* masterAudioKeys_ = nullptr;
    size_t masterAudioKeyStride_ = 0;
    const MasterMidiSlice* masterMidiKeys_ = nullptr;
    const MidiEv* masterMidiEvents_ = nullptr;
    void feedMasterKey(const Graph& g, Device& device, int32_t frames);
    size_t captureMasterMidi(const Graph& g, MasterMidiSlice* dst, MidiEv* events, size_t cursor, size_t capacity);
    float* masterCvCapture_ = nullptr; // current render segment; null outside deferred Master processing

    // CV modulation (Phase 3): swing modulated device params around their base for
    // this block, then restore the base afterwards (RT; called inside mixGraph).
    void applyModulation(Graph* g, double beat, double timeSec);
    void updateModulators(Graph* g, double beat, double timeSec, double dt); // advance stateful + Math
    float modOutput(Track& t, int32_t modId, double beat, double timeSec);
    void restoreLinkTarget(int32_t ownerTrack, const CvLink& l); // drive target param back to base
    void routeCvBaseEdit(int32_t targetKind, int32_t trackId, int32_t device, int32_t param, float value);
    // The same for a rack chain child (specs/044): a knob turned on a grouped, CV-linked device
    // moves the link's base, or the next modulation block would overwrite it. slot as in
    // ParamPath (>= 0 device, -1 the chain instrument, RackCore::midiTarget(i) MIDI effect).
    void routeNestedCvBaseEdit(int32_t trackId, int32_t rack, int32_t chain, int32_t slot, int32_t param, float value);
    // The base a CV link holds for this target, if one targets it (what a UI edit sets).
    bool cvBaseValue(int32_t targetKind, int32_t trackId, int32_t device, int32_t param, float& out) const;
    void restoreRemovedCvTargets(const Graph& next);
    bool buildRoutingCv(int32_t owner, const NotaCvRoute& route, CvLink& result) const;
    int32_t addCvLinkFull(int32_t trackId, int32_t sourceKind, int32_t modId, int32_t srcDev, int32_t srcParam,
        int32_t targetKind, int32_t targetTrack, int32_t targetDevice, int32_t targetParam);
    const Modulator* modulatorPtr(const Track& t, int32_t modId);
    // Keep CV-link targetDevice indices valid after a device on `track` was removed
    // (removedIndex>=0) or moved (from/to). Clones the affected owner tracks + republishes.
    // midi: the edit was on the MIDI-effect chain — fix up MidiFx-target links (param sources
    // name insert effects, so they stay); otherwise Device-target links and param sources.
    void remapCvLinksAfterDeviceChange(int32_t track, int32_t removedIndex, int32_t from, int32_t to, bool midi = false);
    // Keep automation-lane deviceIndex valid after an effect (midi=false) or MIDI effect
    // (midi=true) on `nt` was removed (removedIndex>=0; its lanes are dropped) or moved
    // (from/to). Edits `nt` in place before it is published, so it shares the device
    // edit's undo step; also fixes in-flight write / override lane references.
    void remapAutomationAfterDeviceChange(Track& nt, bool midi, int32_t removedIndex, int32_t from, int32_t to);

    // automation write (M9-C, message thread)
    void sampleAutomationWritesAt(double beat); // grow active lanes to (beat, control-value)
    void finishAllWrites();                     // clear active writes + suppressRead
    void setLaneSuppressRead(int32_t trackId, int32_t laneIndex, bool suppress); // raw republish
    float currentTargetValue(const Track& t, int32_t target, int32_t deviceIndex, int32_t paramIndex) const;

    // message thread
    void installRackPluginFactory(); // wire RackCore::pluginFactory to the plugin host bridge
    std::shared_ptr<Track> findTrackAuthoring(int32_t id) const;
    double renderSampleAtBeat(double beat, double blockStart, double spb) const {
        return transport_.hasTempoMap() ? blockStart + transport_.samplesAtBeat(beat) - transport_.playheadSamples() : beat * spb;
    }
    std::shared_ptr<Track> cloneTrack(const Track& t) const;
    static bool mainAudioOrder(const Graph& graph, std::vector<size_t>& order);
    bool needsMainAudioPlan(const Graph& graph) const;
    static void mergeRoutingSends(std::vector<RoutingSendChange>& into, const std::vector<RoutingSendChange>& later);
    void restoreRoutingSends(Graph& graph, const std::vector<RoutingSendChange>& changes, bool after) const;
    void captureInverseRoutingSends(UndoEntry& inverse, const UndoEntry& entry, bool after) const;
    void captureRoutingSendSnapshot(UndoEntry& entry) const;
    bool repairRoutingFeedback(Graph& graph, const UndoEntry& target, UndoEntry& inverse, bool after) const;
    void prepareMainAudio(Graph& graph) const;
    // Articulation timelines (specs/085), kept current by publishRaw.
    static bool articulationsCurrent(const Track& t);
    static void settleArticulations(Track& t);
    std::shared_ptr<SampleBuffer> findSampleById(int64_t sampleId) const; // M7-6b
    static std::shared_ptr<SampleBuffer> chainSampleById(const RackCore* rack, int64_t sampleId, int depth);
    void publish(std::shared_ptr<Graph> g);                               // checkpoints (undo), then publishRaw
    // Swap live/authoring only, no undo entry. `restored`: the graph holds tracks published
    // before (undo, redo, a take retry) that a render may still be reading, so a track whose
    // take-join fades must change is cloned rather than written in place.
    void publishRaw(std::shared_ptr<Graph> g, bool restored = false);
    static void applyTelemetryMode(const Graph& g, dsp::TelemetryMode mode);
    // Releases the clip notes an edit took away while they sounded (#649); see Engine.cpp.
    void releaseVanishedClipNotes(const Graph& before, const Graph& after);
    void configureClipWarp(AudioClip& c, double spb, double devSR); // build the clip's warp cache (unless deferred)
    void configureTempoWarp(AudioClip& c, const std::shared_ptr<const TempoMap>& map, double devSR, bool force = false);
    const AudioClip* warpBuildTargetClip() const;             // in-progress build target, revalidated (null = abandon)
    void reconfigureAllWarpStreams();                         // rebuild warp caches for the current tempo + device SR
    void reconfigureAllWarpStreams(double spb, double devSR); // …for an explicit tempo (tempo-change path)
    void propagateSampleRate(double sr); // re-prepare every instrument/device/MIDI-FX (incl. master) at sr
    void republishWithTrack(int32_t trackId, std::shared_ptr<Track> nt);    // checkpoints
    void republishWithTrackRaw(int32_t trackId, std::shared_ptr<Track> nt); // no undo entry
    void resolveLoadedPluginLanes(); // plug-in-param lanes made while their plug-in loaded (specs/113)
    // A hosted plug-in that left the project (removed, its track deleted, the project closed)
    // while still loading gives up its load: its card is gone, so nothing may wait for it.
    // Undo brings it back as "couldn't load", with Try again (specs/113).
    void giveUpVanishedPluginLoads(const Graph& before, const Graph& after);
    void pushUndo(); // snapshot authoring_ onto the undo stack, clear redo
    // specs/073: rebuild the arrangement with [lo,hi) remapped by `regions` (which tile it),
    // set `sections`, and publish it as one undo step.
    void remapTimeline(double lo, double hi, const std::vector<TimeRegion>& regions, std::vector<Section> sections);
    // insertTime's track/lane work into a fresh graph `g` (graph-level fields already
    // inherited); false when nothing moved.
    bool insertTimeInto(Graph& g, double at, double len, bool duplicate);
    void reapplyRackMacros(); // after undo/redo: racks drive their shared children again
    // specs/069: a structural snapshot freezes send levels, and a send is not its own undo
    // step. When the returns still sit on the same buses, copy the live levels onto the
    // restored tracks. When a return was added, removed or moved, keep the snapshot's
    // levels — those buses belong to that edit.
    void keepLiveSends(Graph& restored, const Graph& live) const;
    void reapplyCcRoutes();             // after undo/redo: Arps take their restored snapshot's targets
    void syncCcRoutes(Graph& g);        // before a publish: routes of fresh tracks from their Arps
    void republishCcRoutes(int32_t trackId); // after a live CC target change: publish its route
    bool ccRoutesUsed_ = false;         // no Arp has had a CC target yet: undo / redo skip the walk
    bool ccDestsSet_ = false;           // no CC target was ever set: publishes skip syncCcRoutes
    int32_t trackLatency(const Track& t) const;
    std::shared_ptr<Instrument> cloneInstrument(const Track& src) const; // duplicateTrack helper
    std::shared_ptr<Instrument> cloneInstrumentFrom(const Instrument& src) const;
    std::shared_ptr<Instrument> cloneInstrumentBody(const Instrument& src) const;
    // Copies of the automation lanes on one device of `t` (family as transferDevice; for the
    // instrument, PluginParam lanes with deviceIndex < 0), in lane order.
    std::vector<TrackLane> deviceLanes(const Track& t, int32_t family, int32_t index) const;
    std::shared_ptr<Device> cloneDevice(const Device& src) const;
    std::shared_ptr<MidiDevice> cloneMidiDevice(const MidiDevice& src) const;
    std::shared_ptr<Device> clipDevice_;   // device clipboard (#238): a clone of the copied audio effect
    std::shared_ptr<MidiDevice> clipMidi_;
    std::shared_ptr<Instrument> clipInstrument_; // the instrument on the device clipboard (specs/043)
    // Several devices on the clipboard (specs/044), in chain order; empty while the single
    // fields above hold it.
    struct ClipEntry {
        std::shared_ptr<MidiDevice> midi;
        std::shared_ptr<Instrument> inst;
        std::shared_ptr<Device> dev;
    };
    std::vector<ClipEntry> clipMany_;
    int32_t insertDeviceClone(int32_t trackId, std::shared_ptr<Device> dev, int32_t atIndex);
    int32_t insertMidiEffectClone(int32_t trackId, std::shared_ptr<MidiDevice> md, int32_t atIndex); // ... or of the copied MIDI effect (one of the two at a time)
    void recomputePdc(bool resetChangedDelays = false); // message thread: realign all tracks
    void setLatencyConfigurationParam(Device& device, int32_t param, float value);
    Device* deviceAt(int32_t trackId, int32_t deviceIndex) const;
    MidiDevice* midiDeviceAt(int32_t trackId, int32_t index) const;
    void openMidiInput(); // (re)connect MIDI sources per midiConfig_
    // MIDI-thread MPE decoding, one per input source (each touched only by its own thread).
    // One per source (specs/086), so each event carries its source and the channel of the
    // message being decoded; a source's sink is touched only by that source's thread.
    struct MpeSink final : MpeInput::Sink {
        Engine* e = nullptr;
        int32_t source = -1, channel = 0;
        void mpeNoteOn(int32_t pitch, float velocity) override { e->noteOn(pitch, velocity, source, channel); }
        void mpeNoteOff(int32_t pitch) override { e->noteOff(pitch, 0.0f, source, channel); }
        void mpeNoteOffVelocity(int32_t pitch, float velocity) override { e->noteOff(pitch, velocity, source, channel); }
        void mpeExpression(int32_t pitch, int32_t dim, float value) override {
            e->noteExpression(pitch, dim, value, source, channel);
        }
        void mpeController(int32_t ctl, float value) override { e->controller(ctl, value, source, channel); }
    };
    std::array<MpeSink, MidiInput::kMaxSources> mpeSinks_;
    std::vector<std::string> midiSourceUids_; // source index -> uid of the connected input (message thread)
    std::array<MpeInput, MidiInput::kMaxSources> mpeInputs_;
    // Every channel message / complete SysEx from any input (MIDI thread, or the message
    // thread for test ports) comes through here: claimed → surface, else instruments.
    void onMidiMessage(int32_t source, int32_t status, int32_t channel, int32_t d1, int32_t d2);
    void onMidiSysex(int32_t source, const uint8_t* data, int32_t len);
    MidiSurface midiSurface_;
    struct TestMidiPort {
        std::string name;
        int32_t source = 0;
        MidiParser parser;
        MidiLoopback sent;
        std::atomic<bool> removed{false}; // unplugged (specs/115): no input, no output
        // Every message delivered to its output with its due time (specs/115). The MIDI out
        // thread and the message thread both deliver; the lock is never taken on the audio thread.
        struct Sent {
            uint64_t dueNs;
            std::vector<uint8_t> bytes;
        };
        std::mutex logMx;
        std::deque<Sent> log;
    };
    std::vector<std::unique_ptr<TestMidiPort>> testMidiPorts_; // grows only; guarded by testPortsMx_
    mutable std::mutex testPortsMx_;                          // message + MIDI out threads, never audio
    // MIDI out (specs/115): the block clock External MIDI stamps its messages with, the frames an
    // offline render has counted, and the thread that owns every MIDI output. Declared after the
    // test ports, so it stops (and releases what it holds) before they go.
    MidiRenderClock midiClock_;
    uint64_t offlineFrames_ = 0;
    MidiOutService midiOut_;
    bool externalMidiRouted_ = false; // the last publish handed the MIDI out thread a route (message thread)
    void syncExternalMidi(const Graph& g);
    std::vector<MidiInput::PortInfo> midiPortRows_;
    std::vector<MidiOutput::Destination> midiOutputRows_;
    void renderPreview(float* out, int32_t numFrames); // mix the audition voice

    std::unique_ptr<AudioBackend> backend_;
    AudioConfig config_;    // chosen device/rate/buffer (M7-1)
    AudioSystem activeSystem_ = AudioSystem::Wasapi; // what backend_ is (after any fallback)
    std::string audioFallbackReason_;                // why ASIO didn't start (specs/049)
    std::string asioSkipOnce_; // set when the running driver went silent: the next start runs WASAPI
    MidiConfig midiConfig_; // enabled MIDI inputs (M7-2)
    std::unique_ptr<MidiInput> midiInput_;
    std::unique_ptr<GamepadInput> gamepadInput_; // game controller note input
    CommandQueue commands_;
    MidiQueue liveMidi_;
    std::mutex liveMidiMx_;   // producer side only (UI, MIDI threads)
    MidiQueue remoteMidi_;    // track-addressed notes (any thread → audio)
    std::mutex remoteMidiMx_; // producer side only
    RecordedQueue recorded_;
    RecordedExprQueue recordedExpr_;
    RecordedCtlQueue recordedCtl_;
    // Session performance → Arrangement (#971, specs/109): the audio thread reports each launch,
    // stop, loop seam and transport stop of a running pass; poll() folds them into sessionPass_.
    // passSerial_ names the running pass (0 = none): the audio thread opens a pass once per serial
    // (rtPassSerial_), so a retry's new serial re-reports what plays, and stale reports are dropped.
    SpscRingBuffer<LaunchEvent, 1024> launchEvents_;
    std::atomic<uint32_t> passSerial_{0};
    std::atomic<int32_t> passDropped_{0};
    uint32_t rtPassSerial_ = 0; // audio thread
    double rtPassEndBeat_ = 0.0; // audio thread: where the last reported segment ended (a Stop ends the spans there)
    uint32_t passSerialNext_ = 0;
    SessionPass sessionPass_;                       // message thread
    std::vector<std::shared_ptr<Track>> passBase_;  // the tracks when the pass began (take notes)
    size_t passUndoBase_ = 0;                       // undoStack_ size when the pass began
    std::shared_ptr<Graph> passGraph_;              // authoring_ when the pass began (its undo state)
    std::vector<int32_t> passArmed_;                // tracks armed when the pass began (their input records)
    mutable std::mutex exprMx_; // the expression store
    std::unordered_map<int32_t, std::shared_ptr<const NoteExpr>> exprStore_;
    int32_t nextExprId_ = 1;
    // (lane/pitch, onset, routed token) distinguishes simultaneous notes from separate sources.
    std::map<std::tuple<int32_t, double, uint64_t>, NoteExpr> pendingExpr_;
    void collectRecordedExpr();
    void attachRecordedExpr(Note& n, int32_t pitch, double startBeat, uint64_t token);
    ControlEventQueue midiControl_; // incoming CC/note-on for MIDI-learn (AR-6)
    Transport transport_;

    std::shared_ptr<Graph> authoring_;
    uint64_t nextGraphRevision_ = 0; // authoring thread only
    uint64_t nextMidiPipelineRevision_ = 0;
    // The graph the audio thread renders. A replaced one is freed once two renders have
    // finished after it, on the message thread (deleted tracks' plug-ins with it).
    SnapshotHistory<Graph> graphHist_;
    int32_t nextTrackId_ = 1;
    int32_t nextTakeId_ = 0;    // AudioTake::id (specs/067); never reused in a session
    // A project load restored a join whose takes are gone (restoreJoinedEdges). With it and
    // nextTakeId_ still 0 no clip can have a take join, so publishRaw skips settling them.
    bool joinedEdgesRestored_ = false;
    int32_t nextTakeGroup_ = 0; // AudioTake::group
    // The tempo setBpm last asked for. The transport only takes it on the audio thread, so
    // message-thread layout that must agree with the next block reads this instead.
    double authoringBpm_ = 120.0;
    // Beats per frame of `sampleRate` audio at authoringBpm_ (the mapping unwarped clips play
    // at; the device rate cancels out); 0 without a rate.
    double beatsPerSourceFrame(double sampleRate) const;
    // Samples per beat at authoringBpm_. setBpm stores that before the transport applies it,
    // so a message-thread carve reads this instead of transport_.samplesPerBeat().
    double authoringSamplesPerBeat() const;
    // Re-place every take and the unwarped comp sections still where their take put them on
    // authoringBpm_'s mapping (after a tempo change or an undo/redo). No undo entry.
    void placeTakesForTempo();
    // The edges that play without a fade, per clip (bit 1 head, bit 2 tail): where unwarped
    // take sections of one group meet, and where a join that already played full-level still
    // meets (flatten and delete clear the take id). Both clips must be active. O(n log n).
    std::vector<uint8_t> takeJoinEdges(const Track& t) const;
    // Write takeJoinEdges into the clips' fade flags; true if any changed. Message thread,
    // on a track no render can see yet (publishRaw decides which).
    bool settleTakeJoins(Track& nt) const;
    bool takeJoinsSettled(const Track& t) const;
    // False when takeJoinEdges cannot turn an edge off and every edge already fades: no clip
    // is an unwarped take section and none keeps a join. publishRaw runs on every edit, undo
    // and redo, so it checks this first and skips the rest (perf-gate edit-warp-split).
    static bool mayHaveTakeJoins(const Track& t);

    // Clip clipboard (copy/cut/paste). Holds a clone of the copied clip; kind -1 empty.
    int32_t clipboardKind_ = -1; // -1 none, 0 audio, 1 midi
    MidiClip clipboardMidi_;
    AudioClip clipboardAudio_;
    // Track automation carried with the clipboard clip: one lane per bound target with
    // the points inside the clip's span, beats stored RELATIVE to the clip start.
    // Reapplied on paste/duplicate. clipboardAutoTrack_ = the source track (so a paste
    // back onto it can restore device/plugin lanes, whose indices are track-positional).
    std::vector<TrackLane> clipboardAuto_;
    int32_t clipboardAutoTrack_ = -1;

    // Block clip clipboard (multi-selection). Each entry is one captured clip with its
    // source track, kind, position relative to the block start, display length, payload,
    // and clip-relative automation. clipboardBlockLen_ = the block's total span.
    struct BlockClip {
        int32_t trackId = -1;
        int32_t kind = -1;     // 0 audio, 1 midi
        double relStart = 0.0; // beats from the block start
        double len = 0.0;      // display length in beats
        bool sameTrack = true; // false once remapped to another track
        AudioClip audio;
        MidiClip midi;
        std::vector<TrackLane> autom; // clip-relative automation snippet
    };
    std::vector<BlockClip> clipboardBlock_;
    double clipboardBlockLen_ = 0.0;
    bool clipboardBlockOverwrite_ = false; // a range copy: paste replaces what it lands on
    int32_t clipboardBlockAnchor_ = -1;    // a range copy: its top row (remap anchor), else -1
    // Clips created by the last block paste/duplicate — (trackId, clipIndex) — so the UI
    // can re-select exactly what it produced.
    std::vector<std::pair<int32_t, int32_t>> lastPlaced_;

    // Track clipboard: fully independent clones of the copied set, engine order (empty = none).
    // Each clone keeps its source id so paste can re-link group membership inside the set.
    std::vector<std::shared_ptr<Track>> trackClipboard_;

    // Automation carried with clips (copy/cut/paste/duplicate). captureClipAutomation
    // pulls the points in [start,end] out of every lane, offset to clip-relative beats.
    // applyClipAutomation re-lands them at placedStart (clearing that span first on each
    // matching lane); non-Volume/Pan lanes are applied only on the source track (sameTrack)
    // since device/param indices are positional. removeAutomationInRange clears a span.
    // Blocks clear all landing spans first, then insert; ordinary callers replace in one pass.
    enum class ClipAutomationPass { Replace, Clear, Insert };
    std::vector<TrackLane> captureClipAutomation(const Track& t, double start, double end) const;
    void applyClipAutomation(Track& nt, int32_t trackId, const std::vector<TrackLane>& snips, double placedStart,
        double len, bool sameTrack, ClipAutomationPass pass = ClipAutomationPass::Replace) const;
    static void removeAutomationInRange(Track& t, double start, double end);
    // Two tracks have an identical device layout (same instrument kind + same device kinds in
    // order), so device/plugin automation can safely follow a clip between them (req 8.3.4).
    static bool tracksDeviceLayoutMatch(const Track& a, const Track& b);

    // Block clipboard internals. captureBlock pulls the selected clips (+ automation) into
    // BlockClip entries rebased to the block start, returning the block's total length.
    // placeBlock re-lands a captured block at placedStart onto the same tracks, shifting the
    // WHOLE block right by a single shared delta to clear existing clips, and publishes all
    // touched tracks in one undo step; it records the placed clips in lastPlaced_. With
    // overwrite it never shifts: the block lands at placedStart and carves what it covers.
    std::vector<BlockClip> captureBlock(const std::vector<std::pair<int32_t, int32_t>>& sel, double& blockLen) const;
    void placeBlock(const std::vector<BlockClip>& items, double placedStart, bool overwrite = false);
    // Remap a block by the track-index delta from its top track to destTrackId, dropping
    // clips that fall off the track list or onto a track of the other kind. anchorTrackId >= 0
    // pins the "top track" instead (a range block: the range's top row, even when empty).
    std::vector<BlockClip> remapBlock(const std::vector<BlockClip>& items, int32_t destTrackId,
                                      int32_t anchorTrackId = -1) const;
    int32_t landBlockInSession(const std::vector<BlockClip>& items, int32_t startScene);
    // A fresh slot looping one arrangement clip (see Engine_Session.cpp).
    SessionSlot slotFromMidiClip(const MidiClip& m) const;
    SessionSlot slotFromAudioClip(const AudioClip& a);

    // Build a fully independent copy of a track (fresh id + cloned instrument/devices).
    std::shared_ptr<Track> deepCloneTrack(const Track& src, int32_t newId, bool withContent = true);
    // The tracks in ids plus every descendant of a group among them, in engine order.
    std::vector<std::shared_ptr<Track>> expandTrackSet(const int32_t* ids, int32_t n) const;
    void compactReturns(Graph& g) const; // renumber return buses 0..n-1 + remap sends (after a delete)
    // Publishes fresh deep clones of src (returns skipped) after afterId, or before the
    // returns when afterId isn't a regular track. Group links inside the set follow the
    // copies; a member whose group is outside the set keeps it (keepParent) or joins rootParent.
    std::vector<int32_t> insertTrackClones(
        const std::vector<std::shared_ptr<Track>>& src, int32_t afterId, int32_t rootParent, bool keepParent);
    // Carve [ns, ne) out of a track's audio clips (overwrite/comp on record + drag).
    // `spb` is the samples-per-beat the caller used to measure `ns` and `ne`.
    void overwriteAudioClipsInRange(std::vector<AudioClip>& clips, double ns, double ne, double spb);
    // The same for MIDI clips, and an audio clip cut to the timeline range [ns, ne) (#971).
    static void overwriteMidiClipsInRange(std::vector<MidiClip>& clips, double ns, double ne);
    AudioClip sliceAudioClip(const AudioClip& c, double ns, double ne) const;

    // Session performance → Arrangement (#971, specs/109). Message thread unless noted.
    void beginSessionPass(bool performanceOnly);
    void drainSessionPass();               // poll(): reports → spans
    bool finishSessionPass(double stopBeat); // write the spans as clips; true if anything was written
    void abandonSessionPass();             // a discarded take: forget what the pass heard
    bool sessionPlayingOrQueued() const;   // a Session clip plays or waits to launch on some track
    void pushPassEvent(const LaunchEvent& e) { // audio thread
        if (!launchEvents_.push(e)) passDropped_.fetch_add(1, std::memory_order_relaxed);
    }
    bool passRecordsInput(const Track& t) const; // #971: a track whose input the pass's take records
    void writePassTrack(int32_t trackId, const std::vector<const PlayedSpan*>& spans);
    void reportPassEvents(Graph* g, double segBeat, double segBeats); // audio thread, after a segment
    void writePassTempo();

    // Loop region mirror (see loopEnabled()/loopStart()/loopEnd()).
    bool loopEnabled_ = false;
    double loopStart_ = 0.0, loopEnd_ = 0.0;

    // Automation-follows-clips state (req 8.3).
    bool automationLock_ = false;
    // Short ADSR fade written at an audio split (issue #286). Authoring thread only.
    bool splitFades_ = true;
    double splitFadeBeats() const;
    bool lastMoveKeptDeviceAuto_ = false;

    // Audio preview / audition (M7-4a): the message thread publishes a decoded
    // buffer via previewLive_ (raw ptr), keeping it alive in previewHold_ and
    // retiring the old one — same lifetime dance as the graph snapshots, so the
    // audio thread never reads a freed buffer. The retired list is message-thread
    // only: each entry carries the audio thread's render epoch at retirement and is
    // freed once two more renders have finished (none can still hold its pointer),
    // so the audio thread neither touches the list nor frees memory.
    void publishPreview(std::shared_ptr<SampleBuffer> buf);
    void reapPreview();
    std::shared_ptr<SampleBuffer> previewHold_;
    std::vector<std::pair<uint64_t, std::shared_ptr<SampleBuffer>>> previewRetired_;
    std::atomic<uint64_t> previewEpoch_{0}; // audio thread: +1 per renderPreview call
    std::atomic<SampleBuffer*> previewLive_{nullptr};
    std::atomic<bool> previewActive_{false};
    std::atomic<bool> previewRestart_{false};
    std::atomic<double> previewStartSec_{0.0}; // where a restart begins (source seconds)
    std::atomic<bool> previewLoop_{false};
    std::atomic<float> previewGain_{1.0f};                // linear, ramped per block
    std::atomic<double> previewPosSec_{0.0};              // playhead published for the UI
    std::string previewPath_;                             // message thread: the file previewHold_ decodes
    double previewPos_ = 0.0;                             // audio-thread only, source frames
    float previewGainCur_ = 1.0f;                         // audio-thread only
    std::atomic<float> previewScope_[kPreviewScope] = {}; // mono ring, audio thread writes
    std::atomic<int64_t> previewScopeW_{0};               // samples written so far
    std::list<std::pair<std::string, std::shared_ptr<SampleBuffer>>> auditionCache_; // MRU first

    // Undo/redo stacks (M6-6, specs/009). Entries hold retained Graph snapshots (cheap —
    // sample buffers are shared via shared_ptr) and/or mix value changes.
    std::vector<UndoEntry> undoStack_;
    std::vector<UndoEntry> redoStack_;
    uint64_t undoPushCount_ = 0; // bumped by every structural checkpoint (gesture merge)
    struct OpenMixGesture {
        int32_t handle;
        std::vector<MixChange> targets;
        uint64_t pushCountAtBegin;
        size_t stackSizeAtBegin;
    };
    std::vector<OpenMixGesture> mixGestures_; // message thread; `before` filled at begin
    int32_t nextMixGesture_ = 1;
    bool mixValue(const MixTarget& t, float& v) const; // current value; false = gone
    bool paramTargetExists(MixKind kind, int32_t trackId, int32_t deviceIndex, int32_t paramIndex) const;

    // ---- preset tags (specs/048, Engine_Presets.cpp) ----
    // What preset a device was loaded from: its id, display name and the parameter values
    // right after it applied. Devices hold an index into this append-only table (0 = none),
    // so a tag change is a float-valued mix step and undo/redo restore it.
    struct PresetTagData {
        std::string id, name;
        std::vector<float> base;
    };
    std::vector<PresetTagData> presetTags_ = std::vector<PresetTagData>(1);
    // The parameter values a tag compares (a CV-modulated param's link base, not its live value).
    bool presetSurfaceValues(int32_t trackId, int32_t surface, int32_t index, std::vector<float>& out) const;

  public:
    // surface: 0 audio effect (index = chain position), 1 the instrument (index ignored),
    // 2 MIDI effect (index = MIDI-FX chain position).
    int32_t presetTagOf(int32_t trackId, int32_t surface, int32_t index) const; // -1 no device
    bool setPresetTagIndex(int32_t trackId, int32_t surface, int32_t index, int32_t tag);
    // A new tag for the device: base = `base` (n values) or, when null, the values it holds now.
    // Sets it (no undo step of its own: call it inside a mix gesture that targets the tag).
    int32_t setPresetTag(int32_t trackId, int32_t surface, int32_t index, const char* id, const char* name,
        const float* base, int32_t n);
    const PresetTagData* presetTagData(int32_t tag) const;
    // -1: no tag / no device; 0: the device holds its preset's values; 1: modified.
    int32_t presetModified(int32_t trackId, int32_t surface, int32_t index) const;
    bool presetTagSelfTest();

  private:
    // The EQ-8 annotation states undo steps point at (specs/049): append-only, 0 = none. A step
    // holds the indices of the device's whole state before and after the edit.
    std::vector<std::vector<uint8_t>> noteStates_ = std::vector<std::vector<uint8_t>>(1);
    size_t noteStatesKept_ = 1; // its size after the last compaction
    void compactNoteStates(bool force = false);
    bool applyMix(const MixChange& c, bool after); // write before/after; false = gone
    static void mergeMix(std::vector<MixChange>& into, const std::vector<MixChange>& later);
    static constexpr size_t kMaxUndoDepth = 128;
    int32_t undoGroupDepth_ = 0; // open beginUndoGroup() calls
    size_t undoGroupBase_ = 0;   // undoStack_ size when the outermost group began

    std::atomic<float> masterVolume_{1.0f};
    std::atomic<float> masterPeakL_{0.0f};
    std::atomic<float> masterPeakR_{0.0f};
    std::atomic<float> masterRmsL_{0.0f};
    std::atomic<float> masterRmsR_{0.0f};
    // Master stereo measurement (specs/008): running L², R², L·R after the master volume.
    std::atomic<float> masterStereoL_{0.0f}, masterStereoR_{0.0f}, masterStereoLR_{0.0f};
    std::atomic<bool> recording_{false};
    std::atomic<int32_t> xruns_{0};    // device dropouts since launch (M7-8)
    std::atomic<float> cpuLoad_{0.0f}; // smoothed RT DSP load 0..1 (Phase 11)
    std::atomic<dsp::TelemetryMode> telemetryMode_{dsp::TelemetryMode::OnDemand};
    // Set by start() before the device opens, cleared (release) once every node is re-prepared
    // at the negotiated rate: while set, render() outputs silence and never touches the graph.
    std::atomic<bool> renderSuspended_{false};
    // Device callbacks inside render() right now. start() waits for 0 before re-preparing
    // nodes: a render stuck in a plug-in (an ASIO driver given up on) must not overlap it.
    std::atomic<int32_t> rendersInFlight_{0};
    std::atomic<double> launchQuant_{4.0}; // Session launch quantize, beats (M5-2)
    // Arrangement playback active (M5): true after main Play / arrangement record; false in a
    // session-only jam. Read on the audio thread to gate arrangement clip content per track.
    std::atomic<bool> arrangementActive_{false};
    std::atomic<int32_t> countInBars_{0};        // count-in length setting (bars)
    std::atomic<bool> loopRecordReplace_{false}; // loop record mode setting (true = replace)
    // Loop record passes (audio thread): the take's current pass, the mode latched for it, and
    // whether a fresh note already fired its replace. replaceUpTo_ (audio → message, release):
    // this take's notes from passes before it are to be removed (collectRecorded applies it).
    int32_t recordPass_ = 0;
    bool passReplace_ = false;
    bool passTriggered_ = false;
    std::atomic<int32_t> replaceUpTo_{0};
    void triggerPassReplace(); // audio thread: a fresh recorded note-on in this pass
    // The notes this take appended to its Arrangement clip (message thread), by identity so a
    // replace removes exactly them — never notes the clip held before the take.
    struct TakeNote {
        int32_t pitch;
        double absStart;
        int32_t pass;
    };
    std::vector<TakeNote> takeNotes_;
    int32_t appliedReplaceUpTo_ = 0;
    // Recorded controllers folding into the take (message thread, specs/020). Each controller a
    // pass moves is replaced over the range it touched — from its first point in the pass to the
    // pass end (or the record stop) — so overdubbing a controller never interleaves two takes of
    // it; controllers it didn't move, and the notes, stay.
    struct CtlFold {
        std::vector<RecordedCtl> run; // this range's points since the last commit
        bool open = false;            // a replace range is running
        int32_t pass = 0;
        double startAbs = 0.0; // range start (take beats)
        double lastAbs = 0.0;  // the range's latest point (take beats)
        bool hasCommitted = false;
        AutomationPoint committed{};                   // the range's last committed point (take beats)
        std::shared_ptr<const ControllerCurve> before; // the clip's curve when the range opened
    };
    std::array<CtlFold, kCtlCount> ctlFold_{};
    std::vector<RecordedCtl> ctlBatch_; // drained this poll, in arrival order
    bool ctlStopPending_ = false;       // the take stopped: close the open ranges there
    double ctlStopAt_ = 0.0;
    struct TakeCtl {
        int32_t ctl;
        double absBeat;
        int32_t pass;
    }; // committed by this take
    std::vector<TakeCtl> takeCtls_;
    void resetCtlFold();
    // Fold ctlBatch_ (and a pending stop) into the take's clip. clipStartAbs is the clip's start
    // on the take clock (0 for a Session slot, whose take is loop-local over slotLen). Returns
    // true when the clip changed.
    bool foldRecordedCtl(MidiClip& clip, double slotLen);
    // final: the range ends here, commit every point; otherwise a moving curve keeps its last
    // thinned segment back for the next poll, so thinning spans polls (one gesture, few points).
    void commitCtlRun(MidiClip& clip, int32_t ctl, double slotLen, bool final);
    void closeCtlRange(MidiClip& clip, int32_t ctl, double atAbs, double slotLen);
    // A take that ends without a record stop (a Session slot take finalised, the record track
    // disarmed): fold what is still queued or held back into it now, while its target is known.
    void flushCtlTake();
    std::atomic<double> uiCountIn_{0.0}; // beats of count-in left (UI mirror)
    // False while a count-in runs: takes started from stop don't capture the clicks-only
    // pre-roll (the hardware tap and the internal-resampling tap both honour it).
    std::atomic<bool> captureGate_{true};
    bool recordCountIn_ = false; // setRecording → startAudioRecording: count-in pending
    void playClock();            // push a TransportPlay command without touching arrangementActive_
    bool enqueueTransportStart(int32_t countInBars);
    // Click `bars` of count-in, then roll the clock (arrangementActive_ untouched). Message thread.
    void startCountIn(int32_t bars);
    // A Session take started from stop counts in first (#158). sessionCountIn_: this take
    // started the count-in (message thread). countInLaunchScene_: the slot the audio thread
    // launches on recordSlotPlayer_ the moment the count-in runs out, -1 once launched or
    // cancelled. sessionCountInUndo_: undoPushCount_ right after a fresh take's empty clip was
    // added, so a take stopped during its count-in can take that clip back out.
    bool sessionCountIn_ = false;
    std::atomic<int32_t> countInLaunchScene_{-1};
    bool sessionCountInFresh_ = false;
    uint64_t sessionCountInUndo_ = 0;
    void cancelSessionCountIn();
    void finalizeSessionRecord(bool relaunch); // materialise an in-progress session take
    // Build a fresh graph with a new scene count, cloning tracks so slot vectors resize safely.
    std::shared_ptr<Graph> rebuildScenes(
        int32_t newCount, const std::function<void(std::vector<SessionSlot>&)>& mutate);
    // Session P0 helpers (message thread).
    int32_t insertSceneRow(int32_t at, int32_t copyFrom, bool capturePlaying);
    void remapPlayers(const std::function<int32_t(int32_t)>& map); // shift players after a row insert/remove
    // quantOverride >= 0 replaces the slot's / global launch quantum for this request (#481).
    void launchSlotImpl(Track& t, int32_t scene, float velocity, bool fromScene, int32_t gen = 0,
                        double quantOverride = -1.0);
    void serviceSessionFollow(); // poll(): scene follow + fixed-length capture
    // Landing rules (#481, specs/111). A fresh take that lands as a playable clip is noted here
    // (message thread) and served on the next poll(): its slot's rule queues one scene launch. A
    // global stop or a row delete lands takes with notes muted. The rule's launch still waiting is
    // watched so an undone take (or deleted clip) withdraws it.
    void noteTakeLanded(int32_t trackId, int32_t scene);
    void serviceLandingRules();
    std::vector<std::pair<int32_t, int32_t>> landedTakes_; // (track, scene) landed since the last poll
    struct RuleWait {
        int32_t gen = 0, trackId = 0, scene = -1;
    } ruleWait_;
    int32_t landingMuted_ = 0;
    struct LandingMute {
        Engine& e;
        explicit LandingMute(Engine& en) : e(en) { ++e.landingMuted_; }
        ~LandingMute() { --e.landingMuted_; }
    };
    void remapLandingScenes(Graph& g, const std::function<int32_t(int32_t)>& map);
    std::atomic<bool> sessionFollow_{true};
    double sessionRecordLen_ = 0.0; // fixed session record length, beats (0 = off)
    int32_t sceneFollowScene_ = -1; // last launched scene (for scene follow)
    double sceneFollowStart_ = 0.0; // beat it started at (quantized)
    // #480: a scene launch waits for its boundary until one of its requests applies (confirmed:
    // its follow and tempo go ahead) or none is left queued (cancelled or replaced: the tempo change
    // is dropped and the follow that ran before it comes back). Each launch has a generation that
    // its tracks' requests carry (SessionPlayer::pendingGen / appliedGen).
    int32_t sceneLaunchGen_ = 0;
    int32_t waitSceneGen_ = 0, waitScene_ = -1; // the waiting launch (gen 0 = none)
    int32_t prevFollowScene_ = -1;              // the scene follow running before it
    double prevFollowStart_ = 0.0;
    bool waitFromFollow_ = false;               // a scene follow action made the waiting launch
    template <typename Match> bool aimLaunchCancel(bool wholeScene, Match match);
    bool sceneLaunchWaiting(); // resolve the waiting launch (poll, and before a new one); true while it waits
    // A launched scene's tempo / signature, applied by poll() on the boundary it starts on.
    bool sceneTempoPending_ = false;
    double sceneTempo_ = 0.0, sceneTempoAt_ = 0.0;
    int32_t sceneSigNum_ = 0, sceneSigDen_ = 0;
    void applySceneTempo();
    bool sceneTempoApplied_ = false;
    // A fresh MIDI take into an empty slot grows until stopped (no fixed length), then is
    // cut to whole quanta.
    static constexpr double kGrowingTakeBeats = 4096.0;
    bool recordSessionGrowing_ = false;
    // The Session take's length as resolved from its slot when it started (#503): beats, 0 =
    // open-ended. It sizes the take; each slot of the take stops on its own lane's lenBeats.
    double recordSessionLen_ = 0.0;
    bool recordSessionOwnLen_ = false; // recordSessionLen_ is the slot's own (not Fixed's)
    bool takeLengthReached_ = false;   // a take is landing because its length ran out (poll())
    static bool ownTakeLength(const SessionSlot* s) {
        return s && !s->hasClip && s->nextTake.mode == SlotTakeMode::Fixed;
    }
    static constexpr int32_t kMaxTakeBars = 64;   // a slot's prepared take: 1 beat .. 64 bars
    static constexpr int32_t kMaxMeterBeats = 32; // a time signature's largest numerator
    double resolveTakeBeats(const SessionSlot* s) const;
    // Writes a clip's slot over another, keeping the destination's next-take length: that belongs
    // to the slot, not to the clip (#503).
    static void replaceSlotContent(SessionSlot& dst, SessionSlot src);
    double roundedTakeBeats(double beats) const;
    double audioClipBeats(const AudioClip& c) const;
    void syncSessionAudioSlot(Track& t, int32_t clipIndex) const;
    // Mix one audio clip (warp cache / resampled source, envelopes, ADSR, edge fades) into
    // `dst` for the block at blockStart samples on the clip's timeline. Adds; never clears.
    // Mapped = on the tempo map's clock (blockStart is the elapsed-sample clock). The
    // unmapped instantiation is the plain fixed-tempo path, with no tempo-map test in it.
    template <bool Mapped = false>
    void mixAudioClip(
        const AudioClip& clip, float* dst, int32_t frames, double blockStart, double spb, float extraGain,
        const Transport& clock, bool forceSyncFill = false);
    // recording target (message thread)
    int32_t recordTrackId_ = 0;
    std::atomic<int32_t> recordTrackRt_{-1}; // recordTrackId_ for the audio thread
    // MIDI take lanes (specs/086), message thread -> audio thread: lane k records track
    // midiLaneTrack_[k] (-1: lane closed) through the filter midiLaneSrc_/Ch_. The count is
    // stored last (release), after the lanes it covers.
    static constexpr int32_t kMaxMidiTakeLanes = 16;
    std::array<std::atomic<int32_t>, kMaxMidiTakeLanes> midiLaneTrack_{};
    std::array<AtomicMidiInputFilter, kMaxMidiTakeLanes> midiLaneFilter_{}; // specs/115
    std::atomic<int32_t> midiLaneCount_{0};
    // Message-thread side of a lane: its clip and its share of the take's fold state (the
    // fold works on takeNotes_ / ctlFold_ / takeCtls_; each lane's are swapped in for it).
    struct MidiTakeLane {
        int32_t trackId = -1;
        int32_t clipIndex = -1;
        // A Session take's lane records into a slot on that slot's own loop clock (specs/086).
        int32_t scene = -1;
        bool growing = false; // a fresh take with no fixed length: cut to whole quanta at its stop
        double lenBeats = 0.0; // its slot's resolved take length, beats; 0 = until stopped (#503)
        bool ownLen = false;   // that length is the slot's own: stopped by hand before it, it is cut
        bool fresh = false;    // its slot was empty when it started: landing fires its rule (#481)
        bool started = false;  // its slot has been seen recording (poll) — a stop no longer drops it
        std::shared_ptr<SessionPlayer> player;
        std::vector<TakeNote> takeNotes;
        std::array<CtlFold, kCtlCount> ctlFold{};
        std::vector<TakeCtl> takeCtls;
    };
    std::vector<MidiTakeLane> midiLanes_;
    void noteMidiLaneLanded(const MidiTakeLane& l); // a fresh lane that started has landed (#481)
    // The Session lanes' slots for the audio thread: an immutable table swapped whole, kept alive
    // (with the players it names) until no render can still read it.
    struct SessionLaneSlots {
        std::array<SessionPlayer*, 16> player{};
        std::array<int32_t, 16> scene{};
        std::array<double, 16> len{};
        std::vector<std::shared_ptr<SessionPlayer>> keep;
    };
    SnapshotHistory<SessionLaneSlots> laneSlotsHist_;
    void publishSessionLaneSlots();
    // Another MIDI slot joins the running Session MIDI take as a lane of its own (specs/086).
    bool addSessionMidiLane(int32_t trackId, int32_t scene);
    void finishSessionMidiLane(int32_t lane); // that slot stops; the take goes on with the rest
    void cutGrowingLane(MidiTakeLane& l);     // a fresh open-ended take: its loop to whole quanta
    bool foldSessionLane(MidiTakeLane& l, int32_t lane, const std::vector<RecordedNote>& batch,
        const std::vector<RecordedCtl>& ctls, bool stop);
    // This block's per-lane capture clock (audio thread, drainLiveMidi).
    double rtLaneNow_[16] = {}, rtLaneSlotLen_[16] = {};
    bool rtLaneSlot_[16] = {}, rtLaneLive_[16] = {};
    bool rtLaneWasLive_[16] = {}, rtLaneJustLive_[16] = {}; // a joined slot starting to record this block
    void publishMidiLanes(const std::vector<int32_t>& trackIds); // opens one lane per track
    void closeMidiLane(int32_t lane);
    int32_t midiLaneOf(int32_t trackId) const; // message thread
    int32_t openMidiLaneCount() const;
    void foldRecordedTake(); // poll(): the take's recorded notes + controllers into their clips
    bool foldMidiLane(MidiTakeLane& l, int32_t lane, const std::vector<RecordedNote>& batch,
        const std::vector<RecordedCtl>& ctls, bool stop, int32_t replaceUpTo, bool replacePending);
    static int32_t exprKey(int32_t lane, int32_t pitch) { return lane * 128 + pitch; } // pendingExpr_ key
    int32_t recordClipIndex_ = -1;
    int32_t recordStartStatus_ = 0; // 0 ok, 1 no armed track, 2 audio input failed
    // When recording auto-starts the transport, stopping the take returns the
    // playhead here so re-recording doesn't drift take-to-take (M-fix).
    bool recordStartedTransport_ = false;
    double recordReturnBeat_ = 0.0;

    // Discard and retry (specs/078). One record press — or one retry — until the take stops:
    // the tracks as they were before it wrote them and the undo/redo state, so a discard puts
    // them back with no history of its own. Message thread.
    struct TakeAttempt {
        bool active = false;
        bool session = false;   // a Session slot take (else Arrangement)
        bool countedIn = false; // the Arrangement take counted in from stop
        std::vector<std::pair<int32_t, std::shared_ptr<Track>>> baseTracks; // first write wins
        size_t undoBase = 0;              // undoStack_ size when the take began
        std::vector<UndoEntry> redoSaved; // redoStack_ when the take began
        int32_t sessionTrackId = 0, sessionScene = -1;
        // Every slot a Session take still records (specs/086): the first, then slots that joined.
        std::vector<std::pair<int32_t, int32_t>> sessionSlots;
    };
    TakeAttempt takeAttempt_;
    bool takePushing_ = false;   // the take itself is checkpointing (its clip, its first lane write)
    struct TakePushScope {       // marks the checkpoints pushed in this scope as the take's own
        Engine& e;
        bool was;
        explicit TakePushScope(Engine& en) : e(en), was(en.takePushing_) { e.takePushing_ = true; }
        ~TakePushScope() { e.takePushing_ = was; }
    };
    bool forceSlotLaunch_ = false; // a retried Session take relaunches its slot whatever its launch mode
    bool retryingTake_ = false;    // the restart of a retried take is starting the capture
    // Capture epoch (specs/078): a producer of capture frames (input thread, internal tap) puts
    // a marker frame (NaN, NaN) in the ring the first time it pushes after the epoch changed;
    // after a retry the drain drops everything before that marker — frames an in-flight block
    // or callback wrote for the take that was thrown away.
    std::atomic<uint32_t> captureEpoch_{0};
    uint32_t hwCaptureEpoch_ = 0; // input thread's last marked epoch
    uint32_t rtCaptureEpoch_ = 0; // audio thread's (internal resampling)
    bool awaitCaptureMarker_ = false;
    static bool isCaptureMarker(const InputFrame& f) { return std::isnan(f.l) && std::isnan(f.r); }
    // Producer side: mark the first push of a new capture epoch. RT-safe (one atomic load).
    // Load the epoch before the capture gate: a retry shuts the gate before it moves the epoch,
    // so a producer that sees the new epoch also sees the gate shut until the restart opens it.
    void markCaptureEpoch(uint32_t& last, uint32_t ep, bool hardware) {
        if (ep == last) return;
        last = ep;
        if (hardware) {
            recordRing_.pushMarker();
            return;
        }
        const float nan = std::numeric_limits<float>::quiet_NaN();
        internalQueue_.push(InputFrame{nan, nan});
    }
    // Session MIDI retry: the audio thread adopts the new take epoch only once the slot has
    // actually relaunched, so nothing played while it waits (shown pending) enters the take.
    uint32_t rtPendingEpoch_ = 0;
    int32_t rtWaitScene_ = -1;
    // Session audio retry: the capture frame where the boundary was crossed (-1 = not yet).
    int64_t retryKeepFrom_ = -1;
    void openTakeAttempt(bool session);
    void noteTakeTrack(int32_t trackId); // a track the take is about to write (no-op when idle)
    void closeTakeAttempt();
    void keepTakeTrack(int32_t trackId); // that track's part of the take is kept; the rest may still be retried
    void syncTakeEpoch();                // a take starts normally: the audio thread takes the current epoch
    void discardTake();                  // drop what the take wrote; no undo step
    void abortAudioRecording();          // stop capturing without materialising
    // Explicit start for a retried take: the transport UI mirror lags the commands just
    // queued, so the restart says where it starts and whether the clock is rolling.
    bool startArrangementTake(bool wasPlaying, double playhead, bool retryCountIn);
    double takeStartOverride_ = std::numeric_limits<double>::quiet_NaN(); // startAudioRecording
    int takePlayingOverride_ = -1;                                         // -1 = read the transport
    double takeBeatOverride_ = std::numeric_limits<double>::quiet_NaN();  // tests: the take's playhead
    double takeTransportBeats() const {
        return std::isnan(takeBeatOverride_) ? transport_.uiPositionBeats() : takeBeatOverride_;
    }
    // The transport plays on past the loop (#981). The take test hooks roll no transport.
    bool takeLoopBypassed() const { return std::isnan(takeBeatOverride_) && transport_.uiPastLoopEnd(); }
    double takePlayhead() const;
    bool takeTransportPlaying() const;
    // Take epoch: the message thread's current attempt, and the audio thread's copy (set by
    // the TakeRestart command). Recorded events carry the audio thread's; poll() drops stale ones.
    uint32_t takeEpoch_ = 0;
    uint32_t rtTakeEpoch_ = 0;
    bool rtTakeRestart_ = false; // audio thread: a TakeRestart arrived, the next drain restarts the take
    void pushRecorded(RecordedNote n) {
        n.epoch = rtTakeEpoch_;
        recorded_.push(n);
    }
    void pushRecordedCtl(RecordedCtl x) {
        x.epoch = rtTakeEpoch_;
        recordedCtl_.push(x);
    }
    void pushRecordedExpr(RecordedExpr x) {
        x.epoch = rtTakeEpoch_;
        recordedExpr_.push(x);
    }
    // A Session audio retry starts on the launch quantum: capture before this beat is trimmed.
    double retryStartBeat_ = std::numeric_limits<double>::quiet_NaN();

    // automation write/record state (M9-C, message thread only)
    std::atomic<bool> autoRecord_{false}; // transport record engaged -> gestures write
    struct ActiveWrite {
        int32_t trackId;
        int32_t target;
        int32_t deviceIndex;
        int32_t paramIndex;
        std::string paramId;
        int32_t laneIndex;
        double lastBeat;
        bool latch;
        bool sampled = false; // poll() has written a point for it (a click ends before it does)
        float before = 0.0f;  // the target's value when the write began (a click's step starts there)
    };
    // A lane the user took over by hand while NOT recording: it stops reading until
    // reenableAutomation() (Live's "Re-Enable Automation").
    struct OverrideTarget {
        int32_t trackId;
        int32_t laneIndex;
    };
    std::vector<ActiveWrite> activeWrites_;
    void recordAutomationClick(const ActiveWrite& aw, double beat); // a discrete edit's step (specs/100)
    // Value gestures opened by unlatched parameter touches (specs/016), closed by the
    // matching endAutomationWrite. One per touch identity.
    struct TouchGesture {
        int32_t trackId;
        int32_t target;
        int32_t deviceIndex;
        int32_t paramIndex;
        std::string paramId;
        int32_t handle;
    };
    std::vector<TouchGesture> touchGestures_;
    void beginParamTouch(
        int32_t trackId, int32_t target, int32_t deviceIndex, int32_t paramIndex, const std::string& id);
    void endParamTouch(int32_t trackId, int32_t target, int32_t deviceIndex, int32_t paramIndex, const std::string& id);
    std::vector<OverrideTarget> overrides_;
    bool wasPlaying_ = false;       // poll() edge detection: stop ends latched writes
    bool renderWasPlaying_ = false; // audio-thread play→stop edge (flush stuck notes)
    // Pan-law crossfade (specs/006), audio thread only: when the live graph's law changes, the
    // track/return pan stages blend from panLawFrom_'s gains to panLawTo_'s over 10 ms.
    PanLaw panLawFrom_ = PanLaw::Balance, panLawTo_ = PanLaw::Balance;
    float panLawPos_ = 1.0f; // 0 = from … 1 = to (1 = no fade running)
    // Set by the message thread when the law comes from a load / reset / the new-project
    // baseline rather than a user switch: the audio thread then takes it at once, no fade.
    std::atomic<bool> panLawSnap_{false};
    int32_t cachedStereoFrames_ = 0;
    double cachedStereoSr_ = 0.0;
    float cachedStereoStepA_ = 0.0f;
    float cachedStereoBlockStep(int32_t frames, double sr) noexcept {
        const double rate = sr > 0.0 ? sr : 44100.0;
        if (frames != cachedStereoFrames_ || rate != cachedStereoSr_) {
            cachedStereoFrames_ = frames;
            cachedStereoSr_ = rate;
            cachedStereoStepA_ = static_cast<float>(1.0 - std::exp(-frames / (0.3 * rate)));
        }
        return cachedStereoStepA_;
    }
    bool seekedThisBlock_ = false;    // a Seek command was drained this block (audio thread)
    bool seekedWhileRolling_ = false; // ...and it arrived while the transport was rolling
    bool chaseNotes_ = false;         // this segment starts at a discontinuity: re-trigger held clip notes
    double articulationChaseStart_ = -1.0; // last chase on the arrangement sample clock
    // This segment starts right after a loop wrap: clip notes still sounding at the loop end
    // (seamEndSamples_, the pre-wrap playhead) get their note-off here — a release, not a cut (#29).
    bool seamOffs_ = false;
    double seamEndSamples_ = 0.0;
    void onLoopWrap(Graph* g, double loopStartBeat, double loopEndBeat); // processBlock, at the wrap
    // Pitches to release on one track in the next segment (ReleaseNote command, audio thread):
    // notes a loop record replace removed while they may be sounding. A key the player holds
    // live is skipped.
    // One entry per track (several MIDI take lanes may replace at once, specs/086); -1 = free.
    int32_t releaseTrack_[16] = {-1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1};
    uint32_t releasePitches_[16][4] = {};
    // Tracks whose voices go silent at the next block (TrackNotesOff command, audio thread).
    int32_t notesOffTracks_[8] = {};
    int32_t notesOffCount_ = 0;

    // session-slot recording target (M5-4). recordSessionScene_ >= 0 selects slot
    // mode; recordSlotPlayer_/recordSlotLen_ are read on the audio thread to time
    // captured notes against the slot's own loop clock (SessionPlayer is stable
    // across snapshots). recordSlotHist_ owns it, so a track deleted mid-take (freed with its
    // graph) can't take it along: the next take retires it, and it is freed only once two
    // renders have finished after that, so a block that read the old pointer is done with it.
    int32_t recordSessionTrackId_ = 0;
    int32_t recordSessionScene_ = -1;
    bool recordSessionAudio_ = false; // audio take into slot (M5-4)
    std::atomic<SessionPlayer*> recordSlotPlayer_{nullptr};
    SnapshotHistory<SessionPlayer> recordSlotHist_; // lifetime only; read through recordSlotPlayer_
    std::atomic<double> recordSlotLen_{4.0};

    // audio-thread-owned state
    bool toneEnabled_ = false;
    float frequency_ = 440.0f;
    double tonePhase_ = 0.0;
    float toneLevel_ = 0.0f; // 0..1 fade so start/stop don't click
    int64_t lastBeatEmitted_ = -1;
    bool countInActive_ = false; // clicking the count-in; the transport starts when it runs out
    double countInPos_ = 0.0;    // beats clicked so far
    double countInTotal_ = 0.0;  // beats to click
    int64_t lastCountInBeat_ = -1;
    int clickRemaining_ = 0;
    double clickPhase_ = 0.0;
    double clickFreq_ = 1000.0;

    // recording capture (audio thread): pending note-ons awaiting note-off.
    bool prevRecording_ = false;
    // One per MIDI take lane (specs/086): every armed instrument track records its own notes.
    // pending*: live-input note-ons awaiting their note-off. routedNotes: polyphonic pairing of
    // routed-in MIDI ("MIDI In"), apart from the live input so the two don't clobber each other.
    struct RtMidiLane {
        int32_t trackId = -1; // the track this state belongs to (a change clears it)
        bool pendingActive[128] = {};
        double pendingStart[128] = {};
        float pendingVel[128] = {};
        // The inputs holding each pending note, as monitoring keeps them (Track::LiveHeld): two
        // inputs on one key record one note, from the first press to the last input letting go.
        static constexpr int kOwners = 4;
        int8_t ownerSrc[128][kOwners] = {}, ownerCh[128][kOwners] = {};
        uint8_t ownerN[128] = {};
        MidiInputFilter ownersFilter{}; // the lane filter the owners were last checked against
        MidiNoteBook routedNotes;
        bool routedInput = false, routedLive = false;
        double routedEnd = 0;
        int ownerOf(int p, int source, int channel) const {
            for (int o = 0; o < ownerN[p]; ++o)
                if (ownerSrc[p][o] == source && ownerCh[p][o] == channel) return o;
            return -1;
        }
        void addOwner(int p, int source, int channel) {
            if (ownerOf(p, source, channel) >= 0) return;
            if (ownerN[p] == kOwners) dropOwner(p, 0); // the oldest makes room
            ownerSrc[p][ownerN[p]] = static_cast<int8_t>(source);
            ownerCh[p][ownerN[p]] = static_cast<int8_t>(channel);
            ++ownerN[p];
        }
        void dropOwner(int p, int o) {
            for (int m = o + 1; m < ownerN[p]; ++m) {
                ownerSrc[p][m - 1] = ownerSrc[p][m];
                ownerCh[p][m - 1] = ownerCh[p][m];
            }
            --ownerN[p];
        }
        void clear() {
            for (int i = 0; i < 128; ++i) {
                pendingActive[i] = false;
                ownerN[i] = 0;
            }
            routedNotes.clear(); routedLive = false;
        }
    };
    std::array<RtMidiLane, 16> rtMidiLanes_{};
    int32_t rtMidiLaneCount_ = 0; // this block's lanes (drainLiveMidi)
    MidiInputFilter rtLaneFilter_[16] = {};
    bool laneTakes(int32_t lane, const MidiEvent& e) const; // audio thread, this block's lanes
    static constexpr int kTargetedOwner = -2;               // a lane note's owner: a track-addressed event
    // Ends lane `lane`'s pending note `pitch` now, on the lane's clock (audio thread).
    void closeRecordedNote(int32_t lane, int pitch);
    int32_t midiLaneOfRt(int32_t trackId) const;           // audio thread: lane recording this track, or -1
    void captureLiveExpr(); // recorded MPE (drainLiveMidi), on each lane's clock
    // Live keys down, tracked whether or not a take records, so keys already held when
    // Record is pressed join the take from where they started (#56). pressBeat is NaN for a
    // key pressed while stopped (no timeline position).
    bool liveDown_[128] = {};
    double livePressBeat_[128] = {};
    float livePressVel_[128] = {};
    int32_t livePressTrack_[128] = {};
    int8_t livePressSource_[128] = {}, livePressChannel_[128] = {}; // its input (specs/086)
    bool routedSeedFromNow_ = false; // a retried take seeds held routed notes at its new start
    // Capture clock: during a count-in the transport holds still, so notes are timed back
    // from the take start (negative offsets — before 1.1 when the take starts there).
    double countInClockOffset() const {
        const double denom = static_cast<double>(std::max(1, transport_.timeSigDenom()));
        return countInActive_ ? -(countInTotal_ - countInPos_) * 4.0 / denom : 0.0;
    }
    // Held-note snapshot for the live-recording preview: written once per block by the
    // audio thread behind a sequence counter (odd while writing), read by the UI.
    static constexpr int kMaxHeldSnap = 256; // 128 pitches × live + routed
    struct HeldSnapSlot {
        std::atomic<int32_t> pitch{0};
        std::atomic<int32_t> source{0};
        std::atomic<double> startBeat{0.0};
        std::atomic<float> velocity{0.0f};
    };
    std::atomic<uint32_t> heldSeq_{0};
    std::atomic<int32_t> heldCount_{0};
    std::atomic<double> heldNow_{0.0};
    HeldSnapSlot heldSnap_[kMaxHeldSnap];
    double captureNow_ = 0.0; // capture clock at this block's start (drainLiveMidi)
    void publishHeldSnapshot(double nowBeat);

    // Clip-note expression replayed per block: capacity of each RenderScratch::blockExpr row.
    static constexpr int kMaxBlockExpr = 1024;
    // A clip's controller curves on the playback wire for one block (specs/020): the value at the
    // clip's start or at a jump into it (chase), every point inside the block, and a value every
    // 64 samples while a curve moves. Times are in samples on the block's clock.
    static void clipCtlEvents(const MidiClip& clip, double clipStartS, double clipEndS, double blockStart,
        int32_t frames, double spb, bool chase, ExprEv* out, int& n, int cap,
        const TempoMap* map = nullptr, double sr = 0, double sampleStart = 0);
    // At a clip's end, the pedals it holds down and a bent wheel go back to rest — no note stays
    // held by a clip that is over.
    static void clipCtlEndResets(const MidiClip& clip, double clipStartS, double clipEndS, double blockStart,
        int32_t frames, ExprEv* out, int& n, int cap);
    // Appends a clip note's recorded expression for the block: the note sounds over
    // [onS, offS) in samples relative to the block start; one value per dim at the note's
    // start (or the block's) and then every kExprStep samples while its curve moves.
    static void noteExprEvents(
        const Note& note, double onS, double offS, int32_t frames, double spb, ExprEv* out, int& n, int cap,
        const TempoMap* map = nullptr, double sr = 0, double sampleStart = 0, double startBeat = 0, double shift = 0);

    // Capture layout (specs/086): the device channels some track uses — armed or monitoring
    // on the hardware input, or the take in progress — published to the input and audio
    // threads by seqlock. Blocks in both rings carry the generation they were written with;
    // the message thread keeps recent layouts so the drain can read older blocks.
    CaptureLayout captureLayout_;
    CaptureLayoutSnapshot layoutMsg_;   // message thread: the published one
    CaptureLayoutSnapshot layoutInput_; // input thread's copy
    CaptureLayoutSnapshot layoutAudio_; // audio thread's copy: the columns of monitorHwBuf_
    static constexpr size_t kLayoutHistory = 16;
    std::array<CaptureLayoutSnapshot, kLayoutHistory> layoutHistory_{}; // message thread
    const CaptureLayoutSnapshot* layoutFor(uint32_t generation) const;
    void updateCaptureLayout(); // recompute + publish when the channel set changed
    int32_t inputTestChannels_ = 0; // tests: a pretend device's channel count (0 = none)
    std::vector<std::string> inputChannelNames_; // the device's channels when last open / probed
    OutputRouting outputRouting_;                // specs/089: Main / Cue pairs (control thread)
    // Cue bus (specs/089). cueSeg_ points into the block's Cue buffer at the current segment
    // (null when the caller renders no Cue: offline, export, plain device-block tests).
    float* cueSeg_ = nullptr;
    std::atomic<float> cueGain_{1.0f};
    std::atomic<int32_t> clickDest_{0};
    std::atomic<float> clickGain_{1.0f};
    std::atomic<float> cuePeakL_{0.0f}, cuePeakR_{0.0f}, cueRmsL_{0.0f}, cueRmsR_{0.0f};
    bool outputRoutingSet_ = false;              // until set, ASIO keeps its saved output pair
    int32_t outputTestChannels_ = 0;             // tests: a pretend output device
    bool inputProbed_ = false;                   // probed since the input device last changed
    void rememberInputChannels();
    void forgetInputChannels();
    int32_t testLayoutChannels_ = 0; // tests: channels 0..n-1 always carried
    // Live input monitoring: the input thread also feeds this ring while any audio track
    // monitors the hardware input; the audio thread pops one segment's worth per mixGraph
    // into monitorHwBuf_, holding a small cushion so the two device clocks don't click.
    // Declared before input_ so it outlives the capture thread on destruction.
    CaptureMonitorRing monitorRing_;
    std::vector<float> monitorHwBuf_;          // audio thread, this segment's hw input (layoutAudio_ columns)
    bool monitorPrimed_ = false;               // audio thread: cushion reached
    uint32_t monitorBlockGen_ = 0;             // audio thread: layout of the monitor block being read
    std::atomic<int32_t> inputBlockFrames_{0}; // largest capture callback seen (cushion size)
    std::atomic<bool> monitorSharedClock_{false}; // capture shares the output callback (ASIO): no cushion
    std::atomic<bool> hwMonitorTap_{false};    // input thread -> monitorRing_
    std::atomic<bool> hwRecordTap_{false};     // input thread -> recordRing_ (hw take rolling)
    bool hwMonitorWanted_ = false;             // message thread: some track monitors hw input
    bool inputTestMode_ = false;               // tests: never open a real capture device
    bool ensureAudioInput();                   // open the capture device once (shared)
    bool openAudioInput();                     // ensureAudioInput without the monitor-tap catch-up
    void releaseAudioInputIfIdle();            // close it when nothing records/monitors
    void updateMonitorInput();                 // (re)evaluate hw monitoring after edits
    void pullMonitorInput(int32_t frames);     // audio thread: ring -> monitorHwBuf_
    // Live monitoring of a capture device at another rate than the engine's (#563): a device
    // that can't run at the engine's rate (Bluetooth, a fixed-rate USB mic) would otherwise
    // play at the wrong speed, and the cushion logic would drop or re-prime several times a
    // second. Its frames go through a windowed-sinc resampler (cut at the lower of the two
    // Nyquists, so a faster input is low-passed before it is decimated and can't alias) whose
    // step is the rate ratio, nudged by the ring's average fill so the two device clocks can't
    // drift apart. Audio thread only; sized in the constructor.
    std::atomic<double> monitorInRate_{0.0};   // the capture device's rate (0: the engine's)
    static constexpr int32_t kSincZeros = 20;  // kernel half-length in zero crossings
    static constexpr int32_t kSincTable = 256; // kernel table points per zero crossing
    static constexpr int32_t kMonitorSrcHalfMax = 160; // taps each side at most (a ratio up to 8)
    static constexpr int32_t kMonitorSrcFrames = 4096 + 2 * kMonitorSrcHalfMax + 8; // input window, frames
    // Kaiser-windowed sinc over [0, kSincZeros]: built once per process, when an input first
    // opens (control thread), so an engine that never monitors one doesn't pay for it. Null
    // until then; the audio thread converts only once it is set.
    std::atomic<const float*> monitorSinc_{nullptr};
    static const float* monitorSincTable();
    std::vector<float> monitorSrc_;            // input frames in layoutAudio_ columns; history first (sized with the kernel)
    void prepareMonitorResampler();            // control thread: window + kernel, once, before the audio thread may convert
    int32_t monitorSrcFrames_ = 0;             // frames held in monitorSrc_
    double monitorSrcPos_ = 0.0;               // read position in monitorSrc_ (>= the half-length)
    double monitorSrcRatio_ = 0.0;             // the ratio the kernel below was sized for
    int32_t monitorSrcHalf_ = 0;               // taps each side of the read position
    double monitorSrcCut_ = 1.0;               // cutoff, as a fraction of the input's Nyquist
    double monitorFillAvg_ = 0.0;              // smoothed input frames queued, for the drift control
    uint32_t monitorSrcGen_ = 0;               // layout the held frames follow
    bool monitorConverting_ = false;           // the last segment went through the resampler
    size_t readMonitorRing(float* dst, size_t want, bool& adopted, bool& layoutBreak); // audio thread
    void resampleMonitorInput(int32_t frames, double ratio); // audio thread: ring -> monitorHwBuf_
    void resetMonitorResampler(double ratio);  // audio thread
    void skipMonitorFrames(size_t frames);     // audio thread: drop a backlog across blocks
    void onInputBlock(const float* s, int32_t n, int32_t channels); // input thread

    // audio input recording (M4-3): input thread -> ring -> message-thread buffer.
    std::unique_ptr<AudioInput> input_;
    CaptureRecordRing recordRing_; // input thread -> message thread: hardware takes
    InputQueue internalQueue_;     // audio thread -> message thread: internal-resampling takes
    std::vector<float> captureBlock_;    // one ring block's columns (message thread)
    size_t captureWritePos_ = 0;         // frame cursor shared by every lane
    // Loop-punch capture: while the transport loops, capture is a fixed loop-region buffer
    // whose cursor advances by the captured-frame count (a steady clock, immune to transport
    // jitter) and wraps at the loop length, so each pass overwrites the previous in place.
    // Activated when loop is on at record start OR the moment loop is enabled mid-take.
    bool captureLoop_ = false;

    bool captureWrapped_ = false;
    size_t captureLoopFrames_ = 0; // loop length in capture-SR frames
    size_t captureOrigin_ = 0;     // cursor position where this take started (for partial clips)
    double captureLoopStartBeat_ = 0.0;
    std::shared_ptr<const TempoMap> captureTempoMap_; // authoring-side immutable clock of this take
    // Take lanes (specs/067): each finished loop pass, copied out of the loop buffer when the
    // cursor wraps (message thread), in a zeroed loop-length buffer holding [from, to).
    struct LoopPass {
        std::vector<float> buf; // `channels` interleaved
        int32_t channels = 2;
        size_t from = 0, to = 0;
    };
    size_t capturePassFrom_ = 0; // where the open pass started recording
    // A take records one lane per track (specs/086): its pick, its buffer (stored mono for a
    // mono pick) and its loop passes; the cursor, loop geometry, start, clock and latency are
    // the take's. Lane 0 is audioRecordTrackId_ (the Session / retry paths' track).
    struct CaptureLane {
        int32_t trackId = 0;
        int32_t first = 0, width = 2; // hardware pick (an internal source: the stereo pair)
        int32_t channels = 2;         // stored channels
        int32_t scene = -1;           // Session slot the lane records into (-1: Arrangement)
        size_t offset = 0;            // take frame where the lane joined (a Session slot launched later)
        double lenBeats = 0.0;        // a Session lane's resolved take length, beats; 0 = open (#503)
        bool ownLen = false;          // the slot's own length: stopped by hand before it, it is cut
        bool fresh = false;           // its slot was empty when it started: landing fires its rule (#481)
        // Where a Session lane that joined the running take started recording; NaN = it counts
        // from the take's own start (a retry's boundary included).
        double startBeat = std::numeric_limits<double>::quiet_NaN();
        std::vector<float> buf;       // message thread, `channels` interleaved
        std::vector<float> scratch;   // this drain's frames
        std::vector<LoopPass> passes;
    };
    std::vector<CaptureLane> captureLanes_;
    const CaptureLane* captureLaneOf(int32_t trackId) const;
    void beginTestLane(int32_t trackId, int32_t first, int32_t width);
    struct TakeGeometry;
    void materialiseCaptureLane(CaptureLane& lane, const TakeGeometry& g);
    // Land what the running Arrangement take captured so far, as a stop would, and keep every
    // lane recording into a fresh capture (#981: the take moved into or out of the loop).
    void landCaptureSoFar();
    bool captureLinearUnderLoop_ = false; // a straight capture with the loop on, past its end
    void finishCaptureLane(int32_t trackId); // one lane leaves a running take (its track disarmed)
    // Session (specs/086): another slot joins the running Session audio take as a lane of its own.
    bool addSessionAudioLane(int32_t trackId, int32_t scene);
    // Armed tracks the last take start could not record, with why (nota_engine_record_skipped).
    static constexpr int32_t kSkipInputUnavailable = 1, kSkipTooMany = 2, kSkipSwitchedOff = 3, kSkipMixedSources = 4;
    std::vector<std::pair<int32_t, int32_t>> recordSkipped_;
    std::array<bool, kMaxInputChannels> inputDisabled_{}; // message thread
    void finishLoopPass(size_t to);
    // Two or more passes: keep each as a take on `nt` and comp the newest-first coverage.
    void materialiseLoopTakes(Track& nt, std::vector<LoopPass>& passes, size_t loopFrames, double loopStartBeat,
                              double sampleRate);
    void beginCaptureLayout();             // decide linear vs loop capture at take start
    void activateLoopPunch(double atBeat); // switch capture to loop punch (start or mid-take)
    // The loop will wrap a take at `beat`: it is on and `beat` is before its end. Past the end
    // the transport plays on (#981), so the take records straight through, where it is heard.
    bool loopWrapsFrom(double beat) const { return loopEnabled_ && loopEnd_ > loopStart_ && beat < loopEnd_ - 1e-6; }
    bool audioRecording_ = false;
    int32_t audioRecordTrackId_ = 0;
    double audioRecordStartBeat_ = 0.0;
    double audioRecordSampleRate_ = 0.0;
    int32_t audioRecordLatencyFrames_ = 0; // device round trip to take out of a hardware take
    // Internal-resampling source for the active take (0 = hardware/off, -1 = master,
    // >0 = source track id). Read on the audio thread in mixGraph to tap the ring.
    std::atomic<int32_t> internalRecordSource_{0};
    // Frames the audio thread had to drop because the capture ring was full (the
    // UI-thread drain stalled). Drained into the take as an equal run of silence so
    // a dropout stays a bounded local gap instead of shifting everything after it —
    // otherwise every lost frame permanently desyncs the rest of the take.
    std::atomic<int64_t> inputDroppedFrames_{0};
    void drainInputQueue(); // rings -> every capture lane's buffer

    // per-block live events (audio thread, drained from liveMidi_).
    static constexpr int kMaxLive = 256;
    MidiEvent liveEvents_[kMaxLive];
    int liveCount_ = 0;
    // An event held back to the next block: every live event plays at offset 0 and the
    // render sorts offs ahead of ons there, so one pitch's on and off must not share a block.
    MidiEvent liveCarry_{};
    bool liveCarried_ = false;
    // The block's live expression, coalesced: the latest value per (track, pitch, dim), so a
    // controller streaming bend/pressure never backs the note queue up. Applied after the
    // block's offset-0 note events (Instrument::noteExpression).
    static constexpr int kMaxLiveExpr = 256;
    MidiEvent liveExpr_[kMaxLiveExpr];
    int liveExprCount_ = 0;
    // Tracks disarmed with keys still down (#366), from the live queue's release requests
    // (expr kLiveReleaseExpr); one past capacity waits for the next block. Marked on their
    // tracks once the block's graph is in hand.
    static constexpr int32_t kLiveReleaseExpr = -2;
    static constexpr int kMaxLiveRelease = 64;
    int32_t liveRelease_[kMaxLiveRelease] = {};
    int liveReleaseCount_ = 0;
    // Track t's share of the block's live notes, appended to evs: the untargeted ones and/or
    // the ones addressed to it, then the release of what it was sounding if it was disarmed
    // and no longer takes live input. Returns the new count.
    int liveNotesFor(const Track& t, bool untargeted, bool targeted, bool stillTakes, MidiEv* evs, int n);
    // Whether a live event reaches track t (armed / audition, or addressed to it).
    bool takesLiveEvent(const Track& t, const MidiEvent& e) const;
    bool passesMidiInput(const Track& t, const MidiEvent& e) const;
    std::atomic<int32_t> auditionTrackId_{-1}; // live notes also play this track (pad audition)
    // Currently-held live-input pitches (computer keyboard + MIDI), independent of track
    // routing, so the piano roll can highlight the key you're pressing. 128 bits, set/cleared
    // on noteOn/noteOff (message/CoreMIDI thread), read lock-free by the UI.
    std::atomic<uint32_t> liveHeld_[4]{};
    // Every live controller's latest value and a count of its moves (any producer thread
    // writes, the audio thread seeds takes from it, the message thread starts automation
    // writes from it). Values start at rest.
    std::atomic<float> liveCtl_[kCtlCount]{};
    std::atomic<uint32_t> liveCtlTouch_[kCtlCount]{};
    // The same per input, for seeding a take (specs/086): each lane starts from the controllers
    // of the inputs its track listens to only. Input 0 is no device (the computer keyboard, an
    // untargeted remote), 1 + s is MIDI source s; a value keeps the channel it came on and a
    // stamp, so the newest input a lane takes wins. A track-addressed controller (Nota Remote)
    // seeds its own track's lane only.
    struct LiveCtlIn {
        std::atomic<float> value{kCtlRest};
        std::atomic<int32_t> channel{0}; // 0-based, as MidiEvent::channel
        std::atomic<uint32_t> stamp{0};  // 0 = never moved
    };
    static constexpr int kCtlInputs = MidiInput::kMaxSources + 1;
    LiveCtlIn liveCtlIn_[kCtlInputs][kCtlCount];
    LiveCtlIn liveCtlTrack_[kCtlCount];            // its channel field holds the track id
    std::atomic<uint32_t> liveCtlStamp_{0};
    void noteLiveController(int32_t ctl, float value, int32_t source, int32_t channel, int32_t trackId = -1) {
        liveCtl_[ctl].store(value, std::memory_order_relaxed);
        liveCtlTouch_[ctl].fetch_add(1, std::memory_order_relaxed);
        LiveCtlIn& in = trackId >= 0                                   ? liveCtlTrack_[ctl]
                        : (source >= 0 && source < MidiInput::kMaxSources) ? liveCtlIn_[1 + source][ctl]
                                                                       : liveCtlIn_[0][ctl];
        in.value.store(value, std::memory_order_relaxed);
        in.channel.store(trackId >= 0 ? trackId : std::clamp(channel, 0, 15), std::memory_order_relaxed);
        in.stamp.store(liveCtlStamp_.fetch_add(1, std::memory_order_relaxed) + 1, std::memory_order_relaxed);
    }
    // A take's starting value of controller `ctl` on lane `lane` (audio thread): the newest of
    // the inputs the lane's track listens to, or rest.
    float laneStartCtl(int32_t lane, int32_t ctl) const;

    // instrument render scratch (pre-allocated, big enough for any device block).
    static constexpr int32_t kMaxBlock = 16384;
    std::vector<float> scratch_;
    // Post-fader mix temp for the vectorized accumulate (pre-allocated).
    std::vector<float> mixTmp_;
    // Parallel Pass 1 : per-leaf work items, sized on the message
    // thread (no audio-thread allocation).
    enum class LeafPath : uint8_t { Skip, Frozen, Monitor, SessionInst, SessionAudio, Instrument, AudioClips, Tail };
    // A stopped audio track's effects ring out (#449, LeafPath::Tail) while its output is over
    // kTailFloor (-100 dBFS) or a device still holds sound. Built-in devices say when they have
    // settled (Device::isIdle, which counts a delay's time in flight); a hosted plug-in can't,
    // so for it the output has to stay quiet kTailQuietSeconds; and a device that never reports
    // idle (an LFO's clock) lets the track go after kTailMaxQuietSeconds of quiet.
    static constexpr double kTailQuietSeconds = 3.0;
    static constexpr double kTailMaxQuietSeconds = 30.0;
    static constexpr float kTailFloor = 1.0e-5f;
    struct NOTA_CACHE_ALIGNED LeafWork {
        Track* t = nullptr;
        bool audible = false, capturing = false, feeding = false, toMix = false;
        bool monitoring = false, frozenActive = false, sessionActive = false;
        bool cue = false, cueOnly = false; // Cue tap (specs/089); cueOnly: silent in Main
        bool postTapMuted = false; // sidechain tap muted with its source leaf (vocoder key)
        bool eligible = false;     // worker-capable DSP, no shared writers
        LeafPath path = LeafPath::Skip;
        int wid = -1;           // pool worker that rendered this track (diagnostic)
        int64_t workNs = 0;     // time its parallel DSP took (sizes the next block's helpers)
        float* dest = nullptr;  // group bus or master out (stable during block)
        int8_t destSlot = -1;   // parent group slot >= 0 when writing into groupBus_
        float* route = nullptr; // post-fader route tap or nullptr
        float sends[kMaxReturns] = {};
        bool anySend = false;
        bool tapRec = false;
        // Same-block sidechain keys (#676): the route slots this leaf's devices, instrument and
        // rack children listen to, the render level that puts it after the leaves feeding them,
        // whether it was rendered ahead of the accumulate (its own leafBuf region), and whether
        // its pre-FX and post-fader taps are already written (at that fader: vol / pan).
        uint32_t keyNeeds = 0;
        int level = 0;
        bool preRendered = false, tapsDone = false, copyPost = true;
        bool drySilent = false, postSilent = false;
        bool hybridEligible = false, hybridServed = false, hybridDropTick = false;
        float vol = 1.0f, pan = 0.0f;
    };
    struct NOTA_CACHE_ALIGNED BusWork {
        Track* track = nullptr;
        int32_t trackIndex = -1;
        int32_t busIndex = -1;
        int32_t parentGroupSlot = -1;
        bool busActive = false;
        bool mute = false;
        bool feedMute = false;
        bool solo = false;
        bool cue = false;
        bool eligible = false;
        bool parallelRan = false;
        uint32_t keyNeeds = 0;
        int32_t level = 0;
    };
    // Per-block render scratch, by position in the live graph's track list: Pass 1 leaf
    // work + render storage and the MIDI/expression pre-pass buffers. The audio thread
    // fills and reads it during a block, so it is never resized in place (growing the
    // vectors under a block in flight freed the memory the audio thread and pool workers
    // were writing): the message thread builds a bigger one and publishes it through
    // scratchHist_ before the graph that needs it, and the old one is freed once no
    // render can still hold it (AR-6).
    struct RenderScratch {
        size_t tracks = 0; // capacity in tracks (every vector below is sized for it)
        int32_t frameCapacity = 0; // allocated frame capacity of leafBuf
        size_t workerPlanarCount = 0;
        std::vector<LeafWork> leafWork;
        // Pass 1 render storage (two halves per track: dry pre-device + post).
        // NOTE: pool worker slots can NOT back per-track renders — tracks outnumber
        // workers, so a shared slot would hold only the last writer's signal (measured
        // cross-talk). Each task owns leafBase(li) exclusively for the block.
        std::vector<float> leafBuf;
        // Exclusive Pass 1.5 / Pass 2 bus scratch for parallel Group and Return waves.
        std::vector<float> groupScratch;
        std::vector<float> returnScratch;
        // Per-thread planar L/R buffers indexed cleanly by pool worker id (caller = workerCount).
        std::vector<dsp::PlanarStereoBuffer> workerPlanar;
        std::array<BusWork, 16> groupWork{};
        // Per-block MIDI output of each instrument track (post its own MIDI FX). Filled
        // once per block by computeBlockMidi; the render pass feeds each instrument its
        // own buffer plus the buffers of any tracks routing MIDI to it, so a source's
        // MIDI FX (arp) drive the destination too.
        std::vector<std::vector<MidiEv>> blockMidi;
        std::vector<int> blockMidiN;
        std::vector<MidiKeyNotes> blockMidiStart;
        // Clip-note expression replayed per block (computeBlockMidi fills, the render pass
        // merges).
        std::vector<std::vector<ExprEv>> blockExpr;
        std::vector<int> blockExprN;
        // Pass 1: indices of the leaves rendered on the pool this block (dispatched alone,
        // so the job's ticket count is its real work).
        std::vector<int> parIdx;
        std::vector<uint8_t> mainSolo, mainOwnSolo, mainDone, mainCapture;
        std::vector<size_t> mainPending, mainReady, mainDispatch;
        // Pre-resolved route slot per track index, rebuilt only when the immutable routing Graph changes.
        const Graph* cachedRouteGraph = nullptr;
        uint64_t cachedRoutingRevision = 0;
        std::vector<int32_t> trackRouteSlot;
    };
    // Pass 1 with a device (audio thread state). Measured: spreading a block that fits the
    // buffer over parked render threads costs 2-3x the CPU (cores wake from idle at low
    // clocks) and misses MORE deadlines (waking takes a good part of a short buffer). So
    // the pool joins only under sustained overload: when leafWorkNs_ — the single-thread
    // cost of the parallel leaves, measured on blocks this thread renders alone, smoothed
    // by 1/16 so a few slow blocks don't count — passes the buffer period.
    // Leaving needs care: while the pool runs, a block this thread renders alone reads
    // 1.5-2x its real cost (its core runs cold, the DSP state sits in other cores' caches),
    // and dropping to one thread blindly to re-measure made a burst of late blocks at every
    // hold expiry. Instead parWorkNs_ tracks the pool's summed task time, which over-reads
    // the single-thread cost the same way. Every rtHoldNs_ the pool leaves only if even that
    // bound fits the buffer. For kRtProbeSeconds after leaving, one block over its period
    // proves the bound wrong: the pool rejoins at once and the hold doubles (up to
    // kRtMaxHoldSeconds), so a wrong guess costs one late block, rarely.
    int64_t leafWorkNs_ = 0;
    int64_t parWorkNs_ = 0;
    int64_t sizeWorkNs_ = 0; // the work the pool is sized for: single-thread cost, grown on sustained overruns
    double overrunShare_ = 0.0; // smoothed share of parallel phases that overran their time
    static constexpr double kOverrunShare = 0.05; // ~2 late callbacks within 32 blocks
    double phaseNs_ = 0.0;      // this callback's parallel phase (audio thread)
    double serialNs_ = 0.0;     // the callback's work outside it, smoothed (audio thread)
    void adjustPoolSizing(double totalNs, double periodNs); // audio thread, after a callback the pool ran in
    int64_t leafPeakNs_ = 0; // largest indivisible task: total work alone can under-size helpers
    bool deviceBlock_ = false; // render() (a device callback) vs renderOffline()
    bool rtParallel_ = false;
    double rtParallelLeftNs_ = 0;
    double rtProbeLeftNs_ = 0;
    // Once parallel rendering is needed, reserve half the callback for voice
    // attacks and scheduler jitter. Near-deadline sizing leaves four large
    // plug-in jobs in two serial waves despite useful cores being available.
    static constexpr double kRtSizeLoad = 0.50;
    static constexpr double kRtExitHysteresis = 0.72;
    static constexpr double kRtHoldSeconds = 2.0;
    static constexpr double kRtMaxHoldSeconds = 32.0;
    static constexpr double kRtProbeSeconds = 0.5;
    double rtHoldNs_ = kRtHoldSeconds * 1e9;
    int32_t rtOverBudgetStreak_ = 0;
    SnapshotHistory<RenderScratch> scratchHist_;
    RenderScratch* rs_ = nullptr; // audio thread: this block's scratch (set in processBlock)
    float* leafBase(size_t li, size_t stride) { return rs_->leafBuf.data() + li * stride * 2; }
    void ensureRenderScratch(size_t tracks, int32_t minFrames = 0); // message thread: publish scratch for tracks/frames (AR-6)
    void ensureBlockCapacity(int32_t frames);                       // message/offline thread: grow scratch & rack arenas before large blocks
    // Per-leaf DSP (Pass 1 steps 1/2/2b): render dry + device chain + PDC.
    // Split in two so the serial accumulate can tap the pre-device signal
    // (Phase D) while the fader reads the post-device one: parallel tasks
    // render dry into worker scratch half 0, copy to half 1, run devices
    // in place on half 1; the serial fallback renders dry into scratch_,
    // taps, then runs devices in place. Both orders yield identical values
    // (dry/devices are pure per-track functions of the same inputs).
    // Returns true when dst may contain non-zero dry audio; false guarantees all samples are zeros.
    bool renderLeafDry(Track& t, float* dst, const LeafWork& w, Graph* g, int32_t frames, double blockStart, double spb,
        bool playing, const TransportInfo& ti, bool arrangementActive, size_t trackIdx = SIZE_MAX);

    // Fork-join pool for parallel Pass 1 leaf renders (constructed on the
    // message thread; workers park when idle).
    // Replaced only while the device is stopped (setRenderThreads), so the audio
    // thread never sees it change.
    std::unique_ptr<AudioThreadPool> pool_ = std::make_unique<AudioThreadPool>();
    std::unique_ptr<HybridBufferController> hybrid_;
    std::atomic<int64_t> streamThresholdBytes_{kDefaultStreamThresholdBytes};
    std::atomic<int32_t> sampleLoadPolicy_{static_cast<int32_t>(SampleLoadPolicy::Auto)};
    double pendingSeekBeat_ = -1.0;
    void syncStreamingPlaybackState(bool playing, double beatHint = -1.0) const;
    // Freeze capture (M7): while armed, mixGraph stashes the target track's post-device
    // pre-fader signal into freezeCaptureBuf_. Filled sequentially from a seek(0) render;
    // only touched on the render thread, which is the message thread while capturing (the
    // backend is stopped), so no cross-thread sync beyond the arm flag is needed.
    std::atomic<int32_t> freezeCaptureTrackId_{-1};
    std::vector<float> freezeCaptureBuf_; // interleaved stereo target
    int64_t freezeCapFrames_ = 0;         // capacity in frames
    int64_t freezeCursor_ = 0;            // frames written so far
    int32_t freezeCaptureRoutingLatency_ = -1;
    double freezeCaptureLatencyRate_ = 0.0;
    double freezeCaptureSpb_ = 0.0;       // samples-per-beat at capture
    std::shared_ptr<const Track::FrozenTiming> freezeCaptureTiming_;
    // Sample rate every node was last prepared at (propagateSampleRate). The offline render
    // re-prepares only when it changes, so a chunked export doesn't reset DSP state per block.
    double preparedSR_ = 0.0;
    int32_t preparedBlockCap_ = 2048;
    // Warp-cache build deferral (project load): when set, configureClipWarp skips the heavy
    // stretch so Apply stays fast; warpBuildStep then fills caches incrementally with a bar.
    bool deferWarpBuild_ = false;
    // Cursor over the ONE warp clip currently being built incrementally (warpBuildStep):
    // its partial cache + stretcher + how far it's filled. Identified by (trackId, clipIndex)
    // and re-fetched+revalidated each step, so a user edit that republishes the track between
    // steps is handled (the build abandons that clip and rescans) rather than dangling.
    struct WarpBuildCursor {
        bool building = false;
        int32_t trackId = -1;
        int32_t clipIndex = -1;
        std::shared_ptr<WarpCache> cache;
        std::unique_ptr<ClipWarpStream> stream;
        WarpInputs renderInputs;
        std::shared_ptr<const TempoMap> tempoMap;
        double tempoStartBeat = -1.0;
        bool reverseSource = false;
        int64_t offset = 0;
    } wb_;
    // The ONE clip being stretched on a worker thread (warpBuildPoll). The worker only reads
    // its own copies (inputs) and the immutable sample; the authoring thread installs the
    // result if the clip still has those inputs, else drops it. Cancelled + joined on teardown.
    struct WarpJob {
        int32_t trackId = -1;
        int32_t clipIndex = -1;
        std::shared_ptr<SampleBuffer> sample;
        std::shared_ptr<WarpCache> cache;
        WarpInputs renderInputs;
        std::shared_ptr<const TempoMap> tempoMap;
        double tempoStartBeat = -1.0;
        bool reverseSource = false;
        std::atomic<int64_t> done{0};
        std::atomic<bool> cancel{false};
        std::atomic<bool> finished{false};
        std::thread thread;
    };
    std::unique_ptr<WarpJob> wj_;
    void cancelWarpJob();
    // Warped clip whose cache is missing or built from other inputs (needs a (re)build).
    // `arrangement` = an arrangement clip, which follows the tempo map; Session slots loop on
    // their own clock and always use the ordinary cache (warpCache).
    bool warpNeedsBuild(const AudioClip& c, bool arrangement = true) const;
    // The next clip needing a build (arrangement clips, then session slots), or null.
    const AudioClip* nextWarpBuildTarget(int32_t& trackId, int32_t& clipIndex) const;
    // Per-clip scratch for a warped clip carrying a volume envelope (render there,
    // then fold into the mix with the per-sample envelope gain). M9 follow-up.
    std::vector<float> clipEnvScratch_;

    // Return-bus accumulators (M6-1): interleaved stereo, one per return slot.
    // Regular tracks sum their post-fader signal in; return tracks read theirs.
    std::array<std::vector<float>, kMaxReturns> returnBus_;

    // Group submix accumulators: interleaved stereo, one per active Group track (mapped by
    // enumeration order each block). Leaves sum their post-fader signal into their parent's
    // slot; a group reads its slot, runs its device chain, then folds into its own parent's
    // slot (nested) or the master. Fixed pool → no RT allocation.
    static constexpr int32_t kMaxGroups = 16;
    std::array<std::vector<float>, kMaxGroups> groupBus_;
    mutable RenderBusState<kMaxGroups, kMaxReturns> busState_;

    // Signal routing (Phase B): a pool of route buses that source tracks tap their
    // post-fader signal into, for sidechain / inter-track routing. Double-buffered:
    // sources fill routeBusNext_ this block; swapped at block end into routeBus_.
    // A consumer hears this block's signal when its source is already written (the slot is
    // fresh, routeFresh_): Pass 1 renders a keyed leaf a level after the leaves keying it,
    // and groups and returns run after every leaf (#676 — a block of key latency was a whole
    // 8192-frame chunk in an export, the pump ~170 ms late). Otherwise (a leaf keyed by a
    // group or return, a key cycle) it reads routeBus_, the previous block.
    // Each source slot mirrors two tap points so consumers can pick (Phase D):
    // routeBus{Post,Pre}_ = post-FX post-fader and pre-FX pre-fader signal.
    // A slot may also mirror one part of the source's instrument (specs/050): a Drum Rack pad,
    // an Instrument Rack chain or a Rhythm voice, filled from inside the instrument's render
    // (Instrument::setPartTaps). For a part, Pre = the part before its own inserts and Post =
    // after its inserts and gain / pan, before the instrument sums it. Whole tracks and parts
    // share the pool.
    static constexpr int32_t kMaxRoutes = kSidechainRoutes;
    std::array<std::vector<float>, kMaxRoutes> routeBus_, routeBusNext_;       // post-FX (post-fader)
    std::array<std::vector<float>, kMaxRoutes> routeBusPre_, routeBusPreNext_; // pre-FX (pre-fader)
    // The graph captured for this render block owns a complete route table.
    SidechainSlots renderSidechainSlots_;
    std::vector<float> silentKey_; // kMaxBlock stereo zeros: the key of a part that is gone
    // Monitoring a track (#563): a detector can live with routeBus_'s "previous segment" view,
    // an ear can't — segments vary in length (a device that converts the rate, a loop seam), and
    // a longer segment would read stale frames past what the shorter one before it wrote. So
    // each slot's post tap is also appended to a ring, and a monitoring track reads it at a fixed
    // lag behind the write position: no frame lost or repeated, whatever the segment lengths.
    // The lag is the longest segment seen (one block on a fixed-size device, as before); it
    // comes back down after a second of shorter ones (an export's chunks, a smaller buffer).
    // A change of lag crossfades from the old read position over ~10 ms.
    // Audio thread only; sized in the constructor.
    static constexpr int32_t kTrackTapRingFrames = 2 * kMaxBlock; // power of two, > the largest lag
    std::array<std::vector<float>, kMaxRoutes> trackTapRing_;      // stereo interleaved
    int32_t trackTapRingTrack_[kMaxRoutes];                        // whose tap each ring holds (-1: none)
    int32_t trackTapRingHighWater_ = 0;                            // active prefix of trackTapRingTrack_
    int64_t trackTapRingPos_ = 0;                                  // frames appended (same for every slot)
    int32_t monitorLag_ = 0;                                       // read lag in frames
    int32_t monitorLagPeak_ = 0;                                   // longest segment in the current window
    int64_t monitorLagWindow_ = 0;                                 // frames into the window
    int32_t monitorLagFrom_ = 0;                                   // the lag a change fades from
    int32_t monitorFadePos_ = 0, monitorFadeLen_ = 0;              // that crossfade, in frames
    void advanceMonitorLag(int32_t frames);    // audio thread, before any read this segment
    void publishTrackTapRings(int32_t frames); // audio thread, after the taps are filled
    void feedPartTaps(const Track& t);                                  // audio thread
    const float* keyBuffer(int32_t src, uint64_t part, bool pre, int32_t consumerTrack) const; // audio thread
    int32_t routeSlotFor(int32_t trackId, uint64_t part) const {
        return authoring_ ? authoring_->sidechainSlots.find(trackId, part) : -1;
    }
    int32_t renderRouteSlotFor(int32_t trackId, uint64_t part) const { return renderSidechainSlots_.find(trackId, part); }
    int32_t renderRouteSlotForTrack(int32_t trackId) const { return renderRouteSlotFor(trackId, 0); }
    bool trackFeedsRoute(int32_t trackId) const {
        for (int32_t s = 0; s < renderSidechainSlots_.count; ++s)
            if (renderSidechainSlots_.keys[s].track == trackId) return true;
        return false;
    }

    // Built-in instruments' default param values, one fresh instance per kind
    // (instrumentParamDefault). Message thread only.
    mutable std::unordered_map<int32_t, std::vector<float>> instrumentDefaults_;

    // specs/099 audio-thread state, kept last so the members above keep their offsets (and
    // their buffers' alignment) as before the master pan stage.
    // Master pan stage gains: the last block's ll, lr, rl, rr, so a pan change ramps across
    // the next block instead of stepping.
    float masterPanG_[4] = {1.0f, 0.0f, 0.0f, 1.0f};
    // Where each segment of the current block starts on the timeline (processBlock): the
    // master section reads its beats from these.
    struct SegAnchor { int32_t off; double samples; bool rolling, jump; };
    static constexpr int32_t kMaxSegAnchors = 32;
    SegAnchor segAnchors_[kMaxSegAnchors] = {};
    // Which route slots hold this block's signal already (see routeBus_): cleared with the
    // Next buses at the start of mixGraph, set once a source's taps are written. Written by the
    // audio thread between pool dispatches only, so a leaf rendering in the pool reads a value
    // that can't change under it. Kept last, as above.
    bool routeFresh_[kSidechainRoutes] = {};
    static constexpr int kMaxKeyLevels = kSidechainRoutes; // a chain of keys this long, at most
};

} // namespace nota
