// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionBraidTime — 2x-oversampled time-domain Ring/Hilbert-SSB modulator (Braid) & live concatenative Mosaic engine.

#include "FusionMorphPath.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <nota/math/Constants.h>
#include <vector>

namespace nota::devices::fusion {

namespace {
float smoothStep(float value) noexcept {
    const float t = std::clamp(value, 0.0f, 1.0f);
    return t * t * (3.0f - 2.0f * t);
}

// Olli Niemitalo 4th-order allpass Hilbert phase-difference network (90 deg +/- 0.5 deg, 20 Hz..20 kHz):
// Each 2nd-order section is H_k(z) = (a_k^2 - z^-2) / (1 - a_k^2 * z^-2), with z^-1 on branch A.
constexpr std::array<float, 4> kHilbA{
    0.6923878f * 0.6923878f,
    0.9360654322959f * 0.9360654322959f,
    0.9882295226860f * 0.9882295226860f,
    0.9987488452737f * 0.9987488452737f,
};
constexpr std::array<float, 4> kHilbB{
    0.4021921162426f * 0.4021921162426f,
    0.8561710882420f * 0.8561710882420f,
    0.9722909545651f * 0.9722909545651f,
    0.9952884791278f * 0.9952884791278f,
};
} // namespace

void FusionMorphPath::AllpassHilbert::process(float x, float& realOut, float& imagOut) noexcept {
    // Olli Niemitalo 2nd-order halfband allpass sections: H_k(z) = (c_k - z^-2) / (1 - c_k * z^-2),
    // with 1-sample relative delay (z^-1) on branch A so branch B and z^-1*A stay at 90 deg +/- 0.5 deg across 20 Hz..20 kHz.
    float a = x;
    float b = x;
    for (size_t i = 0; i < 4; ++i) {
        const float ya = kHilbA[i] * (a + ay2[i]) - ax2[i];
        ax2[i] = ax1[i];
        ax1[i] = a;
        ay2[i] = ay1[i];
        ay1[i] = ya;
        a = ya;

        const float yb = kHilbB[i] * (b + by2[i]) - bx2[i];
        bx2[i] = bx1[i];
        bx1[i] = b;
        by2[i] = by1[i];
        by1[i] = yb;
        b = yb;
    }
    realOut = b;
    imagOut = delayA;
    delayA = a;
}

void FusionMorphPath::processBraidTimeSample(
    float aL, float aR, float bL, float bR, float detail, size_t inSlot) noexcept {
    const float inputsA[2] = {aL, aR};
    const float inputsB[2] = {bL, bR};
    const float ssbMix = std::clamp(detail, 0.0f, 1.0f) * 0.65f;
    const float pole = s_->braidSplitPole;

    // Continuous 2x-oversampled time-domain band-split Ring + Hilbert SSB modulation (zero non-COLA hop buzz!).
    for (size_t ch = 0; ch < 2; ++ch) {
        auto& st = braidTime_[ch];
        const float curA = inputsA[ch];
        const float curB = inputsB[ch];
        const float subA[2] = {0.5f * (st.prevA + curA), curA};
        const float subB[2] = {0.5f * (st.prevB + curB), curB};
        st.prevA = curA;
        st.prevB = curB;

        float acc = 0.0f;
        for (int s = 0; s < 2; ++s) {
            const float xA = subA[s];
            const float xB = subB[s];
            st.splitA = xA + pole * (st.splitA - xA);
            st.splitB = xB + pole * (st.splitB - xB);
            const float loA = st.splitA;
            const float hiA = xA - loA;
            const float loB = st.splitB;
            const float hiB = xB - loB;

            // DSB ring-mod inside each band yields crisp fA +/- fB sidebands without sub-bass muddying highs.
            const float dsb = loA * loB + hiA * hiB;

            // Hilbert SSB upper-sideband (Re(A_analytic * B_analytic)) adds razor-sharp fA + fB metallic shift.
            float rA0 = 0.0f, iA0 = 0.0f, rB0 = 0.0f, iB0 = 0.0f;
            float rA1 = 0.0f, iA1 = 0.0f, rB1 = 0.0f, iB1 = 0.0f;
            st.hilbA0.process(loA, rA0, iA0);
            st.hilbB0.process(loB, rB0, iB0);
            st.hilbA1.process(hiA, rA1, iA1);
            st.hilbB1.process(hiB, rB1, iB1);
            const float ssb = (rA0 * rB0 - iA0 * iB0) + (rA1 * rB1 - iA1 * iB1);

            const float raw = dsb * (1.0f - ssbMix) + ssb * ssbMix;
            acc += std::tanh(raw * 1.4f) * (1.0f / 1.4f);
        }
        braidRing_[ch][inSlot] = 0.5f * acc;
    }
}

void FusionMorphPath::resetMosaic(uint64_t currentSample) noexcept {
    ++mosaicGeneration_;
    if (mosaicGeneration_ == 0u) ++mosaicGeneration_;
    mosaicValidFrom_ = currentSample;
    for (auto& st : mosaicState_) {
        st.grains = {};
        st.writeGrain = 0;
        st.currentGrain = -1;
        st.currentRecordSample = 0;
        st.sampleAccum = 0;
        st.peakFluxAccum = 0.0f;
        st.hasAnyGrain = false;
        st.heads = {};
        st.activeHead = 0;
        st.fadeSamples = static_cast<size_t>(std::max(64.0, sr_ * 0.008));
        st.fadeRemaining = 0;
        st.sinceTrigger = 0;
        st.prevFluxRms = 0.0f;
    }
}

void FusionMorphPath::recordMosaicHop(const Frame& frameA, const Frame& frameB, bool writePreview) noexcept {
    const size_t mosaicCap = s_->mosaicCap;
    const uint64_t mosaicWindow = static_cast<uint64_t>(s_->mosaicWindow);
    const uint64_t nowSample = s_->mosaicWriteSample;
    const uint64_t slotSpacing = std::max<uint64_t>(static_cast<uint64_t>(activeHop_), mosaicWindow / kMosaicGrains);

    // Distribute 48 time-spaced descriptors per direction across the full 2.5 s rolling window.
    auto pushGrain = [&](size_t dir, const Frame& sourceFrame) {
        auto& st = mosaicState_[dir];
        st.sampleAccum += static_cast<uint64_t>(activeHop_);
        st.peakFluxAccum = std::max(st.peakFluxAccum, sourceFrame.transientStrength);

        const float rms = std::sqrt(sourceFrame.energy / static_cast<float>(std::max(1, activeWin_ / 2)));
        const bool coldFirst = !st.hasAnyGrain && rms > 1e-5f;
        if (st.sampleAccum < slotSpacing && !coldFirst) return;
        if (st.sampleAccum >= slotSpacing) st.sampleAccum -= slotSpacing;
        else
            st.sampleAccum = 0;

        const uint64_t winU = static_cast<uint64_t>(activeWin_);
        if (nowSample < mosaicValidFrom_ + winU) return;
        const uint64_t recSample = nowSample - winU;

        const float logRms = std::clamp((std::log(rms + 1e-5f) + 11.5f) / 11.5f, 0.0f, 1.0f);
        auto& g = st.grains[static_cast<size_t>(st.writeGrain)];
        g.recordSample = recSample;
        g.generation = mosaicGeneration_;
        g.startPos = static_cast<size_t>(recSample % static_cast<uint64_t>(mosaicCap));
        g.rms = logRms;
        g.centroid = sourceFrame.centroid;
        g.brightness = sourceFrame.brightness;
        g.flux = std::max(sourceFrame.transientStrength, st.peakFluxAccum);
        g.valid = rms > 1e-5f;
        if (g.valid) st.hasAnyGrain = true;
        st.peakFluxAccum = 0.0f;
        st.writeGrain = (st.writeGrain + 1) % kMosaicGrains;
    };

    pushGrain(0, frameB);
    pushGrain(1, frameA);

    if (writePreview) {
        for (size_t c = 0; c < s_->contourPreview.size(); ++c) {
            const size_t gIdx = (c * kMosaicGrains) / s_->contourPreview.size();
            s_->contourPreview[c].store(mosaicState_[0].grains[gIdx].rms, std::memory_order_relaxed);
        }
    }
}

void FusionMorphPath::processMosaicSample(
    const MorphControls& ctl, float& outU_L, float& outU_R, float& outV_L, float& outV_R) noexcept {
    const size_t mosaicCap = s_->mosaicCap;
    const uint64_t mosaicWindow = static_cast<uint64_t>(s_->mosaicWindow);
    const uint64_t nowSample = s_->mosaicWriteSample;
    const auto& mosaicRingA = s_->mosaicRingA;
    const auto& mosaicRingB = s_->mosaicRingB;

    const uint64_t delayOff = static_cast<uint64_t>(std::max(1, activeWin_));
    const bool hasDelayed = nowSample >= mosaicValidFrom_ + delayOff;
    const size_t delPos =
        hasDelayed ? static_cast<size_t>((nowSample - delayOff) % static_cast<uint64_t>(mosaicCap)) : 0u;
    const float dAL = hasDelayed ? mosaicRingA[0][delPos] : 0.0f;
    const float dAR = hasDelayed ? mosaicRingA[1][delPos] : 0.0f;
    const float dBL = hasDelayed ? mosaicRingB[0][delPos] : 0.0f;
    const float dBR = hasDelayed ? mosaicRingB[1][delPos] : 0.0f;

    const float grainSec = 0.020f + 0.160f * std::clamp(ctl.detail, 0.0f, 1.0f);
    const auto grainLen = std::clamp<size_t>(
        static_cast<size_t>(std::llround(grainSec * sr_)), 256, static_cast<size_t>(mosaicWindow) / 4);
    const float inertia = std::clamp(ctl.gamma, 0.0f, 1.0f);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);

