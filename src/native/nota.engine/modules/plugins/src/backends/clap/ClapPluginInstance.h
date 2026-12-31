// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "backends/clap/ClapEditor.h"
#include "backends/clap/ClapModule.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/SpscRingBuffer.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/IHostedPluginInstance.h"

#include <cstddef>
#include <clap/clap.h>

#include <array>
#include <atomic>
#include <cstdint>
#include <functional>
#include <memory>
#include <string>
#include <thread>
#include <utility>
#include <vector>

namespace nota::plugins::detail::clap {

class ClapPluginInstance;

// The owner thread polls weak registrations. A vanished instance leaves no callable target.
struct ClapService {
    const std::thread::id owner = std::this_thread::get_id();
    ClapPluginInstance* target = nullptr;
};

struct ClapParameter {
    clap_id id{};
    std::string name;
    double low{}, high{}, initial{};
    std::atomic<float> value{};
    std::atomic<bool> pending{};
    bool enabled = true;
    bool stepped = false;

    double plain(float v) const;
    float normalized(double v) const;
};

struct ParameterEdit {
    int32_t index;
    float value;
    uint16_t type;
};

class ClapPluginInstance final : public IHostedPluginInstance {
  public:
    explicit ClapPluginInstance(plugins::PluginDescriptor descriptor);
    ~ClapPluginInstance() override;
    bool init(std::shared_ptr<ClapModule> module, std::string& error);
    bool service();
    std::weak_ptr<ClapService> registration() const { return registration_; }

    std::string name() const override { return desc_.name; }
    std::string identifier() const override { return desc_.identifier; }
    std::string formatId() const override { return "CLAP"; }
    plugins::PluginDescriptor descriptor() const override { return desc_; }
    bool isParallelRenderSafe() const override { return false; }
    int32_t minProcessChannels(int32_t) const override { return 0; }
    bool configureBuses(bool) override { return true; }
    bool prepare(double sr, int32_t frames) override;
    void release() override;
    bool ready() const noexcept override { return active_.load(); }
    void setNonRealtime(bool offline, bool reprepare) override;
    bool isNonRealtime() const noexcept override { return offline_.load(std::memory_order_acquire); }
    double sampleRate() const noexcept override { return rate_; }
    int32_t latencySamples() const override { return latency_.load(); }
    double tailSeconds() const override { return tail_.load(); }
    int32_t mainInputChannelCount() const override { return static_cast<int32_t>(inputs_.main); }
    int32_t mainOutputChannelCount() const override { return static_cast<int32_t>(outputs_.main); }
    int32_t totalInputChannelCount() const override { return mainInputChannelCount(); }
    int32_t totalOutputChannelCount() const override { return mainOutputChannelCount(); }
    bool hasSidechain() const override { return false; }
    int32_t sidechainChannelOffset() const override { return -1; }
    int32_t sidechainChannelCount() const override { return 0; }

    void process(float* const* channels, int32_t numChannels, int32_t frames, const dsp::HostedMidiEvent* midiEvents,
        int32_t numMidiEvents, const dsp::TransportInfo* transport) override;

    int32_t paramCount() const override { return parameterCount_.load(std::memory_order_acquire); }
    std::string paramId(int32_t) const override;
    std::string paramName(int32_t) const override;
    std::string paramText(int32_t) const override;
    float paramDefault(int32_t) const override;
    float paramGet(int32_t) const override;
    void paramSet(int32_t index, float normalizedValue) override;
    int32_t paramIndexOfId(const std::string& id) const override;
    void setListener(IHostedPluginListener* listener) override { listener_ = listener; }
    IHostedPluginListener* listener() const noexcept override { return listener_; }

    bool tryGetState(std::vector<uint8_t>& out) const override;
    std::vector<uint8_t> getState() const override;
    void setState(const uint8_t* data, int32_t size) override { restoreState(data, size); }
    bool restoreState(const uint8_t* data, int32_t size) override;

    bool ownsEditorWindow() const noexcept override { return true; }
    bool hasEditor() const override { return editor_.available(); }
    bool openEditorWindow(std::function<void()> closed) override { return editor_.open(std::move(closed)); }
    bool preferredEditorSize(int32_t&, int32_t&) override { return false; }
    bool attachNativeEditor(void*, EditorResizeCallback) override { return false; }
    void detachNativeEditor() override { editor_.close(); }
    void idleEditor() override { editor_.tick(); }

  private:
    template <class T> const T* extension(const char* id) const {
        return static_cast<const T*>(plugin_->get_extension(plugin_.get(), id));
    }
    static ClapPluginInstance& from(const clap_host_t* host) {
        return *static_cast<ClapPluginInstance*>(host->host_data);
    }
    static const void* hostExtension(const clap_host_t*, const char*);
    inline static thread_local ClapPluginInstance* audioThread_ = nullptr;
    struct AudioThreadScope {
        ClapPluginInstance* prev = audioThread_;
        explicit AudioThreadScope(ClapPluginInstance* p) { audioThread_ = p; }
        ~AudioThreadScope() { audioThread_ = prev; }
    };

