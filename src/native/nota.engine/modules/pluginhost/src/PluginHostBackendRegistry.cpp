// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/pluginhost/PluginHostBackendRegistry.h"
#include "backends/clap/ClapHostBackend.h"
#ifdef NOTA_HAS_LV2
#include "backends/lv2/Lv2HostBackend.h"
#endif
#include "nota/dsp/PluginContracts.h"
#include "nota/pluginhost/IHostedPluginInstance.h"
#include "nota/pluginhost/IPluginHostBackend.h"

#include <memory>
#include <mutex>
#include <string_view>
#include <utility>
#include <vector>

namespace nota::pluginhost {
namespace detail {
void registerJuceHostBackends(PluginHostBackendRegistry& registry);
void registerVst2HostBackend(PluginHostBackendRegistry& registry);
} // namespace detail

IHostedPluginListener::~IHostedPluginListener() = default;
IHostedPluginInstance::~IHostedPluginInstance() = default;
IPluginHostBackend::~IPluginHostBackend() = default;

PluginHostBackendRegistry& PluginHostBackendRegistry::instance() {
    static PluginHostBackendRegistry reg;
    return reg;
}

void PluginHostBackendRegistry::registerBackend(std::shared_ptr<IPluginHostBackend> backend) {
    if (!backend) return;
    const auto desc = backend->descriptor();
    if (desc.id.empty()) return;
    const std::lock_guard<std::mutex> lock(mutex_);
    for (auto& existing : backends_) {
        if (existing && existing->descriptor().id == desc.id) {
            existing = std::move(backend);
            return;
        }
    }
    backends_.push_back(std::move(backend));
}

void PluginHostBackendRegistry::unregisterBackend(std::string_view formatId) {
    if (formatId.empty()) return;
    const std::lock_guard<std::mutex> lock(mutex_);
    std::erase_if(backends_,
        [formatId](const std::shared_ptr<IPluginHostBackend>& b) { return !b || b->descriptor().id == formatId; });
}

void PluginHostBackendRegistry::clear() {
    const std::lock_guard<std::mutex> lock(mutex_);
    backends_.clear();
}

std::shared_ptr<IPluginHostBackend> PluginHostBackendRegistry::find(std::string_view formatId) const {
    if (formatId.empty()) return nullptr;
    const std::lock_guard<std::mutex> lock(mutex_);
    for (const auto& b : backends_) {
        if (b && b->descriptor().id == formatId) return b;
    }
    return nullptr;
}

std::shared_ptr<IPluginHostBackend> PluginHostBackendRegistry::findForPlugin(
    const dsp::PluginDescriptor& plugin) const {
    const std::lock_guard<std::mutex> lock(mutex_);
    if (!plugin.formatName.empty()) {
        for (const auto& b : backends_) {
            if (b && b->descriptor().id == plugin.formatName && b->supports(plugin)) return b;
        }
    }
    for (const auto& b : backends_) {
        if (b && b->supports(plugin)) return b;
    }
    return nullptr;
}

std::vector<std::shared_ptr<IPluginHostBackend>> PluginHostBackendRegistry::orderedBackends() const {
    const std::lock_guard<std::mutex> lock(mutex_);
    return backends_;
}

std::vector<dsp::PluginFormatDescriptor> PluginHostBackendRegistry::listFormats() const {
    const std::lock_guard<std::mutex> lock(mutex_);
    std::vector<dsp::PluginFormatDescriptor> out;
    out.reserve(backends_.size());
    for (const auto& b : backends_) {
        if (b) out.push_back(b->descriptor());
    }
    return out;
}

void registerBuiltinHostBackends() {
    static std::once_flag once;
    std::call_once(once, [] {
        auto& reg = PluginHostBackendRegistry::instance();
        detail::registerJuceHostBackends(reg);
        detail::registerClapHostBackend(reg);
#ifdef NOTA_HAS_LV2
        detail::registerLv2HostBackend(reg);
#endif
        detail::registerVst2HostBackend(reg);
    });
}

} // namespace nota::pluginhost
