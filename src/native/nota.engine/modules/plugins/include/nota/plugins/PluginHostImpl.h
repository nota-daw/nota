// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// PluginHostImpl — format-agnostic in-process plugin host implementing nota::dsp::IPluginHost.
// Consumes an injected IPluginLookup and PluginHostBackendRegistry with zero dependency on nota_pluginscanner.

#pragma once

#include "nota/plugins/IPluginLookup.h"

#include "nota/dsp/PluginContracts.h"
#include "nota/plugins/Export.h"

#include <cstdint>
#include <memory>
#include <string>

namespace nota::plugins {

class PluginHostBackendRegistry;

class NOTA_PLUGINS_API PluginHostImpl final : public dsp::IPluginHost {
  public:
    explicit PluginHostImpl(
        std::shared_ptr<const plugins::IPluginLookup> catalog = nullptr, PluginHostBackendRegistry* registry = nullptr);
    PluginHostImpl(
        std::shared_ptr<const plugins::IPluginLookup> catalog, std::shared_ptr<PluginHostBackendRegistry> registry);
    ~PluginHostImpl() override;

    PluginHostImpl(const PluginHostImpl&) = delete;
    PluginHostImpl& operator=(const PluginHostImpl&) = delete;

    std::shared_ptr<const plugins::IPluginLookup> catalog() const;
    PluginHostBackendRegistry& backendRegistry() const noexcept;

    [[nodiscard]] std::shared_ptr<dsp::Instrument> createInstrument(
        int32_t catalogIndex, double sampleRate, int32_t maxBlock) override;
    [[nodiscard]] std::shared_ptr<dsp::Device> createEffect(
        int32_t catalogIndex, double sampleRate, int32_t maxBlock) override;
    [[nodiscard]] std::shared_ptr<dsp::Instrument> createInstrumentById(
        const std::string& identifier, double sampleRate, int32_t maxBlock) override;
    [[nodiscard]] std::shared_ptr<dsp::Device> createEffectById(
        const std::string& identifier, double sampleRate, int32_t maxBlock) override;

    [[nodiscard]] std::shared_ptr<dsp::Device> createMissingEffect(
        const std::string& identifier, const std::string& name, double sampleRate, int32_t maxBlock) override;
    [[nodiscard]] std::shared_ptr<dsp::Instrument> createMissingInstrument(
        const std::string& identifier, const std::string& name, double sampleRate, int32_t maxBlock) override;

    dsp::PluginLoadsServiced servicePluginLoads() override;
    int32_t pendingPluginLoads() const override;
    void setPluginAutoloadScope(bool enabled) override;
    std::string takeFrozenPluginNotice() override;
    void setAudioWorkgroup(void* workgroup) override;
    void pumpMessageThreadIfNeeded() override;

    bool openTestWindow();
    int32_t pumpMessages();

  private:
    std::shared_ptr<const plugins::IPluginLookup> catalog_;
    std::shared_ptr<PluginHostBackendRegistry> registryOwner_;
    PluginHostBackendRegistry* registry_ = nullptr;
};

} // namespace nota::plugins
