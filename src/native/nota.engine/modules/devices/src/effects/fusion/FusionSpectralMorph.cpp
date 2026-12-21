// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionSpectralMorph — Weave, Braid, Pulse, Harmonic, Clear, Fracture + smoothed energy/slew guard & 2% corner snap.

#include "FusionMorphPath.h"
#include "FusionParams.h"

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
constexpr float kFloor = 1e-10f;

float smoothStep(float value) noexcept {
    const float t = std::clamp(value, 0.0f, 1.0f);
    return t * t * (3.0f - 2.0f * t);
}

// Deterministic unit-circle phase interpolation (handles silent and exactly 180-deg opposed bins smoothly).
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
    // Break exact antipodal (+/- pi) symmetry deterministically toward +pi so tiny edits never flip signs.
    if (rel.real() < -0.9995f && std::abs(rel.imag()) < 1e-3f) delta = nota::math::pi<float>;
    return uA * std::polar(1.0f, delta * t);
}
} // namespace

void FusionMorphPath::synthesizeWeave(
    size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    auto& glideEnv = s_->glideEnv;
    auto& hybrid = s_->hybrid;
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = std::max(carrierLevel, guideLevel) * 0.0006f + kFloor;
    const float binHz = static_cast<float>(sr_ / activeWin_);

    // Two-stage robotic/cross-synth trajectory:
    // m in [0, 0.5]: carrier transitions Guide -> 100% Carrier while holding 100% Guide True Envelope (zero pitch bleed).
    // m in [0.5, 1]: 1D OT Envelope Glide sweeps Guide formants -> Carrier formants on 100% Carrier.
    const float cStage = carrierStage(m);
    const float eGuide = envelopeGuideStage(m);
    computeEnvelopeGlide(guide, carrier, eGuide, std::clamp(ctl.detail * 1.15f, 0.0f, 1.0f), glideEnv);

    const float phaseGuideW = 1.0f - cStage;
    const float broadGain = (guideLevel + kFloor) / (carrierLevel + kFloor);

    // Temporally smoothed frame-level voicing score prevents flickering sibilants.
    const float hopSec = static_cast<float>(activeHop_ / sr_);
    const float vPole = std::exp(-hopSec / 0.025f);
    unvoicedSmooth_[direction] = guide.unvoicedScore + vPole * (unvoicedSmooth_[direction] - guide.unvoicedScore);
    const float frameUnvoiced = unvoicedSmooth_[direction] * std::sin(nota::math::pi<float> * m);

    for (size_t k = 1; k < bins; ++k) {
        const float targetEnv = glideEnv[k];
        // Pure carrier fine structure at m >= 0.5 (zero modulator pitch bleed for crisp robotic talking synth).
        const float fineG = guide.mag[k] / (guide.envelope[k] + floor);
        const float fineC = carrier.mag[k] / (carrier.envelope[k] + floor);
        const float fineMix = std::pow(std::max(fineG, 0.08f), phaseGuideW) * std::pow(std::max(fineC, 0.08f), cStage);
        const float carGain =
            std::clamp((targetEnv * fineMix) / (carrier.mag[k] + floor), 0.02f * broadGain, 16.0f * broadGain);
        const float guiGain = std::clamp((targetEnv * fineMix) / (guide.mag[k] + floor), 0.02f, 16.0f);

        // Smooth frame-level unvoiced sibilant transfer above 2.2 kHz.
        const float hz = static_cast<float>(k) * binHz;
        const float sibMask = frameUnvoiced * smoothStep((hz - 2200.0f) / 2400.0f) * (1.0f - 0.6f * guide.tonality[k]);
        const float sibGain = sibMask * std::clamp(targetEnv / (guide.envelope[k] + floor), 0.0f, 3.0f);

        for (size_t ch = 0; ch < 2; ++ch) {
            const Complex carPart = carrier.bins[ch][k] * (carGain * cStage);
            const Complex guiPart = guide.bins[ch][k] * (guiGain * phaseGuideW + sibGain);
            hybrid[ch][k] = carPart + guiPart;
        }
    }
    applyIdentityPhaseLock(cStage < 0.5f ? guide : carrier, direction, hybrid);
    applyTransientPhaseReset(guide, carrier, m, 0.8f, hybrid);
}

