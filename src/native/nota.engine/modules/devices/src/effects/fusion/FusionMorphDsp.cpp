// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// FusionMorphDsp — two-path warm-up, delay-aligned handover, and latency settling state machine.

#include "FusionMorphDsp.h"
#include "FusionParams.h"
#include "FusionMorphPath.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <nota/math/Constants.h>

namespace nota::devices::fusion {

void FusionMorphDsp::DelayRing4::read(float delaySamples, float& uL, float& uR, float& vL, float& vR) const noexcept {
    if (writePos == 0) {
        uL = uR = vL = vR = 0.0f;
        return;
    }
    const float clamped = std::clamp(delaySamples, 0.0f, static_cast<float>(kDelayCap - 2u));
    const auto d0 = static_cast<uint64_t>(clamped);
    const float frac = clamped - static_cast<float>(d0);
    const uint64_t latest = writePos - 1u;
    const size_t s0 = static_cast<size_t>((latest + kDelayCap - (d0 % kDelayCap)) % kDelayCap) * 4u;
    if (frac <= 1e-6f) {
        uL = buf[s0];
        uR = buf[s0 + 1u];
        vL = buf[s0 + 2u];
        vR = buf[s0 + 3u];
        return;
    }
    const size_t s1 = static_cast<size_t>((latest + kDelayCap - ((d0 + 1u) % kDelayCap)) % kDelayCap) * 4u;
    uL = std::lerp(buf[s0], buf[s1], frac);
    uR = std::lerp(buf[s0 + 1u], buf[s1 + 1u], frac);
    vL = std::lerp(buf[s0 + 2u], buf[s1 + 2u], frac);
    vR = std::lerp(buf[s0 + 3u], buf[s1 + 3u], frac);
}

void FusionMorphDsp::prepare(double sr) {
    sr_ = sr > 8000.0 ? sr : 44100.0;
    fadeTotal_ = std::max<int32_t>(64, static_cast<int32_t>(std::llround(0.008 * sr_)));
    shared_.prepare(sr_);
    for (size_t i = 0; i < 2; ++i) {
        paths_[i].prepare(&shared_);
        delayRings_[i].prepare();
    }
    prepared_ = true;
    reset();
}

void FusionMorphDsp::reset() noexcept {
    sample_ = 0;
    freshInit_ = true;
    activeIdx_ = 0;
    state_ = State::Steady;
    fadeRem_ = 0;
    activeExtraDelay_ = 0.0f;
    targetOldExtra_ = 0.0f;
    destExtraDelay_ = 0.0f;
    alignLat_ = 0.0f;
    effLat_ = static_cast<float>(paths_[0].activeWin());
    destWarmRecorded_ = 0;
    hasPending_ = false;
    shared_.resetRings();
    for (size_t i = 0; i < 2; ++i) {
        paths_[i].resetAll();
        delayRings_[i].reset();
    }
}

void FusionMorphDsp::beginWarming(int32_t algo, int32_t res) noexcept {
    const int32_t destIdx = 1 - activeIdx_;
    auto& active = paths_[static_cast<size_t>(activeIdx_)];
    auto& dest = paths_[static_cast<size_t>(destIdx)];

    if (state_ == State::Warming) dest.clearActiveTail(sample_);

    // If re-aiming back to the already-active config during Warming, simply cancel warming.
    if (algo == active.activeAlgo() && res == active.activeRes()) {
        hasPending_ = false;
        state_ = activeExtraDelay_ > 1e-4f ? State::SettlingDelay : State::Steady;
        return;
    }

    dest.configureForSwitch(algo, res, sample_);
    hasPending_ = false;

    const float curEff = static_cast<float>(active.activeWin()) + activeExtraDelay_;
    const float newLat = static_cast<float>(dest.activeWin());
    alignLat_ = std::min(static_cast<float>(kMaxWindow), std::max(curEff, newLat));
    targetOldExtra_ = std::max(0.0f, alignLat_ - static_cast<float>(active.activeWin()));
    destExtraDelay_ = std::max(0.0f, alignLat_ - newLat);
    destWarmRecorded_ = 0;
    state_ = State::Warming;
}

void FusionMorphDsp::processSample(float aL, float aR, float bL, float bR, const MorphControls& ctl, float& outU_L,
    float& outU_R, float& outV_L, float& outV_R) noexcept {
    if (!prepared_) {
        outU_L = aL;
        outU_R = aR;
        outV_L = bL;
        outV_R = bR;
        return;
    }

    // Always feed shared continuous input and Mosaic rings before running either path.
    const size_t inSlot = static_cast<size_t>(sample_ % static_cast<uint64_t>(kMaxWindow));
    shared_.inRingA[0][inSlot] = aL;
    shared_.inRingA[1][inSlot] = aR;
    shared_.inRingB[0][inSlot] = bL;
    shared_.inRingB[1][inSlot] = bR;

    const size_t mosSlot = static_cast<size_t>(shared_.mosaicWriteSample % shared_.mosaicCap);
    shared_.mosaicRingA[0][mosSlot] = aL;
    shared_.mosaicRingA[1][mosSlot] = aR;
    shared_.mosaicRingB[0][mosSlot] = bL;
    shared_.mosaicRingB[1][mosSlot] = bR;

    if (freshInit_) {
        freshInit_ = false;
        activeIdx_ = 0;
        paths_[0].configureForSwitch(ctl.algo, ctl.res, sample_);
        state_ = State::Steady;
        activeExtraDelay_ = 0.0f;
        effLat_ = static_cast<float>(paths_[0].activeWin());
    } else {
        const int32_t destIdx = 1 - activeIdx_;
        const auto& curTarget = (state_ == State::Warming || state_ == State::Fading)
                                    ? paths_[static_cast<size_t>(destIdx)]
                                    : paths_[static_cast<size_t>(activeIdx_)];
        if (ctl.algo != curTarget.activeAlgo() || ctl.res != curTarget.activeRes()) {
            pendingAlgo_ = ctl.algo;
            pendingRes_ = ctl.res;
            hasPending_ = true;
        } else {
            hasPending_ = false;
        }
        if (hasPending_ && state_ != State::Fading) { beginWarming(pendingAlgo_, pendingRes_); }
    }

    const int32_t destIdx = 1 - activeIdx_;
    auto& active = paths_[static_cast<size_t>(activeIdx_)];
    MorphControls ctlActive = ctl;
    ctlActive.algo = active.activeAlgo();
    ctlActive.res = active.activeRes();

    float actUL = 0.0f, actUR = 0.0f, actVL = 0.0f, actVR = 0.0f;
    active.processSample(sample_, aL, aR, bL, bR, ctlActive, true, nullptr, actUL, actUR, actVL, actVR);
    delayRings_[static_cast<size_t>(activeIdx_)].push(actUL, actUR, actVL, actVR);

    if (state_ == State::Warming || state_ == State::Fading) {
        auto& dest = paths_[static_cast<size_t>(destIdx)];
        MorphControls ctlDest = ctl;
        ctlDest.algo = dest.activeAlgo();
        ctlDest.res = dest.activeRes();
        float dstUL = 0.0f, dstUR = 0.0f, dstVL = 0.0f, dstVR = 0.0f;
        dest.processSample(sample_, aL, aR, bL, bR, ctlDest, false, &active, dstUL, dstUR, dstVL, dstVR);
        delayRings_[static_cast<size_t>(destIdx)].push(dstUL, dstUR, dstVL, dstVR);
        if (dest.isWarm()) ++destWarmRecorded_;
    }

    switch (state_) {
    case State::Steady:
        outU_L = actUL;
        outU_R = actUR;
        outV_L = actVL;
        outV_R = actVR;
        effLat_ = static_cast<float>(active.activeWin());
        break;

    case State::Warming: {
        if (activeExtraDelay_ < targetOldExtra_) {
            activeExtraDelay_ = std::min(targetOldExtra_, activeExtraDelay_ + 0.5f);
        }
        delayRings_[static_cast<size_t>(activeIdx_)].read(activeExtraDelay_, outU_L, outU_R, outV_L, outV_R);
        effLat_ = static_cast<float>(active.activeWin()) + activeExtraDelay_;

        const auto& dest = paths_[static_cast<size_t>(destIdx)];
        const bool oldAligned = activeExtraDelay_ >= targetOldExtra_ - 1e-4f;
        const bool destBuffered = static_cast<float>(destWarmRecorded_) >= destExtraDelay_ + 64.0f;
        if (dest.isWarm() && oldAligned && destBuffered) {
            activeExtraDelay_ = targetOldExtra_;
            // Measure short-time correlation between aligned paths over the last 64..256 warm samples.
            double dot = 0.0, eOld = 0.0, eNew = 0.0;
            const auto& oldRing = delayRings_[static_cast<size_t>(activeIdx_)];
            const auto& newRing = delayRings_[static_cast<size_t>(destIdx)];
            const size_t availWarm =
                static_cast<size_t>(std::max(0.0f, static_cast<float>(destWarmRecorded_) - destExtraDelay_));
            const size_t nCorr = std::clamp<size_t>(availWarm, 1u, 256u);
            for (size_t k = 0; k < nCorr; ++k) {
                const float fk = static_cast<float>(k);
                float oUL = 0.0f, oUR = 0.0f, oVL = 0.0f, oVR = 0.0f;
                float nUL = 0.0f, nUR = 0.0f, nVL = 0.0f, nVR = 0.0f;
                oldRing.read(activeExtraDelay_ + fk, oUL, oUR, oVL, oVR);
                newRing.read(destExtraDelay_ + fk, nUL, nUR, nVL, nVR);
                dot += static_cast<double>(oUL * nUL + oUR * nUR + oVL * nVL + oVR * nVR);
                eOld += static_cast<double>(oUL * oUL + oUR * oUR + oVL * oVL + oVR * oVR);
                eNew += static_cast<double>(nUL * nUL + nUR * nUR + nVL * nVL + nVR * nVR);
            }
            fadeCorr_ = (eOld > 1e-12 && eNew > 1e-12)
                            ? static_cast<float>(std::clamp(dot / std::sqrt(eOld * eNew), -1.0, 1.0))
                            : 1.0f;
            state_ = State::Fading;
            fadeRem_ = fadeTotal_;
        }
        break;
    }

    case State::Fading: {
        float oldUL = 0.0f, oldUR = 0.0f, oldVL = 0.0f, oldVR = 0.0f;
        float newUL = 0.0f, newUR = 0.0f, newVL = 0.0f, newVR = 0.0f;
        delayRings_[static_cast<size_t>(activeIdx_)].read(activeExtraDelay_, oldUL, oldUR, oldVL, oldVR);
        delayRings_[static_cast<size_t>(destIdx)].read(destExtraDelay_, newUL, newUR, newVL, newVR);

        const float t = 1.0f - static_cast<float>(fadeRem_) / static_cast<float>(fadeTotal_);
        float wOld = 1.0f;
        float wNew = 0.0f;
        if (fadeCorr_ >= 0.0f) {
            const float s = 0.5f - 0.5f * std::cos(nota::math::pi<float> * t);
            const float o = 1.0f - s;
            const float denom = std::sqrt(std::max(1e-6f, o * o + s * s + 2.0f * fadeCorr_ * o * s));
            wOld = o / denom;
            wNew = s / denom;
        } else {
            const float steep = 1.0f + 2.5f * (-fadeCorr_);
            const float u = std::clamp((t - 0.5f) * steep + 0.5f, 0.0f, 1.0f);
            const float s = 0.5f - 0.5f * std::cos(nota::math::pi<float> * u);
            const float o = 1.0f - s;
            const float denom = std::sqrt(std::max(1e-6f, o * o + s * s));
            wOld = o / denom;
            wNew = s / denom;
        }
        outU_L = wOld * oldUL + wNew * newUL;
        outU_R = wOld * oldUR + wNew * newUR;
        outV_L = wOld * oldVL + wNew * newVL;
        outV_R = wOld * oldVR + wNew * newVR;
        effLat_ = alignLat_;

        if (--fadeRem_ <= 0) {
            active.clearActiveTail(sample_ + 1u);
            activeIdx_ = destIdx;
            activeExtraDelay_ = destExtraDelay_;
            if (activeExtraDelay_ > 1e-4f) {
                state_ = State::SettlingDelay;
            } else {
                activeExtraDelay_ = 0.0f;
                state_ = State::Steady;
            }
        }
        break;
    }

    case State::SettlingDelay:
        activeExtraDelay_ = std::max(0.0f, activeExtraDelay_ - 0.65f);
        delayRings_[static_cast<size_t>(activeIdx_)].read(activeExtraDelay_, outU_L, outU_R, outV_L, outV_R);
        effLat_ = static_cast<float>(active.activeWin()) + activeExtraDelay_;
        if (activeExtraDelay_ <= 1e-4f) {
            activeExtraDelay_ = 0.0f;
            state_ = State::Steady;
        }
        break;
    }

    ++sample_;
    ++shared_.mosaicWriteSample;
}

void FusionMorphDsp::readContour(float* dst, int32_t count) const noexcept {
    if (!dst || count <= 0) return;
    const int32_t n = std::min<int32_t>(count, 64);
    for (int32_t i = 0; i < n; ++i) {
        dst[i] = shared_.contourPreview[static_cast<size_t>(i)].load(std::memory_order_relaxed);
    }
}

} // namespace nota::devices::fusion
