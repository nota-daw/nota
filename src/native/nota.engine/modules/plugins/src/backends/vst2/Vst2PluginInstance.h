// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Vst2PluginInstance — native JUCE-free VST2 instance factory over Xaymar/vst2sdk.

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/IHostedPluginInstance.h"

#include <cstdint>
#include <memory>
#include <string>

namespace nota::plugins::detail::vst2 {

[[nodiscard]] std::unique_ptr<IHostedPluginInstance> createVst2PluginInstance(
    const plugins::PluginDescriptor& plugin, double sampleRate, int32_t maxBlockSize, std::string* error);

} // namespace nota::plugins::detail::vst2
