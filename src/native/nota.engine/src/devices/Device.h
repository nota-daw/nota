// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Effect device interface (M3). Like Instrument, a Device is a stable,
// audio-thread-owned object shared across graph snapshots. It processes a
// track's stereo buffer in place, after the instrument/clips and before the
// channel fader (an insert effect). Hosted plugins slot in as PluginEffect
// (see pluginhost/), keeping this interface JUCE-free.

#pragma once

#include "RoutingInputActivity.h"

#include <algorithm>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

#include "devices/EditorPreview.h"
#include "dsp/core/AudioSpan.h"
#include "dsp/core/DeviceTelemetry.h"
#include "dsp/core/SilenceGate.h"
#include "engine/TransportInfo.h"

namespace nota {

struct MidiEv;
struct MidiKeyNotes;

// Borrowed render data, valid until the device finishes the current block.
struct MidiKeyBlock {
    int32_t sourceTrack = -1;
    const MidiEv* events = nullptr;
    int32_t count = 0;
    const MidiKeyNotes* start = nullptr;
    int endMask = 0; // pitch classes held after the last event
};

// Devices that read MidiKeyBlock::start / endMask (the notes held before and after a block)
// or override wantsMidiKeyWhenSilent hold one of these (Nota Color, #977). While none exists
// in the process, the render keeps no held-note books and skips the silent tracks' MIDI-key
// walk, so a project without such a device pays nothing for them (perf gate). Counting is
// conservative: a device kept alive by the undo history still counts.
inline std::atomic<int32_t> gHeldMidiKeyReaders{0};
struct HeldMidiKeyReader {
    HeldMidiKeyReader() noexcept { gHeldMidiKeyReaders.fetch_add(1, std::memory_order_relaxed); }
    HeldMidiKeyReader(const HeldMidiKeyReader&) noexcept : HeldMidiKeyReader() {}
    HeldMidiKeyReader& operator=(const HeldMidiKeyReader&) noexcept { return *this; }
    ~HeldMidiKeyReader() { gHeldMidiKeyReaders.fetch_sub(1, std::memory_order_relaxed); }
};
inline bool heldMidiKeysRead() noexcept { return gHeldMidiKeyReaders.load(std::memory_order_relaxed) > 0; }

class RackCore;

// A new device's Device::lineage().
inline uint64_t nextDeviceLineage() {
    static std::atomic<uint64_t> next{0};
    return next.fetch_add(1, std::memory_order_relaxed) + 1;
}

class Device {
  public:
    RoutingInputActivity outputActivity;
    RoutingInputActivity keyActivity; // transient input telemetry
    // The rack behind this device, if it is one (specs/044): a virtual call where the audio
    // thread walks rack chains every block, instead of a dynamic_cast per device.
    virtual const RackCore* asRack() const { return nullptr; }
    virtual ~Device() {
        if (countedNeverSleep_.exchange(false, std::memory_order_acq_rel))
            dsp::gNeverSleepDevices.fetch_sub(1, std::memory_order_relaxed);
    }

    // Which device this is, across the copies an edit swaps into its slot (a rack fork, a
    // loaded state): a new object gets a new id, a copy is given its source's. Take retry
    // finds a device's automation by it. Message thread only.
    uint64_t lineage() const { return lineage_; }
    void inheritLineage(uint64_t id) { lineage_ = id; }

    // Called on the message thread before the device is used (and on sample-rate
    // changes). maxBlock is the largest frame count a process() call may pass.
    virtual void setSampleRate(double sr, int32_t maxBlock) = 0;

    // Pre-allocate scratch capacity for blocks up to `frames` (non-RT preparation; no-op by default).
    virtual void ensureBlockCapacity(int32_t /*frames*/) {}

    // Process `frames` of interleaved stereo in place. Audio thread; no locks.
    virtual void process(float* buf, int32_t frames) = 0;

    // Optional native planar stereo path (PluginEffect etc.) avoiding interleaved
    // round-trips across contiguous planar inserts. Audio thread; no locks.
    virtual bool prefersPlanar() const { return false; }
    virtual void processPlanar(dsp::PlanarAudioSpan /*io*/, int32_t /*frames*/) {}

    // Reported processing latency, for future PDC (M3-7).
    virtual int32_t latencySamples() const { return 0; }

    // Native editor GUI (M3-4). Message thread to open/close; editorOpen() is audio-thread safe.
    virtual void openEditor() {}
    virtual void closeEditor() {}
    virtual bool editorOpen() const { return false; }
    virtual void setEditorOpenForTest(bool /*open*/) {}

    // Opaque plugin state (M3-5), for project save/restore. Message thread only.
    virtual std::vector<uint8_t> getState() const { return {}; }
    virtual void setState(const uint8_t* data, int32_t size) {
        (void)data;
        (void)size;
    }

