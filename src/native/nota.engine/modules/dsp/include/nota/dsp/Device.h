// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Device — insert audio effect interface & single-process lineage/reader registry.

#pragma once

#include "nota/dsp/EditorPreview.h"
#include "nota/dsp/Export.h"
#include "nota/dsp/MacroTargets.h"
#include "nota/dsp/MidiTypes.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/AudioSpan.h"
#include "nota/dsp/rt/DeviceTelemetry.h"
#include "nota/dsp/rt/RoutingInputActivity.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "nota/dsp/rt/TransportInfo.h"

#include <algorithm>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace nota::devices {
class RackCore;
} // namespace nota::devices

namespace nota::dsp {

namespace capabilities {
class IRack;
} // namespace capabilities

struct NOTA_DSP_API HeldMidiKeyReader {
    HeldMidiKeyReader() noexcept;
    HeldMidiKeyReader(const HeldMidiKeyReader&) noexcept;
    HeldMidiKeyReader& operator=(const HeldMidiKeyReader&) noexcept { return *this; }
    ~HeldMidiKeyReader();
};

NOTA_DSP_API bool heldMidiKeysRead() noexcept;
NOTA_DSP_API uint64_t nextDeviceLineage() noexcept;

// Orthogonal role bits classifying each built-in audio effect parameter for presets,
// A/B snapshots, automation, MIDI Learn, and picker UIs.
enum DeviceParamFlag : uint32_t {
    kParamSound = 0,
    kParamEditorView = 1u << 0,   // UI card size or retired empty slot ("View", "")
    kParamDisplayState = 1u << 1, // Visualiser / audition UI (saved in presets, skipped by A/B & dirty check)
    kParamConfig = 1u << 2,       // Structural audio setup (excluded from automation, MIDI learn, and pickers)
    kParamNoPreset = 1u << 3,     // Host/runtime setting excluded from presets & A/B snapshots
};

struct AutomationRenderContext;
struct AutomationRenderClock;
struct AutomationLane;
class IAraPlayer;

class NOTA_DSP_API Device {
  public:
    MacroTargets macroTargets;
    RoutingInputActivity outputActivity;
    RoutingInputActivity keyActivity; // transient input telemetry
    virtual const nota::devices::RackCore* asRack() const { return nullptr; }
    virtual const capabilities::IRack* asRackCapability() const { return nullptr; }
    virtual ~Device();

    uint64_t lineage() const noexcept { return lineage_; }
    void inheritLineage(uint64_t id) noexcept { lineage_ = id; }

    virtual void setSampleRate(double sr, int32_t maxBlock) = 0;
    virtual void setNonRealtime(bool /*nonRealtime*/, bool /*reprepare*/ = true) {}
    virtual void ensureBlockCapacity(int32_t /*frames*/) {}

    virtual void process(float* buf, int32_t frames) = 0;
    virtual void processWithAutomation(
        float* buf, int32_t frames, const AutomationRenderContext& automation, int32_t offset);

    virtual bool prefersPlanar() const { return false; }
    virtual void processPlanar(PlanarAudioSpan /*io*/, int32_t /*frames*/) {}
    virtual void processPlanarWithAutomation(
        PlanarAudioSpan io, int32_t frames, const AutomationRenderContext& automation, int32_t offset);

    virtual int32_t latencySamples() const { return 0; }

    virtual void openEditor() {}
    virtual void closeEditor() {}
    virtual bool editorOpen() const { return false; }
    // The editor inside a window of the app, in its pixels (specs/155). The size asked for comes
    // back as the editor took it; 0 asks for nothing and only reads it.
    virtual bool attachEditor(void* /*parentWindow*/, int32_t& /*width*/, int32_t& /*height*/) { return false; }
    virtual bool resizeEditor(int32_t& /*width*/, int32_t& /*height*/) { return false; }
    virtual bool clipEditor(int32_t /*x*/, int32_t /*y*/, int32_t /*width*/, int32_t /*height*/) { return false; }
    virtual void detachEditor() {}
    virtual void setEditorOpenForTest(bool /*open*/) {}

    virtual std::vector<uint8_t> getState() const { return {}; }
    // A successful capture may be empty. A failed child aborts the enclosing rack capture.
    [[nodiscard]] virtual bool tryGetState(std::vector<uint8_t>& out, bool /*includeEditorPreviews*/ = true) const {
        out = getState();
        return true;
    }
    virtual void setState(const uint8_t* /*data*/, int32_t /*size*/) {}

    virtual const char* displayName() const { return "Device"; }
    virtual int32_t builtinKind() const { return -1; }
    virtual bool hostsPlugin() const { return builtinKind() < 0; }
    virtual bool supportsParallelRender() const { return !hostsPlugin(); }
    virtual std::string pluginIdentifier() const { return {}; }

