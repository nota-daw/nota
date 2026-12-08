// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "nota/dsp/Instrument.h"
#include "nota/dsp/rt/AutomationRender.h"
#include "nota/dsp/rt/ExpressionTypes.h"
#include "nota/dsp/rt/MidiControllerTypes.h"
#include "nota/dsp/rt/SilenceGate.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <limits>

namespace nota::dsp {
namespace {

std::atomic<uint64_t> gNextInstrumentUid{1};

} // namespace

uint64_t nextInstrumentUid() noexcept {
    return gNextInstrumentUid.fetch_add(1u, std::memory_order_relaxed);
}

Instrument::Instrument() {
    for (auto& v : deliveredCtl) { v.store(std::numeric_limits<float>::quiet_NaN(), std::memory_order_relaxed); }
}

Instrument::~Instrument() {
    if (countedNeverSleep_.exchange(false, std::memory_order_acq_rel)) { adjustNeverSleepDevices(-1); }
}

void Instrument::setSleepMode(PluginSleepMode mode) {
    sleepMode_.store(mode, std::memory_order_release);
    const bool never = (mode == PluginSleepMode::Never);
    const bool prev = countedNeverSleep_.exchange(never, std::memory_order_acq_rel);
    if (prev != never) adjustNeverSleepDevices(never ? 1 : -1);
    wake();
}

void Instrument::controller(int32_t ctl, float value) {
    switch (ctl) {
    case kCtlPitchWheel: noteExpression(-1, ExprBend, value); break;
    case kCtlChannelPressure: noteExpression(-1, ExprPressure, value); break;
    case 74: noteExpression(-1, ExprSlide, value); break;
    case kCtlSustain: noteExpression(-1, ExprSustain, value); break;
    default: break;
    }
}

void Instrument::rebindSidechainSlice(int32_t offset) {
    if (sidechainBuf_ == nullptr) {
        setSidechain(nullptr, 0);
        return;
    }
    const float* slice = offset < sidechainFrames_ ? sidechainBuf_ + static_cast<std::size_t>(offset) * 2u : nullptr;
    setSidechain(slice, std::max<int32_t>(0, sidechainFrames_ - offset));
}

void Instrument::renderAt(float* out, int32_t frames, int32_t offset) {
    if (offset > 0 && sidechainBuf_ != nullptr) rebindSidechainSlice(offset);
    render(out, frames);
}

void Instrument::applyAutomationAt(const AutomationRenderContext& automation, int32_t offset) {
    applyAutomationSample(automation, *this, offset, [this](const AutomationLane& lane, float value) {
        setRenderPluginParam(lane.paramIndex, std::clamp(value, 0.0f, 1.0f));
    });
}

void Instrument::renderWithAutomation(
    float* out, int32_t frames, const AutomationRenderContext& automation, int32_t offset) {
    const bool ran = forEachAutomationPiece(
        automation, *this, offset, frames,
        [this](const AutomationLane& lane, float value) {
            setRenderPluginParam(lane.paramIndex, std::clamp(value, 0.0f, 1.0f));
        },
        [&](int32_t off, int32_t n, const AutomationPieceTime&) {
            const int32_t blockOff = offset + off;
            if (automation.clock.hasTransportInfo()) setTransportInfo(automation.clock.transportInfoAtOffset(blockOff));
            if (sidechainBuf_ != nullptr) rebindSidechainSlice(blockOff);
            render(out + static_cast<std::size_t>(off) * 2u, n);
        });
    if (!ran) renderAt(out, frames, offset);
}

} // namespace nota::dsp
