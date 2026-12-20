// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionVoiceConvolve — Voice (F0 + Envelope Glide + Aperiodicity), Convolve (2N linear), Transplant (mag/phase).

#include "FusionMorphPath.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <complex>
#include <cstddef>
#include <cstdint>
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

// Deterministic unit-circle phase interpolation (handles silent and 180-deg opposed bins smoothly).
inline std::complex<float> interpUnitPhase(
    std::complex<float> zA, float magA, std::complex<float> zB, float magB, float wB) noexcept {
    const float t = std::clamp(wB, 0.0f, 1.0f);
    if (magA <= kFloor && magB <= kFloor) return {1.0f, 0.0f};
    if (magA <= kFloor) return zB / magB;
    if (magB <= kFloor) return zA / magA;
    const std::complex<float> uA = zA / magA;
    const std::complex<float> uB = zB / magB;
    const std::complex<float> rel = uB * std::conj(uA);
    float delta = std::arg(rel);
    if (rel.real() < -0.9995f && std::abs(rel.imag()) < 1e-3f) delta = nota::math::pi<float>;
    return uA * std::polar(1.0f, delta * t);
}
} // namespace

void FusionMorphPath::synthesizeVoice(
    size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    auto& hybrid = s_->hybrid;
    auto& glideEnv = s_->glideEnv;
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float pitchFollow = std::clamp(ctl.detail, 0.0f, 1.0f);
    const float breathCtl = std::clamp(ctl.gamma, 0.0f, 1.0f);
    const float floor = std::sqrt(std::max(carrier.energy, guide.energy)) * 0.0006f + kFloor;

    for (auto& channel : hybrid) std::fill_n(channel.begin(), bins, Complex{});

    // 1. Continuous 1D OT Envelope Glide moves vocal formants smoothly across m.
    computeEnvelopeGlide(guide, carrier, directionalWeight(m), 1.0f, glideEnv);

    const bool bothVoiced = guide.fundamental > 1.8f && carrier.fundamental > 1.8f;
    const float arch = std::sin(nota::math::pi<float> * m);
    const float maxBin = static_cast<float>(bins - 3);

    if (bothVoiced) {
        // 2. WORLD/STRAIGHT-class log-frequency F0 morph scaled by Pitch Follow (Detail).
        const float pitchT = std::lerp(smoothStep(m / 0.25f), m, pitchFollow);
        const float f0 = std::clamp(
            guide.fundamental * std::pow(carrier.fundamental / guide.fundamental, pitchT), 1.5f, maxBin * 0.4f);

        auto& phases = synthPhase_[direction];
        const float hopRad = nota::math::halfPi<float>;

        // Synthesize voiced harmonic series at morphed F0 via exact 5-bin sqrt-Hann kernel.
        const size_t maxOrder = std::min<size_t>(64, static_cast<size_t>(maxBin / f0));
        for (size_t h = 1; h <= maxOrder; ++h) {
            const float freq = static_cast<float>(h) * f0;
            if (freq >= maxBin) break;
            const auto kRef = std::clamp<size_t>(static_cast<size_t>(std::lround(freq)), 1, bins - 1);

            // Band-wise voiced/aperiodic split: higher Breath adds more stochastic whisper relative to harmonics.
            const float aperiodic = std::clamp(
                (1.0f - std::lerp(guide.tonality[kRef], carrier.tonality[kRef], m)) * (0.45f + 0.9f * breathCtl), 0.0f,
                0.92f);
            const float voicedAmp = glideEnv[kRef] * std::sqrt(std::max(0.05f, 1.0f - aperiodic));

            // Advance harmonic phase continuously by exact instantaneous harmonic frequency.
            phases[h] = std::remainder(phases[h] + hopRad * freq, nota::math::tau<float>);
            const Complex phasor = std::polar(voicedAmp, phases[h]);

            // Preserve stereo width and inter-channel phase of source voices across the harmonic partials.
            const Complex gLc = guide.bins[0][kRef];
            const Complex gRc = guide.bins[1][kRef];
            const Complex cLc = carrier.bins[0][kRef];
            const Complex cRc = carrier.bins[1][kRef];
            const float gLMag = std::abs(gLc);
            const float gRMag = std::abs(gRc);
            const float cLMag = std::abs(cLc);
            const float cRMag = std::abs(cRc);
            const float gL = gLMag / (guide.mag[kRef] + floor);
            const float gR = gRMag / (guide.mag[kRef] + floor);
            const float cL = cLMag / (carrier.mag[kRef] + floor);
            const float cR = cRMag / (carrier.mag[kRef] + floor);
            const float wL = std::lerp(gL, cL, m);
            const float wR = std::lerp(gR, cR, m);

            const float gPairW = std::min(gLMag, gRMag);
            const float cPairW = std::min(cLMag, cRMag);
            const Complex gRel = gPairW > floor ? unitPhase(gRc * std::conj(gLc)) : Complex{1.0f, 0.0f};
            const Complex cRel = cPairW > floor ? unitPhase(cRc * std::conj(cLc)) : Complex{1.0f, 0.0f};
            const float blendW = gPairW * (1.0f - m) + cPairW * m;
            Complex relR{1.0f, 0.0f};
            if (blendW > floor) {
                const float angG = std::atan2(gRel.imag(), gRel.real());
                const float angC = std::atan2(cRel.imag(), cRel.real());
                const float tRel = (cPairW * m) / blendW;
                const float delta = std::remainder(angC - angG, nota::math::tau<float>);
                relR = std::polar(1.0f, angG + tRel * delta);
            }

            splatWindowKernel(0, freq, phasor * wL);
            splatWindowKernel(1, freq, phasor * (wR * relR));
        }

        // 3. Add morphed aperiodic breath/consonant residual shaped by the glided formant contour.
        const float breathGain = (0.20f + 0.95f * breathCtl) * (0.35f + 0.65f * arch);
        for (size_t k = 1; k < bins; ++k) {
            const float aperiodic = 1.0f - std::lerp(guide.tonality[k], carrier.tonality[k], m);
            if (aperiodic <= 0.04f) continue;
            const float amp = glideEnv[k] * aperiodic * breathGain * 0.55f;
            for (size_t ch = 0; ch < 2; ++ch) {
                const Complex noiseDir = std::polar(1.0f, deterministicPhase(sample_ + direction * 31u, k, ch));
                const Complex srcDir = unitPhase(guide.bins[ch][k] * (1.0f - m) + carrier.bins[ch][k] * m);
                hybrid[ch][k] += unitPhase(srcDir * 0.45f + noiseDir * 0.55f) * amp;
            }
        }
    } else {
        // Unvoiced / chordal / percussive fallback: Envelope Glide + breath-weighted fine structure.
        const float phaseGuide = 1.0f - smoothStep(m / 0.30f);
        for (size_t k = 1; k < bins; ++k) {
            const float targetE = glideEnv[k];
            const float carGain = std::clamp(targetE / (carrier.envelope[k] + floor), 0.05f, 10.0f);
            const float guiGain = std::clamp(targetE / (guide.envelope[k] + floor), 0.05f, 10.0f);
            const float noiseMix = (1.0f - std::max(guide.tonality[k], carrier.tonality[k])) * breathCtl * arch * 0.55f;
            for (size_t ch = 0; ch < 2; ++ch) {
                const Complex base =
                    carrier.bins[ch][k] * (carGain * (1.0f - phaseGuide)) + guide.bins[ch][k] * (guiGain * phaseGuide);
                const Complex breath =
                    std::polar(targetE * 0.65f, deterministicPhase(sample_ + direction * 31u, k, ch));
                hybrid[ch][k] = base * (1.0f - noiseMix) + breath * noiseMix;
            }
        }
    }

    applyTransientPhaseReset(guide, carrier, m, 0.7f, hybrid);
}