    virtual int32_t pluginLoadState() const { return 0; }
    virtual int32_t pluginLoadReasonCode() const { return 0; }
    virtual std::string pluginLoadReasonArg() const { return {}; }
    virtual void pluginLoadAction(int32_t /*action*/) {}
    // specs/153, message thread: a hosted plug-in on a track that is off gives its instance back.
    // It keeps its settings and loads again, in the background, when it is wanted.
    virtual PluginResidency setPluginResident(bool /*resident*/) { return PluginResidency::Settled; }
    virtual bool releasePlugin() { return false; } // true when an instance was let go

    // specs/155, message thread: a hosted plug-in that can work on the track's audio clips. Only
    // one device on a track is told to, before its instance is made; one told otherwise later
    // needs a new instance (araNeedsReload).
    virtual bool araCapable() const { return false; }
    virtual void setAraWanted(bool /*wanted*/) {}
    virtual bool araNeedsReload() const { return false; }
    virtual IAraPlayer* araPlayer() noexcept { return nullptr; } // null until it is loaded; any thread

    virtual int32_t paramCount() const { return 0; }
    virtual const char* paramName(int32_t /*index*/) const { return ""; }
    virtual float paramMin(int32_t /*index*/) const { return 0.0f; }
    virtual float paramMax(int32_t /*index*/) const { return 1.0f; }
    virtual float getParam(int32_t /*index*/) const { return 0.0f; }
    virtual void setParam(int32_t /*index*/, float /*value*/) {}
    virtual bool isLatencyConfigurationParam(int32_t /*index*/) const { return false; }
    virtual uint32_t paramFlags(int32_t index) const;
    virtual bool isPresetParam(int32_t index) const {
        return (paramFlags(index) & (kParamEditorView | kParamNoPreset)) == 0;
    }
    void setLiveParam(int32_t index, float value) {
        if (!isLatencyConfigurationParam(index)) setParam(index, value);
    }

    virtual int32_t pluginParamCount() const { return 0; }
    virtual std::string pluginParamId(int32_t /*index*/) const { return {}; }
    virtual std::string pluginParamName(int32_t /*index*/) const { return {}; }
    virtual float pluginParamGet(int32_t /*index*/) const { return 0.0f; }
    virtual std::string pluginParamText(int32_t /*index*/) const { return {}; }
    virtual float pluginParamDefault(int32_t /*index*/) const { return 0.0f; }
    virtual void setRenderPluginParam(int32_t index, float value) { pluginParamSet(index, value); }
    virtual void pluginParamSet(int32_t /*index*/, float /*normalized*/) {}
    virtual int32_t pluginParamIndexOfId(const std::string& /*id*/) const { return -1; }
    virtual int32_t lastTouchedPluginParam() { return -1; }
    virtual int32_t takePluginGestureBegin() { return -1; }
    virtual int32_t takePluginGestureEnd() { return -1; }

    virtual std::shared_ptr<Device> clone() const { return nullptr; }

    virtual bool hasTail() const { return false; }
    virtual bool isIdle() const { return false; }
    virtual bool requiresActiveProcessing() const { return sleepMode() == PluginSleepMode::Never || editorOpen(); }
    virtual void wake() {}
    virtual void setSleepMode(PluginSleepMode mode);
    virtual PluginSleepMode sleepMode() const { return sleepMode_.load(std::memory_order_relaxed); }

    virtual float gainReductionDb() const { return 0.0f; }
    virtual int32_t scopeRead(float* /*out*/, int32_t /*maxSamples*/) const { return 0; }
    virtual void deviceAction(int32_t /*id*/, int32_t /*iarg*/, float /*farg*/) {}
    virtual void paramsRestored(int32_t /*count*/) {}
    virtual int32_t layerWave(int32_t /*layer*/, float* /*out*/, int32_t /*maxSamples*/) const { return 0; }
    virtual std::string deviceText(int32_t /*id*/) const { return {}; }
    virtual bool loadFile(const std::string& /*path*/) { return false; }

    virtual int32_t sidechainSourceTrackId() const { return -1; }
    virtual void setSidechainSourceTrackId(int32_t /*trackId*/) {}
    virtual void setSidechain(const float* /*interleaved*/, int32_t /*frames*/) {}
    void feedSidechain(const float* interleaved, int32_t frames) {
        if (interleaved != nullptr || wantsMidiKey()) {
            sidechainBuf_ = interleaved;
            sidechainFrames_ = frames;
            hasSavedKeys_ = true;
        } else {
            sidechainBuf_ = nullptr;
            sidechainFrames_ = 0;
        }
        setSidechain(interleaved, frames);
    }
    virtual void setSidechainLate(bool /*late*/) {}
    virtual void setPreviewKey(const float* /*interleaved*/, int32_t /*frames*/) {}
    virtual bool acceptsSidechain() const { return false; }

