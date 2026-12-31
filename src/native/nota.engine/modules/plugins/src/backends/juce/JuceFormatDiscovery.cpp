// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// JuceFormatDiscovery — headless VST3 (everywhere) and AudioUnit (macOS) discovery
// compiled inside nota_plugins_juce so libnota_pluginscanner stays JUCE-free.

#include "backends/juce/JuceFormatDiscovery.h"

#include "nota/plugins/IPluginFormatBackend.h"
#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/PluginFormatRegistry.h"

#include <juce_audio_processors/juce_audio_processors.h>

#include <cstddef>
#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <utility>
#include <vector>

namespace nota::plugins::detail {
namespace {

juce::AudioPluginFormatManager& juceDiscoveryFormatManager() {
    static juce::AudioPluginFormatManager manager;
    static std::once_flag once;
    std::call_once(once, [] { juce::addDefaultFormatsToManager(manager); });
    return manager;
}

juce::AudioPluginFormat* findJuceDiscoveryFormat(const juce::String& name) {
    for (auto* format : juceDiscoveryFormatManager().getFormats()) {
        if (format != nullptr && format->getName() == name) return format;
    }
    return nullptr;
}

class JuceFormatDiscovery final : public IPluginFormatBackend {
  public:
    JuceFormatDiscovery(PluginFormatDescriptor descriptor, bool backfillDefaults)
        : descriptor_(std::move(descriptor)), backfillDefaults_(backfillDefaults) {}

    PluginFormatDescriptor descriptor() const override { return descriptor_; }

    bool isFileBased() const override { return descriptor_.isFileBased; }

    bool hasDefaultScanPathBackfill() const override { return backfillDefaults_; }

    std::vector<std::string> defaultSearchPaths() const override {
        std::vector<std::string> out;
        auto* format = findJuceDiscoveryFormat(juce::String::fromUTF8(descriptor_.id.c_str()));
        if (format == nullptr) return out;

        const auto search = format->getDefaultLocationsToSearch();
        for (int i = 0; i < search.getNumPaths(); ++i) {
            const std::string path = search[i].getFullPathName().toStdString();
            if (!path.empty()) out.push_back(path);
        }
        return out;
    }

    std::vector<std::string> discoverCandidates(
        const std::vector<std::string>& searchPaths, const std::string& onlyDir) const override {
        std::vector<std::string> out;
        auto* format = findJuceDiscoveryFormat(juce::String::fromUTF8(descriptor_.id.c_str()));
        if (format == nullptr) return out;

        juce::FileSearchPath search;
        if (!onlyDir.empty()) {
            // Single-folder store scan: only file-based formats apply; registry formats (AU) skip it.
            if (!isFileBased()) return out;
            search.add(juce::File(juce::CharPointer_UTF8(onlyDir.c_str())));
        } else if (isFileBased()) {
            // File-based formats search strictly the catalog's configured folders so removed
            // defaults stay excluded until restored explicitly.
            for (const auto& dir : searchPaths) {
                if (!dir.empty()) { search.addIfNotAlreadyThere(juce::File(juce::CharPointer_UTF8(dir.c_str()))); }
            }
        } else {
            search = format->getDefaultLocationsToSearch();
        }

        const auto ids = format->searchPathsForPlugins(search, true, false);
        out.reserve(static_cast<size_t>(ids.size()));
        for (const auto& id : ids) out.push_back(id.toStdString());
        return out;
    }

    bool candidateExists(const std::string& candidateId) const override {
        if (!isFileBased()) {
            // AudioUnit lives in the OS component registry — leave catalog entries intact.
            return true;
        }
        return juce::File(juce::CharPointer_UTF8(candidateId.c_str())).exists();
    }

    int64_t candidateTimestampMs(const std::string& candidateId) const override {
        const juce::String path(juce::CharPointer_UTF8(candidateId.c_str()));
        if (!juce::File::isAbsolutePath(path)) return 0;
        const juce::File file(path);
        return file.exists() ? file.getLastModificationTime().toMilliseconds() : 0;
    }

    std::string candidateDisplayName(const std::string& candidateId) const override {
        const juce::String s(juce::CharPointer_UTF8(candidateId.c_str()));
        if (juce::File::isAbsolutePath(s)) return juce::File(s).getFileNameWithoutExtension().toStdString();
        return {};
    }

  private:
    PluginFormatDescriptor descriptor_;
    bool backfillDefaults_ = false;
};

} // namespace

void registerJuceFormatBackends(PluginFormatRegistry& registry) {
    const auto add = [&](PluginFormatDescriptor format, bool backfillDefaults) {
        if (!findJuceDiscoveryFormat(juce::String::fromUTF8(format.id.c_str()))) return;
        registry.registerBackend(std::make_shared<JuceFormatDiscovery>(std::move(format), backfillDefaults));
    };
#if JUCE_MAC
    // AudioUnit first on macOS for parity with Nota plugin lookup priority.
    add(audioUnitFormatDescriptor(), /*backfillDefaults=*/false);
#endif
    add(vst3FormatDescriptor(), /*backfillDefaults=*/true);
}

} // namespace nota::plugins::detail
