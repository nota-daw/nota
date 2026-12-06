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
    if (rootSidechainBuf_ == nullptr) {
        sidechainBuf_ = nullptr;
        sidechainFrames_ = 0;
        setSidechain(nullptr, 0);
        return;
    }
    const float* slice =
        offset < rootSidechainFrames_ ? rootSidechainBuf_ + static_cast<std::size_t>(offset) * 2u : nullptr;
    const int32_t rem = std::max<int32_t>(0, rootSidechainFrames_ - offset);
    sidechainBuf_ = slice;
    sidechainFrames_ = rem;
    setSidechain(slice, rem);
}

void Instrument::applyAutomationAt(const AutomationRenderContext& automation, int32_t offset) {
    const AutomationPieceTime time(automation.clock, offset);
    struct Point {
        Instrument& instrument;
        const AutomationPieceTime& time;
    } point{*this, time};
    automation.visit(*this, &point, [](void* state, const AutomationLane& lane) {
        auto& p = *static_cast<Point*>(state);
        int32_t dummyFrames = 1;
        const float value = p.time.laneValue(lane, dummyFrames);
        if (std::isfinite(value)) p.instrument.pluginParamSet(lane.paramIndex, std::clamp(value, 0.0f, 1.0f));
    });
}

void Instrument::renderWithAutomation(
    float* out, int32_t frames, const AutomationRenderContext& automation, int32_t offset) {
    bool active = false;
    automation.visit(*this, &active, [](void* flag, const AutomationLane&) { *static_cast<bool*>(flag) = true; });
    if (!active || frames <= 0) {
        sidechainBuf_ = nullptr;
        sidechainFrames_ = 0;
        render(out, frames);
        return;
    }
    const bool usingRoot = rootSidechainBuf_ != nullptr;
    const float* sc = usingRoot ? rootSidechainBuf_ : sidechainBuf_;
    const int32_t scFrames = usingRoot ? rootSidechainFrames_ : sidechainFrames_;
    sidechainBuf_ = nullptr;
    sidechainFrames_ = 0;
    for (int32_t off = 0; off < frames;) {
        const AutomationPieceTime time(automation.clock, offset + off);
        struct Piece {
            Instrument& instrument;
            const AutomationPieceTime& time;
            int32_t frames;
        } piece{*this, time, frames - off};
        automation.visit(*this, &piece, [](void* state, const AutomationLane& lane) {
            auto& p = *static_cast<Piece*>(state);
            const float value = p.time.laneValue(lane, p.frames);
            if (std::isfinite(value)) p.instrument.pluginParamSet(lane.paramIndex, std::clamp(value, 0.0f, 1.0f));
        });
        const int32_t n = piece.frames;
        if (sc != nullptr) {
            const int32_t scOff = usingRoot ? offset + off : off;
            const float* slice = scOff < scFrames ? sc + static_cast<std::size_t>(scOff) * 2u : nullptr;
            setSidechain(slice, std::max<int32_t>(0, scFrames - scOff));
        }
        render(out + static_cast<std::size_t>(off) * 2u, n);
        off += n;
    }
}

} // namespace nota::dsp
