// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "Lv2Model.h"
#include "backends/lv2/Lv2Editor.h"
#include "backends/lv2/Lv2Messages.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/IHostedPluginInstance.h"

#include <utility>
#include <cstddef>
#include <algorithm>
#include <lv2/atom/forge.h>
#include <lv2/options/options.h>

#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <mutex>
#include <semaphore>
#include <string>
#include <thread>
#include <vector>

namespace nota::plugins::detail::lv2 {

class Lv2PluginInstance;

// The owner thread polls weak registrations. A vanished instance leaves no callable target.
struct Lv2Service {
    const std::thread::id owner = std::this_thread::get_id();
    Lv2PluginInstance* target = nullptr;
};

struct Lv2Parameter {
    uint32_t port = 0;
    std::string symbol, name;
    // Bounds, choices and value are as the bundle declares them. The plug-in gets them times scale.
    float low = 0.0f, high = 1.0f, initial = 0.0f;
    std::vector<float> choices; // the only values an enumeration allows, ascending
    bool stepped = false, logarithmic = false, ofSampleRate = false;
    std::atomic<float> scale{1.0f}; // the sample rate for lv2:sampleRate ports
    std::atomic<float> value{0.0f};

    float settle(float declared) const; // the nearest value the port allows
    float fromNormalized(float normalized) const;
    float normalized(float declared) const;
    float plain() const { return value.load(std::memory_order_relaxed) * scale.load(std::memory_order_relaxed); }
    float fromPlain(float plainValue) const { return settle(plainValue / scale.load(std::memory_order_relaxed)); }
};

class Lv2PluginInstance final : public IHostedPluginInstance {
  public:
    explicit Lv2PluginInstance(plugins::PluginDescriptor descriptor);
    ~Lv2PluginInstance() override;

    bool init(double sampleRate, int32_t maxBlockSize, std::string& error);
    bool service();
    std::weak_ptr<Lv2Service> registration() const { return registration_; }

    std::string name() const override { return desc_.name; }
    std::string identifier() const override { return desc_.identifier; }
    std::string formatId() const override { return "LV2"; }
    plugins::PluginDescriptor descriptor() const override { return desc_; }
    bool isParallelRenderSafe() const override { return false; }
    int32_t minProcessChannels(int32_t) const override { return 0; }
    bool configureBuses(bool) override { return true; }
    bool prepare(double sampleRate, int32_t maxBlockSize) override;
    void release() override;
    bool ready() const noexcept override { return active_.load(); }
    void setNonRealtime(bool offline, bool) override { offline_.store(offline); }
    bool isNonRealtime() const noexcept override { return offline_.load(); }
    double sampleRate() const noexcept override { return rate_; }
    int32_t latencySamples() const override { return latency_.load(); }
    // LV2 declares no tail length, so a processor is never put to sleep.
    double tailSeconds() const override { return 1.0e12; }
    int32_t mainInputChannelCount() const override { return std::min<int32_t>(2, int32_t(ports_.audioIns)); }
    int32_t mainOutputChannelCount() const override { return std::min<int32_t>(2, int32_t(ports_.audioOuts)); }
    int32_t totalInputChannelCount() const override { return mainInputChannelCount(); }
    int32_t totalOutputChannelCount() const override { return mainOutputChannelCount(); }
    bool hasSidechain() const override { return false; }
    int32_t sidechainChannelOffset() const override { return -1; }
    int32_t sidechainChannelCount() const override { return 0; }

    void process(float* const* channels, int32_t numChannels, int32_t frames, const dsp::HostedMidiEvent* midiEvents,
        int32_t numMidiEvents, const dsp::TransportInfo* transport) override;

    int32_t paramCount() const override { return static_cast<int32_t>(params_.size()); }
    std::string paramId(int32_t) const override;
    std::string paramName(int32_t) const override;
    std::string paramText(int32_t) const override;
    float paramDefault(int32_t) const override;
    float paramGet(int32_t) const override;
    void paramSet(int32_t index, float normalizedValue) override;
    int32_t paramIndexOfId(const std::string& id) const override;
    void setListener(IHostedPluginListener* listener) override { listener_ = listener; }
    IHostedPluginListener* listener() const noexcept override { return listener_; }

    std::vector<uint8_t> getState() const override;
    bool tryGetState(std::vector<uint8_t>& out) const override;
    void setState(const uint8_t* data, int32_t size) override { restoreState(data, size); }
    bool restoreState(const uint8_t* data, int32_t size) override;

    bool hasEditor() const override { return editor_.available(); }
    bool preferredEditorSize(int32_t& w, int32_t& h) override { return editor_.size(w, h); }
    bool attachNativeEditor(void* parent, EditorResizeCallback onResize) override {
        return editor_.open(parent, std::move(onResize));
    }
    void detachNativeEditor() override { editor_.close(); }
    void idleEditor() override { editor_.idle(); }

