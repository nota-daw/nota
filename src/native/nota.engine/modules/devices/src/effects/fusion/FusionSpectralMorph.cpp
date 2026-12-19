// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionSpectralMorph — Weave, Braid, Pulse, Harmonic, Clear & Fracture synthesis + energy/slew control & edge taper.

#include "FusionMorphDsp.h"

#include <algorithm>
#include <cmath>
#include <nota/math/Constants.h>

namespace nota::devices::fusion {

namespace {
constexpr float kFloor = 1e-10f;

float smoothStep(float value) noexcept {
    const float t = std::clamp(value, 0.0f, 1.0f);
    return t * t * (3.0f - 2.0f * t);
}

inline std::complex<float> unitPhase(std::complex<float> z) noexcept {
    const float m = std::abs(z);
    return m > kFloor ? (z / m) : std::complex<float>{1.0f, 0.0f};
}
} // namespace

void FusionMorphDsp::synthesizeWeave(
    size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = carrierLevel * 0.0007f + kFloor;
    const float binHz = static_cast<float>(sr_ / activeWin_);

    // Directional geodesic: guide's True Envelope imprints deeply onto carrier in the interior,
    // easing continuously to guide at m = 0 and carrier at m = 1.
    const float guideExp = std::clamp(
        std::pow(std::sin(nota::math::halfPi<float> * (1.0f - m)), 0.85f) * std::pow(1.0f - m + 1e-5f, 0.15f) +
            0.30f * std::sin(nota::math::pi<float> * m),
        0.0f, 1.0f);
    const float fineBlend = (1.0f - m) * 0.45f;
    const float broadGain = (guideLevel + kFloor) / (carrierLevel + kFloor);
    const float sibWeight = std::sin(nota::math::pi<float> * m);

    for (size_t k = 1; k < bins; ++k) {
        const float eG = std::max(guide.gammaEnv[k], floor);
        const float eC = std::max(carrier.gammaEnv[k], floor);
        const float targetEnv = std::pow(eG, guideExp) * std::pow(eC, 1.0f - guideExp);

        // Locally whiten fine structures, then geometrically interlace magnitudes.
        const float fineG = guide.mag[k] / (guide.envelope[k] + floor);
        const float fineC = carrier.mag[k] / (carrier.envelope[k] + floor);
        const float fineMix =
            std::pow(std::max(fineG, 0.08f), fineBlend) * std::pow(std::max(fineC, 0.08f), 1.0f - fineBlend);
        const float gain =
            std::clamp((targetEnv * fineMix) / (carrier.mag[k] + floor), 0.05f * broadGain, 10.0f * broadGain);

        // Preserve unvoiced consonants / sibilants above 2.2 kHz when guide is stochastic.
        const float hz = static_cast<float>(k) * binHz;
        const float unvoiced =
            (1.0f - guide.tonality[k]) * smoothStep((hz - 2200.0f) / 2600.0f) * (eG / (eG + eC + floor)) * sibWeight;
        const float leak = unvoiced * std::clamp(targetEnv / (guide.envelope[k] + floor), 0.0f, 3.0f);

        for (size_t ch = 0; ch < 2; ++ch) { hybrid_[ch][k] = carrier.bins[ch][k] * gain + guide.bins[ch][k] * leak; }
    }
    applyIdentityPhaseLock(carrier, direction, hybrid_);
}

void FusionMorphDsp::synthesizeBraid(const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& erbPos = plans_[planIndex_].erbPosition;
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float detail = std::clamp(ctl.detail, 0.0f, 1.0f);
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = carrierLevel * 0.0008f + kFloor;
    const float broadGain = (guideLevel + kFloor) / (carrierLevel + kFloor);

    // Log-frequency perceptual clusters (6 chunky slabs -> 64 crisp metallic comb teeth).
    const float clusters = 6.0f + 58.0f * detail;
    const float arch = std::sin(nota::math::pi<float> * m);
    const float ringDrive = (1.8f + 2.8f * detail) * arch;
    const float productScale = static_cast<float>(activeWin_) / (carrierLevel + kFloor);
    const float highPass = static_cast<float>(34.0 * activeWin_ / sr_);
    const float guideExp = std::pow(1.0f - m, 0.75f);
    const float grit = (1.0f - std::clamp(ctl.gamma, 0.0f, 1.0f)) * 0.65f * arch;

    const float peakRef = std::max(carrierLevel, guideLevel) * 0.45f;
    for (size_t k = 1; k < bins; ++k) {
        const auto cluster = static_cast<int32_t>(erbPos[k] * clusters);
        const bool evenCluster = (cluster & 1) == 0;
        const float eG = std::max(guide.gammaEnv[k], floor);
        const float eC = std::max(carrier.gammaEnv[k], floor);
        const float envTarget = std::pow(eG, guideExp) * std::pow(eC, 1.0f - guideExp);

        // Raw complex cluster interleaving: odd/even bands bias toward opposite sources with phase grit.
        const float wCarrier = evenCluster ? (0.28f + 0.72f * m) : (0.64f + 0.36f * m);
        const float wGuide = (1.0f - wCarrier) * arch;
        const float gainC = std::clamp(envTarget / (carrier.envelope[k] + floor), 0.06f * broadGain, 9.0f * broadGain);
        const float gainG = std::clamp(envTarget / (guide.envelope[k] + floor), 0.06f, 6.0f);

        // Localized 2-band cross-modulation sidebands shaped by guide's formant contour.
        const float kf = static_cast<float>(k);
        const float hp = (kf * kf) / (kf * kf + highPass * highPass);
        const float colour = std::clamp(eG / (guideLevel / std::sqrt(static_cast<float>(bins)) + floor), 0.85f, 2.2f);
        const float sideband = ringDrive * productScale * std::sqrt(colour) * hp;

        for (size_t ch = 0; ch < 2; ++ch) {
            Complex val = carrier.bins[ch][k] * (gainC * wCarrier * 0.40f) +
                          guide.bins[ch][k] * (gainG * wGuide * 0.32f) + product_[ch][k] * sideband;
            if (grit > 0.01f) {
                const float mag = std::abs(val);
                const float ref = std::max(envTarget * 1.8f, peakRef) + floor;
                const float sat = (1.0f + grit) / (1.0f + grit * mag / ref);
                val *= sat;
            }
            hybrid_[ch][k] = val;
        }
    }
}

void FusionMorphDsp::synthesizePulse(const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& pos = plans_[planIndex_].erbPosition;
    const auto last = std::min<size_t>(
        static_cast<size_t>(8 + std::lround(55.0f * std::clamp(ctl.detail, 0.0f, 1.0f))), kMaxErbBands - 1);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = carrierLevel * 0.0008f + kFloor;
    const float broadGain = (guideLevel + kFloor) / (carrierLevel + kFloor);
    const float guideExp = std::pow(1.0f - m, 0.78f);

    for (size_t k = 1; k < bins; ++k) {
        const auto band = std::min(last, static_cast<size_t>(pos[k] * static_cast<float>(last) + 0.5f));
        const float fluxG = guide.erbFlux[band];
        const float fluxC = carrier.erbFlux[band];
        const float eG = std::max(guide.gammaEnv[k], floor);
        const float eC = std::max(carrier.gammaEnv[k], floor);

        // Log-domain ERB envelope morph with transient flux sharpening.
        const float fluxBoost = 1.0f + 0.75f * std::max(fluxG, fluxC);
        const float targetEnv = std::pow(eG, guideExp) * std::pow(eC, 1.0f - guideExp) * fluxBoost;

        // Band-wise flux phase lock: sharp guide attacks route transient phase directly without smearing.
        const float attackLockG = smoothStep((fluxG - 0.30f) / 0.35f) * (1.0f - m);
        const float carGain =
            std::clamp(targetEnv / (carrier.envelope[k] + floor), 0.06f * broadGain, 9.0f * broadGain);
        const float guideGain = std::clamp(targetEnv / (guide.envelope[k] + floor), 0.05f, 6.0f);

        for (size_t ch = 0; ch < 2; ++ch) {
            hybrid_[ch][k] =
                carrier.bins[ch][k] * (carGain * (1.0f - attackLockG)) + guide.bins[ch][k] * (guideGain * attackLockG);
        }
    }
}

void FusionMorphDsp::synthesizeHarmonic(
    size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float hop = static_cast<float>(activeHop_ / sr_);
    const float release = std::exp(-hop / (0.001f * std::max(10.0f, ctl.bleedReleaseMs)));
    const float floor = std::sqrt(carrier.energy + guide.energy) * 0.0005f + kFloor;

    // Slight directional advantage makes U (A->B) and V (B->A) favour different harmonic skeletons.
    const float wG = std::clamp(1.0f - m * 0.85f, 0.05f, 0.95f);
    const float wC = 1.0f - wG;

    // Build coherent peak-lobe winner weights across detected peak basins so partials stay intact.
    std::fill_n(warpedMag_.begin(), bins, 0.5f);
    for (size_t k = 1; k < bins; ++k) {
        const float sG = wG * guide.mag[k];
        const float sC = wC * carrier.mag[k];
        const float g3 = sG * sG * sG;
        const float c3 = sC * sC * sC;
        warpedMag_[k] = g3 / (g3 + c3 + floor * floor * floor);
    }
    // Enforce atomic basin decisions around every peak of both sources.
    auto lockBasins = [&](const Frame& frame) {
        for (size_t i = 0; i < frame.peakCount; ++i) {
            const auto lo = static_cast<size_t>(frame.peaks[i].left);
            const auto hi = static_cast<size_t>(frame.peaks[i].right);
            float eG = 0.0f;
            float eC = 0.0f;
            for (size_t k = lo; k < hi; ++k) {
                eG += guide.mag[k] * guide.mag[k];
                eC += carrier.mag[k] * carrier.mag[k];
            }
            const float sG = wG * std::sqrt(eG);
            const float sC = wC * std::sqrt(eC);
            const float g3 = sG * sG * sG;
            const float c3 = sC * sC * sC;
            const float winG = g3 / (g3 + c3 + floor * floor * floor);
            for (size_t k = lo; k < hi; ++k) warpedMag_[k] = winG;
        }
    };
    lockBasins(carrier);
    lockBasins(guide);

    auto& bleed = bleedState_[direction];
    for (size_t k = 1; k < bins; ++k) {
        const float winG = warpedMag_[k];
        const float winC = 1.0f - winG;
        const float loserRatio = winG > 0.5f ? (carrier.mag[k] / (guide.mag[k] + carrier.mag[k] + floor))
                                             : (guide.mag[k] / (guide.mag[k] + carrier.mag[k] + floor));
        bleed[k] = std::max(bleed[k] * release, loserRatio);
        const float leak = ctl.bleed * bleed[k];

        const float mixG = std::min(1.0f, winG + (winG <= 0.5f ? leak : 0.0f));
        const float mixC = std::min(1.0f, winC + (winC < 0.5f ? leak : 0.0f));
        for (size_t ch = 0; ch < 2; ++ch) { hybrid_[ch][k] = guide.bins[ch][k] * mixG + carrier.bins[ch][k] * mixC; }
    }
}

void FusionMorphDsp::synthesizeClear(
    size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = std::max(carrierLevel, guideLevel) * 0.0004f + kFloor;
    const float guideExp = std::pow(1.0f - m, 0.80f);
    const float toneExp = 1.0f - m;

    for (size_t k = 1; k < bins; ++k) {
        const float eG = std::max(guide.gammaEnv[k], floor);
        const float eC = std::max(carrier.gammaEnv[k], floor);
        const float targetEnv = std::pow(eG, guideExp) * std::pow(eC, 1.0f - guideExp);

        // Full-band geometric magnitude fusion up to Nyquist, preserving tonal vs stochastic character.
        const float tone = std::max(carrier.tonality[k], guide.tonality[k]);
        const float geomMag = std::pow(std::max(guide.mag[k], floor), toneExp) *
                              std::pow(std::max(carrier.mag[k], floor), 1.0f - toneExp);
        const float fineScale = targetEnv / (std::pow(std::max(guide.envelope[k], floor), guideExp) *
                                                    std::pow(std::max(carrier.envelope[k], floor), 1.0f - guideExp) +
                                                floor);
        const float fusedMag = geomMag * std::clamp(fineScale, 0.15f, 6.0f);

        for (size_t ch = 0; ch < 2; ++ch) {
            // Tonal bins follow carrier phase (then rigid IPL below); stochastic air preserves stereo decorrelation.
            const Complex carDir = unitPhase(carrier.bins[ch][k]);
            const Complex guiDir = unitPhase(guide.bins[ch][k]);
            const float carShare = std::abs(carrier.bins[ch][k]) / (carrier.mag[k] + floor);
            const float guiShare = std::abs(guide.bins[ch][k]) / (guide.mag[k] + floor);
            const float stereoShare = std::lerp(guiShare, carShare, m);
            const Complex tonalVal = carDir * (fusedMag * stereoShare);
            const Complex stochVal =
                (carDir * std::sqrt(m) + guiDir * std::sqrt(1.0f - m)) * (targetEnv * stereoShare * 0.85f);
            hybrid_[ch][k] = tonalVal * tone + stochVal * (1.0f - tone);
        }
    }
    applyIdentityPhaseLock(carrier, direction, hybrid_);
}

void FusionMorphDsp::synthesize(
    size_t direction, Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);

