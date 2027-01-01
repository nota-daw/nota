// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/plugins/PluginDescriptor.h"
#include "backends/juce/JuceHostBackend.h"

#include "hosting/MacBridges.h"
#include "hosting/NotaPlayHead.h"
#include "hosting/SharedEditorGui.h"
#include "nota/core/DynamicModule.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/IPluginHostBackend.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <juce_audio_processors/juce_audio_processors.h>

#include <algorithm>
#include <array>
#include <atomic>
#include <chrono>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <memory>
#include <mutex>
#include <string>
#include <thread>
#include <utility>
#include <vector>

namespace nota::plugins::detail {
namespace {

constexpr int kJuceMaxChans = 64;

std::atomic<void*> g_workgroup{nullptr};
std::atomic<uint32_t> g_workgroupGen{1};

void setJuceAudioWorkgroup(void* osWorkgroup) {
#if defined(__APPLE__)
    mac::retainWorkgroup(osWorkgroup);
    g_workgroup.store(osWorkgroup, std::memory_order_release);
    g_workgroupGen.fetch_add(1, std::memory_order_release);
#else
    (void)osWorkgroup;
#endif
}

class JuceWorkgroupLink final {
  public:
    JuceWorkgroupLink() = default;
    JuceWorkgroupLink(const JuceWorkgroupLink&) = delete;
    JuceWorkgroupLink& operator=(const JuceWorkgroupLink&) = delete;
    ~JuceWorkgroupLink() {
#if defined(__APPLE__)
        mac::releaseWorkgroupObserver(observer_);
#endif
    }

    void bind(juce::AudioPluginInstance& p) {
#if defined(__APPLE__)
        if (observer_ != nullptr) {
            mac::releaseWorkgroupObserver(observer_);
            observer_ = nullptr;
        }
        seen_ = 0;
        const auto* client = p.getAudioUnitClient();
        if (client == nullptr) return;
        observer_ = mac::copyAuWorkgroupObserver(static_cast<void*>(client->getAudioUnitHandle()));
#else
        (void)p;
#endif
    }

    void update() {
#if defined(__APPLE__)
        if (observer_ == nullptr) return;
        const uint32_t gen = g_workgroupGen.load(std::memory_order_acquire);
        if (gen == seen_) return;
        seen_ = gen;
        mac::invokeWorkgroupObserver(observer_, g_workgroup.load(std::memory_order_acquire));
#endif
    }

  private:
    void* observer_ = nullptr;
    uint32_t seen_ = 0;
};

juce::AudioPluginFormatManager& sharedJuceFormatManager() {
    static juce::AudioPluginFormatManager fm;
    static std::once_flag once;
    std::call_once(once, [] { juce::addDefaultFormatsToManager(fm); });
    return fm;
}

void enableEveryBus(juce::AudioPluginInstance& p) {
    if (p.enableAllBuses()) return;
    for (const bool isInput : {true, false}) {
        for (int i = 1; i < p.getBusCount(isInput); ++i) {
            if (auto* bus = p.getBus(isInput, i); bus != nullptr && !bus->isEnabled()) bus->enable(true);
        }
    }
}

void logBuses(const juce::AudioPluginInstance& p) {
    static const bool dbg = std::getenv("NOTA_DEBUG_PLUGIN_BUSES") != nullptr;
    if (!dbg) return;
    for (const bool isInput : {true, false}) {
        for (int i = 0; i < p.getBusCount(isInput); ++i) {
            if (auto* bus = p.getBus(isInput, i)) {
                std::fprintf(stderr, "[nota buses] %s %s %d '%s' chans=%d enabled=%d\n", p.getName().toRawUTF8(),
                    isInput ? "in" : "out", i, bus->getName().toRawUTF8(), bus->getLastEnabledLayout().size(),
                    static_cast<int>(bus->isEnabled()));
            }
        }
    }
}

plugins::PluginDescriptor descriptorFromJuce(const juce::PluginDescription& src) {
    plugins::PluginDescriptor out;
    out.identifier = src.createIdentifierString().toStdString();
    out.name = src.name.toStdString();
    out.descriptiveName = src.descriptiveName.toStdString();
    out.formatName = src.pluginFormatName.toStdString();
    out.format = plugins::pluginFormatKindFromId(out.formatName);
    out.category = src.category.toStdString();
    out.manufacturerName = src.manufacturerName.toStdString();
    out.version = src.version.toStdString();
    out.fileOrIdentifier = src.fileOrIdentifier.toStdString();
    if (auto xml = src.createXml()) out.serializedXml = xml->toString().toStdString();
    out.uniqueId = src.uniqueId;
    out.deprecatedUid = src.deprecatedUid;
    out.isInstrument = src.isInstrument;
    out.numInputChannels = src.numInputChannels;
    out.numOutputChannels = src.numOutputChannels;
    out.hasSharedContainer = src.hasSharedContainer;
    out.hasAra = src.hasARAExtension;
    return out;
}

class JuceHostedPluginInstance final : public IHostedPluginInstance, private juce::AudioProcessorListener {
  public:
    JuceHostedPluginInstance(
        std::unique_ptr<juce::AudioPluginInstance> instance, const plugins::PluginDescriptor& requestedDesc)
        : plugin_(std::move(instance)), desc_(requestedDesc) {
        if (desc_.identifier.empty() && plugin_) desc_ = descriptorFromJuce(plugin_->getPluginDescription());
        if (plugin_) plugin_->addListener(this);
        midi_.ensureSize(65536);
    }

