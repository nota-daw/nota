// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/clap/ClapHostBackend.h"

#include "backends/clap/ClapModule.h"
#include "backends/clap/ClapPluginInstance.h"
#include "nota/core/Utf8Path.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/pluginhost/IHostedPluginInstance.h"
#include "nota/pluginhost/IPluginHostBackend.h"
#include "nota/pluginhost/PluginHostBackendRegistry.h"

#include <algorithm>
#include <filesystem>
#include <map>
#include <memory>
#include <mutex>
#include <string>
#include <utility>
#include <vector>

namespace nota::pluginhost::detail {
namespace {

thread_local std::vector<std::weak_ptr<clap::ClapService>> g_services;

std::shared_ptr<clap::ClapModule> loadModule(
    const std::string& path, std::shared_ptr<clap::ClapModule> module, std::string& error) {
    static std::mutex mutex;
    static std::map<std::string, std::weak_ptr<clap::ClapModule>> modules;
    std::error_code ec;
    const auto canonical = std::filesystem::canonical(core::utf8ToPath(path), ec);
    if (ec) {
        error = ec.message();
        return {};
    }
    const auto key = core::pathToUtf8(canonical);
    const std::lock_guard lock(mutex);
    std::erase_if(modules, [](const auto& pair) { return pair.second.expired(); });
    auto& ref = modules[key];
    if (auto shared = ref.lock()) return shared;
    if (!module) module = std::make_shared<clap::ClapModule>();
    if (!module->open(path, error)) return {};
    ref = module;
    return module;
}

class ClapHostBackend final : public IPluginHostBackend {
  public:
    dsp::PluginFormatDescriptor descriptor() const override { return dsp::clapFormatDescriptor(); }

    bool supports(const dsp::PluginDescriptor& descriptor) const override {
        return (descriptor.format == dsp::PluginFormatKind::Clap || descriptor.formatName == "CLAP") &&
               descriptor.identifier.starts_with(clap::kIdentifierPrefix) &&
               descriptor.identifier.size() > clap::kIdentifierPrefix.size();
    }

    bool needsGuiBootstrap() const noexcept override { return false; }

    bool preloadBinary(const dsp::PluginDescriptor& descriptor, std::string& error) const override {
        auto module = std::make_shared<clap::ClapModule>();
        if (!module->preload(descriptor.fileOrIdentifier, error)) return false;
        const std::lock_guard lock(preloadMutex_);
        preloaded_.swap(module);
        return true;
    }

    std::unique_ptr<IHostedPluginInstance> createInstance(
        const dsp::PluginDescriptor& descriptor, double, int32_t, std::string* message) const override {
        std::string error;
        std::shared_ptr<clap::ClapModule> module;
        {
            const std::lock_guard lock(preloadMutex_);
            if (preloaded_ && preloaded_->path() == descriptor.fileOrIdentifier) module = std::move(preloaded_);
        }
        auto instance = std::make_unique<clap::ClapPluginInstance>(descriptor);
        if (supports(descriptor) &&
            instance->init(loadModule(descriptor.fileOrIdentifier, std::move(module), error), error)) {
            g_services.push_back(instance->registration());
            return instance;
        }
        if (message) *message = error.empty() ? "Invalid CLAP product" : error;
        return {};
    }

  private:
    // PluginLoader hands off one mapped binary at a time. A cancelled load is
    // replaced on the next handoff without pinning a library per attempt.
    mutable std::mutex preloadMutex_;
    mutable std::shared_ptr<clap::ClapModule> preloaded_;
};

} // namespace

void registerClapHostBackend(PluginHostBackendRegistry& reg) {
    reg.registerBackend(std::make_shared<ClapHostBackend>());
}

bool serviceClapInstances() {
    bool changed = false;
    std::erase_if(g_services, [](const auto& ref) { return ref.expired(); });
    const auto count = g_services.size();
    for (size_t i = 0; i < count; ++i) {
        if (auto service = g_services[i].lock(); service && service->target) changed |= service->target->service();
    }
    return changed;
}

} // namespace nota::pluginhost::detail
