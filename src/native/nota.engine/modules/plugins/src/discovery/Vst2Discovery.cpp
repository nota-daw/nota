// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "discovery/FileFormatDiscovery.h"

#include "nota/core/Utf8Path.h"
#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/PluginFormatRegistry.h"

#include <cstdlib>
#include <filesystem>
#include <string>

#if defined(_WIN32)
#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#endif

namespace nota::plugins::detail {
namespace {

namespace fs = std::filesystem;

#if defined(_WIN32)
std::string envVarUtf8(const wchar_t* wideName) {
    if (const wchar_t* w = ::_wgetenv(wideName); w != nullptr && *w != L'\0') { return core::pathToUtf8(fs::path(w)); }
    return {};
}

std::string readWinRegistryVstPath() {
    HKEY key = nullptr;
    if (::RegOpenKeyExW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\VST", 0, KEY_READ, &key) != ERROR_SUCCESS) return {};
    wchar_t buf[1024]{};
    DWORD bytes = sizeof(buf);
    DWORD type = 0;
    const LONG rc = ::RegQueryValueExW(key, L"VSTPluginsPath", nullptr, &type, reinterpret_cast<LPBYTE>(buf), &bytes);
    ::RegCloseKey(key);
    if (rc != ERROR_SUCCESS || (type != REG_SZ && type != REG_EXPAND_SZ)) return {};
    return core::pathToUtf8(fs::path(buf));
}
#endif

bool hasVst2Extension(const fs::path& p) {
    const std::string ext = lowerAscii(core::pathToUtf8(p.extension()));
#if defined(__APPLE__)
    return ext == ".vst";
#elif defined(_WIN32)
    return ext == ".dll";
#else
    return ext == ".so";
#endif
}

DiscoveryPaths vst2DefaultPaths() {
    DiscoveryPaths out;
#if defined(__APPLE__)
    if (const char* home = std::getenv("HOME"); home != nullptr && *home != '\0') {
        appendUnique(out, (fs::path(home) / "Library" / "Audio" / "Plug-Ins" / "VST").string());
    }
    appendUnique(out, "/Library/Audio/Plug-Ins/VST");
#elif defined(_WIN32)
    appendUnique(out, readWinRegistryVstPath());
    if (const std::string pf = envVarUtf8(L"ProgramFiles"); !pf.empty()) {
        const auto pfPath = core::utf8ToPath(pf);
        appendUnique(out, core::pathToUtf8(pfPath / "Steinberg" / "VstPlugins"));
        appendUnique(out, core::pathToUtf8(pfPath / "VstPlugins"));
    }
    if (const std::string cpf = envVarUtf8(L"CommonProgramFiles"); !cpf.empty()) {
        appendUnique(out, core::pathToUtf8(core::utf8ToPath(cpf) / "VST2"));
    }
#else
    if (const char* home = std::getenv("HOME"); home != nullptr && *home != '\0') {
        appendUnique(out, (fs::path(home) / ".vst").string());
    }
    appendUnique(out, "/usr/local/lib/vst");
    appendUnique(out, "/usr/lib/vst");
#endif
    appendEnvPaths(out, "VST_PATH", L"VST_PATH", /*normalize=*/false);
    return out;
}

bool vst2Matches(const fs::path& p, bool isDir, bool isFile) {
    return (isDir || isFile) && hasVst2Extension(p);
}

} // namespace

void registerVst2FormatBackend(PluginFormatRegistry& registry) {
    registry.registerBackend(makeFileFormatDiscovery(FileFormatSpec{
        .descriptor = &vst2FormatDescriptor,
        .defaultPaths = &vst2DefaultPaths,
        .matchesEntry = &vst2Matches,
        .exists = &pathExists,
        .allowRootCandidate = true,
        .normalizeDiscovered = false,
        .trimTrailingSlash = false,
        .timestampMode = DiscoveryTimestampMode::PathOnly,
    }));
}

} // namespace nota::plugins::detail
