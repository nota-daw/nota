// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionBanks — zero-latency 32-band cascaded analytic TPT SVF bank (Shape) & 48-mode exact-pitch bank (Resonate).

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

void FusionMorphDsp::FastSvf::setParams(float fc, float q, double sr) noexcept {
    const float nyq = static_cast<float>(sr * 0.495);
    const float clampedFc = std::clamp(fc, 10.0f, nyq);
    const double g = std::tan(nota::math::pi<double> * static_cast<double>(clampedFc) / sr);
    const double kd = 1.0 / static_cast<double>(std::max(0.25f, q));
    const double a1d = 1.0 / (1.0 + g * (g + kd));
    k = static_cast<float>(kd);
    a1 = static_cast<float>(a1d);
    a2 = static_cast<float>(g * a1d);
    a3 = static_cast<float>(g * g * a1d);
}

void FusionMorphDsp::prepareShapeBank() noexcept {
    constexpr float kQ = 3.0f;
    constexpr float kBandK = 1.0f / kQ;
    const float nyqLimit = static_cast<float>(0.45 * sr_);

    std::array<float, kShapeBands> freqs{};
    for (int32_t b = 0; b < kShapeBands; ++b) {
        const double t = static_cast<double>(b) / static_cast<double>(kShapeBands - 1);
        const float fc = std::min(nyqLimit, static_cast<float>(42.0 * std::pow(18000.0 / 42.0, t)));
        freqs[static_cast<size_t>(b)] = fc;
        for (size_t ch = 0; ch < 2; ++ch) {
            const auto bi = static_cast<size_t>(b);
            shape_[ch].svfA1[bi].setParams(fc, kQ, sr_);
            shape_[ch].svfA2[bi].setParams(fc, kQ, sr_);
            shape_[ch].svfB1[bi].setParams(fc, kQ, sr_);
            shape_[ch].svfB2[bi].setParams(fc, kQ, sr_);
        }
    }

    // Analytically normalize the 32 cascaded 4th-order bandpass bands (alternating polarity)
    // so the unmodulated bank reconstructs flat across 42 Hz .. 18 kHz with zero magic constants.
    for (int32_t i = 0; i < kShapeBands; ++i) {
        const double wi = static_cast<double>(freqs[static_cast<size_t>(i)]);
        std::complex<double> sum{0.0, 0.0};
        for (int32_t j = 0; j < kShapeBands; ++j) {
            const double r = wi / static_cast<double>(freqs[static_cast<size_t>(j)]);
            const std::complex<double> num{0.0, static_cast<double>(kBandK) * r};
            const std::complex<double> den{1.0 - r * r, static_cast<double>(kBandK) * r};
            const auto h1 = num / den;
            const auto h2 = h1 * h1; // 2-stage cascaded BP
            const double sign = (j & 1) ? -1.0 : 1.0;
            sum += sign * h2;
        }
        const float mag = static_cast<float>(std::max(0.35, std::abs(sum)));
        shapeBandGain_[static_cast<size_t>(i)] = ((i & 1) ? -1.0f : 1.0f) / mag;
    }
}

void FusionMorphDsp::resetBanks() noexcept {
    for (size_t ch = 0; ch < 2; ++ch) {
        for (size_t b = 0; b < kShapeBands; ++b) {
            shape_[ch].svfA1[b].reset();
            shape_[ch].svfA2[b].reset();
            shape_[ch].svfB1[b].reset();
            shape_[ch].svfB2[b].reset();
            shape_[ch].fastA[b] = shape_[ch].slowA[b] = 0.0f;
            shape_[ch].fastB[b] = shape_[ch].slowB[b] = 0.0f;
        }
    }
    for (size_t d = 0; d < 2; ++d) {
        for (size_t p = 0; p < kModalCount; ++p) {
            auto& v = modalBank_[d][p];
            v.freqHz = v.targetFreqHz = 110.0f + static_cast<float>(p) * 80.0f;
            v.gain = v.targetGain = 0.0f;
            v.pole = {0.99f, 0.0f};
            v.drive = 0.01f;
            v.zL = v.zR = {};
        }
    }
    modalDense_.fill(0.0f);
    modalCtrlCounter_ = 0;
}

