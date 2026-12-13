// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Utility implementation.
// Control-rate math kept std::-exact; silent stretches auto-sleep via isIdle()
// in hangover form (see process()).

#include "Utility.h"
#include <nota/math/Constants.h>

#include "common/DeviceMath.h"
#include "nota/dsp/rt/AutomationRender.h"
#include "nota/dsp/rt/RtAttributes.h"

#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <complex>
#include <cstdio>
#include <string>
#include <mutex>

namespace nota {

Utility::Utility() {
    p_[Gain].store(0.0f);        // 0 dB
    p_[Balance].store(0.0f);     // centre
    p_[Width].store(100.0f);     // 100 %
    p_[ChannelMode].store(0.0f); // Stereo
    p_[MonoFreq].store(120.0f);  // 120 Hz
    p_[MonoBelow].store(0.0f);   // off
    p_[Mute].store(0.0f);
    p_[InvertL].store(0.0f);
    p_[InvertR].store(0.0f);
    p_[WidthMode].store(0.0f); // L/R — the original width law
    p_[MonoSlope].store(0.0f); // 6 dB/oct — the original one-pole
    p_[AutoMatch].store(0.0f);
    p_[MatchTo].store(0.0f); // the input
    p_[Target].store(-14.0f);
    p_[Meter].store(0.0f); // LUFS-S
    p_[TpLimit].store(0.0f);
    p_[TpCeiling].store(-1.0f);
    p_[View].store(0.0f); // L
    initTpCoefs();
    clearHistory();
}

void Utility::setSampleRate(double sr, int32_t /*maxBlock*/) {
    std::lock_guard<std::mutex> lock(mx_);
    initTpCoefs();
    sr_ = sr > 0 ? sr : 44100.0;
    computeKWeighting();
    blockLen_ = std::max(1, static_cast<int>(std::lround(sr_ * 0.1)));
    fftN_ = sr_ > 50000.0 ? 8192 : 4096;
    size_t ring = 1;
    while (ring < static_cast<size_t>(sr_ * 1.1) + static_cast<size_t>(fftN_)) ring <<= 1;
    ringL_.assign(ring, 0.0f);
    ringR_.assign(ring, 0.0f);
    ringMask_ = static_cast<uint32_t>(ring - 1);
    fft_.resize(fftN_);
    win_.assign(static_cast<size_t>(fftN_), 0.0f);
    tl_.assign(static_cast<size_t>(fftN_), 0.0f);
    tr_.assign(static_cast<size_t>(fftN_), 0.0f);
    fl_.assign(static_cast<size_t>(fftN_) / 2, {});
    fr_.assign(static_cast<size_t>(fftN_) / 2, {});
    winSum_ = 0.0;
    for (int i = 0; i < fftN_; ++i) {
        win_[static_cast<size_t>(i)] =
            static_cast<float>(0.5 - 0.5 * std::cos(2.0 * nota::math::pi<double> * i / fftN_));
        winSum_ += win_[static_cast<size_t>(i)];
    }
    lastAnaS_ = -1.0;
    srA_.store(static_cast<float>(sr_), std::memory_order_relaxed);
    curMonoHz_ = -1.0f;
    first_ = true;
    quietSec_ = 0.0;
    idle_ = false;
    resetDsp();
    resetMeters();
}

void Utility::deviceAction(int32_t id, int32_t, float) {
    if (id == A_GainMatch) gainMatch();
    else if (id == A_ResetMeters)
        resetReq_.store(true, std::memory_order_relaxed);
    wake();
}

void Utility::wake() {
    idle_ = false;
    quietSec_ = 0.0;
}

struct Utility::GainAutomation {
    const dsp::AutomationRenderClock& clock;
    dsp::AutomationRenderCursor curve;
    int32_t offset;
    float db;
    float linear;

