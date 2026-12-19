// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionPartials — peak-basin analysis, F0 lock, exact O(K) 1D Optimal Transport & Identity Phase Locking.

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
} // namespace

void FusionMorphDsp::detectPartials(Frame& frame) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& mag = frame.mag;
    const auto oldCount = frame.peakCount;
    frame.peaks.swap(frame.history);
    frame.peakCount = 0;

    const float threshold = std::max(1e-10f, std::sqrt(frame.energy) * 0.0045f);
    size_t old = 0;
    for (size_t k = 1; k < bins; ++k) {
        if (mag[k] <= threshold || mag[k] <= mag[k - 1] || mag[k] < mag[k + 1]) continue;
        const float bin = static_cast<float>(k);
        const float denom = 2.0f * mag[k] - mag[k + 1] - mag[k - 1];
        const float parabola = denom > 1e-12f ? 0.5f * (mag[k + 1] - mag[k - 1]) / denom : 0.0f;
        const float residual = frame.instFreq[k] - bin;
        const bool stable = frame.tonality[k] > 0.25f && std::abs(residual - parabola) < 0.5f;
        const float frequency = bin + (stable ? residual : parabola);

        auto& peak = frame.peaks[frame.peakCount++];
        peak = {static_cast<int32_t>(k), static_cast<int32_t>(k), static_cast<int32_t>(k + 1), frequency, 0.0f, 0.0f,
            {1.0f, 0.0f}};
        while (old + 1 < oldCount && std::abs(frame.history[old + 1].frequency - frequency) <
                                         std::abs(frame.history[old].frequency - frequency)) {
            ++old;
        }
        if (stable && old < oldCount && std::abs(frame.history[old].frequency - frequency) < 1.8f) {
            peak.rotation = frame.history[old].rotation;
            peak.shift = frame.history[old].shift;
            ++old;
        }
    }

    // Assign valley-bounded regions of influence (basins) and normalized tonal probability mass.
    float totalMass = 0.0f;
    for (size_t i = 0; i < frame.peakCount; ++i) {
        auto& p = frame.peaks[i];
        const size_t c = static_cast<size_t>(p.bin);
        size_t lo = (i == 0) ? (c > 3 ? c - 3 : 1) : static_cast<size_t>(frame.peaks[i - 1].right);
        size_t hi = (i + 1 < frame.peakCount) ? static_cast<size_t>(frame.peaks[i + 1].bin) : std::min(bins, c + 4);
        if (i + 1 < frame.peakCount) {
            size_t valley = (c + hi) / 2;
            float minMag = mag[valley];
            for (size_t k = c + 1; k < hi; ++k) {
                if (mag[k] < minMag) {
                    minMag = mag[k];
                    valley = k;
                }
            }
            hi = std::min(bins, valley + 1);
        }
        lo = std::clamp<size_t>(lo, 1, c);
        hi = std::clamp<size_t>(hi, c + 1, bins);
        p.left = static_cast<int32_t>(lo);
        p.right = static_cast<int32_t>(hi);

        float mass = 0.0f;
        for (size_t k = lo; k < hi; ++k) mass += mag[k] * mag[k] * (0.25f + 0.75f * frame.tonality[k]);
        p.mass = mass;
        totalMass += mass;
    }
    if (totalMass > kFloor) {
        const float invMass = 1.0f / totalMass;
        for (size_t i = 0; i < frame.peakCount; ++i) frame.peaks[i].mass *= invMass;
    }

    frame.fundamental = estimateFundamental(frame);
}

float FusionMorphDsp::estimateFundamental(const Frame& frame) const noexcept {
    const float binHz = static_cast<float>(sr_ / activeWin_);
    size_t count = 0;
    float strongest = 0.0f;
    float anchor = 0.0f;
    float total = 0.0f;
    while (count < frame.peakCount && frame.peaks[count].frequency * binHz < 4800.0f) {
        const auto& peak = frame.peaks[count++];
        const float amplitude = frame.mag[static_cast<size_t>(peak.bin)];
        total += amplitude * amplitude;
        if (amplitude > strongest) {
            strongest = amplitude;
            anchor = peak.frequency;
        }
    }
    if (total < frame.energy * 0.22f || strongest == 0.0f) return 0.0f;
    float best = 0.0f;
    float bestScore = 0.72f * total;
    for (int32_t divisor = 1; divisor <= 8; ++divisor) {
        const float pitch = anchor / static_cast<float>(divisor);
        if (pitch < 2.4f || pitch * binHz < 60.0f) break;
        if (pitch * binHz > 1200.0f) continue;
        float score = 0.0f;
        float weightedPitch = 0.0f;
        for (size_t i = 0; i < count; ++i) {
            const auto& peak = frame.peaks[i];
            const float order = std::round(peak.frequency / pitch);
            if (order < 1.0f || order > 32.0f) continue;
            const float error = (peak.frequency - order * pitch) / (0.32f + 0.008f * peak.frequency);
            const float mag = frame.mag[static_cast<size_t>(peak.bin)];
            const float weight = mag * mag / (1.0f + error * error);
            score += weight;
            weightedPitch += weight * peak.frequency / order;
        }
        if (score > bestScore) {
            best = weightedPitch / score;
            bestScore = score * 1.04f;
        }
    }
    return best;
}

