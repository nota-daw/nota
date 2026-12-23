// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// FusionEnvelopeGlide — 1D OT Envelope Glide formant warping, HPR separation, ERB loudness & transient phase reset.

#include "FusionMorphPath.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <complex>
#include <cstddef>
#include <nota/math/Constants.h>
#include <vector>

namespace nota::devices::fusion {

namespace {
constexpr float kFloor = 1e-10f;
constexpr size_t kGlideGrid = 64;

float smoothStep(float value) noexcept {
    const float t = std::clamp(value, 0.0f, 1.0f);
    return t * t * (3.0f - 2.0f * t);
}

inline float median5(float a, float b, float c, float d, float e) noexcept {
    auto swapIf = [](float& x, float& y) noexcept {
        const float lo = std::min(x, y);
        const float hi = std::max(x, y);
        x = lo;
        y = hi;
    };
    swapIf(a, b);
    swapIf(d, e);
    swapIf(a, c);
    swapIf(b, c);
    swapIf(a, d);
    swapIf(c, d);
    swapIf(b, e);
    swapIf(b, c);
    swapIf(c, d);
    return c;
}
} // namespace

void FusionMorphPath::computeHprAndFeatures(Frame& frame) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const float binHz = static_cast<float>(sr_ / activeWin_);

    // Store current magnitudes in the 5-frame circular history for horizontal median filtering.
    const size_t slot = frame.histPos;
    std::copy_n(frame.mag.begin(), bins + 1, frame.magHist[slot].begin());
    frame.histPos = (frame.histPos + 1) % kHprHistory;

    float fluxSum = 0.0f;
    float percEnergy = 0.0f;
    float hfEnergy = 0.0f;
    float lfEnergy = 0.0f;
    float centroidNum = 0.0f;
    float magSum = 0.0f;
    float logMagSum = 0.0f;
    size_t flatCount = 0;

    for (size_t k = 1; k < bins; ++k) {
        const float m = frame.mag[k];
        const float m2 = m * m;
        const float hz = static_cast<float>(k) * binHz;

        // Horizontal (time) 5-frame median -> harmonic persistence.
        const float hMed = median5(
            frame.magHist[0][k], frame.magHist[1][k], frame.magHist[2][k], frame.magHist[3][k], frame.magHist[4][k]);
        // Vertical (frequency) 5-bin median -> broadband percussive persistence.
        const size_t km2 = k > 2 ? k - 2 : 1;
        const size_t km1 = k > 1 ? k - 1 : 1;
        const size_t kp1 = std::min(k + 1, bins - 1);
        const size_t kp2 = std::min(k + 2, bins - 1);
        const float vMed = median5(frame.mag[km2], frame.mag[km1], m, frame.mag[kp1], frame.mag[kp2]);

        const float h2 = hMed * hMed;
        const float v2 = vMed * vMed;
        const float denom = h2 + v2 + kFloor;
        const float hRatio = h2 / denom;
        const float pRatio = v2 / denom;

        // Fuse phase-coherence tonality with HPR harmonic/percussive ratio.
        const float phaseTone = frame.tonality[k];
        frame.tonality[k] = std::clamp(0.65f * phaseTone + 0.35f * hRatio * (1.0f - 0.5f * pRatio), 0.0f, 1.0f);
        frame.percussive[k] = smoothStep((pRatio - 0.52f) / 0.34f);

        const float diff = m - frame.prevMag[k];
        if (diff > 0.0f) fluxSum += diff * diff;
        percEnergy += m2 * frame.percussive[k];
        if (hz > 2200.0f) hfEnergy += m2;
        else
            lfEnergy += m2;

        centroidNum += hz * m;
        magSum += m;
        if (hz > 300.0f && hz < 9000.0f) {
            logMagSum += std::log(m + 1e-6f);
            ++flatCount;
        }
    }

    const float normFlux = fluxSum / (frame.energy + 1e-6f);
    const float percShare = percEnergy / (frame.energy + 1e-6f);
    frame.transientStrength = smoothStep((normFlux * 0.85f + percShare * 0.55f - 0.42f) / 0.48f);

    const float hfRatio = hfEnergy / (hfEnergy + lfEnergy + kFloor);
    const float arithMean = magSum / static_cast<float>(std::max<size_t>(1, bins));
    const float geomMean = flatCount > 0 ? std::exp(logMagSum / static_cast<float>(flatCount)) : 0.0f;
    const float flatness = std::clamp(geomMean / (arithMean + 1e-6f), 0.0f, 1.0f);
    frame.unvoicedScore = smoothStep((hfRatio * 0.65f + flatness * 0.60f - 0.28f) / 0.38f);
    frame.centroid =
        magSum > 1e-7f ? std::clamp((centroidNum / magSum) / (0.5f * static_cast<float>(sr_)), 0.0f, 1.0f) : 0.0f;
    frame.brightness = hfRatio;
}