    float at(int32_t sample) {
        const float value = curve.valueAt(clock.beatAtOffset(offset + sample));
        if (std::isfinite(value)) {
            const float next = std::clamp(value, -24.0f, 24.0f);
            if (next != db) {
                db = next;
                linear = std::pow(10.0f, db / 20.0f);
            }
        }
        return linear;
    }
};

NOTA_ALWAYS_INLINE float Utility::kweight(KW& s, float x) const {
    const float y1 = kb0_[0] * x + s.z1a;
    s.z1a = kb1_[0] * x - ka1_[0] * y1 + s.z1b;
    s.z1b = kb2_[0] * x - ka2_[0] * y1;
    const float y2 = kb0_[1] * y1 + s.z2a;
    s.z2a = kb1_[1] * y1 - ka1_[1] * y2 + s.z2b;
    s.z2b = kb2_[1] * y1 - ka2_[1] * y2;
    return y2;
}

float Utility::applyTruePeakGuard(float peak, float release) {
    const uint64_t sample = tpGuardSample_++;
    while (
        tpGuardSize_ > 0 && sample - tpGuardWindow_[tpGuardHead_].sample > static_cast<uint64_t>(kTpGuardProtection)) {
        tpGuardHead_ = (tpGuardHead_ + 1) & (kTpGuardCapacity - 1);
        --tpGuardSize_;
    }
    while (tpGuardSize_ > 0 && tpGuardWindow_[(tpGuardHead_ + tpGuardSize_ - 1) & (kTpGuardCapacity - 1)].value <= peak)
        --tpGuardSize_;
    tpGuardWindow_[(tpGuardHead_ + tpGuardSize_) & (kTpGuardCapacity - 1)] = {peak, sample};
    ++tpGuardSize_;
    tpGuardPeak_ = std::max(tpGuardWindow_[tpGuardHead_].value, tpGuardPeak_ * release);
    return tpGuardPeak_;
}

void Utility::initTpCoefs() {
    tpCoefs_ = &dsp::TruePeakMeter::coefs();
    float maxL1 = 1.0f;
    for (const auto& phase : *tpCoefs_) {
        double sum = 0.0;
        for (float v : phase) sum += std::fabs(static_cast<double>(v));
        maxL1 = std::max(maxL1, static_cast<float>(sum));
    }
    // Exact upper bound on the FIR L1 norm (with margin for float rounding): by Holder's
    // inequality, if every sample in the 16-tap window has |x| <= blkOutTp_ * tpInvL1_, the
    // interpolated true peak cannot exceed blkOutTp_.
    tpInvL1_ = 1.0f / (maxL1 * 1.0001f);
}

void Utility::resetTpLimiter() {
    limDet_[0].reset();
    limDet_[1].reset();
    laBuf_.fill(0.0f);
    laW_ = 0;
    tpGuardHead_ = 0;
    tpGuardSize_ = 0;
    tpGuardSample_ = 0;
    tpGuardPeak_ = 0.0f;
    limEnv_ = 1.0f;
}

template <bool Automated>
NOTA_ALWAYS_INLINE void Utility::processBlock(float* buf, int32_t frames, GainAutomation* automation) {
    const auto cpuTimer = blockTimer(frames, sr_);
    if (resetReq_.exchange(false, std::memory_order_relaxed)) resetMeters();

    const int mode = std::clamp(static_cast<int>(std::lround(get(ChannelMode))), 0, 3);
    const bool mute = get(Mute) >= 0.5f;
    const bool invL = get(InvertL) >= 0.5f;
    const bool invR = get(InvertR) >= 0.5f;
    const bool monoOn = get(MonoBelow) >= 0.5f;
    const bool tpOn = get(TpLimit) >= 0.5f;
    const float bal = std::clamp(get(Balance), -1.0f, 1.0f);
    const float gainT = mute        ? 0.0f
                        : Automated ? automation->at(0)
                                    : std::pow(10.0f, std::clamp(get(Gain), -24.0f, 24.0f) / 20.0f);
    const float ceil = std::pow(10.0f, std::clamp(get(TpCeiling), -6.0f, 0.0f) / 20.0f);
    float gm, gs;
    widthGains(gm, gs);
    // Constant-power-ish linear balance: attenuate the opposite side.
    const float gLT = bal <= 0.0f ? 1.0f : 1.0f - bal;
    const float gRT = bal >= 0.0f ? 1.0f : 1.0f + bal;
    const float autoT = autoOn() ? std::pow(10.0f, autoDb_ / 20.0f) : 1.0f;
    if (!autoOn()) autoDb_ = 0.0f;

    const float monoHz = std::clamp(get(MonoFreq), 20.0f, 2000.0f);
    const int slope = std::clamp(static_cast<int>(std::lround(get(MonoSlope))), 0, 2);
    if (monoHz != curMonoHz_ || slope != curSlope_) setCrossover(monoHz, slope);

    if (first_) {
        sGain_ = gainT;
        sGL_ = gLT;
        sGR_ = gRT;
        sGm_ = gm;
        sGs_ = gs;
        sAuto_ = autoT;
        first_ = false;
    }
    const float sm = smCoef_, sa = autoCoef_;
    const float rel = relCoef_;

    const bool inSilent = simd_audio::isSilent(buf, frames * 2);

    // Hangover-form silence bypass (transparency proof): sleep engages only after
    // input AND output stay ≤ −100 dB past the 3 s measurement windows (kIdleSec),
    // so the K-weighting / crossover / limiter states have rung out, the gain
    // smoothers (5/30 ms) and the limiter envelope (80 ms) have converged, and the
    // auto-match ride holds (its reference windows read silence, as in the normal
    // path). The band ring still advances through zeros and the 100 ms block
    // windows advance on silence via endBlock(), so meters, histories, and the
    // ride resume exactly on wake. Buffer untouched: correct output is silence.
    if (inSilent && idle_ && (!Automated || mute)) {
        sGain_ = gainT;
        sGL_ = gLT;
        sGR_ = gRT;
        sGm_ = gm;
        sGs_ = gs;
        sAuto_ = autoT;
        resetTpLimiter();
        tpWasOn_ = tpOn;
        const bool ringOk = !ringL_.empty();
        uint32_t w = ringW_.load(std::memory_order_relaxed);
        if (ringOk) {
            for (int32_t i = 0; i < frames; ++i) {
                ringL_[w & ringMask_] = 0.0f;
                ringR_[w & ringMask_] = 0.0f;
                ++w;
            }
            ringW_.store(w, std::memory_order_release);
        }
        const float g = sGain_ * sAuto_;
        int32_t left = frames;
        while (left > 0) {
            const int32_t take = std::min(left, blockLen_ - blkCount_);
            blkG2_ += static_cast<double>(g) * g * static_cast<double>(take);
            blkCount_ += take;
            left -= take;
            if (blkCount_ >= blockLen_) endBlock();
        }
        const float fall = std::exp(-static_cast<float>(frames) / static_cast<float>(0.3 * sr_)); // ~300 ms peak fall
        inPkA_.store(inPkA_.load(std::memory_order_relaxed) * fall, std::memory_order_relaxed);
        outPkA_.store(outPkA_.load(std::memory_order_relaxed) * fall, std::memory_order_relaxed);
        return;
    }

    if (tpOn != tpWasOn_) {
        resetTpLimiter();
        tpWasOn_ = tpOn;
    }
    const auto& tpCoefs = *tpCoefs_;
    const float guardRel = 1.0f - rel;
    const float tpInvL1 = tpInvL1_;

    const auto snapIfClose = [](float& cur, float target) {
        if (std::fabs(target - cur) < 1e-6f) cur = target;
    };
    if constexpr (!Automated) {
        snapIfClose(sGm_, gm);
        snapIfClose(sGs_, gs);
        snapIfClose(sGL_, gLT);
        snapIfClose(sGR_, gRT);
        snapIfClose(sGain_, gainT);
        snapIfClose(sAuto_, autoT);
    }
    const bool settled =
        !Automated && sGm_ == gm && sGs_ == gs && sGL_ == gLT && sGR_ == gRT && sGain_ == gainT && sAuto_ == autoT;

    float inPk = 0, outPk = 0;
    double sLL = 0, sRR = 0, sLR = 0;
    const bool ringOk = !ringL_.empty();
    uint32_t w = ringW_.load(std::memory_order_relaxed);
    const uint32_t ringMask = ringMask_;
    float* const ringL = ringOk ? ringL_.data() : nullptr;
    float* const ringR = ringOk ? ringR_.data() : nullptr;

    double blkInK = blkInK_, blkOutK = blkOutK_, blkInSq = blkInSq_, blkOutSq = blkOutSq_, blkG2 = blkG2_;
    float blkInPk = blkInPk_, blkOutPk = blkOutPk_, blkOutTp = blkOutTp_, tpThresh = tpThresh_;
    int tpHotL = tpHotL_, tpHotR = tpHotR_, blkCount = blkCount_;
    const int blockLen = blockLen_;

    const auto flushEndBlock = [&]() {
        blkInK_ = blkInK;
        blkOutK_ = blkOutK;
        blkInSq_ = blkInSq;
        blkOutSq_ = blkOutSq;
        blkG2_ = blkG2;
        blkInPk_ = blkInPk;
        blkOutPk_ = blkOutPk;
        blkOutTp_ = blkOutTp;
        tpThresh_ = tpThresh;
        tpHotL_ = tpHotL;
        tpHotR_ = tpHotR;
        blkCount_ = blkCount;
        endBlock();
        blkInK = blkInK_;
        blkOutK = blkOutK_;
        blkInSq = blkInSq_;
        blkOutSq = blkOutSq_;
        blkG2 = blkG2_;
        blkInPk = blkInPk_;
        blkOutPk = blkOutPk_;
        blkOutTp = blkOutTp_;
        tpThresh = tpThresh_;
        tpHotL = tpHotL_;
        tpHotR = tpHotR_;
        blkCount = blkCount_;
    };

    const auto meterIn = [&](float l, float r) NOTA_FORCE_INLINE_LAMBDA {
        const float amax = std::max(std::fabs(l), std::fabs(r));
        inPk = std::max(inPk, amax);
        const float kl = kweight(kIn_[0], l), kr = kweight(kIn_[1], r);
        blkInK += static_cast<double>(kl) * kl + static_cast<double>(kr) * kr;
        blkInSq += static_cast<double>(l) * l + static_cast<double>(r) * r;
        blkInPk = std::max(blkInPk, amax);
    };

    const auto pushTp = [&](dsp::TruePeakMeter& m, int& hot, float x, float ax) NOTA_FORCE_INLINE_LAMBDA {
        if (ax > tpThresh) hot = dsp::TruePeakMeter::kTaps;
        if (hot > 0) {
            --hot;
            const float tp = m.push(x, tpCoefs);
            if (tp > blkOutTp) {
                blkOutTp = tp;
                tpThresh = tp * tpInvL1;
            }
        } else {
            m.advance(x);
        }
    };

    const auto meterOut = [&](float l, float r) NOTA_FORCE_INLINE_LAMBDA {
        const float ol = std::fabs(l), orr = std::fabs(r);
        const float omax = std::max(ol, orr);
        outPk = std::max(outPk, omax);
        sLL += static_cast<double>(l) * l;
        sRR += static_cast<double>(r) * r;
        sLR += static_cast<double>(l) * r;
        const float kl = kweight(kOut_[0], l), kr = kweight(kOut_[1], r);
        blkOutK += static_cast<double>(kl) * kl + static_cast<double>(kr) * kr;
        blkOutSq += static_cast<double>(l) * l + static_cast<double>(r) * r;
        blkOutPk = std::max(blkOutPk, omax);
        pushTp(tpM_[0], tpHotL, l, ol);
        pushTp(tpM_[1], tpHotR, r, orr);
        if (ringOk) {
            const uint32_t idx = w & ringMask;
            ringL[idx] = l;
            ringR[idx] = r;
        }
        ++w;
        if (++blkCount >= blockLen) flushEndBlock();
    };

    if (!tpOn && settled) {
        limEnv_ = 1.0f;
        const float g = sGain_ * sAuto_;
        const double g2 = static_cast<double>(g) * g;
        const float outGL = (invL ? -1.0f : 1.0f) * sGL_ * g;
        const float outGR = (invR ? -1.0f : 1.0f) * sGR_ * g;
        const bool plainStereo = mode == 0 && !monoOn && sGm_ == 1.0f && sGs_ == 1.0f;
        const bool identityAudio = plainStereo && outGL == 1.0f && outGR == 1.0f;
        if (identityAudio) {
            for (int32_t i = 0; i < frames; ++i) {
                const float l = buf[i * 2], r = buf[i * 2 + 1];
                const float ol = std::fabs(l), orr = std::fabs(r), omax = std::max(ol, orr);
                inPk = std::max(inPk, omax);
                outPk = std::max(outPk, omax);
                const float ikl = kweight(kIn_[0], l), ikr = kweight(kIn_[1], r);
                blkInK += static_cast<double>(ikl) * ikl + static_cast<double>(ikr) * ikr;
                const float okl = kweight(kOut_[0], l), okr = kweight(kOut_[1], r);
                blkOutK += static_cast<double>(okl) * okl + static_cast<double>(okr) * okr;
                const double l2 = static_cast<double>(l) * l, r2 = static_cast<double>(r) * r;
                const double sq = l2 + r2;
                sLL += l2;
                sRR += r2;
                sLR += static_cast<double>(l) * r;
                blkInSq += sq;
                blkOutSq += sq;
                blkInPk = std::max(blkInPk, omax);
                blkOutPk = std::max(blkOutPk, omax);
                blkG2 += 1.0;
                pushTp(tpM_[0], tpHotL, l, ol);
                pushTp(tpM_[1], tpHotR, r, orr);
                if (ringOk) {
                    const uint32_t idx = w & ringMask;
                    ringL[idx] = l;
                    ringR[idx] = r;
                }
                ++w;
                if (++blkCount >= blockLen) flushEndBlock();
            }
        } else {
            const float cGm = sGm_, cGs = sGs_;
            for (int32_t i = 0; i < frames; ++i) {
                float l = buf[i * 2], r = buf[i * 2 + 1];
                meterIn(l, r);
                if (!plainStereo) {
                    if (mode == 1) r = l;
                    else if (mode == 2)
                        l = r;
                    else if (mode == 3)
                        std::swap(l, r);
                    float mid = 0.5f * (l + r), side = 0.5f * (l - r);
                    if (monoOn) side = crossover(side);
                    mid *= cGm;
                    side *= cGs;
                    l = mid + side;
                    r = mid - side;
                }
                l *= outGL;
                r *= outGR;
                blkG2 += g2;
                buf[i * 2] = l;
                buf[i * 2 + 1] = r;
                meterOut(l, r);
            }
        }
    } else {
        // Keep the general / true-peak limiter path out of the default settled loop so
        // its register pressure never degrades the common case (instruction gate).
        const auto runGeneral = [&]<bool TpMode>() NOTA_NOINLINE_LAMBDA {
            for (int32_t i = 0; i < frames; ++i) {
                float l = buf[i * 2], r = buf[i * 2 + 1];
                meterIn(l, r);
                if (mode == 1) r = l;
                else if (mode == 2)
                    l = r;
                else if (mode == 3)
                    std::swap(l, r);

                sGm_ += (gm - sGm_) * sm;
                sGs_ += (gs - sGs_) * sm;
                sGL_ += (gLT - sGL_) * sm;
                sGR_ += (gRT - sGR_) * sm;
                const float gainTarget = Automated && !mute && i != 0 ? automation->at(i) : gainT;
                sGain_ += (gainTarget - sGain_) * sm;
                sAuto_ += (autoT - sAuto_) * sa;

                float mid = 0.5f * (l + r), side = 0.5f * (l - r);
                if (monoOn) side = crossover(side);
                mid *= sGm_;
                side *= sGs_;
                l = (mid + side) * sGL_;
                r = (mid - side) * sGR_;
                if (invL) l = -l;
                if (invR) r = -r;
                const float g = sGain_ * sAuto_;
                l *= g;
                r *= g;
                blkG2 += static_cast<double>(g) * g;

                if constexpr (TpMode) {
                    const float dL = std::max(std::fabs(l), limDet_[0].push(l, tpCoefs));
                    const float dR = std::max(std::fabs(r), limDet_[1].push(r, tpCoefs));
                    const float guard = applyTruePeakGuard(std::max(dL, dR), guardRel);
                    limEnv_ = guard > ceil ? ceil / guard : 1.0f;
                    const float dryL = laBuf_[static_cast<size_t>(laW_ * 2)];
                    const float dryR = laBuf_[static_cast<size_t>(laW_ * 2 + 1)];
                    laBuf_[static_cast<size_t>(laW_ * 2)] = l;
                    laBuf_[static_cast<size_t>(laW_ * 2 + 1)] = r;
                    if (++laW_ >= kTpLookahead) laW_ = 0;
                    l = std::clamp(dryL * limEnv_, -ceil, ceil);
                    r = std::clamp(dryR * limEnv_, -ceil, ceil);
                    blkLimMin_ = std::min(blkLimMin_, limEnv_);
                } else {
                    limEnv_ = 1.0f;
                }
                buf[i * 2] = l;
                buf[i * 2 + 1] = r;
                meterOut(l, r);
            }
        };
        if (tpOn) runGeneral.template operator()<true>();
        else
            runGeneral.template operator()<false>();
    }

    blkInK_ = blkInK;
    blkOutK_ = blkOutK;
    blkInSq_ = blkInSq;
    blkOutSq_ = blkOutSq;
    blkG2_ = blkG2;
    blkInPk_ = blkInPk;
    blkOutPk_ = blkOutPk;
    blkOutTp_ = blkOutTp;
    tpThresh_ = tpThresh;
    tpHotL_ = tpHotL;
    tpHotR_ = tpHotR;
    blkCount_ = blkCount;
    ringW_.store(w, std::memory_order_release);

    const double sMM = 0.25 * (sLL + 2.0 * sLR + sRR);
    const double sSS = 0.25 * (sLL - 2.0 * sLR + sRR);

    if (inSilent && outPk <= 1.0e-5f) quietSec_ += static_cast<double>(frames) / sr_;
    else
        quietSec_ = 0.0;
    idle_ = quietSec_ > kIdleSec;

    // Correlation, balance and width of the output; hold the last values while silent.
    if (sLL > 1e-9 && sRR > 1e-9) {
        const float c = std::clamp(static_cast<float>(sLR / std::sqrt(sLL * sRR)), -1.0f, 1.0f);
        corr_.store(corr_.load(std::memory_order_relaxed) * 0.8f + c * 0.2f, std::memory_order_relaxed);
    }
    if (sLL + sRR > 1e-9) {
        const float a =
            frames > 0 ? 1.0f - std::exp(-static_cast<float>(frames) / static_cast<float>(0.5 * sr_)) : 0.0f;
        emaL_ += a * (static_cast<float>(sLL) / static_cast<float>(std::max(1, frames)) - emaL_);
        emaR_ += a * (static_cast<float>(sRR) / static_cast<float>(std::max(1, frames)) - emaR_);
        emaM_ += a * (static_cast<float>(sMM) / static_cast<float>(std::max(1, frames)) - emaM_);
        emaS_ += a * (static_cast<float>(sSS) / static_cast<float>(std::max(1, frames)) - emaS_);
        balDbA_.store(
            emaL_ > 1e-12f && emaR_ > 1e-12f ? 10.0f * std::log10(emaL_ / emaR_) : 0.0f, std::memory_order_relaxed);
        widthA_.store(emaM_ > 1e-12f ? 100.0f * std::sqrt(emaS_ / emaM_) : (emaS_ > 1e-12f ? 400.0f : 0.0f),
            std::memory_order_relaxed);
    }
    const float fall = std::exp(-static_cast<float>(frames) / static_cast<float>(0.3 * sr_)); // ~300 ms peak fall
    inPkA_.store(std::max(inPk, inPkA_.load(std::memory_order_relaxed) * fall), std::memory_order_relaxed);
    outPkA_.store(std::max(outPk, outPkA_.load(std::memory_order_relaxed) * fall), std::memory_order_relaxed);
}

void Utility::process(float* buf, int32_t frames) {
    processBlock<false>(buf, frames, nullptr);
}

void Utility::processWithAutomation(
    float* buf, int32_t frames, const dsp::AutomationRenderContext& automation, int32_t offset) {
    const auto* lane = automation.laneFor(*this, Gain);
    if (!lane) {
        Device::processWithAutomation(buf, frames, automation, offset);
        return;
    }
    const bool split = dsp::forEachAutomationPiece(
        automation, *this, offset, frames, [](const dsp::AutomationLane& l) { return l.paramIndex == Gain; },
        [this](const dsp::AutomationLane& l, float value) { setLiveParam(l.paramIndex, value); },
        [&](int32_t off, int32_t n, const dsp::AutomationPieceTime&) {
            const float curDb = std::clamp(get(Gain), -24.0f, 24.0f);
            GainAutomation gain{automation.clock, dsp::AutomationRenderCursor(lane->points), offset + off, curDb,
                std::pow(10.0f, curDb / 20.0f)};
            processBlock<true>(buf + static_cast<size_t>(off) * 2u, n, &gain);
        });
    if (!split) {
        const float db = std::clamp(get(Gain), -24.0f, 24.0f);
        GainAutomation gain{
            automation.clock, dsp::AutomationRenderCursor(lane->points), offset, db, std::pow(10.0f, db / 20.0f)};
        processBlock<true>(buf, frames, &gain);
    }
}

// Telemetry, the histories, the bands and the configured width (see the header note).
// Writes as much of that layout as fits in maxSamples. Torn reads are fine.
int32_t Utility::scopeRead(float* out, int32_t maxSamples) const {
    if (!out || maxSamples <= 0) return 0;
    float t[kTele] = {};
    t[S_InPk] = inPkA_.load(std::memory_order_relaxed);
    t[S_OutPk] = outPkA_.load(std::memory_order_relaxed);
    t[S_Cpu] = readScopeCpuLoad();
    t[S_SampleRate] = srA_.load(std::memory_order_relaxed);
    t[S_Corr] = corr_.load(std::memory_order_relaxed);
    t[S_InLufs] = inLufsA_.load(std::memory_order_relaxed);
    t[S_OutLufs] = outLufsA_.load(std::memory_order_relaxed);
    t[S_InRms] = inRmsA_.load(std::memory_order_relaxed);
    t[S_OutRms] = outRmsA_.load(std::memory_order_relaxed);
    t[S_InPeak] = inPeak1A_.load(std::memory_order_relaxed);
    t[S_OutPeak] = outPeak1A_.load(std::memory_order_relaxed);
    t[S_TruePeak] = truePk3A_.load(std::memory_order_relaxed);
    t[S_InMom] = inMomA_.load(std::memory_order_relaxed);
    t[S_OutMom] = outMomA_.load(std::memory_order_relaxed);
    t[S_AutoDb] = autoOn() ? autoDbA_.load(std::memory_order_relaxed) : 0.0f;
    t[S_LimDb] = get(TpLimit) >= 0.5f ? limDbA_.load(std::memory_order_relaxed) : 0.0f;
    const int meter = meterIdx();
    t[S_InLevel] = levelIn(meter);
    t[S_OutLevel] = levelOut(meter);
    t[S_InMatch] = matchIn(meter);
    t[S_OutMatch] = matchOut(meter);
    t[S_EnergyBal] = balDbA_.load(std::memory_order_relaxed);
    t[S_WidthNow] = widthA_.load(std::memory_order_relaxed);
    t[S_EffWidth] = static_cast<float>(effWidth(1e9));
    t[S_MonoHz] = get(MonoBelow) >= 0.5f ? std::clamp(get(MonoFreq), 20.0f, 2000.0f) : 0.0f;
    t[S_Meter] = static_cast<float>(meter);
    t[S_HistN] = static_cast<float>(kHist);
    t[S_HistSec] = kHist * 0.1f;
    t[S_Bands] = static_cast<float>(kBands);
    t[S_BandLo] = static_cast<float>(kBandLo);
    t[S_BandHi] = static_cast<float>(kBandHi);
    t[S_RespN] = static_cast<float>(kResp);
    t[S_RespLo] = static_cast<float>(kRespLo);
    t[S_RespHi] = static_cast<float>(kRespHi);
    t[S_InTruePeak] = inPeak3A_.load(std::memory_order_relaxed);
    t[S_OutPreMatch] = matchPre(meter);

    const bool bands = maxSamples >= kBandAt + kBandSeries * kBands;
    if (bands) t[S_Analysed] = analyse() ? 1.0f : 0.0f;

    int32_t n = 0;
    for (int k = 0; k < kTele && n < maxSamples; ++k) out[n++] = t[k];
    const int hw = histW_.load(std::memory_order_acquire);
    for (int s = 0; s < kHistSeries; ++s)
        for (int k = 0; k < kHist && n < maxSamples; ++k)
            out[n++] = hist_[static_cast<size_t>(s)][static_cast<size_t>((hw + k) % kHist)];
    if (!bands) return n;
    {
        std::lock_guard<std::mutex> lock(mx_);
        for (int s = 0; s < kBandSeries; ++s)
            for (int b = 0; b < kBands && n < maxSamples; ++b) {
                float v = 0.0f;
                switch (s) {
                case B_Pan: v = bandPan_[b]; break;
                case B_Width: v = bandWidth_[b]; break;
                case B_Corr: v = bandCorr_[b]; break;
                case B_Level: v = bandLevel_[b]; break;
                default: v = static_cast<float>(effWidth(bandHz(b))); break;
                }
                out[n++] = v;
            }
    }
    for (int k = 0; k < kResp && n < maxSamples; ++k) out[n++] = static_cast<float>(effWidth(respHz(k)));
    return n;
}

const char* Utility::paramName(int32_t i) const {
    static const char* nm[kNumParams] = {"Gain", "Balance", "Width", "Channel Mode", "Mono Freq", "Mono Below", "Mute",
        "Invert L", "Invert R", "Width Mode", "Mono Slope", "Auto Match", "Match To", "Target", "Meter", "TP Limit",
        "TP Ceiling", "View"};
    return (i >= 0 && i < kNumParams) ? nm[i] : "";
}

float Utility::paramMin(int32_t i) const {
    switch (i) {
    case Gain: return -24.0f;
    case Balance: return -1.0f;
    case MonoFreq: return 20.0f;
    case Target: return -36.0f;
    case TpCeiling: return -6.0f;
    default: return 0.0f;
    }
}

float Utility::paramMax(int32_t i) const {
    switch (i) {
    case Gain: return 24.0f;
    case Balance: return 1.0f;
    case Width: return 400.0f;
    case ChannelMode: return 3.0f;
    case MonoFreq: return 2000.0f;
    case MonoSlope:
    case Meter: return 2.0f;
    case Target:
    case TpCeiling: return 0.0f;
    default: return 1.0f;
    }
}

float Utility::getParam(int32_t i) const {
    return (i >= 0 && i < kNumParams) ? p_[i].load(std::memory_order_relaxed) : 0.0f;
}

void Utility::setParam(int32_t i, float v) {
    if (i >= 0 && i < kNumParams && std::isfinite(v))
        p_[i].store(std::clamp(v, paramMin(i), paramMax(i)), std::memory_order_relaxed);
    wake();
}

// 0 — a one-line status; 1 — the live reading; 2 — a guide to the parameter values.
std::string Utility::deviceText(int32_t id) const {
    char b[768];
    static const char* kMode[4] = {"Stereo", "Left", "Right", "Swap"};
    static const char* kMeterName[3] = {"LUFS-S", "Peak", "RMS"};
    static const char* kUnit[3] = {"LUFS", "dBFS", "dBFS"};
    const int meter = meterIdx();
    if (id == 0) {
        std::string s = kMode[std::clamp(static_cast<int>(std::lround(get(ChannelMode))), 0, 3)];
        std::snprintf(b, sizeof b, " - %s width %.0f %%", get(WidthMode) >= 0.5f ? "M/S" : "L/R", get(Width));
        s += b;
        if (get(MonoBelow) >= 0.5f) {
            static const int kSl[3] = {6, 12, 24};
            std::snprintf(b, sizeof b, " - mono below %.0f Hz (%d dB/oct)", get(MonoFreq),
                kSl[std::clamp(static_cast<int>(std::lround(get(MonoSlope))), 0, 2)]);
            s += b;
        }
        const float bal = get(Balance);
        if (std::fabs(bal) > 0.005f) {
            std::snprintf(b, sizeof b, " - balance %s %.0f %%", bal < 0 ? "L" : "R", std::fabs(bal) * 100.0f);
            s += b;
        }
        if (get(InvertL) >= 0.5f) s += " - phase L inverted";
        if (get(InvertR) >= 0.5f) s += " - phase R inverted";
        if (get(Mute) >= 0.5f) s += " - muted";
        std::snprintf(b, sizeof b, " - gain %+.1f dB", get(Gain));
        s += b;
        if (autoOn()) {
            if (get(MatchTo) >= 0.5f)
                std::snprintf(
                    b, sizeof b, " - auto match to %.1f %s (%s)", get(Target), kUnit[meter], kMeterName[meter]);
            else
                std::snprintf(b, sizeof b, " - auto match to the input (%s)", kMeterName[meter]);
            s += b;
        }
        if (get(TpLimit) >= 0.5f) {
            std::snprintf(b, sizeof b, " - true-peak limit %.1f dBTP", get(TpCeiling));
            s += b;
        }
        return s;
    }
    if (id == 1) {
        float sc[kTele];
        scopeRead(sc, kTele);
        char balText[32];
        if (std::fabs(sc[S_EnergyBal]) < 0.25f) std::snprintf(balText, sizeof balText, "L=R");
        else
            std::snprintf(
                balText, sizeof balText, "%s +%.1f dB", sc[S_EnergyBal] > 0 ? "L" : "R", std::fabs(sc[S_EnergyBal]));
        std::snprintf(b, sizeof b,
            "in %.1f LUFS-S / %.1f dBFS peak / %.1f dBFS RMS - out %.1f LUFS-S / %.1f dBFS peak / %.1f dBFS RMS - "
            "true peak %.1f dBTP - %s delta %+.1f dB - correlation %+.2f - width %.0f %% - balance %s - "
            "auto match %+.1f dB - limiter %.1f dB",
            sc[S_InLufs], sc[S_InPeak], sc[S_InRms], sc[S_OutLufs], sc[S_OutPeak], sc[S_OutRms], sc[S_TruePeak],
            kMeterName[meter],
            sc[S_OutLevel] > -119.0f && sc[S_InLevel] > -119.0f ? sc[S_OutLevel] - sc[S_InLevel] : 0.0f, sc[S_Corr],
            sc[S_WidthNow], balText, sc[S_AutoDb], sc[S_LimDb]);
        return b;
    }
    if (id == 2) {
        return "Gain -24..24 dB. Balance -1 (left) .. 1 (right). Width 0..400 %, 100 = unchanged. Channel Mode: 0 "
               "Stereo, 1 Left "
               "(left on both), 2 Right, 3 Swap. Mono Freq 20..2000 Hz, Mono Below 0/1 (the side below it is removed). "
               "Mute, "
               "Invert L, Invert R: 0/1. Width Mode: 0 L/R (the side is scaled by Width, wider gets louder), 1 M/S "
               "(mid and side "
               "are traded: below 100 % the side drops, above it the mid drops, 200 % = side only). Mono Slope: 0 = 6, "
               "1 = 12, "
               "2 = 24 dB/oct. Auto Match 0/1: the output level rides to the reference. Match To: 0 the input's level, "
               "1 Target. "
               "Target -36..0 in the Meter's unit. Meter: 0 LUFS-S (short-term loudness), 1 Peak (sample peak, dBFS), "
               "2 RMS "
               "(dBFS). TP Limit 0/1: a true-peak safety limiter at TP Ceiling (-6..0 dBTP). Toggles: >= "
               "0.5 = on. "
               "device_action 0 = gain match once (Gain moves so the output matches the reference over the last 3 s), "
               "1 = reset the meters.";
    }
    return {};
}

void Utility::widthGains(float& gm, float& gs) const {
    const float w = std::clamp(get(Width) / 100.0f, 0.0f, 4.0f);
    if (get(WidthMode) >= 0.5f) {
        gm = std::clamp(2.0f - w, 0.0f, 1.0f);
        gs = std::min(w, 1.0f);
    } else {
        gm = 1.0f;
        gs = w;
    }
}

double Utility::effWidth(double hz) const {
    float gm, gs;
    widthGains(gm, gs);
    double ratio = gm > 1e-4f ? static_cast<double>(gs) / gm : (gs > 1e-4f ? 4.0 : 0.0);
    ratio = std::min(ratio, 4.0);
    if (get(MonoBelow) >= 0.5f) {
        const double fc = std::clamp(get(MonoFreq), 20.0f, 2000.0f), x = hz / fc;
        const int slope = std::clamp(static_cast<int>(std::lround(get(MonoSlope))), 0, 2);
        const double h1 = x / std::sqrt(1.0 + x * x), h2 = x * x / std::sqrt(1.0 + x * x * x * x);
        ratio *= slope == 0 ? h1 : slope == 1 ? h2 : h2 * h2;
    }
    return ratio * 100.0;
}

void Utility::gainMatch() {
    const int m = meterIdx();
    const float pre = matchPre(m);
    const float ref = get(MatchTo) >= 0.5f ? get(Target) : matchIn(m);
    if (pre <= -70.0f || ref <= -70.0f) return;
    setParam(Gain, std::clamp(ref - pre, -24.0f, 24.0f));
}

void Utility::setCrossover(float hz, int slope) {
    const bool reset = slope != curSlope_;
    curMonoHz_ = hz;
    curSlope_ = slope;
    lpCoef_ = 1.0f - std::exp(-2.0f * static_cast<float>(nota::math::pi<double>) * hz / static_cast<float>(sr_));
    const double w0 = 2.0 * nota::math::pi<double> * hz / sr_, cw = std::cos(w0),
                 al = std::sin(w0) / (2.0 * nota::math::rounded::invSqrt2To8Places);
    const double a0 = 1.0 + al;
    for (auto* q : {&hp1_, &hp2_}) {
        q->b0 = static_cast<float>((1.0 + cw) / 2.0 / a0);
        q->b1 = static_cast<float>(-(1.0 + cw) / a0);
        q->b2 = q->b0;
        q->a1 = static_cast<float>(-2.0 * cw / a0);
        q->a2 = static_cast<float>((1.0 - al) / a0);
        if (reset) q->clear();
    }
    if (reset) lpSide_ = 0.0f;
}

float Utility::crossover(float side) {
    switch (curSlope_) {
    case 1: return hp1_.run(side);
    case 2: return hp2_.run(hp1_.run(side));
    default: lpSide_ += lpCoef_ * (side - lpSide_); return side - lpSide_;
    }
}

void Utility::computeKWeighting() {
    {
        const double f0 = 1681.974450955533, G = 3.999843853973347, Q = 0.7071752369554196;
        const double K = std::tan(nota::math::pi<double> * f0 / sr_);
        const double Vh = std::pow(10.0, G / 20.0), Vb = std::pow(Vh, 0.4996667741545416);
        const double a0 = 1.0 + K / Q + K * K;
        kb0_[0] = static_cast<float>((Vh + Vb * K / Q + K * K) / a0);
        kb1_[0] = static_cast<float>(2.0 * (K * K - Vh) / a0);
        kb2_[0] = static_cast<float>((Vh - Vb * K / Q + K * K) / a0);
        ka1_[0] = static_cast<float>(2.0 * (K * K - 1.0) / a0);
        ka2_[0] = static_cast<float>((1.0 - K / Q + K * K) / a0);
    }
    {
        const double f0 = 38.13547087602444, Q = 0.5003270373238773;
        const double K = std::tan(nota::math::pi<double> * f0 / sr_);
        const double a0 = 1.0 + K / Q + K * K;
        ka1_[1] = static_cast<float>(2.0 * (K * K - 1.0) / a0);
        ka2_[1] = static_cast<float>((1.0 - K / Q + K * K) / a0);
        kb0_[1] = static_cast<float>(1.0 / a0);
        kb1_[1] = static_cast<float>(-2.0 / a0);
        kb2_[1] = static_cast<float>(1.0 / a0);
    }
}

void Utility::endBlock() {
    const int n = blkCount_;
    const int at = winW_;
    wInK_[at] = blkInK_ / n;
    wOutK_[at] = blkOutK_ / n;
    wInSq_[at] = blkInSq_ / (2.0 * n);
    wOutSq_[at] = blkOutSq_ / (2.0 * n);
    wInPk_[at] = blkInPk_;
    wOutPk_[at] = blkOutPk_;
    wOutTp_[at] = blkOutTp_;
    // The output with the block's gain divided out (0 = muted: no reading).
    const double g2 = blkG2_ / n;
    wPreK_[at] = g2 > 1e-10 ? wOutK_[at] / g2 : 0.0;
    wPreSq_[at] = g2 > 1e-10 ? wOutSq_[at] / g2 : 0.0;
    wPrePk_[at] = g2 > 1e-10 ? static_cast<float>(blkOutPk_ / std::sqrt(g2)) : 0.0f;
    winW_ = (winW_ + 1) % kWin;
    winFill_ = std::min(winFill_ + 1, kWin);
    const float limDb = blkLimMin_ < 1.0f ? -20.0f * std::log10(std::max(1e-6f, blkLimMin_)) : 0.0f;
    blkInK_ = blkOutK_ = blkInSq_ = blkOutSq_ = blkG2_ = 0.0;
    blkInPk_ = blkOutPk_ = blkOutTp_ = 0.0f;
    tpThresh_ = 0.0f;
    tpHotL_ = dsp::TruePeakMeter::kTaps;
    tpHotR_ = dsp::TruePeakMeter::kTaps;
    blkLimMin_ = 1.0f;
    blkCount_ = 0;

    // Mean / max over the last `k` blocks.
    auto mean = [&](const double* a, int k) {
        k = std::min(k, winFill_);
        double s = 0;
        for (int j = 0; j < k; ++j) s += a[(at - j + kWin) % kWin];
        return k > 0 ? s / k : 0.0;
    };
    auto peak = [&](const float* a, int k) {
        k = std::min(k, winFill_);
        float s = 0;
        for (int j = 0; j < k; ++j) s = std::max(s, a[(at - j + kWin) % kWin]);
        return s;
    };
    const float inL = lufs(mean(wInK_, kWin)), outL = lufs(mean(wOutK_, kWin));
    const float inM = lufs(mean(wInK_, 4)), outM = lufs(mean(wOutK_, 4));
    const float inR = dbPow(mean(wInSq_, 3)), outR = dbPow(mean(wOutSq_, 3));
    const float inR3 = dbPow(mean(wInSq_, kWin)), outR3 = dbPow(mean(wOutSq_, kWin));
    const float inP1 = dbLin(peak(wInPk_, 10)), outP1 = dbLin(peak(wOutPk_, 10));
    const float inP3 = dbLin(peak(wInPk_, kWin)), outP3 = dbLin(peak(wOutPk_, kWin));
    inLufsA_.store(inL, std::memory_order_relaxed);
    outLufsA_.store(outL, std::memory_order_relaxed);
    inMomA_.store(inM, std::memory_order_relaxed);
    outMomA_.store(outM, std::memory_order_relaxed);
    inRmsA_.store(inR, std::memory_order_relaxed);
    outRmsA_.store(outR, std::memory_order_relaxed);
    inRms3A_.store(inR3, std::memory_order_relaxed);
    outRms3A_.store(outR3, std::memory_order_relaxed);
    inPeak1A_.store(inP1, std::memory_order_relaxed);
    outPeak1A_.store(outP1, std::memory_order_relaxed);
    inPeak3A_.store(inP3, std::memory_order_relaxed);
    outPeak3A_.store(outP3, std::memory_order_relaxed);
    truePk3A_.store(dbLin(peak(wOutTp_, kWin)), std::memory_order_relaxed);
    preLufsA_.store(lufs(mean(wPreK_, kWin)), std::memory_order_relaxed);
    preRms3A_.store(dbPow(mean(wPreSq_, kWin)), std::memory_order_relaxed);
    prePeak3A_.store(dbLin(peak(wPrePk_, kWin)), std::memory_order_relaxed);
    limDbA_.store(limDb, std::memory_order_relaxed);

    const int hw = histW_.load(std::memory_order_relaxed);
    hist_[H_InLufs][static_cast<size_t>(hw)] = inL;
    hist_[H_OutLufs][static_cast<size_t>(hw)] = outL;
    hist_[H_InPeak][static_cast<size_t>(hw)] = dbLin(wInPk_[at]);
    hist_[H_OutPeak][static_cast<size_t>(hw)] = dbLin(wOutPk_[at]);
    hist_[H_InRms][static_cast<size_t>(hw)] = inR;
    hist_[H_OutRms][static_cast<size_t>(hw)] = outR;
    histW_.store((hw + 1) % kHist, std::memory_order_release);

    // Auto match: ride toward the reference, measured fast (momentary / 1 s peak / 300 ms
    // RMS) on the output before Gain and the ride, so the loop does not chase itself;
    // silence holds; the limiter working stops it from pushing up.
    if (autoOn()) {
        const int m = meterIdx();
        const float ref = get(MatchTo) >= 0.5f ? get(Target) : (m == 0 ? inM : m == 1 ? inP1 : inR);
        const float pre = m == 0 ? lufs(mean(wPreK_, 4)) : m == 1 ? dbLin(peak(wPrePk_, 10)) : dbPow(mean(wPreSq_, 3));
        if (ref > -70.0f && pre > -70.0f && get(Mute) < 0.5f) {
            float want = std::clamp(ref - (pre + std::clamp(get(Gain), -24.0f, 24.0f)), -24.0f, 24.0f);
            if (limDb > 0.5f && want > autoDb_) want = autoDb_;
            autoDb_ += (want - autoDb_) * (1.0f - std::exp(-0.1f / 1.5f));
        }
    } else {
        autoDb_ = 0.0f;
    }
    autoDbA_.store(autoDb_, std::memory_order_relaxed);
}

void Utility::clearHistory() {
    for (auto& s : hist_) s.fill(-120.0f);
    histW_.store(0, std::memory_order_relaxed);
}

// Audio thread (or before the device runs): meters, holds, histories, the auto-match ride.
void Utility::resetMeters() {
    for (int k = 0; k < kWin; ++k) {
        wInK_[k] = wOutK_[k] = wInSq_[k] = wOutSq_[k] = wPreK_[k] = wPreSq_[k] = 0.0;
        wInPk_[k] = wOutPk_[k] = wOutTp_[k] = wPrePk_[k] = 0.0f;
    }
    winW_ = 0;
    winFill_ = 0;
    blkInK_ = blkOutK_ = blkInSq_ = blkOutSq_ = blkG2_ = 0.0;
    blkInPk_ = blkOutPk_ = blkOutTp_ = 0.0f;
    tpThresh_ = 0.0f;
    tpHotL_ = dsp::TruePeakMeter::kTaps;
    tpHotR_ = dsp::TruePeakMeter::kTaps;
    blkLimMin_ = 1.0f;
    blkCount_ = 0;
    clearHistory();
    for (auto* a : {&inLufsA_, &outLufsA_, &inMomA_, &outMomA_, &inRmsA_, &outRmsA_, &inRms3A_, &outRms3A_, &inPeak1A_,
             &outPeak1A_, &inPeak3A_, &outPeak3A_, &truePk3A_, &preLufsA_, &preRms3A_, &prePeak3A_})
        a->store(-120.0f, std::memory_order_relaxed);
    inPkA_.store(0.0f, std::memory_order_relaxed);
    outPkA_.store(0.0f, std::memory_order_relaxed);
    limDbA_.store(0.0f, std::memory_order_relaxed);
    autoDb_ = 0.0f;
    autoDbA_.store(0.0f, std::memory_order_relaxed);
}

void Utility::resetDsp() {
    for (int c = 0; c < 2; ++c) {
        kIn_[c] = KW{};
        kOut_[c] = KW{};
        tpM_[c].reset();
    }
    tpThresh_ = 0.0f;
    tpHotL_ = dsp::TruePeakMeter::kTaps;
    tpHotR_ = dsp::TruePeakMeter::kTaps;
    hp1_.clear();
    hp2_.clear();
    lpSide_ = 0.0f;
    resetTpLimiter();
    tpWasOn_ = get(TpLimit) >= 0.5f;
    smCoef_ = static_cast<float>(1.0 - std::exp(-1.0 / (0.005 * sr_)));
    autoCoef_ = static_cast<float>(1.0 - std::exp(-1.0 / (0.03 * sr_)));
    relCoef_ = static_cast<float>(1.0 - std::exp(-1.0 / (0.08 * sr_)));
    emaL_ = emaR_ = emaM_ = emaS_ = 0.0f;
}

double Utility::nowSeconds() {
    return std::chrono::duration<double>(std::chrono::steady_clock::now().time_since_epoch()).count();
}

// Powers of one FFT frame ending at `end` (frames written) into per-band sums.
void Utility::frame(uint32_t end, double (&pl)[kBands], double (&pr)[kBands], double (&pm)[kBands],
    double (&ps)[kBands], double (&px)[kBands]) const {
    const int n = fftN_;
    const uint32_t start = end - static_cast<uint32_t>(n);
    for (int i = 0; i < n; ++i) {
        const uint32_t k = (start + static_cast<uint32_t>(i)) & ringMask_;
        tl_[static_cast<size_t>(i)] = ringL_[k] * win_[static_cast<size_t>(i)];
        tr_[static_cast<size_t>(i)] = ringR_[k] * win_[static_cast<size_t>(i)];
    }
    fft_.forwardPacked(tl_.data(), fl_.data());
    fft_.forwardPacked(tr_.data(), fr_.data());
    const double binHz = sr_ / n;
    for (int b = 0; b < kBands; ++b) {
        const double lo = kBandLo * std::pow(kBandHi / kBandLo, static_cast<double>(b) / kBands);
        const double hi = kBandLo * std::pow(kBandHi / kBandLo, static_cast<double>(b + 1) / kBands);
        int k0 = std::max(1, static_cast<int>(std::ceil(lo / binHz))),
            k1 = std::min(n / 2 - 1, static_cast<int>(std::ceil(hi / binHz)) - 1);
        if (k1 < k0) k0 = k1 = std::clamp(static_cast<int>(std::lround(bandHz(b) / binHz)), 1, n / 2 - 1);
        double sl = 0, sr = 0, smm = 0, sss = 0, sx = 0;
        for (int k = k0; k <= k1; ++k) {
            const std::complex<float> L = fl_[static_cast<size_t>(k)], R = fr_[static_cast<size_t>(k)];
            sl += std::norm(L);
            sr += std::norm(R);
            smm += 0.25 * std::norm(L + R);
            sss += 0.25 * std::norm(L - R);
            sx += static_cast<double>(L.real()) * R.real() + static_cast<double>(L.imag()) * R.imag();
        }
        pl[b] += sl;
        pr[b] += sr;
        pm[b] += smm;
        ps[b] += sss;
        px[b] += sx;
    }
}

// Refresh the band readings: a fresh average of six frames over the last second when the
// last analysis is stale, else a one-second EMA on the newest frame. Returns whether the
// readings are valid.
bool Utility::analyse() const {
    std::lock_guard<std::mutex> lock(mx_);
    if (ringL_.empty() || fftN_ <= 0) return false;
    const double now = nowSeconds();
    const uint32_t w = ringW_.load(std::memory_order_acquire);
    if (lastAnaS_ >= 0 && (now - lastAnaS_ < 1.0 / 30.0 || w == lastAnaW_)) return anaValid_;
    const bool stale = lastAnaS_ < 0 || now - lastAnaS_ > 1.2;
    double pl[kBands] = {}, pr[kBands] = {}, pm[kBands] = {}, ps[kBands] = {}, px[kBands] = {};
    int frames = 0;
    if (stale) {
        const uint32_t hop = static_cast<uint32_t>(std::max(1.0, sr_ / 6.0));
        for (int j = 0; j < 6; ++j) {
            const uint32_t back = static_cast<uint32_t>(j) * hop;
            if (static_cast<uint64_t>(w) < static_cast<uint64_t>(back) + static_cast<uint64_t>(fftN_) && j > 0) break;
            frame(w - back, pl, pr, pm, ps, px);
            ++frames;
        }
    } else {
        frame(w, pl, pr, pm, ps, px);
        frames = 1;
    }
    const double inv = 1.0 / std::max(1, frames);
    const double a = stale ? 1.0 : 1.0 - std::exp(-(now - lastAnaS_) / 1.0);
    for (int b = 0; b < kBands; ++b) {
        aPL_[b] += a * (pl[b] * inv - aPL_[b]);
        aPR_[b] += a * (pr[b] * inv - aPR_[b]);
        aPM_[b] += a * (pm[b] * inv - aPM_[b]);
        aPS_[b] += a * (ps[b] * inv - aPS_[b]);
        aPX_[b] += a * (px[b] * inv - aPX_[b]);
    }
    lastAnaS_ = now;
    lastAnaW_ = w;
    const double ref = (winSum_ * 0.5) * (winSum_ * 0.5); // a full-scale sine → 0 dB
    for (int b = 0; b < kBands; ++b) {
        const double l = aPL_[b], r = aPR_[b], tot = l + r;
        if (tot < ref * 1e-12) {
            bandPan_[b] = 0;
            bandWidth_[b] = 0;
            bandCorr_[b] = 1;
            bandLevel_[b] = -120;
            continue;
        }
        const double al = std::sqrt(l), ar = std::sqrt(r);
        bandPan_[b] = static_cast<float>((ar - al) / (ar + al));
        bandWidth_[b] = static_cast<float>(std::sqrt(aPS_[b] / std::max(1e-30, aPM_[b] + aPS_[b])));
        bandCorr_[b] =
            l > 1e-30 && r > 1e-30 ? static_cast<float>(std::clamp(aPX_[b] / std::sqrt(l * r), -1.0, 1.0)) : 0.0f;
        bandLevel_[b] = static_cast<float>(std::max(-120.0, 10.0 * std::log10(0.5 * tot / ref)));
    }
    anaValid_ = true;
    return true;
}

} // namespace nota