void FusionMorphDsp::movePartials(Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    for (auto& channel : hybrid_) std::fill_n(channel.begin(), bins, Complex{});

    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = carrierLevel * 0.0008f + kFloor;
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float detail = std::clamp(ctl.detail, 0.0f, 1.0f);
    const float motion = std::min(1.0f, detail * 2.0f) * (1.0f - m);

    // Envelope geodesic biased toward guide in the interior so U (A->B) and V (B->A) stay strongly distinct,
    // collapsing cleanly to broadband AM when Detail == 0 (US3-7).
    const float guideExp = std::pow(1.0f - m, 0.72f);
    const float broadGain = std::pow(std::max(guideLevel, kFloor), guideExp) *
                            std::pow(std::max(carrierLevel, kFloor), 1.0f - guideExp) / (carrierLevel + kFloor);

    // At Detail == 0: pure broadband amplitude modulation of carrier by guide energy.
    if (detail <= 0.005f || carrier.peakCount == 0 || guide.peakCount == 0) {
        const float amGain = std::clamp(broadGain, 0.05f, 12.0f);
        for (size_t k = 1; k < bins; ++k) {
            const float envGain = detail <= 0.005f
                                      ? amGain
                                      : std::clamp(std::pow(std::max(guide.gammaEnv[k], floor), guideExp) *
                                                       std::pow(std::max(carrier.gammaEnv[k], floor), 1.0f - guideExp) /
                                                       (carrier.envelope[k] + floor),
                                            0.05f * broadGain, 10.0f * broadGain);
            for (size_t ch = 0; ch < 2; ++ch) hybrid_[ch][k] = carrier.bins[ch][k] * envGain;
        }
        return;
    }

    // Exact O(K_c + K_g) 1D Optimal Transport barycentric destination for every carrier peak basin.
    size_t gIdx = 0;
    float remG = guide.peaks[0].mass;
    size_t first = 1;

    auto copyDiffuse = [&](size_t end) {
        for (; first < end; ++first) {
            const float targetEnv = std::pow(std::max(guide.gammaEnv[first], floor), guideExp) *
                                    std::pow(std::max(carrier.gammaEnv[first], floor), 1.0f - guideExp);
            const float carGain =
                std::clamp(targetEnv / (carrier.envelope[first] + floor), 0.05f * broadGain, 8.0f * broadGain);
            // Preserve unvoiced consonants / breath air from guide where guide is stochastic & bright.
            const float sibilant =
                (1.0f - guide.tonality[first]) * (1.0f - m) *
                smoothStep((static_cast<float>(first) * static_cast<float>(sr_ / activeWin_) - 1800.0f) / 2600.0f);
            const float guideStoch = sibilant * (targetEnv / (guide.envelope[first] + floor)) * 0.65f;
            for (size_t ch = 0; ch < 2; ++ch) {
                hybrid_[ch][first] += carrier.bins[ch][first] * carGain + guide.bins[ch][first] * guideStoch;
            }
        }
    };

    const bool bothHarmonic = carrier.fundamental > 0.0f && guide.fundamental > 0.0f;
    for (size_t i = 0; i < carrier.peakCount; ++i) {
        auto& peak = carrier.peaks[i];
        float remC = peak.mass;
        float otFreqSum = 0.0f;
        float otMassSum = 0.0f;

        while (remC > 1e-9f && gIdx < guide.peakCount) {
            const float move = std::min(remC, remG);
            otFreqSum += move * guide.peaks[gIdx].frequency;
            otMassSum += move;
            remC -= move;
            remG -= move;
            if (remG <= 1e-9f) {
                ++gIdx;
                if (gIdx < guide.peakCount) remG = guide.peaks[gIdx].mass;
            }
        }
        const float otDest = otMassSum > 1e-9f ? (otFreqSum / otMassSum) : peak.frequency;

        // Lock harmonic families cleanly when both inputs are pitched; otherwise use monotonic 1D OT.
        const float order = bothHarmonic ? std::round(peak.frequency / carrier.fundamental) : 0.0f;
        const bool harmonic = bothHarmonic && order >= 1.0f && order <= 32.0f &&
                              std::abs(order * carrier.fundamental - peak.frequency) < 0.45f + 0.012f * peak.frequency;
        const float destination = harmonic ? (order * guide.fundamental) : otDest;
        const float delta = destination - peak.frequency;
        const float maxGlide = harmonic ? static_cast<float>(bins) : (10.0f + 0.45f * peak.frequency);
        const float clampedDelta = std::clamp(delta, -maxGlide, maxGlide);
        const float desired = clampedDelta * motion;

        const float shift = (peak.shift == 0.0f || motion == 0.0f) ? desired : std::lerp(peak.shift, desired, 0.58f);
        peak.shift = shift;
        if (motion == 0.0f) {
            peak.rotation = {1.0f, 0.0f};
        } else {
            peak.rotation *= std::polar(1.0f, nota::math::halfPi<float> * shift);
            peak.rotation /= std::max(std::abs(peak.rotation), 1e-9f);
        }

        const auto center = static_cast<size_t>(peak.bin);
        const auto dstCenter =
            std::clamp<size_t>(static_cast<size_t>(std::lround(peak.frequency + shift)), 1, bins - 1);
        const float envG = std::lerp(guide.gammaEnv[center], guide.gammaEnv[dstCenter], 0.72f);
        const float envC = carrier.gammaEnv[center];
        const float targetEnv =
            std::pow(std::max(envG, floor), guideExp) * std::pow(std::max(envC, floor), 1.0f - guideExp);
        const float gain =
            std::clamp(targetEnv / (carrier.envelope[center] + floor), 0.06f * broadGain, 10.0f * broadGain);

        const auto lo = static_cast<size_t>(peak.left);
        const auto hi = static_cast<size_t>(peak.right);
        copyDiffuse(lo);

        const auto offset = static_cast<int32_t>(std::floor(shift));
        const float fraction = shift - static_cast<float>(offset);
        const Complex rotation = peak.rotation * ((offset % 2 == 0) ? gain : -gain);
        for (; first < hi; ++first) {
            const int32_t dst = static_cast<int32_t>(first) + offset;
            for (size_t ch = 0; ch < 2; ++ch) {
                const Complex value = carrier.bins[ch][first] * rotation;
                if (dst > 0 && dst < static_cast<int32_t>(bins))
                    hybrid_[ch][static_cast<size_t>(dst)] += (1.0f - fraction) * value;
                if (dst >= 0 && dst + 1 < static_cast<int32_t>(bins))
                    hybrid_[ch][static_cast<size_t>(dst + 1)] -= fraction * value;
            }
        }
    }
    copyDiffuse(bins);
}