    ~JuceHostedPluginInstance() override {
        if (plugin_) {
            plugin_->removeListener(this);
            plugin_->setPlayHead(nullptr);
        }
    }

    std::string name() const override { return plugin_ ? plugin_->getName().toStdString() : desc_.name; }
    std::string formatId() const override {
        return plugin_ ? plugin_->getPluginDescription().pluginFormatName.toStdString() : desc_.formatName;
    }
    std::string identifier() const override {
        return plugin_ ? plugin_->getPluginDescription().createIdentifierString().toStdString() : desc_.identifier;
    }
    plugins::PluginDescriptor descriptor() const override {
        return !desc_.identifier.empty()
                   ? desc_
                   : (plugin_ ? descriptorFromJuce(plugin_->getPluginDescription()) : plugins::PluginDescriptor{});
    }

    bool isParallelRenderSafe() const override {
        if (!plugin_) return false;
        const auto desc = plugin_->getPluginDescription();
        if (desc.pluginFormatName == "VST3") return true;
        if (desc.pluginFormatName != "AudioUnit") return false;
        static const bool serialAu = [] {
            const char* v = std::getenv("NOTA_SERIAL_AUDIOUNIT");
            return v != nullptr && v[0] == '1';
        }();
        if (serialAu) return false;
        const juce::String& id = desc.fileOrIdentifier;
        const juce::String& pluginName = desc.name;
        if (id.containsIgnoreCase("AUNetSend") || id.containsIgnoreCase("AUNetReceive") ||
            id.containsIgnoreCase("AURoundTripAAC") || pluginName.containsIgnoreCase("AUNetSend") ||
            pluginName.containsIgnoreCase("AUNetReceive") || pluginName.containsIgnoreCase("AURoundTripAAC")) {
            return false;
        }
        return true;
    }

    int32_t minProcessChannels(int32_t noAllocChans) const override {
        if (!plugin_) return 0;
        return plugin_->getPluginDescription().pluginFormatName == "VST3" ? noAllocChans : 0;
    }

    bool configureBuses(bool wantSidechain) override {
        if (!plugin_) return false;
        hasSidechain_ = false;
        scChanOffset_ = -1;
        scNumChans_ = 0;

        if (wantSidechain && plugin_->getBusCount(true) >= 2) {
            auto layout = plugin_->getBusesLayout();
            if (plugin_->getBusCount(true) > 0) layout.inputBuses.getReference(0) = juce::AudioChannelSet::stereo();
            if (plugin_->getBusCount(false) > 0) layout.outputBuses.getReference(0) = juce::AudioChannelSet::stereo();
            layout.inputBuses.getReference(1) = juce::AudioChannelSet::stereo();
            if (plugin_->setBusesLayout(layout)) {
                hasSidechain_ = true;
            } else {
                layout.inputBuses.getReference(1) = juce::AudioChannelSet::mono();
                if (plugin_->setBusesLayout(layout)) hasSidechain_ = true;
            }
        }
        if (!hasSidechain_) {
            if (plugin_->getBusCount(true) > 0)
                plugin_->setChannelLayoutOfBus(true, 0, juce::AudioChannelSet::stereo());
            if (plugin_->getBusCount(false) > 0) {
                plugin_->setChannelLayoutOfBus(false, 0, juce::AudioChannelSet::stereo());
            }
        }
        enableEveryBus(*plugin_);
        logBuses(*plugin_);
        return true;
    }

