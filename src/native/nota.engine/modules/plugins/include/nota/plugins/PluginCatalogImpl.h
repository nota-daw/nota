// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginCatalogImpl — thread-safe, format-agnostic plugin catalog implementing IPluginCatalog.
// Preserves lossless legacy plugins.xml compatibility alongside per-format scanpaths & failed tracking.

#pragma once

#include "nota/plugins/IPluginFormatBackend.h"
#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/IPluginCatalog.h"
#include "nota/plugins/Export.h"
#include "nota/plugins/PluginFormatRegistry.h"

#include <cstdint>
#include <functional>
#include <map>
#include <memory>
#include <shared_mutex>
#include <string>
#include <vector>

namespace nota::plugins {

class NOTA_PLUGINS_API PluginCatalogImpl final : public IPluginCatalog {
  public:
    explicit PluginCatalogImpl(const PluginFormatRegistry* registry = nullptr, std::string supportDirOverride = {},
        bool autoLoadOnRead = false);
    explicit PluginCatalogImpl(std::shared_ptr<const PluginFormatRegistry> registry,
        std::string supportDirOverride = {}, bool autoLoadOnRead = false);
    ~PluginCatalogImpl() override;

    PluginCatalogImpl(const PluginCatalogImpl&) = delete;
    PluginCatalogImpl& operator=(const PluginCatalogImpl&) = delete;

    // IPluginCatalog
    int32_t count() const override;
    int32_t indexOfId(const char* identifier) const override;
    std::string descLine(int32_t index) const override;
    std::string idAt(int32_t index) const override;
    bool descriptorAt(int32_t index, plugins::PluginDescriptor& out) const override;
    bool descriptorOfId(const char* identifier, plugins::PluginDescriptor& out) const override;

    std::vector<plugins::PluginFormatDescriptor> supportedFormats() const override;
    std::vector<std::string> scanPathsFor(const std::string& formatId) const override;
    bool addScanPathFor(const std::string& formatId, const std::string& dir) override;
    bool removeScanPathFor(const std::string& formatId, int32_t index) override;
    int32_t scanPathCountFor(const std::string& formatId) const override;
    std::string scanPathAtFor(const std::string& formatId, int32_t index) const override;
    bool isScanPathRemovedFor(const std::string& formatId, const std::string& dir) const override;
    int32_t restoreDefaultScanPaths(const char* format) override;

    int32_t failedCount() const override;
    void clearFailed() override;

    struct ClapBundleUpdate {
        std::string path;
        std::vector<plugins::PluginDescriptor> products;
        int64_t stamp = 0;
    };

    // Coordinator operations
    std::vector<std::string> defaultScanPathsFor(const char* format) const;
    void addDescriptor(const plugins::PluginDescriptor& desc);
    void replaceProducts(
        const std::string& path, const std::vector<plugins::PluginDescriptor>& products, int64_t stamp);
    void reconcileClapProducts(const std::vector<ClapBundleUpdate>& updates);
    void removeMissingByBackends();
    std::vector<std::string> unknownCandidates(
        const std::string& formatId, const std::vector<std::string>& discovered) const;

    void markFailed(const std::string& formatId, const std::string& candidateId);
    void forgetFailed(const std::string& candidateId);

    // Persistence (message/background threads only, never audio RT)
    void loadOnce();
    void save() const;
    void loadScanPathsOnce();
    void saveScanPaths() const;
    void saveRemoved() const;
    void loadFailedOnce();
    void saveFailed() const;

    std::string effectiveSupportDir() const;
    std::string scanLogPath() const;

  private:
    struct FormatScanState {
        std::vector<std::string> scanPaths;
        std::vector<std::string> removedScanPaths;
        bool loaded = false;
    };

    bool isSupportedFileBasedFormat(const std::string& formatId) const;
    int32_t indexOfIdLocked(const char* identifier) const;
    void loadFormatScanStateLocked(const std::string& dir, const IPluginFormatBackend& backend, bool& outChanged);
    void saveScanPathsFor(const std::string& formatId) const;
    void saveRemovedFor(const std::string& formatId) const;
    void ensureCatalogLoadedIfAuto() const;
    void ensureScanPathsLoadedIfAuto() const;
    void ensureFailedLoadedIfAuto() const;

    std::shared_ptr<const PluginFormatRegistry> registryOwner_;
    const PluginFormatRegistry* registry_ = nullptr;
    std::string supportDirOverride_;
    bool autoLoadOnRead_ = false;

    mutable std::shared_mutex mutex_;
    std::vector<plugins::PluginDescriptor> entries_;
    std::map<std::string, FormatScanState, std::less<>> scanStates_;
    std::map<std::string, int64_t> failed_;
    bool catalogLoaded_ = false;
    bool scanPathsLoaded_ = false;
    bool failedLoaded_ = false;
};

// The default host and scan coordinator share this lazy, process-wide catalog.
NOTA_PLUGINS_API std::shared_ptr<PluginCatalogImpl> sharedCatalogPtr();

} // namespace nota::plugins
