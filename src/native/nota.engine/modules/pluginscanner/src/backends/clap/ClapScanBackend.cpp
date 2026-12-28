// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/clap/ClapScanBackend.h"

#include "nota/core/DynamicModule.h"
#include "nota/core/Utf8Path.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/pluginscanner/IPluginFormatBackend.h"
#include "nota/pluginscanner/PluginFormatRegistry.h"

#include <clap/clap.h>

#include <algorithm>
#include <chrono>
#include <cstdint>
#include <cstdlib>
#include <filesystem>
#include <memory>
#include <set>
#include <sstream>
#include <string>
#include <string_view>
#include <system_error>
#include <vector>

namespace nota::pluginscanner::detail {
namespace {
namespace fs = std::filesystem;
using Paths = std::vector<std::string>;

constexpr std::string_view kIdentifierPrefix = "CLAP:";

struct ScannedPluginDeleter {
    void operator()(const clap_plugin_t* p) const noexcept {
        if (p->destroy) p->destroy(p);
    }
};

using ScannedPlugin = std::unique_ptr<const clap_plugin_t, ScannedPluginDeleter>;

bool validDescriptor(const clap_plugin_descriptor_t* d) {
    return d && clap_version_is_compatible(d->clap_version) && d->id && *d->id && d->name && *d->name;
}

class ClapBundle final {
  public:
    ~ClapBundle() {
        if (entry_) entry_->deinit();
    }

    const clap_plugin_factory_t* factory = nullptr;

    bool open(const std::string& path) {
        std::string error;
        if (!binary_.open(path, core::isDirectoryUtf8(path), error)) return false;
        const auto* entry = static_cast<const clap_plugin_entry_t*>(binary_.symbol("clap_entry"));
        if (!entry || !clap_version_is_compatible(entry->clap_version) || !entry->init || !entry->deinit ||
            !entry->get_factory || !entry->init(path.c_str()))
            return false;
        entry_ = entry;
        factory = static_cast<const clap_plugin_factory_t*>(entry->get_factory(CLAP_PLUGIN_FACTORY_ID));
        return factory && factory->get_plugin_count && factory->get_plugin_descriptor && factory->create_plugin;
    }