    // Display name for the device rack (M4). Built-ins return a literal; hosted
    // plugins return their name.
    virtual const char* displayName() const { return "Device"; }

    // Built-in identity, for project save (M7-6): the `kind` accepted by
    // Engine::addTrackBuiltinDevice (0=EQ,1=Compressor,2=Reverb,3=Delay,
    // 4=Utility, 6=Amp), or -1 for a hosted plugin. Message thread only.
    virtual int32_t builtinKind() const { return -1; }

    // True when processing this device runs a hosted plugin instance - the device itself,
    // or one nested in it (a rack's chains). Identity is separate from the render
    // scheduling contract below. Audio thread safe.
    virtual bool hostsPlugin() const { return builtinKind() < 0; }

    // May process on a pool worker, with exclusive ownership of this instance for
    // the whole block. Hosted adapters must explicitly opt in after auditing their
    // format/buffers; unknown hosted types and hosted-containing racks stay serial.
    virtual bool supportsParallelRender() const { return !hostsPlugin(); }

    // Stable plugin identifier for project save (M7-6c); empty for built-ins.
    // Message thread only.
    virtual std::string pluginIdentifier() const { return {}; }

    // A hosted plug-in loads after it is inserted (#979, specs/113): 0 loaded (or not a hosted
    // plug-in), 1 waiting for another plug-in, 2 loading, 3 not responding, 4 couldn't load;
    // the reason code (nota_device_plugin_load_reason_code) says why, with its argument (a
    // plug-in's name, the format's message). Actions: 1 keep waiting, 2 give up, 3 try again,
    // 4 abandon (the device left the project while it loaded). Message thread.
    virtual int32_t pluginLoadState() const { return 0; }
    virtual int32_t pluginLoadReasonCode() const { return 0; }
    virtual std::string pluginLoadReasonArg() const { return {}; }
    virtual void pluginLoadAction(int32_t /*action*/) {}

    // Built-in parameter interface (M4-4/5). Params are plain floats in
    // [min,max]; get/set is atomic and lock-free (UI thread <-> audio thread).
    // Hosted plugins keep the defaults (0 params) — they use their own editor.
    virtual int32_t paramCount() const { return 0; }
    virtual const char* paramName(int32_t index) const {
        (void)index;
        return "";
    }
    virtual float paramMin(int32_t index) const {
        (void)index;
        return 0.0f;
    }
    virtual float paramMax(int32_t index) const {
        (void)index;
        return 1.0f;
    }
    virtual float getParam(int32_t index) const {
        (void)index;
        return 0.0f;
    }
    virtual void setParam(int32_t index, float value) {
        (void)index;
        (void)value;
    }
    virtual bool isLatencyConfigurationParam(int32_t) const { return false; }
    virtual bool isPresetParam(int32_t) const { return true; }
    // Latency configuration changes go through Engine so it can update compensation.
    void setLiveParam(int32_t index, float value) {
        if (!isLatencyConfigurationParam(index)) setParam(index, value);
    }

    // Hosted-plugin parameter automation (M9-B). Distinct from the built-in
    // param interface above: values are normalized 0..1 and identified by a
    // stable string paramID. Built-ins expose none; PluginEffect surfaces its
    // JUCE parameters. get/set run block-rate on the audio thread (ARCHITECTURE.md § Automation).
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
    virtual int32_t pluginParamIndexOfId(const std::string& id) const {
        (void)id;
        return -1;
    }
    // "Learn" (M9-B3): index of the parameter last moved in the plugin's own GUI
    // since the previous call, or -1. Consume-once (returns then clears).
    virtual int32_t lastTouchedPluginParam() { return -1; }
    // Automation write (M9-C): GUI gesture begin/end param index, consume-once (-1 none).
    virtual int32_t takePluginGestureBegin() { return -1; }
    virtual int32_t takePluginGestureEnd() { return -1; }

    // Deep copy for track duplication. Built-ins are cloned by the engine from
    // builtinKind()+params; hosted plugins re-instantiate here (+copied state).
    // Returns nullptr if the engine should handle it. Message thread.
    virtual std::shared_ptr<Device> clone() const { return nullptr; }

    // Sleep contract : engine-wide silence bypass. hasTail()
    // reports latency-like audible tails (a tail-less device can sleep the block
    // its input is silent); isIdle() reports fully decayed state; wake() arms
    // the next block (called on param/UI change). Defaults never-idle so every
    // existing device keeps rendering until it opts in. Audio thread.
    virtual bool hasTail() const { return false; }
    virtual bool isIdle() const { return false; }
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

