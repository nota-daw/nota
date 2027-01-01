// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginSystem — self-contained entry point owning a plug-in catalog, format
// registries, and live host without requiring global singletons.

#pragma once

#include "nota/plugins/Export.h"
#include "nota/plugins/IPluginCatalog.h"
#include "nota/plugins/PluginDescriptor.h"

#include <cstdint>
#include <memory>
#include <string>
#include <string_view>
#include <vector>

namespace nota::dsp {
class IPluginHost;
}

namespace nota::plugins {

class IPluginLookup;
class PluginCatalogImpl;
class PluginFormatRegistry;
class PluginHostBackendRegistry;
class PluginHostImpl;

struct PluginSystemOptions {
    std::string supportDirOverride;
    bool autoLoadCatalog = true;
    bool registerBuiltinHostBackends = true;
};

class NOTA_PLUGINS_API PluginSystem final {
  public:
    PluginSystem();
    explicit PluginSystem(PluginSystemOptions options);
    ~PluginSystem();

    PluginSystem(const PluginSystem&) = delete;
    PluginSystem& operator=(const PluginSystem&) = delete;

    /// Process-wide default assembly shared by the C ABI and default-constructed nota::Engine().
    static PluginSystem& defaultInstance();

    [[nodiscard]] std::shared_ptr<PluginCatalogImpl> catalogPtr() const noexcept;
    [[nodiscard]] IPluginCatalog& catalog() noexcept;
    [[nodiscard]] const IPluginCatalog& catalog() const noexcept;

    [[nodiscard]] std::shared_ptr<PluginHostImpl> hostPtr() const;
    [[nodiscard]] std::shared_ptr<dsp::IPluginHost> pluginHost() const;

    [[nodiscard]] PluginFormatRegistry& formatRegistry() noexcept;
    [[nodiscard]] const PluginFormatRegistry& formatRegistry() const noexcept;

    [[nodiscard]] PluginHostBackendRegistry& hostBackendRegistry() noexcept;
    [[nodiscard]] const PluginHostBackendRegistry& hostBackendRegistry() const noexcept;

    void ensureBuiltinHostBackends() const;

    [[nodiscard]] std::vector<PluginFormatDescriptor> hostFormats() const;
    [[nodiscard]] bool hostFormat(std::string_view id, PluginFormatDescriptor& result) const;

    bool openTestWindow();
    int32_t pumpMessageLoop();

  private:
    struct DefaultTag {};
    explicit PluginSystem(DefaultTag);

    struct Impl;
    std::unique_ptr<Impl> impl_;
};

/// Factory helper for standalone hosts (for dependency injection or tests).
[[nodiscard]] NOTA_PLUGINS_API std::shared_ptr<PluginHostImpl> createPluginHost(
    std::shared_ptr<const IPluginLookup> catalog = nullptr, PluginHostBackendRegistry* registry = nullptr);

} // namespace nota::plugins
