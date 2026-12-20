// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionEnvelope — F0-adaptive Iterative Cepstral True Envelope, ERB/atom features, Gamma & cubic Formant Shift.

#include "FusionMorphPath.h"
#include "FusionParams.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <complex>
#include <cstddef>
#include <cstdint>
#include <nota/math/Constants.h>
#include <vector>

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

void FusionMorphPath::computeTrueEnvelope(const std::vector<float>& mag, float rms, float detail, float f0Bins,
    std::vector<float>& env, std::vector<float>& logEnv) noexcept {
    auto& plan = s_->plans[planIndex_];
    const auto win = static_cast<size_t>(activeWin_);
    const auto bins = win / 2;

    if (rms <= 1e-9f) {
        std::fill_n(env.begin(), bins + 1, 0.0f);
        std::fill_n(logEnv.begin(), bins + 1, -22.0f);
        return;
    }

    if (detail <= 0.005f) {
        const float logRms = std::log(std::max(rms, kFloor));
        std::fill_n(env.begin(), bins + 1, rms);
        std::fill_n(logEnv.begin(), bins + 1, logRms);
        return;
    }

    const float floor = rms * 1e-4f + kFloor;
    auto& cepLog = s_->cepLog;
    auto& cepWork = s_->cepWork;
    auto& cepEnv = s_->cepEnv;
    auto& cepSpec = s_->cepSpec;
    auto& cepTime = s_->cepTime;
    for (size_t k = 0; k <= bins; ++k) {
        cepLog[k] = std::log(std::max(mag[k], floor));
        cepWork[k] = cepLog[k];
    }
    cepLog[0] = cepLog[1];
    cepLog[bins] = cepLog[bins - 1];
    cepWork[0] = cepLog[0];
    cepWork[bins] = cepLog[bins];

    // F0-adaptive cepstral order cap prevents tracking individual pitch harmonics on high voices (Röbel & Rodet).
    const double tauSec = 0.00025 * std::pow(26.0, static_cast<double>(std::clamp(detail, 0.0f, 1.0f)));
    size_t maxOrder = std::max<size_t>(2, bins / 2);
    if (f0Bins > 2.5f) {
        const auto f0Cap = static_cast<size_t>(std::max(4.0f, 0.72f * static_cast<float>(bins) / f0Bins));
        maxOrder = std::min(maxOrder, f0Cap);
    }
    const auto order =
        std::clamp<size_t>(static_cast<size_t>(std::llround(tauSec * sr_)), 2, std::max<size_t>(2, maxOrder));
    const float invN = 1.0f / static_cast<float>(win);

    auto cepstralSmooth = [&](const std::vector<float>& src, std::vector<float>& dst) {
        cepSpec[0] = {src[0], src[bins]};
        for (size_t k = 1; k < bins; ++k) cepSpec[k] = {src[k], 0.0f};
        plan.fft.inversePacked(cepSpec.data(), cepTime.data());
        cepTime[0] *= invN;
        for (size_t q = 1; q < order; ++q) {
            const float w =
                0.5f * (1.0f + std::cos(nota::math::pi<float> * static_cast<float>(q) / static_cast<float>(order))) *
                invN;
            cepTime[q] *= w;
            cepTime[win - q] *= w;
        }
        std::fill(cepTime.begin() + static_cast<std::ptrdiff_t>(order),
            cepTime.begin() + static_cast<std::ptrdiff_t>(win - order + 1), 0.0f);
        plan.fft.forwardPacked(cepTime.data(), cepSpec.data());
        dst[0] = cepSpec[0].real();
        dst[bins] = cepSpec[0].imag();
        for (size_t k = 1; k < bins; ++k) dst[k] = cepSpec[k].real();
    };

    // Up to 5 over-relaxed passes with early-exit when max peak deficit falls below 2 dB (~0.23 nepers).
    constexpr float kOverRelax = 0.55f;
    const float activeLogFloor = std::log(std::max(rms * 0.02f, floor));
    bool converged = false;
    for (int iter = 0; iter < 5; ++iter) {
        cepstralSmooth(cepWork, cepEnv);
        float maxDeficit = 0.0f;
        for (size_t k = 0; k <= bins; ++k) {
            const float diff = cepLog[k] - cepEnv[k];
            if (cepLog[k] > activeLogFloor && diff > maxDeficit) maxDeficit = diff;
            cepWork[k] = diff > 0.0f ? (cepLog[k] + kOverRelax * diff) : cepEnv[k];
        }
        if (iter >= 2 && maxDeficit < 0.23f) {
            converged = true;
            break;
        }
    }
    if (converged) {
        std::copy_n(cepEnv.begin(), bins + 1, logEnv.begin());
    } else {
        for (size_t k = 0; k <= bins; ++k) cepWork[k] = std::max(cepLog[k], cepEnv[k]);
        cepstralSmooth(cepWork, logEnv);
    }

    for (size_t k = 0; k <= bins; ++k) {
        const float lv = std::clamp(logEnv[k], -24.0f, 12.0f);
        logEnv[k] = lv;
        env[k] = std::exp(lv);
    }
}