    auto renderDir = [&](size_t dir, const Frame& queryFrame, const std::array<std::vector<float>, 2>& ring,
                         float& outL, float& outR) {
        auto& st = mosaicState_[dir];
        ++st.sinceTrigger;
        const bool onsetRetrig = (queryFrame.transientStrength > 0.65f && st.sinceTrigger >= grainLen / 2);
        const bool needGrain =
            !st.heads[static_cast<size_t>(st.activeHead)].active || st.sinceTrigger >= grainLen || onsetRetrig;

        if (needGrain) {
            st.sinceTrigger = 0;
            const float qRms = std::sqrt(queryFrame.energy / static_cast<float>(std::max(1, activeWin_ / 2)));
            const float qLogRms = std::clamp((std::log(qRms + 1e-5f) + 11.5f) / 11.5f, 0.0f, 1.0f);
            const size_t nextFade = std::min<size_t>(grainLen / 4, static_cast<size_t>(sr_ * 0.014));

            int32_t bestIdx = -1;
            float bestCost = 1e9f;
            for (int32_t i = 0; i < kMosaicGrains; ++i) {
                const auto& g = st.grains[static_cast<size_t>(i)];
                if (!g.valid || g.generation != mosaicGeneration_) continue;
                if (g.recordSample < mosaicValidFrom_) continue;
                // Require complete recorded grain (never future) and strict <= 2.5 s age + overwrite safety.
                if (g.recordSample + static_cast<uint64_t>(grainLen) > nowSample) continue;
                const uint64_t ageSamples = nowSample - g.recordSample;
                if (ageSamples > mosaicWindow) continue;
                if (ageSamples + static_cast<uint64_t>(grainLen + nextFade + 64u) >= static_cast<uint64_t>(mosaicCap)) {
                    continue;
                }

                const float dRms = g.rms - qLogRms;
                const float dCent = g.centroid - queryFrame.centroid;
                const float dBr = g.brightness - queryFrame.brightness;
                const float dFl = g.flux - queryFrame.transientStrength;
                float cost = 1.4f * dRms * dRms + 2.2f * dCent * dCent + 1.1f * dBr * dBr + 0.8f * dFl * dFl;
                // Inertia tracks absolute recording identity across ring wrap.
                if (g.recordSample != st.currentRecordSample) cost += inertia * 0.35f;
                if (cost < bestCost) {
                    bestCost = cost;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0) {
                const auto& picked = st.grains[static_cast<size_t>(bestIdx)];
                st.currentGrain = bestIdx;
                st.currentRecordSample = picked.recordSample;
                const int32_t nextHead = 1 - st.activeHead;
                auto& h = st.heads[static_cast<size_t>(nextHead)];
                h.recordSample = picked.recordSample;
                h.generation = picked.generation;
                h.startPos = picked.startPos;
                h.age = 0;
                h.length = grainLen;
                h.grainIndex = bestIdx;
                h.active = true;
                st.activeHead = nextHead;
                st.fadeSamples = nextFade;
                st.fadeRemaining = nextFade;
            }
        }

        auto readHead = [&](MosaicHead& h, float& sL, float& sR) {
            if (!h.active || h.generation != mosaicGeneration_) {
                h.active = false;
                sL = sR = 0.0f;
                return;
            }
            const uint64_t absRead = h.recordSample + static_cast<uint64_t>(h.age);
            if (absRead < mosaicValidFrom_ || absRead > nowSample ||
                nowSample - absRead >= static_cast<uint64_t>(mosaicCap)) {
                h.active = false;
                sL = sR = 0.0f;
                return;
            }
            const size_t pos = static_cast<size_t>(absRead % static_cast<uint64_t>(mosaicCap));
            sL = ring[0][pos];
            sR = ring[1][pos];
            ++h.age;
            if (h.age >= h.length * 2) h.active = false;
        };

        float curL = 0.0f, curR = 0.0f, oldL = 0.0f, oldR = 0.0f;
        readHead(st.heads[static_cast<size_t>(st.activeHead)], curL, curR);
        readHead(st.heads[static_cast<size_t>(1 - st.activeHead)], oldL, oldR);

        if (st.fadeRemaining > 0 && st.fadeSamples > 0) {
            const float t = 1.0f - static_cast<float>(st.fadeRemaining) / static_cast<float>(st.fadeSamples);
            --st.fadeRemaining;
            // Raised-cosine Hann crossfade sums strictly to 1.0 (zero +3 dB coherent overshoot on tonal sweeps).
            const float cIn = 0.5f - 0.5f * std::cos(nota::math::pi<float> * t);
            const float cOut = 1.0f - cIn;
            outL = curL * cIn + oldL * cOut;
            outR = curR * cIn + oldR * cOut;
        } else {
            outL = curL;
            outR = curR;
        }
    };

    float mosUL = 0.0f, mosUR = 0.0f, mosVL = 0.0f, mosVR = 0.0f;
    renderDir(0, frameA_, mosaicRingB, mosUL, mosUR);
    renderDir(1, frameB_, mosaicRingA, mosVL, mosVR);

    // Continuous blend: delayed guide at m=0 -> matched Mosaic grain stream at m=0.5 -> delayed carrier at m=1.
    // Interior headroom (0.70) keeps equal-power U + V coherent addition within sweep slew bounds (SC-003).
    const float arch = std::sin(nota::math::pi<float> * m);
    const float wet = smoothStep(arch);
    const float wetGain = wet * (1.0f - 0.30f * arch);
    const float dryMix = 1.0f - wet;
    const float dryUL = m < 0.5f ? dAL : dBL;
    const float dryUR = m < 0.5f ? dAR : dBR;
    const float dryVL = m < 0.5f ? dBL : dAL;
    const float dryVR = m < 0.5f ? dBR : dAR;

    // Fallback smoothly to delayed carrier if rolling buffer has not collected any audible grains yet.
    const bool hasU = mosaicState_[0].heads[static_cast<size_t>(mosaicState_[0].activeHead)].active;
    const bool hasV = mosaicState_[1].heads[static_cast<size_t>(mosaicState_[1].activeHead)].active;
    outU_L = dryUL * dryMix + (hasU ? mosUL : dBL) * wetGain;
    outU_R = dryUR * dryMix + (hasU ? mosUR : dBR) * wetGain;
    outV_L = dryVL * dryMix + (hasV ? mosVL : dAL) * wetGain;
    outV_R = dryVR * dryMix + (hasV ? mosVR : dAR) * wetGain;

    // Pitch-preserving causal 32-band Gammatone envelope shift for Mosaic (SC-019).
    // Keep the filter bank continuously warm and fade its contribution smoothly around
    // bypass and zero shift so toggling Formant or crossing 0 st cannot click.
    {
        const float targetFormantMix =
            ctl.formantOn ? std::clamp(std::abs(ctl.formantSemitones) / 0.5f, 0.0f, 1.0f) : 0.0f;
        const float mixPole = static_cast<float>(std::exp(-1.0 / (0.012 * sr_)));
        mosaicFormantMix_ = targetFormantMix + mixPole * (mosaicFormantMix_ - targetFormantMix);
        if (targetFormantMix == 0.0f && mosaicFormantMix_ <= 1e-6f) mosaicFormantMix_ = 0.0f;

        const float effectiveSemitones = ctl.formantOn ? ctl.formantSemitones : 0.0f;
        const auto count = static_cast<size_t>(shapeBandCount_);
        const float envPole = static_cast<float>(std::exp(-1.0 / (0.015 * sr_)));
        const float bandShift = -effectiveSemitones / std::max(0.5f, shapeSemitonesPerBand_);
        constexpr uint32_t kCtrlStep = 8u;
        constexpr float kInvStep = 1.0f / static_cast<float>(kCtrlStep);
        constexpr float kFl = 0.00015f;

        auto shapeChannel = [&](size_t ci, float inU, float inV, float& shapedU, float& shapedV) {
            auto& bands = shapeBands_[ci];
            std::array<float, kMaxShapeBands> reU{}, reV{};
            for (size_t bi = 0; bi < count; ++bi) {
                auto& st = bands[bi];
                const float d = st.drive;
                st.zA1 = st.zA1 * st.pole + Complex{d * inU, 0.0f};
                st.zA2 = st.zA2 * st.pole + st.zA1 * d;
                st.zB1 = st.zB1 * st.pole + Complex{d * inV, 0.0f};
                st.zB2 = st.zB2 * st.pole + st.zB1 * d;

                reU[bi] = (st.zA2 * shapePhaseCal_[bi]).real();
                reV[bi] = (st.zB2 * shapePhaseCal_[bi]).real();

                const float mU = std::sqrt(std::norm(st.zA2));
                const float mV = std::sqrt(std::norm(st.zB2));
                st.fastA = mU + envPole * (st.fastA - mU);
                st.fastB = mV + envPole * (st.fastB - mV);
            }

            if ((shapeCtrlCounter_[ci] & (kCtrlStep - 1u)) == 0u) {
                auto sampleBand = [&](bool isU, size_t idx) noexcept -> float {
                    const float pos =
                        std::clamp(static_cast<float>(idx) + bandShift, 0.0f, static_cast<float>(count - 1));
                    const auto i0 = static_cast<size_t>(pos);
                    const size_t i1 = std::min(count - 1, i0 + 1);
                    const float v0 = isU ? bands[i0].fastA : bands[i0].fastB;
                    const float v1 = isU ? bands[i1].fastA : bands[i1].fastB;
                    return std::lerp(v0, v1, pos - static_cast<float>(i0));
                };
                float preU = 0.0f, postU = 0.0f, preV = 0.0f, postV = 0.0f;
                std::array<float, kMaxShapeBands> gU{}, gV{};
                for (size_t bi = 0; bi < count; ++bi) {
                    const float eU = bands[bi].fastA;
                    const float eV = bands[bi].fastB;
                    const float tU = sampleBand(true, bi);
                    const float tV = sampleBand(false, bi);
                    const float rU = std::clamp((tU + kFl) / (eU + kFl), 0.06f, 16.0f);
                    const float rV = std::clamp((tV + kFl) / (eV + kFl), 0.06f, 16.0f);
                    gU[bi] = std::clamp(std::pow(rU, 1.45f), 0.04f, 18.0f);
                    gV[bi] = std::clamp(std::pow(rV, 1.45f), 0.04f, 18.0f);
                    preU += eU * eU;
                    postU += (eU * gU[bi]) * (eU * gU[bi]);
                    preV += eV * eV;
                    postV += (eV * gV[bi]) * (eV * gV[bi]);
                }
                const float normU = postU > 1e-10f ? std::clamp(std::sqrt(preU / postU), 0.45f, 2.2f) : 1.0f;
                const float normV = postV > 1e-10f ? std::clamp(std::sqrt(preV / postV), 0.45f, 2.2f) : 1.0f;
                for (size_t bi = 0; bi < count; ++bi) {
                    bands[bi].stepGainU = (gU[bi] * normU - bands[bi].curGainU) * kInvStep;
                    bands[bi].stepGainV = (gV[bi] * normV - bands[bi].curGainV) * kInvStep;
                }
            }
            ++shapeCtrlCounter_[ci];

            float sumU = 0.0f, sumV = 0.0f;
            for (size_t bi = 0; bi < count; ++bi) {
                auto& st = bands[bi];
                st.curGainU += st.stepGainU;
                st.curGainV += st.stepGainV;
                const float w = shapeBandGain_[bi];
                sumU += w * reU[bi] * st.curGainU;
                sumV += w * reV[bi] * st.curGainV;
            }
            shapedU = sumU;
            shapedV = sumV;
        };

        float shapedUL = 0.0f, shapedVL = 0.0f, shapedUR = 0.0f, shapedVR = 0.0f;
        shapeChannel(0, outU_L, outV_L, shapedUL, shapedVL);
        shapeChannel(1, outU_R, outV_R, shapedUR, shapedVR);
        if (mosaicFormantMix_ > 0.0f) {
            outU_L = std::lerp(outU_L, shapedUL, mosaicFormantMix_);
            outV_L = std::lerp(outV_L, shapedVL, mosaicFormantMix_);
            outU_R = std::lerp(outU_R, shapedUR, mosaicFormantMix_);
            outV_R = std::lerp(outV_R, shapedVR, mosaicFormantMix_);
        }
    }
}

} // namespace nota::devices::fusion
