// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/IPluginLookup.h"

#include "ara/AraArchive.h"
#include "ara/AraClipPlayer.h"
#include "hosting/PluginCommon.h"
#include "hosting/PluginEditorWindow.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/AudioSpan.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <cstddef>
#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::plugins::detail {

class LoadTicket;

class PluginEffect final : public dsp::Device, private IHostedPluginListener {
  public:
    PluginEffect(std::unique_ptr<IHostedPluginInstance> p, double sr, int32_t maxBlock,
        std::weak_ptr<const plugins::IPluginLookup> catalog = {}, PluginHostBackendRegistry* registry = nullptr);
    PluginEffect(const plugins::PluginDescriptor& desc, double sr, int32_t maxBlock,
        PluginHostBackendRegistry& registry, std::weak_ptr<const plugins::IPluginLookup> catalog = {},
        std::shared_ptr<PluginHostBackendRegistry> registryOwner = {});
    ~PluginEffect() override;

    const char* displayName() const override { return name_.empty() ? "Plugin" : name_.c_str(); }
    bool supportsParallelRender() const override { return parallelRender_.load(std::memory_order_relaxed); }
    bool prefersPlanar() const override { return true; }

    int32_t pluginLoadState() const override;
    int32_t pluginLoadReasonCode() const override;
    std::string pluginLoadReasonArg() const override;
    void pluginLoadAction(int32_t action) override;
    dsp::PluginResidency setPluginResident(bool resident) override;
    bool releasePlugin() override;
    bool araCapable() const override { return desc_.hasAra && desc_.format == plugins::PluginFormatKind::Vst3; }
    void setAraWanted(bool wanted) override { araWanted_ = wanted; }
    bool araNeedsReload() const override { return load_ && plugin_ && araCapable() && araWanted_ != araTried_; }
    dsp::IAraPlayer* araPlayer() noexcept override {
        return live_.load(std::memory_order_acquire) ? ara_.get() : nullptr;
    }

    void setSampleRate(double sr, int32_t maxBlock) override;
    void setNonRealtime(bool nonRealtime, bool reprepare = true) override;
    int32_t latencySamples() const override;

    void process(float* buf, int32_t frames) override;
    void processPlanar(dsp::PlanarAudioSpan io, int32_t frames) override;
    void setTransportInfo(const dsp::TransportInfo& ti) override { transport_ = ti; }

    void openEditor() override;
    void closeEditor() override;
    bool editorOpen() const override { return editor_.isOpen(); }
    bool attachEditor(void* parentWindow, int32_t& width, int32_t& height) override {
        return plugin_ && editor_.attach(*plugin_, parentWindow, width, height);
    }
    bool resizeEditor(int32_t& width, int32_t& height) override { return editor_.resize(width, height); }
    bool clipEditor(int32_t x, int32_t y, int32_t width, int32_t height) override {
        return editor_.clip(x, y, width, height);
    }
    void detachEditor() override { editor_.detach(); }
    void setEditorOpenForTest(bool open) override { editor_.setSimulatedOpenForTest(open); }

    std::vector<uint8_t> getState() const override;
    bool tryGetState(std::vector<uint8_t>& out, bool includeEditorPreviews = true) const override;
    void setState(const uint8_t* data, int32_t size) override;

    std::string pluginIdentifier() const override;

    bool hasTail() const override {
        return live_.load(std::memory_order_acquire) && hasTail_.load(std::memory_order_relaxed);
    }
    bool isIdle() const override { return gate_.isSleeping(); }
    void wake() override { gate_.wake(); }
    void setSleepMode(dsp::PluginSleepMode mode) override {
        dsp::Device::setSleepMode(mode);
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

    int32_t sidechainSourceTrackId() const override;
    void setSidechainSourceTrackId(int32_t id) override;
    void setSidechain(const float* interleaved, int32_t frames) override;
    bool acceptsSidechain() const override { return hasSidechain_; }

    std::shared_ptr<dsp::Device> clone() const override;

  private:
    bool attach(std::unique_ptr<IHostedPluginInstance> p);
    void dropInstance();
    bool restoreState(const uint8_t* data, int32_t size); // false when the plug-in refused its own state
    bool araPlaysClips() const noexcept { return ara_ && ara_->playsClips(); }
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

    template <typename PieceFn>
    void runProcessGate(bool mainInSilent, int32_t frames, const float* sc, int32_t scFrames, PieceFn&& runPiece);
    bool processPiece(float* buf, int32_t frames, const float* scBuf, int32_t scFrames);
    bool processPlanarPiece(float* dstL, float* dstR, int32_t frames, const float* scBuf, int32_t scFrames);
    void invokePluginBlock(int32_t frames, const float* scBuf, int32_t scFrames, float* (&ptrs)[kMaxChans],
        const float*& outL, const float*& outR);
    void refreshGateConfig(double sr) noexcept;

    plugins::PluginDescriptor desc_;
    std::weak_ptr<const plugins::IPluginLookup> catalog_;
    std::shared_ptr<PluginHostBackendRegistry> registryOwner_;
    PluginHostBackendRegistry* registry_ = nullptr;
    std::vector<uint8_t> pendingState_;
    std::shared_ptr<LoadTicket> load_;
    bool retryPending_ = false;
    bool resident_ = true; // message thread: wanted in memory (specs/153)
    HostedProcessBuffer processBuffer_;
    struct DryFrame {
        float left{}, right{}, mix{};
    };
    std::array<DryFrame, HostedProcessBuffer::framesPerCall> dryDelay_{};
    size_t dryPosition_ = 0;
    void mixDelayedDry(float* left, float* right, int stride, const float* wetLeft, const float* wetRight, int frames);
    // specs/155. The document outlives the instance bound to it.
    const uint64_t araId_;
    bool araWanted_ = false;
    bool araTried_ = false;           // the instance was offered a document when it was made
    std::vector<AraArchive> araKept_; // edits of a project whose plug-in has no document now
    std::unique_ptr<AraClipPlayer> ara_;
    std::unique_ptr<IHostedPluginInstance> plugin_;
    double sr_ = 44100.0;
    int32_t requestedBlock_ = 512;
    int32_t maxBlock_ = 512;
    std::string name_;
    std::array<std::vector<float>, kMaxChans> storage_;
    std::array<float*, kMaxChans> storagePtrs_{};
    int32_t activeStorageChans_ = 0;
    std::vector<float> spare_;
    bool stereoIn_ = true;
    bool stereoOut_ = true;
    int32_t chanFloor_ = 0;
    bool hasSidechain_ = false;
    int32_t scChanOffset_ = -1;
    int32_t scNumChans_ = 0;
    std::atomic<int32_t> scTrackId_{-1};
    const float* scBuf_ = nullptr;
    int32_t scFrames_ = 0;
    EditorHost editor_;
    dsp::TransportInfo transport_{};
    dsp::SilenceGate gate_;
    std::atomic<bool> live_{false};
    std::atomic<bool> nonRealtime_{false};
    std::atomic<bool> hasTail_{false};
    std::atomic<bool> parallelRender_{false};
    std::atomic<int32_t> lastTouched_{-1};
    std::atomic<int32_t> gestureBegin_{-1};
    std::atomic<int32_t> gestureEnd_{-1};
};

} // namespace nota::plugins::detail
