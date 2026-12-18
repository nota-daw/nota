// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "FusionMorphDsp.h"

#include <algorithm>
#include <cmath>
#include <nota/math/Constants.h>

namespace nota::devices::fusion {

void FusionMorphDsp::detectPartials(Frame& frame) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& mag = frame.mag;
    const auto oldCount = frame.peakCount;
    frame.peaks.swap(frame.history);
    frame.peakCount = 0;
    const float threshold = std::max(1e-10f, std::sqrt(frame.energy) * 0.006f);
    size_t old = 0;
    // A quarter-window hop wraps the expected phase advance every four bins.
    constexpr Complex undoHop[] = {{1, 0}, {0, -1}, {-1, 0}, {0, 1}};
    for (size_t k = 1; k < bins; ++k) {
        if (mag[k] <= threshold || mag[k] <= mag[k - 1] || mag[k] < mag[k + 1]) continue;
        Complex cross{};
        for (size_t ch = 0; ch < 2; ++ch) cross += frame.bins[ch][k] * std::conj(frame.previous[ch][k]);
        const float bin = static_cast<float>(k);
        const float parabola = 0.5f * (mag[k + 1] - mag[k - 1]) / (2 * mag[k] - mag[k + 1] - mag[k - 1]);
        const float residual = std::arg(cross * undoHop[k % 4]) / math::halfPi<float>;
        // Onsets and unresolved partials have no reliable inter-frame phase.
        const bool stable = std::abs(cross) > 0.12f * mag[k] * mag[k] && std::abs(residual - parabola) < 0.45f;
        const float frequency = bin + (stable ? residual : parabola);
        auto& peak = frame.peaks[frame.peakCount++];
        peak = {static_cast<int32_t>(k), frequency, 0, {1, 0}};
        while (old + 1 < oldCount && std::abs(frame.history[old + 1].frequency - frequency) <
                                         std::abs(frame.history[old].frequency - frequency))
            ++old;
        if (stable && old < oldCount && std::abs(frame.history[old].frequency - frequency) < 1.6f) {
            peak.rotation = frame.history[old].rotation;
            peak.shift = frame.history[old].shift;
            ++old;
        }
    }
    frame.fundamental = estimateFundamental(frame);
}