void FusionMorphPath::synthesizeBraid(const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& erbPos = s_->plans[planIndex_].erbPosition;
    const auto& product = s_->product;
    auto& hybrid = s_->hybrid;
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float detail = std::clamp(ctl.detail, 0.0f, 1.0f);
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = std::max(carrierLevel, guideLevel) * 0.0007f + kFloor;
    const float broadGain = (guideLevel + kFloor) / (carrierLevel + kFloor);

    const float clusters = 6.0f + 58.0f * detail;
    const float arch = std::sin(nota::math::pi<float> * m);
    const float guideExp = directionalWeight(m);
    const float highPass = static_cast<float>(34.0 * activeWin_ / sr_);
    const float grit = (1.0f - std::clamp(ctl.gamma, 0.0f, 1.0f)) * 0.60f * arch;

    // Normalize continuous time-domain 2x-oversampled Ring/SSB product cleanly against source RMS.
    float prodEnergy = 0.0f;
    for (size_t k = 1; k < bins; ++k) prodEnergy += std::norm(product[0][k]) + std::norm(product[1][k]);
    const float prodNorm =
        std::sqrt(std::max(carrier.energy * guide.energy, kFloor)) / (std::sqrt(prodEnergy) + kFloor);
    const float ringDrive = (0.75f + 0.95f * detail) * arch * std::clamp(prodNorm, 0.05f, 8.0f);
    const float peakRef = std::max(carrierLevel, guideLevel) * 0.45f;

    for (size_t k = 1; k < bins; ++k) {
        const auto cluster = static_cast<int32_t>(erbPos[k] * clusters);
        const bool evenCluster = (cluster & 1) == 0;
        const float eG = std::max(guide.gammaEnv[k], floor);
        const float eC = std::max(carrier.gammaEnv[k], floor);
        const float envTarget = std::pow(eG, guideExp) * std::pow(eC, 1.0f - guideExp);

        // Converge cleanly to guide at m=0 and carrier at m=1 while strongly interleaving in the interior.
        const float clusterSkew = evenCluster ? (-0.28f * arch) : (0.28f * arch);
        const float wCarrier = std::clamp(smoothStep(m) + clusterSkew, 0.0f, 1.0f);
        const float wGuide = 1.0f - wCarrier;
        const float gainC = std::clamp(envTarget / (carrier.envelope[k] + floor), 0.06f * broadGain, 9.0f * broadGain);
        const float gainG = std::clamp(envTarget / (guide.envelope[k] + floor), 0.06f, 6.0f);

        const float kf = static_cast<float>(k);
        const float hp = (kf * kf) / (kf * kf + highPass * highPass);
        const float sideband = ringDrive * hp;

        for (size_t ch = 0; ch < 2; ++ch) {
            Complex val = carrier.bins[ch][k] * (gainC * wCarrier * (1.0f - 0.55f * arch)) +
                          guide.bins[ch][k] * (gainG * wGuide * (1.0f - 0.55f * arch)) + product[ch][k] * sideband;
            if (grit > 0.01f) {
                const float mag = std::abs(val);
                const float ref = std::max(envTarget * 1.8f, peakRef) + floor;
                val *= (1.0f + grit) / (1.0f + grit * mag / ref);
            }
            hybrid[ch][k] = val;
        }
    }
}

