// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Ceiling implementation. True-peak
// detection on dsp::TruePeakMeter (SIMD dot16); detector/K-weighting biquads
// stay verbatim float (measurement exactness); downstream dB via FastMath
// (tanhPrecise); auto-sleep with look-ahead advance and live loudness.

#include "Ceiling.h"
#include <nota/math/Constants.h>

#include "common/DeviceMath.h"
#include <string>
#include <cstdio>
#include <cstdint>
#include <cstddef>
#include <cmath>
#include <atomic>
#include <algorithm>
#include "nota/dsp/rt/RtAttributes.h"

namespace nota {

Ceiling::Ceiling() {
    p_[Ceil].store(-1.0f);
    p_[Gain].store(0.0f);
    p_[Release].store(120.0f);
    p_[AutoRelease].store(0.0f);
    p_[Character].store(0.0f);
    p_[Lookahead].store(3.0f);
    p_[StereoLink].store(100.0f);
    p_[TruePeak].store(0.0f);
    p_[Delta].store(0.0f);
    p_[ScHp].store(20.0f);
    p_[Target].store(-14.0f);
    p_[View].store(0.0f); // L
    setSampleRate(44100.0, 0);
}

void Ceiling::setSampleRate(double sr, int32_t /*maxBlock*/) {
    sr_ = sr > 0 ? sr : 44100.0;
    srA_.store(static_cast<float>(sr_), std::memory_order_relaxed);
    laMax_ = static_cast<int>(sr_ * 0.010) + 2; // 10 ms max look-ahead
    laBuf_.assign(static_cast<size_t>(laMax_) * 2, 0.0f);
    laW_ = 0;

    // BS.1770-4 K-weighting: a high-shelf pre-filter then a 38 Hz high-pass.
    computeKWeighting();
    for (int c = 0; c < 2; ++c) { z1_[c][0] = z1_[c][1] = z2_[c][0] = z2_[c][1] = 0.0f; }

    momN_ = std::max(1, static_cast<int>(std::lround(sr_ * 0.400)));   // momentary 400 ms
    shortN_ = std::max(1, static_cast<int>(std::lround(sr_ * 3.000))); // short-term 3 s
    msRing_.assign(static_cast<size_t>(shortN_), 0.0f);
    msW_ = 0;
    momSum_ = 0.0;
    shortSum_ = 0.0;
    hopN_ = std::max(1, static_cast<int>(std::lround(sr_ * 0.100))); // gate / LRA every 100 ms
    hop_ = 0;
    histCount_.assign(kHistBins, 0.0);
    histSum_.assign(kHistBins, 0.0);
    lraHist_.assign(kHistBins, 0.0);
    for (auto& m : tpOut_) m.reset();
    for (auto& m : tpDet_) m.reset();
    for (auto& m : tpGuard_) m.reset();
    tpGuardPeak_ = 0.0f;
    tpGuardWindow_.resize(static_cast<size_t>(laMax_ + 2 * kTpDelay));
    tpGuardHead_ = tpGuardSize_ = 0;
    tpGuardSample_ = 0;
    tpGuardActive_ = false;
    tpFilteredActive_ = false;
    for (auto& s : hpZ_) s[0] = s[1] = 0.0f;
    hpHz_ = -1.0f;
    env_ = 1.0f;
    grPrev_ = 0.0f;
    quietSamples_ = 0;
    idle_ = false;
    lvlCellN_ = std::max(1, static_cast<int>(std::lround(sr_ * kLvlSeconds / kLvl)));
    clipHoldN_ = std::max(1, static_cast<int>(std::lround(sr_ * 0.020)));
    clearLevel();
    clearLoudness();
}

void Ceiling::wake() {
    idle_ = false;
    quietSamples_ = 0;
}

int Ceiling::lookaheadSamples() const {
    int la = static_cast<int>(std::lround(get(Lookahead) * 0.001 * sr_));
    if (get(TruePeak) > 0.5f) la = std::max(la, 2 * kTpDelay);
    return std::clamp(la, 0, laMax_ - 1);
}

float Ceiling::softClip(float x, float ceil, float amt) {
    // Gentle tanh knee that engages near the ceiling; blended by amount.
    float s = ceil * fast_math::tanhPrecise(x / std::max(1e-6f, ceil));
    return x + amt * (s - x);
}

float Ceiling::applyTruePeakGuard(float peak, int protectionSamples, float release) {
    // The front is the strongest peak still contributing to the output. A
    // quieter peak gets its own window without extending an older one.
    const size_t capacity = tpGuardWindow_.size();
    const uint64_t sample = tpGuardSample_++;
    while (
        tpGuardSize_ > 0 && sample - tpGuardWindow_[tpGuardHead_].sample > static_cast<uint64_t>(protectionSamples)) {
        tpGuardHead_ = (tpGuardHead_ + 1) % capacity;
        --tpGuardSize_;
    }
    while (tpGuardSize_ > 0 && tpGuardWindow_[(tpGuardHead_ + tpGuardSize_ - 1) % capacity].value <= peak)
        --tpGuardSize_;
    tpGuardWindow_[(tpGuardHead_ + tpGuardSize_) % capacity] = {peak, sample};
    ++tpGuardSize_;
    tpGuardPeak_ = std::max(tpGuardWindow_[tpGuardHead_].value, tpGuardPeak_ * release);
    return tpGuardPeak_;
}

float Ceiling::tpDetect(int c, float x) {
    return tpDet_[static_cast<size_t>(c)].detect(x);
}

void Ceiling::computeHp(float hz) {
    hpHz_ = hz;
    const double w = 2.0 * nota::math::pi<double> * hz / sr_, cw = std::cos(w),
                 al = std::sin(w) / (2.0 * nota::math::rounded::invSqrt2To4Places);
    const double a0 = 1.0 + al;
    hb0_ = static_cast<float>((1.0 + cw) / 2.0 / a0);
    hb1_ = static_cast<float>(-(1.0 + cw) / a0);
    hb2_ = hb0_;
    ha1_ = static_cast<float>(-2.0 * cw / a0);
    ha2_ = static_cast<float>((1.0 - al) / a0);
}

float Ceiling::hp(int c, float x) {
    auto& z = hpZ_[static_cast<size_t>(c)];
    const float y = hb0_ * x + z[0];
    z[0] = hb1_ * x - ha1_ * y + z[1];
    z[1] = hb2_ * x - ha2_ * y;
    return y;
}

NOTA_ALWAYS_INLINE float Ceiling::kWeight(int c, float x) {
    float y1 = b0_[0] * x + z1_[c][0];
    z1_[c][0] = b1_[0] * x - a1_[0] * y1 + z1_[c][1];
    z1_[c][1] = b2_[0] * x - a2_[0] * y1;
    float y2 = b0_[1] * y1 + z2_[c][0];
    z2_[c][0] = b1_[1] * y1 - a1_[1] * y2 + z2_[c][1];
    z2_[c][1] = b2_[1] * y1 - a2_[1] * y2;
    return y2;
}

void Ceiling::computeKWeighting() {
    // Stage 1: high-shelf. Stage 2: high-pass. ITU-R BS.1770-4 prototypes.
    {
        double f0 = 1681.974450955533, G = 3.999843853973347, Q = 0.7071752369554196;
        double K = std::tan(nota::math::pi<double> * f0 / sr_);
        double Vh = std::pow(10.0, G / 20.0), Vb = std::pow(Vh, 0.4996667741545416);
        double a0 = 1.0 + K / Q + K * K;
        b0_[0] = static_cast<float>((Vh + Vb * K / Q + K * K) / a0);
        b1_[0] = static_cast<float>(2.0 * (K * K - Vh) / a0);
        b2_[0] = static_cast<float>((Vh - Vb * K / Q + K * K) / a0);
        a1_[0] = static_cast<float>(2.0 * (K * K - 1.0) / a0);
        a2_[0] = static_cast<float>((1.0 - K / Q + K * K) / a0);
    }
    {
        double f0 = 38.13547087602444, Q = 0.5003270373238773;
        double K = std::tan(nota::math::pi<double> * f0 / sr_);
        double a0 = 1.0 + K / Q + K * K;
        a1_[1] = static_cast<float>(2.0 * (K * K - 1.0) / a0);
        a2_[1] = static_cast<float>((1.0 - K / Q + K * K) / a0);
        b0_[1] = static_cast<float>(1.0 / a0);
        b1_[1] = static_cast<float>(-2.0 / a0);
        b2_[1] = static_cast<float>(1.0 / a0);
    }
}

void Ceiling::process(float* buf, int32_t frames) {
    if (frames <= 0) return;
    const auto cpuTimer = blockTimer(frames, sr_);
    if (resetPeaksReq_.exchange(false, std::memory_order_acq_rel)) clearLevel();
    if (resetLoudReq_.exchange(false, std::memory_order_acq_rel)) {
        clearLoudness();
        clearLevel();
    }

    const double sr = sr_;
    const int ch = std::clamp(static_cast<int>(std::lround(get(Character))), 0, 2);
    // Clean / Punch / Glue — attack ms, release multiplier, soft-clip amount.
    static const float chAtk[3] = {0.20f, 2.0f, 0.6f};
    static const float chRel[3] = {1.0f, 0.65f, 2.6f};
    static const float chSoft[3] = {0.0f, 0.0f, 0.6f};

    const float ceilDb = get(Ceil);
    const float ceilLin = std::pow(10.0f, ceilDb / 20.0f);
    const float inGain = std::pow(10.0f, get(Gain) / 20.0f);
    const float relMs = std::max(1.0f, get(Release)) * chRel[ch];
    const bool autoRel = get(AutoRelease) > 0.5f;
    const float link = std::clamp(get(StereoLink) * 0.01f, 0.0f, 1.0f);
    const float soft = chSoft[ch];
    const bool tpMode = get(TruePeak) > 0.5f;
    if (tpMode != tpGuardActive_) {
        tpGuardActive_ = tpMode;
        tpGuardPeak_ = 0.0f;
        tpGuardHead_ = tpGuardSize_ = 0;
        tpGuard_[0].reset();
        tpGuard_[1].reset();
    }
    const bool delta = get(Delta) > 0.5f;
    const int la = lookaheadSamples();

    // Side-chain high-pass on the detector (RBJ, Q 0.707); off at its bottom (20 Hz).
    const float hpHz = std::clamp(get(ScHp), 20.0f, 500.0f);
    const bool hpOn = hpHz > 20.5f;
    if (hpOn && std::fabs(hpHz - hpHz_) > 1e-3f) computeHp(hpHz);
    const bool filteredDetector = tpMode && hpOn;
    if (filteredDetector != tpFilteredActive_) {
        tpFilteredActive_ = filteredDetector;
        tpDet_[0].reset();
        tpDet_[1].reset();
    }

    const double atkC = std::exp(-1.0 / (std::max(0.05f, chAtk[ch]) * 0.001 * sr));
    double relC = std::exp(-1.0 / (relMs * 0.001 * sr));
    float relEff = relMs;

    const float* sc = (scBuf_ && scFrames_ >= frames) ? scBuf_ : nullptr;
    const float scGain = std::pow(10.0f, sidechainGainDb() / 20.0f);

    // Idle skip: silent key on a settled limiter leaves the buffer untouched.
    // The look-ahead line advances through zeros (delay alignment survives);
    // loudness windows advance on zeros (measurement stays live); only the
    // short filter/true-peak states freeze (hangover-covered). The envelope
    // keeps decaying in closed form so the wake-up gain matches.
    const bool selfSilent = simd_audio::isSilent(buf, frames * 2);
    const bool keySilent = sc == nullptr || simd_audio::isSilent(sc, frames * 2);
    if (selfSilent && keySilent && idle_) {
        for (int32_t i = 0; i < frames; ++i) {
            laBuf_[static_cast<size_t>(laW_ * 2)] = 0.0f;
            laBuf_[static_cast<size_t>(laW_ * 2 + 1)] = 0.0f;
            if (++laW_ >= laMax_) laW_ = 0;
            // Loudness advance on zeros (K-weighted silence measures floor).
            shortSum_ += 0.0 - msRing_[static_cast<size_t>(msW_)];
            msRing_[static_cast<size_t>(msW_)] = 0.0f;
            int momTail = msW_ - momN_;
            if (momTail < 0) momTail += shortN_;
            momSum_ += 0.0 - msRing_[static_cast<size_t>(momTail)];
            if (++msW_ >= shortN_) msW_ = 0;
            ++loudSamples_;
            if (++hop_ >= hopN_) {
                hop_ = 0;
                onHop();
            }
            if (++cN_ >= lvlCellN_) pushSilentCell(relEff);
        }
        const auto decay = static_cast<float>(std::pow(relC, frames));
        env_ *= decay;
        if (tpMode) {
            tpGuardPeak_ *= decay;
            tpGuardSample_ += static_cast<uint64_t>(frames);
        }
        scBuf_ = nullptr;
        inPeak_.store(-120.0f, std::memory_order_relaxed);
        outPeak_.store(-120.0f, std::memory_order_relaxed);
        truePeak_.store(-120.0f, std::memory_order_relaxed);
        gr_.store(0.0f, std::memory_order_relaxed);
        return;
    }

    float inPk = 0.0f, outPk = 0.0f, tpPk = 0.0f, maxGr = 0.0f;
    const auto& tpCoefficients = dsp::TruePeakMeter::coefs();

    // Dispatch true-peak mode once per block so its safety path adds no
    // per-sample branches or detector work to sample-peak limiting.
    const auto sample = [&]<bool tpMode>(int32_t i, float ig) NOTA_FORCE_INLINE_LAMBDA {
        // Control rate: the auto stage slows the release as the reduction deepens
        // (×1 at 1 dB … ×5 at 7 dB and deeper), so dense passages don't pump.
        if ((i & 15) == 0) {
            const float t = autoRel ? std::clamp((grPrev_ - 1.0f) / 6.0f, 0.0f, 1.0f) : 0.0f;
            const float r = relMs * (1.0f + 4.0f * t);
            if (std::fabs(r - relEff) > 0.01f || i == 0) {
                relEff = r;
                relC = std::exp(-1.0 / (relEff * 0.001 * sr));
            }
        }

        float l = buf[i * 2] * ig, r = buf[i * 2 + 1] * ig;
        const float aL = std::fabs(l), aR = std::fabs(r);

        // Detector: optionally high-passed, sample or 4× true peak, plus the key.
        float xl = l, xr = r;
        if (hpOn) {
            xl = hp(0, xl);
            xr = hp(1, xr);
        }
        const float guardL = tpMode ? tpGuard_[0].detect(l) : 0.0f;
        const float guardR = tpMode ? tpGuard_[1].detect(r) : 0.0f;
        // With the key high-pass off, the musical and safety detectors see the
        // same input, so one interpolation serves both paths.
        float dL = tpMode ? (hpOn ? tpDetect(0, xl) : guardL) : std::fabs(xl);
        float dR = tpMode ? (hpOn ? tpDetect(1, xr) : guardR) : std::fabs(xr);
        float det = std::max(dL, dR);
        if (sc) {
            float kl = sc[i * 2] * scGain, kr = sc[i * 2 + 1] * scGain;
            if (hpOn) {
                kl = hp(2, kl);
                kr = hp(3, kr);
            }
            det = std::max(det, std::max(std::fabs(kl), std::fabs(kr)));
        }
        const float aIn = std::max(aL, aR);
        if (aIn > inPk) inPk = aIn;

        // Peak follower with fast attack; look-ahead delay is what makes it duck
        // before the transient.
        if (det > env_) env_ = static_cast<float>(atkC * env_ + (1.0 - atkC) * det);
        else
            env_ = static_cast<float>(relC * env_ + (1.0 - relC) * det);

        float gain = env_ > ceilLin ? ceilLin / env_ : 1.0f; // linked target gain
        if constexpr (!tpMode) {
            grPrev_ = gain < 1.0f ? -20.0f * std::log10(std::max(1e-6f, gain)) : 0.0f;
            if (grPrev_ > maxGr) maxGr = grPrev_;
        }

        // Stereo link: 100 % = one gain for both; less = ease each channel toward
        // its own headroom so a hard pan doesn't pull the other side down.
        float gL = gain, gR = gain;
        if (link < 0.999f) {
            float tL = dL > ceilLin ? ceilLin / dL : 1.0f;
            float tR = dR > ceilLin ? ceilLin / dR : 1.0f;
            gL = link * gain + (1.0f - link) * std::min(gain < 1.0f ? gain : 1.0f, tL);
            gR = link * gain + (1.0f - link) * std::min(gain < 1.0f ? gain : 1.0f, tR);
        }

        // A fast unfiltered safety detector protects short inter-sample peaks even
        // when the musical detector has a slow attack or a filtered sidechain.
        // Hold its maximum over the delay and reconstruction window, so the same
        // attenuation covers all samples contributing to the detected peak.
        // The meter and the auto release read the linked gain (as before #1088), now
        // including the guard; sample-peak mode keeps its exact pre-guard behaviour.
        if constexpr (tpMode) {
            const float guard =
                applyTruePeakGuard(std::max(guardL, guardR), la + 2 * kTpDelay, static_cast<float>(relC));
            const float safe = guard > ceilLin ? ceilLin / guard : 1.0f;
            gL = std::min(gL, safe);
            gR = std::min(gR, safe);
            const float linkedGain = std::min(gain, safe);
            grPrev_ = linkedGain < 1.0f ? -20.0f * std::log10(std::max(1e-6f, linkedGain)) : 0.0f;
            if (grPrev_ > maxGr) maxGr = grPrev_;
        }

        // Look-ahead: apply the gain (already ducked) to the delayed sample.
        laBuf_[static_cast<size_t>(laW_ * 2)] = l;
        laBuf_[static_cast<size_t>(laW_ * 2 + 1)] = r;
        int rp = laW_ - la;
        if (rp < 0) rp += laMax_;
        const float dryL = laBuf_[static_cast<size_t>(rp * 2)], dryR = laBuf_[static_cast<size_t>(rp * 2 + 1)];
        float ol = dryL * gL, or_ = dryR * gR;
        if (++laW_ >= laMax_) laW_ = 0;

        // Character soft-clip (Glue) then the hard safety ceiling — brick wall. A
        // transient that reaches the clip (Punch lets the attack through) is counted.
        if (soft > 0.0f) {
            ol = softClip(ol, ceilLin, soft);
            or_ = softClip(or_, ceilLin, soft);
        }
        const bool clipping = std::max(std::fabs(ol), std::fabs(or_)) > ceilLin * 1.0001f;
        ol = std::clamp(ol, -ceilLin, ceilLin);
        or_ = std::clamp(or_, -ceilLin, ceilLin);
        if (clipping) {
            if (clipHold_ <= 0) ++clips_;
            clipHold_ = clipHoldN_;
            cClip_ = 1.0f;
        } else if (clipHold_ > 0)
            --clipHold_;

        buf[i * 2] = delta ? dryL - ol : ol;
        buf[i * 2 + 1] = delta ? dryR - or_ : or_;

        const float aOut = std::max(std::fabs(ol), std::fabs(or_));
        outPk = std::max(outPk, aOut);
        tpPk = std::max(tpPk, std::max(tpOut_[0].push(ol, tpCoefficients), tpOut_[1].push(or_, tpCoefficients)));

        // Level window cell.
        cIn_ = std::max(cIn_, aIn);
        cOut_ = std::max(cOut_, aOut);
        cGrMax_ = std::max(cGrMax_, grPrev_);
        cGrSum_ += grPrev_;
        if (aIn > ceilLin) ++cOver_;
        cRelSum_ += relEff;
        if (++cN_ >= lvlCellN_) pushLevelCell();

        // K-weighted loudness on the limited output (what actually ships).
        float kl = kWeight(0, ol), kr = kWeight(1, or_);
        float ms = kl * kl + kr * kr;
        shortSum_ += ms - msRing_[static_cast<size_t>(msW_)];
        msRing_[static_cast<size_t>(msW_)] = ms;
        int momTail = msW_ - momN_;
        if (momTail < 0) momTail += shortN_;
        momSum_ += ms - msRing_[static_cast<size_t>(momTail)];
        if (++msW_ >= shortN_) msW_ = 0;
        ++loudSamples_;
        if (++hop_ >= hopN_) {
            hop_ = 0;
            onHop();
        }
    };
    // Gain glide (#559): the ramp runs only over the frames right after a move; a settled
    // block is the plain fixed-gain loop.
    const int32_t glide = gainRamp_.begin(inGain, frames);
    const auto render = [&]<bool truePeakMode>() NOTA_FORCE_INLINE_LAMBDA {
        for (int32_t i = 0; i < glide; ++i) sample.template operator()<truePeakMode>(i, gainRamp_.next());
        for (int32_t i = glide; i < frames; ++i) sample.template operator()<truePeakMode>(i, inGain);
    };
    if (tpMode) {
        // The true-peak loop lives in its own function: two more inlined copies of the
        // body here cost the default sample-peak loop its inlining (instruction gate).
        const auto renderTruePeak = [&]() NOTA_NOINLINE_LAMBDA { render.template operator()<true>(); };
        renderTruePeak();
    } else
        render.template operator()<false>();

    if (selfSilent && keySilent && outPk <= 1.0e-5f) quietSamples_ += static_cast<uint64_t>(frames);
    else {
        quietSamples_ = 0;
        idle_ = false;
    }
    if (quietSamples_ > kIdleSamples) idle_ = true;

    // Publish meters (dB; peaks in dBFS, GR positive-down).
    const float inDb = db(inPk), outDb = db(outPk), tpDb = db(tpPk);
    inPeak_.store(inDb, std::memory_order_relaxed);
    outPeak_.store(outDb, std::memory_order_relaxed);
    truePeak_.store(tpDb, std::memory_order_relaxed);
    gr_.store(maxGr, std::memory_order_relaxed);
    if (frames > 0) {
        pkInHold_ = std::max(pkInHold_, inDb);
        pkOutHold_ = std::max(pkOutHold_, outDb);
        maxGrHold_ = std::max(maxGrHold_, maxGr);
        tpHold_ = std::max(tpHold_, tpDb);
    }
    pkInHoldA_.store(pkInHold_, std::memory_order_relaxed);
    pkOutHoldA_.store(pkOutHold_, std::memory_order_relaxed);
    maxGrHoldA_.store(maxGrHold_, std::memory_order_relaxed);
    tpHoldA_.store(tpHold_, std::memory_order_relaxed);
    clipsA_.store(static_cast<float>(clips_), std::memory_order_relaxed);
    relNowA_.store(relEff, std::memory_order_relaxed);
    deltaA_.store(delta ? 1.0f : 0.0f, std::memory_order_relaxed);
    scBuf_ = nullptr;
}

void Ceiling::pushSilentCell(float relEff) {
    const int h = lvlHead_.load(std::memory_order_relaxed);
    lvl_[L_In][static_cast<size_t>(h)] = -120.0f;
    lvl_[L_Out][static_cast<size_t>(h)] = -120.0f;
    lvl_[L_GrMax][static_cast<size_t>(h)] = 0.0f;
    lvl_[L_Clip][static_cast<size_t>(h)] = 0.0f;
    lvl_[L_Over][static_cast<size_t>(h)] = 0.0f;
    lvl_[L_Rel][static_cast<size_t>(h)] = relEff;
    lvl_[L_GrAvg][static_cast<size_t>(h)] = 0.0f;
    lvlHead_.store((h + 1) % kLvl, std::memory_order_relaxed);
    cIn_ = cOut_ = cGrMax_ = cClip_ = 0.0f;
    cGrSum_ = cRelSum_ = 0.0;
    cOver_ = 0;
    cN_ = 0;
}

void Ceiling::deviceAction(int32_t id, int32_t /*iarg*/, float /*farg*/) {
    if (id == 0) resetPeaksReq_.store(true, std::memory_order_release);
    else if (id == 1)
        resetLoudReq_.store(true, std::memory_order_release);
}

int32_t Ceiling::scopeRead(float* out, int32_t maxSamples) const {
    if (!out || maxSamples <= 0) return 0;
    float t[kTele] = {};
    t[S_InPeak] = inPeak_.load(std::memory_order_relaxed);
    t[S_OutPeak] = outPeak_.load(std::memory_order_relaxed);
    t[S_Gr] = gr_.load(std::memory_order_relaxed);
    t[S_LufsM] = lufsM_.load(std::memory_order_relaxed);
    t[S_LufsS] = lufsS_.load(std::memory_order_relaxed);
    t[S_LufsI] = lufsI_.load(std::memory_order_relaxed);
    t[S_TruePeak] = truePeak_.load(std::memory_order_relaxed);
    t[S_PeakInHold] = pkInHoldA_.load(std::memory_order_relaxed);
    t[S_PeakOutHold] = pkOutHoldA_.load(std::memory_order_relaxed);
    t[S_MaxGrHold] = maxGrHoldA_.load(std::memory_order_relaxed);
    t[S_TpHold] = tpHoldA_.load(std::memory_order_relaxed);
    t[S_Lra] = lraA_.load(std::memory_order_relaxed);
    t[S_Plr] = t[S_LufsI] > -119.0f && t[S_TpHold] > -119.0f ? t[S_TpHold] - t[S_LufsI] : 0.0f;
    t[S_RelNow] = relNowA_.load(std::memory_order_relaxed);
    t[S_Clips] = clipsA_.load(std::memory_order_relaxed);
    t[S_SampleRate] = srA_.load(std::memory_order_relaxed);
    t[S_Cpu] = readScopeCpuLoad();
    t[S_Latency] = static_cast<float>(latencySamples());
    t[S_LvlCells] = static_cast<float>(kLvl);
    t[S_LoudCells] = static_cast<float>(kLoud);
    t[S_LvlSeconds] = static_cast<float>(kLvlSeconds);
    t[S_LoudSeconds] = static_cast<float>(kLoudSeconds);
    t[S_Delta] = deltaA_.load(std::memory_order_relaxed);
    t[S_Measured] = measuredA_.load(std::memory_order_relaxed);
    t[S_MaxM] = maxMA_.load(std::memory_order_relaxed);
    t[S_MaxS] = maxSA_.load(std::memory_order_relaxed);

    // Window statistics from the level cells.
    const int lh = lvlHead_.load(std::memory_order_relaxed);
    double overSum = 0.0, grSum = 0.0;
    int grN = 0, cells = 0;
    float winGr = 0.0f, winIn = -120.0f, winOut = -120.0f, relMin = 1e9f, relMax = 0.0f;
    for (int k = 0; k < kLvl; ++k) {
        const int c = (lh + k) % kLvl;
        if (lvl_[L_In][static_cast<size_t>(c)] <= -119.0f && lvl_[L_Rel][static_cast<size_t>(c)] <= 0.0f)
            continue; // empty cell
        ++cells;
        overSum += lvl_[L_Over][static_cast<size_t>(c)];
        winGr = std::max(winGr, lvl_[L_GrMax][static_cast<size_t>(c)]);
        winIn = std::max(winIn, lvl_[L_In][static_cast<size_t>(c)]);
        winOut = std::max(winOut, lvl_[L_Out][static_cast<size_t>(c)]);
        if (lvl_[L_In][static_cast<size_t>(c)] > -70.0f) {
            grSum += lvl_[L_GrAvg][static_cast<size_t>(c)];
            ++grN;
        }
        if (lvl_[L_GrMax][static_cast<size_t>(c)] > 0.1f && lvl_[L_Rel][static_cast<size_t>(c)] > 0.0f) {
            relMin = std::min(relMin, lvl_[L_Rel][static_cast<size_t>(c)]);
            relMax = std::max(relMax, lvl_[L_Rel][static_cast<size_t>(c)]);
        }
    }
    t[S_OverPct] = cells > 0 ? static_cast<float>(overSum / cells) : 0.0f;
    t[S_AvgGr] = grN > 0 ? static_cast<float>(grSum / grN) : 0.0f;
    t[S_WinMaxGr] = winGr;
    t[S_WinInPeak] = winIn;
    t[S_WinOutPeak] = winOut;
    if (relMax <= 0.0f) relMin = relMax = t[S_RelNow];
    t[S_RelMin] = relMin;
    t[S_RelMax] = relMax;

    int32_t n = 0;
    for (int k = 0; k < kTele && n < maxSamples; ++k) out[n++] = t[k];
    for (int s = 0; s < kLvlSeries; ++s)
        for (int k = 0; k < kLvl && n < maxSamples; ++k)
            out[n++] = lvl_[static_cast<size_t>(s)][static_cast<size_t>((lh + k) % kLvl)];
    const int dh = loudHead_.load(std::memory_order_relaxed);
    for (int s = 0; s < kLoudSeries; ++s)
        for (int k = 0; k < kLoud && n < maxSamples; ++k)
            out[n++] = loud_[static_cast<size_t>(s)][static_cast<size_t>((dh + k) % kLoud)];
    return n;
}

const char* Ceiling::paramName(int32_t i) const {
    static const char* nm[kNumParams] = {"Ceiling", "Gain", "Release", "AutoRelease", "Character", "Lookahead",
        "StereoLink", "True Peak", "Delta", "SC HP", "Target", "View"};
    return (i >= 0 && i < kNumParams) ? nm[i] : "";
}

float Ceiling::paramMin(int32_t i) const {
    switch (i) {
    case Ceil: return -12.0f;
    case Gain: return -12.0f;
    case Release: return 1.0f;
    case ScHp: return 20.0f;
    case Target: return -30.0f;
    default: return 0.0f;
    }
}

float Ceiling::paramMax(int32_t i) const {
    switch (i) {
    case Ceil: return 0.0f;
    case Gain: return 24.0f;
    case Release: return 1000.0f;
    case Character: return 2.0f;
    case Lookahead: return 10.0f;
    case StereoLink: return 100.0f;
    case ScHp: return 500.0f;
    case Target: return -5.0f;
    default: return 1.0f;
    }
}

float Ceiling::getParam(int32_t i) const {
    return (i >= 0 && i < kNumParams) ? p_[i].load(std::memory_order_relaxed) : 0.0f;
}

void Ceiling::setParam(int32_t i, float v) {
    if (i >= 0 && i < kNumParams) p_[i].store(std::clamp(v, paramMin(i), paramMax(i)), std::memory_order_relaxed);
    wake();
}

std::string Ceiling::deviceText(int32_t id) const {
    char b[1000];
    static const char* chars[3] = {"Clean", "Punch", "Glue"};
    if (id == 0) {
        std::string s = chars[std::clamp(static_cast<int>(std::lround(get(Character))), 0, 2)];
        std::snprintf(b, sizeof b, " - gain %+.1f dB - ceiling %.1f dB%s", get(Gain), get(Ceil),
            get(TruePeak) > 0.5f ? " TP" : "");
        s += b;
        if (get(AutoRelease) > 0.5f) std::snprintf(b, sizeof b, " - release auto (from %.0f ms)", get(Release));
        else
            std::snprintf(b, sizeof b, " - release %.0f ms", get(Release));
        s += b;
        std::snprintf(b, sizeof b, " - look-ahead %.1f ms - link %.0f %%", get(Lookahead), get(StereoLink));
        s += b;
        if (get(ScHp) > 20.5f) {
            std::snprintf(b, sizeof b, " - SC HP %.0f Hz", get(ScHp));
            s += b;
        }
        if (scTrackId_.load(std::memory_order_relaxed) >= 0) {
            std::snprintf(b, sizeof b, " - key from track %d", scTrackId_.load(std::memory_order_relaxed));
            s += b;
        }
        std::snprintf(b, sizeof b, " - target %.0f LUFS", get(Target));
        s += b;
        if (get(Delta) > 0.5f) s += " - DELTA (playing what it removes)";
        return s;
    }
    if (id == 1) {
        float sc[kTele];
        scopeRead(sc, kTele);
        auto lv = [](float v) {
            char t[24];
            if (v <= -119.0f) std::snprintf(t, sizeof t, "-inf");
            else
                std::snprintf(t, sizeof t, "%.1f", v);
            return std::string(t);
        };
        const float fromTarget = sc[S_LufsI] > -119.0f ? sc[S_LufsI] - get(Target) : 0.0f;
        std::snprintf(b, sizeof b,
            "GR %.1f dB (window avg %.1f, max %.1f; max since reset %.1f) - in %s dBFS, out %s dBFS - peaks since "
            "reset "
            "in %s, out %s, true peak %s dBTP - over the ceiling %.0f %% of the last 4 s - release now %.0f ms "
            "(%.0f..%.0f) - "
            "%.0f transients reached the clip - LUFS M %s, S %s, I %s (%.0f s measured, %s LU from target %.0f) - "
            "LRA %.1f LU - PLR %.1f dB - latency %.0f samples",
            sc[S_Gr], sc[S_AvgGr], sc[S_WinMaxGr], sc[S_MaxGrHold], lv(sc[S_InPeak]).c_str(), lv(sc[S_OutPeak]).c_str(),
            lv(sc[S_PeakInHold]).c_str(), lv(sc[S_PeakOutHold]).c_str(), lv(sc[S_TpHold]).c_str(),
            sc[S_OverPct] * 100.0f, sc[S_RelNow], sc[S_RelMin], sc[S_RelMax], sc[S_Clips], lv(sc[S_LufsM]).c_str(),
            lv(sc[S_LufsS]).c_str(), lv(sc[S_LufsI]).c_str(), sc[S_Measured],
            sc[S_LufsI] > -119.0f ? lv(fromTarget).c_str() : "n/a", get(Target), sc[S_Lra], sc[S_Plr], sc[S_Latency]);
        std::string s = b;
        if (sc[S_Delta] > 0.5f) s += " - DELTA on";
        return s;
    }
    if (id == 2) {
        return "Params are in their own units (not 0..1). Ceiling: -12..0 dB, the output never passes it (dBTP with "
               "True Peak). "
               "Gain: -12..+24 dB into the limiter. Release: 1..1000 ms (times the character: Clean x1, Punch x0.65, "
               "Glue x2.6). "
               "AutoRelease: >= 0.5 slows the release as the reduction deepens (x1 at 1 dB .. x5 at 7 dB). Character: "
               "0 Clean "
               "(transparent, 0.2 ms attack), 1 Punch (2 ms attack - lets the attack through to the clip), 2 Glue "
               "(slow, with a "
               "soft knee under the ceiling). Lookahead: 0..10 ms (the latency). StereoLink: 0..100 % (100 = one gain "
               "for both "
               "channels). True Peak: >= 0.5 detects the 4x inter-sample peak. Delta: >= 0.5 plays what the limiter "
               "removes "
               "(in - out). SC HP: 20..500 Hz high-pass on the detector (20 = off). Target: -30..-5 LUFS, the loudness "
               "the "
               "meters compare against (-14 streaming, -16 podcast, -23 broadcast); it does not change the sound.";
    }
    return {};
}

void Ceiling::onHop() {
    const float m = loudSamples_ >= momN_ ? lufs(momSum_ / momN_) : -120.0f;
    const float s =
        loudSamples_ >= momN_
            ? lufs(shortSum_ / static_cast<double>(std::max<int64_t>(1, std::min<int64_t>(loudSamples_, shortN_))))
            : -120.0f;
    lufsM_.store(m, std::memory_order_relaxed);
    lufsS_.store(s, std::memory_order_relaxed);
    if (m > maxM_) {
        maxM_ = m;
        maxMA_.store(m, std::memory_order_relaxed);
    }
    if (loudSamples_ >= shortN_ && s > maxS_) {
        maxS_ = s;
        maxSA_.store(s, std::memory_order_relaxed);
    }

    if (loudSamples_ >= momN_ && m > -70.0f) { // absolute gate
        const int bin = std::clamp(static_cast<int>((m - kHistLo) * 10.0), 0, kHistBins - 1);
        histCount_[static_cast<size_t>(bin)] += 1.0;
        histSum_[static_cast<size_t>(bin)] += momSum_ / momN_;
        double sumMs = 0.0, n = 0.0;
        for (int k = 0; k < kHistBins; ++k) {
            sumMs += histSum_[static_cast<size_t>(k)];
            n += histCount_[static_cast<size_t>(k)];
        }
        if (n >= 1.0) {
            const double relGate = lufs(sumMs / n) - 10.0; // relative gate
            const int gb = std::clamp(static_cast<int>(std::ceil((relGate - kHistLo) * 10.0)), 0, kHistBins - 1);
            double gSum = 0.0, gN = 0.0;
            for (int k = gb; k < kHistBins; ++k) {
                gSum += histSum_[static_cast<size_t>(k)];
                gN += histCount_[static_cast<size_t>(k)];
            }
            if (gN >= 1.0) lufsI_.store(lufs(gSum / gN), std::memory_order_relaxed);
        }
        measuredA_.store(static_cast<float>(static_cast<double>(loudSamples_) / sr_), std::memory_order_relaxed);
    }
    // Loudness range (EBU Tech 3342): short-term values, −70 absolute and −20 LU relative
    // gates, the spread between the 10th and the 95th percentile.
    if (loudSamples_ >= shortN_ && s > -70.0f) {
        const int bin = std::clamp(static_cast<int>((s - kHistLo) * 10.0), 0, kHistBins - 1);
        lraHist_[static_cast<size_t>(bin)] += 1.0;
        double e = 0.0, n = 0.0;
        for (int k = 0; k < kHistBins; ++k)
            if (lraHist_[static_cast<size_t>(k)] > 0.0) {
                e += lraHist_[static_cast<size_t>(k)] * std::pow(10.0, (kHistLo + (k + 0.5) * 0.1) / 10.0);
                n += lraHist_[static_cast<size_t>(k)];
            }
        if (n >= 2.0) {
            const double gate = 10.0 * std::log10(e / n) - 20.0;
            const int gb = std::clamp(static_cast<int>(std::ceil((gate - kHistLo) * 10.0)), 0, kHistBins - 1);
            double cnt = 0.0;
            for (int k = gb; k < kHistBins; ++k) cnt += lraHist_[static_cast<size_t>(k)];
            if (cnt >= 2.0) {
                double acc = 0.0;
                int lo = -1, hi = -1;
                for (int k = gb; k < kHistBins; ++k) {
                    acc += lraHist_[static_cast<size_t>(k)];
                    if (lo < 0 && acc >= 0.10 * cnt) lo = k;
                    if (hi < 0 && acc >= 0.95 * cnt) {
                        hi = k;
                        break;
                    }
                }
                if (lo >= 0 && hi >= 0) lraA_.store(static_cast<float>((hi - lo) * 0.1), std::memory_order_relaxed);
            }
        }
    }
    // 60 s window: one cell every 5 hops (0.5 s).
    if (++hopInCell_ >= 5) {
        hopInCell_ = 0;
        const int h = loudHead_.load(std::memory_order_relaxed);
        loud_[0][static_cast<size_t>(h)] = m;
        loud_[1][static_cast<size_t>(h)] = s;
        loud_[2][static_cast<size_t>(h)] = lufsI_.load(std::memory_order_relaxed);
        loudHead_.store((h + 1) % kLoud, std::memory_order_relaxed);
    }
}

void Ceiling::pushLevelCell() {
    const int h = lvlHead_.load(std::memory_order_relaxed);
    lvl_[L_In][static_cast<size_t>(h)] = db(cIn_);
    lvl_[L_Out][static_cast<size_t>(h)] = db(cOut_);
    lvl_[L_GrMax][static_cast<size_t>(h)] = cGrMax_;
    lvl_[L_Clip][static_cast<size_t>(h)] = cClip_;
    lvl_[L_Over][static_cast<size_t>(h)] = static_cast<float>(cOver_) / static_cast<float>(std::max(1, cN_));
    lvl_[L_Rel][static_cast<size_t>(h)] = static_cast<float>(cRelSum_ / std::max(1, cN_));
    lvl_[L_GrAvg][static_cast<size_t>(h)] = static_cast<float>(cGrSum_ / std::max(1, cN_));
    lvlHead_.store((h + 1) % kLvl, std::memory_order_relaxed);
    cIn_ = cOut_ = cGrMax_ = cClip_ = 0.0f;
    cGrSum_ = cRelSum_ = 0.0;
    cOver_ = 0;
    cN_ = 0;
}

void Ceiling::clearLevel() {
    for (int s = 0; s < kLvlSeries; ++s) lvl_[static_cast<size_t>(s)].fill(0.0f);
    lvl_[L_In].fill(-120.0f);
    lvl_[L_Out].fill(-120.0f);
    cIn_ = cOut_ = cGrMax_ = cClip_ = 0.0f;
    cGrSum_ = cRelSum_ = 0.0;
    cOver_ = 0;
    cN_ = 0;
    pkInHold_ = pkOutHold_ = tpHold_ = -120.0f;
    maxGrHold_ = 0.0f;
    clips_ = 0;
    clipHold_ = 0;
    pkInHoldA_.store(-120.0f);
    pkOutHoldA_.store(-120.0f);
    tpHoldA_.store(-120.0f);
    maxGrHoldA_.store(0.0f);
    clipsA_.store(0.0f);
}

void Ceiling::clearLoudness() {
    std::fill(histCount_.begin(), histCount_.end(), 0.0);
    std::fill(histSum_.begin(), histSum_.end(), 0.0);
    std::fill(lraHist_.begin(), lraHist_.end(), 0.0);
    for (auto& s : loud_) s.fill(-120.0f);
    loudSamples_ = 0;
    hopInCell_ = 0;
    maxM_ = maxS_ = -120.0f;
    std::fill(msRing_.begin(), msRing_.end(), 0.0f);
    momSum_ = shortSum_ = 0.0;
    msW_ = 0;
    hop_ = 0;
    lufsI_.store(-120.0f);
    lufsM_.store(-120.0f);
    lufsS_.store(-120.0f);
    lraA_.store(0.0f);
    measuredA_.store(0.0f);
    maxMA_.store(-120.0f);
    maxSA_.store(-120.0f);
}

} // namespace nota