    bool prepare(double sampleRate, int32_t maxBlockSize) override {
        if (!plugin_) return false;
        sampleRate_ = sampleRate;
        maxBlockSize_ = maxBlockSize;
        // JUCE's VST3 prepareToPlay skips setupProcessing when active at the same rate/block,
        // so release first whenever realtime/offline mode changed.
        if (prepared_ && preparedNonRealtime_ != nonRealtime_) {
            plugin_->releaseResources();
            prepared_ = false;
        }
        applyNonRealtimeFlag();
        // Call prepareToPlay before setRateAndBufferSizeDetails: JUCE's VST3 wrapper skips
        // setupProcessing when getSampleRate() already matches the requested rate.
        plugin_->prepareToPlay(sampleRate, maxBlockSize);
        plugin_->setRateAndBufferSizeDetails(sampleRate, maxBlockSize);
        plugin_->setPlayHead(&playHead_);
        workgroup_.bind(*plugin_);
        midi_.ensureSize(65536);
        if (hasSidechain_ && plugin_->getBus(true, 1) != nullptr) {
            scChanOffset_ = plugin_->getChannelIndexInProcessBlockBuffer(true, 1, 0);
            scNumChans_ = plugin_->getBus(true, 1)->getNumberOfChannels();
        }
        prepared_ = true;
        preparedNonRealtime_ = nonRealtime_;
        return true;
    }

    void release() override {
        if (plugin_) plugin_->releaseResources();
        prepared_ = false;
    }

    void setNonRealtime(bool nonRealtime, bool reprepare = true) override {
        if (!plugin_ || nonRealtime_ == nonRealtime) return;
        nonRealtime_ = nonRealtime;
        if (!reprepare || !prepared_) {
            applyNonRealtimeFlag();
            return;
        }
        prepare(sampleRate_, maxBlockSize_);
    }

    bool isNonRealtime() const noexcept override { return nonRealtime_; }

    double sampleRate() const noexcept override { return plugin_ ? plugin_->getSampleRate() : sampleRate_; }
    int32_t latencySamples() const override { return plugin_ ? plugin_->getLatencySamples() : 0; }
    double tailSeconds() const override { return plugin_ ? plugin_->getTailLengthSeconds() : 0.0; }
    int32_t mainInputChannelCount() const override {
        return plugin_ && plugin_->getBusCount(true) > 0 ? plugin_->getChannelCountOfBus(true, 0) : 0;
    }
    int32_t mainOutputChannelCount() const override {
        return plugin_ && plugin_->getBusCount(false) > 0 ? plugin_->getChannelCountOfBus(false, 0) : 0;
    }
    int32_t totalInputChannelCount() const override { return plugin_ ? plugin_->getTotalNumInputChannels() : 0; }
    int32_t totalOutputChannelCount() const override { return plugin_ ? plugin_->getTotalNumOutputChannels() : 0; }
    bool hasSidechain() const override { return hasSidechain_; }
    int32_t sidechainChannelOffset() const override { return scChanOffset_; }
    int32_t sidechainChannelCount() const override { return scNumChans_; }

    void process(float* const* channels, int32_t numChannels, int32_t frames, const dsp::HostedMidiEvent* midiEvents,
        int32_t numMidiEvents, const dsp::TransportInfo* transport) override {
        if (!plugin_ || channels == nullptr || frames <= 0) return;
        const int nc = std::clamp(numChannels, 0, kJuceMaxChans);
        for (int i = 0; i < nc; ++i) ptrs_[static_cast<size_t>(i)] = channels[i];
        juce::AudioBuffer<float> block(ptrs_.data(), nc, frames);

        midi_.clear();
        if (midiEvents != nullptr && numMidiEvents > 0) {
            for (int32_t i = 0; i < numMidiEvents; ++i) {
                const auto& ev = midiEvents[i];
                if (ev.numBytes > 0) midi_.addEvent(ev.data, static_cast<int>(ev.numBytes), ev.samplePosition);
            }
        }
        if (transport != nullptr) playHead_.info = *transport;
        workgroup_.update();
        rendering_.store(true, std::memory_order_seq_cst);
        const uint32_t edits = edits_.load(std::memory_order_seq_cst);
        plugin_->processBlock(block, midi_);
        delivered_.store(edits, std::memory_order_seq_cst);
        lastRenderNs_.store(steadyNowNs(), std::memory_order_relaxed);
        rendering_.store(false, std::memory_order_release);
    }