void FusionMorphPath::synthesizePulse(const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto& pos = s_->plans[planIndex_].erbPosition;
    auto& hybrid = s_->hybrid;
    const auto last = std::min<size_t>(
        static_cast<size_t>(8 + std::lround(55.0f * std::clamp(ctl.detail, 0.0f, 1.0f))), kMaxErbBands - 1);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = std::max(carrierLevel, guideLevel) * 0.0007f + kFloor;
    const float broadGain = (guideLevel + kFloor) / (carrierLevel + kFloor);
    const float guideExp = envelopeGuideStage(m);
    const float phaseGuideBase = 1.0f - carrierStage(m);

    for (size_t k = 1; k < bins; ++k) {
        const auto band = std::min(last, static_cast<size_t>(pos[k] * static_cast<float>(last) + 0.5f));
        const float fluxG = guide.erbFlux[band];
        const float fluxC = carrier.erbFlux[band];
        const float eG = std::max(guide.gammaEnv[k], floor);
        const float eC = std::max(carrier.gammaEnv[k], floor);

        const float fluxBoost = 1.0f + 0.65f * std::max(fluxG, fluxC) * std::sin(nota::math::pi<float> * m);
        const float targetEnv = std::pow(eG, guideExp) * std::pow(eC, 1.0f - guideExp) * fluxBoost;

        // Smooth transient phase reset on strong onset bands instead of abrupt source gating.
        const float attackPhase = smoothStep((fluxG - 0.28f) / 0.36f) * (1.0f - m) * 0.72f;
        const float gPhase = std::clamp(std::max(phaseGuideBase, attackPhase), 0.0f, 1.0f);
        const float carGain =
            std::clamp(targetEnv / (carrier.envelope[k] + floor), 0.06f * broadGain, 9.0f * broadGain);
        const float guiGain = std::clamp(targetEnv / (guide.envelope[k] + floor), 0.05f, 6.0f);

        for (size_t ch = 0; ch < 2; ++ch) {
            hybrid[ch][k] = carrier.bins[ch][k] * (carGain * (1.0f - gPhase)) + guide.bins[ch][k] * (guiGain * gPhase);
        }
    }
    applyTransientPhaseReset(guide, carrier, m, 0.9f, hybrid);
}

void FusionMorphPath::synthesizeHarmonic(
    size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    auto& warpedMag = s_->warpedMag;
    auto& warpedEnv = s_->warpedEnv;
    auto& hybrid = s_->hybrid;
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float hop = static_cast<float>(activeHop_ / sr_);
    const float release = std::exp(-hop / (0.001f * std::max(10.0f, ctl.bleedReleaseMs)));
    const float maskAtk = std::exp(-hop / 0.010f);
    const float maskRel = std::exp(-hop / 0.045f);
    const float floor = std::sqrt(carrier.energy + guide.energy) * 0.0005f + kFloor;

    // Converge cleanly to 100% guide at m=0 and 100% carrier at m=1, with directional bias in interior.
    const float wG = directionalWeight(m);
    const float wC = 1.0f - wG;

    // Build atomic basins directly on composite spectrum M_G + M_C (no sequential overwrite bias).
    for (size_t k = 1; k < bins; ++k) warpedMag[k] = guide.mag[k] + carrier.mag[k];
    warpedMag[0] = warpedMag[bins] = 0.0f;

    // Identify valleys on composite spectrum to partition into atomic peak lobes.
    std::fill_n(warpedEnv.begin(), bins, wG);
    size_t basinStart = 1;
    for (size_t k = 2; k < bins; ++k) {
        const bool valley = (k + 1 == bins) || (warpedMag[k] <= warpedMag[k - 1] && warpedMag[k] < warpedMag[k + 1]);
        if (!valley) continue;
        float eG = 0.0f;
        float eC = 0.0f;
        for (size_t b = basinStart; b <= k; ++b) {
            eG += guide.mag[b] * guide.mag[b];
            eC += carrier.mag[b] * carrier.mag[b];
        }
        // True T = 6.0 competition sharpness (log-safe ratio).
        const float sG = wG * std::sqrt(eG) + floor;
        const float sC = wC * std::sqrt(eC) + floor;
        const float r = std::clamp(sG / sC, 1e-3f, 1e3f);
        const float r3 = r * r * r;
        const float r6 = r3 * r3;
        const float winG = r6 / (r6 + 1.0f);
        for (size_t b = basinStart; b <= k; ++b) warpedEnv[b] = winG;
        basinStart = k + 1;
    }

    auto& mask = harmonicMask_[direction];
    auto& bleed = bleedState_[direction];
    const float arch = std::sin(nota::math::pi<float> * m);
    for (size_t k = 1; k < bins; ++k) {
        const float targetW = warpedEnv[k];
        const float pole = targetW > mask[k] ? maskAtk : maskRel;
        mask[k] = targetW + pole * (mask[k] - targetW);
        const float winG = mask[k];
        const float winC = 1.0f - winG;

        // True excess bleed: losing source energy exceeding the winning source's local amplitude.
        const float excessG =
            winG < 0.5f ? std::max(0.0f, guide.mag[k] - carrier.mag[k] * 0.45f) / (guide.mag[k] + floor) : 0.0f;
        const float excessC =
            winG >= 0.5f ? std::max(0.0f, carrier.mag[k] - guide.mag[k] * 0.45f) / (carrier.mag[k] + floor) : 0.0f;
        const float excess = std::max(excessG, excessC) * arch;
        bleed[k] = std::max(bleed[k] * release, excess);
        const float leak = ctl.bleed * bleed[k];

        const float mixG = std::min(1.0f, winG + (winG < 0.5f ? leak : 0.0f));
        const float mixC = std::min(1.0f, winC + (winG >= 0.5f ? leak : 0.0f));
        for (size_t ch = 0; ch < 2; ++ch) hybrid[ch][k] = guide.bins[ch][k] * mixG + carrier.bins[ch][k] * mixC;
    }
}

