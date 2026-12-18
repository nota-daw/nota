// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "FusionFileSource.h"

#include <algorithm>
#include <cmath>
#include <nota/math/Constants.h>

namespace nota::devices::fusion {

void FusionFileSource::reset() noexcept {
    curSlice_ = -1;
    curOffset_ = 0;
    nextSearchSamples_ = 0;
    prevSlice_ = -1;
    prevOffset_ = 0;
    fadePos_ = fadeLen_;
    loopCursor_ = 0;
    lastSixteenthIdx_ = -1;
    inRmsSq_ = 0.0f;
    inPeak_ = 0.0f;
    analyzer_.reset();
    brightness_ = {};
}

int32_t FusionFileSource::chooseNextSlice(
    const FileSourceControls& ctl, float featLevel, float featPeak, float featBright) noexcept {
    const auto& slices = sliceTable_->slices;
    const int32_t loIdx = std::clamp(
        static_cast<int32_t>(std::floor(std::min(ctl.minSlice, ctl.maxSlice) * static_cast<float>(numSlices_ - 1))), 0,
        numSlices_ - 1);
    const int32_t hiIdx = std::clamp(
        static_cast<int32_t>(std::ceil(std::max(ctl.minSlice, ctl.maxSlice) * static_cast<float>(numSlices_ - 1))),
        loIdx, numSlices_ - 1);

    const auto playable = [&](int32_t i) {
        return i >= loIdx && i <= hiIdx && (!ctl.skipSilence || !slices[static_cast<size_t>(i)].silent);
    };
    if (ctl.mode == ModeLoop) {
        if (loopCursor_ < loIdx || loopCursor_ > hiIdx) loopCursor_ = loIdx;
        for (int32_t i = loIdx; i <= hiIdx; ++i) {
            const int32_t picked = loopCursor_;
            loopCursor_ = loopCursor_ >= hiIdx ? loIdx : loopCursor_ + 1;
            if (playable(picked)) return picked;
        }
        return -1;
    }

    const std::array<float, 3> inFeat{{featLevel, featPeak, featBright}};
    if (ctl.mode == ModeZones) {
        const float v = inFeat[static_cast<size_t>(std::clamp(ctl.zoneInFeature, 0, 2))];
        const size_t sortFeature =
            static_cast<size_t>(ctl.zoneSortFeature == 2 ? 2 + ctl.spectralRange : ctl.zoneSortFeature);
        const auto sortedSlice = [&](int32_t rank) {
            return ctl.zoneSortFeature == 3 ? rank : sliceTable_->sorted[sortFeature][static_cast<size_t>(rank)];
        };
        // Lower-numbered zone wins on overlap (Zone 1 > Zone 2 > Zone 3)
        for (size_t z = 0; z < 3; ++z) {
            const auto& zn = ctl.zones[z];
            if (!zn.on) continue;
            if (v >= zn.inPos && v <= zn.inPos + zn.inWidth) {
                if (zn.mute) return -1;
                const float zRel = zn.inWidth > 1e-4f ? std::clamp((v - zn.inPos) / zn.inWidth, 0.0f, 1.0f) : 0.0f;
                const float sNorm = std::min(zn.sliceMin, zn.sliceMax) + zRel * std::abs(zn.sliceMax - zn.sliceMin);
                const int32_t rank = std::clamp(
                    static_cast<int32_t>(std::lround(sNorm * static_cast<float>(numSlices_ - 1))), 0, numSlices_ - 1);
                const int32_t first = static_cast<int32_t>(
                    std::floor(std::min(zn.sliceMin, zn.sliceMax) * static_cast<float>(numSlices_ - 1)));
                const int32_t last = static_cast<int32_t>(
                    std::ceil(std::max(zn.sliceMin, zn.sliceMax) * static_cast<float>(numSlices_ - 1)));
                for (int32_t delta = 0; rank - delta >= first || rank + delta <= last; ++delta) {
                    if (rank - delta >= first && playable(sortedSlice(rank - delta))) return sortedSlice(rank - delta);
                    if (rank + delta <= last && playable(sortedSlice(rank + delta))) return sortedSlice(rank + delta);
                }
                return -1;
            }
        }
        return playable(curSlice_) ? curSlice_ : -1;
    }

    const size_t inputFeature = ctl.mode == ModePeak ? 1u : (ctl.mode == ModeBrightness ? 2u : 0u);
    const size_t fileFeature = inputFeature == 2 ? static_cast<size_t>(2 + ctl.spectralRange) : inputFeature;
    const float target = inFeat[inputFeature];
    float bestCost = 1e9f;
    int32_t best = -1;
    const float inertiaWeight = ctl.inertia * 0.45f;
    for (int32_t i = loIdx; i <= hiIdx; ++i) {
        if (!playable(i)) continue;
        float cost = std::abs(slices[static_cast<size_t>(i)].feature[fileFeature] - target);
        if (curSlice_ >= 0 && i != curSlice_) {
            const float distance = static_cast<float>(std::abs(i - curSlice_)) / static_cast<float>(numSlices_);
            cost += inertiaWeight * (0.35f + 0.65f * distance);
        }
        if (cost < bestCost) {
            bestCost = cost;
            best = i;
        }
    }
    return best;
}

// Pin and validate before dereferencing a user model. A writer may have
// retired the observed slot before the pin became visible.
void FusionFileSource::beginBlock(const FileSourceControls& controls) noexcept {
    const int32_t bank = controls.bank;
    if (bank != 0) {
        pinnedSlot_.store(-1);
        activeModel_ = factoryModels_[static_cast<size_t>(std::clamp(bank - 1, 0, kFactoryCount - 1))].get();
    } else {
        const int32_t slot = publishedSlot_.load();
        pinnedSlot_.store(slot);
        activeModel_ =
            slot >= 0 && publishedSlot_.load() == slot ? userSlots_[static_cast<size_t>(slot)].get() : nullptr;
    }
    selectSliceTable(controls);
}

void FusionFileSource::selectSliceTable(const FileSourceControls& controls) noexcept {
    if (!activeModel_) {
        slicedModelId_ = 0;
        numSlices_ = 0;
        sliceTable_ = nullptr;
        return;
    }
    effectiveBpm_ = controls.typedBpm >= 40.0f ? std::round(controls.typedBpm) : activeModel_->autoBpm;
    const int32_t count = sliceCountFor(*activeModel_, controls.sliceSize, effectiveBpm_);
    if (slicedModelId_ != activeModel_->id || numSlices_ != count) {
        slicedModelId_ = activeModel_->id;
        numSlices_ = count;
        curSlice_ = -1;
        prevSlice_ = -1;
        loopCursor_ = 0;
        nextSearchSamples_ = 0;
        lastSixteenthIdx_ = -1;
    }
    sliceTable_ = &activeModel_->sliceTables[static_cast<size_t>(count)];
}

void FusionFileSource::processSample(float inAL, float inAR, const FileSourceControls& ctl, float& outL, float& outR,
    bool& hasValidAudio, int32_t& fileStatus, float& activeSliceNorm, int32_t& sliceCount, float& fileSec,
    float& effBpm) noexcept {
    outL = 0.0f;
    outR = 0.0f;
    const PreparedFileModel* model = activeModel_;
    fileStatus = ctl.bank == 0 ? userStatus_.load(std::memory_order_acquire) : (model ? 1 : 0);

    if (!model || model->frames <= 0) {
        hasValidAudio = false;
        activeSliceNorm = -1.0f;
        sliceCount = 0;
        fileSec = 0.0f;
        effBpm = 120.0f;
        return;
    }

    hasValidAudio = true;
    fileSec = static_cast<float>(static_cast<double>(model->frames) / model->sampleRate);
    effBpm = effectiveBpm_;

    // Measure Input A rolling features
    const float monoA = 0.5f * (inAL + inAR);
    const float absA = std::max(std::abs(inAL), std::abs(inAR));
    inRmsSq_ = monoA * monoA + rmsPole_ * (inRmsSq_ - monoA * monoA);
    inPeak_ = absA > inPeak_ ? absA : (absA + rmsPole_ * (inPeak_ - absA));
    if (ctl.mode == ModeBrightness || (ctl.mode == ModeZones && ctl.zoneInFeature == 2))
        analyzer_.push(monoA, brightness_);

    sliceCount = numSlices_;
    const auto& slices = sliceTable_->slices;

    bool trigger = false;
    if (ctl.sliceSize == 5 && ctl.hostPlaying) {
        const int64_t sixteenth = static_cast<int64_t>(std::floor(ctl.hostPpq * 4.0 + 1e-8));
        if (sixteenth != lastSixteenthIdx_) {
            lastSixteenthIdx_ = sixteenth;
            trigger = true;
        }
    } else if (curSlice_ < 0) {
        trigger = nextSearchSamples_ == 0;
        if (!trigger) --nextSearchSamples_;
    } else {
        trigger = curOffset_ == 0;
    }

    if (trigger) {
        const float inDb = 20.0f * std::log10(std::max(std::sqrt(inRmsSq_), 1e-6f));
        int32_t next = curSlice_;
        if (ctl.mode == ModeLoop || inDb >= ctl.triggerThreshDb) {
            const float fL = std::clamp(std::sqrt(inRmsSq_) * 2.2f, 0.0f, 1.0f);
            const float fP = std::clamp(inPeak_ * 1.4f, 0.0f, 1.0f);
            const float fB = brightness_.value(static_cast<size_t>(ctl.spectralRange));
            next = chooseNextSlice(ctl, fL, fP, fB);
        }
        prevSlice_ = curSlice_;
        prevOffset_ = curOffset_;
        curSlice_ = next;
        if (next < 0) nextSearchSamples_ = slices.front().length;
        curOffset_ = 0;
        const int32_t refLen = curSlice_ >= 0 ? slices[static_cast<size_t>(curSlice_)].length : slices.front().length;
        fadeLen_ =
            std::max<int32_t>(16, static_cast<int32_t>(static_cast<float>(refLen) * (0.02f + 0.48f * ctl.sliceFade)));
        fadePos_ = 0;
    }

    auto readSliceSample = [&](int32_t sIdx, int32_t off, float& l, float& r) {
        if (sIdx < 0 || sIdx >= numSlices_) {
            l = r = 0.0f;
            return;
        }
        const auto& sl = slices[static_cast<size_t>(sIdx)];
        const int32_t f = std::clamp(sl.start + (off % std::max<int32_t>(1, sl.length)), 0, model->frames - 1);
        l = model->stereo[static_cast<size_t>(f * 2)];
        r = model->stereo[static_cast<size_t>(f * 2 + 1)];
    };

    float curL = 0.0f, curR = 0.0f;
    readSliceSample(curSlice_, curOffset_, curL, curR);
    if (curSlice_ >= 0) curOffset_ = (curOffset_ + 1) % slices[static_cast<size_t>(curSlice_)].length;

    if (fadePos_ < fadeLen_ && prevSlice_ >= 0) {
        float prvL = 0.0f, prvR = 0.0f;
        readSliceSample(prevSlice_, prevOffset_, prvL, prvR);
        prevOffset_ = (prevOffset_ + 1) % slices[static_cast<size_t>(prevSlice_)].length;
        const float t = static_cast<float>(fadePos_) / static_cast<float>(fadeLen_);
        const float gIn = std::sin(nota::math::halfPi<float> * t);
        const float gOut = std::cos(nota::math::halfPi<float> * t);
        outL = prvL * gOut + curL * gIn;
        outR = prvR * gOut + curR * gIn;
        ++fadePos_;
    } else {
        outL = curL;
        outR = curR;
    }

    activeSliceNorm = curSlice_ >= 0 ? static_cast<float>(slices[static_cast<size_t>(curSlice_)].start) /
                                           static_cast<float>(model->frames)
                                     : -1.0f;
}

} // namespace nota::devices::fusion