void FusionMorphDsp::processShapeSample(
    int32_t ch, float a, float b, const MorphControls& ctl, float& u, float& v) noexcept {
    auto& sc = shape_[static_cast<size_t>(ch)];
    const auto [fastAtk, fastRel, slowPole] = shapePoles_;
    const bool smoothMode = (ctl.algo == AlgoShapeSmooth);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float gammaExp = 0.30f + 0.85f * std::clamp(ctl.gamma, 0.0f, 1.0f);
    const float crestAmt = ctl.crest * (smoothMode ? 0.65f : 1.65f);

    std::array<float, kShapeBands> bpA{};
    std::array<float, kShapeBands> bpB{};
    std::array<float, kShapeBands> envA{};
    std::array<float, kShapeBands> envB{};
    float sumEnvA = 0.0f;
    float sumEnvB = 0.0f;

    for (size_t bi = 0; bi < kShapeBands; ++bi) {
        const float k = sc.svfA1[bi].k;
        const float a1 = k * sc.svfA1[bi].processBp(a);
        const float b1 = k * sc.svfB1[bi].processBp(b);
        float lpA = 0.0f, b2A = 0.0f, hpA = 0.0f;
        float lpB = 0.0f, b2B = 0.0f, hpB = 0.0f;
        sc.svfA2[bi].processAll(a1, lpA, b2A, hpA);
        sc.svfB2[bi].processAll(b1, lpB, b2B, hpB);

        const float xa = k * b2A;
        const float xb = k * b2B;
        const float qa = 0.5f * k * (hpA - lpA);
        const float qb = 0.5f * k * (hpB - lpB);
        bpA[bi] = xa;
        bpB[bi] = xb;

        // Zero-latency, ripple-free analytic quadrature envelope sqrt(bp^2 + quad^2).
        const float aa = std::sqrt(xa * xa + qa * qa);
        const float ab = std::sqrt(xb * xb + qb * qb);
        sc.fastA[bi] = aa > sc.fastA[bi] ? aa + fastAtk * (sc.fastA[bi] - aa) : aa + fastRel * (sc.fastA[bi] - aa);
        sc.fastB[bi] = ab > sc.fastB[bi] ? ab + fastAtk * (sc.fastB[bi] - ab) : ab + fastRel * (sc.fastB[bi] - ab);
        sc.slowA[bi] = aa + slowPole * (sc.slowA[bi] - aa);
        sc.slowB[bi] = ab + slowPole * (sc.slowB[bi] - ab);

        const auto accent = [crestAmt](float fast, float slow) {
            const float crest = std::clamp(fast / (slow + 1e-5f) - 1.15f, 0.0f, 3.0f);
            return fast * (1.0f + crestAmt * crest);
        };
        envA[bi] = accent(sc.fastA[bi], sc.slowA[bi]);
        envB[bi] = accent(sc.fastB[bi], sc.slowB[bi]);
        sumEnvA += envA[bi];
        sumEnvB += envB[bi];
    }

    // Shape Smooth adds slight 3-tap inter-band envelope diffusion for creamy vocal/pad fluidity.
    if (smoothMode) {
        std::array<float, kShapeBands> smA = envA;
        std::array<float, kShapeBands> smB = envB;
        for (size_t bi = 1; bi + 1 < kShapeBands; ++bi) {
            envA[bi] = 0.15f * smA[bi - 1] + 0.70f * smA[bi] + 0.15f * smA[bi + 1];
            envB[bi] = 0.15f * smB[bi - 1] + 0.70f * smB[bi] + 0.15f * smB[bi + 1];
        }
    }

    // Band spacing across 42..18000 Hz (31 intervals = 8.745 octaves = 3.385 semitones/band).
    const float bandShift = ctl.formantOn ? (-ctl.formantSemitones / 3.385f) : 0.0f;
    auto sampleEnv = [&](const std::array<float, kShapeBands>& env, int32_t idx) -> float {
        const float pos = std::clamp(static_cast<float>(idx) + bandShift, 0.0f, static_cast<float>(kShapeBands - 1));
        const auto i0 = static_cast<size_t>(pos);
        const size_t i1 = std::min<size_t>(kShapeBands - 1, i0 + 1);
        return std::lerp(env[i0], env[i1], pos - static_cast<float>(i0));
    };

    const float avgA = sumEnvA / static_cast<float>(kShapeBands) + 1e-5f;
    const float avgB = sumEnvB / static_cast<float>(kShapeBands) + 1e-5f;
    const float guideExp = std::pow(1.0f - m, 0.75f);
    const float fl = 0.00015f;

    float sumU = 0.0f;
    float sumV = 0.0f;
    for (int32_t i = 0; i < kShapeBands; ++i) {
        const auto bi = static_cast<size_t>(i);
        const float eA = sampleEnv(envA, i);
        const float eB = sampleEnv(envB, i);
        // Gamma-compressed normalized band envelopes.
        const float gA = avgA * std::pow(std::max(eA / avgA, 1e-3f), gammaExp);
        const float gB = avgB * std::pow(std::max(eB / avgB, 1e-3f), gammaExp);

        // Continuous log-geodesic imprinting across m in [0, 1].
        const float targetU = std::pow(gA + fl, guideExp) * std::pow(gB + fl, 1.0f - guideExp);
        const float targetV = std::pow(gB + fl, guideExp) * std::pow(gA + fl, 1.0f - guideExp);
        const float gainU = std::min(targetU / (sc.fastB[bi] + fl), 8.0f);
        const float gainV = std::min(targetV / (sc.fastA[bi] + fl), 8.0f);

        const float w = shapeBandGain_[bi];
        sumU += w * bpB[bi] * gainU;
        sumV += w * bpA[bi] * gainV;

        if (bandShift != 0.0f) {
            const auto delta = [](float shifted, float orig) {
                return std::clamp((shifted + 1e-5f) / (orig + 1e-5f), 0.2f, 5.0f) - 1.0f;
            };
            a += 0.35f * w * bpA[bi] * delta(eA, envA[bi]);
            b += 0.35f * w * bpB[bi] * delta(eB, envB[bi]);
        }
        if (ch == 0 && bi * 2 < contourPreview_.size()) {
            const float level = std::clamp((eA + eB) * 2.5f, 0.0f, 1.0f);
            contourPreview_[bi * 2].store(level, std::memory_order_relaxed);
            contourPreview_[bi * 2 + 1].store(level, std::memory_order_relaxed);
        }
    }

    // Narrow 8% edge taper keeps pure zero-latency imprinting across the pad interior and bit-exact corners.
    constexpr float kEdge = 0.08f;
    const float depth = smoothStep(std::min(m, 1.0f - m) / kEdge);
    const float dry = 1.0f - depth;
    // Scale slightly for coherent U + V equal-power addition at pad centre without clipping sweeps.
    const float wet = 0.68f * depth;
    u = dry * (m < 0.5f ? a : b) + wet * sumU;
    v = dry * (m < 0.5f ? b : a) + wet * sumV;
}