void FusionMorphDsp::applyIdentityPhaseLock(const Frame& src, size_t direction, Spectrum& target) noexcept {
    // Laroche & Dolson Identity Phase Locking: align each peak basin's bins rigidly to its peak phase.
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    auto& rotBuf = peakPhaseRot_[direction];
    for (size_t i = 0; i < src.peakCount; ++i) {
        const auto& p = src.peaks[i];
        const auto c = static_cast<size_t>(p.bin);
        if (c == 0 || c >= bins) continue;
        const Complex srcSum = src.bins[0][c] + src.bins[1][c];
        const Complex dstSum = target[0][c] + target[1][c];
        const float sm = std::abs(srcSum);
        const float dm = std::abs(dstSum);
        if (sm <= kFloor || dm <= kFloor) continue;
        // Phase difference between target peak and source peak; apply rigidly across basin.
        const Complex rot = (dstSum / dm) * std::conj(srcSum / sm);
        rotBuf[c] = rot;
        const auto lo = static_cast<size_t>(p.left);
        const auto hi = static_cast<size_t>(p.right);
        for (size_t k = lo; k < hi; ++k) {
            const float tone = src.tonality[k];
            if (tone <= 0.1f) continue;
            for (size_t ch = 0; ch < 2; ++ch) {
                const float mag = std::abs(target[ch][k]);
                const float srcM = std::abs(src.bins[ch][k]);
                if (mag <= kFloor || srcM <= kFloor) continue;
                const Complex locked = (src.bins[ch][k] / srcM) * rot * mag;
                target[ch][k] = target[ch][k] * (1.0f - tone * 0.7f) + locked * (tone * 0.7f);
            }
        }
    }
}

} // namespace nota::devices::fusion
