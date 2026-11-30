// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// PluginHostBackendRegistry — thread-safe central registry of host backends per plug-in format.

#pragma once

#include "nota/dsp/PluginContracts.h"
#include "nota/pluginhost/Export.h"
#include "nota/pluginhost/IPluginHostBackend.h"

#include <memory>
#include <mutex>
#include <string_view>
#include <vector>

namespace nota::pluginhost {

class NOTA_PLUGINHOST_API PluginHostBackendRegistry final {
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
    [[nodiscard]] std::shared_ptr<IPluginHostBackend> findForPlugin(const dsp::PluginDescriptor& plugin) const;
    [[nodiscard]] std::vector<std::shared_ptr<IPluginHostBackend>> orderedBackends() const;
    [[nodiscard]] std::vector<dsp::PluginFormatDescriptor> listFormats() const;

  private:
    mutable std::mutex mutex_;
    std::vector<std::shared_ptr<IPluginHostBackend>> backends_;
};

/// Registers all built-in host backends (VST3, AU on macOS, VST2) cleanly once.
NOTA_PLUGINHOST_API void registerBuiltinHostBackends();

} // namespace nota::pluginhost
