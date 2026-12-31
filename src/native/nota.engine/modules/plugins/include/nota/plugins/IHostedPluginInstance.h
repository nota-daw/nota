// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// IHostedPluginInstance — SDK-agnostic runtime interface for a loaded third-party plug-in.

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/Export.h"

#include <cstdint>
#include <functional>
#include <string>
#include <vector>

namespace nota::plugins {

class NOTA_PLUGINS_API IHostedPluginListener {
  public:
    virtual ~IHostedPluginListener();
    virtual void onParameterChanged(int32_t index, float normalizedValue) = 0;
    virtual void onGestureBegin(int32_t index) = 0;
    virtual void onGestureEnd(int32_t index) = 0;
    virtual void onProcessRequested() {}
    virtual void onEditorRequested() {}
    virtual void onTimingChanged() {}
    virtual void onParametersChanged(int32_t /*count*/) {}
};

class NOTA_PLUGINS_API IHostedPluginInstance {
  public:
    using EditorResizeCallback = std::function<void(int32_t width, int32_t height)>;

    virtual ~IHostedPluginInstance();

    [[nodiscard]] virtual std::string name() const = 0;
    [[nodiscard]] virtual std::string formatId() const = 0;
    [[nodiscard]] virtual std::string identifier() const = 0;
    [[nodiscard]] virtual plugins::PluginDescriptor descriptor() const = 0;

    [[nodiscard]] virtual bool isParallelRenderSafe() const = 0;
    [[nodiscard]] virtual int32_t minProcessChannels(int32_t noAllocChans) const = 0;

    virtual bool prepare(double sampleRate, int32_t maxBlockSize) = 0;
    virtual void release() = 0;
    [[nodiscard]] virtual bool ready() const noexcept { return true; }
    virtual bool configureBuses(bool wantSidechain) = 0;
    virtual void setNonRealtime(bool nonRealtime, bool reprepare = true) {
        (void)nonRealtime;
        (void)reprepare;
    }
    [[nodiscard]] virtual bool isNonRealtime() const noexcept { return false; }

    [[nodiscard]] virtual double sampleRate() const noexcept = 0;
    [[nodiscard]] virtual int32_t latencySamples() const = 0;
    [[nodiscard]] virtual double tailSeconds() const = 0;
    [[nodiscard]] virtual int32_t mainInputChannelCount() const = 0;
    [[nodiscard]] virtual int32_t mainOutputChannelCount() const = 0;
    [[nodiscard]] virtual int32_t totalInputChannelCount() const = 0;
    [[nodiscard]] virtual int32_t totalOutputChannelCount() const = 0;
    [[nodiscard]] virtual bool hasSidechain() const = 0;
    [[nodiscard]] virtual int32_t sidechainChannelOffset() const = 0;
    [[nodiscard]] virtual int32_t sidechainChannelCount() const = 0;

    /// Real-time audio/MIDI processing entry point (AR-6: no heap allocation or blocking).
    virtual void process(float* const* channels, int32_t numChannels, int32_t frames,
        const dsp::HostedMidiEvent* midiEvents, int32_t numMidiEvents, const dsp::TransportInfo* transport) = 0;

    [[nodiscard]] virtual int32_t paramCount() const = 0;
    [[nodiscard]] virtual std::string paramId(int32_t index) const = 0;
    [[nodiscard]] virtual std::string paramName(int32_t index) const = 0;
    [[nodiscard]] virtual std::string paramText(int32_t index) const = 0;
    [[nodiscard]] virtual float paramDefault(int32_t index) const = 0;
    [[nodiscard]] virtual float paramGet(int32_t index) const = 0;
    virtual void paramSet(int32_t index, float normalizedValue) = 0;
    [[nodiscard]] virtual int32_t paramIndexOfId(const std::string& id) const = 0;
    virtual void setListener(IHostedPluginListener* listener) = 0;
    [[nodiscard]] virtual IHostedPluginListener* listener() const noexcept { return nullptr; }

    /// Editor-initiated parameter edit & gesture helpers (notifies host for automation, MIDI learn & wake).
    virtual void paramEditFromEditor(int32_t index, float normalizedValue) {
        paramSet(index, normalizedValue);
        if (auto* l = listener()) l->onParameterChanged(index, paramGet(index));
    }
    virtual void beginParamGesture(int32_t index) {
        if (auto* l = listener()) l->onGestureBegin(index);
    }
    virtual void endParamGesture(int32_t index) {
        if (auto* l = listener()) l->onGestureEnd(index);
    }

    [[nodiscard]] virtual std::vector<uint8_t> getState() const = 0;
    // A plug-in without state support succeeds with an empty blob.
    [[nodiscard]] virtual bool tryGetState(std::vector<uint8_t>& out) const {
        out = getState();
        return true;
    }
    virtual void setState(const uint8_t* data, int32_t size) = 0;

    virtual bool restoreState(const uint8_t* data, int32_t size) {
        setState(data, size);
        return true;
    }
    // A backend may own a native top-level editor independently of the shared window.
    virtual bool ownsEditorWindow() const noexcept { return false; }
    virtual bool openEditorWindow(std::function<void()> /*closed*/) { return false; }
    [[nodiscard]] virtual bool hasEditor() const = 0;
    virtual bool preferredEditorSize(int32_t& width, int32_t& height) = 0;
    virtual bool attachNativeEditor(void* nativeParentHandle, EditorResizeCallback onResize) = 0;
    virtual void detachNativeEditor() = 0;
    virtual void idleEditor() = 0;
    virtual void updateAudioWorkgroup(void* osWorkgroup) { (void)osWorkgroup; }

    /// Optional internal hook for JUCE-backed instances; returns nullptr for non-JUCE backends.
    [[nodiscard]] virtual void* nativeJuceInstance() { return nullptr; }
};

} // namespace nota::plugins
