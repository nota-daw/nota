// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionPartials — peak-basin analysis, F0 estimator, mass-splitting log-f 1D OT SMS, sqrt-Hann kernel & IPL.

#include "FusionMorphPath.h"

#include <algorithm>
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

// Exact normalized Fourier mainlobe of periodic sqrt-Hann (sin(pi*n/N)): cos(pi*d) / (1 - 4*d^2).
inline float sqrtHannKernel(float d) noexcept {
    const float denom = 1.0f - 4.0f * d * d;
    if (std::abs(denom) < 1e-4f) return nota::math::pi<float> * 0.25f;
    return std::cos(nota::math::pi<float> * d) / denom;
}
} // namespace

void FusionMorphPath::splatWindowKernel(size_t ch, float centerBin, Complex ampPhase) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    const auto base = static_cast<int32_t>(std::lround(centerBin));
    for (int32_t offset = -2; offset <= 2; ++offset) {
        const int32_t k = base + offset;
        if (k <= 0 || k >= static_cast<int32_t>(bins)) continue;
        const float d = static_cast<float>(k) - centerBin;
        const float sign = (k & 1) ? -1.0f : 1.0f;
        s_->hybrid[ch][static_cast<size_t>(k)] += ampPhase * (sign * sqrtHannKernel(d));
    }
}

