// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/plugins/PluginDescriptor.h"
#include "backends/clap/ClapHostBackend.h"

#include "backends/clap/ClapModule.h"
#include "backends/clap/ClapPluginInstance.h"
#include "nota/core/Utf8Path.h"
#include "nota/plugins/IHostedPluginInstance.h"
#include "nota/plugins/IPluginHostBackend.h"
#include "nota/plugins/PluginHostBackendRegistry.h"

#include <cstdint>
#include <filesystem>
#include <map>
#include <memory>
#include <mutex>
#include <string>
#include <system_error>
#include <thread>
#include <utility>
#include <vector>

namespace nota::plugins::detail {
namespace {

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
    plugins::PluginFormatDescriptor descriptor() const override { return plugins::clapFormatDescriptor(); }

    bool supports(const plugins::PluginDescriptor& descriptor) const override {
        return (descriptor.format == plugins::PluginFormatKind::Clap || descriptor.formatName == "CLAP") &&
               descriptor.identifier.starts_with(plugins::kClapIdentifierPrefix) &&
               descriptor.identifier.size() > plugins::kClapIdentifierPrefix.size();
    }

    bool serviceMainThread() override {
        // A callback may create or destroy another instance. Copy registrations before calling out.
        std::vector<std::weak_ptr<clap::ClapService>> services;
        {
            const std::lock_guard lock(servicesMutex_);
            std::erase_if(services_, [](const auto& ref) { return ref.expired(); });
            services = services_;
        }
        bool latencyChanged = false;
        for (const auto& ref : services) {
            const auto service = ref.lock();
            if (service && service->owner == std::this_thread::get_id() && service->target)
                latencyChanged |= service->target->service();
        }
        return latencyChanged;
    }

    bool preloadBinary(const plugins::PluginDescriptor& descriptor, std::string& error) const override {
        auto module = std::make_shared<clap::ClapModule>();
        if (!module->preload(descriptor.fileOrIdentifier, error)) return false;
        const std::lock_guard lock(preloadMutex_);
        preloaded_.swap(module);
        return true;
    }

    std::unique_ptr<IHostedPluginInstance> createInstance(
        const plugins::PluginDescriptor& descriptor, double, int32_t, std::string* message) const override {
        std::string error;
        std::shared_ptr<clap::ClapModule> module;
        {
            const std::lock_guard lock(preloadMutex_);
            if (preloaded_ && preloaded_->path() == descriptor.fileOrIdentifier) module = std::move(preloaded_);
        }
        auto instance = std::make_unique<clap::ClapPluginInstance>(descriptor);
        if (supports(descriptor) &&
            instance->init(loadModule(descriptor.fileOrIdentifier, std::move(module), error), error)) {
            const std::lock_guard lock(servicesMutex_);
            services_.push_back(instance->registration());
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
    mutable std::mutex servicesMutex_;
    mutable std::vector<std::weak_ptr<clap::ClapService>> services_;
};

} // namespace

void registerClapHostBackend(PluginHostBackendRegistry& reg) {
    reg.registerBackend(std::make_shared<ClapHostBackend>());
}

} // namespace nota::plugins::detail
