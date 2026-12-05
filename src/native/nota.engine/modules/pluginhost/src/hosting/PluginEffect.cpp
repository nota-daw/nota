// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "hosting/PluginEffect.h"

#include "hosting/HostedAutomation.h"
#include "hosting/PluginCommon.h"
#include "hosting/PluginLoader.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/EditorPreview.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/AudioSpan.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "nota/math/FastMath.h"
#include "nota/math/StereoOps.h"
#include "nota/pluginhost/IHostedPluginInstance.h"
#include "nota/pluginhost/PluginHostBackendRegistry.h"

#include <algorithm>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace nota::pluginhost::detail {

PluginEffect::PluginEffect(std::unique_ptr<IHostedPluginInstance> p, double sr, int32_t maxBlock,
    std::weak_ptr<dsp::IPluginCatalog> catalog, PluginHostBackendRegistry* registry)
    : catalog_(std::move(catalog)), registry_(registry != nullptr ? registry : &PluginHostBackendRegistry::instance()) {
    editor_.onPreview = [this](
                            std::vector<uint8_t> jpeg) { setEditorPreview(dsp::EditorPreview::make(std::move(jpeg))); };
    editor_.onOpenChanged = [this](bool open) { gate_.setHoldAwake(open); };
    sr_ = sr;
    requestedBlock_ = maxBlock;
    maxBlock_ = std::min(maxBlock, kPluginMaxBlock);
    if (p) attach(std::move(p));
}

PluginEffect::PluginEffect(const dsp::PluginDescriptor& desc, double sr, int32_t maxBlock,
    PluginHostBackendRegistry& registry, std::weak_ptr<dsp::IPluginCatalog> catalog)
    : desc_(desc), catalog_(std::move(catalog)), registry_(&registry) {
    editor_.onPreview = [this](
                            std::vector<uint8_t> jpeg) { setEditorPreview(dsp::EditorPreview::make(std::move(jpeg))); };
    editor_.onOpenChanged = [this](bool open) { gate_.setHoldAwake(open); };
    name_ = desc.name;
    sr_ = sr;
    requestedBlock_ = maxBlock;
    maxBlock_ = std::min(maxBlock, kPluginMaxBlock);
    load_ = PluginLoader::instance().request(desc_, *registry_, [this](std::string& error) {
        auto inst =
            createHostedPluginInstance(*registry_, desc_, sr_, std::min(requestedBlock_, kPluginMaxBlock), &error);
        return inst != nullptr && attach(std::move(inst));
    });
}

PluginEffect::~PluginEffect() {
    if (load_) PluginLoader::instance().cancel(load_);
    if (plugin_) plugin_->setListener(nullptr);
}

bool PluginEffect::attach(std::unique_ptr<IHostedPluginInstance> p) {
    if (!p || plugin_) return false;
    plugin_ = std::move(p);
    name_ = plugin_->name();
    setSampleRate(sr_, requestedBlock_);
    if (!pendingState_.empty()) {
        plugin_->setState(pendingState_.data(), static_cast<int32_t>(pendingState_.size()));
        std::vector<uint8_t>().swap(pendingState_);
        refreshGateConfig(sr_);
    }
    plugin_->setListener(this);
    parallelRender_.store(plugin_->isParallelRenderSafe(), std::memory_order_relaxed);
    live_.store(true, std::memory_order_release);
    return true;
}

int32_t PluginEffect::pluginLoadState() const {
    return load_ ? static_cast<int32_t>(load_->state()) : 0;
}

int32_t PluginEffect::pluginLoadReasonCode() const {
    return load_ ? static_cast<int32_t>(load_->reason()) : 0;
}

std::string PluginEffect::pluginLoadReasonArg() const {
    return load_ ? load_->reasonArg() : std::string{};
}

void PluginEffect::pluginLoadAction(int32_t action) {
    if (load_) PluginLoader::instance().act(load_, static_cast<LoadAction>(action));
}