    virtual bool wantsMidiKey() const { return false; }
    virtual bool canSwitchSidechainSignal() const { return false; }
    virtual bool wantsMidiKeyWhenSilent() const { return false; }
    virtual void setMidiKey(const MidiEv* /*evs*/, int32_t /*n*/) {}
    virtual void setMidiKeyBlock(const MidiKeyBlock& block) { setMidiKey(block.events, block.count); }
    void feedMidiKeyBlock(const MidiKeyBlock& block) {
        midiKeyBlock_ = block;
        hasMidiKeyBlock_ = true;
        hasSavedKeys_ = true;
        setMidiKeyBlock(block);
    }
    void markHasSavedKeys() noexcept { hasSavedKeys_ = true; }
    bool hasSavedKeys() const noexcept { return hasSavedKeys_; }
    void processSlice(
        float* buf, int32_t frames, const AutomationRenderContext* automation, int32_t offset, int32_t keyOffset);
    virtual void clearSavedKeys() noexcept {
        if (!hasSavedKeys_) return;
        sidechainBuf_ = nullptr;
        sidechainFrames_ = 0;
        midiKeyBlock_ = {};
        hasMidiKeyBlock_ = false;
        keySliceOrigin_ = 0;
        hasSavedKeys_ = false;
    }
    virtual bool wantsOwnMidiKey() const { return false; }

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
    float sidechainGainDb() const noexcept { return scGainDb_.load(std::memory_order_relaxed); }
    void setSidechainGainDb(float db) noexcept { scGainDb_.store(db, std::memory_order_relaxed); }
    float sidechainMix() const noexcept { return scMix_.load(std::memory_order_relaxed); }
    void setSidechainMix(float m) noexcept { scMix_.store(std::clamp(m, 0.0f, 1.0f), std::memory_order_relaxed); }
    int32_t sidechainTapPre() const noexcept { return scTapPre_.load(std::memory_order_relaxed); }
    void setSidechainTapPre(int32_t pre) noexcept { scTapPre_.store(pre != 0 ? 1 : 0, std::memory_order_relaxed); }
    uint64_t sidechainPart() const noexcept { return scPart_.load(std::memory_order_relaxed); }
    void setSidechainPart(uint64_t part) noexcept { scPart_.store(part, std::memory_order_relaxed); }

    virtual void setTransport(double /*beatStart*/, double /*samplesPerBeat*/, bool /*playing*/) {}
    virtual void setTransportInfo(const TransportInfo&) {}

    // Message thread. A parent rack can resume without changing this device's own bypass flag.
    virtual void requestLatencyReset() noexcept {}
    bool bypassed() const noexcept { return bypassed_.load(std::memory_order_acquire); }
    void setBypassed(bool b) noexcept {
        if (!b && bypassed()) requestLatencyReset();
        bypassed_.store(b, std::memory_order_release);
    }

    bool folded() const noexcept { return folded_; }
    void setFolded(bool f) noexcept { folded_ = f; }

    int32_t presetTag() const noexcept { return presetTag_; }
    void setPresetTag(int32_t t) noexcept { presetTag_ = t; }

    const EditorPreview& editorPreview() const noexcept { return preview_; }
    void setEditorPreview(EditorPreview p) noexcept { preview_ = std::move(p); }

    TelemetryMode telemetryMode() const noexcept { return telemetry_.mode(); }
    virtual void setTelemetryMode(TelemetryMode mode) { telemetry_.setMode(mode); }
    void observeTelemetry() const noexcept { telemetry_.observe(); }
    float telemetryCpuLoad() const noexcept { return telemetry_.cpuLoad(); }

  protected:
    DeviceTelemetry::ScopedBlockTimer blockTimer(int32_t frames, double sampleRate, double smoothing = 0.1) noexcept {
        return DeviceTelemetry::ScopedBlockTimer(telemetry_, frames, sampleRate, smoothing);
    }
    float readScopeCpuLoad() const noexcept { return telemetry_.observeAndReadCpu(); }
    void resetTelemetry() noexcept { telemetry_.reset(); }

  private:
    mutable DeviceTelemetry telemetry_;
    std::atomic<PluginSleepMode> sleepMode_{PluginSleepMode::Auto};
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
    const float* sidechainBuf_ = nullptr;
    int32_t sidechainFrames_ = 0;
    MidiKeyBlock midiKeyBlock_{};
    bool hasMidiKeyBlock_ = false;
    int32_t keySliceOrigin_ = 0;
    bool hasSavedKeys_ = false;
    uint64_t lineage_ = nextDeviceLineage();
};

} // namespace nota::dsp
