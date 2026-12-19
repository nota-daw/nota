// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionEnvelope — Iterative Cepstral True Envelope, tonal/stochastic coherence, Gamma shaping & cubic Formant Shift.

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

float catmullRom(float y0, float y1, float y2, float y3, float t) noexcept {
    const float t2 = t * t;
    const float t3 = t2 * t;
    return 0.5f * ((2.0f * y1) + (-y0 + y2) * t + (2.0f * y0 - 5.0f * y1 + 4.0f * y2 - y3) * t2 +
                      (-y0 + 3.0f * y1 - 3.0f * y2 + y3) * t3);
}
} // namespace

void FusionMorphDsp::computeTrueEnvelope(const std::vector<float>& mag, float rms, float detail,
    std::vector<float>& env, std::vector<float>& logEnv) noexcept {
    auto& plan = plans_[planIndex_];
    const auto win = static_cast<size_t>(activeWin_);
    const auto bins = win / 2;

    if (rms <= 1e-9f) {
        std::fill_n(env.begin(), bins + 1, 0.0f);
        std::fill_n(logEnv.begin(), bins + 1, -22.0f);
        return;
    }

    // At minimum Detail, collapse envelope to flat broadband energy (pure amplitude modulation, US3-7).
    if (detail <= 0.005f) {
        const float logRms = std::log(std::max(rms, kFloor));
        std::fill_n(env.begin(), bins + 1, rms);
        std::fill_n(logEnv.begin(), bins + 1, logRms);
        return;
    }

    const float floor = rms * 1e-4f + kFloor;
    for (size_t k = 0; k <= bins; ++k) {
        cepLog_[k] = std::log(std::max(mag[k], floor));
        cepWork_[k] = cepLog_[k];
    }
    cepLog_[0] = cepLog_[1];
    cepLog_[bins] = cepLog_[bins - 1];
    cepWork_[0] = cepLog_[0];
    cepWork_[bins] = cepLog_[bins];

    // Map Detail -> cepstral quefrency time 0.25 ms .. 6.5 ms (raises vocal formant & resonance detail).
    const double tauSec = 0.00025 * std::pow(26.0, static_cast<double>(std::clamp(detail, 0.0f, 1.0f)));
    const auto maxOrder = std::max<size_t>(2, bins / 2);
    const auto order = std::clamp<size_t>(static_cast<size_t>(std::llround(tauSec * sr_)), 2, maxOrder);
    const float invN = 1.0f / static_cast<float>(win);

    auto cepstralSmooth = [&](const std::vector<float>& src, std::vector<float>& dst) {
        cepSpec_[0] = {src[0], src[bins]};
        for (size_t k = 1; k < bins; ++k) cepSpec_[k] = {src[k], 0.0f};
        plan.fft.inversePacked(cepSpec_.data(), cepTime_.data());
        cepTime_[0] *= invN;
        for (size_t q = 1; q < order; ++q) {
            const float w =
                0.5f * (1.0f + std::cos(nota::math::pi<float> * static_cast<float>(q) / static_cast<float>(order))) *
                invN;
            cepTime_[q] *= w;
            cepTime_[win - q] *= w;
        }
        std::fill(cepTime_.begin() + static_cast<std::ptrdiff_t>(order),
            cepTime_.begin() + static_cast<std::ptrdiff_t>(win - order + 1), 0.0f);
        plan.fft.forwardPacked(cepTime_.data(), cepSpec_.data());
        dst[0] = cepSpec_[0].real();
        dst[bins] = cepSpec_[0].imag();
        for (size_t k = 1; k < bins; ++k) dst[k] = cepSpec_[k].real();
    };

    // Röbel & Rodet iterative True Envelope: 3 over-relaxed peak-hugging passes + final smooth pass.
    constexpr float kOverRelax = 0.45f;
    for (int iter = 0; iter < 3; ++iter) {
        cepstralSmooth(cepWork_, cepEnv_);
        for (size_t k = 0; k <= bins; ++k) {
            const float diff = cepLog_[k] - cepEnv_[k];
            cepWork_[k] = diff > 0.0f ? (cepLog_[k] + kOverRelax * diff) : cepEnv_[k];
        }
    }
    for (size_t k = 0; k <= bins; ++k) cepWork_[k] = std::max(cepLog_[k], cepEnv_[k]);
    cepstralSmooth(cepWork_, logEnv);

    for (size_t k = 0; k <= bins; ++k) {
        const float lv = std::clamp(logEnv[k], -24.0f, 12.0f);
        logEnv[k] = lv;
        env[k] = std::exp(lv);
    }
}

