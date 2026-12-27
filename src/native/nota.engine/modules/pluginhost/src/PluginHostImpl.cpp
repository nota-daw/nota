// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/pluginhost/PluginHostImpl.h"

#include "backends/clap/ClapHostBackend.h"
#include "backends/juce/JuceHostBackend.h"
#include "hosting/MacBridges.h"
#include "hosting/PluginCommon.h"
#include "hosting/PluginEffect.h"
#include "hosting/PluginInstrument.h"
#include "hosting/PluginLoader.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/pluginhost/IPluginHostBackend.h"
#include "nota/pluginhost/PluginHostBackendRegistry.h"

#include <atomic>
#include <cstdint>
#include <juce_gui_basics/juce_gui_basics.h>
#include <memory>
#include <mutex>
#include <string>
#include <utility>

#if defined(__linux__) || defined(__FreeBSD__)
#include <cstdlib>
namespace juce::detail {
bool dispatchNextMessageOnSystemQueue(bool returnIfNoPendingMessages);
}
#endif

namespace nota::pluginhost {
namespace {

class SpikeWindow final : public juce::DocumentWindow {
  public:
    SpikeWindow()
        : juce::DocumentWindow("Nota — JUCE spike", juce::Colours::darkgrey, juce::DocumentWindow::allButtons),
          label_({}, "JUCE window alive alongside Avalonia.\nM3-0 run-loop spike OK.") {
        label_.setJustificationType(juce::Justification::centred);
        label_.setSize(380, 140);
        setContentNonOwned(&label_, true);
        setUsingNativeTitleBar(true);
        centreWithSize(380, 140);
        setResizable(true, false);
        setVisible(true);
    }

    ~SpikeWindow() override { clearContentComponent(); }

    void closeButtonPressed() override { setVisible(false); }

