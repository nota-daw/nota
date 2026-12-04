// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Vst2PluginInstance — native JUCE-free VST2 instance factory over Xaymar/vst2sdk.

#pragma once

#include "nota/dsp/PluginContracts.h"
#include "nota/pluginhost/IHostedPluginInstance.h"

#include <cstdint>
#include <memory>
#include <string>

namespace nota::pluginhost::detail::vst2 {

[[nodiscard]] std::unique_ptr<IHostedPluginInstance> createVst2PluginInstance(
    const dsp::PluginDescriptor& plugin, double sampleRate, int32_t maxBlockSize, std::string* error);

} // namespace nota::pluginhost::detail::vst2
