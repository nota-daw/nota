// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "discovery/FileFormatDiscovery.h"

#include "nota/core/Utf8Path.h"
#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/PluginFormatRegistry.h"

#include <cstdlib>
#include <filesystem>

namespace nota::plugins::detail {
namespace {

namespace fs = std::filesystem;

DiscoveryPaths clapDefaultPaths() {
    DiscoveryPaths paths;
#ifdef _WIN32
    if (const auto* dir = ::_wgetenv(L"COMMONPROGRAMFILES")) appendNormalized(paths, fs::path(dir) / "CLAP");
    if (const auto* dir = ::_wgetenv(L"LOCALAPPDATA")) appendNormalized(paths, fs::path(dir) / "Programs/Common/CLAP");
#else
    const auto* home = std::getenv("HOME");
#ifdef __APPLE__
    if (home) appendNormalized(paths, fs::path(home) / "Library/Audio/Plug-Ins/CLAP");
    appendNormalized(paths, "/Library/Audio/Plug-Ins/CLAP");
#else
    if (home) appendNormalized(paths, fs::path(home) / ".clap");
    appendNormalized(paths, "/usr/lib/clap");
#endif
#endif
    appendEnvPaths(paths, "CLAP_PATH", L"CLAP_PATH", /*normalize=*/true);
    return paths;
}

bool clapMatches(const fs::path& p, bool isDir, bool isFile) {
    if (lowerAscii(core::pathToUtf8(p.extension())) != ".clap") return false;
#ifdef __APPLE__
    return isFile || isDir;
#else
    (void)isDir;
    return isFile;
#endif
}

} // namespace

void registerClapFormatBackend(PluginFormatRegistry& registry) {
    registry.registerBackend(makeFileFormatDiscovery(FileFormatSpec{
        .descriptor = &clapFormatDescriptor,
        .defaultPaths = &clapDefaultPaths,
        .matchesEntry = &clapMatches,
        .exists = &pathExists,
        .allowRootCandidate = false,
        .normalizeDiscovered = true,
        .trimTrailingSlash = false,
        .timestampMode = DiscoveryTimestampMode::FileOrMacBundle,
    }));
}

} // namespace nota::plugins::detail
