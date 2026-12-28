// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginContracts — JUCE-free contracts for plugin discovery, catalog storage & hosting.

#pragma once

#include "nota/dsp/Export.h"

#include <cstdint>
#include <functional>
#include <memory>
#include <string>
#include <string_view>
#include <vector>

namespace nota::dsp {

// A rack may collect many opaque blobs through getState(). A capture checks the
// calling thread's generation so a failed child cannot be mistaken for a stateless device.
NOTA_DSP_API uint64_t pluginSaveFailures() noexcept;
NOTA_DSP_API void reportPluginSaveFailure() noexcept;

class Device;
class Instrument;

enum class PluginLoadState : int32_t {
    Loaded = 0,
    WaitingForSlot = 1,
    Loading = 2,
    Unresponsive = 3,
    Failed = 4,
    Unloaded = 5, // specs/153: given back while its track is off; loads again when the track is on
};

/// What Device / Instrument::setPluginResident left to do (specs/153).
enum class PluginResidency : int32_t {
    Settled = 0,
    ReleaseDue = 1, // still holds its instance: releasePlugin() once no render can be using it
    Restored = 2,   // wanted again before it was released: the same instance plays on
};

enum class PluginLoadAction : int32_t {
    KeepWaiting = 1,
    GiveUp = 2,
    Retry = 3,
    Abandon = 4,
};

enum class PluginFormatKind : int32_t {
    Unknown = 0,
    Vst3 = 1,
    AudioUnit = 2,
    Clap = 3,
    Lv2 = 4,
    Vst2 = 5,
};

struct PluginFormatDescriptor {
    PluginFormatKind kind = PluginFormatKind::Unknown;
    std::string id;          // Canonical backend key: "VST3", "AudioUnit", "VST2", "CLAP", "LV2"
    std::string displayName; // Human-readable label
    bool supportsInProcessScan = false;
    bool supportsOutOfProcessScan = true;
    bool isFileBased = true; // True for folder-scanned formats (VST3, VST2, LV2, CLAP); false for AU
};

[[nodiscard]] inline PluginFormatDescriptor vst3FormatDescriptor() {
    return {PluginFormatKind::Vst3, "VST3", "VST3", false, true, true};
}

[[nodiscard]] inline PluginFormatDescriptor audioUnitFormatDescriptor() {
    return {PluginFormatKind::AudioUnit, "AudioUnit", "Audio Unit", false, true, false};
}

[[nodiscard]] inline PluginFormatDescriptor clapFormatDescriptor() {
    return {PluginFormatKind::Clap, "CLAP", "CLAP", false, true, true};
}

[[nodiscard]] inline PluginFormatDescriptor vst2FormatDescriptor() {
    return {PluginFormatKind::Vst2, "VST2", "VST2", false, true, true};
}

[[nodiscard]] inline PluginFormatKind pluginFormatKindFromId(std::string_view id) noexcept {
    if (id == "VST3") return PluginFormatKind::Vst3;
    if (id == "AudioUnit" || id == "AU") return PluginFormatKind::AudioUnit;
    if (id == "CLAP") return PluginFormatKind::Clap;
    if (id == "LV2") return PluginFormatKind::Lv2;
    if (id == "VST2" || id == "VST") return PluginFormatKind::Vst2;
    return PluginFormatKind::Unknown;
}

/// Real-time safe fixed-size MIDI 1.0 event packet shared with hosted plug-in instances (AR-6).
struct HostedMidiEvent {
    int32_t samplePosition = 0;
    uint8_t numBytes = 0;
    uint8_t data[4] = {};
};

struct PluginDescriptor {
    std::string identifier; // Stable unique identifier (compatible with catalog indexOfId)
    std::string name;
    std::string descriptiveName;
    std::string formatName;
    PluginFormatKind format = PluginFormatKind::Unknown;
    std::string category;
    std::string manufacturerName;
    std::string version;
    std::string fileOrIdentifier;
    std::string serializedXml; // Lossless round-trip payload for legacy plugins.xml compatibility
    int32_t uniqueId = 0;
    int32_t deprecatedUid = 0;
    bool isInstrument = false;
    int32_t numInputChannels = 0;
    int32_t numOutputChannels = 0;
    bool hasSharedContainer = false;
    bool hasAra = false; // can work on a track's audio clips (specs/155)
    int64_t scanStampMs = 0;
};

struct PluginScanProgress {
    bool scanning = false;
    int32_t done = 0;
    int32_t total = 0;
    std::string currentPlugin;
};

struct PluginLoadsServiced {
    int32_t changed = 0;
    int32_t attached = 0;
    bool latencyChanged = false;
};

struct HostedPluginFactory {
    std::function<std::shared_ptr<Instrument>(const std::string& identifier)> createInstrumentById;
    std::function<std::shared_ptr<Device>(const std::string& identifier)> createEffectById;
};

class NOTA_DSP_API IPluginCatalog {
  public:
    virtual ~IPluginCatalog();