void PluginEffect::setSampleRate(double sr, int32_t maxBlock) {
    sr_ = sr;
    requestedBlock_ = maxBlock;
    maxBlock_ = std::min(maxBlock, kPluginMaxBlock);
    if (!plugin_) return;

    plugin_->configureBuses(true);
    plugin_->prepare(sr, maxBlock_);
    hasSidechain_ = plugin_->hasSidechain();
    scChanOffset_ = plugin_->sidechainChannelOffset();
    scNumChans_ = plugin_->sidechainChannelCount();

    activeStorageChans_ =
        std::clamp(std::max({2, plugin_->totalInputChannelCount(), plugin_->totalOutputChannelCount()}), 2, kMaxChans);
    for (int32_t c = 0; c < activeStorageChans_; ++c) {
        storage_[static_cast<size_t>(c)].assign(static_cast<size_t>(maxBlock_), 0.0f);
        storagePtrs_[static_cast<size_t>(c)] = storage_[static_cast<size_t>(c)].data();
    }
    stereoIn_ = plugin_->mainInputChannelCount() > 1;
    stereoOut_ = plugin_->mainOutputChannelCount() > 1;
    spare_.assign(static_cast<size_t>(maxBlock_), 0.0f);
    chanFloor_ = plugin_->minProcessChannels(kNoAllocChans);
    refreshGateConfig(sr);
}

void PluginEffect::refreshGateConfig(double sr) noexcept {
    const double tailSec = plugin_ ? plugin_->tailSeconds() : 0.0;
    hasTail_.store(plugin_ != nullptr && tailSec > 0.0, std::memory_order_relaxed);
    gate_.prepare(sr);
    gate_.setPluginTailSeconds(tailSec);
}

int32_t PluginEffect::latencySamples() const {
    return live_.load(std::memory_order_acquire) ? plugin_->latencySamples() : 0;
}

template <typename PieceFn>
void PluginEffect::runProcessGate(bool mainInSilent, int32_t frames, const float* sc, int32_t scFrames,
    const dsp::AutomationRenderContext* context, int32_t offset, PieceFn&& runPiece) {
    const bool scInActive = hasSidechain_ && sc != nullptr && scFrames > 0 &&
                            !dsp::SilenceGate::isBufferSilent(
                                sc, std::min(frames, scFrames) * 2, dsp::SilenceGate::kDefaultReleaseThreshold);
    bool skip = false;
    const uint32_t gateEpoch = gate_.beginBlock(&skip);
    if (skip && mainInSilent && !scInActive) return;

    bool outputSilent = true;
    const double sr = plugin_->sampleRate();
    const HostedAutomation automation(context, this, nullptr);
    for (int32_t off = 0; off < frames;) {
        const int32_t n = automation.beginPiece(*plugin_, transport_, offset + off, std::min(frames - off, maxBlock_));
        const float* key = sc && off < scFrames ? sc + static_cast<size_t>(off) * 2u : nullptr;
        if (!runPiece(off, n, key, scFrames - off)) { outputSilent = false; }
        off += n;
        if (!automation.active() && off < frames) advanceTransport(transport_, n, sr);
    }
    gate_.observe(!mainInSilent || scInActive || !outputSilent, frames, gateEpoch);
}

void PluginEffect::process(float* buf, int32_t frames) {
    processInterleaved(buf, frames, nullptr, 0);
}

void PluginEffect::processWithAutomation(
    float* buf, int32_t frames, const dsp::AutomationRenderContext& context, int32_t offset) {
    processInterleaved(buf, frames, &context, offset);
}

void PluginEffect::processInterleaved(
    float* buf, int32_t frames, const dsp::AutomationRenderContext* context, int32_t offset) {
    const float* sc = scBuf_;
    const int32_t scFrames = scFrames_;
    scBuf_ = nullptr;
    scFrames_ = 0;
    if (frames <= 0 || !live_.load(std::memory_order_acquire)) return;

    const bool mainInSilent =
        dsp::SilenceGate::isBufferSilent(buf, frames * 2, dsp::SilenceGate::kDefaultReleaseThreshold);
    runProcessGate(mainInSilent, frames, sc, scFrames, context, offset,
        [&](int32_t off, int32_t n, const float* scPtr, int32_t scRem) {
            return processPiece(buf + static_cast<size_t>(off) * 2u, n, scPtr, scRem);
        });
}

void PluginEffect::processPlanar(dsp::PlanarAudioSpan io, int32_t frames) {
    processPlanarBlock(io, frames, nullptr, 0);
}

void PluginEffect::processPlanarWithAutomation(
    dsp::PlanarAudioSpan io, int32_t frames, const dsp::AutomationRenderContext& context, int32_t offset) {
    processPlanarBlock(io, frames, &context, offset);
}