    // Live gain reduction (dB, >=0) for metering/visualization. Non-zero only for
    // dynamics devices (the built-in Compressor); others report 0. Audio thread
    // writes an atomic, UI reads lock-free (like the per-track level meters).
    virtual float gainReductionDb() const { return 0.0f; }

    // Real-time analyzer feed: copy up to maxSamples of the device's live readings into
    // out, returning the count written. Each device defines its own layout (a telemetry
    // block, then spectra — see Eq.h / DynamicEq.h); 0 for devices without one. Audio
    // thread writes, UI / MCP read lock-free; torn reads are acceptable for a visualizer.
    virtual int32_t scopeRead(float* /*out*/, int32_t /*maxSamples*/) const { return 0; }

    // Interactive-device command channel (the looper's Record/Overdub/Play/Stop/
    // Undo/Clear and per-layer mute/gain). Message thread pokes lock-free state; the
    // audio thread applies it at the next quantize boundary. Most devices ignore it.
    virtual void deviceAction(int32_t /*id*/, int32_t /*iarg*/, float /*farg*/) {}

    // A loader (a rack's saved state) has just restored the first `count` params from a save.
    // A device whose layout grew by appended params can put them back to what an older save
    // meant (Nota EQ-3: Range → Classic). Message thread.
    virtual void paramsRestored(int32_t /*count*/) {}

    // Per-layer waveform envelope for multi-layer devices (the looper): fill up to
    // maxSamples peak bins of layer's buffer, oldest→newest, returning the count.
    virtual int32_t layerWave(int32_t /*layer*/, float* /*out*/, int32_t /*maxSamples*/) const { return 0; }

    // Devices that carry a named resource (the Chamber's impulse response): an id-specific
    // text (resource name, category, a catalogue listing …); empty by default. Message thread.
    virtual std::string deviceText(int32_t /*id*/) const { return {}; }

    // Load an auxiliary audio file into the device (the Chamber's user impulse response).
    // Returns false when the device takes no file or it can't be decoded. Message thread.
    virtual bool loadFile(const std::string& /*path*/) { return false; }

    // Sidechain / signal routing (Phase B). A device may key its processing off
    // another track's signal. sidechainSourceTrackId() reports the chosen source
    // track (-1 = none); the engine assigns a routing slot and, right before each
    // process() call, hands the device that source's stereo buffer (previous block,
    // interleaved) via setSidechain — or nullptr when there's no source. Message
    // thread sets the source; audio thread reads the buffer. Non-dynamics devices
    // ignore all of this.
    virtual int32_t sidechainSourceTrackId() const { return -1; }
    virtual void setSidechainSourceTrackId(int32_t /*trackId*/) {}
    virtual void setSidechain(const float* /*interleaved*/, int32_t /*frames*/) {}
    // Whether the key handed with setSidechain is the source's previous block rather than this
    // one (#676): a key cycle, or a track keyed by a group or return. Audio thread, just after
    // setSidechain. Only a device that lines the key up with its own audio (Lens) cares.
    virtual void setSidechainLate(bool /*late*/) {}

    // Preview key (the browser's preset audition): the audition rig has no other tracks, so it
    // hands every device the phrase it is about to process, right before process(). A device
    // that is silent without a key (Nota Vocoder's modulator) uses it for that one block when no
    // sidechain source is routed; everything else ignores it. Never called by the engine.
    virtual void setPreviewKey(const float* /*interleaved*/, int32_t /*frames*/) {}

    // Whether this device can key off a sidechain source at all: true for the
    // built-in Compressor and for hosted plugins that expose a sidechain input
    // bus (Phase C). The UI only offers a source picker when this is true.
    virtual bool acceptsSidechain() const { return false; }

    // MIDI key: a device that follows another track's notes (Nota Auto Shift's MIDI target)
    // returns true; the engine then hands it the sidechain source track's post-FX note
    // events for the block (offsets within the block) right before process(). Audio thread.
    virtual bool wantsMidiKey() const { return false; }
    virtual bool canSwitchSidechainSignal() const { return false; }
    // A note display can consume its MIDI key even when its audio chain is skipped. A device
    // returning true must hold a HeldMidiKeyReader, or the render never asks it.
    virtual bool wantsMidiKeyWhenSilent() const { return false; }
    virtual void setMidiKey(const MidiEv* /*evs*/, int32_t /*n*/) {}
    virtual void setMidiKeyBlock(const MidiKeyBlock& block) {
        if (block.events) setMidiKey(block.events, block.count);
    }
    // With no sidechain source routed, a device that returns true here gets its own track's
    // notes through setMidiKey instead (Nota Shutter's pattern retrigger).
    virtual bool wantsOwnMidiKey() const { return false; }