void FusionMorphPath::detectPartials(Frame& frame) noexcept {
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
        const float frequency = std::max(1.0f, bin + (stable ? residual : parabola));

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

float FusionMorphPath::estimateFundamental(const Frame& frame) const noexcept {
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
    for (int32_t divisor = 1; divisor <= 20; ++divisor) {
        const float pitch = anchor / static_cast<float>(divisor);
        if (pitch < 2.4f || pitch * binHz < 55.0f) break;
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

void FusionMorphPath::movePartials(
    size_t direction, Frame& carrier, const Frame& guide, const MorphControls& ctl) noexcept {
    const auto bins = static_cast<size_t>(activeWin_ / 2);
    auto& hybrid = s_->hybrid;
    auto& glideEnv = s_->glideEnv;
    for (auto& channel : hybrid) std::fill_n(channel.begin(), bins, Complex{});

    const float carrierLevel = std::sqrt(carrier.energy);
    const float guideLevel = std::sqrt(guide.energy);
    const float floor = std::max(carrierLevel, guideLevel) * 0.0007f + kFloor;
    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float detail = std::clamp(ctl.detail, 0.0f, 1.0f);
    const float guideExp = directionalWeight(m);
    const float broadGain = std::pow(std::max(guideLevel, kFloor), guideExp) *
                            std::pow(std::max(carrierLevel, kFloor), 1.0f - guideExp) / (carrierLevel + kFloor);

    // At minimum Detail, collapse cleanly to broadband amplitude modulation.
    if (detail <= 0.005f || carrier.peakCount == 0 || guide.peakCount == 0) {
        const float amGain = std::clamp(broadGain, 0.05f, 12.0f);
        const float gBlend = 1.0f - smoothStep(m / 0.15f);
        for (size_t k = 1; k < bins; ++k) {
            const float envGain = detail <= 0.005f
                                      ? amGain
                                      : std::clamp(std::pow(std::max(guide.gammaEnv[k], floor), guideExp) *
                                                       std::pow(std::max(carrier.gammaEnv[k], floor), 1.0f - guideExp) /
                                                       (carrier.envelope[k] + floor),
                                            0.05f * broadGain, 10.0f * broadGain);
            for (size_t ch = 0; ch < 2; ++ch) {
                hybrid[ch][k] = carrier.bins[ch][k] * (envGain * (1.0f - gBlend)) + guide.bins[ch][k] * gBlend;
            }
        }
        return;
    }

    computeEnvelopeGlide(guide, carrier, guideExp, std::min(1.0f, detail * 1.4f), glideEnv);

    const float motionScale = std::min(1.0f, detail * 2.0f);
    const float moveToGuide = (1.0f - m) * motionScale;
    const bool bothHarmonic = carrier.fundamental > 0.0f && guide.fundamental > 0.0f;
    const float maxBin = static_cast<float>(bins - 2);

    // Mass-splitting 1D Optimal Transport in log-frequency (cents) with 5-bin sqrt-Hann kernel resynthesis.
    auto& dstPhases = synthPhase_[direction];
    auto& phaseStepped = s_->warpedMag;
    std::fill_n(phaseStepped.begin(), bins, 0.0f);
    size_t gIdx = 0;
    float remG = guide.peaks[0].mass;
    size_t first = 1;

    auto morphResidualRange = [&](size_t end) {
        for (; first < end; ++first) {
            // Only transfer genuinely non-tonal / stochastic bins so stationary source partials never leak unmoved.
            const float stochC = 1.0f - carrier.tonality[first];
            const float stochG = 1.0f - guide.tonality[first];
            if (stochC <= 0.05f && stochG <= 0.05f) continue;
            const float targetE = glideEnv[first];
            const float carGain =
                std::clamp(targetE / (carrier.envelope[first] + floor), 0.05f * broadGain, 8.0f * broadGain);
            const float guiGain = std::clamp(targetE / (guide.envelope[first] + floor), 0.05f, 8.0f);
            const float cWeight = m * stochC;
            const float gWeight = (1.0f - m) * stochG;
            for (size_t ch = 0; ch < 2; ++ch) {
                hybrid[ch][first] +=
                    carrier.bins[ch][first] * (carGain * cWeight) + guide.bins[ch][first] * (guiGain * gWeight);
            }
        }
    };

    for (size_t i = 0; i < carrier.peakCount; ++i) {
        auto& peak = carrier.peaks[i];
        const auto center = static_cast<size_t>(peak.bin);
        const auto lo = static_cast<size_t>(peak.left);
        const auto hi = static_cast<size_t>(peak.right);
        morphResidualRange(lo);

        // Recover exact frame-center complex phasor of carrier peak before transporting.
        const float origSign = (center & 1) ? -1.0f : 1.0f;
        const float invMain = 1.0f / std::max(0.45f, sqrtHannKernel(static_cast<float>(center) - peak.frequency));
        const Complex cPhasorL = carrier.bins[0][center] * (origSign * invMain);
        const Complex cPhasorR = carrier.bins[1][center] * (origSign * invMain);

        // Emit harmonic match or each mass-split 1D OT transport packet individually.
        const float order = bothHarmonic ? std::round(peak.frequency / carrier.fundamental) : 0.0f;
        const bool harmonic = bothHarmonic && order >= 1.0f && order <= 32.0f &&
                              std::abs(order * carrier.fundamental - peak.frequency) < 0.45f + 0.012f * peak.frequency;

        float remC = peak.mass;
        float avgShift = 0.0f;
        float weightSum = 0.0f;

        if (harmonic) {
            // Advance OT pointer past this peak's mass to stay aligned for any non-harmonic peaks.
            float drain = remC;
            while (drain > 1e-9f && gIdx < guide.peakCount) {
                const float move = std::min(drain, remG);
                drain -= move;
                remG -= move;
                if (remG <= 1e-9f) {
                    ++gIdx;
                    if (gIdx < guide.peakCount) remG = guide.peaks[gIdx].mass;
                }
            }
            const float dstFreq = std::clamp(order * guide.fundamental, 1.0f, maxBin);
            // Musical log-frequency (semitone-linear) pitch glide!
            const float targetFreq =
                std::clamp(peak.frequency * std::pow(dstFreq / peak.frequency, moveToGuide), 1.0f, maxBin);
            const float desiredShift = targetFreq - peak.frequency;
            const float shift =
                (peak.shift == 0.0f || moveToGuide == 0.0f) ? desiredShift : std::lerp(peak.shift, desiredShift, 0.62f);
            peak.shift = shift;
            if (moveToGuide == 0.0f) {
                peak.rotation = {1.0f, 0.0f};
            } else {
                peak.rotation *= std::polar(1.0f, nota::math::halfPi<float> * shift);
                peak.rotation /= std::max(std::abs(peak.rotation), 1e-9f);
            }

            const float finalFreq = std::clamp(peak.frequency + shift, 1.0f, maxBin);
            const auto dstIdx = std::clamp<size_t>(static_cast<size_t>(std::lround(finalFreq)), 1, bins - 1);
            const float gain =
                std::clamp(glideEnv[dstIdx] / (carrier.envelope[center] + floor), 0.06f * broadGain, 10.0f * broadGain);
            const Complex rot = peak.rotation * gain;
            splatWindowKernel(0, finalFreq, cPhasorL * rot);
            splatWindowKernel(1, finalFreq, cPhasorR * rot);
        } else {
            const float invPeakMass = 1.0f / std::max(peak.mass, kFloor);
            const float ampL = std::abs(cPhasorL);
            const float ampR = std::abs(cPhasorR);
            const Complex stereoRel = (ampL > kFloor && ampR > kFloor)
                                          ? ((cPhasorR / ampR) * std::conj(cPhasorL / ampL))
                                          : Complex{1.0f, 0.0f};
            while (remC > 1e-9f && gIdx < guide.peakCount) {
                const float move = std::min(remC, remG);
                const float share = std::sqrt(std::clamp(move * invPeakMass, 0.0f, 1.0f));
                const float dstFreq = std::clamp(guide.peaks[gIdx].frequency, 1.0f, maxBin);
                const float rawTarget = peak.frequency * std::pow(dstFreq / peak.frequency, moveToGuide);
                const float maxGlide = 12.0f + 0.55f * peak.frequency;
                const float desiredShift = std::clamp(rawTarget - peak.frequency, -maxGlide, maxGlide);
                const float finalFreq = std::clamp(peak.frequency + desiredShift, 1.0f, maxBin);
                avgShift += desiredShift * move;
                weightSum += move;

                const auto dstIdx = std::clamp<size_t>(static_cast<size_t>(std::lround(finalFreq)), 1, bins - 1);
                const float gain = std::clamp(
                    glideEnv[dstIdx] / (carrier.envelope[center] + floor), 0.06f * broadGain, 10.0f * broadGain);

                if (move >= 0.92f * peak.mass || std::abs(desiredShift - peak.shift) < 0.35f) {
                    const Complex chunkRot = peak.rotation * std::polar(gain * share, nota::math::halfPi<float> *
                                                                                          (desiredShift - peak.shift));
                    splatWindowKernel(0, finalFreq, cPhasorL * chunkRot);
                    splatWindowKernel(1, finalFreq, cPhasorR * chunkRot);
                } else {
                    // Per-destination coherent phase propagation (stepped at most once per hop) prevents WOLA cancellation.
                    if (phaseStepped[dstIdx] == 0.0f) {
                        dstPhases[dstIdx] = std::remainder(
                            dstPhases[dstIdx] + nota::math::halfPi<float> * finalFreq, nota::math::tau<float>);
                        phaseStepped[dstIdx] = 1.0f;
                    }
                    const Complex unitL = std::polar(gain * share, dstPhases[dstIdx]);
                    splatWindowKernel(0, finalFreq, unitL * ampL);
                    splatWindowKernel(1, finalFreq, (unitL * stereoRel) * ampR);
                }

                remC -= move;
                remG -= move;
                if (remG <= 1e-9f) {
                    ++gIdx;
                    if (gIdx < guide.peakCount) remG = guide.peaks[gIdx].mass;
                }
            }
            const float meanShift = weightSum > 1e-9f ? (avgShift / weightSum) : 0.0f;
            peak.shift =
                (peak.shift == 0.0f || moveToGuide == 0.0f) ? meanShift : std::lerp(peak.shift, meanShift, 0.62f);
            if (moveToGuide == 0.0f) {
                peak.rotation = {1.0f, 0.0f};
            } else {
                peak.rotation *= std::polar(1.0f, nota::math::halfPi<float> * peak.shift);
                peak.rotation /= std::max(std::abs(peak.rotation), 1e-9f);
            }
        }

        // Preserve non-tonal residual energy within the basin via Envelope Glide.
        for (; first < hi; ++first) {
            const float resC = 1.0f - carrier.tonality[first];
            const float resG = 1.0f - guide.tonality[first];
            if (resC <= 0.05f && resG <= 0.05f) continue;
            const float targetE = glideEnv[first];
            const float carG = std::clamp(targetE / (carrier.envelope[first] + floor), 0.05f, 8.0f) * resC * m;
            const float guiG = std::clamp(targetE / (guide.envelope[first] + floor), 0.05f, 8.0f) * resG * (1.0f - m);
            for (size_t ch = 0; ch < 2; ++ch) {
                hybrid[ch][first] += carrier.bins[ch][first] * carG + guide.bins[ch][first] * guiG;
            }
        }
    }
    morphResidualRange(bins);
    applyTransientPhaseReset(guide, carrier, m, 0.75f, hybrid);
}

void FusionMorphPath::applyIdentityPhaseLock(const Frame& src, size_t direction, Spectrum& target) noexcept {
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
                const float lockW = tone * 0.7f;
                const Complex blended = target[ch][k] * (1.0f - lockW) + locked * lockW;
                const float bm = std::abs(blended);
                target[ch][k] = bm > kFloor ? (blended * (mag / bm)) : locked;
            }
        }
    }
}

