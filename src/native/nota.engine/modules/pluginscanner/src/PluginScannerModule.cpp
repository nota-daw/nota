// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/pluginscanner/PluginScannerModule.h"

#include "backends/clap/ClapScanBackend.h"
#include "backends/juce/JucePluginFormatBackend.h"
#ifdef NOTA_HAS_LV2
#include "backends/lv2/Lv2ScanBackend.h"
#endif
#include "backends/vst2/Vst2ScanBackend.h"
#include "nota/dsp/PluginContracts.h"
#include "nota/core/ConfigFile.h"
#include "nota/core/Utf8Path.h"
#include "nota/pluginscanner/wire/ScanWireCodec.h"
#include "nota/pluginscanner/PluginScannerImpl.h"
#include "nota/pluginscanner/PluginFormatRegistry.h"
#include "nota/pluginscanner/PluginCatalogImpl.h"

#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <iostream>
#include <memory>
#include <mutex>
#include <optional>
#include <string>
#include <string_view>
#include <system_error>
#include <vector>
#include <utility>

#if defined(_WIN32)
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#endif

namespace nota::pluginscanner {
namespace {

// The app registers all formats in lookup order. A worker requests exactly one canonical ID.
void registerBuiltinFormats(PluginFormatRegistry& registry, std::optional<std::string_view> only = std::nullopt) {
    detail::registerJuceFormatBackends(registry, only);
    if (!only || *only == dsp::clapFormatDescriptor().id) detail::registerClapFormatBackend(registry);
#ifdef NOTA_HAS_LV2
    if (!only || *only == dsp::lv2FormatDescriptor().id) detail::registerLv2FormatBackend(registry);
#endif
    if (!only || *only == dsp::vst2FormatDescriptor().id) detail::registerVst2FormatBackend(registry);
}

[[noreturn]] void exitWorkerNow(int code) {
    std::fflush(stdout);
    std::fflush(stderr);
#if defined(_WIN32)
    ::TerminateProcess(::GetCurrentProcess(), static_cast<UINT>(code));
#endif
    std::_Exit(code);
}

} // namespace

void registerBuiltinFormatBackends() {
    static std::once_flag once;
    std::call_once(once, [] { registerBuiltinFormats(PluginFormatRegistry::instance()); });
}

std::string supportDirPath() {
    if (const std::string over = core::cfgfile::dataDirOverride(); !over.empty()) {
        std::error_code ec;
        std::filesystem::create_directories(core::utf8ToPath(over), ec);
        return over;
    }
#if defined(_WIN32)
    if (const wchar_t* w = ::_wgetenv(L"NOTA_DATA_DIR"); w != nullptr && *w != L'\0') {
        const std::filesystem::path p(w);
        std::error_code ec;
        std::filesystem::create_directories(p, ec);
        return core::pathToUtf8(p);
    }
#else
    if (const char* env = std::getenv("NOTA_DATA_DIR"); env != nullptr && *env != '\0') {
        std::error_code ec;
        std::filesystem::create_directories(core::utf8ToPath(env), ec);
        return std::string(env);
    }
#endif
#if defined(__APPLE__)
    if (const char* home = std::getenv("HOME"); home != nullptr && *home != '\0') {
        const auto dir = std::filesystem::path(home) / "Library" / "Application Support" / "Nota";
        std::error_code ec;
        std::filesystem::create_directories(dir, ec);
        return core::pathToUtf8(dir);
    }
#endif
    return core::cfgfile::dataDir();
}

std::shared_ptr<PluginCatalogImpl> sharedCatalogPtr() {
    registerBuiltinFormatBackends();
    static auto catalog = std::make_shared<PluginCatalogImpl>(&PluginFormatRegistry::instance(), std::string{}, true);
    return catalog;
}

PluginCatalogImpl& sharedCatalog() {
    return *sharedCatalogPtr();
}

PluginScannerImpl& sharedScanner() {
    registerBuiltinFormatBackends();
    static auto scanner = std::make_unique<PluginScannerImpl>(sharedCatalogPtr(), &PluginFormatRegistry::instance());
    return *scanner;
}

std::shared_ptr<PluginCatalogImpl> createCatalog(const PluginFormatRegistry* registry, std::string supportDirOverride) {
    return std::make_shared<PluginCatalogImpl>(registry, std::move(supportDirOverride), false);
}

std::shared_ptr<PluginScannerImpl> createScanner(
    std::shared_ptr<PluginCatalogImpl> catalog, const PluginFormatRegistry* registry, std::string workerPath) {
    return std::make_shared<PluginScannerImpl>(std::move(catalog), registry, std::move(workerPath));
}

int runScannerWorker(int argc, char** argv) {
    if (argc < 3) {
        std::cerr << "usage: nota-scanworker <formatName> <fileOrIdentifier>\n";
        return 2;
    }

    const std::string_view formatName = argv[1];
    PluginFormatRegistry registry;
    registerBuiltinFormats(registry, formatName);
    const std::string candidateId = argv[2];
    const auto backend = registry.find(formatName);
    if (!backend) {
        std::cerr << "unknown format: " << formatName << '\n';
        return 3;
    }

    std::vector<dsp::PluginDescriptor> found;
    (void)backend->probeInWorker(candidateId, found);
    std::cout << encodeScanResults(found) << std::endl;
    exitWorkerNow(0);
}

} // namespace nota::pluginscanner
