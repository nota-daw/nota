// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginScannerModule — public entry points for libnota_pluginscanner.

#pragma once

#include "nota/pluginscanner/Export.h"
#include "nota/plugins/PluginCatalogImpl.h"
#include "nota/plugins/PluginFormatRegistry.h"
#include "nota/pluginscanner/PluginScannerImpl.h"

#include <memory>
#include <string>

namespace nota::pluginscanner {

// Registers all available built-in discovery formats into the supplied registry.
NOTA_PLUGINSCANNER_API void registerBuiltinFormatBackends(plugins::PluginFormatRegistry& registry);

// Registers all available built-in formats once in plugins::PluginFormatRegistry::instance().
NOTA_PLUGINSCANNER_API void registerBuiltinFormatBackends();

// Process-wide catalog and scanner instances sharing plugins::PluginFormatRegistry::instance().
NOTA_PLUGINSCANNER_API plugins::PluginCatalogImpl& sharedCatalog();
NOTA_PLUGINSCANNER_API PluginScannerImpl& sharedScanner();

// Isolated factory helpers (for dependency injection or tests).
[[nodiscard]] NOTA_PLUGINSCANNER_API std::shared_ptr<plugins::PluginCatalogImpl> createCatalog(
    const plugins::PluginFormatRegistry* registry = nullptr, std::string supportDirOverride = {});
[[nodiscard]] NOTA_PLUGINSCANNER_API std::shared_ptr<PluginScannerImpl> createScanner(
    std::shared_ptr<plugins::PluginCatalogImpl> catalog, const plugins::PluginFormatRegistry* registry = nullptr,
    std::string workerPath = {});

} // namespace nota::pluginscanner

namespace nota {
namespace scanner = pluginscanner;
} // namespace nota