void FusionMorphDsp::updateModalTargets(const MorphControls& ctl) noexcept {
    const float binHz = static_cast<float>(sr_ / activeWin_);
    const float nyqSafe = static_cast<float>(0.44 * sr_);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float gammaExp = 0.30f + 0.85f * std::clamp(ctl.gamma, 0.0f, 1.0f);
    const float formantScale = ctl.formantOn ? std::exp2(ctl.formantSemitones / 12.0f) : 1.0f;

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

    auto assignBank = [&](size_t dir, const std::array<ModeCandidate, kModalCount>& guide, size_t nG,
                          const std::array<ModeCandidate, kModalCount>& carrier, size_t nC) {
        auto& bank = modalBank_[dir];
        const size_t active = std::max(nG, nC);
        float ampSum = 0.0f;
        float ampSqSum = 0.0f;
        for (size_t p = 0; p < kModalCount; ++p) {
            if (p >= active || active == 0) {
                bank[p].targetGain = 0.0f;
                continue;
            }
            const auto& g = guide[nG > 0 ? (p * nG / active) : 0];
            const auto& c = carrier[nC > 0 ? (p * nC / active) : 0];
            const float fG = nG > 0 ? g.freqHz : c.freqHz;
            const float fC = nC > 0 ? c.freqHz : g.freqHz;
            const float aG = nG > 0 ? g.amp : 0.0f;
            const float aC = nC > 0 ? c.amp : 0.0f;

            // Glide modal pitches smoothly across m; apply Formant Shift directly to resonator tuning.
            const float guideBias = std::pow(1.0f - m, 0.70f);
            const float freq = std::clamp((guideBias * fG + (1.0f - guideBias) * fC) * formantScale, 35.0f, nyqSafe);
            const float amp = guideBias * aG + (1.0f - guideBias) * aC;
            bank[p].targetFreqHz = freq;
            bank[p].targetGain = amp;
            ampSum += amp;
            ampSqSum += amp * amp;
        }
        // Blend L1 normalization (sparse tones) toward L2 energy normalization (rich/broadband modes).
        const float effModes = ampSqSum > 1e-10f ? (ampSum * ampSum / ampSqSum) : 0.0f;
        const float dense = std::clamp((effModes - 2.5f) / 6.0f, 0.0f, 1.0f);
        modalDense_[dir] = dense;
        const float l1Norm = ampSum > 1e-5f ? (0.90f / std::sqrt(ampSum * ampSum + 0.25f)) : 0.0f;
        const float l2Norm = ampSqSum > 1e-10f ? (1.15f / std::sqrt(ampSqSum + 0.08f)) : 0.0f;
        const float norm = std::lerp(l1Norm, l2Norm, dense);
        for (size_t p = 0; p < kModalCount; ++p) bank[p].targetGain *= norm;
    };

    assignBank(0, modesA, nA, modesB, nB);
    assignBank(1, modesB, nB, modesA, nA);

    for (size_t c = 0; c < contourPreview_.size(); ++c) {
        const size_t p = (c * kModalCount) / contourPreview_.size();
        contourPreview_[c].store(std::clamp(modalBank_[0][p].targetGain * 2.0f, 0.0f, 1.0f), std::memory_order_relaxed);
    }
}