void FusionMorphPath::synthesizeClear(
    size_t direction, const Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    auto& glideEnv = s_->glideEnv;
    auto& hybrid = s_->hybrid;
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = std::max(carrierLevel, guideLevel) * 0.0004f + kFloor;
    const float guideExp = directionalWeight(m);
    const float toneExp = 1.0f - m;

    computeEnvelopeGlide(guide, carrier, guideExp, std::clamp(ctl.detail, 0.0f, 1.0f), glideEnv);

    // True phase-vocoder peak phase propagation + Laroche-Dolson IPL + deterministic shaped noise residual.
    auto& pvPhase = synthPhase_[direction];
    const float hopRad = nota::math::halfPi<float>; // 2*pi*(N/4)/N
    const float arch = std::sin(nota::math::pi<float> * m);
    const float phaseToCarrier = smoothStep(m);

    for (size_t k = 1; k < bins; ++k) {
        const float targetEnv = glideEnv[k];
        const float tone = std::max(carrier.tonality[k], guide.tonality[k]);
        const float geomMag = std::pow(std::max(guide.mag[k], floor), toneExp) *
                              std::pow(std::max(carrier.mag[k], floor), 1.0f - toneExp);
        const float directEnv = std::pow(std::max(guide.envelope[k], floor), guideExp) *
                                    std::pow(std::max(carrier.envelope[k], floor), 1.0f - guideExp) +
                                floor;
        const float fusedMag = geomMag * std::clamp(targetEnv / directEnv, 0.15f, 6.0f);

        // Advance phase-vocoder accumulator at interpolated instantaneous frequency.
        const float instF = std::lerp(guide.instFreq[k], carrier.instFreq[k], phaseToCarrier);
        pvPhase[k] = std::remainder(pvPhase[k] + hopRad * instF, nota::math::tau<float>);
        const Complex pvUnit = std::polar(1.0f, pvPhase[k]);

        // Preserve inter-channel phase relationship when pulling tonal bins toward pvUnit
        // (e.g. anti-phase stereo keeps cancelling cleanly when summed to mono).
        const float gLMag = std::abs(guide.bins[0][k]);
        const float gRMag = std::abs(guide.bins[1][k]);
        const float cLMag = std::abs(carrier.bins[0][k]);
        const float cRMag = std::abs(carrier.bins[1][k]);
        const Complex gRel = std::min(gLMag, gRMag) > kFloor
                                 ? (guide.bins[1][k] / gRMag) * std::conj(guide.bins[0][k] / gLMag)
                                 : Complex{1.0f, 0.0f};
        const Complex cRel = std::min(cLMag, cRMag) > kFloor
                                 ? (carrier.bins[1][k] / cRMag) * std::conj(carrier.bins[0][k] / cLMag)
                                 : Complex{1.0f, 0.0f};
        const Complex lrRel = interpUnitPhase(gRel, 1.0f, cRel, 1.0f, phaseToCarrier);
        const std::array<Complex, 2> pvCh{{pvUnit, pvUnit * lrRel}};

        for (size_t ch = 0; ch < 2; ++ch) {
            const float carBinMag = std::abs(carrier.bins[ch][k]);
            const float guiBinMag = std::abs(guide.bins[ch][k]);
            const float carShare = carBinMag / (carrier.mag[k] + floor);
            const float guiShare = guiBinMag / (guide.mag[k] + floor);
            const float stereoShare = std::lerp(guiShare, carShare, m);

            // Continuous unit-circle interpolation of source phase and PV phase (zero midpoint flip, SC-016).
            const Complex refDir =
                interpUnitPhase(guide.bins[ch][k], guiBinMag, carrier.bins[ch][k], carBinMag, phaseToCarrier);
            const Complex tonalDir = interpUnitPhase(refDir, 1.0f, pvCh[ch], 1.0f, 0.35f * arch);
            const Complex tonalVal = tonalDir * (fusedMag * stereoShare);

            // Deterministic noise substitution (seed strictly independent of Morph) shaped by glided envelope.
            const Complex noiseDir = std::polar(1.0f, deterministicPhase(sample_ + direction * 17u, k, ch));
            const Complex srcAir = interpUnitPhase(guide.bins[ch][k], guiBinMag, carrier.bins[ch][k], carBinMag, m);
            const Complex stochDir = interpUnitPhase(srcAir, 1.0f, noiseDir, 1.0f, 0.55f * arch);
            const Complex stochVal = stochDir * (targetEnv * stereoShare * 0.88f);

            hybrid[ch][k] = tonalVal * tone + stochVal * (1.0f - tone);
        }
    }
    applyBlendedIdentityPhaseLock(guide, carrier, phaseToCarrier, direction, hybrid);
    applyTransientPhaseReset(guide, carrier, m, 0.8f, hybrid);
    applyErbLoudnessMatch(direction, guide, carrier, m, hybrid);
}