    virtual int32_t count() const = 0;
    virtual int32_t indexOfId(const char* identifier) const = 0;
    virtual std::string descLine(int32_t index) const = 0;
    virtual std::string idAt(int32_t index) const = 0;
    virtual bool descriptorAt(int32_t index, PluginDescriptor& out) const = 0;
    virtual bool descriptorOfId(const char* identifier, PluginDescriptor& out) const = 0;

    virtual std::vector<PluginFormatDescriptor> supportedFormats() const = 0;
    virtual std::vector<std::string> scanPathsFor(const std::string& formatId) const = 0;
    virtual bool addScanPathFor(const std::string& formatId, const std::string& dir) = 0;
    virtual bool removeScanPathFor(const std::string& formatId, int32_t index) = 0;
    virtual int32_t scanPathCountFor(const std::string& formatId) const = 0;
    virtual std::string scanPathAtFor(const std::string& formatId, int32_t index) const = 0;
    virtual bool isScanPathRemovedFor(const std::string& formatId, const std::string& dir) const = 0;
    virtual int32_t restoreDefaultScanPaths(const char* format) = 0;

    virtual int32_t failedCount() const = 0;
    virtual void clearFailed() = 0;
};

class NOTA_DSP_API IPluginScanner {
  public:
    virtual ~IPluginScanner();

    virtual IPluginCatalog& catalog() = 0;
    virtual const IPluginCatalog& catalog() const = 0;

    virtual int32_t scan(bool rescanFailed) = 0;
    virtual int32_t scanDirectory(const std::string& dir) = 0;
    virtual PluginScanProgress progress() const = 0;
    virtual bool isScanning() const = 0;
    virtual void stopScan() = 0;
};

class NOTA_DSP_API IPluginHost {
  public:
    virtual ~IPluginHost();

    [[nodiscard]] virtual std::shared_ptr<Instrument> createInstrument(
        int32_t catalogIndex, double sampleRate, int32_t maxBlock) = 0;
    [[nodiscard]] virtual std::shared_ptr<Device> createEffect(
        int32_t catalogIndex, double sampleRate, int32_t maxBlock) = 0;
    [[nodiscard]] virtual std::shared_ptr<Instrument> createInstrumentById(
        const std::string& identifier, double sampleRate, int32_t maxBlock) = 0;
    [[nodiscard]] virtual std::shared_ptr<Device> createEffectById(
        const std::string& identifier, double sampleRate, int32_t maxBlock) = 0;

    /// Stands in for an effect the catalog doesn't have: it passes audio through and keeps its state.
    [[nodiscard]] virtual std::shared_ptr<Device> createMissingEffect(
        const std::string& identifier, const std::string& name, double sampleRate, int32_t maxBlock) = 0;

    virtual PluginLoadsServiced servicePluginLoads() = 0;
    virtual int32_t pendingPluginLoads() const = 0;
    virtual void setPluginAutoloadScope(bool enabled) = 0;
    virtual std::string takeFrozenPluginNotice() = 0;
    virtual void setAudioWorkgroup(void* workgroup) = 0;
    virtual void pumpMessageThreadIfNeeded() = 0;
};

} // namespace nota::dsp
