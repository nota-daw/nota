// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// FileFormatDiscovery — shared JUCE-free filesystem discovery helpers and
// per-format registration entry points (CLAP, LV2, VST2).

#pragma once

#include "nota/plugins/IPluginFormatBackend.h"
#include "nota/plugins/PluginDescriptor.h"

#include <filesystem>
#include <memory>
#include <string>
#include <string_view>
#include <vector>

namespace nota::plugins {
class PluginFormatRegistry;

namespace detail {

using DiscoveryPaths = std::vector<std::string>;

enum class DiscoveryTimestampMode { FileOrMacBundle, RecursiveBundle, PathOnly };

struct FileFormatSpec {
    PluginFormatDescriptor (*descriptor)() = nullptr;
    DiscoveryPaths (*defaultPaths)() = nullptr;
    bool (*matchesEntry)(const std::filesystem::path& path, bool isDir, bool isFile) = nullptr;
    bool (*exists)(const std::filesystem::path& path) = nullptr;
    bool allowRootCandidate = false;
    bool normalizeDiscovered = true;
    bool trimTrailingSlash = false;
    DiscoveryTimestampMode timestampMode = DiscoveryTimestampMode::PathOnly;
};

[[nodiscard]] std::string lowerAscii(std::string_view text);
void appendUnique(DiscoveryPaths& paths, const std::string& value);
void appendNormalized(DiscoveryPaths& paths, const std::filesystem::path& path, bool trimTrailingSlash = false);
void appendEnvPaths(
    DiscoveryPaths& out, const char* unixVar, const wchar_t* winVar, bool normalize, bool trimTrailingSlash = false);
[[nodiscard]] bool pathExists(const std::filesystem::path& path);
[[nodiscard]] std::shared_ptr<IPluginFormatBackend> makeFileFormatDiscovery(FileFormatSpec spec);

void registerClapFormatBackend(PluginFormatRegistry& registry);
void registerLv2FormatBackend(PluginFormatRegistry& registry);
void registerVst2FormatBackend(PluginFormatRegistry& registry);
void registerFileFormatBackends(PluginFormatRegistry& registry);

} // namespace detail
} // namespace nota::plugins
