// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionLattice — real-time Levinson-Durbin all-pole LPC + Log-Area-Ratio geodesic vocal-tract morph (Lattice).

#include "FusionMorphDsp.h"

#include <algorithm>
#include <cmath>
#include <complex>
#include <cstddef>
#include <cstdint>
#include <nota/math/Constants.h>

namespace nota::devices::fusion {

namespace {
constexpr float kFloor = 1e-10f;
constexpr double kMaxParcor = 0.982;

float smoothStep(float value) noexcept {
    const float t = std::clamp(value, 0.0f, 1.0f);
    return t * t * (3.0f - 2.0f * t);
}
} // namespace

void FusionMorphDsp::analyseLpc(Frame& frame, int32_t order) noexcept {
    auto& plan = plans_[planIndex_];
    const auto win = static_cast<size_t>(activeWin_);
    const auto bins = win / 2;
    const int32_t pMax = std::clamp(order, 4, kMaxLpcOrder);
    frame.lpcOrder = pMax;

    if (frame.energy <= 1e-12f) {
        frame.lar.fill(0.0f);
        std::fill_n(frame.lpcResp.begin(), bins, Complex{1.0f, 0.0f});
        return;
    }

    // Wiener-Khinchin autocorrelation from pre-emphasized stereo-linked power spectrum (1 - 0.85 z^-1).
    // Pre-emphasis boosts F2/F3/F4 vocal formants so all-pole poles resolve crisp articulation cleanly;
    // it cancels exactly in the A_C(w) / A_m(w) transfer ratio during synthesis.
    constexpr float kPre = 0.85f;
    const float dcPower =
        (std::norm(Complex{frame.bins[0][0].real(), 0.0f}) + std::norm(Complex{frame.bins[1][0].real(), 0.0f})) *
        (1.0f - kPre) * (1.0f - kPre);
    const float nyqPower =
        (std::norm(Complex{frame.bins[0][0].imag(), 0.0f}) + std::norm(Complex{frame.bins[1][0].imag(), 0.0f})) *
        (1.0f + kPre) * (1.0f + kPre);
    cepSpec_[0] = {dcPower, nyqPower};
    for (size_t k = 1; k < bins; ++k) {
        const float w = nota::math::tau<float> * static_cast<float>(k) / static_cast<float>(win);
        const float preMagSq = 1.0f + kPre * kPre - 2.0f * kPre * std::cos(w);
        cepSpec_[k] = {frame.mag[k] * frame.mag[k] * preMagSq, 0.0f};
    }
    plan.fft.inversePacked(cepSpec_.data(), cepTime_.data());

    const double invN = 1.0 / static_cast<double>(win);
    const double r0 = std::max(0.0, static_cast<double>(cepTime_[0]) * invN);
    if (r0 <= 1e-14) {
        frame.lar.fill(0.0f);
        std::fill_n(frame.lpcResp.begin(), bins, Complex{1.0f, 0.0f});
        return;
    }

    // Slight lag windowing + white-noise regularization guarantees positive-definite Toeplitz matrix.
    lpcR_[0] = r0 * 1.0008 + 1e-10;
    for (int32_t lag = 1; lag <= pMax; ++lag) {
        const double x = static_cast<double>(lag) / (0.65 * static_cast<double>(win));
        const double lagWin = std::exp(-0.5 * x * x);
        lpcR_[static_cast<size_t>(lag)] = static_cast<double>(cepTime_[static_cast<size_t>(lag)]) * invN * lagWin;
    }

    // Levinson-Durbin recursion -> guaranteed stable PARCOR reflection coefficients k[1..P].
    double err = lpcR_[0];
    lpcA_[0] = 1.0;
    frame.lar.fill(0.0f);
    for (int32_t p = 1; p <= pMax; ++p) {
        double acc = lpcR_[static_cast<size_t>(p)];
        for (int32_t j = 1; j < p; ++j) { acc += lpcA_[static_cast<size_t>(j)] * lpcR_[static_cast<size_t>(p - j)]; }
        const double k = std::clamp(-acc / std::max(err, 1e-14), -kMaxParcor, kMaxParcor);
        lpcK_[static_cast<size_t>(p)] = k;
        frame.lar[static_cast<size_t>(p)] = static_cast<float>(std::log((1.0 + k) / (1.0 - k)));
        for (int32_t j = 1; j < p; ++j) {
            lpcTmp_[static_cast<size_t>(j)] = lpcA_[static_cast<size_t>(j)] + k * lpcA_[static_cast<size_t>(p - j)];
        }
        for (int32_t j = 1; j < p; ++j) lpcA_[static_cast<size_t>(j)] = lpcTmp_[static_cast<size_t>(j)];
        lpcA_[static_cast<size_t>(p)] = k;
        err *= (1.0 - k * k);
        if (err <= 1e-14) {
            for (int32_t q = p + 1; q <= pMax; ++q) lpcA_[static_cast<size_t>(q)] = 0.0;
            break;
        }
    }

    // Evaluate A(e^jw) via single zero-padded FFT for fast exact whitening.
    std::fill_n(cepTime_.begin(), win, 0.0f);
    for (int32_t p = 0; p <= pMax; ++p)
        cepTime_[static_cast<size_t>(p)] = static_cast<float>(lpcA_[static_cast<size_t>(p)]);
    plan.fft.forwardPacked(cepTime_.data(), frame.lpcResp.data());
}

void FusionMorphDsp::synthesizeLattice(const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    auto& plan = plans_[planIndex_];
    const auto win = static_cast<size_t>(activeWin_);
    const auto bins = win / 2;
    const int32_t pMax = std::clamp(std::min(carrier.lpcOrder, guide.lpcOrder), 4, kMaxLpcOrder);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float gamma = std::clamp(ctl.gamma, 0.0f, 1.0f);

    // Log-Area-Ratio geodesic interpolation: mathematically guaranteed strictly minimum-phase (all poles |z| < 1).
    // Bias tube geometry toward guide through the interior so U (A->B) and V (B->A) sound distinctly different.
    const float guideWeight = std::pow(1.0f - m, 0.72f);

    // Step-up recursion from morphed PARCOR coefficients -> morphed vocal-tract polynomial A_m(z).
    lpcA_[0] = 1.0;
    for (int32_t p = 1; p <= pMax; ++p) {
        const double lar = static_cast<double>(guideWeight * guide.lar[static_cast<size_t>(p)] +
                                               (1.0f - guideWeight) * carrier.lar[static_cast<size_t>(p)]);
        const double k = std::clamp(std::tanh(0.5 * lar), -kMaxParcor, kMaxParcor);
        for (int32_t j = 1; j < p; ++j) {
            lpcTmp_[static_cast<size_t>(j)] = lpcA_[static_cast<size_t>(j)] + k * lpcA_[static_cast<size_t>(p - j)];
        }
        for (int32_t j = 1; j < p; ++j) lpcA_[static_cast<size_t>(j)] = lpcTmp_[static_cast<size_t>(j)];
        lpcA_[static_cast<size_t>(p)] = k;
    }

    // Gamma pole-radius shaping: lower Gamma sharpens vocal-tract pole Q (liquid neuro/talking-bass squelch).
    const double rho = 0.996 - 0.055 * static_cast<double>(gamma);
    std::fill_n(cepTime_.begin(), win, 0.0f);
    cepTime_[0] = 1.0f;
    double rhoPow = 1.0;
    for (int32_t p = 1; p <= pMax; ++p) {
        rhoPow *= rho;
        cepTime_[static_cast<size_t>(p)] = static_cast<float>(lpcA_[static_cast<size_t>(p)] * rhoPow);
    }
    plan.fft.forwardPacked(cepTime_.data(), lpcRespMix_.data());

    // Minimum-phase cross-synthesis: whiten carrier by A_C(e^jw), then resonate through 1 / A_m(e^jw).
    const float carrierLevel = std::sqrt(carrier.energy);
    const float floor = carrierLevel * 0.0007f + kFloor;
    const float binHz = static_cast<float>(sr_ / activeWin_);
    const float sibArch = std::sin(nota::math::pi<float> * m);

    for (size_t k = 1; k < bins; ++k) {
        const Complex aCar = carrier.lpcResp[k];
        const Complex aMix = lpcRespMix_[k];
        const float denomMag = std::abs(aMix);
        // Safe pole ceiling prevents narrow self-oscillating spikes on pure sine inputs.
        const Complex invMix = denomMag > 0.035f ? (std::conj(aMix) / (denomMag * denomMag))
                                                 : (std::conj(aMix) / (std::max(denomMag, kFloor) * 0.035f));
        Complex transfer = aCar * invMix;
        const float tMag = std::abs(transfer);
        if (tMag > 14.0f) transfer *= (14.0f / tMag);

        // Preserve unvoiced high-frequency consonants smoothly alongside the resonant vocal tract.
        const float hz = static_cast<float>(k) * binHz;
        const float sibilant =
            (1.0f - guide.tonality[k]) * std::clamp((hz - 2400.0f) / 3000.0f, 0.0f, 1.0f) * sibArch * 0.55f;
        const float sibGain = sibilant * (guide.gammaEnv[k] / (guide.envelope[k] + floor));

        for (size_t ch = 0; ch < 2; ++ch) {
            hybrid_[ch][k] = carrier.bins[ch][k] * transfer + guide.bins[ch][k] * sibGain;
        }
    }
}

void FusionMorphDsp::synthesizeFracture(
    size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& pos = plans_[planIndex_].erbPosition;
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float detail = std::clamp(ctl.detail, 0.0f, 1.0f);
    const float gamma = std::clamp(ctl.gamma, 0.0f, 1.0f);
    const auto atomCount = std::min<size_t>(static_cast<size_t>(8 + std::lround(88.0f * detail)), kMaxAtoms);

    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = std::max(carrierLevel, guideLevel) * 0.0006f + kFloor;
    const float hopSec = static_cast<float>(activeHop_ / sr_);

    // Low Gamma -> longer micro-freeze holds & lower trigger threshold (dense cybernetic glitch).
    const float holdDecay = std::exp(-hopSec / (0.035f + 0.345f * (1.0f - gamma)));
    const float fluxThresh = 0.14f + 0.36f * gamma;
    const float arch = std::sin(nota::math::pi<float> * m);
    const float guideExp = std::pow(1.0f - m, 0.72f);

    auto& hold = freezeHold_[direction];
    auto& fSpec = freezeSpec_[direction];
    auto& fFreq = freezeFreq_[direction];

    // Update per-atom latch state driven by guide's spectral flux.
    std::array<bool, kMaxAtoms> latched{};
    for (size_t a = 0; a < atomCount; ++a) {
        if (guide.atomFlux[a] > fluxThresh && carrier.atomEnergy[a] > floor) {
            hold[a] = 1.0f;
            latched[a] = true;
        } else {
            hold[a] *= holdDecay;
        }
    }

    // Advance frozen bins cleanly at their exact latched instantaneous frequency (liquid crystal, no hop buzz).
    const float phaseStepScale = nota::math::halfPi<float>; // 2*pi * (N/4) / N = pi/2 per bin
    for (size_t k = 1; k < bins; ++k) {
        const auto a = std::min(atomCount - 1, static_cast<size_t>(pos[k] * static_cast<float>(atomCount)));
        if (latched[a]) {
            fSpec[0][k] = carrier.bins[0][k];
            fSpec[1][k] = carrier.bins[1][k];
            fFreq[k] = carrier.instFreq[k];
        } else if (hold[a] > 0.005f) {
            const Complex rot = std::polar(1.0f, phaseStepScale * fFreq[k]);
            fSpec[0][k] *= rot;
            fSpec[1][k] *= rot;
        }

        const float eG = std::max(guide.gammaEnv[k], floor);
        const float eC = std::max(carrier.gammaEnv[k], floor);
        const float targetEnv = std::pow(eG, guideExp) * std::pow(eC, 1.0f - guideExp);

        // Deterministic perceptual atom routing modulated by Morph & energy contrast.
        const uint32_t hash = static_cast<uint32_t>((a * 2654435761u + direction * 1013904223u) >> 24) & 3u;
        const float freezeMix =
            std::clamp(hold[a] * arch * (hash == 0 ? 1.0f : (hash == 1 ? 0.75f : 0.35f)), 0.0f, 0.95f);
        const float guidePunch = (hash == 2 ? (1.0f - m) * 0.75f : 0.0f) +
                                 smoothStep((guide.atomFlux[a] - 0.35f) / 0.4f) * (1.0f - m) * 0.55f;

        const float frozenMag = std::sqrt(std::norm(fSpec[0][k]) + std::norm(fSpec[1][k])) + floor;
        const float carGain = std::clamp(targetEnv / (carrier.envelope[k] + floor), 0.05f, 12.0f);
        const float frzGain = std::clamp(targetEnv / frozenMag, 0.05f, 10.0f);
        const float guiGain = std::clamp(targetEnv / (guide.envelope[k] + floor), 0.05f, 8.0f);

        for (size_t ch = 0; ch < 2; ++ch) {
            const Complex liveVal = carrier.bins[ch][k] * carGain;
            const Complex frzVal = fSpec[ch][k] * frzGain;
            const Complex shard = liveVal * (1.0f - freezeMix) + frzVal * freezeMix;
            hybrid_[ch][k] = shard * (1.0f - std::min(0.85f, guidePunch)) + guide.bins[ch][k] * (guiGain * guidePunch);
        }
    }
}

} // namespace nota::devices::fusion
