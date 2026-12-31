// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// JuceHostBackend — private JUCE plugin backend (VST3, macOS AudioUnit) implementing IPluginHostBackend.

#pragma once

#include "nota/plugins/PluginDescriptor.h"

namespace nota::plugins {
class PluginHostBackendRegistry;
} // namespace nota::plugins

namespace nota::plugins::detail {

void registerJuceHostBackends(PluginHostBackendRegistry& registry);
bool juceDescriptionFromDescriptor(const plugins::PluginDescriptor& pd, void* outJucePluginDescription);

} // namespace nota::plugins::detail
