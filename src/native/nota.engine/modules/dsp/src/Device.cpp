// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "nota/dsp/Device.h"
#include "nota/dsp/rt/AutomationRender.h"
#include "nota/dsp/rt/SilenceGate.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstring>

namespace nota::dsp {
namespace {

std::atomic<int32_t> gHeldMidiKeyReaders{0};
std::atomic<uint64_t> gNextDeviceLineage{0};

} // namespace

HeldMidiKeyReader::HeldMidiKeyReader() noexcept {
    gHeldMidiKeyReaders.fetch_add(1, std::memory_order_relaxed);
}

HeldMidiKeyReader::HeldMidiKeyReader(const HeldMidiKeyReader&) noexcept {
    gHeldMidiKeyReaders.fetch_add(1, std::memory_order_relaxed);
}

HeldMidiKeyReader::~HeldMidiKeyReader() {
    gHeldMidiKeyReaders.fetch_sub(1, std::memory_order_relaxed);
}

bool heldMidiKeysRead() noexcept {
    return gHeldMidiKeyReaders.load(std::memory_order_relaxed) > 0;
}

uint64_t nextDeviceLineage() noexcept {
    return gNextDeviceLineage.fetch_add(1u, std::memory_order_relaxed) + 1u;
}

Device::~Device() {
    if (countedNeverSleep_.exchange(false, std::memory_order_acq_rel)) { adjustNeverSleepDevices(-1); }
}

void Device::setSleepMode(PluginSleepMode mode) {
    sleepMode_.store(mode, std::memory_order_release);
    const bool never = (mode == PluginSleepMode::Never);
    const bool prev = countedNeverSleep_.exchange(never, std::memory_order_acq_rel);
    if (prev != never) adjustNeverSleepDevices(never ? 1 : -1);
    wake();
}

uint32_t Device::paramFlags(int32_t index) const {
    if (index < 0 || index >= paramCount()) return kParamSound;
    const char* nm = paramName(index);
    if (!nm || !nm[0]) return kParamEditorView;
    if (std::strcmp(nm, "View") == 0 || std::strcmp(nm, "view") == 0) return kParamEditorView;
    return kParamSound;
}

namespace {

MidiKeyBlock sliceMidiKeyBlock(const MidiKeyBlock& midiBlock, int32_t off, int32_t n, int32_t totalFrames,
    MidiKeyNotes& runningNotes, int32_t& midiCursor, std::array<MidiEv, 1024>& slicedEvents) {
    int32_t slicedCount = 0;
    if (midiBlock.events != nullptr && midiBlock.count > 0) {
        while (midiCursor < midiBlock.count && midiBlock.events[midiCursor].off < off) {
            runningNotes.apply(midiBlock.events[midiCursor]);
            ++midiCursor;
        }
        const int32_t scanEnd = (off + n >= totalFrames) ? totalFrames : off + n;
        int32_t k = midiCursor;
        while (k < midiBlock.count && midiBlock.events[k].off < scanEnd &&
               slicedCount < static_cast<int32_t>(slicedEvents.size())) {
            MidiEv ev = midiBlock.events[k++];
            if (off > 0 || ev.off >= 0) { ev.off = std::clamp(ev.off - off, 0, n - 1); }
            slicedEvents[static_cast<std::size_t>(slicedCount++)] = ev;
        }
    }
    return {midiBlock.sourceTrack, slicedCount > 0 ? slicedEvents.data() : nullptr, slicedCount,
        midiBlock.start ? &runningNotes : nullptr, midiBlock.endMask};
}

template <typename ProcessFn>
void runAutomatedDevicePieces(Device& device, const AutomationRenderContext& automation, int32_t offset, int32_t frames,
    const float* sidechainBuf, int32_t sidechainFrames, const MidiKeyBlock& midiBlock, bool hasMidiBlock,
    ProcessFn&& runPiece) {
    MidiKeyNotes runningNotes = (hasMidiBlock && midiBlock.start) ? *midiBlock.start : MidiKeyNotes{};
    int32_t midiCursor = 0;
    std::array<MidiEv, 1024> slicedEvents{};
    for (int32_t off = 0; off < frames;) {
        const AutomationPieceTime time(automation.clock, offset + off);
        struct Piece {
            Device& device;
            const AutomationPieceTime& time;
            int32_t frames;
        } piece{device, time, frames - off};
        automation.visit(device, &piece, [](void* state, const AutomationLane& lane) {
            auto& p = *static_cast<Piece*>(state);
            const float value = p.time.laneValue(lane, p.frames);
            if (std::isfinite(value)) p.device.setLiveParam(lane.paramIndex, value);
        });
        const int32_t n = piece.frames;
        device.setTransport(time.beat, automation.clock.pieceSamplesPerBeat(offset + off, n), automation.clock.rolling);
        if (sidechainBuf != nullptr)
            device.setSidechain(
                sidechainBuf + static_cast<std::size_t>(off) * 2u, std::max<int32_t>(0, sidechainFrames - off));
        if (hasMidiBlock) {
            const MidiKeyBlock pieceBlock =
                sliceMidiKeyBlock(midiBlock, off, n, frames, runningNotes, midiCursor, slicedEvents);
            device.setMidiKeyBlock(pieceBlock);
            if (midiBlock.events != nullptr) {
                while (midiCursor < midiBlock.count && midiBlock.events[midiCursor].off < off + n) {
                    runningNotes.apply(midiBlock.events[midiCursor]);
                    ++midiCursor;
                }
            }
        }
        runPiece(off, n);
        off += n;
    }
}

} // namespace

void Device::rebindKeySlice(int32_t offset, int32_t frames) {
    if (frames <= 0) return;
    if (offset == 0 && frames >= rootSidechainFrames_) return;
    const float* slice = (rootSidechainBuf_ != nullptr && offset < rootSidechainFrames_)
                             ? rootSidechainBuf_ + static_cast<std::size_t>(offset) * 2u
                             : nullptr;
    const int32_t rem = rootSidechainBuf_ != nullptr ? std::max<int32_t>(0, rootSidechainFrames_ - offset) : 0;
    sidechainBuf_ = slice;
    sidechainFrames_ = rem;
    setSidechain(slice, rem);
    if (hasRootMidiKeyBlock_) {
        MidiKeyNotes runningNotes = rootMidiKeyBlock_.start ? *rootMidiKeyBlock_.start : MidiKeyNotes{};
        int32_t midiCursor = 0;
        std::array<MidiEv, 1024> slicedEvents{};
        const MidiKeyBlock pieceBlock = sliceMidiKeyBlock(
            rootMidiKeyBlock_, offset, frames, rootSidechainFrames_, runningNotes, midiCursor, slicedEvents);
        midiKeyBlock_ = pieceBlock;
        hasMidiKeyBlock_ = true;
        setMidiKeyBlock(pieceBlock);
    }
}

void Device::processWithAutomation(
    float* buf, int32_t frames, const AutomationRenderContext& automation, int32_t offset) {
    bool active = false;
    automation.visit(*this, &active, [](void* flag, const AutomationLane&) { *static_cast<bool*>(flag) = true; });
    if (!active || frames <= 0) {
        sidechainBuf_ = nullptr;
        sidechainFrames_ = 0;
        midiKeyBlock_ = {};
        hasMidiKeyBlock_ = false;
        process(buf, frames);
        return;
    }
    const float* sc = sidechainBuf_;
    const int32_t scFrames = sidechainFrames_;
    const MidiKeyBlock midi = midiKeyBlock_;
    const bool hasMidi = hasMidiKeyBlock_;
    sidechainBuf_ = nullptr;
    sidechainFrames_ = 0;
    midiKeyBlock_ = {};
    hasMidiKeyBlock_ = false;
    runAutomatedDevicePieces(*this, automation, offset, frames, sc, scFrames, midi, hasMidi,
        [&](int32_t off, int32_t n) { process(buf + static_cast<std::size_t>(off) * 2u, n); });
}

void Device::processPlanarWithAutomation(
    PlanarAudioSpan io, int32_t frames, const AutomationRenderContext& automation, int32_t offset) {
    bool active = false;
    automation.visit(*this, &active, [](void* flag, const AutomationLane&) { *static_cast<bool*>(flag) = true; });
    if (!active || frames <= 0) {
        sidechainBuf_ = nullptr;
        sidechainFrames_ = 0;
        midiKeyBlock_ = {};
        hasMidiKeyBlock_ = false;
        processPlanar(io, frames);
        return;
    }
    const float* sc = sidechainBuf_;
    const int32_t scFrames = sidechainFrames_;
    const MidiKeyBlock midi = midiKeyBlock_;
    const bool hasMidi = hasMidiKeyBlock_;
    sidechainBuf_ = nullptr;
    sidechainFrames_ = 0;
    midiKeyBlock_ = {};
    hasMidiKeyBlock_ = false;
    runAutomatedDevicePieces(*this, automation, offset, frames, sc, scFrames, midi, hasMidi,
        [&](int32_t off, int32_t n) { processPlanar({io.left() + off, io.right() + off, n}, n); });
}

} // namespace nota::dsp
