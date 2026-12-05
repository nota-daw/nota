// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "hosting/HostedAutomation.h"

#include "nota/dsp/rt/AutomationRender.h"
#include "nota/dsp/rt/AutomationTypes.h"
#include "nota/dsp/rt/TransportInfo.h"
#include "nota/pluginhost/IHostedPluginInstance.h"

#include <algorithm>
#include <cmath>
#include <cstdint>

namespace nota::pluginhost::detail {
namespace {

void setValue(IHostedPluginInstance& plugin, int32_t index, float value) {
    if (index < 0 || index >= plugin.paramCount() || !std::isfinite(value)) return;
    value = std::clamp(value, 0.0f, 1.0f);
    if (plugin.paramGet(index) != value) plugin.paramSet(index, value);
}

} // namespace

void setHostedAutomationAtStart(IHostedPluginInstance& plugin, int32_t index, float value,
    const dsp::AutomationLane& lane, const dsp::AutomationRenderClock* clock) {
    if (!clock || !clock->rolling || clock->samplesPerBeat <= 0.0 || lane.points.empty()) {
        plugin.paramSet(index, value);
        return;
    }
    int32_t frames = 1;
    setValue(plugin, index, dsp::AutomationPieceTime(*clock, 0).laneValue(lane, frames));
}

HostedAutomation::HostedAutomation(
    const dsp::AutomationRenderContext* context, const dsp::Device* device, const dsp::Instrument* instrument)
    : context_(context), device_(device), instrument_(instrument) {
    if (context_) {
        auto mark = [](void* active, const dsp::AutomationLane&) { *static_cast<bool*>(active) = true; };
        if (device_) context_->visit(*device_, &active_, mark);
        else if (instrument_)
            context_->visit(*instrument_, &active_, mark);
    }
}

int32_t HostedAutomation::beginPiece(
    IHostedPluginInstance& plugin, dsp::TransportInfo& transport, int32_t offset, int32_t frames) const {
    if (!active_) return frames;
    const auto& clock = context_->clock;
    const dsp::AutomationPieceTime time(clock, offset);
    struct Piece {
        IHostedPluginInstance& plugin;
        const dsp::AutomationPieceTime& time;
        int32_t frames;
    } piece{plugin, time, frames};
    auto apply = [](void* state, const dsp::AutomationLane& lane) {
        auto& piece = *static_cast<Piece*>(state);
        const float value = piece.time.laneValue(lane, piece.frames);
        setValue(piece.plugin, lane.paramIndex, value);
    };
    if (device_) context_->visit(*device_, &piece, apply);
    else if (instrument_)
        context_->visit(*instrument_, &piece, apply);
    const double rate = plugin.sampleRate();
    transport.ppqPosition = time.beat;
    transport.timeInSamples = static_cast<int64_t>(time.sample);
    if (rate > 0.0) {
        transport.timeInSeconds = time.sample / rate;
        const double beatsPerSample = clock.beatAtOffset(offset + 1) - time.beat;
        if (beatsPerSample > 0.0) transport.bpm = 60.0 * rate * beatsPerSample;
    }
    return piece.frames;
}

} // namespace nota::pluginhost::detail