void PluginEffect::processPlanarBlock(
    dsp::PlanarAudioSpan io, int32_t frames, const dsp::AutomationRenderContext* context, int32_t offset) {
    const float* sc = scBuf_;
    const int32_t scFrames = scFrames_;
    scBuf_ = nullptr;
    scFrames_ = 0;
    if (frames <= 0 || !live_.load(std::memory_order_acquire) || !io.left() || !io.right()) return;

    const bool mainInSilent =
        dsp::SilenceGate::isBufferSilent(io.left(), frames, dsp::SilenceGate::kDefaultReleaseThreshold) &&
        dsp::SilenceGate::isBufferSilent(io.right(), frames, dsp::SilenceGate::kDefaultReleaseThreshold);
    runProcessGate(mainInSilent, frames, sc, scFrames, context, offset,
        [&](int32_t off, int32_t n, const float* scPtr, int32_t scRem) {
            return processPlanarPiece(io.left() + off, io.right() + off, n, scPtr, scRem);
        });
}

void PluginEffect::invokePluginBlock(int32_t frames, const float* scBuf, int32_t scFrames, float* (&ptrs)[kMaxChans],
    const float*& outL, const float*& outR) {
    if (hasSidechain_ && scBuf != nullptr && scFrames >= frames && scChanOffset_ >= 0) {
        const float scGain = math::dbToLin(renderedSidechainGain());
        if (scNumChans_ >= 2 && scChanOffset_ + 1 < activeStorageChans_) {
            float* sl = storage_[static_cast<size_t>(scChanOffset_)].data();
            float* sr = storage_[static_cast<size_t>(scChanOffset_ + 1)].data();
            for (int32_t i = 0; i < frames; ++i) {
                sl[i] = scBuf[i * 2] * scGain;
                sr[i] = scBuf[i * 2 + 1] * scGain;
            }
        } else if (scNumChans_ == 1 && scChanOffset_ < activeStorageChans_) {
            float* sm = storage_[static_cast<size_t>(scChanOffset_)].data();
            for (int32_t i = 0; i < frames; ++i) sm[i] = 0.5f * (scBuf[i * 2] + scBuf[i * 2 + 1]) * scGain;
        }
    }

    const int32_t totalChans = pluginChannelPtrs(plugin_->totalInputChannelCount(), plugin_->totalOutputChannelCount(),
        storagePtrs_.data(), activeStorageChans_, spare_.data(), frames, chanFloor_, ptrs);
    plugin_->process(ptrs, totalChans, frames, nullptr, 0, &transport_);

    outL = totalChans > 0 ? ptrs[0] : spare_.data();
    outR = (stereoOut_ && totalChans > 1) ? ptrs[1] : outL;
}

bool PluginEffect::processPiece(float* buf, int32_t frames, const float* scBuf, int32_t scFrames) {
    for (int32_t c = 0; c < activeStorageChans_; ++c) {
        std::fill_n(storage_[static_cast<size_t>(c)].data(), frames, 0.0f);
    }
    float* l = storage_[0].data();
    float* r = stereoIn_ ? storage_[1].data() : spare_.data();
    math::deinterleave(l, r, buf, frames);

    float* ptrs[kMaxChans];
    const float* ol = nullptr;
    const float* orr = nullptr;
    invokePluginBlock(frames, scBuf, scFrames, ptrs, ol, orr);
    const float mix = renderedSidechainMix();
    math::interleaveWetDryMix(buf, ol, orr, frames, mix, 1.0f - mix);
    return dsp::SilenceGate::isBufferSilent(buf, frames * 2, dsp::SilenceGate::kDefaultReleaseThreshold);
}

bool PluginEffect::processPlanarPiece(float* dstL, float* dstR, int32_t frames, const float* scBuf, int32_t scFrames) {
    for (int32_t c = 0; c < activeStorageChans_; ++c) {
        std::fill_n(storage_[static_cast<size_t>(c)].data(), frames, 0.0f);
    }
    float* l = storage_[0].data();
    std::copy_n(dstL, frames, l);
    if (stereoIn_) {
        float* r = storage_[1].data();
        std::copy_n(dstR, frames, r);
    }

    float* ptrs[kMaxChans];
    const float* ol = nullptr;
    const float* orr = nullptr;
    invokePluginBlock(frames, scBuf, scFrames, ptrs, ol, orr);
    const float mix = renderedSidechainMix();
    math::mixPlanarWetDry(dstL, dstR, ol, orr, frames, mix, 1.0f - mix);
    return dsp::SilenceGate::isBufferSilent(dstL, frames, dsp::SilenceGate::kDefaultReleaseThreshold) &&
           dsp::SilenceGate::isBufferSilent(dstR, frames, dsp::SilenceGate::kDefaultReleaseThreshold);
}

void PluginEffect::openEditor() {
    if (plugin_) editor_.open(*plugin_);
}

