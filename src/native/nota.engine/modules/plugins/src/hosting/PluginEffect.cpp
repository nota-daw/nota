// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/plugins/IPluginLookup.h"
#include "nota/plugins/PluginDescriptor.h"
#include "hosting/PluginEffect.h"

#include "ara/AraArchive.h"
#include "ara/AraClipPlayer.h"
#include "ara/AraDocument.h"
#include "hosting/PluginCommon.h"
#include "hosting/PluginLoader.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/EditorPreview.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/AudioSpan.h"
#include "nota/dsp/rt/SilenceGate.h"
#include "nota/math/FastMath.h"
#include "nota/math/StereoOps.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <algorithm>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace nota::plugins::detail {
namespace {
uint64_t nextAraId() {
    static std::atomic<uint64_t> next{0};
    return ++next;
}
} // namespace

PluginEffect::PluginEffect(std::unique_ptr<IHostedPluginInstance> p, double sr, int32_t maxBlock,
    std::weak_ptr<const plugins::IPluginLookup> catalog, PluginHostBackendRegistry* registry)
    : catalog_(std::move(catalog)), registry_(registry != nullptr ? registry : &PluginHostBackendRegistry::instance()),
      araId_(nextAraId()) {
    editor_.onPreview = [this](
                            std::vector<uint8_t> jpeg) { setEditorPreview(dsp::EditorPreview::make(std::move(jpeg))); };
    editor_.onOpenChanged = [this](bool open) { gate_.setHoldAwake(open); };
    sr_ = sr;
    requestedBlock_ = maxBlock;
    maxBlock_ = std::min(maxBlock, kPluginMaxBlock);
    if (p) attach(std::move(p));
}

PluginEffect::PluginEffect(const plugins::PluginDescriptor& desc, double sr, int32_t maxBlock,
    PluginHostBackendRegistry& registry, std::weak_ptr<const plugins::IPluginLookup> catalog,
    std::shared_ptr<PluginHostBackendRegistry> registryOwner)
    : desc_(desc), catalog_(std::move(catalog)), registryOwner_(std::move(registryOwner)), registry_(&registry),
      araId_(nextAraId()) {
    editor_.onPreview = [this](
                            std::vector<uint8_t> jpeg) { setEditorPreview(dsp::EditorPreview::make(std::move(jpeg))); };
    editor_.onOpenChanged = [this](bool open) { gate_.setHoldAwake(open); };
    name_ = desc.name;
    sr_ = sr;
    requestedBlock_ = maxBlock;
    maxBlock_ = std::min(maxBlock, kPluginMaxBlock);
    load_ = PluginLoader::instance().request(desc_, *registry_, [this](std::string& error) {
        if (isMissing(desc_)) { // installed and scanned since?
            const auto catalog = catalog_.lock();
            plugins::PluginDescriptor found;
            if (!catalog || !catalogDescriptionById(catalog, desc_.identifier, false, found)) return false;
            desc_ = std::move(found);
            if (const auto backend = registry_->findForPlugin(desc_)) backend->prepareOnMainThread();
        }
        auto inst = createHostedPluginInstance(*registry_, desc_, sr_, HostedProcessBuffer::framesPerCall, &error);
        return inst != nullptr && attach(std::move(inst));
    });
}

PluginEffect::~PluginEffect() {
    if (load_) PluginLoader::instance().cancel(load_);
    if (plugin_) dropInstance();
}

void PluginEffect::dropInstance() {
    editor_.close();
    editor_.window.reset(); // a hidden one still holds the instance's editor
    plugin_->setListener(nullptr);
    if (ara_) {
        ara_->prepareAgain = nullptr;
        ara_->unbind();
    }
    plugin_.reset();
    ara_.reset();
}

