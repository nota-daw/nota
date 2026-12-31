// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/pluginscanner/PluginScannerModule.h"

#include "nota/plugins/PluginCatalogImpl.h"
#include "nota/plugins/PluginFormatRegistry.h"
#include "nota/pluginscanner/IPluginScanner.h"
#include "nota/pluginscanner/PluginScannerImpl.h"

#include <memory>
#include <string>
#include <utility>

namespace nota::pluginscanner {

void registerBuiltinFormatBackends(plugins::PluginFormatRegistry& registry) {
    plugins::registerBuiltinFormatBackends(registry);
}

void registerBuiltinFormatBackends() {
    plugins::registerBuiltinFormatBackends();
}

IPluginScanner::~IPluginScanner() = default;

plugins::PluginCatalogImpl& sharedCatalog() {
    registerBuiltinFormatBackends();
    return *plugins::sharedCatalogPtr();
}

PluginScannerImpl& sharedScanner() {
    registerBuiltinFormatBackends();
    static PluginScannerImpl scanner(plugins::sharedCatalogPtr(), &plugins::PluginFormatRegistry::instance());
    return scanner;
}

std::shared_ptr<plugins::PluginCatalogImpl> createCatalog(
    const plugins::PluginFormatRegistry* registry, std::string supportDirOverride) {
    return std::make_shared<plugins::PluginCatalogImpl>(registry, std::move(supportDirOverride), false);
}

std::shared_ptr<PluginScannerImpl> createScanner(std::shared_ptr<plugins::PluginCatalogImpl> catalog,
    const plugins::PluginFormatRegistry* registry, std::string workerPath) {
    return std::make_shared<PluginScannerImpl>(std::move(catalog), registry, std::move(workerPath));
}

} // namespace nota::pluginscanner