void PluginEffect::closeEditor() {
    editor_.close();
}

std::vector<uint8_t> PluginEffect::getState() const {
    return plugin_ ? plugin_->getState() : pendingState_;
}

void PluginEffect::setState(const uint8_t* data, int32_t size) {
    if (plugin_) {
        plugin_->setState(data, size);
        const double sr = plugin_->sampleRate() > 0.0 ? plugin_->sampleRate() : sr_;
        refreshGateConfig(sr);
    } else if (data != nullptr && size > 0) {
        pendingState_.assign(data, data + size);
    }
}

std::string PluginEffect::pluginIdentifier() const {
    if (plugin_) return plugin_->identifier();
    return desc_.identifier;
}

int32_t PluginEffect::pluginParamCount() const {
    return live_.load(std::memory_order_acquire) ? plugin_->paramCount() : 0;
}
std::string PluginEffect::pluginParamId(int32_t i) const {
    return plugin_ ? plugin_->paramId(i) : std::string{};
}
std::string PluginEffect::pluginParamName(int32_t i) const {
    return plugin_ ? plugin_->paramName(i) : std::string{};
}
std::string PluginEffect::pluginParamText(int32_t i) const {
    return plugin_ ? plugin_->paramText(i) : std::string{};
}
float PluginEffect::pluginParamDefault(int32_t i) const {
    return plugin_ ? plugin_->paramDefault(i) : 0.0f;
}
float PluginEffect::pluginParamGet(int32_t i) const {
    return live_.load(std::memory_order_acquire) ? plugin_->paramGet(i) : 0.0f;
}
void PluginEffect::pluginParamSet(int32_t i, float v) {
    if (live_.load(std::memory_order_acquire)) {
        plugin_->paramSet(i, v);
        gate_.wake();
    }
}
void PluginEffect::pluginParamAutomation(
    int32_t i, float value, const dsp::AutomationLane& lane, const dsp::AutomationRenderClock* clock) {
    if (live_.load(std::memory_order_acquire)) {
        setHostedAutomationAtStart(*plugin_, i, value, lane, clock);
        gate_.wake();
    }
}
int32_t PluginEffect::pluginParamIndexOfId(const std::string& id) const {
    return plugin_ ? plugin_->paramIndexOfId(id) : -1;
}
int32_t PluginEffect::lastTouchedPluginParam() {
    return lastTouched_.exchange(-1, std::memory_order_relaxed);
}
int32_t PluginEffect::takePluginGestureBegin() {
    return gestureBegin_.exchange(-1, std::memory_order_relaxed);
}
int32_t PluginEffect::takePluginGestureEnd() {
    return gestureEnd_.exchange(-1, std::memory_order_relaxed);
}

int32_t PluginEffect::sidechainSourceTrackId() const {
    return scTrackId_.load(std::memory_order_relaxed);
}
void PluginEffect::setSidechainSourceTrackId(int32_t id) {
    scTrackId_.store(id, std::memory_order_relaxed);
}
void PluginEffect::setSidechain(const float* interleaved, int32_t frames) {
    scBuf_ = interleaved;
    scFrames_ = frames;
}

std::shared_ptr<dsp::Device> PluginEffect::clone() const {
    dsp::PluginDescriptor desc = desc_;
    if (desc.name.empty() || desc.identifier.empty()) {
        if (!plugin_) return nullptr;
        desc = catalogDescriptionOf(catalog_.lock(), *plugin_);
    }
    auto& reg = registry_ != nullptr ? *registry_ : PluginHostBackendRegistry::instance();
    auto c = std::make_shared<PluginEffect>(desc, sr_, requestedBlock_, reg, catalog_);
    const auto st = getState();
    if (!st.empty()) c->setState(st.data(), static_cast<int32_t>(st.size()));
    c->setSleepMode(sleepMode());
    c->setSidechainGainDb(sidechainGainDb());
    c->setSidechainMix(sidechainMix());
    c->setSidechainSourceTrackId(sidechainSourceTrackId());
    return c;
}

void PluginEffect::onParameterChanged(int32_t index, float) {
    lastTouched_.store(index, std::memory_order_relaxed);
    gate_.wake();
}

void PluginEffect::onGestureBegin(int32_t index) {
    gestureBegin_.store(index, std::memory_order_relaxed);
}

void PluginEffect::onGestureEnd(int32_t index) {
    gestureEnd_.store(index, std::memory_order_relaxed);
}

} // namespace nota::pluginhost::detail
