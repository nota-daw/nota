// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/IPluginLookup.h"

#include "hosting/PluginCommon.h"
#include "hosting/PluginEditorWindow.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/MidiTypes.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::plugins::detail {

class LoadTicket;

class PluginInstrument final : public dsp::Instrument, private IHostedPluginListener {
  public:
    PluginInstrument(std::unique_ptr<IHostedPluginInstance> p, double sr, int32_t maxBlock,
        std::weak_ptr<const plugins::IPluginLookup> catalog = {}, PluginHostBackendRegistry* registry = nullptr);
    PluginInstrument(const plugins::PluginDescriptor& desc, double sr, int32_t maxBlock,
        PluginHostBackendRegistry& registry, std::weak_ptr<const plugins::IPluginLookup> catalog = {},
        std::shared_ptr<PluginHostBackendRegistry> registryOwner = {});
    ~PluginInstrument() override;

    const char* displayName() const override { return name_.empty() ? "Plugin" : name_.c_str(); }
    bool handlesSustain() const override { return true; }
    bool supportsParallelRender() const override { return parallelRender_.load(std::memory_order_relaxed); }

    int32_t pluginLoadState() const override;
    int32_t pluginLoadReasonCode() const override;
    std::string pluginLoadReasonArg() const override;
    void pluginLoadAction(int32_t action) override;
    dsp::PluginResidency setPluginResident(bool resident) override;
    bool releasePlugin() override;
    bool takesTimedEvents() const override { return true; }

    void setSampleRate(double sr) override;
    void setNonRealtime(bool nonRealtime, bool reprepare = true) override;

    void noteOn(int32_t pitch, float velocity) override;
    void noteOff(int32_t pitch) override;
    void allNotesOff() override;
    void noteExpression(int32_t pitch, int32_t dim, float value) override;
    void controller(int32_t ctl, float value) override;
    int32_t controllerChannel(int32_t channel) const override { return channel >= 1 && channel <= 16 ? channel : 1; }
    void programChange(int32_t program) override;
    bool takesArticulations() const override { return true; }

    void render(float* out, int32_t frames) override;
    void setTransportInfo(const dsp::TransportInfo& ti) override { transport_ = ti; }

    void openEditor() override;
    void closeEditor() override;
    bool editorOpen() const override { return editor_.isOpen(); }
    void setEditorOpenForTest(bool open) override { editor_.setSimulatedOpenForTest(open); }

    std::vector<uint8_t> getState() const override;
    bool tryGetState(std::vector<uint8_t>& out, bool includeEditorPreviews = true) const override;
    void setState(const uint8_t* data, int32_t size) override;

    std::string pluginIdentifier() const override;
    int32_t latencySamples() const override;

    bool hasTail() const override {
        return live_.load(std::memory_order_acquire) && hasTail_.load(std::memory_order_relaxed);
    }
    bool isIdle() const override { return gate_.isSleeping(); }
    void wake() override { gate_.wake(); }
    void setSleepMode(dsp::PluginSleepMode mode) override {
        dsp::Instrument::setSleepMode(mode);
        gate_.setSleepMode(mode);
    }

    int32_t pluginParamCount() const override;
    std::string pluginParamId(int32_t i) const override;
    std::string pluginParamName(int32_t i) const override;
    std::string pluginParamText(int32_t i) const override;
    float pluginParamDefault(int32_t i) const override;
    float pluginParamGet(int32_t i) const override;
    void setRenderPluginParam(int32_t i, float v) override;
    void pluginParamSet(int32_t i, float v) override;
    int32_t pluginParamIndexOfId(const std::string& id) const override;
    int32_t lastTouchedPluginParam() override;
    int32_t takePluginGestureBegin() override;
    int32_t takePluginGestureEnd() override;

    std::shared_ptr<dsp::Instrument> clone() const override;