    // Cross-input dynamic leveling controlled by Gamma: low Gamma equalizes mismatched input levels.
    const float gamma = ctl.algo == AlgoHarmonic ? 0.65f : std::clamp(ctl.gamma, 0.0f, 1.0f);
    const float balance = 0.45f * (1.0f - gamma);
    const float guideEq =
        guideLevel * std::clamp(std::pow((carrierLevel + kFloor) / (guideLevel + kFloor), balance), 0.18f, 5.5f);
    const float carrierEq =
        carrierLevel * std::clamp(std::pow((guideLevel + kFloor) / (carrierLevel + kFloor), balance), 0.18f, 5.5f);
    // Smooth perceptual target level across m in [0, 1] without abrupt dips.
    const float target = std::lerp(guideEq, carrierEq, smoothStep(m));

    switch (ctl.algo) {
    case AlgoSpectral: movePartials(carrier, guide, ctl); break;
    case AlgoWeave: synthesizeWeave(direction, carrier, guide, ctl); break;
    case AlgoBraid: synthesizeBraid(carrier, guide, ctl); break;
    case AlgoPulse: synthesizePulse(carrier, guide, ctl); break;
    case AlgoHarmonic: synthesizeHarmonic(direction, carrier, guide, ctl); break;
    case AlgoClear: synthesizeClear(direction, carrier, guide, ctl); break;
    case AlgoLattice: synthesizeLattice(carrier, guide, ctl); break;
    case AlgoFracture: synthesizeFracture(direction, carrier, guide, ctl); break;
    default: movePartials(carrier, guide, ctl); break;
    }