    int32_t paramCount() const override { return plugin_ ? plugin_->getParameters().size() : 0; }

    std::string paramId(int32_t index) const override {
        if (!plugin_) return {};
        if (auto* hp = plugin_->getHostedParameter(index)) return hp->getParameterID().toStdString();
        return {};
    }

    std::string paramName(int32_t index) const override {
        if (!plugin_) return {};
        const auto& params = plugin_->getParameters();
        if (index < 0 || index >= params.size() || params[index] == nullptr) return {};
        return params[index]->getName(64).toStdString();
    }

    std::string paramText(int32_t index) const override {
        if (!plugin_) return {};
        const auto& params = plugin_->getParameters();
        if (index < 0 || index >= params.size() || params[index] == nullptr) return {};
        auto* prm = params[index];
        juce::String text = prm->getCurrentValueAsText().trim();
        const juce::String unit = prm->getLabel().trim();
        if (text.isNotEmpty() && unit.isNotEmpty() && !text.endsWithIgnoreCase(unit)) text << " " << unit;
        return text.toStdString();
    }

    float paramDefault(int32_t index) const override {
        if (!plugin_) return 0.0f;
        const auto& params = plugin_->getParameters();
        if (index < 0 || index >= params.size() || params[index] == nullptr) return 0.0f;
        return params[index]->getDefaultValue();
    }

    float paramGet(int32_t index) const override {
        if (!plugin_) return 0.0f;
        const auto& params = plugin_->getParameters();
        if (index < 0 || index >= params.size() || params[index] == nullptr) return 0.0f;
        return params[index]->getValue();
    }

    void paramSet(int32_t index, float normalizedValue) override {
        if (!plugin_) return;
        const auto& params = plugin_->getParameters();
        if (index < 0 || index >= params.size() || params[index] == nullptr) return;
        params[index]->setValue(std::clamp(normalizedValue, 0.0f, 1.0f));
        edits_.fetch_add(1, std::memory_order_seq_cst);
    }

    int32_t paramIndexOfId(const std::string& id) const override {
        if (!plugin_) return -1;
        const juce::String want(juce::String::fromUTF8(id.c_str()));
        const int n = plugin_->getParameters().size();
        for (int i = 0; i < n; ++i) {
            if (auto* hp = plugin_->getHostedParameter(i); hp != nullptr && hp->getParameterID() == want) return i;
        }
        return -1;
    }

    void setListener(IHostedPluginListener* listener) override { listener_.store(listener, std::memory_order_release); }
    IHostedPluginListener* listener() const noexcept override { return listener_.load(std::memory_order_acquire); }

    void paramEditFromEditor(int32_t index, float normalizedValue) override {
        if (!plugin_) return;
        const auto& params = plugin_->getParameters();
        if (index < 0 || index >= params.size() || params[index] == nullptr) return;
        params[index]->setValueNotifyingHost(std::clamp(normalizedValue, 0.0f, 1.0f));
        edits_.fetch_add(1, std::memory_order_seq_cst);
    }
    void beginParamGesture(int32_t index) override {
        if (!plugin_) return;
        const auto& params = plugin_->getParameters();
        if (index >= 0 && index < params.size() && params[index] != nullptr) params[index]->beginChangeGesture();
    }
    void endParamGesture(int32_t index) override {
        if (!plugin_) return;
        const auto& params = plugin_->getParameters();
        if (index >= 0 && index < params.size() && params[index] != nullptr) params[index]->endChangeGesture();
    }

    std::vector<uint8_t> getState() const override {
        if (!plugin_) return {};
        deliverPendingEdits();
        juce::MemoryBlock mb;
        plugin_->getStateInformation(mb);
        const auto* bytes = static_cast<const uint8_t*>(mb.getData());
        return std::vector<uint8_t>(bytes, bytes + mb.getSize());
    }

    void setState(const uint8_t* data, int32_t size) override {
        if (plugin_ && data != nullptr && size > 0) plugin_->setStateInformation(data, size);
    }

