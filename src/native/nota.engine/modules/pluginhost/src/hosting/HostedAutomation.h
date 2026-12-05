// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include <cstdint>

namespace nota::dsp {
class Device;
class Instrument;
struct AutomationLane;
struct AutomationRenderClock;
struct AutomationRenderContext;
struct TransportInfo;
} // namespace nota::dsp

namespace nota::pluginhost {

class IHostedPluginInstance;

namespace detail {

void setHostedAutomationAtStart(IHostedPluginInstance& plugin, int32_t index, float value,
    const dsp::AutomationLane& lane, const dsp::AutomationRenderClock* clock);

class HostedAutomation {
  public:
    HostedAutomation(
        const dsp::AutomationRenderContext* context, const dsp::Device* device, const dsp::Instrument* instrument);

    bool active() const { return active_; }
    int32_t beginPiece(
        IHostedPluginInstance& plugin, dsp::TransportInfo& transport, int32_t offset, int32_t frames) const;

  private:
    const dsp::AutomationRenderContext* context_;
    const dsp::Device* device_;
    const dsp::Instrument* instrument_;
    bool active_ = false;
};

} // namespace detail
} // namespace nota::pluginhost
