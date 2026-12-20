// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionTransientOut — implementation of parallel transients, 3-channel aligned mixer & soft-knee limiter.

#include "FusionTransientOut.h"
#include "FusionParams.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <nota/math/Constants.h>
#include <nota/dsp/primitives/SvfFilter.h>

namespace nota::devices::fusion {

void FusionTransientOut::OnsetDetector::prepare(double sr) {
    bassHp.setSampleRate(sr);
    bassHp.setParams(180.0f, nota::math::invSqrt2<float>, dsp::SvfFilter::Mode::HighPass);
    reset();
}

void FusionTransientOut::OnsetDetector::reset() noexcept {
    bassHp.reset();
    fastEnv = 0.0f;
    slowEnv = 0.0f;
    gate = 0.0f;
}

float FusionTransientOut::OnsetDetector::detect(
    float l, float r, int32_t mode, float lengthMs, float sens, double sr) noexcept {
    // High-pass side-detector reduces bass-band sensitivity so low fundamentals do not false-trigger
    const float mono = 0.5f * (l + r);
    const float hp = bassHp.process(mono);
    const float side = std::abs(hp) + 0.22f * std::abs(mono - hp);

    const bool fine = (mode == 1);
    const float fastAtk = static_cast<float>(std::exp(-1.0 / ((fine ? 0.00025 : 0.0005) * sr)));
    const float fastRel = static_cast<float>(std::exp(-1.0 / ((fine ? 0.0035 : 0.009) * sr)));
    const float slowPole = static_cast<float>(std::exp(-1.0 / ((fine ? 0.009 : 0.028) * sr)));

    fastEnv = side > fastEnv ? side + fastAtk * (fastEnv - side) : side + fastRel * (fastEnv - side);
    slowEnv = side + slowPole * (slowEnv - side);

    const float ratioThresh = (fine ? 1.12f : 1.35f) + (1.0f - std::clamp(sens, 0.0f, 1.0f)) * 1.4f;
    const float diff = fastEnv - slowEnv * ratioThresh;
    const float target =
        diff > 1e-5f ? std::clamp(diff / std::max(fastEnv, 1e-4f) * (fine ? 2.8f : 2.2f), 0.0f, 1.0f) : 0.0f;

    const float gateAtk = static_cast<float>(std::exp(-1.0 / (0.0003 * sr)));
    const float gateRel =
        static_cast<float>(std::exp(-1.0 / (std::max(0.002, static_cast<double>(lengthMs) * 0.001) * sr)));
    gate = target > gate ? target + gateAtk * (gate - target) : target + gateRel * (gate - target);
    return std::clamp(gate, 0.0f, 1.0f);
}

void FusionTransientOut::TransientFormant::prepare(double sampleRate) {
    pole = static_cast<float>(std::exp(-1.0 / (0.008 * sampleRate)));
    for (size_t i = 0; i < bands.size(); ++i) {
        const double t = static_cast<double>(i) / static_cast<double>(bandCount - 1);
        const float frequency = static_cast<float>(std::min(0.46 * sampleRate, 45.0 * std::pow(400.0, t)));
        bands[i].setSampleRate(sampleRate);
        bands[i].setParams(frequency, 2.2f, dsp::SvfFilter::Mode::BandPass);
    }
}

void FusionTransientOut::TransientFormant::reset() noexcept {
    envelope.fill(0.0f);
    for (auto& band : bands) band.reset();
}

float FusionTransientOut::TransientFormant::process(float sample, float semitones) noexcept {
    std::array<float, bandCount> values{};
    for (size_t i = 0; i < bands.size(); ++i) {
        values[i] = bands[i].process(sample);
        const float magnitude = std::abs(values[i]);
        envelope[i] = magnitude + pole * (envelope[i] - magnitude);
    }

    constexpr float bandsPerSemitone = 0.22173899f; // (24 - 1) / (12 * log2(18000 / 45))
    const float shift = semitones * bandsPerSemitone;
    float result = sample;
    for (size_t i = 0; i < bands.size(); ++i) {
        const float source = std::clamp(static_cast<float>(i) - shift, 0.0f, static_cast<float>(bandCount - 1));
        const auto first = static_cast<size_t>(source);
        const float level = std::lerp(
            envelope[first], envelope[std::min(first + 1, bandCount - 1)], source - static_cast<float>(first));
        const float gain = std::clamp((level + 1e-4f) / (envelope[i] + 1e-4f), 0.25f, 4.0f);
        result += values[i] * ((gain - 1.0f) * 0.35f);
    }
    return result;
}

void FusionTransientOut::prepare(double sr) {
    sr_ = sr > 8000.0 ? sr : 44100.0;
    detA_.prepare(sr_);
    detB_.prepare(sr_);
    for (auto& formant : transientFormant_) formant.prepare(sr_);

    const size_t cap = static_cast<size_t>(kDelayCap * 2);
    delayRawDryA_.assign(cap, 0.0f);
    delayDirA_.assign(cap, 0.0f);
    delayDirB_.assign(cap, 0.0f);
    delayTrA_.assign(cap, 0.0f);
    delayTrB_.assign(cap, 0.0f);

    for (auto& mc : mixCh_) {
        for (size_t ch = 0; ch < 2; ++ch) {
            mc.hp[ch].setSampleRate(sr_);
            mc.hp[ch].setParams(20.0f, nota::math::invSqrt2<float>, dsp::SvfFilter::Mode::HighPass);
            mc.lp[ch].setSampleRate(sr_);
            mc.lp[ch].setParams(20000.0f, nota::math::invSqrt2<float>, dsp::SvfFilter::Mode::LowPass);
        }
        mc.lastLowNorm = -1.0f;
        mc.lastHighNorm = -1.0f;
    }

    prepared_ = true;
    reset();
}

void FusionTransientOut::reset() noexcept {
    writePos_ = 0;
    trDrainRem_ = 0;
    detA_.reset();
    detB_.reset();
    for (auto& formant : transientFormant_) formant.reset();
    std::fill(delayRawDryA_.begin(), delayRawDryA_.end(), 0.0f);
    std::fill(delayDirA_.begin(), delayDirA_.end(), 0.0f);
    std::fill(delayDirB_.begin(), delayDirB_.end(), 0.0f);
    std::fill(delayTrA_.begin(), delayTrA_.end(), 0.0f);
    std::fill(delayTrB_.begin(), delayTrB_.end(), 0.0f);
    for (auto& mc : mixCh_) {
        for (size_t ch = 0; ch < 2; ++ch) {
            mc.hp[ch].reset();
            mc.lp[ch].reset();
        }
        mc.hpMix = 0.0f;
        mc.lpMix = 0.0f;
    }
    limEnv_ = 1.0f;
    lastGrDb_ = 0.0f;
    lastTrActivity_ = 0.0f;
    ctrlCounter_ = 0;
}

void FusionTransientOut::splitAndStoreInputs(float rawDryAL, float rawDryAR, float aL, float aR, float bL, float bR,
    const TransientControls& tr, float& resAL, float& resAR, float& resBL, float& resBR) noexcept {
    if (!prepared_) {
        resAL = aL;
        resAR = aR;
        resBL = bL;
        resBR = bR;
        return;
    }

    float trAL = 0.0f, trAR = 0.0f, trBL = 0.0f, trBR = 0.0f;
    if (tr.enabled) {
        const float gA = detA_.detect(aL, aR, tr.mode, tr.lengthMs, tr.sensitivity, sr_);
        const float gB = detB_.detect(bL, bR, tr.mode, tr.lengthMs, tr.sensitivity, sr_);
        trAL = aL * gA;
        trAR = aR * gA;
        trBL = bL * gB;
        trBR = bR * gB;
        resAL = aL - trAL;
        resAR = aR - trAR;
        resBL = bL - trBL;
        resBR = bR - trBR;
        lastTrActivity_ = std::max(gA, gB);
        trDrainRem_ = static_cast<uint64_t>(kDelayCap);
    } else {
        resAL = aL;
        resAR = aR;
        resBL = bL;
        resBR = bR;
        lastTrActivity_ *= 0.999f;
    }

    const size_t slot = static_cast<size_t>((writePos_ % static_cast<uint64_t>(kDelayCap)) * 2);
    delayRawDryA_[slot] = rawDryAL;
    delayRawDryA_[slot + 1] = rawDryAR;
    delayDirA_[slot] = aL;
    delayDirA_[slot + 1] = aR;
    delayDirB_[slot] = bL;
    delayDirB_[slot + 1] = bR;
    delayTrA_[slot] = trAL;
    delayTrA_[slot + 1] = trAR;
    delayTrB_[slot] = trBL;
    delayTrB_[slot + 1] = trBR;
}

void FusionTransientOut::mixAndFinish(float latencySamples, float morphL, float morphR, float padMorph, float padDir,
    const TransientControls& tr, const OutputControls& out, float& finalL, float& finalR) noexcept {
    const float clampedLat = std::clamp(latencySamples, 0.0f, static_cast<float>(kDelayCap - 2));
    const auto lat0 = static_cast<uint64_t>(clampedLat);
    const float frac = clampedLat - static_cast<float>(lat0);
    const uint64_t cap = static_cast<uint64_t>(kDelayCap);
    const size_t rSlot0 = static_cast<size_t>(((writePos_ + cap - (lat0 % cap)) % cap) * 2u);
    const size_t rSlot1 = static_cast<size_t>(((writePos_ + cap - ((lat0 + 1u) % cap)) % cap) * 2u);
    ++writePos_;

    auto readTap = [&](const std::vector<float>& buf, float& outL, float& outR) noexcept {
        if (frac <= 1e-6f) {
            outL = buf[rSlot0];
            outR = buf[rSlot0 + 1u];
        } else {
            outL = std::lerp(buf[rSlot0], buf[rSlot1], frac);
            outR = std::lerp(buf[rSlot0 + 1u], buf[rSlot1 + 1u], frac);
        }
    };

    float rawDryAL = 0.0f, rawDryAR = 0.0f, dirAL = 0.0f, dirAR = 0.0f, dirBL = 0.0f, dirBR = 0.0f;
    readTap(delayRawDryA_, rawDryAL, rawDryAR);
    readTap(delayDirA_, dirAL, dirAR);
    readTap(delayDirB_, dirBL, dirBR);

    // Recombine delayed transients weighted by the 4-corner pad coordinates.
    // Continue draining stored transients after switching off so attacks already
    // removed from the morph input are not dropped while waiting in the delay ring.
    float mChL = morphL;
    float mChR = morphR;
    const bool drainTr = tr.enabled || trDrainRem_ > 0;
    if (!tr.enabled && trDrainRem_ > 0) --trDrainRem_;
    if (drainTr) {
        float trAL = 0.0f, trAR = 0.0f, trBL = 0.0f, trBR = 0.0f;
        readTap(delayTrA_, trAL, trAR);
        readTap(delayTrB_, trBL, trBR);
        if (trAL != 0.0f || trAR != 0.0f || trBL != 0.0f || trBR != 0.0f) {
            const float m = std::clamp(padMorph, 0.0f, 1.0f);
            const float d = std::clamp(padDir, 0.0f, 1.0f);
            const float cDir = std::cos(nota::math::halfPi<float> * d);
            const float sDir = std::sin(nota::math::halfPi<float> * d);
            const float uTrL = (1.0f - m) * trAL + m * trBL;
            const float uTrR = (1.0f - m) * trAR + m * trBR;
            const float vTrL = (1.0f - m) * trBL + m * trAL;
            const float vTrR = (1.0f - m) * trBR + m * trAR;
            const float amount = 1.0f + (tr.amount - 1.0f) * 4.0f * m * (1.0f - m);
            float trL = (cDir * uTrL + sDir * vTrL) * amount;
            float trR = (cDir * uTrR + sDir * vTrR) * amount;
            if (tr.shiftTransients && tr.formantOn && std::abs(tr.formantSemitones) > 1e-3f) {
                trL = transientFormant_[0].process(trL, tr.formantSemitones);
                trR = transientFormant_[1].process(trR, tr.formantSemitones);
            }
            mChL += trL;
            mChR += trR;
        }
    }

    // Control-rate filter coefficient refresh (every 16 samples)
    if ((ctrlCounter_ & 15) == 0) {
        for (size_t c = 0; c < 3; ++c) {
            auto& mc = mixCh_[c];
            const auto& cc = out.ch[c];
            if (std::abs(cc.lowCutNorm - mc.lastLowNorm) > 1e-4f) {
                mc.lastLowNorm = cc.lowCutNorm;
                const float fc = expMap(cc.lowCutNorm, 20.0, 2000.0);
                mc.hp[0].setParams(fc, nota::math::invSqrt2<float>, dsp::SvfFilter::Mode::HighPass);
                mc.hp[1].setParams(fc, nota::math::invSqrt2<float>, dsp::SvfFilter::Mode::HighPass);
            }
            if (std::abs(cc.highCutNorm - mc.lastHighNorm) > 1e-4f) {
                mc.lastHighNorm = cc.highCutNorm;
                const float fc = expMap(cc.highCutNorm, 200.0, std::min(20000.0, 0.47 * sr_));
                mc.lp[0].setParams(fc, nota::math::invSqrt2<float>, dsp::SvfFilter::Mode::LowPass);
                mc.lp[1].setParams(fc, nota::math::invSqrt2<float>, dsp::SvfFilter::Mode::LowPass);
            }
        }
    }
    ++ctrlCounter_;

    const bool anySolo = out.ch[0].solo || out.ch[1].solo || out.ch[2].solo;
    const std::array<float, 3> inL{{mChL, dirAL, dirBL}};
    const std::array<float, 3> inR{{mChR, dirAR, dirBR}};

    float sumL = 0.0f;
    float sumR = 0.0f;
    const float gainPole = static_cast<float>(std::exp(-1.0 / (0.004 * sr_)));
    const float cutPole = static_cast<float>(std::exp(-1.0 / (0.006 * sr_)));
    for (size_t c = 0; c < 3; ++c) {
        const auto& cc = out.ch[c];
        auto& mc = mixCh_[c];
        const bool audible = anySolo ? (cc.solo && !cc.mute) : !cc.mute;
        const float targetGain = audible ? cc.gainLin : 0.0f;
        mc.smoothGain = targetGain + gainPole * (mc.smoothGain - targetGain);

        // Keep cut filters continuously warm and fade smoothly at the bypass boundary
        // so enabling a cut cannot click or replay stale samples.
        const float hpTarget =
            cc.lowCutNorm > 0.005f ? std::clamp((cc.lowCutNorm - 0.005f) / 0.020f, 0.0f, 1.0f) : 0.0f;
        const float lpTarget =
            cc.highCutNorm < 0.995f ? std::clamp((0.995f - cc.highCutNorm) / 0.020f, 0.0f, 1.0f) : 0.0f;
        mc.hpMix = hpTarget + cutPole * (mc.hpMix - hpTarget);
        mc.lpMix = lpTarget + cutPole * (mc.lpMix - lpTarget);
        if (hpTarget == 0.0f && mc.hpMix <= 1e-6f) mc.hpMix = 0.0f;
        if (lpTarget == 0.0f && mc.lpMix <= 1e-6f) mc.lpMix = 0.0f;

        const float hpL = mc.hp[0].process(inL[c]);
        const float hpR = mc.hp[1].process(inR[c]);
        float xL = mc.hpMix > 0.0f ? std::lerp(inL[c], hpL, mc.hpMix) : inL[c];
        float xR = mc.hpMix > 0.0f ? std::lerp(inR[c], hpR, mc.hpMix) : inR[c];
        const float lpL = mc.lp[0].process(xL);
        const float lpR = mc.lp[1].process(xR);
        if (mc.lpMix > 0.0f) {
            xL = std::lerp(xL, lpL, mc.lpMix);
            xR = std::lerp(xR, lpR, mc.lpMix);
        }
        if (mc.smoothGain <= 1e-7f) continue;

        sumL += xL * mc.smoothGain;
        sumR += xR * mc.smoothGain;
    }

    sumL *= out.outputGainLin;
    sumR *= out.outputGainLin;

    // Soft-knee ceiling limiter (-0.1 dBFS ceiling = 0.988553f)
    if (out.limiterOn) {
        constexpr float kCeiling = 0.988553f;
        constexpr float kKneeStart = 0.75f;
        const float peak = std::max(std::abs(sumL), std::abs(sumR));
        float targetGain = 1.0f;
        if (peak > kKneeStart) {
            if (peak <= kCeiling * 1.25f) {
                const float t = (peak - kKneeStart) / (kCeiling * 1.25f - kKneeStart);
                const float softPeak = kKneeStart + (kCeiling - kKneeStart) * (t * (2.0f - t));
                targetGain = std::min(1.0f, softPeak / peak);
            } else {
                targetGain = kCeiling / peak;
            }
        }
        const float relPole = static_cast<float>(std::exp(-1.0 / (0.060 * sr_)));
        limEnv_ = targetGain < limEnv_ ? targetGain : (targetGain + relPole * (limEnv_ - targetGain));
        sumL = std::clamp(sumL * limEnv_, -kCeiling, kCeiling);
        sumR = std::clamp(sumR * limEnv_, -kCeiling, kCeiling);
        lastGrDb_ = limEnv_ < 0.999f ? -20.0f * std::log10(std::max(limEnv_, 1e-4f)) : 0.0f;
    } else {
        limEnv_ = 1.0f;
        lastGrDb_ = 0.0f;
    }

    const float dw = std::clamp(out.dryWet, 0.0f, 1.0f);
    finalL = rawDryAL * (1.0f - dw) + sumL * dw;
    finalR = rawDryAR * (1.0f - dw) + sumR * dw;
}

} // namespace nota::devices::fusion