    // Measure synthesized energy and spectral slew bounds (L1 for sparse tones, L2 for broadband audio).
    const auto& weight = plans_[planIndex_].window;
    float energy = 0.0f;
    float l1Slope = 0.0f;
    float l2SlopeSq = 0.0f;
    for (size_t k = 1; k < bins; ++k) {
        const float power = std::norm(hybrid_[0][k]) + std::norm(hybrid_[1][k]);
        const float mag = std::sqrt(power);
        energy += power;
        const float w = weight[k];
        l1Slope += w * mag;
        l2SlopeSq += w * w * power;
    }
    const float level = std::sqrt(energy);
    const float l2Slope = std::sqrt(l2SlopeSq);
    const float correction = std::min(12.0f, target / (level + kFloor));

    // Sparsity-adaptive slew guard: strict L1 cap on sparse tonal sweeps (SC-003), open L2 cap on rich broadband audio.
    const float maxL1 = std::max(guide.l1Slope, carrier.l1Slope);
    const float maxL2 = std::max(guide.l2Slope, carrier.l2Slope);
    const float spread = l1Slope / (l2Slope + kFloor);
    const float sparsity = std::clamp((8.5f - spread) / 3.5f, 0.0f, 1.0f);
    const float l1Cap = 0.64f * maxL1 / (l1Slope + kFloor);
    const float l2Cap = 1.15f * maxL2 / (l2Slope + kFloor);
    const float ceiling = std::lerp(l2Cap, l1Cap, sparsity);

