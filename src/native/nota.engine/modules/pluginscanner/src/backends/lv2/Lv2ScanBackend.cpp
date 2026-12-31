// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/lv2/Lv2ScanBackend.h"

#include "Lv2/Lv2Model.h"
#include "nota/core/Utf8Path.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/pluginscanner/IPluginFormatBackend.h"
#include "nota/pluginscanner/PluginFormatRegistry.h"

#include <algorithm>
#include <chrono>
#include <cstdint>
#include <cstdlib>
#include <filesystem>
#include <memory>
#include <optional>
#include <sstream>
#include <string>
#include <system_error>
#include <utility>
#include <vector>

namespace nota::pluginscanner::detail {
namespace {
namespace fs = std::filesystem;
using Paths = std::vector<std::string>;

void append(Paths& paths, const fs::path& path) {
    if (path.empty()) return;
    std::error_code ec;
    const auto abs = fs::absolute(path, ec);
    if (ec) return;
    auto text = core::pathToUtf8(abs.lexically_normal());
    while (text.size() > 1 && text.back() == '/') text.pop_back();
    if (std::find(paths.begin(), paths.end(), text) == paths.end()) paths.push_back(std::move(text));
}

bool isBundle(const fs::path& dir) {
    std::error_code ec;
    return fs::is_regular_file(dir / "manifest.ttl", ec);
}

std::string textOf(LilvNode* owned) {
    const lv2model::Node node(owned);
    const char* text = node ? lilv_node_as_string(node.get()) : nullptr;
    return text ? text : "";
}

bool describe(LilvWorld* world, const LilvPlugin* plugin, dsp::PluginDescriptor& out) {
    lv2model::Ports ports;
    bool instrument = false;
    if (!lv2model::hostable(world, plugin, ports, instrument)) return false;
    const char* id = lilv_node_as_uri(lilv_plugin_get_uri(plugin));
    const std::string name = textOf(lilv_plugin_get_name(plugin));
    if (!id || !*id || name.empty()) return false;
    out.identifier = std::string(lv2model::kIdentifierPrefix) + id;
    out.name = out.descriptiveName = name;
    out.manufacturerName = textOf(lilv_plugin_get_author_name(plugin));
    out.format = dsp::PluginFormatKind::Lv2;
    out.formatName = "LV2";
    out.isInstrument = instrument;
    out.category = instrument ? "Instrument|Synth" : "Fx";
    out.numInputChannels = static_cast<int32_t>(ports.audioIns);
    out.numOutputChannels = static_cast<int32_t>(ports.audioOuts);
    return true;
}

class Lv2ScanBackend final : public IPluginFormatBackend {
  public:
    dsp::PluginFormatDescriptor descriptor() const override { return dsp::lv2FormatDescriptor(); }

    bool hasDefaultScanPathBackfill() const override { return true; }

    Paths defaultSearchPaths() const override {
        Paths paths;
        // LV2_PATH replaces the standard folders, as in other LV2 hosts.
#if defined(_WIN32)
        if (const wchar_t* env = ::_wgetenv(L"LV2_PATH"); env && *env) {
            std::wistringstream input(env);
            for (std::wstring path; std::getline(input, path, L';');)
                if (!path.empty()) append(paths, fs::path(path));
            return paths;
        }
        if (const wchar_t* dir = ::_wgetenv(L"APPDATA")) append(paths, fs::path(dir) / "LV2");
        if (const wchar_t* dir = ::_wgetenv(L"COMMONPROGRAMFILES")) append(paths, fs::path(dir) / "LV2");
#else
        if (const char* env = std::getenv("LV2_PATH"); env && *env) {
            std::istringstream input(env);
            for (std::string path; std::getline(input, path, ':');)
                if (!path.empty()) append(paths, core::utf8ToPath(path));
            return paths;
        }
        const char* home = std::getenv("HOME");
#if defined(__APPLE__)
        if (home) append(paths, fs::path(home) / "Library/Audio/Plug-Ins/LV2");
#endif
        if (home) append(paths, fs::path(home) / ".lv2");
#if defined(__APPLE__)
        append(paths, "/Library/Audio/Plug-Ins/LV2");
#endif
        append(paths, "/usr/local/lib/lv2");
        append(paths, "/usr/lib/lv2");
        std::error_code ec;
        for (const char* dir : {"/usr/lib64/lv2", "/usr/lib/x86_64-linux-gnu/lv2", "/usr/lib/aarch64-linux-gnu/lv2"})
            if (fs::is_directory(dir, ec)) append(paths, dir);
#endif
        return paths;
    }

    Paths discoverCandidates(const Paths& roots, const std::string& only) const override {
        Paths paths;
        for (const auto& root : only.empty() ? roots : Paths{only}) {
            std::error_code ec;
            const fs::path top = core::utf8ToPath(root);
            if (isBundle(top)) {
                append(paths, top);
                continue;
            }
            fs::recursive_directory_iterator it(top, fs::directory_options::skip_permission_denied, ec), end;
            while (!ec && it != end) {
                std::error_code status;
                if (it->is_directory(status) && isBundle(it->path())) {
                    it.disable_recursion_pending();
                    append(paths, it->path());
                }
                it.increment(ec);
            }
        }
        return paths;
    }

    bool candidateExists(const std::string& path) const override { return isBundle(core::utf8ToPath(path)); }

    int64_t candidateTimestampMs(const std::string& path) const override {
        std::error_code ec;
        // File clocks may count from a later epoch, so current files can have negative stamps.
        std::optional<int64_t> newest;
        // Changing a file in a subfolder leaves the folder's own stamp alone, so look at every file.
        fs::recursive_directory_iterator it(core::utf8ToPath(path), fs::directory_options::skip_permission_denied, ec);
        for (const fs::recursive_directory_iterator end; !ec && it != end; it.increment(ec)) {
            std::error_code status;
            const auto stamp = it->last_write_time(status);
            if (status) continue;
            const int64_t ms = std::chrono::duration_cast<std::chrono::milliseconds>(stamp.time_since_epoch()).count();
            newest = newest ? std::max(*newest, ms) : ms;
        }
        return newest.value_or(0);
    }

    std::string candidateDisplayName(const std::string& path) const override {
        return core::pathToUtf8(core::utf8ToPath(path).stem());
    }

    bool probeInWorker(const std::string& path, std::vector<dsp::PluginDescriptor>& found) const override {
        const auto world = lv2model::loadBundle(path);
        if (!world) return false;
        const LilvPlugins* plugins = lilv_world_get_all_plugins(world.get());
        const bool shared = lilv_plugins_size(plugins) > 1;
        LILV_FOREACH(plugins, i, plugins) {
            dsp::PluginDescriptor d;
            if (!describe(world.get(), lilv_plugins_get(plugins, i), d)) continue;
            d.fileOrIdentifier = path;
            d.hasSharedContainer = shared;
            found.push_back(std::move(d));
        }
        return true;
    }
};

} // namespace

void registerLv2FormatBackend(PluginFormatRegistry& registry) {
    registry.registerBackend(std::make_shared<Lv2ScanBackend>());
}

} // namespace nota::pluginscanner::detail