void FusionMorphPath::computeEnvelopeGlide(const Frame& guide, const Frame& carrier, float guideWeight,
    float glideStrength, std::vector<float>& outEnv) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& erbPos = s_->plans[planIndex_].erbPosition;
    const float guideExp = std::clamp(guideWeight, 0.0f, 1.0f);
    const float floor = std::sqrt(std::max(guide.energy, carrier.energy) / static_cast<float>(bins)) * 0.001f + kFloor;

    // Preserve full bin-resolution True Envelope without 64-grid blur at pure guide (m <= 0.5 in cross-synth) or carrier.
    if (guideExp >= 0.999f) {
        for (size_t k = 0; k <= bins; ++k) outEnv[k] = std::max(guide.gammaEnv[k], floor);
        return;
    }
    if (guideExp <= 0.001f) {
        for (size_t k = 0; k <= bins; ++k) outEnv[k] = std::max(carrier.gammaEnv[k], floor);
        return;
    }

    // Project both gamma-shaped True Envelopes onto a compact 64-point perceptual ERB grid.
    std::array<float, kGlideGrid> gGrid{}, cGrid{}, wCount{};
    for (size_t k = 1; k < bins; ++k) {
        const float pos = erbPos[k] * static_cast<float>(kGlideGrid - 1);
        const auto idx = std::min<size_t>(kGlideGrid - 1, static_cast<size_t>(pos + 0.5f));
        gGrid[idx] += guide.gammaEnv[k];
        cGrid[idx] += carrier.gammaEnv[k];
        wCount[idx] += 1.0f;
    }

    std::array<float, kGlideGrid> pG{}, pC{};
    float sumG = 0.0f;
    float sumC = 0.0f;
    for (size_t u = 0; u < kGlideGrid; ++u) {
        const float inv = wCount[u] > 0.0f ? (1.0f / wCount[u]) : 0.0f;
        gGrid[u] = std::max(gGrid[u] * inv, floor);
        cGrid[u] = std::max(cGrid[u] * inv, floor);
        // Power-weighted mass density so formant peaks transport cleanly under 1D Wasserstein OT.
        pG[u] = gGrid[u] * gGrid[u] + 1e-12f;
        pC[u] = cGrid[u] * cGrid[u] + 1e-12f;
        sumG += pG[u];
        sumC += pC[u];
    }
    const float invSumG = 1.0f / std::max(sumG, kFloor);
    const float invSumC = 1.0f / std::max(sumC, kFloor);
    for (size_t u = 0; u < kGlideGrid; ++u) {
        pG[u] *= invSumG;
        pC[u] *= invSumC;
    }

    // Exact O(64) 1D Optimal Transport McCann displacement interpolation (pushforward power density).
    // Moving mass out of stationary source formant locations eliminates static two-hump ghosting (SC-011).
    std::array<float, kGlideGrid> otMass{};
    const float warpPos = 1.0f - guideExp; // 0 at guide (m=0), 1 at carrier (m=1)
    size_t i = 0;
    size_t j = 0;
    float remG = pG[0];
    float remC = pC[0];
    while (i < kGlideGrid && j < kGlideGrid) {
        const float move = std::min(remG, remC);
        const float uDst = (1.0f - warpPos) * static_cast<float>(i) + warpPos * static_cast<float>(j);
        const auto lo = std::min<size_t>(kGlideGrid - 1, static_cast<size_t>(uDst));
        const auto hi = std::min<size_t>(kGlideGrid - 1, lo + 1);
        const float frac = uDst - static_cast<float>(lo);
        otMass[lo] += move * (1.0f - frac);
        otMass[hi] += move * frac;
        remG -= move;
        remC -= move;
        if (remG <= 1e-9f) {
            ++i;
            if (i < kGlideGrid) remG = pG[i];
        }
        if (remC <= 1e-9f) {
            ++j;
            if (j < kGlideGrid) remC = pC[j];
        }
    }

    const float targetPower = std::pow(std::max(sumG, kFloor), guideExp) * std::pow(std::max(sumC, kFloor), warpPos);
    std::array<float, kGlideGrid> glideGrid{};
    for (size_t u = 0; u < kGlideGrid; ++u) {
        glideGrid[u] = std::max(floor, std::sqrt(std::max(otMass[u] * targetPower, 0.0f)));
    }

    // Light 3-tap smoothing prevents sharp grid-cell seams while preserving formant sharpness.
    std::array<float, kGlideGrid> smoothGrid = glideGrid;
    for (size_t u = 1; u + 1 < kGlideGrid; ++u) {
        smoothGrid[u] = 0.18f * glideGrid[u - 1] + 0.64f * glideGrid[u] + 0.18f * glideGrid[u + 1];
    }

    const float mixGlide = smoothStep(std::clamp(glideStrength * 1.45f, 0.0f, 1.0f));
    for (size_t k = 1; k < bins; ++k) {
        const float pos = erbPos[k] * static_cast<float>(kGlideGrid - 1);
        const auto lo = std::min<size_t>(kGlideGrid - 1, static_cast<size_t>(pos));
        const auto hi = std::min<size_t>(kGlideGrid - 1, lo + 1);
        const float frac = pos - static_cast<float>(lo);
        const float warped = std::lerp(smoothGrid[lo], smoothGrid[hi], frac);
        const float direct = std::pow(std::max(guide.gammaEnv[k], floor), guideExp) *
                             std::pow(std::max(carrier.gammaEnv[k], floor), 1.0f - guideExp);
        outEnv[k] = std::lerp(direct, warped, mixGlide);
    }
    outEnv[0] = outEnv[1];
    outEnv[bins] = outEnv[bins - 1];
}

