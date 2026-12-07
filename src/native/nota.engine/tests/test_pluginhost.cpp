// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "nota/pluginhost/PluginHostModule.h"
#include "nota/core/Utf8Path.h"

#include "nota/dsp/Device.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/AudioSpan.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/pluginhost/IHostedPluginInstance.h"
#include "nota/pluginhost/IPluginHostBackend.h"
#include "nota/pluginhost/PluginHostBackendRegistry.h"

#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <memory>
#include <string>
#include <thread>
#include <utility>
#include <vector>

#if defined(__linux__) || defined(__FreeBSD__)
#include <X11/Xlib.h>
#endif

namespace {

#define NOTA_CHECK(cond)                                                                                               \
    do {                                                                                                               \
        if (!(cond)) {                                                                                                 \
            std::fprintf(stderr, "Check failed: %s (%s:%d)\n", #cond, __FILE__, __LINE__);                             \
            std::abort();                                                                                              \
        }                                                                                                              \
    } while (false)

class FakeCatalog final : public nota::dsp::IPluginCatalog {
  public:
    void addEntry(nota::dsp::PluginDescriptor desc) { entries_.push_back(std::move(desc)); }

    int32_t count() const override { return static_cast<int32_t>(entries_.size()); }

    int32_t indexOfId(const char* identifier) const override {
        if (identifier == nullptr) return -1;
        for (size_t i = 0; i < entries_.size(); ++i) {
            if (entries_[i].identifier == identifier) return static_cast<int32_t>(i);
        }
        return -1;
    }

    std::string descLine(int32_t index) const override {
        if (index < 0 || index >= count()) return {};
        return entries_[static_cast<size_t>(index)].name;
    }

    std::string idAt(int32_t index) const override {
        if (index < 0 || index >= count()) return {};
        return entries_[static_cast<size_t>(index)].identifier;
    }

    bool descriptorAt(int32_t index, nota::dsp::PluginDescriptor& out) const override {
        if (index < 0 || index >= count()) return false;
        out = entries_[static_cast<size_t>(index)];
        return true;
    }

    bool descriptorOfId(const char* identifier, nota::dsp::PluginDescriptor& out) const override {
        const int32_t idx = indexOfId(identifier);
        return idx >= 0 && descriptorAt(idx, out);
    }

    std::vector<nota::dsp::PluginFormatDescriptor> supportedFormats() const override { return {}; }
    std::vector<std::string> scanPathsFor(const std::string&) const override { return {}; }
    bool addScanPathFor(const std::string&, const std::string&) override { return false; }
    bool removeScanPathFor(const std::string&, int32_t) override { return false; }
    int32_t scanPathCountFor(const std::string&) const override { return 0; }
    std::string scanPathAtFor(const std::string&, int32_t) const override { return {}; }
    bool isScanPathRemovedFor(const std::string&, const std::string&) const override { return false; }
    int32_t restoreDefaultScanPaths(const char*) override { return 0; }
    int32_t failedCount() const override { return 0; }
    void clearFailed() override {}

  private:
    std::vector<nota::dsp::PluginDescriptor> entries_;
};

void testHostWithNullAndFakeCatalog() {
    auto hostNoCat = nota::pluginhost::createPluginHost(nullptr);
    NOTA_CHECK(hostNoCat->catalog() == nullptr);
    NOTA_CHECK(hostNoCat->createInstrument(0, 48000.0, 512) == nullptr);
    NOTA_CHECK(hostNoCat->createEffect(0, 48000.0, 512) == nullptr);
    NOTA_CHECK(hostNoCat->createInstrumentById("missing", 48000.0, 512) == nullptr);
    NOTA_CHECK(hostNoCat->createEffectById("missing", 48000.0, 512) == nullptr);
    NOTA_CHECK(hostNoCat->pendingPluginLoads() == 0);
    const auto serviced = hostNoCat->servicePluginLoads();
    NOTA_CHECK(serviced.changed == 0);
    NOTA_CHECK(serviced.attached == 0);
    hostNoCat->setAudioWorkgroup(nullptr);
    hostNoCat->setPluginAutoloadScope(true);
    hostNoCat->setPluginAutoloadScope(false);
    NOTA_CHECK(hostNoCat->takeFrozenPluginNotice().empty());
    hostNoCat->pumpMessageThreadIfNeeded();

    auto fakeCatalog = std::make_shared<FakeCatalog>();
    nota::dsp::PluginDescriptor fxOnly;
    fxOnly.identifier = "VST3-FakeFx-0-1";
    fxOnly.name = "FakeFx";
    fxOnly.formatName = "VST3";
    fxOnly.fileOrIdentifier = "/nonexistent/FakeFx.vst3";
    fxOnly.isInstrument = false;
    fakeCatalog->addEntry(fxOnly);

    auto host = nota::pluginhost::createPluginHost(fakeCatalog);
    NOTA_CHECK(host->catalog() == fakeCatalog);
    // Asking for an instrument on an effect-only entry must cleanly reject without GUI/plugin instantiation.
    NOTA_CHECK(host->createInstrument(0, 48000.0, 512) == nullptr);
    NOTA_CHECK(host->createInstrumentById(fxOnly.identifier, 48000.0, 512) == nullptr);
    // Unknown indices / ids return null cleanly.
    NOTA_CHECK(host->createEffect(99, 48000.0, 512) == nullptr);
    NOTA_CHECK(host->createEffectById("unknown-id", 48000.0, 512) == nullptr);
}

class MockClapInstance final : public nota::pluginhost::IHostedPluginInstance {
  public:
    struct EditorCounters {
        int32_t attachCount = 0;
        int32_t detachCount = 0;
        void* lastParentHandle = nullptr;
    };

    MockClapInstance(nota::dsp::PluginDescriptor d, bool withEditor = false, EditorCounters* counters = nullptr)
        : desc_(std::move(d)), withEditor_(withEditor), counters_(counters) {}

    std::string name() const override { return desc_.name; }
    std::string formatId() const override { return "CLAP"; }
    std::string identifier() const override { return desc_.identifier; }
    nota::dsp::PluginDescriptor descriptor() const override { return desc_; }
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
        if (midi != nullptr) {
            for (int32_t i = 0; i < numMidi; ++i) {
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
    void setListener(nota::pluginhost::IHostedPluginListener* l) override { listener_ = l; }
    nota::pluginhost::IHostedPluginListener* listener() const noexcept override { return listener_; }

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
    nota::dsp::PluginDescriptor desc_;
    double sr_ = 48000.0;
    float gain_ = 0.5f;
    bool sounding_ = false;
    bool withEditor_ = false;
    bool attached_ = false;
    EditorCounters* counters_ = nullptr;
    nota::pluginhost::IHostedPluginListener* listener_ = nullptr;
};

class MockClapHostBackend final : public nota::pluginhost::IPluginHostBackend {
  public:
    explicit MockClapHostBackend(bool withEditor = false, MockClapInstance::EditorCounters* counters = nullptr) noexcept
        : withEditor_(withEditor), counters_(counters) {}

    nota::dsp::PluginFormatDescriptor descriptor() const override {
        return {nota::dsp::PluginFormatKind::Clap, "CLAP", "CLAP", false, true, true};
    }
    bool supports(const nota::dsp::PluginDescriptor& p) const override { return p.formatName == "CLAP"; }
    bool preloadBinary(const nota::dsp::PluginDescriptor&, std::string&) const override { return true; }
    std::unique_ptr<nota::pluginhost::IHostedPluginInstance> createInstance(
        const nota::dsp::PluginDescriptor& p, double sr, int32_t maxBlock, std::string*) const override {
        auto inst = std::make_unique<MockClapInstance>(p, withEditor_, counters_);
        inst->prepare(sr, maxBlock);
        return inst;
    }

  private:
    bool withEditor_ = false;
    MockClapInstance::EditorCounters* counters_ = nullptr;
};

bool hasDesktopDisplay() noexcept {
#if defined(__APPLE__) || defined(_WIN32)
    return true;
#elif defined(__linux__) || defined(__FreeBSD__)
    const std::unique_ptr<Display, decltype(&XCloseDisplay)> display(XOpenDisplay(nullptr), XCloseDisplay);
    return display != nullptr;
#else
    return std::getenv("DISPLAY") != nullptr || std::getenv("WAYLAND_DISPLAY") != nullptr;
#endif
}

void waitLoaded(nota::pluginhost::PluginHostImpl& host, const std::function<int32_t()>& getState) {
    for (int i = 0; i < 100 && getState() != 0; ++i) {
        (void)host.servicePluginLoads();
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
    NOTA_CHECK(getState() == 0);
}

void testInjectedCustomBackendWithoutSdkCoupling() {
    auto cat = std::make_shared<FakeCatalog>();
    nota::dsp::PluginDescriptor clapDesc;
    clapDesc.identifier = "CLAP-MockSynth-1";
    clapDesc.name = "MockSynth";
    clapDesc.formatName = "CLAP";
    clapDesc.format = nota::dsp::PluginFormatKind::Clap;
    clapDesc.isInstrument = true;
    cat->addEntry(clapDesc);

    nota::pluginhost::PluginHostBackendRegistry registry;
    registry.registerBackend(std::make_shared<MockClapHostBackend>());
    NOTA_CHECK(registry.listFormats().size() == 1);
    NOTA_CHECK(registry.find("CLAP") != nullptr);

    auto host = nota::pluginhost::createPluginHost(cat, &registry);
    auto inst = host->createInstrumentById(clapDesc.identifier, 48000.0, 256);
    NOTA_CHECK(inst != nullptr);
    waitLoaded(*host, [&] { return inst->pluginLoadState(); });

    inst->noteOn(60, 0.8f);
    std::vector<float> audio(2 * 256, 0.0f);
    inst->render(audio.data(), 256);
    const int adapterLatency = inst->latencySamples() - 12;
    NOTA_CHECK(adapterLatency == 64);
    NOTA_CHECK(audio[0] == 0.0f);
    NOTA_CHECK(std::abs(audio[2 * static_cast<size_t>(adapterLatency)] - 0.1f) < 1e-5f);

    inst->pluginParamSet(0, 0.75f);
    NOTA_CHECK(inst->lastTouchedPluginParam() == 0);
    auto cloned = inst->clone();
    NOTA_CHECK(cloned != nullptr);
    waitLoaded(*host, [&] { return cloned->pluginLoadState(); });
    NOTA_CHECK(std::abs(cloned->pluginParamGet(0) - 0.75f) < 1e-5f);

    auto fx = host->createEffectById(clapDesc.identifier, 48000.0, 256);
    NOTA_CHECK(fx != nullptr);
    waitLoaded(*host, [&] { return fx->pluginLoadState(); });
    fx->pluginParamSet(0, 0.25f);
    std::vector<float> fxBuf(2 * 128, 0.8f);
    fx->process(fxBuf.data(), 128);
    NOTA_CHECK(fxBuf[0] == 0.0f);
    NOTA_CHECK(std::abs(fxBuf[2 * static_cast<size_t>(adapterLatency)] - 0.2f) < 1e-5f);

    if (hasDesktopDisplay()) {
        MockClapInstance::EditorCounters counters;
        nota::pluginhost::PluginHostBackendRegistry edRegistry;
        edRegistry.registerBackend(std::make_shared<MockClapHostBackend>(true, &counters));
        auto edHost = nota::pluginhost::createPluginHost(cat, &edRegistry);
        auto edInst = edHost->createInstrumentById(clapDesc.identifier, 48000.0, 256);
        NOTA_CHECK(edInst != nullptr);
        waitLoaded(*edHost, [&] { return edInst->pluginLoadState(); });

#if defined(__linux__) || defined(__FreeBSD__)
        const std::unique_ptr<Display, decltype(&XCloseDisplay)> display(XOpenDisplay(nullptr), XCloseDisplay);
        NOTA_CHECK(display != nullptr);
#endif
        for (int openCount = 1; openCount <= 2; ++openCount) {
            edInst->openEditor();
            NOTA_CHECK(edInst->editorOpen());
            NOTA_CHECK(counters.attachCount == openCount);
            NOTA_CHECK(counters.lastParentHandle != nullptr);
#if defined(__linux__) || defined(__FreeBSD__)
            // A non-null XID can refer to a window destroyed during desktop peer recreation.
            const auto parentWindow = reinterpret_cast<Window>(counters.lastParentHandle);
            XWindowAttributes attributes{};
            NOTA_CHECK(XGetWindowAttributes(display.get(), parentWindow, &attributes) != 0);
            // The window manager may still be mapping the top-level ancestor.
            NOTA_CHECK(attributes.map_state != IsUnmapped);
#endif
            edInst->closeEditor();
            NOTA_CHECK(!edInst->editorOpen());
            NOTA_CHECK(counters.detachCount == openCount);
        }
    }
}

void testNativeVst2BackendEndToEnd() {
    nota::pluginhost::registerBuiltinHostBackends();
    const auto formats = nota::pluginhost::PluginHostBackendRegistry::instance().listFormats();
    bool hasVst2 = false;
    bool hasVst3 = false;
    for (const auto& f : formats) {
        if (f.id == "VST2" && f.isFileBased) hasVst2 = true;
        if (f.id == "VST3" && f.isFileBased) hasVst3 = true;
    }
    NOTA_CHECK(hasVst2);
    NOTA_CHECK(hasVst3);

#if defined(NOTA_TEST_VST2_PROBE_DIR)
    const std::filesystem::path probeDir(NOTA_TEST_VST2_PROBE_DIR);
    if (!std::filesystem::exists(probeDir)) return;
    std::string probePath;
    for (const auto& entry : std::filesystem::directory_iterator(probeDir)) {
        probePath = entry.path().string();
        break;
    }
    if (probePath.empty()) return;

    auto cat = std::make_shared<FakeCatalog>();
    nota::dsp::PluginDescriptor d;
    d.identifier = "VST2-Nota VST2 Probe-1-4e563250";
    d.name = "Nota VST2 Probe";
    d.formatName = "VST2";
    d.format = nota::dsp::PluginFormatKind::Vst2;
    d.fileOrIdentifier = probePath;
    d.uniqueId = 0x4E563250;
    d.isInstrument = true;
    cat->addEntry(d);

    auto host = nota::pluginhost::createPluginHost(cat);
    auto inst = host->createInstrumentById(d.identifier, 48000.0, 256);
    NOTA_CHECK(inst != nullptr);
    waitLoaded(*host, [&] { return inst->pluginLoadState(); });

    NOTA_CHECK(inst->pluginParamCount() == 2);
    NOTA_CHECK(inst->pluginParamName(0) == "Work");
    NOTA_CHECK(inst->pluginParamName(1) == "Gain");
    NOTA_CHECK(inst->pluginParamIndexOfId("vst2-p1") == 1);

    inst->pluginParamSet(1, 0.8f);
    nota::dsp::TransportInfo ti{};
    ti.bpm = 135.0;
    ti.isPlaying = true;
    inst->setTransportInfo(ti);
    inst->noteOn(69, 1.0f);

    std::vector<float> audio(2 * 1024, 0.0f); // Exercises long-block splitting (1024 > maxBlock 256)
    inst->render(audio.data(), 1024);
    float peak = 0.0f;
    for (float s : audio) peak = std::max(peak, std::abs(s));
    NOTA_CHECK(peak > 1e-3f);

    // Clone preserves VST2 chunk state across instances.
    const auto saved = inst->getState();
    NOTA_CHECK(!saved.empty());
    auto cloned = inst->clone();
    NOTA_CHECK(cloned != nullptr);
    waitLoaded(*host, [&] { return cloned->pluginLoadState(); });
    NOTA_CHECK(std::abs(cloned->pluginParamGet(1) - 0.8f) < 1e-5f);

    // Fix #4: full bank chunks preserve multiple VST2 programs across clones.
    {
        auto bankInst = cloned->clone();
        NOTA_CHECK(bankInst != nullptr);
        if (bankInst) {
            waitLoaded(*host, [&] { return bankInst->pluginLoadState(); });
            std::array<float, 256 * 2> scratch{};
            bankInst->programChange(0);
            bankInst->render(scratch.data(), 256);
            bankInst->pluginParamSet(1, 0.8f);

            bankInst->programChange(1);
            bankInst->render(scratch.data(), 256);
            bankInst->pluginParamSet(1, 0.25f);

            auto bankClone = bankInst->clone();
            NOTA_CHECK(bankClone != nullptr);
            if (bankClone) {
                waitLoaded(*host, [&] { return bankClone->pluginLoadState(); });
                NOTA_CHECK(std::abs(bankClone->pluginParamGet(1) - 0.25f) < 1e-5f);

                bankClone->programChange(0);
                bankClone->render(scratch.data(), 256);
                NOTA_CHECK(std::abs(bankClone->pluginParamGet(1) - 0.8f) < 1e-5f);
            }
        }
    }

    // Dense blocks (>2,048 combined MIDI events) and overflowing queues (>4,096) preserve trailing note releases.
    {
        auto midiInst = cloned->clone();
        NOTA_CHECK(midiInst != nullptr);
        if (midiInst) {
            waitLoaded(*host, [&] { return midiInst->pluginLoadState(); });
            midiInst->noteOn(69, 1.0f);
            for (int32_t i = 0; i < 2600; ++i) midiInst->controller(1, 0.5f);
            midiInst->noteOff(69);

            std::array<float, 256 * 2> block{};
            midiInst->render(block.data(), 256);
            block.fill(0.0f);
            midiInst->render(block.data(), 256);
            float maxTail = 0.0f;
            for (float s : block) maxTail = std::max(maxTail, std::abs(s));
            NOTA_CHECK(maxTail < 1e-5f);

            // Force queue overflow (>4,096) and verify the trailing noteOff still silences the voice.
            midiInst->noteOn(69, 1.0f);
            for (int32_t i = 0; i < 4500; ++i) midiInst->controller(1, 0.25f);
            midiInst->noteOff(69);

            midiInst->render(block.data(), 256);
            block.fill(0.0f);
            midiInst->render(block.data(), 256);
            float overflowTail = 0.0f;
            for (float s : block) overflowTail = std::max(overflowTail, std::abs(s));
            NOTA_CHECK(overflowTail < 1e-5f);
        }

        auto vst2Backend = host->backendRegistry().find("VST2");
        NOTA_CHECK(vst2Backend != nullptr);
        if (vst2Backend) {
            std::string err;
            auto rawVst2 = vst2Backend->createInstance(d, 48000.0, 256, &err);
            NOTA_CHECK(rawVst2 != nullptr && err.empty());
            if (rawVst2) {
                rawVst2->prepare(48000.0, 256);

                std::vector<nota::dsp::HostedMidiEvent> bigBatch(2200);
                bigBatch[0] = {0, 3, {0x90, 69, 100, 0}};
                for (size_t i = 1; i + 1 < bigBatch.size(); ++i) bigBatch[i] = {0, 3, {0xB0, 1, 64, 0}};
                bigBatch.back() = {0, 3, {0x80, 69, 0, 0}};

                std::array<float, 256> chL{};
                std::array<float, 256> chR{};
                float* chans[2] = {chL.data(), chR.data()};
                rawVst2->process(chans, 2, 256, bigBatch.data(), static_cast<int32_t>(bigBatch.size()), nullptr);

                chL.fill(0.0f);
                chR.fill(0.0f);
                rawVst2->process(chans, 2, 256, nullptr, 0, nullptr);
                float maxTail = 0.0f;
                for (int32_t f = 0; f < 256; ++f) {
                    maxTail = std::max(maxTail, std::abs(chL[static_cast<size_t>(f)]));
                    maxTail = std::max(maxTail, std::abs(chR[static_cast<size_t>(f)]));
                }
                NOTA_CHECK(maxTail < 1e-5f);

                // Fix #5: editor parameter edits & gestures notify IHostedPluginListener.
                struct CountingListener final : public nota::pluginhost::IHostedPluginListener {
                    int32_t paramCount = 0;
                    int32_t lastParamIndex = -1;
                    float lastParamValue = -1.0f;
                    int32_t gestureBegins = 0;
                    int32_t lastBeginIndex = -1;
                    int32_t gestureEnds = 0;
                    int32_t lastEndIndex = -1;

                    void onParameterChanged(int32_t index, float normalizedValue) override {
                        ++paramCount;
                        lastParamIndex = index;
                        lastParamValue = normalizedValue;
                    }
                    void onGestureBegin(int32_t index) override {
                        ++gestureBegins;
                        lastBeginIndex = index;
                    }
                    void onGestureEnd(int32_t index) override {
                        ++gestureEnds;
                        lastEndIndex = index;
                    }
                } listener;

                rawVst2->setListener(&listener);
                NOTA_CHECK(rawVst2->listener() == &listener);
                rawVst2->beginParamGesture(1);
                rawVst2->paramEditFromEditor(1, 0.42f);
                rawVst2->endParamGesture(1);
                rawVst2->setListener(nullptr);

                NOTA_CHECK(listener.gestureBegins == 1 && listener.lastBeginIndex == 1);
                NOTA_CHECK(listener.paramCount == 1 && listener.lastParamIndex == 1);
                NOTA_CHECK(std::abs(listener.lastParamValue - 0.42f) < 1e-5f);
                NOTA_CHECK(listener.gestureEnds == 1 && listener.lastEndIndex == 1);
                NOTA_CHECK(std::abs(rawVst2->paramGet(1) - 0.42f) < 1e-5f);

                // Base-class fallback on MockClapInstance also uses listener().
                MockClapInstance clapInst(d);
                CountingListener clapListener;
                clapInst.setListener(&clapListener);
                NOTA_CHECK(clapInst.listener() == &clapListener);
                clapInst.beginParamGesture(0);
                clapInst.paramEditFromEditor(0, 0.33f);
                clapInst.endParamGesture(0);
                clapInst.setListener(nullptr);
                NOTA_CHECK(
                    clapListener.gestureBegins == 1 && clapListener.paramCount >= 1 && clapListener.gestureEnds == 1);
                NOTA_CHECK(std::abs(clapInst.paramGet(0) - 0.33f) < 1e-5f);

                rawVst2->release();
            }

            // Fix #2: hosting backend loads a VST2 plugin from a UTF-8 non-ASCII directory and filename.
            std::error_code ec;
            const auto utf8Base = std::filesystem::temp_directory_path() / "nota_vst2_host_utf8";
            std::filesystem::remove_all(utf8Base, ec);
            const auto utf8Dir = utf8Base / nota::core::utf8ToPath("VST2_Café_żółć");
            std::filesystem::create_directories(utf8Dir, ec);
            const auto srcPath = nota::core::utf8ToPath(d.fileOrIdentifier);
            const auto dstPath =
                utf8Dir / nota::core::utf8ToPath("Nota_Café_żółć" + nota::core::pathToUtf8(srcPath.extension()));
            std::filesystem::copy(srcPath, dstPath,
                std::filesystem::copy_options::recursive | std::filesystem::copy_options::overwrite_existing, ec);
            NOTA_CHECK(!ec);

            auto utf8Desc = d;
            utf8Desc.fileOrIdentifier = nota::core::pathToUtf8(dstPath);
            std::string utf8Err;
            auto utf8Inst = vst2Backend->createInstance(utf8Desc, 48000.0, 256, &utf8Err);
            NOTA_CHECK(utf8Inst != nullptr && utf8Err.empty());
            if (utf8Inst) {
                utf8Inst->prepare(48000.0, 256);
                std::array<float, 256> chL{};
                std::array<float, 256> chR{};
                float* chans[2] = {chL.data(), chR.data()};
                const nota::dsp::HostedMidiEvent on{0, 3, {0x90, 69, 100, 0}};
                utf8Inst->process(chans, 2, 256, &on, 1, nullptr);
                float utf8Peak = 0.0f;
                for (float s : chL) utf8Peak = std::max(utf8Peak, std::abs(s));
                NOTA_CHECK(utf8Peak > 0.01f);
                utf8Inst->release();
            }
            std::filesystem::remove_all(utf8Base, ec);

            // Runtime IO_MODIFIED with unchanged channels preserves delay updates, while expanding channels is
            // rejected and subsequent process() calls stay memory-safe even if the plug-in mutates channel counts.
            std::string ioErr;
            auto ioVst2 = vst2Backend->createInstance(d, 48000.0, 256, &ioErr);
            NOTA_CHECK(ioVst2 != nullptr && ioErr.empty());
            if (ioVst2) {
                ioVst2->prepare(48000.0, 256);

                auto makeIoPayload = [](int32_t inCh, int32_t outCh, int32_t tagDelay) {
                    std::array<uint8_t, 16> buf{'N', 'V', '2', 'I'};
                    std::memcpy(buf.data() + 4, &inCh, 4);
                    std::memcpy(buf.data() + 8, &outCh, 4);
                    std::memcpy(buf.data() + 12, &tagDelay, 4);
                    return buf;
                };

                const auto sameLayout = makeIoPayload(2, 2, 64);
                ioVst2->setState(sameLayout.data(), static_cast<int32_t>(sameLayout.size()));
                NOTA_CHECK(ioVst2->latencySamples() == 64);

                const auto expandedLayout = makeIoPayload(8, 8, 42);
                ioVst2->setState(expandedLayout.data(), static_cast<int32_t>(expandedLayout.size()));
                NOTA_CHECK(ioVst2->latencySamples() == 123);

                std::array<float, 256> chL{};
                std::array<float, 256> chR{};
                chL.fill(0.5f);
                chR.fill(0.5f);
                float* chans[2] = {chL.data(), chR.data()};
                const nota::dsp::HostedMidiEvent on{0, 3, {0x90, 69, 100, 0}};
                ioVst2->process(chans, 2, 256, &on, 1, nullptr);
                float maxAfterReject = 0.0f;
                for (int32_t f = 0; f < 256; ++f) {
                    maxAfterReject = std::max(maxAfterReject, std::abs(chL[static_cast<size_t>(f)]));
                    maxAfterReject = std::max(maxAfterReject, std::abs(chR[static_cast<size_t>(f)]));
                }
                NOTA_CHECK(maxAfterReject == 0.0f);
                ioVst2->release();
            }
        }
    }

    // Effect processing mode on stereo buffer.
    auto fx = host->createEffectById(d.identifier, 48000.0, 256);
    NOTA_CHECK(fx != nullptr);
    waitLoaded(*host, [&] { return fx->pluginLoadState(); });
    fx->pluginParamSet(1, 0.25f);
    std::vector<float> fxBuf(2 * 128, 0.8f);
    fx->process(fxBuf.data(), 128);
    // Hosted processors run on a fixed 64-frame call grid; the adapter delays wet and dry alike (#1214).
    constexpr size_t kAdapterLatency = 64;
    NOTA_CHECK(fxBuf[0] == 0.0f);
    NOTA_CHECK(std::abs(fxBuf[2 * kAdapterLatency] - 0.2f) < 1e-3f);

    if (hasDesktopDisplay()) {
        inst->openEditor();
        NOTA_CHECK(inst->editorOpen());
        inst->closeEditor();
        NOTA_CHECK(!inst->editorOpen());
        inst->openEditor();
        NOTA_CHECK(inst->editorOpen());
        inst->closeEditor();
        NOTA_CHECK(!inst->editorOpen());
    }
#endif
}

} // namespace

int main() {
    testHostWithNullAndFakeCatalog();
    testInjectedCustomBackendWithoutSdkCoupling();
    testNativeVst2BackendEndToEnd();
    return 0;
}
