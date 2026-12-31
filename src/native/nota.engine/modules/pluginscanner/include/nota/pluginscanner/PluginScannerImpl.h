// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginScannerImpl — format-agnostic scan coordinator implementing IPluginScanner.

#pragma once

#include "nota/plugins/IPluginCatalog.h"
#include "nota/pluginscanner/IPluginScanner.h"
#include "nota/pluginscanner/Export.h"
#include "nota/plugins/PluginCatalogImpl.h"
#include "nota/plugins/PluginFormatRegistry.h"

#include <atomic>
#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <string_view>

namespace nota::pluginscanner {

inline constexpr int32_t kScanRetryFailedFlag = 1;

class NOTA_PLUGINSCANNER_API PluginScannerImpl final : public IPluginScanner {
  public:
    explicit PluginScannerImpl(std::shared_ptr<plugins::PluginCatalogImpl> catalog,
        const plugins::PluginFormatRegistry* registry = nullptr, std::string workerPath = {},
        int probeTimeoutMs = 30000, int finalRetryTimeoutMs = 120000);
    ~PluginScannerImpl() override;

    PluginScannerImpl(const PluginScannerImpl&) = delete;
    PluginScannerImpl& operator=(const PluginScannerImpl&) = delete;

    plugins::IPluginCatalog& catalog() override;
    const plugins::IPluginCatalog& catalog() const override;

    void setWorkerPath(std::string workerPath);

    int32_t scan(bool rescanFailed) override;
    int32_t scanDirectory(const std::string& dir) override;
    // `onlyFormat`: the id of the one format to scan for; empty scans for every format.
    int32_t scanEx(std::string_view workerPath, const char* onlyDir, int32_t flags, std::string_view onlyFormat = {});

    PluginScanProgress progress() const override;
    std::string currentPlugin() const;
    bool isScanning() const override;
    void stopScan() override;

  private:
    std::shared_ptr<plugins::PluginCatalogImpl> catalog_;
    const plugins::PluginFormatRegistry* registry_ = nullptr;
    std::string workerPath_;
    int probeTimeoutMs_ = 30000;
    int finalRetryTimeoutMs_ = 120000;

    mutable std::mutex scanMutex_;
    std::atomic<bool> scanning_{false};
    std::atomic<bool> stopRequested_{false};
    std::atomic<int32_t> done_{0};
    std::atomic<int32_t> total_{0};

    mutable std::mutex currentMutex_;
    std::string current_;
};

} // namespace nota::pluginscanner

namespace nota {
namespace scanner = pluginscanner;
} // namespace nota
