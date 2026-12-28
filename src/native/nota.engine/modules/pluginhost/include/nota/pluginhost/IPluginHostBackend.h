// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// IPluginHostBackend — SDK-agnostic plug-in runtime factory for a plug-in format (VST3, AU, VST2, LV2, CLAP).

#pragma once

#include "nota/dsp/PluginContracts.h"
#include "nota/pluginhost/Export.h"
#include "nota/pluginhost/IHostedPluginInstance.h"

#include <cstdint>
#include <memory>
#include <string>

namespace nota::pluginhost {

class NOTA_PLUGINHOST_API IPluginHostBackend {
  public:
    virtual ~IPluginHostBackend();

    [[nodiscard]] virtual dsp::PluginFormatDescriptor descriptor() const = 0;
    [[nodiscard]] virtual bool supports(const dsp::PluginDescriptor& plugin) const = 0;
    // Called on the control thread before the loader starts background work.
    virtual void prepareOnMainThread() const {}
    // Dispatch pending work for instances on this thread. True requests latency compensation.
    [[nodiscard]] virtual bool serviceMainThread() { return false; }
    virtual void updateAudioWorkgroup(void* /*workgroup*/) {}
    virtual bool preloadBinary(const dsp::PluginDescriptor& plugin, std::string& error) const = 0;
    [[nodiscard]] virtual std::unique_ptr<IHostedPluginInstance> createInstance(
        const dsp::PluginDescriptor& plugin, double sampleRate, int32_t maxBlockSize, std::string* error) const = 0;
};

} // namespace nota::pluginhost
