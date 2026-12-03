// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// JuceHostBackend — private JUCE plugin backend (VST3, macOS AudioUnit) implementing IPluginHostBackend.

#pragma once

#include "nota/dsp/PluginContracts.h"
#include "nota/pluginhost/IPluginHostBackend.h"

namespace nota::pluginhost {
class PluginHostBackendRegistry;
} // namespace nota::pluginhost

namespace nota::pluginhost::detail {

void registerJuceHostBackends(PluginHostBackendRegistry& registry);
bool juceDescriptionFromDescriptor(const dsp::PluginDescriptor& pd, void* outJucePluginDescription);
void setJuceAudioWorkgroup(void* osWorkgroup);

} // namespace nota::pluginhost::detail
