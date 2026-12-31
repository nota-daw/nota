// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/plugins/PluginSystem.h"

#include "backends/juce/JuceFormatDiscovery.h"
#include "discovery/FileFormatDiscovery.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/plugins/DefaultPluginHost.h"
#include "nota/plugins/IPluginCatalog.h"
#include "nota/plugins/IPluginHostBackend.h"
#include "nota/plugins/IPluginLookup.h"
#include "nota/plugins/PluginCatalogImpl.h"
#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/PluginFormatRegistry.h"
#include "nota/plugins/PluginHostBackendRegistry.h"
#include "nota/plugins/PluginHostImpl.h"

#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

namespace nota::plugins {

struct PluginSystem::Impl {
    explicit Impl(PluginSystemOptions opts)
        : options(std::move(opts)), ownedFormatRegistry(std::make_shared<PluginFormatRegistry>()),
          ownedHostBackendRegistry(std::make_shared<PluginHostBackendRegistry>()),
          formatRegistry(ownedFormatRegistry.get()), hostBackendRegistry(ownedHostBackendRegistry.get()),
          catalog(std::make_shared<PluginCatalogImpl>(
              ownedFormatRegistry, options.supportDirOverride, options.autoLoadCatalog)) {}

    Impl(PluginFormatRegistry& sharedFormats, PluginHostBackendRegistry& sharedHostBackends)
        : options(PluginSystemOptions{}), formatRegistry(&sharedFormats), hostBackendRegistry(&sharedHostBackends),
          isDefault(true), catalog(std::make_shared<PluginCatalogImpl>(formatRegistry, std::string{}, true)) {}

    PluginSystemOptions options;
    std::shared_ptr<PluginFormatRegistry> ownedFormatRegistry;
    std::shared_ptr<PluginHostBackendRegistry> ownedHostBackendRegistry;
    PluginFormatRegistry* formatRegistry = nullptr;
    PluginHostBackendRegistry* hostBackendRegistry = nullptr;
    bool isDefault = false;
    std::shared_ptr<PluginCatalogImpl> catalog;

    mutable std::once_flag hostBackendsOnce;
    mutable std::mutex hostMutex;
    mutable std::shared_ptr<PluginHostImpl> host;
};

PluginSystem::PluginSystem() : PluginSystem(PluginSystemOptions{}) {}

PluginSystem::PluginSystem(PluginSystemOptions options) : impl_(std::make_unique<Impl>(std::move(options))) {}

PluginSystem::PluginSystem(DefaultTag)
    : impl_(std::make_unique<Impl>(PluginFormatRegistry::instance(), PluginHostBackendRegistry::instance())) {}

PluginSystem::~PluginSystem() = default;

PluginSystem& PluginSystem::defaultInstance() {
    static PluginSystem instance(DefaultTag{});
    return instance;
}

std::shared_ptr<PluginCatalogImpl> PluginSystem::catalogPtr() const noexcept {
    return impl_->catalog;
}

IPluginCatalog& PluginSystem::catalog() noexcept {
    return *impl_->catalog;
}

const IPluginCatalog& PluginSystem::catalog() const noexcept {
    return *impl_->catalog;
}

void PluginSystem::ensureBuiltinHostBackends() const {
    if (!impl_->options.registerBuiltinHostBackends) return;
    if (impl_->isDefault) {
        registerBuiltinHostBackends();
        return;
    }
    std::call_once(impl_->hostBackendsOnce, [this] { registerBuiltinHostBackends(*impl_->hostBackendRegistry); });
}

std::shared_ptr<PluginHostImpl> PluginSystem::hostPtr() const {
    ensureBuiltinHostBackends();
    const std::lock_guard<std::mutex> lock(impl_->hostMutex);
    if (!impl_->host) {
        if (impl_->ownedHostBackendRegistry) {
            impl_->host = std::make_shared<PluginHostImpl>(impl_->catalog, impl_->ownedHostBackendRegistry);
        } else {
            impl_->host = createPluginHost(impl_->catalog, impl_->hostBackendRegistry);
        }
    }
    return impl_->host;
}

std::shared_ptr<dsp::IPluginHost> PluginSystem::pluginHost() const {
    return hostPtr();
}

PluginFormatRegistry& PluginSystem::formatRegistry() noexcept {
    return *impl_->formatRegistry;
}

const PluginFormatRegistry& PluginSystem::formatRegistry() const noexcept {
    return *impl_->formatRegistry;
}

PluginHostBackendRegistry& PluginSystem::hostBackendRegistry() noexcept {
    return *impl_->hostBackendRegistry;
}

const PluginHostBackendRegistry& PluginSystem::hostBackendRegistry() const noexcept {
    return *impl_->hostBackendRegistry;
}

std::vector<PluginFormatDescriptor> PluginSystem::hostFormats() const {
    ensureBuiltinHostBackends();
    return impl_->hostBackendRegistry->listFormats();
}

bool PluginSystem::hostFormat(std::string_view id, PluginFormatDescriptor& result) const {
    ensureBuiltinHostBackends();
    const auto backend = impl_->hostBackendRegistry->find(id);
    if (!backend) return false;
    result = backend->descriptor();
    return true;
}

bool PluginSystem::openTestWindow() {
    return hostPtr()->openTestWindow();
}

int32_t PluginSystem::pumpMessageLoop() {
    return hostPtr()->pumpMessages();
}

std::shared_ptr<PluginHostImpl> createPluginHost(
    std::shared_ptr<const IPluginLookup> catalog, PluginHostBackendRegistry* registry) {
    return std::make_shared<PluginHostImpl>(std::move(catalog), registry);
}

void registerBuiltinFormatBackends(PluginFormatRegistry& registry) {
    detail::registerJuceFormatBackends(registry);
    detail::registerFileFormatBackends(registry);
}

void registerBuiltinFormatBackends() {
    static std::once_flag once;
    std::call_once(once, [] { registerBuiltinFormatBackends(PluginFormatRegistry::instance()); });
}

std::shared_ptr<PluginCatalogImpl> sharedCatalogPtr() {
    return PluginSystem::defaultInstance().catalogPtr();
}

std::shared_ptr<dsp::IPluginHost> defaultPluginHost() {
    return PluginSystem::defaultInstance().pluginHost();
}

} // namespace nota::plugins
