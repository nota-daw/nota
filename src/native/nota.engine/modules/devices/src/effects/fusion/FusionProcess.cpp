// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Fusion.h"
#include "FusionMorphDsp.h"
#include "FusionParams.h"
#include "FusionTransientOut.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <nota/math/Constants.h>

namespace nota::devices {

namespace {
inline float sanitizeSample(float x) noexcept {
    return std::isfinite(x) ? std::clamp(x, -64.0f, 64.0f) : 0.0f;
}
} // namespace

void Fusion::process(float* buf, int32_t frames) {
    if (!buf || frames <= 0 || bypassed()) return;
    if (!prepared_) return;
    if (wakeRequested_.exchange(false, std::memory_order_acq_rel)) wake();
    const auto timer = blockTimer(frames, sr_);

    const bool hasScRoute = (renderedSidechainSource() >= 0 && scFrames_ >= frames && scBuf_ != nullptr);
    const float* sc = hasScRoute ? scBuf_ : nullptr;
    const bool hasPreview = (!sc && pvBuf_ != nullptr && pvFrames_ >= frames);
    if (hasPreview) sc = pvBuf_;
    scBuf_ = nullptr;
    pvBuf_ = nullptr;
    scFrames_ = 0;
    pvFrames_ = 0;

    const float scTrim = static_cast<float>(std::pow(10.0, static_cast<double>(renderedSidechainGain()) / 20.0));

    fusion::MorphControls mCtl{};
    mCtl.algo = fusion::discreteOf(getParam(fusion::Algorithm), fusion::kAlgoCount);
    mCtl.res = fusion::discreteOf(getParam(fusion::Resolution), 3);
    mCtl.detail = getParam(fusion::Detail);
    mCtl.gamma = getParam(fusion::Gamma);
    mCtl.crest = getParam(fusion::Crest);
    mCtl.bleed = getParam(fusion::Bleed);
    mCtl.bleedReleaseMs = fusion::expMap(getParam(fusion::BleedRelease), 10.0, 1000.0);
    mCtl.ring = getParam(fusion::Ring);
    mCtl.formantOn = getParam(fusion::FormantOn) >= 0.5f;
    mCtl.formantSemitones = (getParam(fusion::FormantShift) - 0.5f) * 48.0f;
    mCtl.transportPlaying = transportPlaying_;
    mCtl.beatPos = beatStart_;
    mCtl.samplesPerBeat = samplesPerBeat_;

    fusion::TransientControls trCtl{};
    trCtl.enabled = getParam(fusion::TransientOn) >= 0.5f;
    trCtl.mode = fusion::discreteOf(getParam(fusion::TransientMode), 2);
    trCtl.lengthMs = fusion::expMap(getParam(fusion::TransientLength), 2.0, 80.0);
    trCtl.sensitivity = getParam(fusion::TransientSens);
    trCtl.amount = getParam(fusion::TransientAmount) * 2.0f;
    trCtl.shiftTransients = getParam(fusion::FormantTransients) >= 0.5f;
    trCtl.formantOn = mCtl.formantOn;
    trCtl.formantSemitones = mCtl.formantSemitones;

    fusion::OutputControls outCtl{};
    for (int32_t c = 0; c < 3; ++c) {
        const int32_t base = fusion::MixMorphGain + c * 5;
        outCtl.ch[static_cast<size_t>(c)] = {
            fusion::mixerLevelToLin(getParam(base)),
            getParam(base + 1) >= 0.5f,
            getParam(base + 2) >= 0.5f,
            getParam(base + 3),
            getParam(base + 4),
        };
    }
    outCtl.limiterOn = getParam(fusion::LimiterOn) >= 0.5f;

    const float targetMorph = getParam(fusion::Morph);
    const float targetDir = getParam(fusion::Direction);
    const float targetGainA = fusion::dbToLinBipolar24(getParam(fusion::GainA));
    const float targetGainB = fusion::dbToLinBipolar24(getParam(fusion::GainB));
    const float targetOutGain = fusion::dbToLinBipolar24(getParam(fusion::OutputGain));
    const float targetDryWet = getParam(fusion::DryWet);

    if (snap_) {
        smoothMorph_ = targetMorph;
        smoothDir_ = targetDir;
        smoothGainA_ = targetGainA;
        smoothGainB_ = targetGainB;
        smoothOutGain_ = targetOutGain;
        smoothDryWet_ = targetDryWet;
        snap_ = false;
    }

    const float paramPole = static_cast<float>(std::exp(-1.0 / (0.008 * sr_)));
    const float presAtk = static_cast<float>(std::exp(-1.0 / (0.003 * sr_)));
    const double presRelSec =
        mCtl.algo == fusion::AlgoResonate ? (0.25 + 2.8 * static_cast<double>(mCtl.ring * mCtl.ring)) : 0.180;
    const float presRel = static_cast<float>(std::exp(-1.0 / (presRelSec * sr_)));

    float peakAL = 0.0f, peakAR = 0.0f, peakBL = 0.0f, peakBR = 0.0f, peakOutL = 0.0f, peakOutR = 0.0f;
    const bool hasAux = (sc != nullptr);

    const uint64_t settleSamples = std::max<uint64_t>(
        static_cast<uint64_t>(latencySamples() + fusion::kMaxWindow), static_cast<uint64_t>(0.5 * sr_));

    for (int32_t i = 0; i < frames; ++i) {
        const float rawAL = sanitizeSample(buf[2 * i]);
        const float rawAR = sanitizeSample(buf[2 * i + 1]);
        const float scRawL = sc ? sanitizeSample(sc[2 * i]) * scTrim : 0.0f;
        const float scRawR = sc ? sanitizeSample(sc[2 * i + 1]) * scTrim : 0.0f;

        if (idle_) {
            if (std::abs(rawAL) <= 1e-9f && std::abs(rawAR) <= 1e-9f && std::abs(scRawL) <= 1e-9f &&
                std::abs(scRawR) <= 1e-9f) {
                buf[2 * i] = 0.0f;
                buf[2 * i + 1] = 0.0f;
                morphDsp_.syncClock(morphDsp_.clock() + 1);
                continue;
            }
            wake();
        }

        smoothMorph_ = targetMorph + paramPole * (smoothMorph_ - targetMorph);
        smoothDir_ = targetDir + paramPole * (smoothDir_ - targetDir);
        smoothGainA_ = targetGainA + paramPole * (smoothGainA_ - targetGainA);
        smoothGainB_ = targetGainB + paramPole * (smoothGainB_ - targetGainB);
        smoothOutGain_ = targetOutGain + paramPole * (smoothOutGain_ - targetOutGain);
        smoothDryWet_ = targetDryWet + paramPole * (smoothDryWet_ - targetDryWet);

        const float aL = rawAL * smoothGainA_;
        const float aR = rawAR * smoothGainA_;
        const float bL = hasAux ? scRawL * smoothGainB_ : 0.0f;
        const float bR = hasAux ? scRawR * smoothGainB_ : 0.0f;
        peakAL = std::max(peakAL, std::abs(aL));
        peakAR = std::max(peakAR, std::abs(aR));
        peakBL = std::max(peakBL, std::abs(bL));
        peakBR = std::max(peakBR, std::abs(bR));

        const float magA = std::max(std::abs(aL), std::abs(aR));
        const float magB = std::max(std::abs(bL), std::abs(bR));
        envPresA_ = magA > envPresA_ ? magA + presAtk * (envPresA_ - magA) : magA + presRel * (envPresA_ - magA);
        envPresB_ = magB > envPresB_ ? magB + presAtk * (envPresB_ - magB) : magB + presRel * (envPresB_ - magB);

        float resAL = aL, resAR = aR, resBL = bL, resBR = bR;
        trOutDsp_.splitAndStoreInputs(rawAL, rawAR, aL, aR, bL, bR, trCtl, resAL, resAR, resBL, resBR);

        const float interior = 4.0f * smoothMorph_ * (1.0f - smoothMorph_);
        const float presA = std::clamp((envPresA_ - 0.0001f) / 0.0008f, 0.0f, 1.0f);
        const float presB = std::clamp((envPresB_ - 0.0001f) / 0.0008f, 0.0f, 1.0f);

        // When AUX is silent in interior morph positions, tend smoothly toward A; corners stay exact
        mCtl.morph = smoothMorph_ * (1.0f - interior * (1.0f - presB));
        mCtl.direction = smoothDir_;
        mCtl.beatPos = beatStart_ + static_cast<double>(i) / samplesPerBeat_;

        float uL = 0.0f, uR = 0.0f, vL = 0.0f, vR = 0.0f;
        morphDsp_.processSample(resAL, resAR, resBL, resBR, mCtl, uL, uR, vL, vR);

        const float lat = morphDsp_.effectiveLatency();
        float outL = 0.0f, outR = 0.0f;
        if (!hasAux) {
            // Pass Input A through unchanged at unity gain (delayed only by active latency)
            fusion::OutputControls passCtl{};
            passCtl.dryWet = 0.0f;
            passCtl.limiterOn = false;
            trOutDsp_.mixAndFinish(lat, 0.0f, 0.0f, 0.0f, 0.0f, trCtl, passCtl, outL, outR);
        } else {
            const float effDir = smoothDir_ * (1.0f - interior * (1.0f - presB));
            const float cDir = std::cos(nota::math::halfPi<float> * effDir);
            const float sDir = std::sin(nota::math::halfPi<float> * effDir);
            const float aGate = 1.0f - interior * (1.0f - presA);
            const float morphL = (cDir * uL + sDir * vL) * aGate;
            const float morphR = (cDir * uR + sDir * vR) * aGate;

            outCtl.outputGainLin = smoothOutGain_;
            outCtl.dryWet = smoothDryWet_;
            trOutDsp_.mixAndFinish(lat, morphL, morphR, mCtl.morph, effDir, trCtl, outCtl, outL, outR);
        }

        outL = sanitizeSample(outL);
        outR = sanitizeSample(outR);
        buf[2 * i] = outL;
        buf[2 * i + 1] = outR;
        peakOutL = std::max(peakOutL, std::abs(outL));
        peakOutR = std::max(peakOutR, std::abs(outR));

        if (!morphDsp_.isTransitioning() && std::abs(rawAL) < 3e-5f && std::abs(rawAR) < 3e-5f &&
            std::abs(bL) < 3e-5f && std::abs(bR) < 3e-5f && std::abs(outL) < 3e-5f && std::abs(outR) < 3e-5f) {
            if (++quietSamples_ >= settleSamples) idle_ = true;
        } else {
            quietSamples_ = 0;
        }
    }

    const float decay = static_cast<float>(std::exp(-static_cast<double>(frames) / (0.300 * sr_)));
    auto updatePeak = [&](fusion::TeleSlot s, float pk) {
        const float prev = tele_[static_cast<size_t>(s)].load(std::memory_order_relaxed);
        tele_[static_cast<size_t>(s)].store(std::max(pk, prev * decay), std::memory_order_relaxed);
    };
    updatePeak(fusion::S_PeakAL, peakAL);
    updatePeak(fusion::S_PeakAR, peakAR);
    updatePeak(fusion::S_PeakBL, peakBL);
    updatePeak(fusion::S_PeakBR, peakBR);
    updatePeak(fusion::S_PeakOutL, peakOutL);
    updatePeak(fusion::S_PeakOutR, peakOutR);
    tele_[fusion::S_HasAux].store(hasAux ? 1.0f : 0.0f, std::memory_order_relaxed);
    tele_[fusion::S_NoAuxReason].store(hasAux ? 0.0f : 1.0f, std::memory_order_relaxed);
    tele_[fusion::S_LimitingGrDb].store(trOutDsp_.lastLimiterGrDb(), std::memory_order_relaxed);
    tele_[fusion::S_TransientActivity].store(trOutDsp_.lastTransientActivity(), std::memory_order_relaxed);
}

} // namespace nota::devices
