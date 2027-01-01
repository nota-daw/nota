// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginContracts — JUCE-free contracts for live plug-in devices.

#pragma once

#include "nota/dsp/Export.h"

#include <cstdint>
#include <memory>
#include <string>

namespace nota::dsp {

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

/// Real-time safe fixed-size MIDI 1.0 event packet shared with hosted plug-in instances (AR-6).
struct HostedMidiEvent {
    int32_t samplePosition = 0;
    uint8_t numBytes = 0;
    uint8_t data[4] = {};
};

struct PluginLoadsServiced {
    int32_t changed = 0;
    int32_t attached = 0;
    bool latencyChanged = false;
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
    /// The same for an instrument: it is silent and keeps its state.
    [[nodiscard]] virtual std::shared_ptr<Instrument> createMissingInstrument(
        const std::string& identifier, const std::string& name, double sampleRate, int32_t maxBlock) = 0;

    virtual PluginLoadsServiced servicePluginLoads() = 0;
    virtual int32_t pendingPluginLoads() const = 0;
    virtual void setPluginAutoloadScope(bool enabled) = 0;
    virtual std::string takeFrozenPluginNotice() = 0;
    virtual void setAudioWorkgroup(void* workgroup) = 0;
    virtual void pumpMessageThreadIfNeeded() = 0;
};

} // namespace nota::dsp