void FusionMorphPath::applyErbLoudnessMatch(
    size_t direction, const Frame& guide, const Frame& carrier, float m, Spectrum& target) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& pos = s_->plans[planIndex_].erbPosition;
    const float wG = directionalWeight(m);

    std::array<float, kLoudnessBands> eG{}, eC{}, eOut{};
    for (size_t k = 1; k < bins; ++k) {
        const auto b =
            std::min<size_t>(kLoudnessBands - 1, static_cast<size_t>(pos[k] * static_cast<float>(kLoudnessBands)));
        eG[b] += guide.mag[k] * guide.mag[k];
        eC[b] += carrier.mag[k] * carrier.mag[k];
        eOut[b] += std::norm(target[0][k]) + std::norm(target[1][k]);
    }

    auto& smoothG = erbSmoothGain_[direction];
    const float hopSec = static_cast<float>(activeHop_ / sr_);
    const float atkPole = std::exp(-hopSec / 0.015f);
    const float relPole = std::exp(-hopSec / 0.065f);
    const float floor = (guide.energy + carrier.energy) * 1e-6f + kFloor;

    for (size_t b = 0; b < kLoudnessBands; ++b) {
        const float targetE = std::pow(std::max(eG[b], floor), wG) * std::pow(std::max(eC[b], floor), 1.0f - wG);
        const float rawGain = std::clamp(std::sqrt((targetE + floor) / (eOut[b] + floor)), 0.35f, 2.8f);
        const float pole = rawGain < smoothG[b] ? atkPole : relPole;
        smoothG[b] = rawGain + pole * (smoothG[b] - rawGain);
    }

    for (size_t k = 1; k < bins; ++k) {
        const auto b =
            std::min<size_t>(kLoudnessBands - 1, static_cast<size_t>(pos[k] * static_cast<float>(kLoudnessBands)));
        const float g = smoothG[b];
        target[0][k] *= g;
        target[1][k] *= g;
    }
}

void FusionMorphPath::applyTransientPhaseReset(
    const Frame& guide, const Frame& carrier, float m, float strength, Spectrum& target) noexcept {
    const float gTr = guide.transientStrength;
    const float cTr = carrier.transientStrength;
    const float peakTr = std::max(gTr, cTr) * std::clamp(strength, 0.0f, 1.0f);
    if (peakTr <= 0.12f) return;

    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const bool guideWins = (gTr * (1.0f - m) >= cTr * m);
    const Frame& src = guideWins ? guide : carrier;
    const float lock = smoothStep((peakTr - 0.12f) / 0.45f) * 0.85f;

    for (size_t k = 1; k < bins; ++k) {
        const float binLock = lock * std::max(0.35f, src.percussive[k]);
        for (size_t ch = 0; ch < 2; ++ch) {
            const float outMag = std::abs(target[ch][k]);
            const float srcMag = std::abs(src.bins[ch][k]);
            if (outMag <= kFloor || srcMag <= kFloor) continue;
            const Complex aligned = (src.bins[ch][k] / srcMag) * outMag;
            target[ch][k] = target[ch][k] * (1.0f - binLock) + aligned * binLock;
        }
    }
}

} // namespace nota::devices::fusion
