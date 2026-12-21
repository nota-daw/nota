// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionShapeBank — zero-latency 16/32/48-band complex 2-stage Gammatone analytic bank with control-rate log gains.

#include "FusionMorphPath.h"
#include "effects/fusion/FusionParams.h"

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
float smoothStep(float value) noexcept {
    const float t = std::clamp(value, 0.0f, 1.0f);
    return t * t * (3.0f - 2.0f * t);
}
} // namespace

void FusionSharedState::prepareShapeBank() noexcept {
    constexpr std::array<int32_t, 3> kCounts{16, 32, 48};
    const double nyqLimit = 0.44 * sr;

    for (size_t r = 0; r < 3; ++r) {
        auto& cfg = shapeConfigs[r];
        cfg.count = kCounts[r];
        const double maxHz = std::min(18000.0, nyqLimit);
        const double octaves = std::log2(maxHz / 42.0);
        cfg.semitonesPerBand = static_cast<float>(12.0 * octaves / static_cast<double>(cfg.count - 1));
        const double ratio = std::pow(maxHz / 42.0, 1.0 / static_cast<double>(cfg.count - 1));
        const double bwScale = (ratio - 1.0) * 0.62; // ERB-matched overlap for flat discrete reconstruction

        std::array<double, kMaxShapeBands> omegas{};
        for (int32_t b = 0; b < cfg.count; ++b) {
            const double t = static_cast<double>(b) / static_cast<double>(cfg.count - 1);
            const double fc = 42.0 * std::pow(maxHz / 42.0, t);
            const double w = nota::math::tau<double> * fc / sr;
            const double bwHz = std::max(18.0, fc * bwScale);
            const double poleR = std::clamp(std::exp(-nota::math::pi<double> * bwHz / sr), 0.35, 0.996);
            omegas[static_cast<size_t>(b)] = w;
            cfg.pole[static_cast<size_t>(b)] = {
                static_cast<float>(poleR * std::cos(w)), static_cast<float>(poleR * std::sin(w))};
            cfg.drive[static_cast<size_t>(b)] = static_cast<float>(1.0 - poleR);
        }

        // Exact discrete-time (z-domain unit circle e^{jw}) complex magnitude + phase calibration!
        // Real-input projection of analytic sum has factor 0.5:
        // T(w) = 0.5 * sum_j [ c_j * H_j(e^{jw}) + conj(c_j) * H_j(e^{-jw}) ].
        // Solve iteratively so T(w_i) = 1 + 0j at every band center (0 dB magnitude & 0 deg phase).
        std::array<std::complex<double>, kMaxShapeBands> cal{};
        for (int32_t i = 0; i < cfg.count; ++i) cal[static_cast<size_t>(i)] = {2.0, 0.0};

        std::array<std::array<std::complex<double>, kMaxShapeBands>, kMaxShapeBands> hPos{};
        std::array<std::array<std::complex<double>, kMaxShapeBands>, kMaxShapeBands> hNeg{};
        for (int32_t i = 0; i < cfg.count; ++i) {
            const std::complex<double> ePos = std::polar(1.0, -omegas[static_cast<size_t>(i)]);
            const std::complex<double> eNeg = std::polar(1.0, omegas[static_cast<size_t>(i)]);
            for (int32_t j = 0; j < cfg.count; ++j) {
                const std::complex<double> pj{static_cast<double>(cfg.pole[static_cast<size_t>(j)].real()),
                    static_cast<double>(cfg.pole[static_cast<size_t>(j)].imag())};
                const double dj = static_cast<double>(cfg.drive[static_cast<size_t>(j)]);
                const std::complex<double> p1 = dj / (std::complex<double>{1.0, 0.0} - pj * ePos);
                const std::complex<double> n1 = dj / (std::complex<double>{1.0, 0.0} - pj * eNeg);
                hPos[static_cast<size_t>(i)][static_cast<size_t>(j)] = p1 * p1;
                hNeg[static_cast<size_t>(i)][static_cast<size_t>(j)] = n1 * n1;
            }
        }
        for (int iter = 0; iter < 36; ++iter) {
            std::array<std::complex<double>, kMaxShapeBands> next = cal;
            for (int32_t i = 0; i < cfg.count; ++i) {
                const auto ui = static_cast<size_t>(i);
                std::complex<double> resp{0.0, 0.0};
                for (int32_t j = 0; j < cfg.count; ++j) {
                    const auto uj = static_cast<size_t>(j);
                    resp += 0.5 * (cal[uj] * hPos[ui][uj] + std::conj(cal[uj]) * hNeg[ui][uj]);
                }
                const std::complex<double> err = std::complex<double>{1.0, 0.0} - resp;
                next[ui] = cal[ui] + 0.45 * err;
                const double mCal = std::abs(next[ui]);
                if (mCal > 4.5) next[ui] *= (4.5 / mCal);
            }
            cal = next;
        }
        for (int32_t i = 0; i < cfg.count; ++i) {
            const auto ui = static_cast<size_t>(i);
            const double mag = std::max(0.1, std::abs(cal[ui]));
            cfg.normGain[ui] = static_cast<float>(mag);
            cfg.phaseCal[ui] = {static_cast<float>(cal[ui].real() / mag), static_cast<float>(cal[ui].imag() / mag)};
        }
    }
}

