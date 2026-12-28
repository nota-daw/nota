// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/dsp/Device.h"
#include "nota/dsp/rt/AutomationRender.h"
#include "nota/dsp/rt/SilenceGate.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <limits>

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
        const int32_t scanEnd =
            (totalFrames <= 0 || off + n < totalFrames) ? (off + n) : std::numeric_limits<int32_t>::max();
        int32_t k = midiCursor;
        while (k < midiBlock.count && midiBlock.events[k].off < scanEnd &&
               slicedCount < static_cast<int32_t>(slicedEvents.size())) {
            MidiEv ev = midiBlock.events[k++];
            if (off > 0 || ev.off >= 0) { ev.off = std::clamp(ev.off - off, 0, n - 1); }
            slicedEvents[static_cast<std::size_t>(slicedCount++)] = ev;
        }
    }
    return {midiBlock.sourceTrack, slicedCount > 0 ? slicedEvents.data() : nullptr, slicedCount,
        midiBlock.start ? &runningNotes : nullptr, midiBlock.endMask,
        midiBlock.wheel ? midiBlock.wheel + off : nullptr};
}

template <typename ProcessFn>
void runAutomatedDevicePieces(Device& device, const AutomationRenderContext& automation, int32_t offset, int32_t frames,
    const float* sidechainBuf, int32_t sidechainFrames, const MidiKeyBlock& midiBlock, bool hasMidiBlock,
    int32_t keySliceOrigin, ProcessFn&& runPiece) {
    MidiKeyNotes runningNotes = (hasMidiBlock && midiBlock.start) ? *midiBlock.start : MidiKeyNotes{};
    int32_t midiCursor = 0;
    std::array<MidiEv, 1024> slicedEvents;
    auto bindKeysAt = [&](int32_t sliceOff, int32_t sliceLen) {
        if (sidechainBuf != nullptr) {
            const float* slice =
                sliceOff < sidechainFrames ? sidechainBuf + static_cast<std::size_t>(sliceOff) * 2u : nullptr;
            device.setSidechain(slice, std::max<int32_t>(0, sidechainFrames - sliceOff));
        }
        if (hasMidiBlock) {
            device.setMidiKeyBlock(sliceMidiKeyBlock(
                midiBlock, sliceOff, sliceLen, sidechainFrames, runningNotes, midiCursor, slicedEvents));
            if (midiBlock.events != nullptr) {
                while (midiCursor < midiBlock.count && midiBlock.events[midiCursor].off < sliceOff + sliceLen) {
                    runningNotes.apply(midiBlock.events[midiCursor]);
                    ++midiCursor;
                }
            }
        }
    };
    const bool ran = forEachAutomationPiece(
        automation, device, offset, frames,
        [&](const AutomationLane& lane, float value) {
            if (lane.target == AutomationTarget::PluginParam)
                device.setRenderPluginParam(lane.paramIndex, std::clamp(value, 0.0f, 1.0f));
            else
                device.setLiveParam(lane.paramIndex, value);
        },
        [&](int32_t off, int32_t n, const AutomationPieceTime& time) {
            const int32_t blockOff = offset + off;
            device.setTransport(time.beat, automation.clock.pieceSamplesPerBeat(blockOff, n), automation.clock.rolling);
            if (automation.clock.hasTransportInfo())
                device.setTransportInfo(automation.clock.transportInfoAtOffset(blockOff));
            bindKeysAt(blockOff - keySliceOrigin, n);
            runPiece(off, n);
        });
    if (!ran) runPiece(0, frames);
}

struct ScopedDeviceKeySlice {
    Device& device;
    const float* origSidechainBuf;
    int32_t origSidechainFrames;
    MidiKeyBlock origMidiKeyBlock;
    bool origHasMidiKeyBlock;
    int32_t origKeySliceOrigin;
    bool active = false;