void FusionMorphPath::applyGammaShape(const std::vector<float>& env, const std::vector<float>& logEnv, float rms,
    float gamma, std::vector<float>& out) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    if (rms <= 1e-9f) {
        std::fill_n(out.begin(), bins + 1, 0.0f);
        return;
    }
    // Gamma 0 -> 0.25 (OTT upward lift), Gamma 0.5 -> ~1.0 (full undiluted natural formants),
    // Gamma 1.0 -> 1.70 (deep 30+ dB robotic / talk-box formant carving).
    const float expG = 0.25f + 1.45f * std::clamp(gamma, 0.0f, 1.0f);
    const float invRms = 1.0f / (rms + kFloor);
    const float logRms = std::log(rms + kFloor);
    const float minLogNorm = -9.21034f; // log(1e-4)
    for (size_t k = 0; k <= bins; ++k) {
        const float norm = env[k] * invRms;
        const float presence = smoothStep((norm - 0.0006f) / 0.004f);
        const float logNorm = std::max(logEnv[k] - logRms, minLogNorm);
        const float shaped = std::exp(logRms + expG * logNorm);
        out[k] = std::lerp(env[k], shaped, presence);
    }
}

void FusionMorphPath::computeErbFeatures(Frame& frame, float detail) noexcept {
    const auto& pos = s_->plans[planIndex_].erbPosition;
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
    // Absolute -58 dBFS noise floor prevents false flux spikes in quiet tails.
    const float absFloor = 0.0012f * std::sqrt(static_cast<float>(activeWin_));
    for (size_t b = 0; b <= last; ++b) {
        const float v = std::sqrt(power[b] / std::max(weights[b], kFloor));
        frame.erbEnv[b] = v;
        const float gatedFlux = v > absFloor ? std::max(0.0f, (v - frame.prevErbEnv[b]) / (v + absFloor)) : 0.0f;
        // Hysteresis hold keeps sharp drum attacks coherent for 1-2 hops.
        frame.erbFlux[b] = std::max(gatedFlux, frame.erbFlux[b] * 0.45f);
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

void FusionMorphPath::computeAtomFeatures(Frame& frame, float detail) noexcept {
    const auto& pos = s_->plans[planIndex_].erbPosition;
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
    const float absFloor = 0.001f * std::sqrt(static_cast<float>(activeWin_));
    for (size_t a = 0; a < count; ++a) {
        const float rms = std::sqrt(frame.atomEnergy[a] / std::max(counts[a], 1.0f));
        frame.atomEnergy[a] = rms;
        frame.atomFlux[a] = rms > absFloor ? std::max(0.0f, (rms - frame.prevAtomEnergy[a]) / (rms + absFloor)) : 0.0f;
    }
}

void FusionMorphPath::analyse(Frame& frame, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& winTable = s_->plans[planIndex_].window;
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

    computeHprAndFeatures(frame);
    if (ctl.algo == AlgoMosaic) return;

    if (ctl.algo == AlgoPulse) {
        computeErbFeatures(frame, ctl.detail);
        applyGammaShape(frame.envelope, frame.logEnv, rms, ctl.gamma, frame.gammaEnv);
        return;
    }

    // Detect peaks + F0 before True Envelope so True Envelope order adapts cleanly to vocal pitch.
    if (ctl.algo == AlgoSpectral || ctl.algo == AlgoWeave || ctl.algo == AlgoHarmonic || ctl.algo == AlgoResonate ||
        ctl.algo == AlgoClear || ctl.algo == AlgoVoice || ctl.algo == AlgoFracture || ctl.algo == AlgoTransplant ||
        ctl.algo == AlgoLattice) {
        detectPartials(frame);
    } else {
        frame.fundamental = 0.0f;
    }

    if (ctl.algo == AlgoLattice) {
        computeTrueEnvelope(frame.mag, rms, 0.65f, frame.fundamental, frame.envelope, frame.logEnv);
        applyGammaShape(frame.envelope, frame.logEnv, rms, ctl.gamma, frame.gammaEnv);
        const int32_t maxOrder = activeWin_ <= 512 ? 14 : 20;
        const int32_t order = 10 + static_cast<int32_t>(std::lround(
                                       static_cast<float>(maxOrder - 10) * std::clamp(ctl.detail, 0.0f, 1.0f)));
        analyseLpc(frame, order);
        return;
    }

    const float envDetail =
        (ctl.algo == AlgoHarmonic || ctl.algo == AlgoResonate || ctl.algo == AlgoVoice) ? 0.62f : ctl.detail;
    computeTrueEnvelope(frame.mag, rms, envDetail, frame.fundamental, frame.envelope, frame.logEnv);
    applyGammaShape(frame.envelope, frame.logEnv, rms, ctl.gamma, frame.gammaEnv);

    if (ctl.algo == AlgoFracture) computeAtomFeatures(frame, ctl.detail);
}

void FusionMorphPath::warpFormants(float semitones) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const float scale = std::exp2(-semitones / 12.0f);
    auto& hybrid = s_->hybrid;
    auto& warpedMag = s_->warpedMag;
    auto& warpedEnv = s_->warpedEnv;
    auto& warpedLog = s_->warpedLog;

    float preEnergy = 0.0f;
    warpedMag[0] = warpedMag[bins] = 0.0f;
    for (size_t k = 1; k < bins; ++k) {
        const float p = std::norm(hybrid[0][k]) + std::norm(hybrid[1][k]);
        warpedMag[k] = std::sqrt(p);
        preEnergy += p;
    }
    if (preEnergy <= 1e-12f) return;

    const float rms = std::sqrt(preEnergy / static_cast<float>(bins));
    const float f0Ref = std::max(frameA_.fundamental, frameB_.fundamental);
    computeTrueEnvelope(warpedMag, rms, 0.54f, f0Ref, warpedEnv, warpedLog);

    const float knee = 0.84f * static_cast<float>(bins - 1);
    const float maxSrc = static_cast<float>(bins - 2);
    float postEnergy = 0.0f;
    for (size_t k = 1; k < bins; ++k) {
        const float src = static_cast<float>(k) * scale;
        float targetLog = warpedLog[k];
        if (src < maxSrc) {
            const float clamped = std::clamp(src, 1.0f, maxSrc);
            const auto i1 = static_cast<size_t>(clamped);
            const float t = clamped - static_cast<float>(i1);
            const size_t i0 = i1 > 1 ? i1 - 1 : 1;
            const size_t i2 = std::min(i1 + 1, bins - 1);
            const size_t i3 = std::min(i1 + 2, bins - 1);
            targetLog = catmullRom(warpedLog[i0], warpedLog[i1], warpedLog[i2], warpedLog[i3], t);
            if (src > knee) {
                const float blend = smoothStep((src - knee) / std::max(1.0f, maxSrc - knee));
                targetLog = std::lerp(targetLog, warpedLog[k] - 0.65f, blend);
            }
        } else {
            targetLog = warpedLog[k] - 0.65f;
        }
        const float gain = std::clamp(std::exp(targetLog - warpedLog[k]), 0.05f, 16.0f);
        for (auto& channel : hybrid) channel[k] *= gain;
        postEnergy += std::norm(hybrid[0][k]) + std::norm(hybrid[1][k]);
    }

    if (postEnergy > 1e-12f) {
        const float makeup = std::clamp(std::sqrt(preEnergy / postEnergy), 0.55f, 1.85f);
        for (size_t k = 1; k < bins; ++k) {
            hybrid[0][k] *= makeup;
            hybrid[1][k] *= makeup;
        }
    }
}

} // namespace nota::devices::fusion