    // Sidechain shaping (Phase D). Stored on the base so they
    // persist/query generically; each dynamics device reads them in process():
    //  - gain: dB applied to the sidechain detector signal (raises how hard the
    //    source drives the effect — the usual "make it audible" knob);
    //  - mix: dry/wet of this device's effect (0 = bypass-ish, 1 = full);
    //  - tapPre: which point on the source track the engine taps (0 = post-FX
    //    post-fader, 1 = pre-FX pre-fader). Read by the engine, not the device.
    // Captured from the immutable graph immediately before process. The legacy
    // stored values remain clone/preset defaults, never changed by route edits.
    void setRenderedSidechain(int32_t source, float gain, float mix) {
        scRenderedGain_ = gain;
        scRenderedMix_ = mix;
        scRenderedSource_.store(source, std::memory_order_relaxed);
    }
    int32_t renderedSidechainSource() const {
        const int32_t source = scRenderedSource_.load(std::memory_order_relaxed);
        return source == -2 ? sidechainSourceTrackId() : source;
    }
    float renderedSidechainGain() const {
        return scRenderedSource_.load(std::memory_order_relaxed) == -2 ? sidechainGainDb() : scRenderedGain_;
    }
    float renderedSidechainMix() const {
        return scRenderedSource_.load(std::memory_order_relaxed) == -2 ? sidechainMix() : scRenderedMix_;
    }
    float sidechainGainDb() const { return scGainDb_.load(std::memory_order_relaxed); }
    void setSidechainGainDb(float db) { scGainDb_.store(db, std::memory_order_relaxed); }
    float sidechainMix() const { return scMix_.load(std::memory_order_relaxed); }
    void setSidechainMix(float m) { scMix_.store(std::clamp(m, 0.0f, 1.0f), std::memory_order_relaxed); }
    int32_t sidechainTapPre() const { return scTapPre_.load(std::memory_order_relaxed); }
    void setSidechainTapPre(int32_t pre) { scTapPre_.store(pre ? 1 : 0, std::memory_order_relaxed); }
    //  - part (specs/050): which part of the source track's instrument the key comes from — a
    //    Drum Rack pad / Instrument Rack chain (its chain uid) or a Rhythm voice (voice + 1);
    //    0 = the whole track. Read by the engine, not the device.
    uint64_t sidechainPart() const { return scPart_.load(std::memory_order_relaxed); }
    void setSidechainPart(uint64_t part) { scPart_.store(part, std::memory_order_relaxed); }

    // Musical transport for tempo-synced devices (e.g. Beat Repeat). The engine calls
    // this on the audio thread just before process() with the block's start position in
    // beats, samples-per-beat, and whether the transport is rolling. Non-synced devices
    // ignore it (default no-op).
    virtual void setTransport(double /*beatStart*/, double /*samplesPerBeat*/, bool /*playing*/) {}

    // Block-rate transport snapshot, pushed right before process so hosted-plugin
    // effects (synced delays/LFOs) follow the DAW. Built-ins ignore it; a rack device
    // forwards it to its chain instruments/devices. Audio thread.
    virtual void setTransportInfo(const TransportInfo&) {}

    // Bypass (M3-6): when true, process() must leave the buffer untouched.
    bool bypassed() const { return bypassed_.load(std::memory_order_relaxed); }
    void setBypassed(bool b) { bypassed_.store(b, std::memory_order_relaxed); }

    // Fold (specs/022): the Devices panel draws this device as a narrow strip. A view flag
    // saved with the project; message thread only — the audio thread never reads it. Kept on
    // the device so it follows moves and undo/redo.
    bool folded() const { return folded_; }
    void setFolded(bool f) { folded_ = f; }

    // The preset this device was loaded from (specs/048): an index into the engine's preset
    // tag table, 0 = none. Message thread only; kept on the device so it follows moves,
    // copies and undo/redo.
    int32_t presetTag() const { return presetTag_; }
    void setPresetTag(int32_t t) { presetTag_ = t; }
    // Editor preview (specs/046): the plug-in window's last look, drawn behind its card. View
    // data saved with the project; message thread only, like the fold flag.
    const EditorPreview& editorPreview() const { return preview_; }
    void setEditorPreview(EditorPreview p) { preview_ = std::move(p); }

    // Per-device CPU telemetry (on-demand clock gating on the audio thread).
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
    std::atomic<bool> bypassed_{false};
    bool folded_ = false;
    int32_t presetTag_ = 0;
    EditorPreview preview_;
    std::atomic<int32_t> scRenderedSource_{-2};
    float scRenderedGain_ = 0;
    float scRenderedMix_ = 1;
    std::atomic<float> scGainDb_{0.0f};
    std::atomic<float> scMix_{1.0f};
    std::atomic<int32_t> scTapPre_{0};
    std::atomic<uint64_t> scPart_{0};
    uint64_t lineage_ = nextDeviceLineage();
};

} // namespace nota
