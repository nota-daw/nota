// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/Export.h"
#include "nota/plugins/IPluginLookup.h"
#include "nota/plugins/PluginDescriptor.h"

#include <cstdint>
#include <string>
#include <vector>

namespace nota::plugins {

class NOTA_PLUGINS_API IPluginCatalog : public IPluginLookup {
  public:
    ~IPluginCatalog() override;

    virtual int32_t count() const = 0;
    virtual int32_t indexOfId(const char* identifier) const = 0;
    virtual std::string descLine(int32_t index) const = 0;
    virtual std::string idAt(int32_t index) const = 0;
    virtual std::vector<PluginFormatDescriptor> supportedFormats() const = 0;
    virtual std::vector<std::string> scanPathsFor(const std::string& formatId) const = 0;
    virtual bool addScanPathFor(const std::string& formatId, const std::string& dir) = 0;
    virtual bool removeScanPathFor(const std::string& formatId, int32_t index) = 0;
    virtual int32_t scanPathCountFor(const std::string& formatId) const = 0;
    virtual std::string scanPathAtFor(const std::string& formatId, int32_t index) const = 0;
    virtual bool isScanPathRemovedFor(const std::string& formatId, const std::string& dir) const = 0;
    virtual int32_t restoreDefaultScanPaths(const char* format) = 0;

    virtual int32_t failedCount() const = 0;
    virtual void clearFailed() = 0;
};

} // namespace nota::plugins
