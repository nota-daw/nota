// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/IPluginCatalog.h"

#include <cstdint>
#include <cstddef>
#include <string>
#include <utility>
#include <vector>

namespace nota::test {

/// In-memory IPluginCatalog stub shared by the pluginhost tests.
class FakeCatalog final : public nota::plugins::IPluginCatalog {
  public:
    void addEntry(nota::plugins::PluginDescriptor desc) { entries_.push_back(std::move(desc)); }

    int32_t count() const override { return static_cast<int32_t>(entries_.size()); }

    int32_t indexOfId(const char* identifier) const override {
        if (identifier == nullptr) return -1;
        for (size_t i = 0; i < entries_.size(); ++i) {
            if (entries_[i].identifier == identifier) return static_cast<int32_t>(i);
        }
        return -1;
    }

    std::string descLine(int32_t index) const override {
        if (index < 0 || index >= count()) return {};
        return entries_[static_cast<size_t>(index)].name;
    }

    std::string idAt(int32_t index) const override {
        if (index < 0 || index >= count()) return {};
        return entries_[static_cast<size_t>(index)].identifier;
    }

    bool descriptorAt(int32_t index, nota::plugins::PluginDescriptor& out) const override {
        if (index < 0 || index >= count()) return false;
        out = entries_[static_cast<size_t>(index)];
        return true;
    }

    bool descriptorOfId(const char* identifier, nota::plugins::PluginDescriptor& out) const override {
        const int32_t idx = indexOfId(identifier);
        return idx >= 0 && descriptorAt(idx, out);
    }

    std::vector<nota::plugins::PluginFormatDescriptor> supportedFormats() const override { return {}; }
    std::vector<std::string> scanPathsFor(const std::string&) const override { return {}; }
    bool addScanPathFor(const std::string&, const std::string&) override { return false; }
    bool removeScanPathFor(const std::string&, int32_t) override { return false; }
    int32_t scanPathCountFor(const std::string&) const override { return 0; }
    std::string scanPathAtFor(const std::string&, int32_t) const override { return {}; }
    bool isScanPathRemovedFor(const std::string&, const std::string&) const override { return false; }
    int32_t restoreDefaultScanPaths(const char*) override { return 0; }
    int32_t failedCount() const override { return 0; }
    void clearFailed() override {}

  private:
    std::vector<nota::plugins::PluginDescriptor> entries_;
};

} // namespace nota::test