    // For the editor.
    void* dspHandle() const noexcept { return instance_ ? lilv_instance_get_handle(instance_) : nullptr; }
    auto dspExtensionData() const noexcept {
        return instance_ ? lilv_instance_get_descriptor(instance_)->extension_data : nullptr;
    }
    LV2_Options_Option* options() noexcept { return options_.data(); }
    uint32_t portCount() const noexcept { return static_cast<uint32_t>(ports_.list.size()); }
    int32_t paramOfPort(uint32_t port) const;
    int32_t portIndex(const char* symbol) const;
    bool controlValue(uint32_t port, float& out) const;
    float normalizedFromPlain(int32_t index, float plain) const {
        const auto& p = *params_[size_t(index)];
        return p.normalized(p.fromPlain(plain));
    }

  private:
    // Control may wait for a running block. Render only tries once and never waits.
    struct ControlScope {
        explicit ControlScope(Lv2PluginInstance& s) : instance(s) {
            while (instance.busy_.test_and_set()) std::this_thread::yield();
        }
        ~ControlScope() { instance.busy_.clear(); }
        Lv2PluginInstance& instance;
    };

    void buildParameters();
    void applySampleRate();
    bool instantiate(std::string& error);
    void destroyInstance();
    void startWorker();
    void stopWorker();
    void doWork(const Message& request);
    LV2_Worker_Status schedule(uint32_t size, const void* data);
    void writeInputs(int32_t frames, const dsp::HostedMidiEvent*, int32_t, const dsp::TransportInfo*);
    bool captureState(std::vector<uint8_t>& out) const;
    void restorePorts(const LilvState* state, bool bundled);

    std::shared_ptr<Lv2Service> registration_ = std::make_shared<Lv2Service>();
    plugins::PluginDescriptor desc_;
    lv2model::World world_;
    const LilvPlugin* plugin_ = nullptr;
    lv2model::Ports ports_;
    std::vector<std::string> symbols_;
    std::vector<std::unique_ptr<Lv2Parameter>> params_;
    std::vector<int32_t> paramByPort_;
    IHostedPluginListener* listener_ = nullptr;
    Lv2Editor editor_{*this};

    LilvInstance* instance_ = nullptr;
    const LV2_Worker_Interface* worker_ = nullptr;
    std::vector<float> controls_;                   // one connected float per port
    std::unique_ptr<std::atomic<float>[]> outputs_; // ControlOut values after the last run, for the editor
    std::vector<std::vector<float>> audio_;         // audio and CV buffers, by port
    std::vector<std::vector<uint64_t>> atoms_;      // atom buffers, by port
    int32_t latencyPort_ = -1, freeWheelPort_ = -1, enabledPort_ = -1;
    int32_t midiPort_ = -1, positionPort_ = -1;

    double rate_ = 44100;
    int32_t maxFrames_ = 64;
    std::atomic_flag busy_{};
    std::atomic<bool> active_{false};
    std::atomic<bool> offline_{false};
    std::atomic<int32_t> latency_{0};
    int32_t reportedLatency_ = 0;
    bool notesLost_ = false;
    bool sentTransport_ = false;
    bool startedFromBundle_ = false; // the bundle's default port values are taken once, not at every rate change
    dsp::TransportInfo lastTransport_{};
    int64_t expectedFrame_ = 0;

    LV2_Atom_Forge forge_{};
    struct {
        LV2_URID atomChunk, atomSequence, atomFloat, atomInt, atomEventTransfer, midiEvent, position, frame, speed, bar,
            barBeat, beatUnit, beatsPerBar, beatsPerMinute, minBlock, maxBlock, nominalBlock, sequenceSize, sampleRate;
    } urid_{};

    // Feature storage must outlive the instance.
    LV2_Worker_Schedule scheduleFeature_{};
    int32_t optionMinBlock_ = 1, optionMaxBlock_ = 64, optionSequence_ = 0;
    float optionRate_ = 44100.0f;
    std::array<LV2_Options_Option, 6> options_{};
    std::array<LV2_Feature, 6> features_{};
    std::array<const LV2_Feature*, 7> featureList_{};

    std::thread thread_;
    std::counting_semaphore<> wake_{0};
    std::atomic<bool> quit_{false};
    std::recursive_mutex workMutex_; // a restore may schedule work that runs inline
    MessageQueue requests_, responses_;
    std::array<Message, 64> fromEditor_{}; // this block's editor messages, in arrival order
};

} // namespace nota::plugins::detail::lv2
