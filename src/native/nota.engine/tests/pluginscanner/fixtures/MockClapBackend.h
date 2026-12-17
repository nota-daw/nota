// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "nota/dsp/PluginContracts.h"
#include "nota/pluginscanner/IPluginFormatBackend.h"

#include <cstdint>
#include <filesystem>
#include <string>
#include <utility>
#include <vector>

namespace nota::test {

/// In-memory CLAP backend mock shared by the pluginscanner tests.
class MockClapBackend final : public nota::pluginscanner::IPluginFormatBackend {
  public:
    explicit MockClapBackend(std::filesystem::path pluginDir, std::vector<std::string> existingBundles)
        : pluginDir_(std::move(pluginDir)), existing_(std::move(existingBundles)) {}

    void setExisting(std::vector<std::string> existingBundles) { existing_ = std::move(existingBundles); }

    nota::dsp::PluginFormatDescriptor descriptor() const override {
        return nota::dsp::PluginFormatDescriptor{
            nota::dsp::PluginFormatKind::Clap,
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

    bool probeInWorker(
        const std::string& candidateId, std::vector<nota::dsp::PluginDescriptor>& outDescriptors) const override {
        nota::dsp::PluginDescriptor d;
        d.identifier = "CLAP-" + candidateDisplayName(candidateId) + "-deadbeef-1234";
        d.name = candidateDisplayName(candidateId);
        d.descriptiveName = d.name + " CLAP";
        d.formatName = "CLAP";
        d.format = nota::dsp::PluginFormatKind::Clap;
        d.category = "Synth|Analog";
        d.manufacturerName = "MockAudio";
        d.version = "1.0.0";
        d.fileOrIdentifier = candidateId;
        d.uniqueId = 0x1234;
        d.isInstrument = true;
        d.numInputChannels = 0;
        d.numOutputChannels = 2;
        outDescriptors.push_back(std::move(d));
        return true;
    }

  private:
    std::filesystem::path pluginDir_;
    std::vector<std::string> existing_;
};

} // namespace nota::test