    ScopedDeviceKeySlice(Device& dev, const float* sidechainBuf, int32_t sidechainFrames,
        const MidiKeyBlock& midiKeyBlock, bool hasMidiKeyBlock, int32_t keySliceOrigin, const float*& devSidechainBuf,
        int32_t& devSidechainFrames, MidiKeyBlock& devMidiKeyBlock, int32_t& devKeySliceOrigin, int32_t keyOffset,
        int32_t frames, int32_t offset, MidiKeyNotes& runningNotes, std::array<MidiEv, 1024>& slicedEvents) noexcept
        : device(dev), origSidechainBuf(sidechainBuf), origSidechainFrames(sidechainFrames),
          origMidiKeyBlock(midiKeyBlock), origHasMidiKeyBlock(hasMidiKeyBlock), origKeySliceOrigin(keySliceOrigin) {
        if (!origSidechainBuf && !origHasMidiKeyBlock) return;
        if (keyOffset < 0 || (keyOffset == 0 && !(origSidechainFrames > 0 && frames < origSidechainFrames))) return;
        active = true;
        if (origSidechainBuf != nullptr) {
            const float* slice =
                keyOffset < origSidechainFrames ? origSidechainBuf + static_cast<std::size_t>(keyOffset) * 2u : nullptr;
            const int32_t remFrames = std::max<int32_t>(0, origSidechainFrames - keyOffset);
            devSidechainBuf = slice;
            devSidechainFrames = remFrames;
            device.setSidechain(slice, remFrames);
        } else if (origSidechainFrames > 0) {
            devSidechainFrames = std::max<int32_t>(0, origSidechainFrames - keyOffset);
        }
        if (origHasMidiKeyBlock) {
            runningNotes = origMidiKeyBlock.start ? *origMidiKeyBlock.start : MidiKeyNotes{};
            int32_t midiCursor = 0;
            const MidiKeyBlock slicedBlock = sliceMidiKeyBlock(
                origMidiKeyBlock, keyOffset, frames, origSidechainFrames, runningNotes, midiCursor, slicedEvents);
            devMidiKeyBlock = slicedBlock;
            device.setMidiKeyBlock(slicedBlock);
        }
        devKeySliceOrigin = offset;
    }

    ~ScopedDeviceKeySlice() = default;
};

} // namespace

void Device::processSlice(
    float* buf, int32_t frames, const AutomationRenderContext* automation, int32_t offset, int32_t keyOffset) {
    if (frames <= 0) return;
    if (!sidechainBuf_ && !hasMidiKeyBlock_) {
        if (automation != nullptr) processWithAutomation(buf, frames, *automation, offset);
        else
            process(buf, frames);
        return;
    }
    MidiKeyNotes runningNotes{};
    std::array<MidiEv, 1024> slicedEvents;
    const ScopedDeviceKeySlice keyScope(*this, sidechainBuf_, sidechainFrames_, midiKeyBlock_, hasMidiKeyBlock_,
        keySliceOrigin_, sidechainBuf_, sidechainFrames_, midiKeyBlock_, keySliceOrigin_, keyOffset, frames, offset,
        runningNotes, slicedEvents);
    if (automation != nullptr) {
        processWithAutomation(buf, frames, *automation, offset);
    } else {
        process(buf, frames);
    }
    if (keyScope.active) {
        sidechainBuf_ = keyScope.origSidechainBuf;
        sidechainFrames_ = keyScope.origSidechainFrames;
        midiKeyBlock_ = keyScope.origMidiKeyBlock;
        hasMidiKeyBlock_ = keyScope.origHasMidiKeyBlock;
        keySliceOrigin_ = keyScope.origKeySliceOrigin;
    }
}

void Device::processWithAutomation(
    float* buf, int32_t frames, const AutomationRenderContext& automation, int32_t offset) {
    runAutomatedDevicePieces(*this, automation, offset, frames, sidechainBuf_, sidechainFrames_, midiKeyBlock_,
        hasMidiKeyBlock_, keySliceOrigin_,
        [&](int32_t off, int32_t n) { process(buf + static_cast<std::size_t>(off) * 2u, n); });
}

void Device::processPlanarWithAutomation(
    PlanarAudioSpan io, int32_t frames, const AutomationRenderContext& automation, int32_t offset) {
    runAutomatedDevicePieces(*this, automation, offset, frames, sidechainBuf_, sidechainFrames_, midiKeyBlock_,
        hasMidiKeyBlock_, keySliceOrigin_,
        [&](int32_t off, int32_t n) { processPlanar({io.left() + off, io.right() + off, n}, n); });
}

} // namespace nota::dsp
