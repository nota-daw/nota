// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "discovery/FileFormatDiscovery.h"

#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/PluginFormatRegistry.h"

#include <cstdlib>
#include <filesystem>
#include <system_error>

namespace nota::plugins::detail {
namespace {

namespace fs = std::filesystem;

bool isLv2Bundle(const fs::path& dir) {
    std::error_code ec;
    return fs::is_regular_file(dir / "manifest.ttl", ec);
}

DiscoveryPaths lv2DefaultPaths() {
    DiscoveryPaths paths;
    // LV2_PATH replaces the standard folders, as in other LV2 hosts.
    appendEnvPaths(paths, "LV2_PATH", L"LV2_PATH", /*normalize=*/true, /*trimTrailingSlash=*/true);
    if (!paths.empty()) return paths;

#if defined(_WIN32)
    if (const wchar_t* dir = ::_wgetenv(L"APPDATA")) appendNormalized(paths, fs::path(dir) / "LV2", true);
    if (const wchar_t* dir = ::_wgetenv(L"COMMONPROGRAMFILES")) appendNormalized(paths, fs::path(dir) / "LV2", true);
#else
    const char* home = std::getenv("HOME");
#if defined(__APPLE__)
    if (home) appendNormalized(paths, fs::path(home) / "Library/Audio/Plug-Ins/LV2", true);
#endif
    if (home) appendNormalized(paths, fs::path(home) / ".lv2", true);
#if defined(__APPLE__)
    appendNormalized(paths, "/Library/Audio/Plug-Ins/LV2", true);
#endif
    appendNormalized(paths, "/usr/local/lib/lv2", true);
    appendNormalized(paths, "/usr/lib/lv2", true);
    std::error_code ec;
    for (const char* dir : {"/usr/lib64/lv2", "/usr/lib/x86_64-linux-gnu/lv2", "/usr/lib/aarch64-linux-gnu/lv2"})
        if (fs::is_directory(dir, ec)) appendNormalized(paths, dir, true);
#endif
    return paths;
}

bool lv2Matches(const fs::path& p, bool isDir, bool /*isFile*/) {
    return isDir && isLv2Bundle(p);
}

} // namespace

void registerLv2FormatBackend(PluginFormatRegistry& registry) {
    registry.registerBackend(makeFileFormatDiscovery(FileFormatSpec{
        .descriptor = &lv2FormatDescriptor,
        .defaultPaths = &lv2DefaultPaths,
        .matchesEntry = &lv2Matches,
        .exists = &isLv2Bundle,
        .allowRootCandidate = true,
        .normalizeDiscovered = true,
        .trimTrailingSlash = true,
        .timestampMode = DiscoveryTimestampMode::RecursiveBundle,
    }));
}

} // namespace nota::plugins::detail