void FusionMorphPath::applyBlendedIdentityPhaseLock(
    const Frame& guide, const Frame& carrier, float carrierWeight, size_t direction, Spectrum& target) noexcept {
    const float wC = std::clamp(carrierWeight, 0.0f, 1.0f);
    if (wC <= 1e-4f) {
        applyIdentityPhaseLock(guide, direction, target);
        return;
    }
    if (wC >= 1.0f - 1e-4f) {
        applyIdentityPhaseLock(carrier, direction, target);
        return;
    }

    const auto bins = static_cast<size_t>(activeWin_ / 2);
    // Move pre-allocated convSpecA/convSpecB into local stereo scratch (strictly zero heap allocation, AR-6).
    Spectrum carTarget{std::move(s_->convSpecA), std::move(s_->convSpecB)};
    for (size_t k = 1; k < bins; ++k) {
        carTarget[0][k] = target[0][k];
        carTarget[1][k] = target[1][k];
    }
    applyIdentityPhaseLock(guide, direction, target);
    applyIdentityPhaseLock(carrier, direction, carTarget);

    for (size_t ch = 0; ch < 2; ++ch) {
        for (size_t k = 1; k < bins; ++k) {
            const Complex a = target[ch][k];
            const Complex b = carTarget[ch][k];
            const float mA = std::abs(a);
            const float mB = std::abs(b);
            if (mA <= kFloor && mB <= kFloor) {
                target[ch][k] = {};
                continue;
            }
            const float mag = std::lerp(mA, mB, wC);
            if (mA <= kFloor) {
                target[ch][k] = (b / mB) * mag;
            } else if (mB <= kFloor) {
                target[ch][k] = (a / mA) * mag;
            } else {
                const Complex uA = a / mA;
                const Complex uB = b / mB;
                const Complex rel = uB * std::conj(uA);
                float delta = std::arg(rel);
                if (rel.real() < -0.9995f && std::abs(rel.imag()) < 1e-3f) delta = nota::math::pi<float>;
                target[ch][k] = uA * std::polar(mag, delta * wC);
            }
        }
    }
    // Restore shared scratch vectors (no reallocation, same capacity preserved).
    s_->convSpecA = std::move(carTarget[0]);
    s_->convSpecB = std::move(carTarget[1]);
}

} // namespace nota::devices::fusion