    static uint8_t u7(float v) {
        return static_cast<uint8_t>(std::clamp(static_cast<int32_t>(std::lround(v * 127.0f)), 0, 127));
    }
    int32_t chan() {
        const int32_t c = controllerChannel(eventChannel);
        usedChannels_ |= static_cast<uint16_t>(1u << (c - 1));
        return c;
    }

  private:
    bool attach(std::unique_ptr<IHostedPluginInstance> p);
    void onParameterChanged(int32_t index, float normalizedValue) override;
    void onGestureBegin(int32_t index) override;
    void onGestureEnd(int32_t index) override;
    void onProcessRequested() override { gate_.wake(); }
    void onEditorRequested() override { openEditor(); }
    void onTimingChanged() override {
        const double tailSec = plugin_ ? plugin_->tailSeconds() : 0.0;
        hasTail_.store(plugin_ != nullptr && tailSec > 0.0, std::memory_order_relaxed);
        gate_.setPluginTailSeconds(tailSec);
        gate_.wake();
    }
    void onParametersChanged(int32_t count) override { processBuffer_.updateParameterCount(count); }

    void pushMidiEvent(uint8_t status, uint8_t data1, uint8_t data2, uint8_t numBytes, int32_t offset) noexcept;
    void trackNoteOn(uint8_t ch, int32_t pitch, float velocity) noexcept;
    void trackNoteOff(uint8_t ch, int32_t pitch) noexcept;
    void prepare(double sr);
    void refreshGateConfig(double sr) noexcept;
    bool renderPiece(float* out, int32_t frames, const std::vector<dsp::HostedMidiEvent>& midi);

    plugins::PluginDescriptor desc_;
    std::weak_ptr<const plugins::IPluginLookup> catalog_;
    std::shared_ptr<PluginHostBackendRegistry> registryOwner_;
    PluginHostBackendRegistry* registry_ = nullptr;
    std::vector<uint8_t> pendingState_;
    std::shared_ptr<LoadTicket> load_;
    bool retryPending_ = false;
    bool resident_ = true; // message thread: wanted in memory (specs/153)
    HostedProcessBuffer processBuffer_;
    std::unique_ptr<IHostedPluginInstance> plugin_;
    double sr_ = 44100.0;
    int32_t maxBlock_ = 512;
    std::string name_;
    std::array<std::vector<float>, kMaxChans> storage_;
    std::array<float*, kMaxChans> storagePtrs_{};
    int32_t activeStorageChans_ = 0;
    std::vector<float> spare_;
    bool stereoOut_ = true;
    int32_t chanFloor_ = 0;
    std::vector<dsp::HostedMidiEvent> pending_;
    std::vector<dsp::HostedMidiEvent> piece_;
    uint16_t usedChannels_ = 1u;
    struct Voice {
        dsp::NoteRoute route{};
        int32_t pitch = -1;
        bool pressure = false;
        bool slide = false;
        bool sustained = false;
    };
    std::array<Voice, 16> voices_{};
    int32_t routedChannel(int32_t pitch) const noexcept;
    void sendBend(int32_t channel, dsp::NoteRoute route, float value);
    void releaseRoute(int32_t channel);
    GuiNoteQueue guiNotes_;
    EditorHost editor_;
    dsp::TransportInfo transport_{};
    dsp::SilenceGate gate_;
    uint8_t noteCounts_[128]{};
    uint8_t chanNoteCounts_[16][128]{};
    int32_t heldNotesCount_ = 0;
    // Direct CC64 holds and copies of the master pedal sent to routed notes.
    uint16_t pedalChannels_ = 0;
    uint16_t mirroredPedals_ = 0;
    std::atomic<bool> live_{false};
    std::atomic<bool> nonRealtime_{false};
    std::atomic<bool> hasTail_{false};
    std::atomic<bool> parallelRender_{false};
    std::atomic<int32_t> lastTouched_{-1};
    std::atomic<int32_t> gestureBegin_{-1};
    std::atomic<int32_t> gestureEnd_{-1};
};

} // namespace nota::plugins::detail