    bool hasEditor() const override { return plugin_ != nullptr && plugin_->hasEditor(); }
    bool preferredEditorSize(int32_t&, int32_t&) override { return false; }
    bool attachNativeEditor(void*, EditorResizeCallback) override { return false; }
    void detachNativeEditor() override {}
    void idleEditor() override {}
    void updateAudioWorkgroup(void* osWorkgroup) override { setJuceAudioWorkgroup(osWorkgroup); }
    void* nativeJuceInstance() override { return plugin_.get(); }

  private:
    // A VST3 processor gets a parameter edit with its next block, and its state holds the old value
    // until then. A plug-in on a stopped track gets no blocks (#1579), so it is given a short silent
    // one here. While it does render, its own next block brings the edit: a block from this thread
    // would be a gap in the sound. JUCE's process lock keeps the two apart.
    void deliverPendingEdits() const {
        constexpr int64_t kRestNs = 250'000'000;
        constexpr int64_t kWaitNs = 100'000'000;
        constexpr int32_t kFrames = 64;
        const uint32_t edits = edits_.load(std::memory_order_seq_cst);
        // The counter wraps, so compare the distance.
        const auto waiting = [this, edits] {
            return static_cast<int32_t>(edits - delivered_.load(std::memory_order_seq_cst)) > 0;
        };
        if (!prepared_ || !waiting()) return;
        if (plugin_->getPluginDescription().pluginFormatName != "VST3") return;
        const auto busy = [this] { return rendering_.load(std::memory_order_seq_cst); };
        if (busy() || steadyNowNs() - lastRenderNs_.load(std::memory_order_relaxed) < kRestNs) {
            const int64_t until = steadyNowNs() + kWaitNs;
            while (waiting() && steadyNowNs() < until) std::this_thread::sleep_for(std::chrono::milliseconds(1));
            // Delivered, or a call that does not return: this thread must not wait for it.
            if (busy() || !waiting()) return;
        }
        juce::AudioBuffer<float> silence(
            std::max(plugin_->getTotalNumInputChannels(), plugin_->getTotalNumOutputChannels()),
            std::clamp(maxBlockSize_, 1, kFrames));
        silence.clear();
        juce::MidiBuffer noMidi;
        plugin_->processBlock(silence, noMidi);
        delivered_.store(edits, std::memory_order_seq_cst);
    }

    static int64_t steadyNowNs() noexcept {
        return std::chrono::duration_cast<std::chrono::nanoseconds>(std::chrono::steady_clock::now().time_since_epoch())
            .count();
    }

    void applyNonRealtimeFlag() {
        if (!plugin_) return;
        plugin_->setNonRealtime(nonRealtime_);
#if defined(__APPLE__)
        if (const auto* client = plugin_->getAudioUnitClient()) {
            mac::setAuOfflineRender(static_cast<void*>(client->getAudioUnitHandle()), nonRealtime_);
        }
#endif
    }

    void audioProcessorParameterChanged(juce::AudioProcessor*, int index, float value) override {
        edits_.fetch_add(1, std::memory_order_seq_cst); // an edit in the plug-in's own editor comes this way alone
        if (auto* l = listener_.load(std::memory_order_acquire)) l->onParameterChanged(index, value);
    }
    void audioProcessorParameterChangeGestureBegin(juce::AudioProcessor*, int index) override {
        if (auto* l = listener_.load(std::memory_order_acquire)) l->onGestureBegin(index);
    }
    void audioProcessorParameterChangeGestureEnd(juce::AudioProcessor*, int index) override {
        if (auto* l = listener_.load(std::memory_order_acquire)) l->onGestureEnd(index);
    }
    void audioProcessorChanged(juce::AudioProcessor*, const ChangeDetails&) override {}

    std::unique_ptr<juce::AudioPluginInstance> plugin_;
    plugins::PluginDescriptor desc_;
    NotaPlayHead playHead_;
    JuceWorkgroupLink workgroup_;
    juce::MidiBuffer midi_;
    std::array<float*, kJuceMaxChans> ptrs_{};
    double sampleRate_ = 44100.0;
    int32_t maxBlockSize_ = 512;
    bool prepared_ = false;
    bool nonRealtime_ = false;
    bool preparedNonRealtime_ = false;
    bool hasSidechain_ = false;
    int scChanOffset_ = -1;
    int scNumChans_ = 0;
    // Parameter edits made, and how many of them a finished block has brought to the processor.
    std::atomic<uint32_t> edits_{0};
    mutable std::atomic<uint32_t> delivered_{0};
    std::atomic<bool> rendering_{false};
    std::atomic<int64_t> lastRenderNs_{0};
    std::atomic<IHostedPluginListener*> listener_{nullptr};
};

class JuceHostBackend final : public IPluginHostBackend {
  public:
    explicit JuceHostBackend(plugins::PluginFormatDescriptor desc) : desc_(std::move(desc)) {}