bool PluginEffect::attach(std::unique_ptr<IHostedPluginInstance> p) {
    if (!p || plugin_) return false;
    plugin_ = std::move(p);
    name_ = plugin_->name();
    // The document comes before anything else the instance is asked (specs/155).
    araTried_ = araWanted_;
    if (araWanted_) ara_ = AraClipPlayer::bind(*plugin_, araId_);
    plugin_->setNonRealtime(nonRealtime_.load(std::memory_order_acquire), /*reprepare=*/false);
    setSampleRate(sr_, requestedBlock_);
    if (!plugin_->ready()) {
        dropInstance();
        return false;
    }
    if (ara_) {
        ara_->probe();
        setSampleRate(sr_, requestedBlock_); // forgets the sound of the probe
        ara_->prepareAgain = [this] {
            plugin_->prepare(sr_, HostedProcessBuffer::framesPerCall);
            processBuffer_.prepare(plugin_->paramCount());
            ara_->latencyChanged();
        };
    }
    if (!pendingState_.empty()) {
        // One that lost the track's clips still brings the packed state of the document it had.
        if (!restoreState(pendingState_.data(), static_cast<int32_t>(pendingState_.size())) && !araWanted_) {
            dropInstance();
            return false;
        }
        std::vector<uint8_t>().swap(pendingState_);
        refreshGateConfig(sr_);
    }
    plugin_->setListener(this);
    parallelRender_.store(plugin_->isParallelRenderSafe(), std::memory_order_relaxed);
    live_.store(true, std::memory_order_release);
    return true;
}

int32_t PluginEffect::pluginLoadState() const {
    if (live_.load(std::memory_order_acquire) && !plugin_->ready()) return static_cast<int32_t>(LoadState::Failed);
    if (!load_) return 0;
    if (!resident_ && load_->state() != LoadState::Failed) return static_cast<int32_t>(LoadState::Unloaded);
    return static_cast<int32_t>(load_->state());
}

// Only one loaded from the catalog can come back, so one handed a ready instance keeps it.
dsp::PluginResidency PluginEffect::setPluginResident(bool resident) {
    if (!load_) return dsp::PluginResidency::Settled;
    // Detach only after the last render that could have seen the failed instance.
    if (retryPending_) {
        resident_ = resident;
        return dsp::PluginResidency::ReleaseDue;
    }
    if (resident != resident_) {
        resident_ = resident;
        if (!resident) {
            live_.store(false, std::memory_order_release);
            editor_.close();
            if (!plugin_) PluginLoader::instance().hold(load_);
        } else if (plugin_) {
            live_.store(true, std::memory_order_release);
            gate_.wake();
            return dsp::PluginResidency::Restored;
        } else {
            PluginLoader::instance().resume(load_);
        }
    }
    return !resident_ && plugin_ ? dsp::PluginResidency::ReleaseDue : dsp::PluginResidency::Settled;
}

bool PluginEffect::releasePlugin() {
    if ((resident_ && !retryPending_) || !plugin_) return false;
    if (!tryGetState(pendingState_)) {
        retryPending_ = false;
        live_.store(resident_, std::memory_order_release);
        return false;
    }
    araKept_.clear();
    dropInstance();
    auto& loader = PluginLoader::instance();
    loader.hold(load_);
    retryPending_ = false;
    if (resident_) loader.resume(load_);
    return true;
}

int32_t PluginEffect::pluginLoadReasonCode() const {
    return load_ ? static_cast<int32_t>(load_->reason()) : 0;
}

std::string PluginEffect::pluginLoadReasonArg() const {
    return load_ ? load_->reasonArg() : std::string{};
}

void PluginEffect::pluginLoadAction(int32_t action) {
    if (!load_) return;
    if (static_cast<LoadAction>(action) == LoadAction::TryAgain && plugin_ && !plugin_->ready()) {
        live_.store(false, std::memory_order_release);
        editor_.close();
        retryPending_ = true;
        return;
    }
    PluginLoader::instance().act(load_, static_cast<LoadAction>(action));
}

