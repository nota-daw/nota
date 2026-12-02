// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Dynamic EQ-8 audio-thread DSP: multi-slope Vicanek EqFilterBank, 2x Natural Phase,
// 3 ms Lookahead PDC, M/S/L/R channel detection + Auto Threshold + Knee, and Solo audition.

#include "DynamicEq.h"
#include "common/DeviceMath.h"
#include "common/EqFilterBank.h"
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
    const double scGain = fast_math::dbToLin(sidechainGainDb());
    const bool allExt = get(Sidechain) >= 0.5f;
    const bool dynMaster = get(Dynamics) >= 0.5f;
    const double outGain = fast_math::dbToLin(static_cast<float>(clampd(get(Output), -18.0, 18.0)));
    const int phase = std::clamp(static_cast<int>(std::lround(get(PhaseMode))), 0, 1);
    const bool lookOn = get(Lookahead) >= 0.5f;

    if (phase != lastPhase_) {
        os_.setActive(phase == 1 ? 2 : 1);
        for (auto& bd : bands_) bd.reset();
        lastPhase_ = phase;
    }
    if (lookOn != lastLookahead_) {
        std::fill(lookBuf_.begin(), lookBuf_.end(), 0.0f);
        lookWrite_ = 0;
        lastLookahead_ = lookOn;
    }

    const bool inSilent = simd_audio::isSilent(buf, frames * 2);
    const bool keySilent = sc == nullptr || simd_audio::isSilent(sc, frames * 2);
    uint32_t w0 = ringW_.load(std::memory_order_relaxed);
    const bool ringOk = !ring_[0].empty();
    if (inSilent && keySilent && idle_) {
        scBuf_ = nullptr;
        scFrames_ = 0;
        keyLive_.store(sc ? 1.0f : 0.0f, std::memory_order_relaxed);
        if (ringOk) {
            for (auto& r : ring_) devices::EqFilterBank::clearRing(r.data(), ringMask_, w0, frames);
            ringW_.store(w0 + static_cast<uint32_t>(frames), std::memory_order_release);
        }
        const double blockS = frames / sr;
        const float fall = static_cast<float>(std::exp(-blockS / 0.3));
        inPk_ *= fall;
        outPk_ *= fall;
        inPkA_.store(db(inPk_), std::memory_order_relaxed);
        outPkA_.store(db(outPk_), std::memory_order_relaxed);
        return;
    }

    const float inPk = simd_audio::peakAbs(buf, frames * 2);
    if (ringOk) {
        devices::EqFilterBank::writeMidRing(ring_[0].data(), ringMask_, w0, buf, frames);
        if (sc) {
            devices::EqFilterBank::writeMidRing(ring_[2].data(), ringMask_, w0, sc, frames, static_cast<float>(scGain));
        } else {
            devices::EqFilterBank::clearRing(ring_[2].data(), ringMask_, w0, frames);
        }
    }

    const double dspSr = phase == 1 ? sr * 2.0 : sr;
    bool on[kBands]{}, dyn[kBands]{}, hasGain[kBands]{}, ext[kBands]{}, autoThr[kBands]{};
    int mode[kBands]{}, type[kBands]{}, slope[kBands]{}, ch[kBands]{};
    double f0[kBands]{}, gStat[kBands]{}, q[kBands]{}, thr[kBands]{}, range[kBands]{}, knee[kBands]{}, atkC[kBands]{},
        relC[kBands]{};
    double tF[kBands]{}, tG[kBands]{}, tQ[kBands]{};
    bool glMoving[kBands]{}, moving = false;

    for (int b = 0; b < kBands; ++b) {
        on[b] = bp(b, On) > 0.5f;
        type[b] = typeOf(b);
        slope[b] = slopeOf(b);
        ch[b] = channelOf(b);
        hasGain[b] = devices::EqFilterBank::shapeUsesGain(type[b]);
        tF[b] = fast_math::log2f(static_cast<float>(clampd(bp(b, Freq), 20.0, sr * 0.49)));
        tG[b] = clampd(bp(b, Gain), -30.0, 30.0);
        tQ[b] = fast_math::log2f(static_cast<float>(clampd(bp(b, Q), 0.025, 40.0)));
        mode[b] = modeOf(b);
        thr[b] = clampd(bp(b, Thresh), -60.0, 6.0);
        range[b] = clampd(bp(b, Range), -30.0, 30.0);
        autoThr[b] = get(AutoThreshBase + b) >= 0.5f;
        knee[b] = std::max(clampd(get(KneeBase + b), 0.0, 18.0), 0.25);
        atkC[b] = stdCoef(clampd(bp(b, Attack), 0.1, 300.0) * 0.001, sr);
        relC[b] = stdCoef(clampd(bp(b, Release), 5.0, 2000.0) * 0.001, sr);
        ext[b] = sc && (allExt || get(KeyBase + b) >= 0.5f);
    }

    const int solo = std::clamp(static_cast<int>(std::lround(get(Solo))), 0, kBands) - 1;
    for (int b = 0; b < kBands; ++b) {
        const bool activeForConfig = on[b] || (b == solo);
        if (activeForConfig && (!primed_ || !wasOn_[b] || ch[b] != lastChannel_[b])) {
            if (!wasOn_[b] || !primed_) {
                glF_[b] = tF[b];
                glG_[b] = tG[b];
                glQ_[b] = tQ[b];
            }
            if (ch[b] != lastChannel_[b]) {
                bands_[b].reset();
                lastChannel_[b] = ch[b];
            }
        }
        wasOn_[b] = activeForConfig;
        f0[b] = fast_math::exp2f(static_cast<float>(glF_[b]));
        gStat[b] = glG_[b];
        q[b] = fast_math::exp2f(static_cast<float>(glQ_[b]));
        detSect_[b].c = dsp::BiquadCascade::bandpass(sr, f0[b], std::max(q[b], 0.5));
        dyn[b] = dynMaster && activeForConfig && hasGain[b] && mode[b] != DynOff && solo < 0;
        if (!dyn[b]) dynDb_[b] = 0.0;
    }
    moving = false;
    for (int b = 0; b < kBands; ++b) {
        if (wasOn_[b]) moving |= glMoving[b] = glF_[b] != tF[b] || glG_[b] != tG[b] || glQ_[b] != tQ[b];
    }
    primed_ = true;

    const double glideC = 1.0 - std::exp(-static_cast<double>(kCtrl) / (kGlideS * sr));
    const double detC = stdCoef(0.005, sr);
    const double autoC = stdCoef(1.2, sr);

    double lvlMax[kBands]{};
    for (int b = 0; b < kBands; ++b) lvlMax[b] = -120.0;

    auto rebuildBand = [&](int b) {
        dsp::BiquadCoeffs cb[kMaxSec]{};
        const int nSec =
            devices::EqFilterBank::buildBand(cb, type[b], slope[b], dspSr, f0[b], gStat[b] + dynDb_[b], q[b]);
        bands_[b].setStages(nSec);
        for (int k = 0; k < nSec; ++k) bands_[b].setSection(k, cb[k]);
    };
    if (solo < 0) {
        for (int b = 0; b < kBands; ++b)
            if (on[b]) rebuildBand(b);
    }

    const int32_t lookDelay = lookOn ? lookaheadSamples_ : 0;
    float outPk = 0.0f;

    for (int32_t off = 0; off < frames; off += kCtrl) {
        const int32_t m = std::min(kCtrl, frames - off);
        bool glStepped[kBands]{};
        if (moving) {
            moving = false;
            for (int b = 0; b < kBands; ++b) {
                if (!wasOn_[b] || !glMoving[b]) continue;
                glF_[b] = settle(glF_[b] + (tF[b] - glF_[b]) * glideC, tF[b], 1e-5);
                glG_[b] = settle(glG_[b] + (tG[b] - glG_[b]) * glideC, tG[b], 1e-4);
                glQ_[b] = settle(glQ_[b] + (tQ[b] - glQ_[b]) * glideC, tQ[b], 1e-5);
                f0[b] = fast_math::exp2f(static_cast<float>(glF_[b]));
                gStat[b] = glG_[b];
                q[b] = fast_math::exp2f(static_cast<float>(glQ_[b]));
                detSect_[b].c = dsp::BiquadCascade::bandpass(sr, f0[b], std::max(q[b], 0.5));
                moving |= glMoving[b] = glF_[b] != tF[b] || glG_[b] != tG[b] || glQ_[b] != tQ[b];
                glStepped[b] = true;
            }
        }

        // Detector + Lookahead FIFO over the mini-chunk [0..m-1].
        for (int32_t i = 0; i < m; ++i) {
            const int32_t idx = off + i;
            const float l = buf[idx * 2], r = buf[idx * 2 + 1];
            const float kl = sc ? sc[idx * 2] * static_cast<float>(scGain) : 0.0f;
            const float kr = sc ? sc[idx * 2 + 1] * static_cast<float>(scGain) : 0.0f;

            for (int b = 0; b < kBands; ++b) {
                if (!on[b] && b != solo) continue;
                const double detIn = ext[b] ? extractRouteSample(kl, kr, ch[b]) : extractRouteSample(l, r, ch[b]);
                const double d = detSect_[b].run(detIn);
                detEnv_[b] += (std::fabs(d) - detEnv_[b]) * detC;
                if (detEnv_[b] > 2.5e-4) autoEnv_[b] += (detEnv_[b] - autoEnv_[b]) * autoC;
                const double lvl = fast_math::linToDb(static_cast<float>(detEnv_[b]));
                if (lvl > lvlMax[b]) lvlMax[b] = lvl;
                if (!dyn[b]) continue;
                const double effThr =
                    (autoThr[b] && autoEnv_[b] > 2.5e-4)
                        ? clampd(fast_math::linToDb(static_cast<float>(autoEnv_[b])) + 2.0, -60.0, 6.0)
                        : thr[b];
                const double over = (mode[b] == DynAbove) ? (lvl - effThr) : (effThr - lvl);
                const double engage = clampd(over / knee[b], 0.0, 1.0);
                const double target = range[b] * engage;
                const double c = (std::fabs(target) > std::fabs(dynDb_[b])) ? atkC[b] : relC[b];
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
            dsp::BiquadCoeffs soloC[kMaxSec]{};
            const int soloN =
                devices::EqFilterBank::buildSoloBand(soloC, type[solo], slope[solo], sr, f0[solo], q[solo]);
            const int soloKey = solo * 1024 + soloN * 64 + type[solo] * 4 + ch[solo];
            if (lastSoloKey_ != soloKey) {
                soloCascade_.reset();
                lastSoloKey_ = soloKey;
            }
            if (soloN > 0) {
                soloCascade_.setStages(soloN);
                for (int k = 0; k < soloN; ++k) soloCascade_.setSection(k, soloC[k]);
                const auto route = devices::EqFilterBank::routing(ch[solo]);
                for (int32_t i = 0; i < m; ++i) {
                    double l = chunk[i * 2], r = chunk[i * 2 + 1];
                    soloCascade_.processFrame(l, r, route);
                    chunk[i * 2] = static_cast<float>(l);
                    chunk[i * 2 + 1] = static_cast<float>(r);
                }
            }
        } else {
            if (lastSoloKey_ >= 0) {
                soloCascade_.reset();
                lastSoloKey_ = -1;
            }
            for (int b = 0; b < kBands; ++b) {
                if (on[b] && (dyn[b] || glStepped[b])) rebuildBand(b);
            }
            if (phase == 0) {
                for (int32_t i = 0; i < m; ++i) {
                    double l = chunk[i * 2], r = chunk[i * 2 + 1];
                    for (int b = 0; b < kBands; ++b) {
                        if (on[b]) bands_[b].processFrame(l, r, devices::EqFilterBank::routing(ch[b]));
                    }
                    chunk[i * 2] = static_cast<float>(l);
                    chunk[i * 2 + 1] = static_cast<float>(r);
                }
            } else {
                os_.process(chunk, m, [&](float& fl, float& fr, int32_t) noexcept {
                    double l = fl, r = fr;
                    for (int b = 0; b < kBands; ++b) {
                        if (on[b]) bands_[b].processFrame(l, r, devices::EqFilterBank::routing(ch[b]));
                    }
                    fl = static_cast<float>(l);
                    fr = static_cast<float>(r);
                });
            }
        }

        if (std::fabs(outGain - 1.0) > 1e-6) {
            const float g = static_cast<float>(outGain);
            simd_audio::scaleStereo(chunk, chunk, g, g, m);
        }
        outPk = std::max(outPk, simd_audio::peakAbs(chunk, m * 2));
    }

    if (ringOk) {
        devices::EqFilterBank::writeMidRing(ring_[1].data(), ringMask_, w0, buf, frames);
        ringW_.store(w0 + static_cast<uint32_t>(frames), std::memory_order_release);
    }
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
        if (!on[b] && b != solo) {
            lvlDisp_[b] = -120.0;
            detEnv_[b] = 0.0;
            autoEnv_[b] = 0.0;
        } else {
            lvlDisp_[b] = std::max(std::max(lvlMax[b], -120.0), lvlDisp_[b] - 40.0 * blockS);
        }
        lvlA_[b].store(static_cast<float>(lvlDisp_[b]), std::memory_order_relaxed);
    }
    const float fall = static_cast<float>(std::exp(-blockS / 0.3));
    inPk_ = std::max(inPk, inPk_ * fall);
    outPk_ = std::max(outPk, outPk_ * fall);
    inPkA_.store(db(inPk_), std::memory_order_relaxed);
    outPkA_.store(db(outPk_), std::memory_order_relaxed);
}

} // namespace nota