void FusionMorphDsp::applyGammaShape(
    const std::vector<float>& env, float rms, float gamma, std::vector<float>& out) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    if (rms <= 1e-9f) {
        std::fill_n(out.begin(), bins + 1, 0.0f);
        return;
    }
    // Gamma 0 -> 0.25 (intense spectral OTT upward compression); Gamma 1 -> 1.15 (crisp natural peaks).
    const float expG = 0.25f + 0.90f * std::clamp(gamma, 0.0f, 1.0f);
    const float invRms = 1.0f / (rms + kFloor);
    for (size_t k = 0; k <= bins; ++k) {
        const float norm = env[k] * invRms;
        // Soft floor protects deep digital silence (-72 dB) from getting boosted as noise.
        const float presence = smoothStep((norm - 0.0006f) / 0.004f);
        const float shaped = rms * std::pow(std::max(norm, 1e-4f), expG);
        out[k] = std::lerp(env[k], shaped, presence);
    }
}

void FusionMorphDsp::computeErbFeatures(Frame& frame, float detail) noexcept {
    const auto& pos = plans_[planIndex_].erbPosition;
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto count = static_cast<size_t>(8 + std::lround(55.0f * std::clamp(detail, 0.0f, 1.0f)));
    const auto last = std::min<size_t>(count, kMaxErbBands - 1);

    frame.prevErbEnv = frame.erbEnv;
    std::array<float, kMaxErbBands> power{}, weights{};
    for (size_t k = 1; k < bins; ++k) {
        const float at = pos[k] * static_cast<float>(last);
        const auto left = static_cast<size_t>(at);
        const auto right = std::min(left + 1, last);
        const float t = at - static_cast<float>(left);
        const float e = frame.mag[k] * frame.mag[k];
        power[left] += (1.0f - t) * e;
        power[right] += t * e;
        weights[left] += 1.0f - t;
        weights[right] += t;
    }
    for (size_t b = 0; b <= last; ++b) {
        const float v = std::sqrt(power[b] / std::max(weights[b], kFloor));
        frame.erbEnv[b] = v;
        frame.erbFlux[b] = std::max(0.0f, (v - frame.prevErbEnv[b]) / (v + 1e-6f));
    }
    for (size_t k = 1; k < bins; ++k) {
        const float at = pos[k] * static_cast<float>(last);
        const auto left = static_cast<size_t>(at);
        const float v =
            std::lerp(frame.erbEnv[left], frame.erbEnv[std::min(left + 1, last)], at - static_cast<float>(left));
        frame.envelope[k] = v;
        frame.logEnv[k] = std::log(std::max(v, kFloor));
    }
    frame.envelope[0] = frame.envelope[1];
    frame.envelope[bins] = frame.envelope[bins - 1];
}

void FusionMorphDsp::computeAtomFeatures(Frame& frame, float detail) noexcept {
    const auto& pos = plans_[planIndex_].erbPosition;
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto atoms = static_cast<size_t>(8 + std::lround(88.0f * std::clamp(detail, 0.0f, 1.0f)));
    const auto count = std::min<size_t>(atoms, kMaxAtoms);

    frame.prevAtomEnergy = frame.atomEnergy;
    frame.atomEnergy.fill(0.0f);
    std::array<float, kMaxAtoms> counts{};
    for (size_t k = 1; k < bins; ++k) {
        const auto a = std::min(count - 1, static_cast<size_t>(pos[k] * static_cast<float>(count)));
        frame.atomEnergy[a] += frame.mag[k] * frame.mag[k];
        counts[a] += 1.0f;
    }
    for (size_t a = 0; a < count; ++a) {
        const float rms = std::sqrt(frame.atomEnergy[a] / std::max(counts[a], 1.0f));
        frame.atomEnergy[a] = rms;
        frame.atomFlux[a] = std::max(0.0f, (rms - frame.prevAtomEnergy[a]) / (rms + 1e-6f));
    }
}

