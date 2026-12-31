// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/IPluginCatalog.h"
#include "nota/pluginscanner/Export.h"

#include <cstdint>
#include <string>

namespace nota::pluginscanner {

struct PluginScanProgress {
    bool scanning = false;
    int32_t done = 0;
    int32_t total = 0;
    std::string currentPlugin;
};

class NOTA_PLUGINSCANNER_API IPluginScanner {
  public:
    virtual ~IPluginScanner();

    virtual plugins::IPluginCatalog& catalog() = 0;
    virtual const plugins::IPluginCatalog& catalog() const = 0;

    virtual int32_t scan(bool rescanFailed) = 0;
    virtual int32_t scanDirectory(const std::string& dir) = 0;
    virtual PluginScanProgress progress() const = 0;
    virtual bool isScanning() const = 0;
    virtual void stopScan() = 0;
};

} // namespace nota::pluginscanner