    // HostedProcessBuffer reads and writes parameters before entering process().
    // Include these short accesses when withdrawing a parameter table for a rescan.
    struct ParameterAccess {
        explicit ParameterAccess(const ClapPluginInstance& owner) : instance(owner) {
            instance.parameterReaders_.fetch_add(1);
        }
        ~ParameterAccess() { instance.parameterReaders_.fetch_sub(1); }
        const ClapPluginInstance& instance;
    };

    // Control may wait for a running block. Render only tries once and never waits.
    struct ControlScope {
        explicit ControlScope(ClapPluginInstance& s) : instance(s) {
            instance.suspended_.store(true);
            while (instance.busy_.test_and_set()) std::this_thread::yield();
            while (instance.parameterReaders_.load() != 0) std::this_thread::yield();
        }
        ~ControlScope() {
            instance.busy_.clear();
            instance.suspended_.store(false);
        }
        ClapPluginInstance& instance;
    };

    bool activate();
    void deactivate();
    void readTiming();
    void scanParams();
    void refreshValues();
    void beginEvents();
    void flushParams();
    void addNotes(const dsp::HostedMidiEvent*, int32_t);
    bool receive(const clap_event_header_t*);
    ClapParameter* param(int32_t i) const {
        return i >= 0 && i < paramCount() ? params_[static_cast<size_t>(i)].get() : nullptr;
    }

    std::shared_ptr<ClapService> registration_ = std::make_shared<ClapService>();
    plugins::PluginDescriptor desc_;
    std::shared_ptr<ClapModule> module_;
    clap_host_t host_{};
    ClapEditor editor_;
    ClapPlugin plugin_;
    IHostedPluginListener* listener_ = nullptr;
    std::atomic_flag busy_{};
    std::atomic<bool> suspended_{false};
    std::atomic<bool> active_{false};
    std::atomic<bool> restartRequested_{false};
    std::atomic<bool> processRequested_{false};
    std::atomic<bool> callbackRequested_{false};
    std::atomic<bool> flushRequested_{false};
    std::atomic<bool> rescanRequested_{false};
    std::atomic<bool> timingChanged_{false};
    std::atomic<bool> failed_{false};
    std::atomic<bool> wakePending_{false};
    std::atomic<uint64_t> renderedBlocks_{0};
    uint64_t servicedBlocks_ = 0;
    bool started_ = false;
    std::atomic<bool> offline_{false};
    bool sleeping_ = false;
    bool hadTransport_ = false;
    dsp::TransportInfo lastTransport_{};
    // Only the render thread touches this queue, including while control owns the instance.
    static constexpr int32_t maxNotes = 4096;
    // A block can release a full pedal backlog as well as delivering its own notes.
    static constexpr size_t noteCapacity = 2 * maxNotes;
    std::array<dsp::HostedMidiEvent, maxNotes> deferred_{};
    int32_t deferredCount_ = 0;
    std::array<bool, 16> sustain_{};
    std::array<std::array<uint8_t, 128>, 16> held_{};
    int32_t heldCount_ = 0;
    void releasePedal(int16_t channel, uint32_t offset);
    std::atomic<int32_t> latency_{};
    std::atomic<double> tail_{};
    double rate_ = 44100;
    int32_t maxFrames_ = 64;
    int64_t steady_ = 0;
    ClapPorts inputs_, outputs_;
    int16_t port_ = -1;
    bool midi_ = false;
    struct PortBuffers {
        std::array<clap_audio_buffer_t, 64> buses{};
        std::array<float*, 64> ptrs{};
        std::vector<float> data;
        void allocate(const ClapPorts&, int32_t);
    } in_, out_;
    const clap_plugin_params_t* controls_ = nullptr;
    std::atomic<int32_t> parameterCount_{0};
    mutable std::atomic<uint32_t> parameterReaders_{0};
    std::vector<std::unique_ptr<ClapParameter>> params_;
    std::vector<std::pair<clap_id, int32_t>> byId_;
    std::atomic<bool> dirty_{};
    dsp::SpscRingBuffer<ParameterEdit, 2048> edits_;
    union InputEvent {
        clap_event_header_t header;
        clap_event_note_t note;
        clap_event_midi_t midi;
        clap_event_param_value_t param;
    };
    std::vector<InputEvent> events_;
    uint32_t used_ = 0, frames_ = 0;
    clap_input_events_t incoming_{};
    clap_output_events_t outgoing_{};
};

} // namespace nota::plugins::detail::clap
