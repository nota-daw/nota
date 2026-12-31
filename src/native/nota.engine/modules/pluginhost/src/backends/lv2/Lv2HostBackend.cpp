// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/lv2/Lv2HostBackend.h"

#include "backends/lv2/Lv2PluginInstance.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/pluginhost/IPluginHostBackend.h"
#include "nota/pluginhost/PluginHostBackendRegistry.h"

#include <algorithm>
#include <memory>
#include <mutex>
#include <string>
#include <thread>
#include <utility>
#include <vector>

namespace nota::pluginhost::detail {
namespace {

class Lv2HostBackend final : public IPluginHostBackend {
  public:
    dsp::PluginFormatDescriptor descriptor() const override { return dsp::lv2FormatDescriptor(); }

    bool supports(const dsp::PluginDescriptor& descriptor) const override {
        return (descriptor.format == dsp::PluginFormatKind::Lv2 || descriptor.formatName == "LV2") &&
               descriptor.identifier.starts_with(lv2model::kIdentifierPrefix) &&
               descriptor.identifier.size() > lv2model::kIdentifierPrefix.size();
    }

    bool serviceMainThread() override {
        std::vector<std::weak_ptr<lv2::Lv2Service>> services;
        {
            const std::lock_guard lock(mutex_);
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

    // lilv resolves the binary while instantiating; there is nothing separate to map early.
    bool preloadBinary(const dsp::PluginDescriptor&, std::string&) const override { return true; }

    std::unique_ptr<IHostedPluginInstance> createInstance(const dsp::PluginDescriptor& descriptor, double sampleRate,
        int32_t maxBlockSize, std::string* message) const override {
        std::string error = "Invalid LV2 product";
        auto instance = std::make_unique<lv2::Lv2PluginInstance>(descriptor);
        if (supports(descriptor) && instance->init(sampleRate, maxBlockSize, error)) {
            const std::lock_guard lock(mutex_);
            services_.push_back(instance->registration());
            return instance;
        }
        if (message) *message = error;
        return {};
    }

  private:
    mutable std::mutex mutex_;
    mutable std::vector<std::weak_ptr<lv2::Lv2Service>> services_;
};

} // namespace

void registerLv2HostBackend(PluginHostBackendRegistry& reg) {
    reg.registerBackend(std::make_shared<Lv2HostBackend>());
}

} // namespace nota::pluginhost::detail
