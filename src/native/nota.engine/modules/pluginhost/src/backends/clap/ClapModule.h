// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/core/DynamicModule.h"
#include "nota/core/Utf8Path.h"

#include <clap/clap.h>

#include <cstdint>
#include <memory>
#include <string>
#include <string_view>

namespace nota::pluginhost::detail::clap {

inline constexpr std::string_view kIdentifierPrefix = "CLAP:";

class ClapModule final {
  public:
    ~ClapModule() {
        if (entry_) entry_->deinit();
    }

    const clap_plugin_factory_t* factory = nullptr;

    bool preload(const std::string& path, std::string& error) {
        return binary_.open(path, core::isDirectoryUtf8(path), error);
    }

    const std::string& path() const noexcept { return binary_.path(); }

    bool open(const std::string& path, std::string& error) {
        if (!binary_.isLoaded() && !preload(path, error)) return false;
        const auto* entry = static_cast<const clap_plugin_entry_t*>(binary_.symbol("clap_entry"));
        if (!entry || !clap_version_is_compatible(entry->clap_version) || !entry->init || !entry->deinit ||
            !entry->get_factory || !entry->init(path.c_str())) {
            error = "Invalid or incompatible CLAP entry";
            return false;
        }
        entry_ = entry;
        factory = static_cast<const clap_plugin_factory_t*>(entry->get_factory(CLAP_PLUGIN_FACTORY_ID));
        if (!factory || !factory->get_plugin_count || !factory->get_plugin_descriptor || !factory->create_plugin) {
            error = "Missing CLAP factory";
            return false;
        }
        return true;
    }

  private:
    core::DynamicModule binary_;
    const clap_plugin_entry_t* entry_ = nullptr;
};

struct PluginDeleter {
    void operator()(const clap_plugin_t* p) const noexcept {
        if (p->destroy) p->destroy(p);
    }
};

using ClapPlugin = std::unique_ptr<const clap_plugin_t, PluginDeleter>;

inline bool validDescriptor(const clap_plugin_descriptor_t* d) {
    return d && clap_version_is_compatible(d->clap_version) && d->id && *d->id && d->name && *d->name;
}

struct ClapPorts {
    uint32_t count = 0;
    uint32_t channels = 0;
    uint32_t main = 0;
    uint32_t sizes[64]{};

    bool read(const clap_plugin_t* p, bool input) {
        const auto* audio = static_cast<const clap_plugin_audio_ports_t*>(p->get_extension(p, CLAP_EXT_AUDIO_PORTS));
        if (!audio || !audio->count || !audio->get) return false;
        count = audio->count(p, input);
        if (count > 64) return false;
        for (uint32_t i = 0; i < count; ++i) {
            clap_audio_port_info_t info{};
            if (!audio->get(p, i, input, &info) || !info.channel_count || info.channel_count > 64 - channels)
                return false;
            sizes[i] = info.channel_count;
            channels += sizes[i];
            if (i == 0) main = sizes[i];
        }
        return main <= 2 && (input || main != 0);
    }
};

} // namespace nota::pluginhost::detail::clap