    // Narrow 8% edge taper guarantees 100% pure unified synthesis across 84% of the pad interior
    // while snapping smoothly to bit-exact WOLA pass-through at all 4 pad corners (FR-009).
    constexpr float kEdgeWidth = 0.08f;
    const float depth = smoothStep(std::min(m, 1.0f - m) / kEdgeWidth);
    const float wet = depth * std::min(correction, ceiling);
    const float dry = 1.0f - depth;
    const auto& edge = m < 0.5f ? guide.bins : carrier.bins;

    for (size_t ch = 0; ch < 2; ++ch) {
        hybrid_[ch][0] = edge[ch][0] * dry;
        for (size_t k = 1; k < bins; ++k) hybrid_[ch][k] = hybrid_[ch][k] * wet + edge[ch][k] * dry;
    }

    if (ctl.formantOn && std::abs(ctl.formantSemitones) > 1e-3f) warpFormants(ctl.formantSemitones);

    if (direction == 0) {
        for (size_t c = 0; c < contourPreview_.size(); ++c) {
            const size_t k = 1 + c * (bins - 2) / 63;
            const float db = 20.0f * std::log10(std::max(std::abs(hybrid_[0][k]), 1e-5f));
            contourPreview_[c].store(std::clamp((db + 80.0f) / 80.0f, 0.0f, 1.0f), std::memory_order_relaxed);
        }
    }
}

} // namespace nota::devices::fusion
