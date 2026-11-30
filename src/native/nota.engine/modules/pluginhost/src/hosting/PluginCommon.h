// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// PluginCommon — SDK-free shared hosting helpers (channel layout, transport step, catalog lookups).

#pragma once

#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/pluginhost/IHostedPluginInstance.h"
#include "nota/pluginhost/PluginHostBackendRegistry.h"

#include <cstdint>
#include <memory>
#include <string>

namespace nota::pluginhost::detail {

constexpr int32_t kMaxChans = 64;
constexpr int32_t kNoAllocChans = 31;
constexpr int32_t kPluginMaxBlock = 4096;

int32_t pluginChannelPtrs(int32_t totalIn, int32_t totalOut, float* const* storagePtrs, int32_t haveChans, float* spare,
    int32_t frames, int32_t minChans, float* (&ptrs)[kMaxChans]);

void advanceTransport(dsp::TransportInfo& ti, int32_t frames, double sr);
void updateGlobalAudioWorkgroup(PluginHostBackendRegistry& registry, void* osWorkgroup);

bool catalogDescriptionByIndex(const std::shared_ptr<dsp::IPluginCatalog>& catalog, int32_t catalogIndex,
    bool instrumentOnly, dsp::PluginDescriptor& out);
bool catalogDescriptionById(const std::shared_ptr<dsp::IPluginCatalog>& catalog, const std::string& identifier,
    bool instrumentOnly, dsp::PluginDescriptor& out);
dsp::PluginDescriptor catalogDescriptionOf(
    const std::shared_ptr<dsp::IPluginCatalog>& catalog, const IHostedPluginInstance& p);

std::unique_ptr<IHostedPluginInstance> createHostedPluginInstance(PluginHostBackendRegistry& registry,
    const dsp::PluginDescriptor& desc, double sr, int32_t maxBlock, std::string* error = nullptr);

} // namespace nota::pluginhost::detail
