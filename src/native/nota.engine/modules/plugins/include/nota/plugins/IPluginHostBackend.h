// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// IPluginHostBackend — SDK-agnostic plug-in runtime factory for a plug-in format (VST3, AU, VST2, LV2, CLAP).

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/Export.h"
#include "nota/plugins/IHostedPluginInstance.h"

#include <cstdint>
#include <memory>
#include <string>

namespace nota::plugins {

class NOTA_PLUGINS_API IPluginHostBackend {
  public:
    virtual ~IPluginHostBackend();

    [[nodiscard]] virtual plugins::PluginFormatDescriptor descriptor() const = 0;
    [[nodiscard]] virtual bool supports(const plugins::PluginDescriptor& plugin) const = 0;
    // Called on the control thread before the loader starts background work.
    virtual void prepareOnMainThread() const {}
    // Dispatch pending work for instances on this thread. True requests latency compensation.
    [[nodiscard]] virtual bool serviceMainThread() { return false; }
    virtual void updateAudioWorkgroup(void* /*workgroup*/) {}
    virtual bool preloadBinary(const plugins::PluginDescriptor& plugin, std::string& error) const = 0;
    [[nodiscard]] virtual std::unique_ptr<IHostedPluginInstance> createInstance(
        const plugins::PluginDescriptor& plugin, double sampleRate, int32_t maxBlockSize, std::string* error) const = 0;
};

} // namespace nota::plugins