void FusionMorphPath::applyShapeResolution(int32_t res) noexcept {
    const auto idx = static_cast<size_t>(std::clamp(res, 0, 2));
    const auto& cfg = s_->shapeConfigs[idx];
    shapeBandCount_ = cfg.count;
    shapeSemitonesPerBand_ = cfg.semitonesPerBand;
    shapeBandGain_ = cfg.normGain;
    shapePhaseCal_ = cfg.phaseCal;
    for (size_t ch = 0; ch < 2; ++ch) {
        for (int32_t b = 0; b < cfg.count; ++b) {
            const auto bi = static_cast<size_t>(b);
            shapeBands_[ch][bi].pole = cfg.pole[bi];
            shapeBands_[ch][bi].drive = cfg.drive[bi];
        }
    }
}

void FusionMorphPath::resetShapeBank() noexcept {
    for (size_t ch = 0; ch < 2; ++ch) {
        for (size_t b = 0; b < kMaxShapeBands; ++b) {
            auto& band = shapeBands_[ch][b];
            band.zA1 = band.zA2 = band.zB1 = band.zB2 = {};
            band.fastA = band.slowA = band.fastB = band.slowB = 0.0f;
            band.curGainU = band.curGainV = 1.0f;
            band.stepGainU = band.stepGainV = 0.0f;
        }
    }
    shapeCtrlCounter_ = {0, 0};
}