void FusionMorphPath::synthesizeConvolve(
    size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    auto& plan = s_->plans[planIndex_];
    const auto win = static_cast<size_t>(activeWin_);
    const auto bins = win / 2;
    const size_t plan2Idx = std::min(planIndex_ + 1, FusionSharedState::kPlanCount - 1);
    auto& plan2x = s_->plans[plan2Idx];
    const auto win2 = static_cast<size_t>(FusionSharedState::kMinWindow << plan2Idx);
    const auto bins2 = win2 / 2;
    auto& timeScratch = s_->timeScratch;
    auto& timeScratch2 = s_->timeScratch2;
    auto& convSpecA = s_->convSpecA;
    auto& convSpecB = s_->convSpecB;
    auto& cepLog = s_->cepLog;
    auto& cepWork = s_->cepWork;
    auto& hybrid = s_->hybrid;

    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float smear = std::clamp(ctl.detail, 0.0f, 1.0f);
    const float tilt = std::clamp(ctl.gamma, 0.0f, 1.0f);
    const float arch = std::sin(nota::math::pi<float> * m);

    // Exponent balance controlled by Morph and Tilt (Gamma): 0 = guide-heavy, 1 = carrier-heavy.
    const float tiltBias = (tilt - 0.5f) * 0.55f * arch;
    const float alpha = std::clamp(1.0f - m - tiltBias, 0.0f, 1.0f);
    const float beta = 1.0f - alpha;
    const size_t smoothHalf = static_cast<size_t>(std::lround(smear * 8.0f));
    const float invWin = 1.0f / static_cast<float>(win);
    const float invWin2 = 1.0f / static_cast<float>(win2);
    const float floor = std::sqrt(std::max(carrier.energy, guide.energy)) * 0.0005f + kFloor;

    for (size_t ch = 0; ch < 2; ++ch) {
        // Recover N-sample windowed guide & carrier frames and zero-pad to 2N for linear convolution!
        plan.fft.inversePacked(guide.bins[ch].data(), timeScratch.data());
        plan.fft.inversePacked(carrier.bins[ch].data(), timeScratch2.data());
        for (size_t i = 0; i < win; ++i) {
            timeScratch[i] *= invWin;
            timeScratch2[i] *= invWin;
        }
        std::fill(timeScratch.begin() + static_cast<std::ptrdiff_t>(win),
            timeScratch.begin() + static_cast<std::ptrdiff_t>(win2), 0.0f);
        std::fill(timeScratch2.begin() + static_cast<std::ptrdiff_t>(win),
            timeScratch2.begin() + static_cast<std::ptrdiff_t>(win2), 0.0f);

        plan2x.fft.forwardPacked(timeScratch.data(), convSpecA.data());
        plan2x.fft.forwardPacked(timeScratch2.data(), convSpecB.data());

        // Compute magnitudes and optional Smear (spectral smoothing prevents resonant bin spikes).
        for (size_t k = 1; k < bins2; ++k) {
            cepLog[k] = std::abs(convSpecA[k]);
            cepWork[k] = std::abs(convSpecB[k]);
        }
        cepLog[0] = cepWork[0] = 0.0f;

        const float floorSq = floor * floor;
        convSpecA[0] = {0.0f, 0.0f};
        for (size_t k = 1; k < bins2; ++k) {
            float mG = cepLog[k];
            float mC = cepWork[k];
            if (smoothHalf > 0) {
                const size_t lo = k > smoothHalf ? k - smoothHalf : 1;
                const size_t hi = std::min(bins2 - 1, k + smoothHalf);
                float sG = 0.0f;
                float sC = 0.0f;
                for (size_t j = lo; j <= hi; ++j) {
                    sG += cepLog[j];
                    sC += cepWork[j];
                }
                const float invSpan = 1.0f / static_cast<float>(hi - lo + 1);
                mG = std::lerp(mG, sG * invSpan, smear * 0.85f);
                mC = std::lerp(mC, sC * invSpan, smear * 0.85f);
            }

            // Keep silent bins silent instead of lifting noise floor with random cross-phase.
            const float prodMag = std::abs(convSpecA[k] * convSpecB[k]);
            const float presence = prodMag / (prodMag + floorSq);
            const float mag = std::pow(std::max(mG, kFloor), alpha) * std::pow(std::max(mC, kFloor), beta) * presence;

            // Exact zero-padded linear cross-convolution with fixed -N/2 centering shift (zero doppler, zero wrap).
            const Complex convPhase = prodMag > kFloor ? (convSpecA[k] * convSpecB[k] / prodMag) : Complex{1.0f, 0.0f};
            const float fixedCenter = (win2 > win) ? (nota::math::halfPi<float> * static_cast<float>(k)) : 0.0f;
            convSpecA[k] = convPhase * std::polar(mag, fixedCenter);
        }

        // Inverse 2N FFT, take centered N-sample linear segment into N-point hybrid.
        plan2x.fft.inversePacked(convSpecA.data(), timeScratch.data());
        for (size_t i = 0; i < win; ++i) timeScratch[i] *= invWin2;
        plan.fft.forwardPacked(timeScratch.data(), hybrid[ch].data());
        hybrid[ch][0] = {};

        // Smoothly converge to exact guide at m=0 and exact carrier at m=1; 100% pure linear convolution at m=0.5.
        const float convWet = smoothStep(arch);
        const float dryEnd = 1.0f - convWet;
        const auto& endBins = m < 0.5f ? guide.bins[ch] : carrier.bins[ch];
        for (size_t k = 1; k < bins; ++k) {
            if (!std::isfinite(hybrid[ch][k].real()) || !std::isfinite(hybrid[ch][k].imag())) hybrid[ch][k] = {};
            hybrid[ch][k] = hybrid[ch][k] * convWet + endBins[k] * dryEnd;
        }
    }

    // Track smoothed guide onset envelope to transfer bounded directional articulation at neutral Tilt (SC-018),
    // strongest at mid-pad and unity at both corners while preserving exact 2N phase product.
    const float guideLevel = std::sqrt(guide.energy);
    const float hopSec = static_cast<float>(activeHop_ / sr_);
    const float slowPole = std::exp(-hopSec / 0.160f);
    if (convolveEnv_[direction] <= 1e-8f) {
        convolveEnv_[direction] = guideLevel;
    } else {
        convolveEnv_[direction] = guideLevel + slowPole * (convolveEnv_[direction] - guideLevel);
    }
    const float ratio = (guideLevel + floor) / (convolveEnv_[direction] + floor);
    convolveDynGain_[direction] = std::clamp(std::pow(ratio, 0.85f * arch), 0.25f, 3.0f);
}

