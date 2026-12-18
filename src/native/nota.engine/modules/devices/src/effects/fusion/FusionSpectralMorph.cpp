// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "FusionMorphDsp.h"

#include <algorithm>
#include <cmath>
#include <nota/math/Constants.h>

namespace nota::devices::fusion {

namespace {
constexpr float kFloor = 1e-10f;

void erbEnvelope(const std::vector<float>& mag, const std::vector<float>& positions, float detail,
    std::vector<float>& envelope) noexcept {
    const auto last = static_cast<size_t>(15 + std::lround(32 * detail));
    std::array<float, 48> power{}, weights{};
    const size_t bins = positions.size() - 1;
    for (size_t k = 1; k < bins; ++k) {
        const float at = positions[k] * static_cast<float>(last);
        const auto left = static_cast<size_t>(at);
        const auto right = std::min(left + 1, last);
        const float t = at - static_cast<float>(left);
        const float energy = mag[k] * mag[k];
        power[left] += (1 - t) * energy;
        power[right] += t * energy;
        weights[left] += 1 - t;
        weights[right] += t;
    }
    for (size_t i = 0; i <= last; ++i) power[i] = std::sqrt(power[i] / std::max(weights[i], kFloor));
    for (size_t k = 1; k < bins; ++k) {
        const float at = positions[k] * static_cast<float>(last);
        const auto left = static_cast<size_t>(at);
        envelope[k] = std::lerp(power[left], power[std::min(left + 1, last)], at - static_cast<float>(left));
    }
}

float smoothStep(float value) noexcept {
    const float t = std::clamp(value, 0.0f, 1.0f);
    return t * t * (3 - 2 * t);
}
} // namespace

void FusionMorphDsp::envelope(
    const std::vector<float>& mag, std::vector<float>& env, float detail, bool peakHug) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    // RMS smoothing in widening bands retains the power of narrow harmonics
    // even when the neighbouring bins are silent.
    powerSum_[1] = 0;
    for (size_t k = 1; k < bins; ++k) powerSum_[k + 1] = powerSum_[k] + static_cast<double>(mag[k]) * mag[k];
    const float width = (1 - detail) * (1 - detail);
    const float base = static_cast<float>((50 + 700 * width) * (activeWin_ / sr_));
    const float slope = 0.018f + 0.28f * width;
    for (size_t k = 1; k < bins; ++k) {
        const auto radius = static_cast<size_t>(base + slope * static_cast<float>(k)) + 1;
        const auto lo = k > radius ? k - radius : 1;
        const auto hi = std::min(bins, k + radius + 1);
        env[k] = static_cast<float>(std::sqrt((powerSum_[hi] - powerSum_[lo]) / static_cast<double>(hi - lo)));
    }
    if (peakHug) {
        // Upper contour with a symmetric exponential fall-off between harmonics.
        const float pole = std::exp(-1.0f / (1.0f + base));
        float peak = 0;
        for (size_t k = 1; k < bins; ++k) {
            peak = std::max(mag[k], peak * pole);
            env[k] = std::max(env[k], peak);
        }
        peak = 0;
        for (size_t k = bins - 1; k > 0; --k) {
            peak = std::max(mag[k], peak * pole);
            env[k] = std::max(env[k], peak);
        }
    }
    env[0] = env[1];
}

void FusionMorphDsp::analyse(Frame& frame, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    frame.mag[0] = frame.mag[bins] = 0;
    frame.energy = frame.slope = 0;
    for (size_t k = 1; k < bins; ++k) {
        const float power = std::norm(frame.bins[0][k]) + std::norm(frame.bins[1][k]);
        frame.mag[k] = std::sqrt(power);
        frame.energy += power;
        frame.slope += plans_[planIndex_].window[k] * frame.mag[k];
    }
    if (ctl.algo == AlgoPulse) {
        erbEnvelope(frame.mag, plans_[planIndex_].erbPosition, ctl.detail, frame.envelope);
        return;
    }
    const float detail = ctl.algo == AlgoHarmonic || ctl.algo == AlgoResonate ? 0.72f : ctl.detail;
    envelope(frame.mag, frame.envelope, detail, ctl.algo == AlgoClear);
    if (ctl.algo == AlgoSpectral) detectPartials(frame);
}

