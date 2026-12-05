// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "nota/dsp/MidiDevice.h"
#include "nota/dsp/rt/AutomationRender.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::dsp {
namespace {

std::atomic<uint64_t> gNextMidiDeviceLineage{0};

} // namespace

uint64_t nextMidiDeviceLineage() noexcept {
    return gNextMidiDeviceLineage.fetch_add(1u, std::memory_order_relaxed) + 1u;
}

MidiDevice::~MidiDevice() = default;

void MidiDevice::processWithAutomation(const MidiEv* in, int nIn, MidiEv* out, int& nOut, int maxOut, int32_t frames,
    double beatStart, double spb, bool playing, const AutomationRenderContext& automation, int32_t offset) {
    bool active = false;
    automation.visit(*this, &active, [](void* flag, const AutomationLane&) { *static_cast<bool*>(flag) = true; });
    if (!active || frames <= 0) {
        process(in, nIn, out, nOut, maxOut, frames, beatStart, spb, playing);
        return;
    }
    nOut = 0;
    std::array<MidiEv, 1024> sliceIn{};
    std::array<MidiEv, 1024> sliceOut{};
    for (int32_t off = 0; off < frames;) {
        const AutomationPieceTime time(automation.clock, offset + off);
        struct Piece {
            MidiDevice& device;
            const AutomationPieceTime& time;
            int32_t frames;
        } piece{*this, time, frames - off};
        automation.visit(*this, &piece, [](void* state, const AutomationLane& lane) {
            auto& p = *static_cast<Piece*>(state);
            const float value = p.time.laneValue(lane, p.frames);
            if (std::isfinite(value)) p.device.setParam(lane.paramIndex, value);
        });
        const int32_t n = piece.frames;
        const bool isFirst = off == 0;
        const bool isLast = off + n >= frames;
        int sliceNIn = 0;
        if (in != nullptr && nIn > 0) {
            for (int i = 0; i < nIn && sliceNIn < static_cast<int>(sliceIn.size()); ++i) {
                const int32_t pos = in[i].off;
                if ((isFirst || pos >= off) && (isLast || pos < off + n)) {
                    MidiEv ev = in[i];
                    ev.off = std::clamp(pos - off, 0, n - 1);
                    sliceIn[static_cast<std::size_t>(sliceNIn++)] = ev;
                }
            }
        }
        int sliceNOut = 0;
        const int remOut = std::max(0, maxOut - nOut);
        const int pieceMaxOut = std::min(remOut, static_cast<int>(sliceOut.size()));
        const double pieceSpb = automation.clock.pieceSamplesPerBeat(offset + off, n);
        process(sliceIn.data(), sliceNIn, sliceOut.data(), sliceNOut, pieceMaxOut, n, time.beat, pieceSpb, playing);
        for (int i = 0; i < sliceNOut && nOut < maxOut; ++i) {
            MidiEv ev = sliceOut[static_cast<std::size_t>(i)];
            ev.off = std::clamp(ev.off + off, 0, frames - 1);
            out[nOut++] = ev;
        }
        off += n;
    }
}

} // namespace nota::dsp
