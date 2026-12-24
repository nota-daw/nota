// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// FusionResonateBank — cent-tracked 48-mode birth/death resonator bank with whitened excitation & stereo spread.

#include "FusionMorphPath.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <complex>
#include <cstddef>
#include <cstdint>
#include <nota/math/Constants.h>

namespace nota::devices::fusion {

namespace {
constexpr float kFloor = 1e-10f;

float smoothStep(float value) noexcept {
    const float t = std::clamp(value, 0.0f, 1.0f);
    return t * t * (3.0f - 2.0f * t);
}

inline float centDistance(float f1, float f2) noexcept {
    return 1200.0f * std::abs(std::log2(std::max(f1, 20.0f) / std::max(f2, 20.0f)));
}
} // namespace

void FusionMorphPath::resetResonateBank() noexcept {
    for (size_t d = 0; d < 2; ++d) {
        for (size_t p = 0; p < kModalCount; ++p) {
            auto& v = modalBank_[d][p];
            v.freqHz = v.targetFreqHz = 110.0f + static_cast<float>(p) * 80.0f;
            v.gain = v.targetGain = 0.0f;
            // Subtle alternating stereo spread & +/- 1.5 cents detune across modes for lush stereo depth.
            const float side = (p & 1) ? 1.0f : -1.0f;
            v.panL = 1.0f + 0.14f * side;
            v.panR = 1.0f - 0.14f * side;
            v.detune = std::exp2(side * 1.5f / 1200.0f);
            v.poleL = v.poleR = {0.99f, 0.0f};
            v.drive = 0.01f;
            v.zL = v.zR = {};
            v.active = false;
        }
        modalExcHp_[d] = {0.0f, 0.0f};
    }
    modalDense_.fill(0.0f);
    modalRefEnv_.fill(0.0f);
    modalOutEnv_.fill(0.0f);
    modalGainCorr_.fill(1.0f);
    modalCtrlCounter_ = 0;
}

void FusionMorphPath::updateModalTargets(const MorphControls& ctl, bool writePreview) noexcept {
    const float binHz = static_cast<float>(sr_ / activeWin_);
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const float nyqSafe = static_cast<float>(0.44 * sr_);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float gammaExp = 0.30f + 0.85f * std::clamp(ctl.gamma, 0.0f, 1.0f);
    const bool shiftFormants = ctl.formantOn && std::abs(ctl.formantSemitones) > 1e-3f;
    const float invFormantScale = shiftFormants ? std::exp2(-ctl.formantSemitones / 12.0f) : 1.0f;
    const float guideBias = directionalWeight(m);

    // Sample pitch-preserving shifted spectral envelope weight for a mode at freqHz (leaves pole frequencies intact!).
    // Compensates both excitation magnitude and modal amp weighting so the resonant output envelope shifts cleanly.
    const float shiftBlend = shiftFormants ? smoothStep(std::abs(ctl.formantSemitones) / 3.0f) : 0.0f;
    auto formantWeight = [&](const Frame& gFrame, const Frame& cFrame, float freqHz, float baseAmp) noexcept -> float {
        if (!shiftFormants) return 1.0f;
        const float binF = std::clamp(freqHz / binHz, 1.0f, static_cast<float>(bins - 2));
        const float srcF = std::clamp(binF * invFormantScale, 1.0f, static_cast<float>(bins - 2));
        auto sampleEnv = [&](const Frame& fr, float pos) noexcept {
            const auto i0 = static_cast<size_t>(pos);
            const float t = pos - static_cast<float>(i0);
            return std::lerp(fr.envelope[i0], fr.envelope[i0 + 1], t);
        };
        const float envFl =
            std::sqrt(std::max(gFrame.energy, cFrame.energy) / static_cast<float>(bins)) * 0.005f + kFloor;
        const float curEnv = std::pow(std::max(sampleEnv(gFrame, binF), envFl), guideBias) *
                             std::pow(std::max(sampleEnv(cFrame, binF), envFl), 1.0f - guideBias);
        const float shEnv = std::pow(std::max(sampleEnv(gFrame, srcF), envFl), guideBias) *
                            std::pow(std::max(sampleEnv(cFrame, srcF), envFl), 1.0f - guideBias);
        const float ratio = std::clamp((shEnv + envFl) / (curEnv + envFl), 0.06f, 16.0f);
        // Whiten existing baseAmp * exc(f) profile smoothly as shift engages so original formant peak does not dominate.
        const float excComp =
            1.0f / std::max(0.08f, std::pow(std::max(baseAmp, 0.05f), 1.0f / std::max(0.3f, gammaExp)));
        const float fullWeight = std::clamp(std::pow(ratio, 2.2f) * std::min(excComp, 6.0f), 0.02f, 48.0f);
        return std::lerp(ratio, fullWeight, shiftBlend);
    };

    struct ModeCandidate {
        float freqHz;
        float amp;
    };
    auto extractModes = [&](const Frame& frame, std::array<ModeCandidate, kModalCount>& out) -> size_t {
        std::array<ModeCandidate, kModalCount> top{};
        size_t n = 0;
        const float maxAmp = std::sqrt(frame.energy) + kFloor;
        for (size_t i = 0; i < frame.peakCount; ++i) {
            const float f = frame.peaks[i].frequency * binHz;
            if (f < 40.0f || f > nyqSafe) continue;
            const float rawAmp = frame.mag[static_cast<size_t>(frame.peaks[i].bin)] / maxAmp;
            const float amp = std::pow(std::max(rawAmp, 1e-4f), gammaExp);
            if (n < kModalCount) {
                top[n++] = {f, amp};
            } else {
                size_t weakest = 0;
                for (size_t j = 1; j < kModalCount; ++j) {
                    if (top[j].amp < top[weakest].amp) weakest = j;
                }
                if (amp > top[weakest].amp) top[weakest] = {f, amp};
            }
        }
        std::sort(top.begin(), top.begin() + static_cast<std::ptrdiff_t>(n),
            [](const ModeCandidate& x, const ModeCandidate& y) { return x.freqHz < y.freqHz; });
        out = top;
        return n;
    };

    std::array<ModeCandidate, kModalCount> modesA{}, modesB{};
    const size_t nA = extractModes(frameA_, modesA);
    const size_t nB = extractModes(frameB_, modesB);

    auto assignBank = [&](size_t dir, const Frame& gFrame, const Frame& cFrame,
                          const std::array<ModeCandidate, kModalCount>& guide, size_t nG,
                          const std::array<ModeCandidate, kModalCount>& carrier, size_t nC) {
        auto& bank = modalBank_[dir];

        // Build target morphed mode list by log-frequency matching between guide and carrier.
        // Modal pole frequencies remain pitch-accurate; Formant shift weights modal gains from the shifted True Envelope.
        std::array<ModeCandidate, kModalCount> targets{};
        size_t nT = 0;
        if (nG > 0 && nC > 0) {
            const size_t active = std::min<size_t>(kModalCount, std::max(nG, nC));
            for (size_t i = 0; i < active; ++i) {
                const auto& g = guide[(i * nG) / active];
                size_t bestJ = 0;
                float bestDist = centDistance(g.freqHz, carrier[0].freqHz);
                for (size_t j = 1; j < nC; ++j) {
                    const float d = centDistance(g.freqHz, carrier[j].freqHz);
                    if (d < bestDist) {
                        bestDist = d;
                        bestJ = j;
                    }
                }
                const auto& c = carrier[bestJ];
                if (bestDist < 500.0f) {
                    const float fTarget =
                        std::clamp(g.freqHz * std::pow(c.freqHz / g.freqHz, 1.0f - guideBias), 35.0f, nyqSafe);
                    const float baseA = guideBias * g.amp + (1.0f - guideBias) * c.amp;
                    const float aTarget = baseA * formantWeight(gFrame, cFrame, fTarget, baseA);
                    if (nT < kModalCount) targets[nT++] = {fTarget, aTarget};
                } else {
                    if (nT < kModalCount && guideBias > 0.01f) {
                        const float fG = std::clamp(g.freqHz, 35.0f, nyqSafe);
                        targets[nT++] = {fG, g.amp * guideBias * formantWeight(gFrame, cFrame, fG, g.amp)};
                    }
                    if (nT < kModalCount && (1.0f - guideBias) > 0.01f) {
                        const float fC = std::clamp(c.freqHz, 35.0f, nyqSafe);
                        targets[nT++] = {fC, c.amp * (1.0f - guideBias) * formantWeight(gFrame, cFrame, fC, c.amp)};
                    }
                }
            }
        } else if (nG > 0) {
            for (size_t i = 0; i < nG; ++i) {
                const float fG = std::clamp(guide[i].freqHz, 35.0f, nyqSafe);
                targets[nT++] = {fG, guide[i].amp * guideBias * formantWeight(gFrame, cFrame, fG, guide[i].amp)};
            }
        } else if (nC > 0) {
            for (size_t i = 0; i < nC; ++i) {
                const float fC = std::clamp(carrier[i].freqHz, 35.0f, nyqSafe);
                targets[nT++] = {
                    fC, carrier[i].amp * (1.0f - guideBias) * formantWeight(gFrame, cFrame, fC, carrier[i].amp)};
            }
        }

        // Greedy cent-based partial tracking with birth/death (zero cross-pitch chirping!).
        constexpr float kCaptureCents = 150.0f;
        std::array<bool, kModalCount> slotMatched{};
        std::array<bool, kModalCount> targetUsed{};

        for (size_t t = 0; t < nT; ++t) {
            int32_t bestSlot = -1;
            float bestDist = kCaptureCents;
            for (size_t s = 0; s < kModalCount; ++s) {
                if (slotMatched[s] || !bank[s].active) continue;
                const float d = centDistance(bank[s].freqHz, targets[t].freqHz);
                if (d < bestDist) {
                    bestDist = d;
                    bestSlot = static_cast<int32_t>(s);
                }
            }
            if (bestSlot >= 0) {
                const auto s = static_cast<size_t>(bestSlot);
                slotMatched[s] = true;
                targetUsed[t] = true;
                bank[s].targetFreqHz = targets[t].freqHz;
                bank[s].targetGain = targets[t].amp;
            }
        }

        // Unmatched active slots decay smoothly to silence (death).
        for (size_t s = 0; s < kModalCount; ++s) {
            if (!slotMatched[s]) {
                bank[s].targetGain = 0.0f;
                if (bank[s].gain < 1e-4f && std::norm(bank[s].zL) + std::norm(bank[s].zR) < 1e-8f) {
                    bank[s].active = false;
                }
            }
        }

        // Unmatched new targets spawn (birth) in free or quietest dying slots with instant snap at zero gain!
        for (size_t t = 0; t < nT; ++t) {
            if (targetUsed[t]) continue;
            int32_t pick = -1;
            float lowestEnergy = 1e9f;
            for (size_t s = 0; s < kModalCount; ++s) {
                if (slotMatched[s]) continue;
                if (!bank[s].active) {
                    pick = static_cast<int32_t>(s);
                    break;
                }
                const float e = bank[s].gain + std::abs(bank[s].zL) + std::abs(bank[s].zR);
                if (e < lowestEnergy) {
                    lowestEnergy = e;
                    pick = static_cast<int32_t>(s);
                }
            }
            if (pick >= 0) {
                const auto s = static_cast<size_t>(pick);
                slotMatched[s] = true;
                bank[s].active = true;
                bank[s].freqHz = targets[t].freqHz;
                bank[s].targetFreqHz = targets[t].freqHz;
                bank[s].gain = 0.0f;
                bank[s].targetGain = targets[t].amp;
                bank[s].zL = bank[s].zR = {};
            }
        }

        // Normalize modal weights relative to strongest mode so each narrowband mode passes its own partial at unity.
        float maxAmp = 0.0f;
        float ampSum = 0.0f;
        float ampSqSum = 0.0f;
        for (size_t p = 0; p < kModalCount; ++p) {
            maxAmp = std::max(maxAmp, bank[p].targetGain);
            ampSum += bank[p].targetGain;
            ampSqSum += bank[p].targetGain * bank[p].targetGain;
        }
        const float effModes = ampSqSum > 1e-10f ? (ampSum * ampSum / ampSqSum) : 0.0f;
        const float dense = std::clamp((effModes - 2.0f) / 8.0f, 0.0f, 1.0f);
        modalDense_[dir] = dense;
        const float peakNorm = maxAmp > 1e-5f ? (1.0f / maxAmp) : 0.0f;
        for (size_t p = 0; p < kModalCount; ++p) bank[p].targetGain *= peakNorm;
    };

    assignBank(0, frameA_, frameB_, modesA, nA, modesB, nB);
    assignBank(1, frameB_, frameA_, modesB, nB, modesA, nA);

    if (writePreview) {
        for (size_t c = 0; c < s_->contourPreview.size(); ++c) {
            const size_t p = (c * kModalCount) / s_->contourPreview.size();
            s_->contourPreview[c].store(
                std::clamp(modalBank_[0][p].targetGain * 2.0f, 0.0f, 1.0f), std::memory_order_relaxed);
        }
    }
}

void FusionMorphPath::processResonateSample(float dAL, float dAR, float dBL, float dBR, const MorphControls& ctl,
    float& outU_L, float& outU_R, float& outV_L, float& outV_R) noexcept {
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float ring = std::clamp(ctl.ring, 0.0f, 1.0f);
    const float baseRt60 = 0.020f + 3.18f * ring * ring * ring;

    if ((modalCtrlCounter_ & 7u) == 0u) {
        const float ctrlRate = static_cast<float>(sr_ / 8.0);
        const float smoothPole = std::exp(-1.0f / (0.012f * ctrlRate));
        for (size_t d = 0; d < 2; ++d) {
            for (size_t p = 0; p < kModalCount; ++p) {
                auto& v = modalBank_[d][p];
                v.freqHz = v.targetFreqHz + smoothPole * (v.freqHz - v.targetFreqHz);
                v.gain = v.targetGain + smoothPole * (v.gain - v.targetGain);
                const float hfDamp = 1.0f + std::pow(v.freqHz / 5500.0f, 1.2f);
                const float rt60 = std::max(0.012f, baseRt60 / hfDamp);
                const float r = std::clamp(std::exp(-6.907755f / (static_cast<float>(sr_) * rt60)), 0.85f, 0.99992f);
                const float thetaL = nota::math::tau<float> * v.freqHz / static_cast<float>(sr_);
                const float detuneEff = 1.0f + (v.detune - 1.0f) * (1.0f - 0.70f * ring * ring);
                const float thetaR = std::min(nota::math::pi<float> * 0.94f, thetaL * detuneEff);
                v.poleL = {r * std::cos(thetaL), r * std::sin(thetaL)};
                v.poleR = {r * std::cos(thetaR), r * std::sin(thetaR)};
                // Physical peak-unity normalization: real-part resonant gain of 1/(1 - r) is 0.5 / (1 - r).
                // Using 2*(1 - r) bounds sustained harmonic gain to unity across all Ring extremes while keeping RT60 intact.
                v.drive = 2.0f * std::max(1.0f - r, 1e-6f) * v.gain;
            }
        }
    }
    ++modalCtrlCounter_;

    // Energy-neutral tilt pre-emphasis on excitation so upper modes ring cleanly without boosting loudness.
    const float excMix = smoothStep(m);
    const float rawUL = std::lerp(dAL, dBL, excMix);
    const float rawUR = std::lerp(dAR, dBR, excMix);
    const float rawVL = std::lerp(dBL, dAL, excMix);
    const float rawVR = std::lerp(dBR, dAR, excMix);

    auto whiten = [&](size_t d, size_t ch, float x) noexcept {
        const float y = x - 0.45f * modalExcHp_[d][ch];
        modalExcHp_[d][ch] = x;
        return 0.72f * x + 0.28f * y;
    };
    const float excUL = whiten(0, 0, rawUL);
    const float excUR = whiten(0, 1, rawUR);
    const float excVL = whiten(1, 0, rawVL);
    const float excVR = whiten(1, 1, rawVR);

    float sumUL = 0.0f, sumUR = 0.0f, sumVL = 0.0f, sumVR = 0.0f;
    for (size_t p = 0; p < kModalCount; ++p) {
        auto& uM = modalBank_[0][p];
        uM.zL = uM.zL * uM.poleL + Complex{excUL * uM.drive * uM.panL, 0.0f};
        uM.zR = uM.zR * uM.poleR + Complex{excUR * uM.drive * uM.panR, 0.0f};
        sumUL += uM.zL.real();
        sumUR += uM.zR.real();

        auto& vM = modalBank_[1][p];
        vM.zL = vM.zL * vM.poleL + Complex{excVL * vM.drive * vM.panL, 0.0f};
        vM.zR = vM.zR * vM.poleR + Complex{excVR * vM.drive * vM.panR, 0.0f};
        sumVL += vM.zL.real();
        sumVR += vM.zR.real();
    }

    // Smooth stereo-linked bounded level correction relative to excitation during active input;
    // freeze correction during silence so Ring tails decay naturally without pumping.
    const float envPole = static_cast<float>(std::exp(-1.0 / (0.035 * sr_)));
    const float corrPole = static_cast<float>(std::exp(-1.0 / (0.045 * sr_)));
    const float refSqU = 0.5f * (rawUL * rawUL + rawUR * rawUR);
    const float refSqV = 0.5f * (rawVL * rawVL + rawVR * rawVR);
    const float outSqU = 0.5f * (sumUL * sumUL + sumUR * sumUR);
    const float outSqV = 0.5f * (sumVL * sumVL + sumVR * sumVR);
    modalRefEnv_[0] = refSqU + envPole * (modalRefEnv_[0] - refSqU);
    modalRefEnv_[1] = refSqV + envPole * (modalRefEnv_[1] - refSqV);
    modalOutEnv_[0] = outSqU + envPole * (modalOutEnv_[0] - outSqU);
    modalOutEnv_[1] = outSqV + envPole * (modalOutEnv_[1] - outSqV);

    const float dirArch = std::sin(nota::math::pi<float> * std::clamp(ctl.direction, 0.0f, 1.0f));
    const float morphArch = std::sin(nota::math::pi<float> * m);
    for (size_t d = 0; d < 2; ++d) {
        const float refRms = std::sqrt(modalRefEnv_[d]);
        const float outRms = std::sqrt(modalOutEnv_[d]);
        if (refRms > 1e-4f && outRms > 1e-5f) {
            const float sparseTrim = (1.0f - modalDense_[d]) * 0.10f * morphArch;
            const float overlapTrim = 1.0f - 0.24f * dirArch * morphArch - sparseTrim;
            const float targetCorr = std::clamp((refRms / outRms) * overlapTrim, 0.25f, 12.0f);
            modalGainCorr_[d] = targetCorr + corrPole * (modalGainCorr_[d] - targetCorr);
        }
    }
    sumUL *= modalGainCorr_[0];
    sumUR *= modalGainCorr_[0];
    sumVL *= modalGainCorr_[1];
    sumVR *= modalGainCorr_[1];

    constexpr float kEdge = 0.06f;
    const float depth = smoothStep(std::min(m, 1.0f - m) / kEdge);
    const float dry = 1.0f - depth;
    const float dryUL = m < 0.5f ? dAL : dBL;
    const float dryUR = m < 0.5f ? dAR : dBR;
    const float dryVL = m < 0.5f ? dBL : dAL;
    const float dryVR = m < 0.5f ? dBR : dAR;

    auto softCap = [](float x) noexcept {
        constexpr float kKnee = 1.6f;
        const float ax = std::abs(x);
        return ax <= kKnee ? x : (x >= 0.0f ? 1.0f : -1.0f) * (kKnee + 0.6f * std::tanh((ax - kKnee) / 0.6f));
    };
    // Compensate modal/dry blend power for dense signals while keeping sparse sine edge sweeps within unity step.
    const float denseBlend = std::max(modalDense_[0], modalDense_[1]);
    const float crossCoeff = std::lerp(2.0f, 1.15f, denseBlend);
    const float edgeNorm = 1.0f / std::sqrt(std::max(0.5f, dry * dry + depth * depth + crossCoeff * dry * depth));
    outU_L = (dry * dryUL + depth * softCap(sumUL)) * edgeNorm;
    outU_R = (dry * dryUR + depth * softCap(sumUR)) * edgeNorm;
    outV_L = (dry * dryVL + depth * softCap(sumVL)) * edgeNorm;
    outV_R = (dry * dryVR + depth * softCap(sumVR)) * edgeNorm;
}

} // namespace nota::devices::fusion
