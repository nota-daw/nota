// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginHostBackendRegistry — thread-safe central registry of host backends per plug-in format.

#pragma once

#include "nota/plugins/Export.h"
#include "nota/plugins/IPluginHostBackend.h"
#include "nota/plugins/PluginDescriptor.h"

#include <memory>
#include <mutex>
#include <string_view>
#include <vector>

namespace nota::plugins {

class NOTA_PLUGINS_API PluginHostBackendRegistry final {
  public:
    static PluginHostBackendRegistry& instance();

    PluginHostBackendRegistry() = default;
    ~PluginHostBackendRegistry() = default;
    PluginHostBackendRegistry(const PluginHostBackendRegistry&) = delete;
    PluginHostBackendRegistry& operator=(const PluginHostBackendRegistry&) = delete;

    void registerBackend(std::shared_ptr<IPluginHostBackend> backend);
    void unregisterBackend(std::string_view formatId);
    void clear();

    [[nodiscard]] std::shared_ptr<IPluginHostBackend> find(std::string_view formatId) const;
    [[nodiscard]] std::shared_ptr<IPluginHostBackend> findForPlugin(const PluginDescriptor& plugin) const;
    [[nodiscard]] std::vector<std::shared_ptr<IPluginHostBackend>> orderedBackends() const;
    [[nodiscard]] std::vector<PluginFormatDescriptor> listFormats() const;

  private:
    mutable std::mutex mutex_;
    std::vector<std::shared_ptr<IPluginHostBackend>> backends_;
};

/// Registers all built-in host backends into the supplied registry.
NOTA_PLUGINS_API void registerBuiltinHostBackends(PluginHostBackendRegistry& registry);

/// Registers all built-in host backends once into the default PluginSystem registry.
NOTA_PLUGINS_API void registerBuiltinHostBackends();

} // namespace nota::plugins