  private:
    juce::Label label_;
};

std::atomic<bool> g_juceGuiReady{false};
std::mutex g_guiMutex;

struct JuceShutdownGuard {
    ~JuceShutdownGuard() {
        if (juce::MessageManager::getInstanceWithoutCreating() != nullptr) { juce::shutdownJuce_GUI(); }
    }
};

void ensureJuceGui() {
    const std::lock_guard<std::mutex> lock(g_guiMutex);
    if (g_juceGuiReady.load(std::memory_order_acquire)) return;

    juce::initialiseJuce_GUI();
#if defined(__APPLE__)
    detail::mac::cacheCurrentApplication();
#endif

    // Prime Desktop, LookAndFeel, ShutdownDetector::getListeners(), and static LeakCounters
    // BEFORE registering JuceShutdownGuard so process teardown runs shutdownJuce_GUI() first.
    {
        struct PrimeTimer final : private juce::Timer {
            PrimeTimer() { startTimer(10000); }
            ~PrimeTimer() override { stopTimer(); }
            void timerCallback() override {}
        };
        const PrimeTimer primeTimer;
    }
#if defined(__linux__) || defined(__FreeBSD__)
    const bool hasDisplay = std::getenv("DISPLAY") != nullptr || std::getenv("WAYLAND_DISPLAY") != nullptr;
#else
    constexpr bool hasDisplay = true;
#endif
    if (hasDisplay) {
        (void)juce::Desktop::getInstance();
        (void)juce::LookAndFeel::getDefaultLookAndFeel();
        {
            juce::DocumentWindow primer("nota-primer", juce::Colours::black, 0);
            primer.setSize(1, 1);
            const juce::Image primeImg(juce::Image::ARGB, 1, 1, true);
            (void)primeImg;
        }
    }

    static JuceShutdownGuard shutdownGuard;
    (void)shutdownGuard;
    g_juceGuiReady.store(true, std::memory_order_release);
}

void prepareBackendGui(const PluginHostBackendRegistry& registry, const dsp::PluginDescriptor& desc) {
    const auto backend = registry.findForPlugin(desc);
    if (backend && backend->needsGuiBootstrap()) ensureJuceGui();
}

SpikeWindow* sharedSpikeWindow() {
    static std::unique_ptr<SpikeWindow> win = std::make_unique<SpikeWindow>();
    return win.get();
}

} // namespace

PluginHostImpl::PluginHostImpl(std::shared_ptr<dsp::IPluginCatalog> catalog, PluginHostBackendRegistry* registry)
    : catalog_(std::move(catalog)), registry_(registry) {
    if (registry_ == nullptr) {
        registerBuiltinHostBackends();
        registry_ = &PluginHostBackendRegistry::instance();
    }
}

PluginHostImpl::~PluginHostImpl() = default;

void PluginHostImpl::setCatalog(std::shared_ptr<dsp::IPluginCatalog> catalog) {
    const std::lock_guard<std::mutex> lock(catalogMutex_);
    catalog_ = std::move(catalog);
}

std::shared_ptr<dsp::IPluginCatalog> PluginHostImpl::catalog() const {
    const std::lock_guard<std::mutex> lock(catalogMutex_);
    return catalog_;
}

PluginHostBackendRegistry& PluginHostImpl::backendRegistry() const noexcept {
    return registry_ != nullptr ? *registry_ : PluginHostBackendRegistry::instance();
}

std::shared_ptr<dsp::Instrument> PluginHostImpl::createInstrument(
    int32_t catalogIndex, double sampleRate, int32_t maxBlock) {
    const auto cat = catalog();
    dsp::PluginDescriptor desc;
    if (!detail::catalogDescriptionByIndex(cat, catalogIndex, true, desc)) return nullptr;
    prepareBackendGui(backendRegistry(), desc);
    return std::make_shared<detail::PluginInstrument>(desc, sampleRate, maxBlock, backendRegistry(), cat);
}

std::shared_ptr<dsp::Device> PluginHostImpl::createEffect(int32_t catalogIndex, double sampleRate, int32_t maxBlock) {
    const auto cat = catalog();
    dsp::PluginDescriptor desc;
    if (!detail::catalogDescriptionByIndex(cat, catalogIndex, false, desc)) return nullptr;
    prepareBackendGui(backendRegistry(), desc);
    return std::make_shared<detail::PluginEffect>(desc, sampleRate, maxBlock, backendRegistry(), cat);
}

std::shared_ptr<dsp::Instrument> PluginHostImpl::createInstrumentById(
    const std::string& identifier, double sampleRate, int32_t maxBlock) {
    const auto cat = catalog();
    dsp::PluginDescriptor desc;
    if (!detail::catalogDescriptionById(cat, identifier, true, desc)) return nullptr;
    prepareBackendGui(backendRegistry(), desc);
    return std::make_shared<detail::PluginInstrument>(desc, sampleRate, maxBlock, backendRegistry(), cat);
}

std::shared_ptr<dsp::Device> PluginHostImpl::createEffectById(
    const std::string& identifier, double sampleRate, int32_t maxBlock) {
    const auto cat = catalog();
    dsp::PluginDescriptor desc;
    if (!detail::catalogDescriptionById(cat, identifier, false, desc)) return nullptr;
    prepareBackendGui(backendRegistry(), desc);
    return std::make_shared<detail::PluginEffect>(desc, sampleRate, maxBlock, backendRegistry(), cat);
}

std::shared_ptr<dsp::Device> PluginHostImpl::createMissingEffect(
    const std::string& identifier, const std::string& name, double sampleRate, int32_t maxBlock) {
    if (identifier.empty()) return nullptr;
    dsp::PluginDescriptor desc;
    desc.identifier = identifier;
    desc.name = name.empty() ? identifier : name;
    ensureJuceGui();
    return std::make_shared<detail::PluginEffect>(desc, sampleRate, maxBlock, backendRegistry(), catalog());
}

dsp::PluginLoadsServiced PluginHostImpl::servicePluginLoads() {
    const auto s = detail::PluginLoader::instance().service();
    return dsp::PluginLoadsServiced{s.changed, s.attached, detail::serviceClapInstances()};
}

int32_t PluginHostImpl::pendingPluginLoads() const {
    return detail::PluginLoader::instance().pending();
}

void PluginHostImpl::setPluginAutoloadScope(bool enabled) {
    detail::PluginLoader::instance().setAutoloadScope(enabled);
}

std::string PluginHostImpl::takeFrozenPluginNotice() {
    return detail::PluginLoader::instance().takeFrozenNotice();
}

void PluginHostImpl::setAudioWorkgroup(void* workgroup) {
    detail::setJuceAudioWorkgroup(workgroup);
}

void PluginHostImpl::pumpMessageThreadIfNeeded() {
    (void)pumpMessages();
}

bool PluginHostImpl::openTestWindow() {
    ensureJuceGui();
    const std::lock_guard<std::mutex> lock(g_guiMutex);
    SpikeWindow* win = sharedSpikeWindow();
    if (win != nullptr) win->setVisible(true);
    return win != nullptr;
}

int32_t PluginHostImpl::pumpMessages() {
#if defined(__linux__) || defined(__FreeBSD__)
    if (!g_juceGuiReady.load(std::memory_order_acquire)) return 0;
    auto* mm = juce::MessageManager::getInstanceWithoutCreating();
    if (mm == nullptr || !mm->isThisTheMessageThread()) return 0;
    constexpr int kMaxPerPump = 64;
    int n = 0;
    while (n < kMaxPerPump && juce::detail::dispatchNextMessageOnSystemQueue(true)) ++n;
    return n;
#else
    return 0;
#endif
}

} // namespace nota::pluginhost