void FusionMorphDsp::processResonateSample(float dAL, float dAR, float dBL, float dBR, const MorphControls& ctl,
    float& outU_L, float& outU_R, float& outV_L, float& outV_R) noexcept {
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float ring = std::clamp(ctl.ring, 0.0f, 1.0f);
    const float baseRt60 = 0.020f + 3.18f * ring * ring * ring; // 20 ms tight body -> 3.2 s crystal hall

    // Update modal poles every 8 samples so cos/sin/exp never bottleneck the audio thread.
    if ((modalCtrlCounter_ & 7u) == 0u) {
        const float ctrlRate = static_cast<float>(sr_ / 8.0);
        const float smoothPole = std::exp(-1.0f / (0.012f * ctrlRate));
        for (size_t d = 0; d < 2; ++d) {
            const float dense = modalDense_[d];
            const float driveExp = std::lerp(0.82f, 0.60f, dense);
            const float driveScale = std::lerp(1.65f, 1.95f, dense);
            for (size_t p = 0; p < kModalCount; ++p) {
                auto& v = modalBank_[d][p];
                v.freqHz = v.targetFreqHz + smoothPole * (v.freqHz - v.targetFreqHz);
                v.gain = v.targetGain + smoothPole * (v.gain - v.targetGain);
                // Natural frequency-dependent damping keeps high partials silky rather than shrill.
                const float hfDamp = 1.0f + std::pow(v.freqHz / 5500.0f, 1.2f);
                const float rt60 = std::max(0.012f, baseRt60 / hfDamp);
                const float r = std::clamp(std::exp(-6.907755f / (static_cast<float>(sr_) * rt60)), 0.85f, 0.99992f);
                const float theta = nota::math::tau<float> * v.freqHz / static_cast<float>(sr_);
                v.pole = {r * std::cos(theta), r * std::sin(theta)};
                v.drive = std::pow(std::max(1.0f - r, 1e-6f), driveExp) * v.gain * driveScale;
            }
        }
    }
    ++modalCtrlCounter_;

    // U (A->B): B excites A-biased resonators (smoothly cross-exciting near m->0); V reverses roles.
    const float excMix = 0.25f + 0.75f * m;
    const float excUL = std::lerp(dAL, dBL, excMix);
    const float excUR = std::lerp(dAR, dBR, excMix);
    const float excVL = std::lerp(dBL, dAL, excMix);
    const float excVR = std::lerp(dBR, dAR, excMix);

    float sumUL = 0.0f, sumUR = 0.0f, sumVL = 0.0f, sumVR = 0.0f;
    for (size_t p = 0; p < kModalCount; ++p) {
        auto& uM = modalBank_[0][p];
        uM.zL = uM.zL * uM.pole + Complex{excUL * uM.drive, 0.0f};
        uM.zR = uM.zR * uM.pole + Complex{excUR * uM.drive, 0.0f};
        sumUL += uM.zL.real();
        sumUR += uM.zR.real();

        auto& vM = modalBank_[1][p];
        vM.zL = vM.zL * vM.pole + Complex{excVL * vM.drive, 0.0f};
        vM.zR = vM.zR * vM.pole + Complex{excVR * vM.drive, 0.0f};
        sumVL += vM.zL.real();
        sumVR += vM.zR.real();
    }

    constexpr float kEdge = 0.08f;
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
    outU_L = dry * dryUL + depth * softCap(sumUL);
    outU_R = dry * dryUR + depth * softCap(sumUR);
    outV_L = dry * dryVL + depth * softCap(sumVL);
    outV_R = dry * dryVR + depth * softCap(sumVR);
}

} // namespace nota::devices::fusion