void FusionMorphDsp::analyse(Frame& frame, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& winTable = plans_[planIndex_].window;
    frame.prevMag.swap(frame.mag);
    frame.mag[0] = frame.mag[bins] = 0.0f;
    frame.energy = frame.l1Slope = 0.0f;
    float l2SlopeSq = 0.0f;

    constexpr Complex undoHop[] = {{1, 0}, {0, -1}, {-1, 0}, {0, 1}};
    for (size_t k = 1; k < bins; ++k) {
        const float power = std::norm(frame.bins[0][k]) + std::norm(frame.bins[1][k]);
        const float m = std::sqrt(power);
        frame.mag[k] = m;
        frame.energy += power;
        const float w = winTable[k];
        frame.l1Slope += w * m;
        l2SlopeSq += w * w * power;

        // Inter-frame phase coherence -> instantaneous frequency & tonal/stochastic confidence.
        const Complex cross =
            frame.bins[0][k] * std::conj(frame.previous[0][k]) + frame.bins[1][k] * std::conj(frame.previous[1][k]);
        const float offset = std::arg(cross * undoHop[k % 4]) / nota::math::halfPi<float>;
        const float magProd = m * frame.prevMag[k] + kFloor;
        const float deltaOff = offset - frame.prevOffset[k];
        const float coh = (std::abs(cross) / magProd) / (1.0f + 3.5f * deltaOff * deltaOff);
        frame.prevOffset[k] = offset;
        frame.instFreq[k] = static_cast<float>(k) + offset;
        frame.tonality[k] = smoothStep((coh - 0.22f) / 0.48f);
    }
    frame.l2Slope = std::sqrt(l2SlopeSq);
    const float rms = std::sqrt(frame.energy / static_cast<float>(std::max<size_t>(1, bins)));

    if (ctl.algo == AlgoPulse) {
        computeErbFeatures(frame, ctl.detail);
        applyGammaShape(frame.envelope, rms, ctl.gamma, frame.gammaEnv);
        return;
    }

    if (ctl.algo == AlgoLattice) {
        const int32_t order = 8 + static_cast<int32_t>(std::lround(40.0f * std::clamp(ctl.detail, 0.0f, 1.0f)));
        analyseLpc(frame, order);
        computeTrueEnvelope(frame.mag, rms, 0.55f, frame.envelope, frame.logEnv);
        applyGammaShape(frame.envelope, rms, ctl.gamma, frame.gammaEnv);
        return;
    }

    const float envDetail = (ctl.algo == AlgoHarmonic || ctl.algo == AlgoResonate) ? 0.65f : ctl.detail;
    computeTrueEnvelope(frame.mag, rms, envDetail, frame.envelope, frame.logEnv);
    applyGammaShape(frame.envelope, rms, ctl.gamma, frame.gammaEnv);

    if (ctl.algo == AlgoFracture) computeAtomFeatures(frame, ctl.detail);
    if (ctl.algo == AlgoSpectral || ctl.algo == AlgoWeave || ctl.algo == AlgoHarmonic || ctl.algo == AlgoResonate ||
        ctl.algo == AlgoClear) {
        detectPartials(frame);
    }
}

void FusionMorphDsp::warpFormants(float semitones) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const float scale = std::exp2(-semitones / 12.0f);

    float preEnergy = 0.0f;
    warpedMag_[0] = warpedMag_[bins] = 0.0f;
    for (size_t k = 1; k < bins; ++k) {
        const float p = std::norm(hybrid_[0][k]) + std::norm(hybrid_[1][k]);
        warpedMag_[k] = std::sqrt(p);
        preEnergy += p;
    }
    if (preEnergy <= 1e-12f) return;

    const float rms = std::sqrt(preEnergy / static_cast<float>(bins));
    // Fixed vocal-tract formant scale (~1.55 ms quefrency) cleanly isolates formants from pitch harmonics.
    computeTrueEnvelope(warpedMag_, rms, 0.54f, warpedEnv_, warpedLog_);

    const float knee = 0.84f * static_cast<float>(bins - 1);
    const float maxSrc = static_cast<float>(bins - 2);
    float postEnergy = 0.0f;
    for (size_t k = 1; k < bins; ++k) {
        const float src = static_cast<float>(k) * scale;
        float targetLog = warpedLog_[k];
        if (src < maxSrc) {
            const float clamped = std::clamp(src, 1.0f, maxSrc);
            const auto i1 = static_cast<size_t>(clamped);
            const float t = clamped - static_cast<float>(i1);
            const size_t i0 = i1 > 1 ? i1 - 1 : 1;
            const size_t i2 = std::min(i1 + 1, bins - 1);
            const size_t i3 = std::min(i1 + 2, bins - 1);
            targetLog = catmullRom(warpedLog_[i0], warpedLog_[i1], warpedLog_[i2], warpedLog_[i3], t);
            // Smoothly preserve upper air when downward formant shift approaches Nyquist.
            if (src > knee) {
                const float blend = smoothStep((src - knee) / std::max(1.0f, maxSrc - knee));
                targetLog = std::lerp(targetLog, warpedLog_[k] - 0.65f, blend);
            }
        } else {
            // Downward shift past Nyquist: gentle -6 dB shelf instead of brick-walling top octaves.
            targetLog = warpedLog_[k] - 0.65f;
        }
        const float gain = std::clamp(std::exp(targetLog - warpedLog_[k]), 0.05f, 16.0f);
        for (auto& channel : hybrid_) channel[k] *= gain;
        postEnergy += std::norm(hybrid_[0][k]) + std::norm(hybrid_[1][k]);
    }

    // Preserve perceived broadband RMS across ±24 st formant sweeps.
    if (postEnergy > 1e-12f) {
        const float makeup = std::clamp(std::sqrt(preEnergy / postEnergy), 0.55f, 1.85f);
        for (size_t k = 1; k < bins; ++k) {
            hybrid_[0][k] *= makeup;
            hybrid_[1][k] *= makeup;
        }
    }
}

} // namespace nota::devices::fusion