void PluginEffect::setSampleRate(double sr, int32_t maxBlock) {
    sr_ = sr;
    requestedBlock_ = maxBlock;
    maxBlock_ = std::min(maxBlock, kPluginMaxBlock);
    if (!plugin_) return;

    plugin_->configureBuses(true);
    dryDelay_.fill({});
    dryPosition_ = 0;
    processBuffer_.prepare(plugin_->paramCount());
    plugin_->prepare(sr, HostedProcessBuffer::framesPerCall);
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
    if (ara_) ara_->prepared(maxBlock_);
    refreshGateConfig(sr);
}

void PluginEffect::setNonRealtime(bool nonRealtime, bool reprepare) {
    nonRealtime_.store(nonRealtime, std::memory_order_release);
    if (!live_.load(std::memory_order_acquire) || !plugin_) return;
    plugin_->setNonRealtime(nonRealtime, reprepare);
    if (reprepare) {
        dryDelay_.fill({});
        dryPosition_ = 0;
        processBuffer_.prepare(plugin_->paramCount());
        if (ara_) ara_->latencyChanged();
        refreshGateConfig(sr_);
        gate_.wake();
    }
}

void PluginEffect::refreshGateConfig(double sr) noexcept {
    const double tailSec = plugin_ ? plugin_->tailSeconds() : 0.0;
    hasTail_.store(plugin_ != nullptr && tailSec > 0.0, std::memory_order_relaxed);
    gate_.prepare(sr);
    gate_.setPluginTailSeconds(tailSec);
}

int32_t PluginEffect::latencySamples() const {
    return live_.load(std::memory_order_acquire) ? plugin_->latencySamples() + HostedProcessBuffer::framesPerCall : 0;
}

template <typename PieceFn>
void PluginEffect::runProcessGate(
    bool mainInSilent, int32_t frames, const float* sc, int32_t scFrames, PieceFn&& runPiece) {
    const bool scInActive = hasSidechain_ && sc != nullptr && scFrames > 0 &&
                            !dsp::SilenceGate::isBufferSilent(
                                sc, std::min(frames, scFrames) * 2, dsp::SilenceGate::kDefaultReleaseThreshold);
    bool skip = false;
    const uint32_t gateEpoch = gate_.beginBlock(&skip);
    if (skip && mainInSilent && !scInActive) return;

    bool outputSilent = true;
    const double sr = plugin_->sampleRate();
    for (int32_t off = 0; off < frames;) {
        const int32_t n = std::min(frames - off, maxBlock_);
        if (!runPiece(off, n, sc != nullptr ? sc + static_cast<size_t>(off) * 2u : nullptr, scFrames - off)) {
            outputSilent = false;
        }
        off += n;
        if (off < frames) advanceTransport(transport_, n, sr);
    }
    gate_.observe(!mainInSilent || scInActive || !outputSilent, frames, gateEpoch);
}

void PluginEffect::process(float* buf, int32_t frames) {
    const float* sc = scBuf_;
    const int32_t scFrames = scFrames_;
    scBuf_ = nullptr;
    scFrames_ = 0;
    if (frames <= 0 || !live_.load(std::memory_order_acquire)) return;
    const AraTurn turn(ara_.get());
    if (araPlaysClips()) {
        ara_->process(buf, frames, transport_, processBuffer_, turn.open());
        return;
    }
    if (!turn.open()) return;

    const bool mainInSilent =
        dsp::SilenceGate::isBufferSilent(buf, frames * 2, dsp::SilenceGate::kDefaultReleaseThreshold);
    runProcessGate(mainInSilent, frames, sc, scFrames, [&](int32_t off, int32_t n, const float* scPtr, int32_t scRem) {
        return processPiece(buf + static_cast<size_t>(off) * 2u, n, scPtr, scRem);
    });
}