void FusionMorphDsp::warpFormants(float semitones) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const float scale = std::exp2(-semitones / 12.0f);
    for (size_t k = 1; k < bins; ++k) warpedMag_[k] = std::sqrt(std::norm(hybrid_[0][k]) + std::norm(hybrid_[1][k]));
    envelope(warpedMag_, warpedEnv_, 0.52f, true);
    for (size_t k = 1; k < bins; ++k) {
        const float src = std::min(static_cast<float>(bins - 1), static_cast<float>(k) * scale);
        const auto lo = static_cast<size_t>(src);
        const float warped =
            std::lerp(warpedEnv_[lo], warpedEnv_[std::min(lo + 1, bins - 1)], src - static_cast<float>(lo));
        const float gain = std::clamp(warped / (warpedEnv_[k] + kFloor), 0.05f, 16.0f);
        for (auto& channel : hybrid_) channel[k] *= gain;
    }
}

void FusionMorphDsp::synthesize(
    size_t direction, Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = carrierLevel * 0.0007f + kFloor;
    const float hop = static_cast<float>(activeHop_ / sr_);
    const float release = std::exp(-hop / (0.001f * ctl.bleedReleaseMs));
    const float decay = std::exp(-hop / (0.018f + 0.72f * ctl.ring * ctl.ring));
    const float gamma = ctl.algo == AlgoHarmonic ? 0.65f : ctl.gamma;
    // At high Gamma follow the guide's articulation closely. At low settings
    // accommodate quiet keys without lifting the noise floor during rests.
    const float balance = 0.35f * (1 - gamma);
    const float guideTarget =
        guideLevel * std::clamp(std::pow((carrierLevel + kFloor) / (guideLevel + kFloor), balance), 0.2f, 5.0f);
    const float m = ctl.morph;
    const float returnToCarrier = ctl.algo == AlgoSpectral ? smoothStep(2 * m - 1) : 0.0f;
    const float target = std::lerp(guideTarget, carrierLevel, returnToCarrier);
    if (ctl.algo == AlgoSpectral) movePartials(carrier, guide, ctl);
    else {
        const float broadband = guideLevel / (carrierLevel + kFloor);
        const float productScale = static_cast<float>(activeWin_) / (carrierLevel + kFloor);
        const float ringDrive = 0.3f + 1.4f * ctl.detail;
        const float highPass = static_cast<float>(36.0 * activeWin_ / sr_);
        constexpr Complex advance[] = {{1, 0}, {0, 1}, {-1, 0}, {0, -1}};
        for (size_t k = 1; k < bins; ++k) {
            const float x = guide.mag[k];
            const float y = carrier.mag[k];
            const float shape = guide.envelope[k];
            const float excitation = carrier.envelope[k] + floor;
            float gain = shape / excitation;
            float leak = 0;
            float sideband = 0;
            switch (ctl.algo) {
            case AlgoWeave:
                // Whiten the carrier locally, then articulate it with the guide.
                // Keep unvoiced consonants where the carrier lacks high frequencies.
                gain *= std::lerp(0.65f, 1.35f, std::min(1.0f, shape * 8 / (guideLevel + kFloor)));
                leak = smoothStep((static_cast<float>(k) * static_cast<float>(sr_ / activeWin_) - 2800) / 3200) *
                       floor / excitation;
                break;
            case AlgoBraid: {
                const float freq = static_cast<float>(k);
                // Keep both sidebands audible even if the difference
                // frequency coincides with a strong peak of the guide.
                const float colour = std::clamp(gain / (broadband + kFloor), 0.75f, 1.25f);
                sideband =
                    ringDrive * productScale * std::sqrt(colour) * freq * freq / (freq * freq + highPass * highPass);
                gain *= 0.58f;
                break;
            }
            case AlgoPulse:
                // A short ERB analysis keeps the timing of the guide. Emphasize
                // wideband attacks without importing a second set of phases.
                gain = std::sqrt(shape * (shape + 0.6f * x)) / excitation;
                gain = std::lerp(0.35f * broadband, gain, smoothStep(y / (0.045f * carrierLevel + kFloor)));
                break;
            case AlgoHarmonic: {
                const float focus = std::min(1.0f, y / excitation);
                const float selection = y / (y + x + floor);
                gain *= focus * (0.15f + 0.85f * selection);
                auto& hold = bleedState_[direction][k];
                hold = std::max(hold * release, x / (x + y + floor));
                leak = ctl.bleed * hold;
                break;
            }
            case AlgoResonate: gain = std::max(gain, 0.45f * broadband) * std::min(1.0f, y / (2 * excitation)); break;
            case AlgoClear: gain *= std::sqrt((0.2f + x / (shape + kFloor)) / (0.2f + y / excitation)); break;
            default: break;
            }
            // A silent carrier band has no usable phase. Large boosts there
            // turn FFT window sidelobes into spurious tones at the hop rate.
            gain = std::clamp(gain, 0.11f * broadband, 6.0f * broadband);
            for (size_t ch = 0; ch < 2; ++ch) {
                Complex value = carrier.bins[ch][k] * gain + guide.bins[ch][k] * leak;
                if (ctl.algo == AlgoBraid) value += product_[ch][k] * sideband;
                if (ctl.algo == AlgoResonate) {
                    // Advance the modal phase by the actual hop. Without this rotation
                    // only every fourth bin reinforces itself across successive frames.
                    auto& state = resState_[direction][ch][k];
                    state = state * advance[k % 4] * decay + value * std::sqrt(1 - decay * decay);
                    value = state;
                }
                hybrid_[ch][k] = value;
            }
        }
    }

    // A first difference has magnitude response 2 sin(pi k / N). The
    // sqrt-Hann table already holds its half magnitude. Compare triangle
    // bounds across the three spectra, using one gain for both channels.
    const auto& weight = plans_[planIndex_].window;
    float energy = 0, slope = 0;
    for (size_t k = 1; k < bins; ++k) {
        const float power = std::norm(hybrid_[0][k]) + std::norm(hybrid_[1][k]);
        energy += power;
        slope += weight[k] * std::sqrt(power);
    }
    const float level = std::sqrt(energy);
    const float correction = ctl.algo == AlgoResonate
                                 ? std::min(3.0f, (1.2f * target + level * 0.35f) / (level + kFloor))
                                 : std::min(12.0f, target / (level + kFloor));
    // Keep an entirely synthesized centre, then return to the exact original
    // samples at the edges. Packed DC and Nyquist belong only to the dry path.
    // Moving partials already trace the pitch between endpoints. A wide dry
    // fade here would double that pitch with an audible stationary original.
    const float edgeWidth = ctl.algo == AlgoSpectral ? 0.16f : 0.5f;
    const float depth = smoothStep(std::min(m, 1 - m) / edgeWidth);
    // Reserve headroom for two coherent directions at pad centre and
    // overlap during motion. Do not duck modal tails when the inputs stop.
    // The dry and synthesized spectra can coincide, so interpolate linearly.
    const float ceiling = 0.64f * std::max(guide.slope, carrier.slope) / (slope + kFloor);
    const float wet = depth * (ctl.algo == AlgoResonate ? correction : std::min(correction, ceiling));
    const float dry = 1 - depth;
    const auto& edge = m < 0.5f ? guide.bins : carrier.bins;
    for (size_t ch = 0; ch < 2; ++ch) {
        hybrid_[ch][0] = edge[ch][0] * dry;
        for (size_t k = 1; k < bins; ++k) hybrid_[ch][k] = hybrid_[ch][k] * wet + edge[ch][k] * dry;
    }
    if (ctl.formantOn && std::abs(ctl.formantSemitones) > 1e-3f) warpFormants(ctl.formantSemitones);
    if (direction == 0) {
        for (size_t c = 0; c < contourPreview_.size(); ++c) {
            const size_t k = 1 + c * (bins - 2) / 63;
            const float db = 20 * std::log10(std::max(std::abs(hybrid_[0][k]), 1e-5f));
            contourPreview_[c].store(std::clamp((db + 80) / 80, 0.0f, 1.0f), std::memory_order_relaxed);
        }
    }
}

} // namespace nota::devices::fusion