void FusionMorphPath::synthesize(
    size_t direction, Frame& carrier, const Frame& guide, const MorphControls& ctl, bool writePreview) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    auto& hybrid = s_->hybrid;
    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);

    const float gamma = ctl.algo == AlgoHarmonic ? 0.65f : std::clamp(ctl.gamma, 0.0f, 1.0f);
    const float archM = std::sin(nota::math::pi<float> * m);
    const float balance = 0.45f * (1.0f - gamma) * archM;
    const float guideEq =
        guideLevel * std::clamp(std::pow((carrierLevel + kFloor) / (guideLevel + kFloor), balance), 0.18f, 5.5f);
    const float carrierEq =
        carrierLevel * std::clamp(std::pow((guideLevel + kFloor) / (carrierLevel + kFloor), balance), 0.18f, 5.5f);
    const float target = std::lerp(guideEq, carrierEq, smoothStep(m));

    switch (ctl.algo) {
    case AlgoSpectral: movePartials(direction, carrier, guide, ctl); break;
    case AlgoWeave: synthesizeWeave(direction, carrier, guide, ctl); break;
    case AlgoBraid: synthesizeBraid(carrier, guide, ctl); break;
    case AlgoPulse: synthesizePulse(carrier, guide, ctl); break;
    case AlgoHarmonic: synthesizeHarmonic(direction, carrier, guide, ctl); break;
    case AlgoClear: synthesizeClear(direction, carrier, guide, ctl); break;
    case AlgoLattice: synthesizeLattice(carrier, guide, ctl); break;
    case AlgoFracture: synthesizeFracture(direction, carrier, guide, ctl); break;
    case AlgoVoice: synthesizeVoice(direction, carrier, guide, ctl); break;
    case AlgoConvolve: synthesizeConvolve(direction, carrier, guide, ctl); break;
    case AlgoTransplant: synthesizeTransplant(direction, carrier, guide, ctl); break;
    default: movePartials(direction, carrier, guide, ctl); break;
    }

    const auto& weight = s_->plans[planIndex_].window;
    float energy = 0.0f;
    float l1Slope = 0.0f;
    float l2SlopeSq = 0.0f;
    for (size_t k = 1; k < bins; ++k) {
        const float power = std::norm(hybrid[0][k]) + std::norm(hybrid[1][k]);
        const float mag = std::sqrt(power);
        energy += power;
        const float w = weight[k];
        l1Slope += w * mag;
        l2SlopeSq += w * w * power;
    }
    const float level = std::sqrt(energy);
    const float l2Slope = std::sqrt(l2SlopeSq);
    const float effTarget = ctl.algo == AlgoConvolve ? (target * convolveDynGain_[direction]) : target;
    const float rawCorr = std::min(12.0f, effTarget / (level + kFloor));

    // Smooth inter-frame makeup gain (fast attack, gentle release) to prevent frame-to-frame pumping.
    const float hopSec = static_cast<float>(activeHop_ / sr_);
    const float mkPole = rawCorr < smoothMakeup_[direction] ? std::exp(-hopSec / 0.012f) : std::exp(-hopSec / 0.055f);
    smoothMakeup_[direction] = rawCorr + mkPole * (smoothMakeup_[direction] - rawCorr);
    const float correction = std::min(rawCorr * 1.35f, smoothMakeup_[direction]);

    const float maxL1 = std::max(guide.l1Slope, carrier.l1Slope);
    const float maxL2 = std::max(guide.l2Slope, carrier.l2Slope);
    const float outSpread = l1Slope / (l2Slope + kFloor);
    const float srcSpread =
        std::max(guide.l1Slope / (guide.l2Slope + kFloor), carrier.l1Slope / (carrier.l2Slope + kFloor));
    const float spread = std::min(outSpread, srcSpread);
    // Keep sparse tonal sweeps strictly within input sample-step bounds (SC-003) while leaving dense musical signals
    // governed by l2Cap so edges and corners have zero loudness cliff (SC-010).
    const float sparsity = std::clamp((4.0f - spread) / 1.2f, 0.0f, 1.0f);
    const float l1Cap = 0.64f * maxL1 / (l1Slope + kFloor);
    const float l2Cap = 1.15f * maxL2 / (l2Slope + kFloor);
    const float ceiling = std::lerp(l2Cap, l1Cap, sparsity);

    // Algorithms converge mathematically to guide/carrier; only a minimal 2% snap guarantees bit-exact corners.
    constexpr float kEdgeWidth = 0.02f;
    const float depth = smoothStep(std::min(m, 1.0f - m) / kEdgeWidth);
    const float wet = depth * std::min(correction, ceiling);
    const float dry = 1.0f - depth;
    const auto& edge = m < 0.5f ? guide.bins : carrier.bins;

    // When blending near the edge (0 < depth < 1), preserve RMS energy against phase mismatch between edge and wet.
    float edgeEnergy = 0.0f;
    float mixEnergy = 0.0f;
    for (size_t ch = 0; ch < 2; ++ch) {
        hybrid[ch][0] = edge[ch][0] * dry;
        for (size_t k = 1; k < bins; ++k) {
            const Complex v = hybrid[ch][k] * wet + edge[ch][k] * dry;
            hybrid[ch][k] = v;
            if (depth > 0.001f && depth < 0.999f) {
                edgeEnergy += std::norm(edge[ch][k]);
                mixEnergy += std::norm(v);
            }
        }
    }
    if (depth > 0.001f && depth < 0.999f && edgeEnergy > 1e-12f && mixEnergy > 1e-12f) {
        const float targetEdgeE = std::lerp(edgeEnergy, target * target, depth);
        const float maxEdgeBoost = std::lerp(1.45f, 1.0f, sparsity);
        const float edgeComp = std::clamp(std::sqrt(targetEdgeE / mixEnergy), 0.70f, maxEdgeBoost);
        for (size_t ch = 0; ch < 2; ++ch) {
            for (size_t k = 1; k < bins; ++k) hybrid[ch][k] *= edgeComp;
        }
    }

    if (ctl.formantOn && std::abs(ctl.formantSemitones) > 1e-3f) warpFormants(ctl.formantSemitones);

    if (writePreview && direction == 0) {
        for (size_t c = 0; c < s_->contourPreview.size(); ++c) {
            const size_t k = 1 + c * (bins - 2) / 63;
            const float db = 20.0f * std::log10(std::max(std::abs(hybrid[0][k]), 1e-5f));
            s_->contourPreview[c].store(std::clamp((db + 80.0f) / 80.0f, 0.0f, 1.0f), std::memory_order_relaxed);
        }
    }
}

} // namespace nota::devices::fusion
