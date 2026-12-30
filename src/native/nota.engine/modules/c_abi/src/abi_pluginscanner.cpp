// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// C ABI adapter for plugin discovery and catalog (AR-7).
// Delegates strictly to nota::pluginscanner (JUCE-free interface).

#include "nota/nota_engine.h"

#include "nota/dsp/PluginContracts.h"
#include "nota/pluginhost/PluginHostBackendRegistry.h"
#include "nota/pluginhost/PluginHostModule.h"
#include "nota/pluginscanner/PluginScannerModule.h"

#include <cstddef>
#include <cstdint>
#include <string>

extern "C" NOTA_API int32_t nota_pluginhost_scan(const char* worker_path) {
    return nota_pluginhost_scan_ex(worker_path, nullptr, 0);
}

extern "C" NOTA_API int32_t nota_pluginhost_scan_ex(const char* worker_path, const char* only_dir, int32_t flags) {
    return nota_pluginhost_scan_format(worker_path, nullptr, only_dir, flags);
}

extern "C" NOTA_API int32_t nota_pluginhost_scan_format(
    const char* worker_path, const char* format, const char* only_dir, int32_t flags) {
    if (worker_path == nullptr) return -1;
    try {
        nota::pluginhost::sharedPluginHost().setCatalog(nota::pluginscanner::sharedCatalogPtr());
        return nota::pluginscanner::sharedScanner().scanEx(
            worker_path, only_dir, flags, format != nullptr ? format : "");
    } catch (...) {
        return -3; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API int32_t nota_pluginhost_scan_progress(int32_t* done, int32_t* total) {
    const auto prog = nota::pluginscanner::sharedScanner().progress();
    if (done != nullptr) *done = prog.done;
    if (total != nullptr) *total = prog.total;
    return prog.scanning ? 1 : 0;
}

extern "C" NOTA_API const char* nota_pluginhost_scan_current(void) {
    thread_local std::string name;
    name = nota::pluginscanner::sharedScanner().currentPlugin();
    return name.c_str();
}

extern "C" NOTA_API int32_t nota_pluginhost_scan_failed_count(void) {
    auto& catalog = nota::pluginscanner::sharedCatalog();
    catalog.loadFailedOnce();
    return catalog.failedCount();
}

extern "C" NOTA_API int32_t nota_pluginhost_plugin_count(void) {
    auto& catalog = nota::pluginscanner::sharedCatalog();
    catalog.loadOnce();
    return catalog.count();
}

extern "C" NOTA_API const char* nota_pluginhost_plugin_desc(int32_t index) {
    auto& catalog = nota::pluginscanner::sharedCatalog();
    catalog.loadOnce();
    thread_local std::string line;
    line = catalog.descLine(index);
    return line.empty() ? nullptr : line.c_str();
}

extern "C" NOTA_API NotaResult nota_pluginhost_plugin_entry(int32_t index, NotaPluginCatalogEntry* entry) {
    if (entry == nullptr) return NOTA_ERR_INVALID_ARG;
    *entry = {};
    try {
        auto& catalog = nota::pluginscanner::sharedCatalog();
        catalog.loadOnce();
        thread_local nota::dsp::PluginDescriptor descriptor;
        if (!catalog.descriptorAt(index, descriptor)) return NOTA_ERR_INVALID_ARG;
        const char* format = descriptor.formatName == "VST" ? "VST2" : descriptor.formatName.c_str();
        *entry = {descriptor.identifier.c_str(), descriptor.name.c_str(), format, descriptor.manufacturerName.c_str(),
            descriptor.category.c_str(), descriptor.isInstrument ? 1 : 0};
        return NOTA_OK;
    } catch (...) { return NOTA_ERR_UNKNOWN; }
}

extern "C" NOTA_API int32_t nota_pluginhost_plugin_has_ara(int32_t index) {
    auto& catalog = nota::pluginscanner::sharedCatalog();
    catalog.loadOnce();
    nota::dsp::PluginDescriptor descriptor;
    return catalog.descriptorAt(index, descriptor) && descriptor.hasAra ? 1 : 0;
}

extern "C" NOTA_API const char* nota_pluginhost_plugin_id(int32_t index) {
    auto& catalog = nota::pluginscanner::sharedCatalog();
    catalog.loadOnce();
    thread_local std::string id;
    id = catalog.idAt(index);
    return id.empty() ? nullptr : id.c_str();
}

extern "C" NOTA_API int32_t nota_pluginhost_index_of_id(const char* identifier) {
    auto& catalog = nota::pluginscanner::sharedCatalog();
    catalog.loadOnce();
    return catalog.indexOfId(identifier);
}

extern "C" NOTA_API NotaResult nota_pluginhost_add_scan_path(const char* dir) {
    if (dir == nullptr) return NOTA_ERR_INVALID_ARG;
    auto& catalog = nota::pluginscanner::sharedCatalog();
    catalog.loadScanPathsOnce();
    (void)catalog.addScanPathFor("VST3", dir);
    return NOTA_OK;
}

extern "C" NOTA_API NotaResult nota_pluginhost_remove_scan_path(int32_t index) {
    auto& catalog = nota::pluginscanner::sharedCatalog();
    catalog.loadScanPathsOnce();
    return catalog.removeScanPathFor("VST3", index) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}

extern "C" NOTA_API int32_t nota_pluginhost_scan_path_count(void) {
    auto& catalog = nota::pluginscanner::sharedCatalog();
    catalog.loadScanPathsOnce();
    return catalog.scanPathCountFor("VST3");
}

extern "C" NOTA_API const char* nota_pluginhost_scan_path(int32_t index) {
    auto& catalog = nota::pluginscanner::sharedCatalog();
    catalog.loadScanPathsOnce();
    thread_local std::string path;
    path = catalog.scanPathAtFor("VST3", index);
    return path.empty() ? nullptr : path.c_str();
}

extern "C" NOTA_API int32_t nota_pluginhost_default_scan_path_count(const char* format) {
    try {
        return static_cast<int32_t>(nota::pluginscanner::sharedCatalog().defaultScanPathsFor(format).size());
    } catch (...) {
        return 0; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API const char* nota_pluginhost_default_scan_path(const char* format, int32_t index) {
    try {
        const auto all = nota::pluginscanner::sharedCatalog().defaultScanPathsFor(format);
        if (index < 0 || index >= static_cast<int32_t>(all.size())) return nullptr;
        thread_local std::string path;
        path = all[static_cast<size_t>(index)];
        return path.c_str();
    } catch (...) {
        return nullptr; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API int32_t nota_pluginhost_restore_default_scan_paths(const char* format) {
    if (format == nullptr) return 0;
    try {
        auto& catalog = nota::pluginscanner::sharedCatalog();
        catalog.loadScanPathsOnce();
        return catalog.restoreDefaultScanPaths(format);
    } catch (...) {
        return 0; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API int32_t nota_pluginhost_is_scan_path_removed(const char* dir) {
    if (dir == nullptr) return 0;
    try {
        auto& catalog = nota::pluginscanner::sharedCatalog();
        catalog.loadScanPathsOnce();
        return catalog.isScanPathRemovedFor("VST3", dir) ? 1 : 0;
    } catch (...) {
        return 0; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API int32_t nota_pluginhost_format_count(void) {
    try {
        nota::pluginhost::registerBuiltinHostBackends();
        return static_cast<int32_t>(nota::pluginhost::PluginHostBackendRegistry::instance().listFormats().size());
    } catch (...) {
        return 0; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API const char* nota_pluginhost_format_id(int32_t index) {
    try {
        nota::pluginhost::registerBuiltinHostBackends();
        const auto formats = nota::pluginhost::PluginHostBackendRegistry::instance().listFormats();
        if (index < 0 || index >= static_cast<int32_t>(formats.size())) return nullptr;
        thread_local std::string id;
        id = formats[static_cast<size_t>(index)].id;
        return id.empty() ? nullptr : id.c_str();
    } catch (...) {
        return nullptr; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API const char* nota_pluginhost_format_display_name(const char* format) {
    if (format == nullptr || *format == '\0') return nullptr;
    try {
        nota::pluginhost::registerBuiltinHostBackends();
        const auto backend = nota::pluginhost::PluginHostBackendRegistry::instance().find(format);
        if (!backend) return nullptr;
        thread_local std::string display;
        display = backend->descriptor().displayName;
        return display.empty() ? nullptr : display.c_str();
    } catch (...) {
        return nullptr; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API int32_t nota_pluginhost_format_is_file_based(const char* format) {
    if (format == nullptr || *format == '\0') return 0;
    try {
        nota::pluginhost::registerBuiltinHostBackends();
        const auto backend = nota::pluginhost::PluginHostBackendRegistry::instance().find(format);
        return (backend && backend->descriptor().isFileBased) ? 1 : 0;
    } catch (...) {
        return 0; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API NotaResult nota_pluginhost_add_scan_path_for(const char* format, const char* dir) {
    if (format == nullptr || *format == '\0' || dir == nullptr || *dir == '\0') return NOTA_ERR_INVALID_ARG;
    try {
        auto& catalog = nota::pluginscanner::sharedCatalog();
        catalog.loadScanPathsOnce();
        return catalog.addScanPathFor(format, dir) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
    } catch (...) {
        return NOTA_ERR_INVALID_ARG; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API NotaResult nota_pluginhost_remove_scan_path_for(const char* format, int32_t index) {
    if (format == nullptr || *format == '\0') return NOTA_ERR_INVALID_ARG;
    try {
        auto& catalog = nota::pluginscanner::sharedCatalog();
        catalog.loadScanPathsOnce();
        return catalog.removeScanPathFor(format, index) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
    } catch (...) {
        return NOTA_ERR_INVALID_ARG; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API int32_t nota_pluginhost_scan_path_count_for(const char* format) {
    if (format == nullptr || *format == '\0') return 0;
    try {
        auto& catalog = nota::pluginscanner::sharedCatalog();
        catalog.loadScanPathsOnce();
        return catalog.scanPathCountFor(format);
    } catch (...) {
        return 0; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API const char* nota_pluginhost_scan_path_for(const char* format, int32_t index) {
    if (format == nullptr || *format == '\0') return nullptr;
    try {
        auto& catalog = nota::pluginscanner::sharedCatalog();
        catalog.loadScanPathsOnce();
        thread_local std::string path;
        path = catalog.scanPathAtFor(format, index);
        return path.empty() ? nullptr : path.c_str();
    } catch (...) {
        return nullptr; // AR-7: nothing unwinds across the C ABI
    }
}

extern "C" NOTA_API int32_t nota_pluginhost_is_scan_path_removed_for(const char* format, const char* dir) {
    if (format == nullptr || *format == '\0' || dir == nullptr) return 0;
    try {
        auto& catalog = nota::pluginscanner::sharedCatalog();
        catalog.loadScanPathsOnce();
        return catalog.isScanPathRemovedFor(format, dir) ? 1 : 0;
    } catch (...) {
        return 0; // AR-7: nothing unwinds across the C ABI
    }
}