  private:
    core::DynamicModule binary_;
    const clap_plugin_entry_t* entry_ = nullptr;
};

bool readMainAudioChannels(const clap_plugin_t* plugin, bool input, uint32_t& mainChannels) {
    const auto* audio =
        static_cast<const clap_plugin_audio_ports_t*>(plugin->get_extension(plugin, CLAP_EXT_AUDIO_PORTS));
    if (!audio || !audio->count || !audio->get) return false;
    const uint32_t count = audio->count(plugin, input);
    if (count > 64) return false;
    uint32_t total = 0;
    mainChannels = 0;
    for (uint32_t i = 0; i < count; ++i) {
        clap_audio_port_info_t info{};
        if (!audio->get(plugin, i, input, &info) || !info.channel_count || info.channel_count > 64 - total)
            return false;
        total += info.channel_count;
        if (i == 0) mainChannels = info.channel_count;
    }
    return mainChannels <= 2 && (input || mainChannels != 0);
}

void append(Paths& paths, const fs::path& path) {
    if (path.empty()) return;
    std::error_code ec;
    const auto abs = fs::absolute(path, ec);
    if (ec) return;
    const auto s = core::pathToUtf8(abs.lexically_normal());
    if (std::find(paths.begin(), paths.end(), s) == paths.end()) paths.push_back(s);
}

bool validText(const char* text) {
    // IDs must survive UTF-8 XML and project round trips without substitution.
    if (!text || !*text) return false;
    const auto* p = reinterpret_cast<const unsigned char*>(text);
    bool visible = false;
    while (*p) {
        uint32_t ch = *p++;
        if (ch < 32) return false;
        if (ch > 32) visible = true;
        if (ch < 128) continue;
        if (ch < 194 || ch > 244) return false;
        const int extra = ch < 224 ? 1 : ch < 240 ? 2 : 3;
        ch &= static_cast<uint32_t>(63 >> extra);
        for (int i = 0; i < extra; i++) {
            if ((*p & 192) != 128) return false;
            ch = (ch << 6) | (*p++ & 63u);
        }
        if ((extra == 2 && ch < 2048) || (extra == 3 && ch < 65536) || ch > 0x10ffff ||
            (ch >= 0xd800 && ch <= 0xdfff) || ch == 65534 || ch == 65535)
            return false;
    }
    return visible;
}

bool acceptsNotes(const clap_plugin_t* plugin) {
    const auto* ports =
        static_cast<const clap_plugin_note_ports_t*>(plugin->get_extension(plugin, CLAP_EXT_NOTE_PORTS));
    if (!ports || !ports->count || !ports->get) return false;
    const auto count = std::min(ports->count(plugin, true), 32768u);
    for (uint32_t i = 0; i < count; ++i) {
        clap_note_port_info_t info{};
        if (ports->get(plugin, i, true, &info) &&
            (info.supported_dialects & (CLAP_NOTE_DIALECT_CLAP | CLAP_NOTE_DIALECT_MIDI)))
            return true;
    }
    return false;
}

// Descriptors carry feature tags but no channel counts. Inspect the ports of
// each product in the worker without activating audio or creating an editor.
bool describe(const clap_plugin_descriptor_t& desc, const clap_plugin_factory_t& factory, dsp::PluginDescriptor& out) {
    const auto noop = [](const clap_host_t*) {};
    const clap_host_t host{CLAP_VERSION, nullptr, "Nota", "Nota", "https://github.com/nota-daw/nota",
        NOTA_VERSION_STRING, [](const clap_host_t*, const char*) -> const void* { return nullptr; }, noop, noop, noop};
    ScannedPlugin plugin(factory.create_plugin(&factory, &host, desc.id));
    if (!plugin || !validDescriptor(plugin->desc) || std::string_view(plugin->desc->id) != desc.id || !plugin->init ||
        !plugin->destroy || !plugin->get_extension || !plugin->init(plugin.get()))
        return false;

    uint32_t mainInputs = 0;
    uint32_t mainOutputs = 0;
    if (!readMainAudioChannels(plugin.get(), true, mainInputs) ||
        !readMainAudioChannels(plugin.get(), false, mainOutputs))
        return false;
    bool instrument = false, effect = false;
    if (desc.features) {
        for (auto tag = desc.features; *tag; ++tag) {
            const std::string_view feature(*tag);
            instrument |= feature == CLAP_PLUGIN_FEATURE_INSTRUMENT;
            effect |= feature == CLAP_PLUGIN_FEATURE_AUDIO_EFFECT;
        }
    }

    const bool notes = acceptsNotes(plugin.get());
    out.isInstrument = instrument == effect ? notes : instrument;
    if (out.isInstrument ? !notes : !mainInputs) return false;
    out.numInputChannels = static_cast<int32_t>(mainInputs);
    out.numOutputChannels = static_cast<int32_t>(mainOutputs);
    out.name = out.descriptiveName = desc.name;
    out.identifier = std::string(kIdentifierPrefix) + desc.id;
    out.format = dsp::PluginFormatKind::Clap;
    out.formatName = "CLAP";
    out.category = out.isInstrument ? "Instrument|Synth" : "Fx";
    if (validText(desc.vendor)) out.manufacturerName = desc.vendor;
    if (validText(desc.version)) out.version = desc.version;
    return true;
}

class ClapScanBackend final : public IPluginFormatBackend {
  public:
    dsp::PluginFormatDescriptor descriptor() const override { return dsp::clapFormatDescriptor(); }

    bool hasDefaultScanPathBackfill() const override { return true; }