void PluginEffect::processPlanar(dsp::PlanarAudioSpan io, int32_t frames) {
    const float* sc = scBuf_;
    const int32_t scFrames = scFrames_;
    scBuf_ = nullptr;
    scFrames_ = 0;
    if (frames <= 0 || !live_.load(std::memory_order_acquire) || !io.left() || !io.right()) return;
    const AraTurn turn(ara_.get());
    if (!turn.open()) return;

    const bool mainInSilent =
        dsp::SilenceGate::isBufferSilent(io.left(), frames, dsp::SilenceGate::kDefaultReleaseThreshold) &&
        dsp::SilenceGate::isBufferSilent(io.right(), frames, dsp::SilenceGate::kDefaultReleaseThreshold);
    runProcessGate(mainInSilent, frames, sc, scFrames, [&](int32_t off, int32_t n, const float* scPtr, int32_t scRem) {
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
    processBuffer_.process(*plugin_, ptrs, totalChans, frames, nullptr, 0, transport_);

    outL = totalChans > 0 ? ptrs[0] : spare_.data();
    outR = (stereoOut_ && totalChans > 1) ? ptrs[1] : outL;
}

void PluginEffect::mixDelayedDry(
    float* left, float* right, int stride, const float* wetLeft, const float* wetRight, int frames) {
    const float mix = renderedSidechainMix();
    for (int i = 0; i < frames; ++i) {
        const auto dry = std::exchange(dryDelay_[dryPosition_], DryFrame{left[i * stride], right[i * stride], mix});
        dryPosition_ = (dryPosition_ + 1) % dryDelay_.size();
        left[i * stride] = dry.left * (1.0f - dry.mix) + wetLeft[i] * dry.mix;
        right[i * stride] = dry.right * (1.0f - dry.mix) + wetRight[i] * dry.mix;
    }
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
    mixDelayedDry(buf, buf + 1, 2, ol, orr, frames);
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
    mixDelayedDry(dstL, dstR, 1, ol, orr, frames);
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
    std::vector<uint8_t> out;
    (void)tryGetState(out);
    return out;
}

bool PluginEffect::tryGetState(std::vector<uint8_t>& out, bool) const {
    if (!plugin_) {
        out = pendingState_;
        return true;
    }
    std::vector<uint8_t> state;
    if (!plugin_->tryGetState(state)) return false;
    auto archives = ara_ ? ara_->document().store() : araKept_;
    out = archives.empty() ? std::move(state) : packAraState({std::move(state), std::move(archives)});
    return true;
}

bool PluginEffect::restoreState(const uint8_t* data, int32_t size) {
    AraState state;
    if (!unpackAraState(data, size, state)) return plugin_->restoreState(data, size);
    const bool restored =
        state.plugin.empty() || plugin_->restoreState(state.plugin.data(), static_cast<int32_t>(state.plugin.size()));
    if (ara_) ara_->document().load(std::move(state.archives));
    else
        araKept_ = std::move(state.archives);
    return restored;
}

void PluginEffect::setState(const uint8_t* data, int32_t size) {
    if (plugin_) {
        restoreState(data, size);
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
void PluginEffect::setRenderPluginParam(int32_t i, float v) {
    if (live_.load(std::memory_order_acquire)) {
        processBuffer_.setRenderParameter(i, v);
        gate_.wake();
    }
}

void PluginEffect::pluginParamSet(int32_t i, float v) {
    if (live_.load(std::memory_order_acquire)) {
        plugin_->paramSet(i, v);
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
    plugins::PluginDescriptor desc = desc_;
    if (desc.name.empty() || desc.identifier.empty()) {
        if (!plugin_) return nullptr;
        desc = catalogDescriptionOf(catalog_.lock(), *plugin_);
    }
    std::vector<uint8_t> st;
    if (!tryGetState(st)) return nullptr;
    auto& reg = registry_ != nullptr ? *registry_ : PluginHostBackendRegistry::instance();
    auto c = std::make_shared<PluginEffect>(desc, sr_, requestedBlock_, reg, catalog_, registryOwner_);
    if (!st.empty()) c->setState(st.data(), static_cast<int32_t>(st.size()));
    c->setSleepMode(sleepMode());
    if (!resident_) c->setPluginResident(false); // a copy of one that is off doesn't load either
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

} // namespace nota::plugins::detail
