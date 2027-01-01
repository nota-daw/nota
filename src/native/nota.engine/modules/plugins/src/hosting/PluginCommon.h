// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginCommon — SDK-free shared hosting helpers (channel layout, transport step, catalog lookups).

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/IPluginLookup.h"

#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <array>
#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::plugins::detail {

constexpr int32_t kMaxChans = 64;
constexpr int32_t kNoAllocChans = 31;
constexpr int32_t kPluginMaxBlock = 4096;

void appendMidiPreservingReleases(std::vector<dsp::HostedMidiEvent>& dst, const dsp::HostedMidiEvent& event) noexcept;

class HostedProcessBuffer {
  public:
    static constexpr int32_t framesPerCall = 64;
    void prepare(int32_t parameterCount);
    void updateParameterCount(int32_t parameterCount);
    void setRenderParameter(int32_t index, float value);
    void process(IHostedPluginInstance& plugin, float* const* channels, int32_t channelCount, int32_t frames,
        const dsp::HostedMidiEvent* events, int32_t eventCount, const dsp::TransportInfo& time);
    void flush(IHostedPluginInstance& plugin);

  private:
    struct ParamStorage {
        uint64_t generation = 0;
        std::vector<float> desired;
        std::vector<uint8_t> dirty;
        std::vector<int32_t> changed;
    };
    void syncParameterStorage() noexcept;

    std::array<std::array<float, framesPerCall>, kMaxChans> samples_{};
    std::vector<dsp::HostedMidiEvent> midi_;
    // Owned exclusively by the control thread; active_ is read/mutated only on the audio thread.
    std::vector<std::unique_ptr<ParamStorage>> ownedStorage_;
    uint64_t nextGeneration_ = 0;
    ParamStorage* activeStorage_ = nullptr;
    std::atomic<ParamStorage*> pendingStorage_{nullptr};
    std::atomic<uint64_t> activeGeneration_{0};
    dsp::TransportInfo start_{};
    int32_t position_ = 0, processed_ = 0, channelCount_ = 0;
};

int32_t pluginChannelPtrs(int32_t totalIn, int32_t totalOut, float* const* storagePtrs, int32_t haveChans, float* spare,
    int32_t frames, int32_t minChans, float* (&ptrs)[kMaxChans]);

void advanceTransport(dsp::TransportInfo& ti, int32_t frames, double sr);

bool catalogDescriptionByIndex(const std::shared_ptr<const plugins::IPluginLookup>& catalog, int32_t catalogIndex,
    bool instrumentOnly, plugins::PluginDescriptor& out);
bool catalogDescriptionById(const std::shared_ptr<const plugins::IPluginLookup>& catalog, const std::string& identifier,
    bool instrumentOnly, plugins::PluginDescriptor& out);
plugins::PluginDescriptor catalogDescriptionOf(
    const std::shared_ptr<const plugins::IPluginLookup>& catalog, const IHostedPluginInstance& p);

std::unique_ptr<IHostedPluginInstance> createHostedPluginInstance(PluginHostBackendRegistry& registry,
    const plugins::PluginDescriptor& desc, double sr, int32_t maxBlock, std::string* error = nullptr);

} // namespace nota::plugins::detail