void FusionMorphPath::synthesizeTransplant(
    size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    auto& hybrid = s_->hybrid;
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    // Taper magnitude smoothing to zero at pad edges so Transplant converges continuously to exact source bins.
    const float smoothAmt = std::clamp(ctl.detail, 0.0f, 1.0f) * smoothStep(std::min(m, 1.0f - m) / 0.10f);
    const float floor = std::sqrt(std::max(carrier.energy, guide.energy)) * 0.0005f + kFloor;

    // Two-stage Transplant: at m = 0.5 wears 100% Guide spectral magnitude over 100% Carrier phase/rhythm
    // (pure robotic colour transplant with zero pitch/magnitude dilution), then glides magnitude Guide -> Carrier.
    const float cStage = carrierStage(m);
    const float magGuideW = envelopeGuideStage(m);
    const float phaseGuideW = 1.0f - cStage;

    for (size_t k = 1; k < bins; ++k) {
        const float rawG = std::max(guide.mag[k], floor);
        const float rawC = std::max(carrier.mag[k], floor);
        const float envG = std::max(guide.gammaEnv[k], floor);
        const float envC = std::max(carrier.gammaEnv[k], floor);

        // Smooth blends bin-exact magnitude transplant (0%) toward True-Envelope colour transplant (100%).
        const float magG = std::exp(std::lerp(std::log(rawG), std::log(envG), smoothAmt));
        const float magC = std::exp(std::lerp(std::log(rawC), std::log(envC), smoothAmt));
        const float targetMag = std::pow(magG, magGuideW) * std::pow(magC, 1.0f - magGuideW);

        for (size_t ch = 0; ch < 2; ++ch) {
            const float magGCh = std::abs(guide.bins[ch][k]);
            const float magCCh = std::abs(carrier.bins[ch][k]);
            const float shareG = magGCh / (guide.mag[k] + floor);
            const float shareC = magCCh / (carrier.mag[k] + floor);
            const float share = std::lerp(shareG, shareC, smoothStep(m));

            const Complex phase = interpUnitPhase(carrier.bins[ch][k], magCCh, guide.bins[ch][k], magGCh, phaseGuideW);
            hybrid[ch][k] = phase * (targetMag * share);
        }
    }
    applyBlendedIdentityPhaseLock(guide, carrier, cStage, direction, hybrid);
    applyTransientPhaseReset(guide, carrier, m, 0.85f, hybrid);
}