    Paths defaultSearchPaths() const override {
        Paths paths;
#ifdef _WIN32
        if (const auto* dir = ::_wgetenv(L"COMMONPROGRAMFILES")) append(paths, fs::path(dir) / "CLAP");
        if (const auto* dir = ::_wgetenv(L"LOCALAPPDATA")) append(paths, fs::path(dir) / "Programs/Common/CLAP");
        const auto* env = ::_wgetenv(L"CLAP_PATH");
        std::istringstream input(env ? core::pathToUtf8(fs::path(env)) : "");
        constexpr char separator = ';';
#else
        const auto* home = std::getenv("HOME");
#ifdef __APPLE__
        if (home) append(paths, fs::path(home) / "Library/Audio/Plug-Ins/CLAP");
        append(paths, "/Library/Audio/Plug-Ins/CLAP");
#else
        if (home) append(paths, fs::path(home) / ".clap");
        append(paths, "/usr/lib/clap");
#endif
        const auto* env = std::getenv("CLAP_PATH");
        std::istringstream input(env ? env : "");
        constexpr char separator = ':';
#endif
        for (std::string path; std::getline(input, path, separator);)
            if (!path.empty()) append(paths, core::utf8ToPath(path));
        return paths;
    }

    Paths discoverCandidates(const Paths& roots, const std::string& only) const override {
        Paths paths;
        for (const auto& root : only.empty() ? roots : Paths{only}) {
            std::error_code ec;
            fs::recursive_directory_iterator it(
                core::utf8ToPath(root), fs::directory_options::skip_permission_denied, ec),
                end;
            while (!ec && it != end) {
                auto ext = core::pathToUtf8(it->path().extension());
                for (auto& c : ext)
                    if (c >= 'A' && c <= 'Z') c = static_cast<char>(c - 'A' + 'a');
                if (ext == ".clap") {
                    it.disable_recursion_pending();
                    std::error_code status;
                    if (it->is_regular_file(status)
#ifdef __APPLE__
                        || it->is_directory(status)
#endif
                    )
                        append(paths, it->path());
                }
                it.increment(ec);
            }
        }
        return paths;
    }

    bool candidateExists(const std::string& path) const override {
        std::error_code ec;
        return fs::exists(core::utf8ToPath(path), ec);
    }

    int64_t candidateTimestampMs(const std::string& path) const override {
        std::error_code ec;
        auto file = core::utf8ToPath(path);
        auto stamp = fs::last_write_time(file, ec);
        if (ec) return 0;
#ifdef __APPLE__
        if (fs::is_directory(file, ec)) {
            for (fs::directory_iterator it(file / "Contents/MacOS", ec), end; !ec && it != end; it.increment(ec)) {
                const auto t = it->last_write_time(ec);
                if (!ec) stamp = std::max(stamp, t);
            }
        }
#endif
        return std::chrono::duration_cast<std::chrono::milliseconds>(stamp.time_since_epoch()).count();
    }

    std::string candidateDisplayName(const std::string& path) const override {
        return core::pathToUtf8(core::utf8ToPath(path).stem());
    }

    bool probeInWorker(const std::string& path, std::vector<dsp::PluginDescriptor>& found) const override {
        ClapBundle module;
        if (!module.open(path)) return false;
        auto* f = module.factory;
        const auto count = f->get_plugin_count(f);
        if (count > 65536) return false;
        std::set<std::string> ids, duplicates;
        for (uint32_t i = 0; i < count; ++i) {
            const auto* desc = f->get_plugin_descriptor(f, i);
            if (!validDescriptor(desc) || !validText(desc->id) || !validText(desc->name)) continue;
            if (!ids.emplace(desc->id).second) {
                duplicates.insert(std::string(kIdentifierPrefix) + desc->id);
                continue;
            }
            dsp::PluginDescriptor d;
            if (!describe(*desc, *f, d)) continue;
            d.fileOrIdentifier = path;
            d.hasSharedContainer = count > 1;
            found.push_back(std::move(d));
        }
        std::erase_if(
            found, [&](const auto& d) { return d.fileOrIdentifier == path && duplicates.contains(d.identifier); });
        return true;
    }
};

} // namespace

void registerClapFormatBackend(PluginFormatRegistry& registry) {
    registry.registerBackend(std::make_shared<ClapScanBackend>());
}

} // namespace nota::pluginscanner::detail
