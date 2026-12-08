// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "nota/devices/racks/RackCore.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/Instrument.h"
#include "nota/dsp/MidiDevice.h"
#include "nota/dsp/MidiTypes.h"
#include "nota/dsp/rt/AutomationRender.h"

#include <algorithm>
#include <cmath>
#include <cstdint>

namespace nota::devices::rack_render {

inline void process(dsp::Device& device, float* buffer, int32_t frames, const dsp::AutomationRenderContext* automation,
    int32_t offset, int32_t keyOffset = -1) {
    if (keyOffset >= 0) device.processSlice(buffer, frames, automation, offset, keyOffset);
    else if (automation)
        device.processWithAutomation(buffer, frames, *automation, offset);
    else
        device.process(buffer, frames);
}

inline void render(dsp::Instrument& instrument, float* buffer, int32_t frames,
    const dsp::AutomationRenderContext* automation, int32_t offset, int32_t keyOffset = -1) {
    if (keyOffset >= 0) instrument.rebindSidechainSlice(keyOffset);
    if (automation) instrument.renderWithAutomation(buffer, frames, *automation, offset);
    else if (offset > 0)
        instrument.renderAt(buffer, frames, offset);
    else
        instrument.render(buffer, frames);
}

inline void processMidi(dsp::MidiDevice& device, const dsp::MidiEv* in, int nIn, dsp::MidiEv* out, int& nOut,
    int maxOut, int32_t frames, double beatStart, double spb, bool playing,
    const dsp::AutomationRenderContext* automation, int32_t offset) {
    if (automation)
        device.processWithAutomation(in, nIn, out, nOut, maxOut, frames, beatStart, spb, playing, *automation, offset);
    else
        device.process(in, nIn, out, nOut, maxOut, frames, beatStart, spb, playing);
}

template <typename Host>
inline int32_t applyRackMacros(
    Host& host, RackCore& core, const dsp::AutomationRenderContext* automation, int32_t offset, int32_t maxFrames) {
    if (!automation || maxFrames <= 0) return maxFrames;
    const dsp::AutomationPieceTime time(automation->clock, offset);
    struct Piece {
        RackCore& core;
        const dsp::AutomationPieceTime& time;
        int32_t frames;
    } piece{core, time, maxFrames};
    automation->visit(host, &piece, [](void* state, const dsp::AutomationLane& lane) {
        auto& p = *static_cast<Piece*>(state);
        const float value = p.time.laneValue(lane, p.frames);
        if (std::isfinite(value)) p.core.macroSet(lane.paramIndex, std::clamp(value, 0.0f, 1.0f));
    });
    return piece.frames;
}

inline int sliceMidiPiece(
    const dsp::MidiEv* in, int nIn, int32_t off, int32_t n, int32_t totalFrames, dsp::MidiEv* dst, int maxDst) {
    if (!in || nIn <= 0 || n <= 0) return 0;
    const bool isFirst = off == 0;
    const bool isLast = off + n >= totalFrames;
    int count = 0;
    for (int i = 0; i < nIn && count < maxDst; ++i) {
        const int32_t pos = in[i].off;
        if ((isFirst || pos >= off) && (isLast || pos < off + n)) {
            dsp::MidiEv ev = in[i];
            ev.off = std::clamp(pos - off, 0, n - 1);
            dst[count++] = ev;
        }
    }
    return count;
}

} // namespace nota::devices::rack_render