void FusionMorphPath::synthesizeFracture(
    size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& pos = s_->plans[planIndex_].erbPosition;
    auto& hybrid = s_->hybrid;
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float detail = std::clamp(ctl.detail, 0.0f, 1.0f);
    const float gamma = std::clamp(ctl.gamma, 0.0f, 1.0f);
    const auto atomCount = std::min<size_t>(static_cast<size_t>(8 + std::lround(88.0f * detail)), kMaxAtoms);

    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = std::max(carrierLevel, guideLevel) * 0.0006f + kFloor;
    const float hopSec = static_cast<float>(activeHop_ / sr_);

    const float holdDecay = std::exp(-hopSec / (0.035f + 0.345f * (1.0f - gamma)));
    const float fluxThresh = 0.14f + 0.36f * gamma;
    const float arch = std::sin(nota::math::pi<float> * m);
    const float guideExp = directionalWeight(m);

    const bool beatPulse = beatPulseThisHop_;

    auto& hold = freezeHold_[direction];
    auto& fSpec = freezeSpec_[direction];
    auto& fFreq = freezeFreq_[direction];

    if (guide.transientStrength > 0.55f || beatPulse) {
        fractureSeed_[direction] =
            static_cast<uint32_t>((sample_ * 2654435761ULL + direction * 1013904223ULL) >> 8) | 1u;
    }

    std::array<bool, kMaxAtoms> latched{};
    for (size_t a = 0; a < atomCount; ++a) {
        const bool gridHit = beatPulse && (((a + fractureSeed_[direction]) & 3u) == 0u);
        if ((guide.atomFlux[a] > fluxThresh || gridHit) && carrier.atomEnergy[a] > floor) {
            hold[a] = 1.0f;
            latched[a] = true;
        } else {
            hold[a] *= holdDecay;
        }
    }

    const float phaseStepScale = nota::math::halfPi<float>;
    const float phaseGuideBase = 1.0f - smoothStep(m / 0.25f);
    for (size_t k = 1; k < bins; ++k) {
        const auto a = std::min(atomCount - 1, static_cast<size_t>(pos[k] * static_cast<float>(atomCount)));
        if (latched[a]) {
            for (size_t ch = 0; ch < 2; ++ch) {
                const float oldM = std::abs(fSpec[ch][k]);
                const float newM = std::abs(carrier.bins[ch][k]);
                const float blurM = oldM > floor ? (0.30f * oldM + 0.70f * newM) : newM;
                fSpec[ch][k] = unitPhase(carrier.bins[ch][k]) * blurM;
            }
            fFreq[k] = carrier.instFreq[k];
        } else if (hold[a] > 0.005f) {
            const Complex rot = std::polar(1.0f, phaseStepScale * fFreq[k]);
            fSpec[0][k] *= rot;
            fSpec[1][k] *= rot;
        }

        const float eG = std::max(guide.gammaEnv[k], floor);
        const float eC = std::max(carrier.gammaEnv[k], floor);
        const float targetEnv = std::pow(eG, guideExp) * std::pow(eC, 1.0f - guideExp);

        const uint32_t hash = static_cast<uint32_t>((a * 2654435761u + fractureSeed_[direction]) >> 24) & 3u;
        const float freezeMix =
            std::clamp(hold[a] * arch * (hash == 0 ? 1.0f : (hash == 1 ? 0.75f : 0.35f)), 0.0f, 0.95f);
        const float guidePunch = std::clamp(phaseGuideBase + (hash == 2 ? (1.0f - m) * 0.65f * arch : 0.0f) +
                                                smoothStep((guide.atomFlux[a] - 0.35f) / 0.4f) * (1.0f - m) * 0.50f,
            0.0f, 1.0f);

        const float frozenMag = std::sqrt(std::norm(fSpec[0][k]) + std::norm(fSpec[1][k])) + floor;
        const float carGain = std::clamp(targetEnv / (carrier.envelope[k] + floor), 0.05f, 12.0f);
        const float frzGain = std::clamp(targetEnv / frozenMag, 0.05f, 10.0f);
        const float guiGain = std::clamp(targetEnv / (guide.envelope[k] + floor), 0.05f, 8.0f);

        for (size_t ch = 0; ch < 2; ++ch) {
            const Complex liveVal = carrier.bins[ch][k] * carGain;
            const Complex frzVal = fSpec[ch][k] * frzGain;
            const Complex shard = liveVal * (1.0f - freezeMix) + frzVal * freezeMix;
            hybrid[ch][k] = shard * (1.0f - guidePunch) + guide.bins[ch][k] * (guiGain * guidePunch);
        }
    }
    applyIdentityPhaseLock(carrier, direction, hybrid);
}

} // namespace nota::devices::fusion
