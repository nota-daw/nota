// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/PluginDescriptor.h"
#include "nota/plugins/IPluginFormatBackend.h"

#include <cstdint>
#include <filesystem>
#include <string>
#include <utility>
#include <vector>

namespace nota::test {

/// In-memory CLAP backend mock shared by the pluginscanner tests.
class MockClapBackend final : public nota::plugins::IPluginFormatBackend {
  public:
    explicit MockClapBackend(std::filesystem::path pluginDir, std::vector<std::string> existingBundles)
        : pluginDir_(std::move(pluginDir)), existing_(std::move(existingBundles)) {}

    void setExisting(std::vector<std::string> existingBundles) { existing_ = std::move(existingBundles); }

    nota::plugins::PluginFormatDescriptor descriptor() const override {
        return nota::plugins::PluginFormatDescriptor{
            nota::plugins::PluginFormatKind::Clap,
            "CLAP",
            "CLAP",
            true,
            true,
        };
    }

    bool hasDefaultScanPathBackfill() const override { return true; }

    std::vector<std::string> defaultSearchPaths() const override { return {pluginDir_.string()}; }

    std::vector<std::string> discoverCandidates(
        const std::vector<std::string>& searchPaths, const std::string& onlyDir) const override {
        (void)searchPaths;
        std::vector<std::string> out;
        if (!onlyDir.empty() && std::filesystem::path(onlyDir) != pluginDir_) return out;
        for (const auto& bundle : existing_) out.push_back(bundle);
        return out;
    }

    bool candidateExists(const std::string& candidateId) const override {
        for (const auto& bundle : existing_) {
            if (bundle == candidateId) return true;
        }
        return false;
    }

    int64_t candidateTimestampMs(const std::string& candidateId) const override {
        for (const auto& bundle : existing_) {
            if (bundle == candidateId) return 123456789LL;
        }
        return 0;
    }

    std::string candidateDisplayName(const std::string& candidateId) const override {
        return std::filesystem::path(candidateId).stem().string();
    }

  private:
    std::filesystem::path pluginDir_;
    std::vector<std::string> existing_;
};

} // namespace nota::test
