// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Dynamic EQ-8 audio-thread DSP: cached parameter/filter bank, SIMD static Stereo path,
// 2x Natural Phase, 3 ms Lookahead PDC, M/S/L/R channel detection + Auto Threshold + Knee, and Solo audition.

#include "DynamicEq.h"
#include "common/DeviceMath.h"
#include "common/EqFilterBank.h"
#include "common/EqSimdChain.h"
#include "nota/dsp/primitives/BiquadCascade.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota {
namespace {

inline double stdCoef(double tSec, double sr) {
    return 1.0 - std::exp(-1.0 / (tSec * sr));
}

inline double extractRouteSample(double l, double r, int ch) noexcept {
    switch (ch) {
    case DynamicEq::ChLeft: return l;
    case DynamicEq::ChRight: return r;
    case DynamicEq::ChSide: return 0.5 * (l - r);
    default: return 0.5 * (l + r);
    }
}

} // namespace

void DynamicEq::process(float* buf, int32_t frames) {
    if (!buf || frames <= 0) return;
    const auto cpuTimer = blockTimer(frames, sr_);
    const double sr = sr_;
    const float* sc = (scBuf_ && scFrames_ >= frames) ? scBuf_ : nullptr;
    const double scGain = sc ? fast_math::dbToLin(renderedSidechainGain()) : 0.0;

    if (cachedFallSr_ != sr || cachedFallFrames_ != frames) {
        const double blockS = static_cast<double>(frames) / sr;
        cachedFall_ = static_cast<float>(std::exp(-blockS / 0.3));
        cachedFallSr_ = sr;
        cachedFallFrames_ = frames;
    }
    const float fall = cachedFall_;

    uint32_t w0 = ringW_.load(std::memory_order_relaxed);
    const bool ringOk = !ring_[0].empty();
    if (idle_ && simd_audio::isSilent(buf, frames * 2) && (sc == nullptr || simd_audio::isSilent(sc, frames * 2))) {
        scBuf_ = nullptr;
        scFrames_ = 0;
        keyLive_.store(sc ? 1.0f : 0.0f, std::memory_order_relaxed);
        if (ringOk) {
            devices::EqFilterBank::clearRing(ring_[0].data(), ringMask_, w0, frames);
            devices::EqFilterBank::clearRing(ring_[1].data(), ringMask_, w0, frames);
            if (scRingHasData_) {
                devices::EqFilterBank::clearRing(ring_[2].data(), ringMask_, w0, frames);
                scZeroedSamples_ += static_cast<uint32_t>(frames);
                if (scZeroedSamples_ > ringMask_) scRingHasData_ = false;
            }
            ringW_.store(w0 + static_cast<uint32_t>(frames), std::memory_order_release);
        }
        inPk_ *= fall;
        outPk_ *= fall;
        inPkA_.store(db(inPk_), std::memory_order_relaxed);
        outPkA_.store(db(outPk_), std::memory_order_relaxed);
        return;
    }

    const uint32_t g0 = paramGen_.load(std::memory_order_acquire);
    if (g0 != cachedGen_ || cachedSr_ != sr || anyMoving_) {
        const bool srChanged = cachedSr_ != sr;
        if (srChanged) {
            cachedGlideC_ = 1.0 - std::exp(-static_cast<double>(kCtrl) / (kGlideS * sr));
            cachedDetC_ = stdCoef(0.005, sr);
            cachedAutoC_ = stdCoef(1.2, sr);
            for (int b = 0; b < kBands; ++b) {
                bandSettled_[b] = false;
                cachedAtkMs_[b] = 0.0;
                cachedRelMs_[b] = 0.0;
            }
        }

        const bool allExt = get(Sidechain) >= 0.5f;
        const bool dynMaster = get(Dynamics) >= 0.5f;
        const double outGain = fast_math::dbToLin(static_cast<float>(clampd(get(Output), -18.0, 18.0)));
        const int phase = std::clamp(static_cast<int>(std::lround(get(PhaseMode))), 0, 1);
        const bool lookOn = get(Lookahead) >= 0.5f;
        const int solo = std::clamp(static_cast<int>(std::lround(get(Solo))), 0, kBands) - 1;
        cachedAllExt_ = allExt;
        cachedDynMaster_ = dynMaster;
        cachedOutGain_ = outGain;
        cachedPhase_ = phase;
        cachedLookOn_ = lookOn;
        cachedSolo_ = solo;

        if (phase != lastPhase_) {
            os_.setActive(phase == 1 ? 2 : 1);
            for (auto& bd : bands_) bd.reset();
            for (bool& s : bandSettled_) s = false;
            lastPhase_ = phase;
        }
        if (lookOn != lastLookahead_) {
            std::fill(lookBuf_.begin(), lookBuf_.end(), 0.0f);
            lookWrite_ = 0;
            lastLookahead_ = lookOn;
        }

        const double dspSr = phase == 1 ? sr * 2.0 : sr;
        if (cachedDspSr_ != dspSr) {
            for (bool& s : bandSettled_) s = false;
            cachedDspSr_ = dspSr;
        }

        int nextAct = 0;
        int nextDet = 0;
        bool anyDyn = false;
        bool anyAuto = false;
        bool anyNonSt = false;
        bool anyKey = false;
        bool anyMov = false;
        for (int b = 0; b < kBands; ++b) {
            const bool on = bp(b, On) > 0.5f;
            const int ty = typeOf(b);
            const int sl = slopeOf(b);
            const int ch = channelOf(b);
            const bool hasGain = devices::EqFilterBank::shapeUsesGain(ty);
            const double tF = fast_math::log2f(static_cast<float>(clampd(bp(b, Freq), 20.0, sr * 0.49)));
            const double tG = clampd(bp(b, Gain), -30.0, 30.0);
            const double tQ = fast_math::log2f(static_cast<float>(clampd(bp(b, Q), 0.025, 40.0)));
            const int mode = modeOf(b);
            const double thr = clampd(bp(b, Thresh), -60.0, 6.0);
            const double range = clampd(bp(b, Range), -30.0, 30.0);
            const bool autoThr = get(AutoThreshBase + b) >= 0.5f;
            const double knee = std::max(clampd(get(KneeBase + b), 0.0, 18.0), 0.25);

            const bool cfgSame = !srChanged && bandSettled_[b] && cachedOn_[b] == on && cachedType_[b] == ty &&
                                 cachedSlope_[b] == sl && cachedCh_[b] == ch && cachedTf_[b] == tF &&
                                 cachedTg_[b] == tG && cachedTq_[b] == tQ;

            cachedOn_[b] = on;
            cachedType_[b] = ty;
            cachedSlope_[b] = sl;
            cachedCh_[b] = ch;
            cachedRt_[b] = devices::EqFilterBank::routing(ch);
            cachedHasGain_[b] = hasGain;
            cachedTf_[b] = tF;
            cachedTg_[b] = tG;
            cachedTq_[b] = tQ;
            cachedMode_[b] = mode;
            cachedThr_[b] = thr;
            cachedRange_[b] = range;
            cachedAutoThr_[b] = autoThr;
            cachedInvKnee_[b] = 1.0 / knee;
            const double atkMs = clampd(bp(b, Attack), 0.1, 300.0);
            if (atkMs != cachedAtkMs_[b]) {
                cachedAtkMs_[b] = atkMs;
                cachedAtkC_[b] = stdCoef(atkMs * 0.001, sr);
            }
            const double relMs = clampd(bp(b, Release), 5.0, 2000.0);
            if (relMs != cachedRelMs_[b]) {
                cachedRelMs_[b] = relMs;
                cachedRelC_[b] = stdCoef(relMs * 0.001, sr);
            }
            cachedKeyExt_[b] = allExt || get(KeyBase + b) >= 0.5f;

            const bool activeForConfig = on || (b == solo);
            if (!activeForConfig) {
                wasOn_[b] = false;
                cachedDyn_[b] = false;
                dynDb_[b] = 0.0;
                dynAppliedDb_[b] = 0.0;
                glMoving_[b] = false;
                bandSettled_[b] = false;
                continue;
            }

            if (!primed_ || !wasOn_[b]) {
                glF_[b] = tF;
                glG_[b] = tG;
                glQ_[b] = tQ;
                bandSettled_[b] = false;
            }
            if (ch != lastChannel_[b]) {
                bands_[b].reset();
                lastChannel_[b] = ch;
                bandSettled_[b] = false;
            }
            wasOn_[b] = true;

            const bool mov = glF_[b] != tF || glG_[b] != tG || glQ_[b] != tQ;
            glMoving_[b] = mov;
            anyMov |= mov;
            const double f0 = fast_math::exp2f(static_cast<float>(glF_[b]));
            const double gStat = glG_[b];
            const double q = fast_math::exp2f(static_cast<float>(glQ_[b]));
            cachedF0_[b] = f0;
            cachedGStat_[b] = gStat;
            cachedQ_[b] = q;

            const bool wasDyn = cachedDyn_[b];
            const bool dyn = dynMaster && hasGain && mode != DynOff && solo < 0;
            cachedDyn_[b] = dyn;
            if (!dyn) {
                dynDb_[b] = 0.0;
                dynAppliedDb_[b] = 0.0;
            }
            if (!cfgSame || dyn || wasDyn != dyn) bandSettled_[b] = false;

            detAct_[nextDet++] = b;
            if (on) act_[nextAct++] = b;
            if (ch != ChStereo) anyNonSt = true;
            if (dyn) anyDyn = true;
            if (autoThr) anyAuto = true;
            if (cachedKeyExt_[b]) anyKey = true;

            if (!cfgSame || mov || !bandSettled_[b]) {
                detSect_[b].c = dsp::BiquadCascade::bandpass(sr, f0, std::max(q, 0.5));
                if (solo < 0 && on) {
                    dsp::BiquadCoeffs cb[kMaxSec]{};
                    const int nSec =
                        devices::EqFilterBank::buildBand(cb, ty, sl, dspSr, f0, gStat + dynAppliedDb_[b], q);
                    bands_[b].setStages(nSec);
                    for (int k = 0; k < nSec; ++k) bands_[b].setSection(k, cb[k]);
                }
                bandSettled_[b] = !mov && !dyn && solo < 0 && on;
            }
        }
        nAct_ = nextAct;
        nDetAct_ = nextDet;
        anyDyn_ = anyDyn;
        anyAutoThr_ = anyAuto;
        anyNonStereo_ = anyNonSt;
        anyKeyExt_ = anyKey;
        anyMoving_ = anyMov;
        primed_ = true;

        if (paramGen_.load(std::memory_order_acquire) == g0) {
            cachedGen_ = g0;
            cachedSr_ = sr;
        }
    }

    const float inPk = devices::writeMidRingWithPeak(ringOk ? ring_[0].data() : nullptr, ringMask_, w0, buf, frames);
    const bool inSilent = (inPk <= 1.0e-5f) && simd_audio::isSilent(buf, frames * 2);
    if (ringOk) {
        if (sc) {
            devices::EqFilterBank::writeMidRing(ring_[2].data(), ringMask_, w0, sc, frames, static_cast<float>(scGain));
            scRingHasData_ = true;
            scZeroedSamples_ = 0;
        } else if (scRingHasData_) {
            devices::EqFilterBank::clearRing(ring_[2].data(), ringMask_, w0, frames);
            scZeroedSamples_ += static_cast<uint32_t>(frames);
            if (scZeroedSamples_ > ringMask_) scRingHasData_ = false;
        }
    }

    const int solo = cachedSolo_;
    const int phase = cachedPhase_;
    const int32_t lookDelay = cachedLookOn_ ? lookaheadSamples_ : 0;
    const bool anyExt = (sc != nullptr) && anyKeyExt_;
    const double detC = cachedDetC_;

    double lvlMax[kBands]{};
    for (int b = 0; b < kBands; ++b) lvlMax[b] = -120.0;
    float outPk = 0.0f;

    if (solo < 0 && !anyDyn_ && !anyMoving_ && lookDelay == 0 && phase == 0 && !anyNonStereo_ && !anyExt &&
        !anyAutoThr_) {
        if (lastSoloKey_ >= 0) {
            soloCascade_.reset();
            lastSoloKey_ = -1;
        }
        double envPk[kBands]{};
        auto runDetectorMidSlice = [&](const float* mid, int32_t count) {
            for (int a = 0; a < nAct_; ++a) {
                const int b = act_[a];
                const dsp::BiquadCoeffs c = detSect_[b].c;
                double z1 = detSect_[b].z1, z2 = detSect_[b].z2;
                double env = detEnv_[b], maxE = envPk[b];
                for (int32_t i = 0; i < count; ++i) {
                    const double x = mid[i];
                    const double y = c.b0 * x + z1;
                    z1 = c.b1 * x - c.a1 * y + z2;
                    z2 = c.b2 * x - c.a2 * y;
                    env += (std::fabs(y) - env) * detC;
                    if (env > maxE) maxE = env;
                }
                detSect_[b].z1 = z1;
                detSect_[b].z2 = z2;
                detEnv_[b] = env;
                envPk[b] = maxE;
            }
        };
        if (ringOk && static_cast<uint32_t>(frames) <= ringMask_ + 1u) {
            const uint32_t cap = ringMask_ + 1u;
            const uint32_t idx = w0 & ringMask_;
            const uint32_t first = std::min<uint32_t>(static_cast<uint32_t>(frames), cap - idx);
            runDetectorMidSlice(ring_[0].data() + idx, static_cast<int32_t>(first));
            const uint32_t rest = static_cast<uint32_t>(frames) - first;
            if (rest > 0u) runDetectorMidSlice(ring_[0].data(), static_cast<int32_t>(rest));
        } else {
            for (int32_t cOff = 0; cOff < frames; cOff += kMidChunk) {
                const int32_t cm = std::min<int32_t>(kMidChunk, frames - cOff);
                float midTmp[kMidChunk];
                const float* src = buf + static_cast<size_t>(cOff) * 2u;
                for (int32_t i = 0; i < cm; ++i)
                    midTmp[i] = 0.5f * (src[static_cast<size_t>(i) * 2u] + src[static_cast<size_t>(i) * 2u + 1u]);
                runDetectorMidSlice(midTmp, cm);
            }
        }
        for (int a = 0; a < nAct_; ++a) {
            const int b = act_[a];
            if (envPk[b] > 0.0) lvlMax[b] = fast_math::linToDb(static_cast<float>(envPk[b]));
        }

        devices::runFlatStereoCascades<kBands, kMaxSec>(buf, frames, bands_, act_, nAct_);
        if (std::fabs(cachedOutGain_ - 1.0) > 1e-6) {
            const float g = static_cast<float>(cachedOutGain_);
            simd_audio::scaleStereo(buf, buf, g, g, frames);
        }
    } else {
        const double glideC = cachedGlideC_;
        const double autoC = cachedAutoC_;
        const double dspSr = cachedDspSr_;
        bool moving = anyMoving_;

        auto rebuildBand = [&](int b) {
            dsp::BiquadCoeffs cb[kMaxSec]{};
            const int nSec = devices::EqFilterBank::buildBand(cb, cachedType_[b], cachedSlope_[b], dspSr, cachedF0_[b],
                cachedGStat_[b] + dynAppliedDb_[b], cachedQ_[b]);
            bands_[b].setStages(nSec);
            for (int k = 0; k < nSec; ++k) bands_[b].setSection(k, cb[k]);
        };

        double envPk[kBands]{};
        for (int32_t off = 0; off < frames;) {
            bool glStepped[kBands]{};
            bool dynStepped[kBands]{};
            if (ctrlLeft_ <= 0) {
                if (moving) {
                    moving = false;
                    for (int a = 0; a < nDetAct_; ++a) {
                        const int b = detAct_[a];
                        if (!glMoving_[b]) continue;
                        glF_[b] = settle(glF_[b] + (cachedTf_[b] - glF_[b]) * glideC, cachedTf_[b], 1e-5);
                        glG_[b] = settle(glG_[b] + (cachedTg_[b] - glG_[b]) * glideC, cachedTg_[b], 1e-4);
                        glQ_[b] = settle(glQ_[b] + (cachedTq_[b] - glQ_[b]) * glideC, cachedTq_[b], 1e-5);
                        cachedF0_[b] = fast_math::exp2f(static_cast<float>(glF_[b]));
                        cachedGStat_[b] = glG_[b];
                        cachedQ_[b] = fast_math::exp2f(static_cast<float>(glQ_[b]));
                        detSect_[b].c = dsp::BiquadCascade::bandpass(sr, cachedF0_[b], std::max(cachedQ_[b], 0.5));
                        const bool still =
                            glF_[b] != cachedTf_[b] || glG_[b] != cachedTg_[b] || glQ_[b] != cachedTq_[b];
                        glMoving_[b] = still;
                        moving |= still;
                        glStepped[b] = true;
                        if (!still && !cachedDyn_[b] && solo < 0 && cachedOn_[b]) {
                            rebuildBand(b);
                            bandSettled_[b] = true;
                        }
                    }
                }
                for (int a = 0; a < nAct_; ++a) {
                    const int b = act_[a];
                    if (cachedDyn_[b]) {
                        dynAppliedDb_[b] = dynDb_[b];
                        dynStepped[b] = true;
                    }
                }
                ctrlLeft_ = kCtrl;
            }
            const int32_t m = std::min(ctrlLeft_, frames - off);
            ctrlLeft_ -= m;

            for (int32_t i = 0; i < m; ++i) {
                const int32_t idx = off + i;
                const float l = buf[idx * 2], r = buf[idx * 2 + 1];
                const double selfMid = (!anyExt && !anyNonStereo_) ? 0.5 * (l + r) : 0.0;
                const float kl = sc ? sc[idx * 2] * static_cast<float>(scGain) : 0.0f;
                const float kr = sc ? sc[idx * 2 + 1] * static_cast<float>(scGain) : 0.0f;

                for (int a = 0; a < nDetAct_; ++a) {
                    const int b = detAct_[a];
                    const double detIn = (!anyExt && !anyNonStereo_)
                                             ? selfMid
                                             : ((sc && cachedKeyExt_[b]) ? extractRouteSample(kl, kr, cachedCh_[b])
                                                                         : extractRouteSample(l, r, cachedCh_[b]));
                    const double d = detSect_[b].run(detIn);
                    const double env = (detEnv_[b] += (std::fabs(d) - detEnv_[b]) * detC);
                    if (cachedAutoThr_[b] && env > 2.5e-4) autoEnv_[b] += (env - autoEnv_[b]) * autoC;
                    if (env > envPk[b]) envPk[b] = env;
                    if (!cachedDyn_[b]) continue;
                    const double lvl = fast_math::linToDb(static_cast<float>(env));
                    const double effThr =
                        (cachedAutoThr_[b] && autoEnv_[b] > 2.5e-4)
                            ? clampd(fast_math::linToDb(static_cast<float>(autoEnv_[b])) + 2.0, -60.0, 6.0)
                            : cachedThr_[b];
                    const double over = (cachedMode_[b] == DynAbove) ? (lvl - effThr) : (effThr - lvl);
                    const double engage = clampd(over * cachedInvKnee_[b], 0.0, 1.0);
                    const double target = cachedRange_[b] * engage;
                    const double c = (std::fabs(target) > std::fabs(dynDb_[b])) ? cachedAtkC_[b] : cachedRelC_[b];
                    dynDb_[b] += (target - dynDb_[b]) * c;
                }

                if (lookDelay > 0) {
                    lookBuf_[static_cast<size_t>(lookWrite_) * 2u] = l;
                    lookBuf_[static_cast<size_t>(lookWrite_) * 2u + 1u] = r;
                    const int32_t readIdx = (lookWrite_ + kMaxLookahead - lookDelay) % kMaxLookahead;
                    buf[idx * 2] = lookBuf_[static_cast<size_t>(readIdx) * 2u];
                    buf[idx * 2 + 1] = lookBuf_[static_cast<size_t>(readIdx) * 2u + 1u];
                    lookWrite_ = (lookWrite_ + 1) % kMaxLookahead;
                }
            }

            float* chunk = buf + off * 2;
            if (solo >= 0) {
                devices::EqFilterBank::processSoloBlock(soloCascade_, lastSoloKey_, chunk, m, solo, cachedType_[solo],
                    cachedSlope_[solo], cachedCh_[solo], sr, cachedF0_[solo], cachedQ_[solo]);
            } else {
                if (lastSoloKey_ >= 0) {
                    soloCascade_.reset();
                    lastSoloKey_ = -1;
                }
                for (int a = 0; a < nAct_; ++a) {
                    const int b = act_[a];
                    if (dynStepped[b] || glStepped[b]) rebuildBand(b);
                }
                if (phase == 0) {
                    for (int32_t i = 0; i < m; ++i) {
                        double l = chunk[i * 2], r = chunk[i * 2 + 1];
                        for (int a = 0; a < nAct_; ++a) {
                            const int b = act_[a];
                            bands_[b].processFrame(l, r, cachedRt_[b]);
                        }
                        chunk[i * 2] = static_cast<float>(l);
                        chunk[i * 2 + 1] = static_cast<float>(r);
                    }
                } else {
                    os_.process(chunk, m, [&](float& fl, float& fr, int32_t) noexcept {
                        double l = fl, r = fr;
                        for (int a = 0; a < nAct_; ++a) {
                            const int b = act_[a];
                            bands_[b].processFrame(l, r, cachedRt_[b]);
                        }
                        fl = static_cast<float>(l);
                        fr = static_cast<float>(r);
                    });
                }
            }

            if (std::fabs(cachedOutGain_ - 1.0) > 1e-6) {
                const float g = static_cast<float>(cachedOutGain_);
                simd_audio::scaleStereo(chunk, chunk, g, g, m);
            }
            off += m;
        }
        anyMoving_ = moving;
        for (int a = 0; a < nDetAct_; ++a) {
            const int b = detAct_[a];
            if (envPk[b] > 0.0) lvlMax[b] = fast_math::linToDb(static_cast<float>(envPk[b]));
        }
    }
    outPk = devices::writeMidRingWithPeak(ringOk ? ring_[1].data() : nullptr, ringMask_, w0, buf, frames);
    if (ringOk) ringW_.store(w0 + static_cast<uint32_t>(frames), std::memory_order_release);
    scBuf_ = nullptr;
    scFrames_ = 0;
    keyLive_.store(sc ? 1.0f : 0.0f, std::memory_order_relaxed);

    if (inSilent && outPk <= 1.0e-5f) quietSamples_ += static_cast<uint64_t>(frames);
    else
        quietSamples_ = 0;
    idle_ = quietSamples_ > kIdleSamples;

    const double blockS = frames > 0 ? frames / sr : 0.0;
    if (resetPk_.exchange(false, std::memory_order_acquire)) inPk_ = outPk_ = 0.0f;
    for (int b = 0; b < kBands; ++b) {
        gr_[b].store(static_cast<float>(dynDb_[b]), std::memory_order_relaxed);
        if (!cachedOn_[b] && b != solo) {
            lvlDisp_[b] = -120.0;
            detEnv_[b] = 0.0;
            autoEnv_[b] = 0.0;
        } else {
            lvlDisp_[b] = std::max(std::max(lvlMax[b], -120.0), lvlDisp_[b] - 40.0 * blockS);
        }
        lvlA_[b].store(static_cast<float>(lvlDisp_[b]), std::memory_order_relaxed);
    }
    inPk_ = std::max(inPk, inPk_ * fall);
    outPk_ = std::max(outPk, outPk_ * fall);
    inPkA_.store(db(inPk_), std::memory_order_relaxed);
    outPkA_.store(db(outPk_), std::memory_order_relaxed);
}

} // namespace nota
