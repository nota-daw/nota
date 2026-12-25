// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Prism real-time DSP: TPT LR4 three-band crossover, per-channel decoupled peak/OTT/RMS
// detectors, sliding-window lookahead, Stereo Link, Mid/Side + Low-Side upward suppression,
// Feedback mode, Delta audition, and 2× oversampled soft clipping.

#include "Prism.h"
#include <nota/math/Constants.h>

#include "common/DeviceMath.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota {
namespace prism {

// Butterworth-Q TPT coefficients (Cytomic form, k = √2).
XCoe xcoef(double hz, double sr) {
    const double g = std::tan(nota::math::pi<double> * std::clamp(hz, 10.0, sr * 0.45) / sr);
    XCoe c;
    c.a1 = static_cast<float>(1.0 / (1.0 + g * (g + nota::math::sqrt2<float>)));
    c.a2 = static_cast<float>(g * c.a1);
    c.a3 = static_cast<float>(g * c.a2);
    return c;
}

void Splitter::reset() {
    a1.reset();
    b1.reset();
    c1.reset();
    ap2.reset();
    a2.reset();
    b2.reset();
    c2.reset();
}

void Splitter::setXovers(const XCoe& k1, const XCoe& k2) {
    for (auto* s : {&a1, &b1, &c1}) s->setCoeffs(k1.a1, k1.a2, k1.a3, nota::math::sqrt2<float>);
    for (auto* s : {&ap2, &a2, &b2, &c2}) s->setCoeffs(k2.a1, k2.a2, k2.a3, nota::math::sqrt2<float>);
}

void Splitter::run(float x, int nb, float out[3]) {
    if (nb <= 1) {
        out[0] = 0.0f;
        out[1] = x;
        out[2] = 0.0f;
        return;
    }
    float bp, lp, hp, notch;
    a1.processAll(x, lp, bp, hp, notch);
    const float hpx = x - nota::math::sqrt2<float> * bp - lp;
    float lb, ll, lh, ln;
    b1.processAll(lp, ll, lb, lh, ln);
    const float low = ll;
    float cb, cl, ch, cn;
    c1.processAll(hpx, cl, cb, ch, cn);
    const float rest = ch;
    if (nb == 2) {
        out[0] = low;
        out[1] = rest;
        out[2] = 0.0f;
        return;
    }
    float ab, al, ah, an;
    ap2.processAll(low, al, ab, ah, an);
    out[0] = low - 2.0f * nota::math::sqrt2<float> * ab;
    float b2b, b2l, b2h, b2n;
    a2.processAll(rest, b2l, b2b, b2h, b2n);
    const float hp2 = rest - nota::math::sqrt2<float> * b2b - b2l;
    float mb, ml, mh, mn;
    b2.processAll(b2l, ml, mb, mh, mn);
    out[1] = ml;
    float hb, hl, hh, hn;
    c2.processAll(hp2, hl, hb, hh, hn);
    out[2] = hh;
}

} // namespace prism

