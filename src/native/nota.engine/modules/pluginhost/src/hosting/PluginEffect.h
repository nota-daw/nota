// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "hosting/PluginCommon.h"
#include "hosting/PluginEditorWindow.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/AudioSpan.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/pluginhost/IHostedPluginInstance.h"
#include "nota/pluginhost/PluginHostBackendRegistry.h"

#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::pluginhost::detail {

class LoadTicket;

class PluginEffect final : public dsp::Device, private IHostedPluginListener {
  public:
    PluginEffect(std::unique_ptr<IHostedPluginInstance> p, double sr, int32_t maxBlock,
        std::weak_ptr<dsp::IPluginCatalog> catalog = {}, PluginHostBackendRegistry* registry = nullptr);
    PluginEffect(const dsp::PluginDescriptor& desc, double sr, int32_t maxBlock, PluginHostBackendRegistry& registry,
        std::weak_ptr<dsp::IPluginCatalog> catalog = {});
    ~PluginEffect() override;

    const char* displayName() const override { return name_.empty() ? "Plugin" : name_.c_str(); }
    bool supportsParallelRender() const override { return parallelRender_.load(std::memory_order_relaxed); }
    bool prefersPlanar() const override { return true; }

    int32_t pluginLoadState() const override;
    int32_t pluginLoadReasonCode() const override;
    std::string pluginLoadReasonArg() const override;
    void pluginLoadAction(int32_t action) override;

    void setSampleRate(double sr, int32_t maxBlock) override;
    int32_t latencySamples() const override;

    void process(float* buf, int32_t frames) override;
    void processWithAutomation(
        float* buf, int32_t frames, const dsp::AutomationRenderContext& context, int32_t offset) override;
    void processPlanar(dsp::PlanarAudioSpan io, int32_t frames) override;
    void processPlanarWithAutomation(
        dsp::PlanarAudioSpan io, int32_t frames, const dsp::AutomationRenderContext& context, int32_t offset) override;
    void setTransportInfo(const dsp::TransportInfo& ti) override { transport_ = ti; }

    void openEditor() override;
    void closeEditor() override;
    bool editorOpen() const override { return editor_.isOpen(); }
    void setEditorOpenForTest(bool open) override { editor_.setSimulatedOpenForTest(open); }

    std::vector<uint8_t> getState() const override;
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
    void pluginParamSet(int32_t i, float v) override;
    void pluginParamAutomation(
        int32_t i, float value, const dsp::AutomationLane& lane, const dsp::AutomationRenderClock* clock) override;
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
    void onParameterChanged(int32_t index, float normalizedValue) override;
    void onGestureBegin(int32_t index) override;
    void onGestureEnd(int32_t index) override;

    template <typename PieceFn>
    void runProcessGate(bool mainInSilent, int32_t frames, const float* sc, int32_t scFrames,
        const dsp::AutomationRenderContext* context, int32_t offset, PieceFn&& runPiece);
    void processInterleaved(float* buf, int32_t frames, const dsp::AutomationRenderContext* context, int32_t offset);
    void processPlanarBlock(
        dsp::PlanarAudioSpan io, int32_t frames, const dsp::AutomationRenderContext* context, int32_t offset);
    bool processPiece(float* buf, int32_t frames, const float* scBuf, int32_t scFrames);
    bool processPlanarPiece(float* dstL, float* dstR, int32_t frames, const float* scBuf, int32_t scFrames);
    void invokePluginBlock(int32_t frames, const float* scBuf, int32_t scFrames, float* (&ptrs)[kMaxChans],
        const float*& outL, const float*& outR);
    void refreshGateConfig(double sr) noexcept;

    dsp::PluginDescriptor desc_;
    std::weak_ptr<dsp::IPluginCatalog> catalog_;
    PluginHostBackendRegistry* registry_ = nullptr;
    std::vector<uint8_t> pendingState_;
    std::shared_ptr<LoadTicket> load_;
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
    std::atomic<bool> hasTail_{false};
    std::atomic<bool> parallelRender_{false};
    std::atomic<int32_t> lastTouched_{-1};
    std::atomic<int32_t> gestureBegin_{-1};
    std::atomic<int32_t> gestureEnd_{-1};
};

} // namespace nota::pluginhost::detail
