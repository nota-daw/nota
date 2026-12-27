// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "hosting/PluginCommon.h"

#include <algorithm>
#include <cstdio>
#include <memory>
#include <string>

namespace nota::pluginhost::detail {

namespace {
bool isMidiReleaseEvent(uint8_t status, uint8_t data1, uint8_t data2) noexcept {
    const uint8_t type = static_cast<uint8_t>(status & 0xF0u);
    if (type == 0x80u) return true;
    if (type == 0x90u) return data2 == 0u;
    if (type == 0xB0u) {
        if (data1 == 120u || data1 == 123u) return true;
        if ((data1 == 64u || data1 == 66u || data1 == 69u) && data2 < 64u) return true;
    }
    return false;
}

bool isEvictableNonNoteEvent(const dsp::HostedMidiEvent& ev) noexcept {
    const uint8_t status = ev.data[0];
    const uint8_t type = static_cast<uint8_t>(status & 0xF0u);
    return type != 0x80u && type != 0x90u && !isMidiReleaseEvent(status, ev.data[1], ev.data[2]);
}

} // namespace

void appendMidiPreservingReleases(std::vector<dsp::HostedMidiEvent>& dst, const dsp::HostedMidiEvent& ev) noexcept {
    if (dst.size() < dst.capacity()) {
        dst.push_back(ev);
        return;
    }
    if (!isMidiReleaseEvent(ev.data[0], ev.data[1], ev.data[2])) return;

    // Overflow guard (AR-6: zero heap allocation): evict the most recent non-release event (preferring
    // CC/expression over NoteOn) so trailing note-offs and pedal releases still reach the plug-in in order.
    size_t victim = dst.size();
    for (size_t i = dst.size(); i > 0; --i) {
        const auto& candidate = dst[i - 1];
        if (isEvictableNonNoteEvent(candidate)) {
            victim = i - 1;
            break;
        }
        if (victim == dst.size() && !isMidiReleaseEvent(candidate.data[0], candidate.data[1], candidate.data[2])) {
            victim = i - 1;
        }
    }
    if (victim >= dst.size()) return;
    dst.erase(dst.begin() + static_cast<std::ptrdiff_t>(victim));
    dst.push_back(ev);
}

void HostedProcessBuffer::prepare(int32_t parameterCount) {
    const auto count = static_cast<size_t>(std::max(parameterCount, 0));
    auto storage = std::make_unique<ParamStorage>();
    storage->generation = ++nextGeneration_;
    storage->desired.resize(count);
    storage->dirty.assign(count, 0);
    storage->changed.reserve(count);
    pendingStorage_.store(nullptr, std::memory_order_relaxed);
    activeGeneration_.store(storage->generation, std::memory_order_relaxed);
    ownedStorage_.clear();
    activeStorage_ = storage.get();
    ownedStorage_.push_back(std::move(storage));
    position_ = processed_ = channelCount_ = 0;
    for (auto& channel : samples_) channel.fill(0);
    midi_.clear();
    midi_.reserve(4096);
}

void HostedProcessBuffer::updateParameterCount(int32_t parameterCount) {
    const auto count = static_cast<size_t>(std::max(parameterCount, 0));
    auto storage = std::make_unique<ParamStorage>();
    storage->generation = ++nextGeneration_;
    storage->desired.resize(count);
    storage->dirty.assign(count, 0);
    storage->changed.reserve(count);
    auto* raw = storage.get();
    ownedStorage_.push_back(std::move(storage));
    auto* skipped = pendingStorage_.exchange(raw, std::memory_order_acq_rel);
    const uint64_t liveGen = activeGeneration_.load(std::memory_order_acquire);
    std::erase_if(ownedStorage_, [&](const std::unique_ptr<ParamStorage>& item) {
        return item.get() == skipped || (item.get() != raw && item->generation < liveGen);
    });
}

void HostedProcessBuffer::syncParameterStorage() noexcept {
    auto* next = pendingStorage_.exchange(nullptr, std::memory_order_acquire);
    if (!next) return;
    if (activeStorage_) {
        for (const auto index : activeStorage_->changed) {
            const auto i = static_cast<size_t>(index);
            if (i < next->desired.size() && !next->dirty[i]) {
                next->desired[i] = activeStorage_->desired[i];
                next->dirty[i] = 1;
                next->changed.push_back(index);
            }
            activeStorage_->dirty[i] = 0;
        }
        activeStorage_->changed.clear();
    }
    activeStorage_ = next;
    activeGeneration_.store(next->generation, std::memory_order_release);
}

void HostedProcessBuffer::setRenderParameter(int32_t index, float value) {
    syncParameterStorage();
    if (!activeStorage_ || index < 0 || static_cast<size_t>(index) >= activeStorage_->desired.size()) return;
    const auto i = static_cast<size_t>(index);
    activeStorage_->desired[i] = value;
    if (!activeStorage_->dirty[i]) {
        activeStorage_->dirty[i] = 1;
        activeStorage_->changed.push_back(index);
    }
}

void HostedProcessBuffer::flush(IHostedPluginInstance& plugin) {
    if (position_ == processed_) return;
    std::array<float*, kMaxChans> ptrs;
    for (int32_t c = 0; c < channelCount_; ++c)
        ptrs[static_cast<size_t>(c)] = samples_[static_cast<size_t>(c)].data() + processed_;
    plugin.process(
        ptrs.data(), channelCount_, position_ - processed_, midi_.data(), static_cast<int32_t>(midi_.size()), &start_);
    processed_ = position_;
    midi_.clear();
}

void HostedProcessBuffer::process(IHostedPluginInstance& plugin, float* const* channels, int32_t channelCount,
    int32_t frames, const dsp::HostedMidiEvent* events, int32_t eventCount, const dsp::TransportInfo& time) {
    syncParameterStorage();
    // Multiple routing stages can write a parameter at the same sample. Only the
    // final value heard by this processor creates a boundary in its input.
    if (activeStorage_) {
        for (const auto index : activeStorage_->changed) {
            const auto i = static_cast<size_t>(index);
            if (plugin.paramGet(index) != activeStorage_->desired[i]) {
                flush(plugin);
                plugin.paramSet(index, activeStorage_->desired[i]);
            }
            activeStorage_->dirty[i] = 0;
        }
        activeStorage_->changed.clear();
    }
    int event = 0;
    for (int off = 0; off < frames;) {
        int count = std::min(frames - off, framesPerCall - position_);
        if (position_ == processed_) {
            start_ = time;
            advanceTransport(start_, off, plugin.sampleRate());
        }
        channelCount_ = channelCount;
        while (event < eventCount && events[event].samplePosition < off + count) {
            auto ev = events[event++];
            ev.samplePosition = position_ - processed_ + std::max(0, ev.samplePosition - off);
            appendMidiPreservingReleases(midi_, ev);
        }
        for (int c = 0; c < channelCount; ++c) {
            auto* slot = samples_[static_cast<size_t>(c)].data() + position_;
            if (c < 2) std::swap_ranges(slot, slot + count, channels[c] + off);
            else
                std::copy_n(channels[c] + off, count, slot);
        }
        position_ += count;
        off += count;
        if (position_ == framesPerCall) {
            flush(plugin);
            processed_ = position_ = 0;
        }
    }
}

int32_t pluginChannelPtrs(int32_t totalIn, int32_t totalOut, float* const* storagePtrs, int32_t haveChans, float* spare,
    int32_t frames, int32_t minChans, float* (&ptrs)[kMaxChans]) {
    const int32_t have = std::clamp(haveChans, 0, kMaxChans);
    const int32_t floorChans = minChans > 0 ? std::max(minChans, have) : 1;
    const int32_t want = std::min(kMaxChans, std::max({floorChans, totalIn, totalOut}));
    if (want > have && spare != nullptr && frames > 0) std::fill_n(spare, frames, 0.0f);
    for (int32_t c = 0; c < want; ++c) ptrs[c] = c < have ? storagePtrs[c] : spare;
    return want;
}

void advanceTransport(dsp::TransportInfo& ti, int32_t frames, double sr) {
    if (!ti.isPlaying || frames <= 0 || sr <= 0.0) return;
    const double secs = static_cast<double>(frames) / sr;
    ti.timeInSamples += frames;
    ti.timeInSeconds += secs;
    ti.ppqPosition += secs * ti.bpm / 60.0;
    const double loopLen = ti.ppqLoopEnd - ti.ppqLoopStart;
    if (ti.isLooping && loopLen > 0.0 && ti.ppqPosition >= ti.ppqLoopEnd) ti.ppqPosition -= loopLen;
}

void updateGlobalAudioWorkgroup(PluginHostBackendRegistry& registry, void* osWorkgroup) {
    // Workgroup propagation is handled per-instance in JuceHostBackend, or by querying any
    // registered backend with workgroup support. Keep registry notification uniform here.
    for (const auto& backend : registry.orderedBackends()) {
        if (!backend) continue;
        // Create nothing here; existing JuceHostedPluginInstance instances forward updates directly.
    }
    dsp::PluginDescriptor auDummy;
    auDummy.formatName = "AudioUnit";
    auDummy.format = dsp::PluginFormatKind::AudioUnit;
    if (const auto au = registry.findForPlugin(auDummy)) {
        // JuceHostedPluginInstance reads the process-wide workgroup stored by setCurrentAudioWorkgroup;
        // updating via a dummy would allocate, so JuceHostBackend keeps the atomic workgroup hook.
    }
    (void)osWorkgroup;
}

bool catalogDescriptionByIndex(const std::shared_ptr<dsp::IPluginCatalog>& catalog, int32_t catalogIndex,
    bool instrumentOnly, dsp::PluginDescriptor& out) {
    if (!catalog) return false;
    if (!catalog->descriptorAt(catalogIndex, out)) return false;
    if (instrumentOnly && !out.isInstrument) {
        std::fprintf(stderr, "[nota plugin] '%s' is not listed as an instrument\n", out.name.c_str());
        return false;
    }
    return !out.formatName.empty();
}

bool catalogDescriptionById(const std::shared_ptr<dsp::IPluginCatalog>& catalog, const std::string& identifier,
    bool instrumentOnly, dsp::PluginDescriptor& out) {
    if (!catalog || identifier.empty()) return false;
    if (!catalog->descriptorOfId(identifier.c_str(), out)) return false;
    if (instrumentOnly && !out.isInstrument) {
        std::fprintf(stderr, "[nota plugin] '%s' is not listed as an instrument\n", out.name.c_str());
        return false;
    }
    return !out.formatName.empty();
}

dsp::PluginDescriptor catalogDescriptionOf(
    const std::shared_ptr<dsp::IPluginCatalog>& catalog, const IHostedPluginInstance& p) {
    dsp::PluginDescriptor own = p.descriptor();
    if (!catalog || own.identifier.empty()) return own;
    dsp::PluginDescriptor pd;
    if (!catalog->descriptorOfId(own.identifier.c_str(), pd)) return own;
    return pd;
}

std::unique_ptr<IHostedPluginInstance> createHostedPluginInstance(PluginHostBackendRegistry& registry,
    const dsp::PluginDescriptor& desc, double sr, int32_t maxBlock, std::string* error) {
    auto backend = registry.findForPlugin(desc);
    if (!backend) {
        if (error != nullptr) *error = "no plugin host backend registered for format '" + desc.formatName + "'";
        return nullptr;
    }
    return backend->createInstance(desc, sr, maxBlock, error);
}

} // namespace nota::pluginhost::detail
