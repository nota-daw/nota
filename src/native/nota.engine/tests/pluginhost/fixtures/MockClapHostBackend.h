// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/IPluginHostBackend.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cstdint>
#include <cstdlib>
#include <memory>
#include <string>
#include <thread>
#include <utility>
#include <vector>

#if defined(__linux__) || defined(__FreeBSD__)
#include <X11/Xlib.h>
#endif

namespace nota::test {

/// CLAP-flavoured hosted instance mock: gain-only DSP, optional fake editor, optional counters.
class MockClapInstance final : public nota::plugins::IHostedPluginInstance {
  public:
    static inline std::array<nota::dsp::HostedMidiEvent, 32> received{};
    static inline size_t receivedCount = 0;
    static inline int32_t alive = 0;                 // instances in memory now
    static inline int32_t created = 0;               // and ever made
    static inline std::atomic<bool> stall{false};    // process() doesn't return while this is set
    static inline std::atomic<bool> stalling{false}; // a render is waiting in there
    struct EditorCounters {
        int32_t attachCount = 0;
        int32_t detachCount = 0;
        void* lastParentHandle = nullptr;
    };

    MockClapInstance(nota::plugins::PluginDescriptor d, bool withEditor = false, EditorCounters* counters = nullptr)
        : desc_(std::move(d)), withEditor_(withEditor), counters_(counters) {
        ++alive;
        ++created;
    }
    ~MockClapInstance() override { --alive; }
    MockClapInstance(const MockClapInstance&) = delete;
    MockClapInstance& operator=(const MockClapInstance&) = delete;

    std::string name() const override { return desc_.name; }
    std::string formatId() const override { return "CLAP"; }
    std::string identifier() const override { return desc_.identifier; }
    nota::plugins::PluginDescriptor descriptor() const override { return desc_; }
    bool isParallelRenderSafe() const override { return true; }
    int32_t minProcessChannels(int32_t) const override { return 0; }
    bool prepare(double sr, int32_t) override {
        sr_ = sr;
        return true;
    }
    void release() override {}
    bool configureBuses(bool) override { return true; }
    double sampleRate() const noexcept override { return sr_; }
    int32_t latencySamples() const override { return 12; }
    double tailSeconds() const override { return 0.0; }
    int32_t mainInputChannelCount() const override { return 2; }
    int32_t mainOutputChannelCount() const override { return 2; }
    int32_t totalInputChannelCount() const override { return 2; }
    int32_t totalOutputChannelCount() const override { return 2; }
    bool hasSidechain() const override { return false; }
    int32_t sidechainChannelOffset() const override { return -1; }
    int32_t sidechainChannelCount() const override { return 0; }

    void process(float* const* channels, int32_t numChannels, int32_t frames, const nota::dsp::HostedMidiEvent* midi,
        int32_t numMidi, const nota::dsp::TransportInfo*) override {
        while (stall.load()) {
            stalling.store(true);
            std::this_thread::yield();
        }
        if (midi != nullptr) {
            for (int32_t i = 0; i < numMidi; ++i) {
                if (receivedCount < received.size()) received[receivedCount++] = midi[i];
                if ((midi[i].data[0] & 0xF0u) == 0x90u && midi[i].data[2] > 0) sounding_ = true;
                else if ((midi[i].data[0] & 0xF0u) == 0x80u)
                    sounding_ = false;
            }
        }
        for (int32_t c = 0; c < std::min<int32_t>(2, numChannels); ++c) {
            if (channels[c] == nullptr) continue;
            for (int32_t i = 0; i < frames; ++i) {
                channels[c][i] = channels[c][i] * gain_ + (sounding_ ? 0.2f * gain_ : 0.0f);
            }
        }
    }