void Prism::process(float* buf, int32_t frames) {
    if (frames <= 0) return;
    const double sr = sr_;
    const auto cpuTimer = blockTimer(frames, sr);

    // ---- block parameters ----
    const float amount = get(Amount);
    const double tScale = timeScale(get(Time));
    const float upward = std::clamp(get(Upward), 0.0f, 1.0f);
    const float downward = std::clamp(get(Downward), 0.0f, 1.0f);
    const float inTarget = fast_math::dbToLin((get(Input) - 0.5f) * 48.0f);
    const float mixTarget = get(Mix);
    const bool depthScale = get(DepthScale) >= 0.5f;
    const float outDb = (get(Output) - 0.5f) * 48.0f;
    const float outTarget = fast_math::dbToLin(outDb * (depthScale ? mixTarget * amount : 1.0f));
    const int nb = 3 - std::clamp(static_cast<int>(std::lround(get(Bands) * 2.0f)), 0, 2);
    const float detRaw = get(Detect);
    const int detMode = detRaw >= 0.75f ? 2 : detRaw >= 0.25f ? 1 : 0; // 0 = Peak, 1 = OTT, 2 = RMS
    const bool rms = detMode == 2;
    const bool ottMode = detMode == 1;
    const int la = latencySamples();
    const bool autoMk = get(AutoMakeup) >= 0.5f;
    const bool clip = get(SoftClip) >= 0.5f;
    const bool listen = get(ScListen) >= 0.5f;
    const bool delta = get(Delta) >= 0.5f;
    const float link = std::clamp(get(StereoLink), 0.0f, 1.0f);
    const bool midSide = get(MidSide) >= 0.5f;
    const bool lowSideSup = midSide && get(LowSideSuppress) >= 0.5f;
    const bool feedback = get(Feedback) >= 0.5f && (ottMode ? la <= 2 : la == 0);
    int solo = std::clamp(static_cast<int>(std::lround(get(Solo) * 3.0f)), 0, 3) - 1;
    bool active[kBands] = {nb >= 2, true, nb >= 3};
    if (solo >= 0 && !active[solo]) solo = -1;

    if (midSide != prevMidSide_) {
        prevMidSide_ = midSide;
        for (auto& sp : split_) sp.reset();
        for (int b = 0; b < kBands; ++b) {
            std::fill(delay_[b].begin(), delay_[b].end(), 0.0f);
            std::fill(scDelay_[b].begin(), scDelay_[b].end(), 0.0f);
            for (int c = 0; c < 2; ++c) st_[b].ch[c].resetDynamics();
        }
        laW_ = 0;
    }

    const float* sc = (scBuf_ && scFrames_ >= frames) ? scBuf_ : nullptr;
    const float scGain = std::pow(10.0f, renderedSidechainGain() / 20.0f);

    struct BandCfg {
        float thrA, slopeA, atkA, relA, atkFast, relFast, slowAtk, relSlow;
        double ottRise, ottFall;
        float gain, thrB, thrBLin, slopeB, atkB, relB, floor, knee;
        bool bandOn, below, autoRel;
    };
    BandCfg cfg[kBands];
    auto coefMs = [sr](double ms) { return static_cast<float>(std::exp(-2.2 / (std::max(0.01, ms) * 0.001 * sr))); };
    auto poleMs = [sr](double ms) { return std::exp(-1.0 / (std::max(0.01, ms) * 0.001 * sr)); };
    for (int b = 0; b < kBands; ++b) {
        BandCfg& c = cfg[b];
        c.bandOn = get(BandOn(b)) >= 0.5f;
        c.thrA = static_cast<float>(threshAboveDb(get(P(b, AboveThresh))));
        c.slopeA = c.bandOn ? std::clamp(get(P(b, AboveRatio)), 0.0f, 1.0f) * amount * downward : 0.0f;
        const double atk = timeMs(get(P(b, Attack)), false) * tScale;
        const double rel = timeMs(get(P(b, Release)), true) * tScale;
        c.atkA = coefMs(atk);
        c.relA = coefMs(rel);
        c.ottRise = poleMs(atk);
        c.ottFall = poleMs(rel);
        c.atkFast = coefMs(atk * 0.35);
        c.relFast = coefMs(rel * 0.35);
        c.relSlow = coefMs(rel * 2.5);
        c.slowAtk = coefMs(std::max(atk * 4.0, 60.0 * tScale));
        c.autoRel = get(P(b, AutoRelease)) >= 0.5f;
        c.below = c.bandOn && get(P(b, BelowOn)) >= 0.5f;
        c.thrB = std::min(c.thrA, static_cast<float>(threshBelowDb(get(P(b, BelowThresh)))));
        c.thrBLin = fast_math::dbToLin(c.thrB);
        const double rb = ratioBelow(get(P(b, BelowRatio)));
        c.slopeB = c.below ? static_cast<float>(rb - 1.0) * amount * (rb < 1.0 ? upward : 1.0f) : 0.0f;
        c.atkB = coefMs(timeMs(get(P(b, BelowAttack)), false) * tScale);
        c.relB = coefMs(timeMs(get(P(b, BelowRelease)), true) * tScale);
        c.floor = get(P(b, Floor)) * 48.0f;
        c.knee = get(P(b, Knee)) * 24.0f;
        const float upOffset =
            (c.below && c.slopeB < 0.0f) ? 0.25f * -c.slopeB * std::min(c.floor, std::max(0.0f, c.thrB + 60.0f)) : 0.0f;
        const float mk = autoMk ? std::max(0.0f, 0.5f * c.slopeA * -c.thrA - upOffset) : 0.0f;
        c.gain = c.bandOn ? (get(P(b, Gain)) - 0.5f) * 48.0f + mk : 0.0f;
    }

    // Crossover targets (log Hz), kept ≥ 1/3 octave apart.
    float fl = static_cast<float>(xoverHz(get(XoverLow))), fh = static_cast<float>(xoverHz(get(XoverHigh)));
    fl = std::clamp(fl, 30.0f, 12000.0f);
    fh = std::clamp(fh, 40.0f, 16000.0f);
    if (fh < fl * 1.26f) {
        fh = std::min(16000.0f, fl * 1.26f);
        fl = std::min(fl, fh / 1.26f);
    }
    const float tl = std::log(fl), th = std::log(fh);
    const float xs = static_cast<float>(1.0 - std::exp(-static_cast<double>(kCtrl) / (0.02 * sr)));
    const float sm = static_cast<float>(1.0 - std::exp(-1.0 / (0.015 * sr)));
    const float rmsC = static_cast<float>(std::exp(-1.0 / (0.010 * sr)));
    const double ottRmsC = std::exp(-1.0 / (0.010 * sr));
    const float crestC = static_cast<float>(std::exp(-1.0 / (0.200 * sr)));
    const float clipC = 0.96605088f, clipT = 0.75f * clipC; // −0.3 dBFS ceiling, soft from −2.8 dBFS

    // Idle skip: silent input (and key) on settled bands leaves the buffer untouched.
    // Use −120 dBFS threshold so quiet reverb tails lifted by OTT never sleep prematurely.
    const bool inSilent = simd_audio::isSilent(buf, frames * 2, 1.0e-6f);
    const bool keySilent = sc == nullptr || simd_audio::isSilent(sc, frames * 2, 1.0e-6f);
    if (inSilent && keySilent && idle_) {
        for (int32_t i = 0; i < frames; ++i) {
            for (int b = 0; b < kBands; ++b) {
                float* d = delay_[b].data();
                float* sd = scDelay_[b].data();
                d[laW_ * 2] = d[laW_ * 2 + 1] = 0.0f;
                sd[laW_ * 2] = sd[laW_ * 2 + 1] = 0.0f;
            }
            if (++laW_ >= laSize_) laW_ = 0;
        }
        scBuf_ = nullptr;
        const float dec = static_cast<float>(std::exp(-frames / (0.3 * sr)));
        auto hold = [dec](std::atomic<float>& a, float v) {
            a.store(std::max(v, a.load(std::memory_order_relaxed) * dec), std::memory_order_relaxed);
        };
        hold(mOutL_, 0.0f);
        hold(mOutR_, 0.0f);
        hold(mIn_, 0.0f);
        clipA_.store(0.0f, std::memory_order_relaxed);
        for (int b = 0; b < kBands; ++b) {
            gr_[b].store(0.0f, std::memory_order_relaxed);
            boost_[b].store(0.0f, std::memory_order_relaxed);
            level_[b].store(-120.0f, std::memory_order_relaxed);
            inPeak_[b].store(-120.0f, std::memory_order_relaxed);
            wetPeak_[b].store(-120.0f, std::memory_order_relaxed);
            inPeakL_[b].store(-120.0f, std::memory_order_relaxed);
            inPeakR_[b].store(-120.0f, std::memory_order_relaxed);
            wetPeakL_[b].store(-120.0f, std::memory_order_relaxed);
            wetPeakR_[b].store(-120.0f, std::memory_order_relaxed);
        }
        return;
    }

    prism::XCoe k1 = prism::xcoef(std::exp(xl_), sr), k2 = prism::xcoef(std::exp(xh_), sr);
    split_[0].setXovers(k1, k2);
    split_[1].setXovers(k1, k2);
    scSplit_.setXovers(k1, k2);
    float grMax[kBands] = {}, boostMax[kBands] = {};
    float blkInDb[kBands] = {-120.0f, -120.0f, -120.0f};
    float blkWetDb[kBands] = {-120.0f, -120.0f, -120.0f};
    float blkMetric[kBands] = {-1.0f, -1.0f, -1.0f};
    float blkInLDb[kBands] = {-120.0f, -120.0f, -120.0f};
    float blkInRDb[kBands] = {-120.0f, -120.0f, -120.0f};
    float blkWetLDb[kBands] = {-120.0f, -120.0f, -120.0f};
    float blkWetRDb[kBands] = {-120.0f, -120.0f, -120.0f};
    float blkMetricL[kBands] = {-1.0f, -1.0f, -1.0f};
    float blkMetricR[kBands] = {-1.0f, -1.0f, -1.0f};
    float outPk[2] = {0.0f, 0.0f}, inPk = 0.0f, clipDb = 0.0f;
    const int laSize = laSize_;

    for (int32_t i = 0; i < frames; ++i) {
        if (--ctrl_ <= 0) {
            ctrl_ = kCtrl;
            xl_ += xs * (tl - xl_);
            xh_ += xs * (th - xh_);
            k1 = prism::xcoef(std::exp(xl_), sr);
            k2 = prism::xcoef(std::exp(xh_), sr);
            split_[0].setXovers(k1, k2);
            split_[1].setXovers(k1, k2);
            scSplit_.setXovers(k1, k2);
        }
        inS_ += sm * (inTarget - inS_);
        depthS_ += sm * (amount - depthS_);
        const float rawL = buf[i * 2] * inS_, rawR = buf[i * 2 + 1] * inS_;
        inPk = std::max(inPk, std::max(std::fabs(rawL), std::fabs(rawR)));
        // Mid/Side matrix (+6 dB Side pre-emphasis so Side hits the same threshold range as Mid).
        const float ch0In = midSide ? 0.5f * (rawL + rawR) : rawL;
        const float ch1In = midSide ? (rawL - rawR) : rawR;
        float b0[3], b1[3], kb[3];
        split_[0].run(ch0In, nb, b0);
        split_[1].run(ch1In, nb, b1);
        if (sc) scSplit_.run((sc[i * 2] + sc[i * 2 + 1]) * 0.5f * scGain, nb, kb);

        int rp = laW_ - la;
        if (rp < 0) rp += laSize;

        float wet0 = 0, wet1 = 0, dry0 = 0, dry1 = 0, lis0 = 0, lis1 = 0;
        for (int b = 0; b < kBands; ++b) {
            if (!active[b]) continue;
            const BandCfg& c = cfg[b];
            BandState& s = st_[b];

            // Smooth gain-computer parameters against zipper clicks.
            s.thrA += sm * (c.thrA - s.thrA);
            s.slopeA += sm * (c.slopeA - s.slopeA);
            s.thrB += sm * (c.thrB - s.thrB);
            s.slopeB += sm * (c.slopeB - s.slopeB);
            s.gain += sm * (c.gain - s.gain);
            s.knee += sm * (c.knee - s.knee);
            s.floor += sm * (c.floor - s.floor);
            const float effThrB = std::min(s.thrB, s.thrA);
            // Threshold-clamped envelope park floors/ceilings (respecting soft-knee width ±knee/2)
            // eliminate dead-zone climb/fall delay from silence→thrA and 0 dB→thrB.
            const float thrAStartLin = fast_math::dbToLin(s.thrA - 0.5f * s.knee);
            const float thrBStartLin = fast_math::dbToLin(effThrB + 0.5f * s.knee);

            // Keep the delay line un-boosted so dry stays exact unity across bypass/Depth/mode changes.
            // In OTT mode, apply the Depth-scaled pre-boost (1 + 0.52 * depth) to the detector and wet path.
            const float ottPre = (ottMode && c.bandOn) ? (1.0f + 0.52f * depthS_) : 1.0f;
            const float detIn[2] = {b0[b] * ottPre, b1[b] * ottPre};
            float* d = delay_[b].data();
            const float dCh[2] = {la > 0 ? d[rp * 2] : b0[b], la > 0 ? d[rp * 2 + 1] : b1[b]};
            d[laW_ * 2] = b0[b];
            d[laW_ * 2 + 1] = b1[b];

            float lvMeter[2], dispIn[2], dynCh[2], keyOut[2];
            float* sd = scDelay_[b].data();
            const float key0 = sc ? kb[b] : (feedback ? s.ch[0].prevOut : detIn[0]);
            const float key1 = sc ? kb[b] : (feedback ? s.ch[1].prevOut : detIn[1]);
            const double qLinked = static_cast<double>(key0) * key0 + static_cast<double>(key1) * key1 + 1.0e-25;
            for (int ch = 0; ch < 2; ++ch) {
                ChanState& cs = s.ch[ch];
                const float key = ch == 0 ? key0 : key1;
                keyOut[ch] = key;
                const float keySq = key * key;
                if (ottMode) {
                    // OTT detector:
                    //   q = l² + r² + 1e-25 (blended by StereoLink), 10 ms RMS in double,
                    //   linear amplitude envelope: rise e += A·(x − e) (A ≈ 0.99), fall e *= R (pure decay),
                    //   floor 1e-10 (−200 dBFS) for lush, even reverb tails down to −120 dB and below.
                    const double qSelf = 2.0 * static_cast<double>(key) * key + 1.0e-25;
                    const double q = qSelf + static_cast<double>(link) * (qLinked - qSelf);
                    cs.ottPower = q + ottRmsC * (cs.ottPower - q);
                    const double xAmp = std::sqrt(std::max(0.0, cs.ottPower));
                    const double xDet =
                        la > 2 ? static_cast<double>(cs.laMax.push(static_cast<float>(xAmp), la - 2)) : xAmp;
                    if (la <= 2 && cs.laMax.size > 0) cs.laMax.reset();
                    cs.ottEnv =
                        xDet > cs.ottEnv ? (cs.ottEnv + c.ottRise * (xDet - cs.ottEnv)) : (cs.ottEnv * c.ottFall);
                    if (cs.ottEnv < 1.0e-10) cs.ottEnv = 0.0;
                    const bool hasEnv = cs.ottEnv > 0.0;
                    const double envDbD = hasEnv ? 8.685889638065037 * std::log(cs.ottEnv) : -200.0;
                    const float envDb = static_cast<float>(std::max(-120.0, envDbD));
                    lvMeter[ch] = envDb;
                    cs.meterEnv = static_cast<float>(cs.ottEnv);
                    float dc = 0.0f;
                    if (hasEnv && envDbD > static_cast<double>(s.thrA) - 0.5 * s.knee) {
                        dc -= s.slopeA * prism::knee(static_cast<float>(envDbD) - s.thrA, s.knee);
                    }
                    if (std::fabs(s.slopeB) > 1e-5f) {
                        if (!hasEnv) {
                            dc += s.slopeB < 0.0f ? s.floor : -s.floor;
                        } else {
                            dc += std::clamp(-s.slopeB * prism::knee(effThrB - static_cast<float>(envDbD), s.knee),
                                -s.floor, s.floor);
                        }
                    }
                    if (lowSideSup && b == 0 && ch == 1 && dc > 0.0f) dc = 0.0f;
                    dynCh[ch] = dc;
                } else {
                    float rect;
                    if (rms) {
                        cs.ms = rmsC * cs.ms + (1.0f - rmsC) * keySq;
                        rect = std::sqrt(cs.ms);
                    } else {
                        rect = std::fabs(key);
                    }

                    // True sliding-window maximum over [t − la, t] for Above; aligned delay for Below.
                    float rectA = rect;
                    if (la > 0) {
                        rectA = cs.laMax.push(rect, la);
                    } else if (cs.laMax.size > 0) {
                        cs.laMax.reset();
                    }
                    sd[laW_ * 2 + ch] = rect;
                    const float rectB = la > 0 ? sd[rp * 2 + ch] : rect;

                    // --- Above envelope (parked at thrA − knee/2 for zero dead-zone attack lag) ---
                    // A parallel unclamped meterEnv tracks the full −120..0 dB range for meters and trace.
                    float atkEff = c.atkA, relEff = c.relA;
                    if (c.autoRel) {
                        cs.crestPk = std::max(std::max(1e-8f, keySq), crestC * cs.crestPk + (1.0f - crestC) * keySq);
                        cs.crestRms = std::max(1e-8f, crestC * cs.crestRms + (1.0f - crestC) * keySq);
                        const float crest = std::sqrt(cs.crestPk / cs.crestRms);
                        const float fastBlend = std::clamp((crest - 1.5f) / 4.5f, 0.0f, 1.0f);
                        atkEff = c.atkA + fastBlend * (c.atkFast - c.atkA);
                        relEff = c.relA + fastBlend * (c.relFast - c.relA);
                    }
                    if (rms) {
                        cs.meterEnv = rectA + (rectA > cs.meterEnv ? atkEff : relEff) * (cs.meterEnv - rectA);
                        const float seedA = std::max(cs.envA, thrAStartLin);
                        cs.envA = std::max(thrAStartLin, rectA + (rectA > seedA ? atkEff : relEff) * (seedA - rectA));
                        if (c.autoRel) {
                            const float seedS = std::max(cs.envS, thrAStartLin);
                            cs.envS = std::max(
                                thrAStartLin, rectA + (rectA > seedS ? c.slowAtk : c.relSlow) * (seedS - rectA));
                        } else {
                            cs.envS = cs.envA;
                        }
                    } else {
                        cs.meterPk = std::max(rectA, relEff * cs.meterPk);
                        cs.meterEnv = cs.meterPk > cs.meterEnv ? (atkEff * cs.meterEnv + (1.0f - atkEff) * cs.meterPk)
                                                               : cs.meterPk;
                        cs.pkHold = std::max(thrAStartLin, std::max(rectA, relEff * cs.pkHold));
                        const float seedA = std::max(cs.envA, thrAStartLin);
                        cs.envA = std::max(thrAStartLin,
                            cs.pkHold > seedA ? (atkEff * seedA + (1.0f - atkEff) * cs.pkHold) : cs.pkHold);
                        if (c.autoRel) {
                            const float seedS = std::max(cs.envS, thrAStartLin);
                            const float slowPk = std::max(thrAStartLin, std::max(rectA, c.relSlow * seedS));
                            cs.envS = std::max(thrAStartLin,
                                slowPk > seedS ? (c.slowAtk * seedS + (1.0f - c.slowAtk) * slowPk) : slowPk);
                        } else {
                            cs.envS = cs.envA;
                        }
                    }
                    const float yEnvA = std::max(cs.envA, cs.envS);

                    // --- Independent Below envelope (parked at thrB + knee/2 for instant tail lift/expand) ---
                    const float atkBEff = (rectB > c.thrBLin) ? std::min(c.atkB, c.atkA) : c.atkB;
                    if (rms) {
                        const float seedB = std::min(cs.envB, thrBStartLin);
                        cs.envB = std::min(thrBStartLin, rectB + (rectB > seedB ? atkBEff : c.relB) * (seedB - rectB));
                    } else {
                        cs.pkHoldB =
                            std::min(thrBStartLin, std::max(rectB, c.relB * std::min(cs.pkHoldB, thrBStartLin)));
                        const float seedB = std::min(cs.envB, thrBStartLin);
                        cs.envB = std::min(thrBStartLin,
                            cs.pkHoldB > seedB ? (atkBEff * seedB + (1.0f - atkBEff) * cs.pkHoldB) : cs.pkHoldB);
                    }

                    lvMeter[ch] = fast_math::linToDb(std::max(1e-6f, cs.meterEnv));
                    const float lvA = fast_math::linToDb(std::max(1e-6f, yEnvA));
                    const float lvB = fast_math::linToDb(std::max(1e-6f, cs.envB));
                    float dc = -s.slopeA * prism::knee(lvA - s.thrA, s.knee);
                    if (c.below || std::fabs(s.slopeB) > 1e-5f) {
                        float bDyn = std::clamp(-s.slopeB * prism::knee(effThrB - lvB, s.knee), -s.floor, s.floor);
                        // Inhibit upward lift only while Above is actively compressing (keeps reverb tails lush).
                        if (bDyn > 0.0f && lvA > s.thrA && s.slopeA > 0.01f) bDyn = 0.0f;
                        dc += bDyn;
                    }
                    if (lowSideSup && b == 0 && ch == 1 && dc > 0.0f) dc = 0.0f;
                    dynCh[ch] = dc;
                }

                // Program meter follows un-boosted band audio whenever detector diverges from per-channel input.
                if (sc || feedback || ottMode) {
                    const float pSq = dCh[ch] * dCh[ch];
                    float pRect;
                    if (rms || ottMode) {
                        cs.progMs = rmsC * cs.progMs + (1.0f - rmsC) * pSq;
                        pRect = std::sqrt(cs.progMs);
                    } else {
                        pRect = std::fabs(dCh[ch]);
                    }
                    if (rms || ottMode) {
                        cs.progEnv = pRect + (pRect > cs.progEnv ? c.atkA : c.relA) * (cs.progEnv - pRect);
                    } else {
                        const float pPk = std::max(pRect, c.relA * cs.progEnv);
                        cs.progEnv = pPk > cs.progEnv ? (c.atkA * cs.progEnv + (1.0f - c.atkA) * pPk) : pPk;
                    }
                    dispIn[ch] = fast_math::linToDb(std::max(1e-6f, cs.progEnv));
                } else {
                    cs.progEnv = cs.meterEnv;
                    cs.progMs = cs.ms;
                    dispIn[ch] = lvMeter[ch];
                }
            }

            // Stereo link: 1 = both take the safer (lower) gain; 0 = independent dual-mono / M-S.
            const float linkedDyn = std::min(dynCh[0], dynCh[1]);
            const float dyn0 = dynCh[0] + link * (linkedDyn - dynCh[0]);
            const float dyn1 = dynCh[1] + link * (linkedDyn - dynCh[1]);

            const float dispInM = std::max(dispIn[0], dispIn[1]);
            const float dynM = std::fabs(dyn0) >= std::fabs(dyn1) ? dyn0 : dyn1;
            const float dispWet0 = dispIn[0] + dyn0;
            const float dispWet1 = dispIn[1] + dyn1;
            const float dispWetM = dispInM + dynM;

            s.level = std::max(lvMeter[0], lvMeter[1]);
            s.dyn = dynM;
            const float grNow = std::max(0.0f, std::max(-dyn0, -dyn1));
            const float boNow = std::max(0.0f, std::max(dyn0, dyn1));
            if (grNow > grMax[b]) grMax[b] = grNow;
            if (boNow > boostMax[b]) boostMax[b] = boNow;

            const float metric = std::fabs(dynM) > 0.05f ? std::fabs(dynM) : (dispInM + 120.0f) * 1e-3f;
            if (metric >= blkMetric[b]) {
                blkMetric[b] = metric;
                blkInDb[b] = dispInM;
                blkWetDb[b] = dispWetM;
            }
            const float mL = std::fabs(dyn0) > 0.05f ? std::fabs(dyn0) : (dispIn[0] + 120.0f) * 1e-3f;
            if (mL >= blkMetricL[b]) {
                blkMetricL[b] = mL;
                blkInLDb[b] = dispIn[0];
                blkWetLDb[b] = dispWet0;
            }
            const float mR = std::fabs(dyn1) > 0.05f ? std::fabs(dyn1) : (dispIn[1] + 120.0f) * 1e-3f;
            if (mR >= blkMetricR[b]) {
                blkMetricR[b] = mR;
                blkInRDb[b] = dispIn[1];
                blkWetRDb[b] = dispWet1;
            }

            const float gDyn0 = fast_math::exp2f(dyn0 * 0.166096404744f);
            const float gDyn1 = fast_math::exp2f(dyn1 * 0.166096404744f);
            const float ottPost = (ottMode && c.bandOn) ? (1.0f + depthS_ * (b == 1 ? 0.927525f : 2.273047f)) : 1.0f;
            const float gMk = fast_math::exp2f(s.gain * 0.166096404744f) * ottPost;
            const float wd0 = dCh[0] * ottPre, wd1 = dCh[1] * ottPre;
            const float fb0 = wd0 * gDyn0, fb1 = wd1 * gDyn1;
            s.ch[0].prevOut = std::clamp(fb0, -16.0f, 16.0f);
            s.ch[1].prevOut = std::clamp(fb1, -16.0f, 16.0f);
            const float wb0 = fb0 * gMk, wb1 = fb1 * gMk;

            if (solo < 0 || b == solo) {
                wet0 += wb0;
                wet1 += wb1;
                dry0 += dCh[0];
                dry1 += dCh[1];
                lis0 += keyOut[0];
                lis1 += keyOut[1];
            }
            s.trPk = std::max(s.trPk, std::max(std::fabs(detIn[0]), std::fabs(detIn[1])));
        }
        if (++laW_ >= laSize) laW_ = 0;

        float y0, y1;
        mixS_ += sm * (mixTarget - mixS_);
        outS_ += sm * (outTarget - outS_);
        if (listen) {
            y0 = lis0;
            y1 = lis1;
        } else if (delta) {
            y0 = mixS_ * (wet0 - dry0);
            y1 = mixS_ * (wet1 - dry1);
        } else {
            y0 = (dry0 + mixS_ * (wet0 - dry0)) * outS_;
            y1 = (dry1 + mixS_ * (wet1 - dry1)) * outS_;
        }

        // Restore L/R from Mid/Side (exact unity inverse of the +6 dB Side matrix).
        const float yl = midSide ? (y0 + 0.5f * y1) : y0;
        const float yr = midSide ? (y0 - 0.5f * y1) : y1;
        buf[i * 2] = yl;
        buf[i * 2 + 1] = yr;

        inRing_[(specW_ + static_cast<uint32_t>(i)) & (kSpecLen - 1)] = 0.5f * (rawL + rawR);
        if (++traceCount_ >= traceDiv_) {
            traceCount_ = 0;
            const uint32_t tw = traceW_;
            for (int b = 0; b < kBands; ++b) {
                trIn_[b][tw & (kTraceLen - 1)] = active[b] ? st_[b].trPk : 0.0f;
                const float detM = std::max(st_[b].ch[0].meterEnv, st_[b].ch[1].meterEnv);
                trDet_[b][tw & (kTraceLen - 1)] = active[b] ? detM : 0.0f;
                st_[b].trPk = 0.0f;
            }
            traceW_ = tw + 1;
        }
    }

    // 2× polyphase oversampled soft clipping (−0.3 dBFS ceiling, soft from −2.8 dBFS).
    if (clip && !listen && !delta) {
        if (!clipWasActive_) {
            clipOs_.setActive(2);
            clipWasActive_ = true;
        }
        auto sat = [clipC, clipT](float a) {
            return a <= clipT ? a : clipT + (clipC - clipT) * fast_math::tanhPrecise((a - clipT) / (clipC - clipT));
        };
        for (int32_t off = 0; off < frames; off += clipMaxFrames_) {
            const int32_t chunk = std::min<int32_t>(clipMaxFrames_, frames - off);
            clipOs_.process(buf + off * 2, chunk, [&](float& sl, float& srS, int32_t) {
                const float al = std::fabs(sl), ar = std::fabs(srS);
                if (al > clipT) {
                    const float c2 = sat(al);
                    clipDb = std::max(clipDb, fast_math::linToDb(al / c2));
                    sl = std::copysign(c2, sl);
                }
                if (ar > clipT) {
                    const float c2 = sat(ar);
                    clipDb = std::max(clipDb, fast_math::linToDb(ar / c2));
                    srS = std::copysign(c2, srS);
                }
            });
        }
    } else if (clipWasActive_) {
        // Clear oversampler filter state when leaving soft-clip path so re-enabling never replays stale audio.
        clipOs_.setActive(1);
        float z[2]{};
        clipOs_.process(z, 1, [](float&, float&, int32_t) {});
        clipWasActive_ = false;
    }

    // Post-clip output spectrum ring & master output peaks.
    for (int32_t i = 0; i < frames; ++i) {
        const float yl = buf[i * 2], yr = buf[i * 2 + 1];
        outPk[0] = std::max(outPk[0], std::fabs(yl));
        outPk[1] = std::max(outPk[1], std::fabs(yr));
        outRing_[(specW_ + static_cast<uint32_t>(i)) & (kSpecLen - 1)] = 0.5f * (yl + yr);
    }
    specW_ += static_cast<uint32_t>(frames);
    specWA_.store(specW_, std::memory_order_release);
    traceWA_.store(traceW_, std::memory_order_release);
    scBuf_ = nullptr;

    // Inactive bands forget their state so re-enabling starts clean.
    for (int b = 0; b < kBands; ++b)
        if (!active[b]) {
            st_[b].ch[0].resetDynamics();
            st_[b].ch[1].resetDynamics();
            st_[b].dyn = 0.0f;
            st_[b].level = -120.0f;
        }

    if (inSilent && std::max(outPk[0], outPk[1]) <= 1.0e-5f) quietSamples_ += static_cast<uint64_t>(frames);
    else
        quietSamples_ = 0;
    idle_ = quietSamples_ > kIdleSamples;

    // ---- meters + CPU ----
    const float dec = static_cast<float>(std::exp(-frames / (0.3 * sr)));
    const float dbDec = static_cast<float>(90.0 * static_cast<double>(frames) / sr);
    auto hold = [dec](std::atomic<float>& a, float v) {
        a.store(std::max(v, a.load(std::memory_order_relaxed) * dec), std::memory_order_relaxed);
    };
    const float grDec = static_cast<float>(std::exp(-frames / (0.08 * sr)));
    for (int b = 0; b < kBands; ++b) {
        gr_[b].store(std::max(grMax[b], gr_[b].load(std::memory_order_relaxed) * grDec), std::memory_order_relaxed);
        boost_[b].store(
            std::max(boostMax[b], boost_[b].load(std::memory_order_relaxed) * grDec), std::memory_order_relaxed);
        level_[b].store(st_[b].level, std::memory_order_relaxed);
        if (!active[b]) {
            inPeak_[b].store(-120.0f, std::memory_order_relaxed);
            wetPeak_[b].store(-120.0f, std::memory_order_relaxed);
            inPeakL_[b].store(-120.0f, std::memory_order_relaxed);
            inPeakR_[b].store(-120.0f, std::memory_order_relaxed);
            wetPeakL_[b].store(-120.0f, std::memory_order_relaxed);
            wetPeakR_[b].store(-120.0f, std::memory_order_relaxed);
        } else {
            inPeak_[b].store(
                std::max(blkInDb[b], inPeak_[b].load(std::memory_order_relaxed) - dbDec), std::memory_order_relaxed);
            wetPeak_[b].store(
                std::max(blkWetDb[b], wetPeak_[b].load(std::memory_order_relaxed) - dbDec), std::memory_order_relaxed);
            inPeakL_[b].store(
                std::max(blkInLDb[b], inPeakL_[b].load(std::memory_order_relaxed) - dbDec), std::memory_order_relaxed);
            inPeakR_[b].store(
                std::max(blkInRDb[b], inPeakR_[b].load(std::memory_order_relaxed) - dbDec), std::memory_order_relaxed);
            wetPeakL_[b].store(std::max(blkWetLDb[b], wetPeakL_[b].load(std::memory_order_relaxed) - dbDec),
                std::memory_order_relaxed);
            wetPeakR_[b].store(std::max(blkWetRDb[b], wetPeakR_[b].load(std::memory_order_relaxed) - dbDec),
                std::memory_order_relaxed);
        }
    }
    hold(mOutL_, outPk[0]);
    hold(mOutR_, outPk[1]);
    hold(mIn_, inPk);
    clipA_.store(clipDb, std::memory_order_relaxed);
    bandsA_.store(nb, std::memory_order_relaxed);
    scActA_.store(sc != nullptr, std::memory_order_relaxed);
    xlA_.store(std::exp(xl_), std::memory_order_relaxed);
    xhA_.store(std::exp(xh_), std::memory_order_relaxed);
}

} // namespace nota
