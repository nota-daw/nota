// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginFormatRegistry — ordered thread-safe registry of plugin format backends.

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/Export.h"
#include "nota/plugins/IPluginFormatBackend.h"

#include <memory>
#include <shared_mutex>
#include <string_view>
#include <vector>

namespace nota::plugins {

class NOTA_PLUGINS_API PluginFormatRegistry {
  public:
    PluginFormatRegistry();
    ~PluginFormatRegistry();

    PluginFormatRegistry(const PluginFormatRegistry&) = delete;
    PluginFormatRegistry& operator=(const PluginFormatRegistry&) = delete;

    static PluginFormatRegistry& instance();

    void registerBackend(std::shared_ptr<IPluginFormatBackend> backend);
    bool unregisterBackend(std::string_view formatId);
    void clear();

    std::shared_ptr<IPluginFormatBackend> find(std::string_view formatId) const;
    std::vector<std::shared_ptr<IPluginFormatBackend>> orderedBackends() const;
    std::vector<plugins::PluginFormatDescriptor> listFormats() const;

  private:
    mutable std::shared_mutex mutex_;
    std::vector<std::shared_ptr<IPluginFormatBackend>> backends_;
};

/// Registers all built-in discovery format backends into the supplied registry.
NOTA_PLUGINS_API void registerBuiltinFormatBackends(PluginFormatRegistry& registry);

/// Registers all built-in discovery format backends once into PluginFormatRegistry::instance().
NOTA_PLUGINS_API void registerBuiltinFormatBackends();

} // namespace nota::plugins
