// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/plugins/PluginDescriptor.h"
#include "backends/vst2/Vst2HostBackend.h"

#include "backends/vst2/Vst2PluginInstance.h"
#include "hosting/SharedEditorGui.h"
#include "nota/core/DynamicModule.h"
#include "nota/core/Utf8Path.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/IPluginHostBackend.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <cstdint>
#include <memory>
#include <string>

namespace nota::plugins::detail {
namespace {

class Vst2HostBackend final : public IPluginHostBackend {
  public:
    plugins::PluginFormatDescriptor descriptor() const override { return plugins::vst2FormatDescriptor(); }

    bool supports(const plugins::PluginDescriptor& plugin) const override {
        return plugin.format == plugins::PluginFormatKind::Vst2 || plugin.formatName == "VST2" ||
               plugin.formatName == "VST";
    }

    void prepareOnMainThread() const override { prepareSharedEditor(); }

    bool preloadBinary(const plugins::PluginDescriptor& plugin, std::string& error) const override {
        if (plugin.fileOrIdentifier.empty()) return true;
        return core::DynamicModule::preload(
            plugin.fileOrIdentifier, core::isDirectoryUtf8(plugin.fileOrIdentifier), error);
    }

    std::unique_ptr<IHostedPluginInstance> createInstance(const plugins::PluginDescriptor& plugin, double sampleRate,
        int32_t maxBlockSize, std::string* error) const override {
        return vst2::createVst2PluginInstance(plugin, sampleRate, maxBlockSize, error);
    }
};

} // namespace

void registerVst2HostBackend(PluginHostBackendRegistry& registry) {
    registry.registerBackend(std::make_shared<Vst2HostBackend>());
}

} // namespace nota::plugins::detail