    int32_t paramCount() const override { return 1; }
    std::string paramId(int32_t i) const override { return i == 0 ? "clap-gain" : std::string{}; }
    std::string paramName(int32_t i) const override { return i == 0 ? "Gain" : std::string{}; }
    std::string paramText(int32_t) const override { return "linear"; }
    float paramDefault(int32_t) const override { return 0.5f; }
    float paramGet(int32_t) const override { return gain_; }
    void paramSet(int32_t, float v) override {
        gain_ = v;
        if (listener_) listener_->onParameterChanged(0, v);
    }
    int32_t paramIndexOfId(const std::string& id) const override { return id == "clap-gain" ? 0 : -1; }
    void setListener(nota::plugins::IHostedPluginListener* l) override { listener_ = l; }
    nota::plugins::IHostedPluginListener* listener() const noexcept override { return listener_; }

    std::vector<uint8_t> getState() const override {
        const auto* bytes = reinterpret_cast<const uint8_t*>(&gain_);
        return std::vector<uint8_t>(bytes, bytes + sizeof(gain_));
    }
    void setState(const uint8_t* data, int32_t size) override {
        if (data != nullptr && size == static_cast<int32_t>(sizeof(gain_))) {
            std::copy_n(data, sizeof(gain_), reinterpret_cast<uint8_t*>(&gain_));
        }
    }

    bool hasEditor() const override { return withEditor_; }
    bool preferredEditorSize(int32_t& width, int32_t& height) override {
        if (!withEditor_) return false;
        width = attached_ ? 360 : 280;
        height = attached_ ? 240 : 180;
        return true;
    }
    bool attachNativeEditor(void* nativeParentHandle, EditorResizeCallback) override {
        if (!withEditor_ || nativeParentHandle == nullptr) return false;
        attached_ = true;
        if (counters_ != nullptr) {
            counters_->attachCount += 1;
            counters_->lastParentHandle = nativeParentHandle;
        }
        return true;
    }
    void detachNativeEditor() override {
        if (!attached_) return;
        attached_ = false;
        if (counters_ != nullptr) counters_->detachCount += 1;
    }
    void idleEditor() override {}

  private:
    nota::plugins::PluginDescriptor desc_;
    double sr_ = 48000.0;
    float gain_ = 0.5f;
    bool sounding_ = false;
    bool withEditor_ = false;
    bool attached_ = false;
    EditorCounters* counters_ = nullptr;
    nota::plugins::IHostedPluginListener* listener_ = nullptr;
};

/// CLAP host backend mock handing out MockClapInstance objects.
class MockClapHostBackend final : public nota::plugins::IPluginHostBackend {
  public:
    explicit MockClapHostBackend(bool withEditor = false, MockClapInstance::EditorCounters* counters = nullptr) noexcept
        : withEditor_(withEditor), counters_(counters) {}

    nota::plugins::PluginFormatDescriptor descriptor() const override {
        return {nota::plugins::PluginFormatKind::Clap, "CLAP", "CLAP", false, true, true};
    }
    bool supports(const nota::plugins::PluginDescriptor& p) const override { return p.formatName == "CLAP"; }
    mutable int preparations = 0;
    bool latencyChanged = false;
    void prepareOnMainThread() const override { ++preparations; }
    bool serviceMainThread() override { return std::exchange(latencyChanged, false); }
    bool preloadBinary(const nota::plugins::PluginDescriptor&, std::string&) const override { return true; }
    std::unique_ptr<nota::plugins::IHostedPluginInstance> createInstance(
        const nota::plugins::PluginDescriptor& p, double sr, int32_t maxBlock, std::string*) const override {
        auto inst = std::make_unique<MockClapInstance>(p, withEditor_, counters_);
        inst->prepare(sr, maxBlock);
        return inst;
    }

  private:
    bool withEditor_ = false;
    MockClapInstance::EditorCounters* counters_ = nullptr;
};

/// True when a desktop display is available for native editor tests.
inline bool hasDesktopDisplay() noexcept {
#if defined(__APPLE__) || defined(_WIN32)
    return true;
#elif defined(__linux__) || defined(__FreeBSD__)
    const std::unique_ptr<Display, decltype(&XCloseDisplay)> display(XOpenDisplay(nullptr), XCloseDisplay);
    return display != nullptr;
#else
    return std::getenv("DISPLAY") != nullptr || std::getenv("WAYLAND_DISPLAY") != nullptr;
#endif
}

} // namespace nota::test