float FusionMorphDsp::estimateFundamental(const Frame& frame) const noexcept {
    // Test subharmonics of the strongest partial. Require support from the
    // rest of the spectrum before moving a whole harmonic family together.
    const float binHz = static_cast<float>(sr_ / activeWin_);
    size_t count = 0;
    float strongest = 0, anchor = 0, total = 0;
    while (count < frame.peakCount && frame.peaks[count].frequency * binHz < 4800) {
        const auto& peak = frame.peaks[count++];
        const float amplitude = frame.mag[static_cast<size_t>(peak.bin)];
        total += amplitude * amplitude;
        if (amplitude > strongest) {
            strongest = amplitude;
            anchor = peak.frequency;
        }
    }
    if (total < frame.energy * 0.22f || strongest == 0) return 0;
    float best = 0, bestScore = 0.72f * total;
    for (int32_t divisor = 1; divisor <= 8; ++divisor) {
        const float pitch = anchor / static_cast<float>(divisor);
        if (pitch < 2.4f || pitch * binHz < 60) break;
        if (pitch * binHz > 1200) continue;
        float score = 0, weightedPitch = 0;
        for (size_t i = 0; i < count; ++i) {
            const auto& peak = frame.peaks[i];
            const float order = std::round(peak.frequency / pitch);
            if (order < 1 || order > 32) continue;
            const float error = (peak.frequency - order * pitch) / (0.32f + 0.008f * peak.frequency);
            const float mag = frame.mag[static_cast<size_t>(peak.bin)];
            const float weight = mag * mag / (1 + error * error);
            score += weight;
            weightedPitch += weight * peak.frequency / order;
        }
        // Prefer a lower harmonic number for a single sinusoid or an octave.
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
    const float floor = carrierLevel * 0.001f + 1e-10f;
    const float motion = std::min(1.0f, ctl.detail * 2.0f) * (1.0f - ctl.morph);
    // Let the moving partials recover their own timbre as they reach B.
    const float transfer = std::clamp(2.0f * (1.0f - ctl.morph), 0.0f, 1.0f);
    const float contrast = std::min(1.0f, ctl.detail * 1.5f) * transfer * transfer * (3 - 2 * transfer);
    const float broadGain = std::lerp(1.0f, guideLevel / (carrierLevel + 1e-10f), transfer);

    // Monotone search in the other spectrum, shared by L/R. Move a whole peak region
    // with one oscillator, retaining relative phase (including stereo phase) inside it.
    size_t match = 0;
    size_t first = 1;
    auto copyDiffuse = [&](size_t end) {
        for (; first < end; ++first) {
            const float diffuse = std::min(2.0f * broadGain, guide.envelope[first] / (carrier.envelope[first] + floor));
            const float gain = std::lerp(broadGain, diffuse, contrast);
            for (size_t ch = 0; ch < 2; ++ch) hybrid_[ch][first] += carrier.bins[ch][first] * gain;
        }
    };
    for (size_t i = 0; i < carrier.peakCount && guide.peakCount > 0; ++i) {
        auto& peak = carrier.peaks[i];
        const auto center = static_cast<size_t>(peak.bin);
        const float frequency = peak.frequency;
        while (match + 1 < guide.peakCount && guide.peaks[match + 1].frequency <= frequency) ++match;
        auto best = match;
        float score = -1;
        const float span = 2.5f + 0.09f * frequency;
        const size_t last = std::min(guide.peakCount, match + 3);
        for (size_t j = match > 0 ? match - 1 : 0; j < last; ++j) {
            const auto& candidate = guide.peaks[j];
            const float distance = (candidate.frequency - frequency) / span;
            const float strength = guide.mag[static_cast<size_t>(candidate.bin)] / guideLevel;
            const float weight = (0.03f + strength) / (1 + distance * distance);
            if (weight > score) {
                best = j;
                score = weight;
            }
        }

        const auto& other = guide.peaks[best];
        const float order = carrier.fundamental > 0 ? std::round(frequency / carrier.fundamental) : 0;
        const bool harmonic = guide.fundamental > 0 && order >= 1 && order <= 32 &&
                              std::abs(order * carrier.fundamental - frequency) < 0.45f + 0.012f * frequency;
        const float destination = harmonic ? order * guide.fundamental : other.frequency;
        const auto target = std::min(static_cast<size_t>(destination + 0.5f), bins - 1);
        const float delta = destination - frequency;
        const float limit = 5.0f + 0.2f * frequency;
        const bool prominent = carrier.mag[center] > 0.2f * carrierLevel && guide.mag[target] > 0.2f * guideLevel;
        // Don't drag an entire diffuse noise floor onto a distant tonal component.
        const bool paired = harmonic || std::abs(delta) < limit || prominent;
        const float desired = paired ? delta * motion : 0.0f;
        const float shift = peak.shift == 0 || motion == 0 ? desired : std::lerp(peak.shift, desired, 0.55f);
        peak.shift = shift;
        if (motion == 0) peak.rotation = {1, 0};
        else
            peak.rotation *= std::polar(1.0f, math::halfPi<float> * shift);
        peak.rotation /= std::max(std::abs(peak.rotation), 1e-9f);

        const float local = guide.envelope[center];
        const float mapped = paired ? guide.envelope[target] : local;
        const float imprint = std::lerp(local, mapped, 0.65f) / (carrier.envelope[center] + floor);
        const float gain = std::lerp(broadGain, std::clamp(imprint, 0.06f * broadGain, 10 * broadGain), contrast);
        const auto left = std::max<size_t>(center, 4) - 3;
        copyDiffuse(left);
        size_t end = std::min(center + 4, bins);
        if (i + 1 < carrier.peakCount)
            end = std::min(end, (center + static_cast<size_t>(carrier.peaks[i + 1].bin)) / 2 + 1);

        // A one-bin translation flips phase at the window centre. Scatter to two
        // adjacent bins with opposite signs for a continuous fractional displacement.
        const auto offset = static_cast<int32_t>(std::floor(shift));
        const float fraction = shift - static_cast<float>(offset);
        const Complex rotation = peak.rotation * ((offset % 2 == 0) ? gain : -gain);
        for (; first < end; ++first) {
            const int32_t dst = static_cast<int32_t>(first) + offset;
            for (size_t ch = 0; ch < 2; ++ch) {
                const auto value = carrier.bins[ch][first] * rotation;
                if (dst > 0 && dst < activeWin_ / 2) hybrid_[ch][static_cast<size_t>(dst)] += (1 - fraction) * value;
                if (dst >= 0 && dst + 1 < activeWin_ / 2) hybrid_[ch][static_cast<size_t>(dst + 1)] -= fraction * value;
            }
        }
    }
    copyDiffuse(bins);
}

} // namespace nota::devices::fusion