    plugins::PluginFormatDescriptor descriptor() const override { return desc_; }

    bool supports(const plugins::PluginDescriptor& plugin) const override {
        return plugin.formatName == desc_.id ||
               (desc_.kind != plugins::PluginFormatKind::Unknown && plugin.format == desc_.kind);
    }

    void prepareOnMainThread() const override { prepareSharedEditor(); }
    void updateAudioWorkgroup(void* workgroup) override {
        if (desc_.kind == plugins::PluginFormatKind::AudioUnit) setJuceAudioWorkgroup(workgroup);
    }

    bool preloadBinary(const plugins::PluginDescriptor& plugin, std::string& error) const override {
        if (desc_.id == "VST3") { return core::DynamicModule::preload(plugin.fileOrIdentifier, true, error); }
        // Opening an AU even briefly can initialize main-thread-only UI services.
        // Leave its first instantiation to createInstance on the message thread.
        return true;
    }

    std::unique_ptr<IHostedPluginInstance> createInstance(const plugins::PluginDescriptor& plugin, double sampleRate,
        int32_t maxBlockSize, std::string* error) const override {
        juce::PluginDescription juceDesc;
        if (!juceDescriptionFromDescriptor(plugin, &juceDesc)) {
            if (error != nullptr) *error = "invalid plug-in descriptor";
            return nullptr;
        }
        juce::String err;
        auto inst = sharedJuceFormatManager().createPluginInstance(juceDesc, sampleRate, maxBlockSize, err);
        if (!inst) {
            std::fprintf(stderr, "[nota plugin] could not load '%s' (%s, %s): %s\n", juceDesc.name.toRawUTF8(),
                juceDesc.pluginFormatName.toRawUTF8(), juceDesc.fileOrIdentifier.toRawUTF8(),
                err.isNotEmpty() ? err.toRawUTF8() : "no reason given");
            if (error != nullptr) *error = err.toStdString();
            return nullptr;
        }
        return std::make_unique<JuceHostedPluginInstance>(std::move(inst), plugin);
    }

  private:
    plugins::PluginFormatDescriptor desc_;
};

} // namespace

bool juceDescriptionFromDescriptor(const plugins::PluginDescriptor& pd, void* outJucePluginDescription) {
    if (outJucePluginDescription == nullptr) return false;
    auto& out = *static_cast<juce::PluginDescription*>(outJucePluginDescription);
    if (!pd.serializedXml.empty()) {
        if (auto xml = juce::parseXML(juce::String::fromUTF8(pd.serializedXml.c_str()))) {
            if (out.loadFromXml(*xml)) return true;
        }
    }
    out = juce::PluginDescription{};
    out.name = juce::String::fromUTF8(pd.name.c_str());
    out.descriptiveName = juce::String::fromUTF8(pd.descriptiveName.c_str());
    out.pluginFormatName = juce::String::fromUTF8(pd.formatName.c_str());
    out.category = juce::String::fromUTF8(pd.category.c_str());
    out.manufacturerName = juce::String::fromUTF8(pd.manufacturerName.c_str());
    out.version = juce::String::fromUTF8(pd.version.c_str());
    out.fileOrIdentifier = juce::String::fromUTF8(pd.fileOrIdentifier.c_str());
    out.uniqueId = pd.uniqueId;
    out.deprecatedUid = pd.deprecatedUid;
    out.isInstrument = pd.isInstrument;
    out.numInputChannels = pd.numInputChannels;
    out.numOutputChannels = pd.numOutputChannels;
    out.hasSharedContainer = pd.hasSharedContainer;
    return !out.pluginFormatName.isEmpty();
}

void registerJuceHostBackends(PluginHostBackendRegistry& registry) {
    registry.registerBackend(std::make_shared<JuceHostBackend>(plugins::vst3FormatDescriptor()));
#if defined(__APPLE__)
    registry.registerBackend(std::make_shared<JuceHostBackend>(plugins::audioUnitFormatDescriptor()));
#endif
}

} // namespace nota::plugins::detail