void FusionMorphPath::processShapeSample(
    int32_t ch, float a, float b, const MorphControls& ctl, bool writePreview, float& u, float& v) noexcept {
    const auto ci = static_cast<size_t>(ch);
    auto& bands = shapeBands_[ci];
    const auto count = static_cast<size_t>(shapeBandCount_);
    const auto [fastAtk, fastRel, slowPole] = shapePoles_;
    const bool smoothMode = (ctl.algo == AlgoShapeSmooth);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);

    // 1. Per-sample 2-stage complex Gammatone analytic filtering + strictly ripple-free |z| envelope tracking.
    std::array<Complex, kMaxShapeBands> zCalA{}, zCalB{};
    for (size_t bi = 0; bi < count; ++bi) {
        auto& st = bands[bi];
        const float d = st.drive;
        st.zA1 = st.zA1 * st.pole + Complex{d * a, 0.0f};
        st.zA2 = st.zA2 * st.pole + st.zA1 * d;
        st.zB1 = st.zB1 * st.pole + Complex{d * b, 0.0f};
        st.zB2 = st.zB2 * st.pole + st.zB1 * d;

        zCalA[bi] = st.zA2 * shapePhaseCal_[bi];
        zCalB[bi] = st.zB2 * shapePhaseCal_[bi];

        // Truly analytic envelope: |z| = sqrt(Re^2 + Im^2) has zero 2*fc rectifier ripple at every passband frequency!
        const float aa = std::sqrt(std::norm(st.zA2));
        const float ab = std::sqrt(std::norm(st.zB2));
        st.fastA = aa > st.fastA ? aa + fastAtk * (st.fastA - aa) : aa + fastRel * (st.fastA - aa);
        st.fastB = ab > st.fastB ? ab + fastAtk * (st.fastB - ab) : ab + fastRel * (st.fastB - ab);
        st.slowA = aa + slowPole * (st.slowA - aa);
        st.slowB = ab + slowPole * (st.slowB - ab);
    }

    // 2. Control-rate log-domain gain synthesis (every 8 samples with linear per-sample ramp -> zero per-sample pow!).
    constexpr uint32_t kCtrlStep = 8u;
    if ((shapeCtrlCounter_[ci] & (kCtrlStep - 1u)) == 0u) {
        // Taper shaping smoothly to neutral at pad edges so corner convergence is continuous without jumps.
        const float edgeTaper = smoothStep(std::min(m, 1.0f - m) / 0.10f);
        // Gamma 0 -> 0.25 (OTT lift), 0.5 -> ~1.0 (undiluted vocoder formants), 1.0 -> 1.70 (deep robotic talkbox).
        const float gammaExp = std::lerp(1.0f, 0.25f + 1.45f * std::clamp(ctl.gamma, 0.0f, 1.0f), edgeTaper);
        const float crestAmt = ctl.crest * (smoothMode ? 0.65f : 1.65f) * edgeTaper;
        const float guideExp = envelopeGuideStage(m);
        constexpr float kFl = 0.00018f;

        std::array<float, kMaxShapeBands> envA{}, envB{};
        float sumEnvA = 0.0f;
        float sumEnvB = 0.0f;
        float maxEnvA = 0.0f;
        float maxEnvB = 0.0f;
        for (size_t bi = 0; bi < count; ++bi) {
            const auto& st = bands[bi];
            const auto accent = [crestAmt](float fast, float slow) {
                const float crest = std::clamp(fast / (slow + 1e-5f) - 1.15f, 0.0f, 3.0f);
                return fast * (1.0f + crestAmt * crest);
            };
            envA[bi] = accent(st.fastA, st.slowA);
            envB[bi] = accent(st.fastB, st.slowB);
            sumEnvA += envA[bi];
            sumEnvB += envB[bi];
            maxEnvA = std::max(maxEnvA, st.fastA);
            maxEnvB = std::max(maxEnvB, st.fastB);
        }

        if (smoothMode) {
            std::array<float, kMaxShapeBands> smA = envA;
            std::array<float, kMaxShapeBands> smB = envB;
            for (size_t bi = 1; bi + 1 < count; ++bi) {
                envA[bi] = 0.15f * smA[bi - 1] + 0.70f * smA[bi] + 0.15f * smA[bi + 1];
                envB[bi] = 0.15f * smB[bi - 1] + 0.70f * smB[bi] + 0.15f * smB[bi + 1];
            }
        }

        const float bandShift = ctl.formantOn ? (-ctl.formantSemitones / shapeSemitonesPerBand_) : 0.0f;
        auto sampleEnv = [&](const std::array<float, kMaxShapeBands>& env, size_t idx) -> float {
            const float pos = std::clamp(static_cast<float>(idx) + bandShift, 0.0f, static_cast<float>(count - 1));
            const auto i0 = static_cast<size_t>(pos);
            const size_t i1 = std::min(count - 1, i0 + 1);
            return std::lerp(env[i0], env[i1], pos - static_cast<float>(i0));
        };

        const float logAvgA = std::log(sumEnvA / static_cast<float>(count) + 1e-5f);
        const float logAvgB = std::log(sumEnvB / static_cast<float>(count) + 1e-5f);
        constexpr float kInvStep = 1.0f / static_cast<float>(kCtrlStep);

        const float regA = std::max(kFl, 0.22f * maxEnvA);
        const float regB = std::max(kFl, 0.22f * maxEnvB);
        for (size_t bi = 0; bi < count; ++bi) {
            const float eA = sampleEnv(envA, bi);
            const float eB = sampleEnv(envB, bi);
            // Log-domain Gamma + geodesic morph (one log + exp per band every 8 samples).
            const float logGA = logAvgA + gammaExp * std::max(-6.9f, std::log(eA + 1e-6f) - logAvgA);
            const float logGB = logAvgB + gammaExp * std::max(-6.9f, std::log(eB + 1e-6f) - logAvgB);
            const float targetU = std::exp(guideExp * logGA + (1.0f - guideExp) * logGB);
            const float targetV = std::exp(guideExp * logGB + (1.0f - guideExp) * logGA);

            const float rawU = std::min((targetU + regB) / (bands[bi].fastB + regB), 3.5f);
            const float rawV = std::min((targetV + regA) / (bands[bi].fastA + regA), 3.5f);
            const float nextU = std::lerp(1.0f, rawU, edgeTaper);
            const float nextV = std::lerp(1.0f, rawV, edgeTaper);
            bands[bi].stepGainU = (nextU - bands[bi].curGainU) * kInvStep;
            bands[bi].stepGainV = (nextV - bands[bi].curGainV) * kInvStep;

            if (writePreview && ch == 0) {
                const size_t cIdx = (bi * s_->contourPreview.size()) / count;
                if (cIdx < s_->contourPreview.size()) {
                    s_->contourPreview[cIdx].store(std::clamp((eA + eB) * 2.5f, 0.0f, 1.0f), std::memory_order_relaxed);
                }
            }
        }
    }
    ++shapeCtrlCounter_[ci];

    // 3. Reconstruct wet shaped carriers with stateless analytic-norm guard (zero warm-up lag, zero 2*f ripple)
    // and zero-notch difference corner blend (SC-003, SC-010, SC-014).
    const float carrierBlend = carrierStage(m);
    Complex zBankA{}, zBankB{}, zWetU{}, zWetV{};
    for (size_t bi = 0; bi < count; ++bi) {
        auto& st = bands[bi];
        st.curGainU += st.stepGainU;
        st.curGainV += st.stepGainV;
        const float w = shapeBandGain_[bi];
        zBankA += zCalA[bi] * w;
        zBankB += zCalB[bi] * w;
        zWetU += zCalB[bi] * (w * st.curGainU);
        zWetV += zCalA[bi] * (w * st.curGainV);
    }

    const float refMag = std::max(std::abs(zBankA), std::abs(zBankB));
    const float uMag = std::abs(zWetU);
    const float vMag = std::abs(zWetV);
    const float arch = std::sin(nota::math::pi<float> * m);
    const float dirArch = std::sin(nota::math::pi<float> * std::clamp(ctl.direction, 0.0f, 1.0f));
    const float edgeTaperNow = smoothStep(std::min(m, 1.0f - m) / 0.10f);
    const float ceilingMag = refMag * (1.0f - 0.14f * arch - 0.16f * dirArch * arch);
    const float scaleU =
        (uMag > ceilingMag && refMag > 1e-5f) ? std::lerp(1.0f, ceilingMag / uMag, edgeTaperNow) : 1.0f;
    const float scaleV =
        (vMag > ceilingMag && refMag > 1e-5f) ? std::lerp(1.0f, ceilingMag / vMag, edgeTaperNow) : 1.0f;

    const float bankA = zBankA.real();
    const float bankB = zBankB.real();
    const float wetU = zWetU.real() * scaleU;
    const float wetV = zWetV.real() * scaleV;

    constexpr float kEdge = 0.02f;
    const float depth = smoothStep(std::min(m, 1.0f - m) / kEdge);
    if (m < 0.5f) {
        const float w = depth * carrierBlend;
        u = a * (1.0f - w) + wetU * w;
        v = b * (1.0f - w) + wetV * w;
    } else {
        const float toEnd = smoothStep((m - 0.85f) / 0.08f);
        u = b + depth * (wetU - bankB) - depth * (1.0f - toEnd) * (b - bankB);
        v = a + depth * (wetV - bankA) - depth * (1.0f - toEnd) * (a - bankA);
    }
}

} // namespace nota::devices::fusion
