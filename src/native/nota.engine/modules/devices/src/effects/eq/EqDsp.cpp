// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota EQ-8 audio-thread DSP: SIMD stereo cascade, 2x Natural Phase, UPOLS Linear Phase,
// Solo bandpass audition, Adaptive Q, Character warmth, Perceptual AutoGain, and Pre/Post/Sc rings.

#include "Eq.h"
#include "common/DeviceMath.h"
#include "common/EqFilterBank.h"
#include "common/EqSimdChain.h"
#include "nota/dsp/primitives/BiquadCascade.h"
#include <nota/math/Constants.h>

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota {
namespace {

inline float warmShape(float x) noexcept {
    // Subtle ~-72 dB second + third harmonic console warmth when Character == Warm (followed by DC blocker).
    const float clamped = std::clamp(x, -2.0f, 2.0f);
    return clamped - 0.0020f * clamped * clamped * clamped + 0.0012f * clamped * clamped;
}

} // namespace

void Eq::process(float* buf, int32_t frames) {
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
    const bool ringOk0 = !ring_[0].empty();
    if (idle_ && simd_audio::isSilent(buf, frames * 2) && (sc == nullptr || simd_audio::isSilent(sc, frames * 2))) {
        scBuf_ = nullptr;
        scFrames_ = 0;
        keyLive_.store(sc ? 1.0f : 0.0f, std::memory_order_relaxed);
        if (ringOk0) {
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
        const double scale = clampd(get(Scale), 0.0, 200.0) / 100.0;
        const int phase = phaseMode();
        const int linQual = linQuality();
        const bool adaptiveQ = get(AdaptiveQ) >= 0.5f;
        const bool warm = get(Character) >= 0.5f;
        const int soloIdx = std::clamp(static_cast<int>(std::lround(get(SoloBand))), 0, kBands) - 1;
        cachedScale_ = scale;
        cachedPhase_ = phase;
        cachedLinQual_ = linQual;
        cachedAdaptiveQ_ = adaptiveQ;
        cachedWarm_ = warm;
        cachedSoloIdx_ = soloIdx;

        if (phase != lastPhase_) {
            if (phase == PhaseLinear) {
                linPhase_.reset();
                linDirty_ = true;
            }
            os_.setActive(phase == PhaseNatural ? 2 : 1);
            for (auto& c : cfgKey_) c = -1;
            for (auto& bc : bandCache_) bc.valid = false;
            lastPhase_ = phase;
        }
        if (phase == PhaseLinear && linQual != lastLinQuality_) {
            linPhase_.setQuality(linQual);
            linPhase_.reset();
            lastLinQuality_ = linQual;
            linDirty_ = true;
        }

        const double dspSr = (phase == PhaseNatural) ? sr * 2.0 : sr;
        int nextAct = 0;
        bool allSt = true;
        bool anyMov = false;
        for (int b = 0; b < kBands; ++b) {
            BandCache& bc = bandCache_[b];
            const float rawOn = bp(b, On);
            const float rawType = bp(b, Type);
            const float rawFreq = bp(b, Freq);
            const float rawGain = bp(b, Gain);
            const float rawQ = bp(b, Q);
            const float rawSlope = get(SlopeBase + b);
            const float rawCh = get(ChannelBase + b);
            const bool hit = bc.valid && bc.sr == dspSr && bc.scale == scale && bc.rawAdaptiveQ == adaptiveQ &&
                             bc.rawOn == rawOn && bc.rawType == rawType && bc.rawFreq == rawFreq &&
                             bc.rawGain == rawGain && bc.rawQ == rawQ && bc.rawSlope == rawSlope && bc.rawCh == rawCh;
            if (!hit) {
                bc.valid = true;
                bc.settled = false;
                bc.sr = dspSr;
                bc.scale = scale;
                bc.rawAdaptiveQ = adaptiveQ;
                bc.rawOn = rawOn;
                bc.rawType = rawType;
                bc.rawFreq = rawFreq;
                bc.rawGain = rawGain;
                bc.rawQ = rawQ;
                bc.rawSlope = rawSlope;
                bc.rawCh = rawCh;
                bc.on = rawOn > 0.5f;
                bc.ty = std::clamp(static_cast<int>(std::lround(rawType)), 0, kNumTypes - 1);
                bc.sl = std::clamp(static_cast<int>(std::lround(rawSlope)), 0, devices::EqFilterBank::kNumSlopes - 1);
                bc.ch = std::clamp(static_cast<int>(std::lround(rawCh)), 0, kNumChannels - 1);
                bc.tF = fast_math::log2f(static_cast<float>(clampd(rawFreq, 20.0, sr * 0.49)));
                bc.tG = clampd(rawGain, -30.0, 30.0) * scale;
                bc.tQ = fast_math::log2f(static_cast<float>(clampd(rawQ, 0.025, 40.0)));
                linDirty_ = true;
            }
            cachedOn_[b] = bc.on;
            if (!bc.on) {
                cfgKey_[b] = -1;
                bc.settled = false;
                glMoving_[b] = false;
                continue;
            }
            cachedTy_[b] = bc.ty;
            cachedCh_[b] = bc.ch;
            cachedSl_[b] = bc.sl;
            cachedTf_[b] = bc.tF;
            cachedTg_[b] = bc.tG;
            cachedTq_[b] = bc.tQ;
            act_[nextAct++] = b;
            const auto r = devices::EqFilterBank::routing(bc.ch);
            rt_[b] = r;
            if (r != dsp::BiquadChannel::Stereo) allSt = false;

            const bool fresh = !primed_ || cfgKey_[b] < 0;
            if (fresh) {
                glF_[b] = bc.tF;
                glG_[b] = bc.tG;
                glQ_[b] = bc.tQ;
                bc.settled = false;
            }
            const bool bandMoving = glF_[b] != bc.tF || glG_[b] != bc.tG || glQ_[b] != bc.tQ;
            glMoving_[b] = bandMoving;
            anyMov |= bandMoving;
            if (bc.settled && !bandMoving && !fresh) continue;

            dsp::BiquadCoeffs cb[kMaxSec];
            const int nSec = buildBand(cb, bc.ty, bc.sl, dspSr, fast_math::exp2f(static_cast<float>(glF_[b])), glG_[b],
                fast_math::exp2f(static_cast<float>(glQ_[b])), adaptiveQ);
            bc.nSec = nSec;
            const int key = nSec * 10 + bc.ch;
            if (key != cfgKey_[b]) {
                bands_[b].reset();
                cfgKey_[b] = key;
            }
            bands_[b].setStages(nSec);
            for (int k = 0; k < nSec; ++k) bands_[b].setSection(k, cb[k]);
            if (!bandMoving) {
                for (int k = 0; k < nSec; ++k) bc.coeffs[k] = cb[k];
                bc.settled = true;
            } else {
                bc.settled = false;
            }
        }
        nAct_ = nextAct;
        allStereo_ = allSt;
        anyMoving_ = anyMov;

        const bool autoOn = get(AutoGain) >= 0.5f;
        cachedAutoOn_ = autoOn;
        if (autoOn) {
            bool moved = autoSr_ != sr || autoLastAdaptive_ != adaptiveQ;
            for (int i = 0; i < kAutoKeys && !moved; ++i) moved = autoKey_[i] != get(i);
            if (moved) {
                for (int i = 0; i < kAutoKeys; ++i) autoKey_[i] = get(i);
                autoSr_ = sr;
                autoLastAdaptive_ = adaptiveQ;
                dsp::BiquadCoeffs ct[kBands][kMaxSec];
                int ctSec[kBands]{};
                for (int a = 0; a < nextAct; ++a) {
                    const int b = act_[a];
                    ctSec[b] = buildBand(ct[b], cachedTy_[b], cachedSl_[b], sr,
                        fast_math::exp2f(static_cast<float>(cachedTf_[b])), cachedTg_[b],
                        fast_math::exp2f(static_cast<float>(cachedTq_[b])), adaptiveQ);
                }
                autoDb_ =
                    clampd(-devices::EqFilterBank::averageDb(cachedOn_, cachedTy_, cachedCh_, ct, ctSec, kBands, sr),
                        -12.0, 12.0);
            }
        }
        cachedOutTarget_ = fast_math::dbToLin(static_cast<float>(clampd(get(Output), -24.0, 24.0)));
        if (paramGen_.load(std::memory_order_acquire) == g0) {
            cachedGen_ = g0;
            cachedSr_ = sr;
        }
    }

    const double autoTarget = cachedAutoOn_ ? fast_math::dbToLin(static_cast<float>(autoDb_)) : 1.0;
    const double outTarget = cachedOutTarget_;
    if (!primed_) {
        autoCur_ = autoTarget;
        outCur_ = outTarget;
        primed_ = true;
    }

    const float inPk = devices::writeMidRingWithPeak(ringOk0 ? ring_[0].data() : nullptr, ringMask_, w0, buf, frames);
    const bool inSilent = (inPk <= 1.0e-5f) && simd_audio::isSilent(buf, frames * 2);
    if (ringOk0) {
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
    keyLive_.store(sc ? 1.0f : 0.0f, std::memory_order_relaxed);
    scBuf_ = nullptr;
    scFrames_ = 0;

    const int phase = cachedPhase_;
    const int soloIdx = cachedSoloIdx_;
    auto runSolo = [&]() {
        const double soloF = clampd(bp(soloIdx, Freq), 20.0, sr * 0.49);
        const double soloQ = clampd(bp(soloIdx, Q), 0.025, 40.0);
        devices::EqFilterBank::processSoloBlock(soloCascade_, lastSoloKey_, buf, frames, soloIdx, typeOf(soloIdx),
            slopeOf(soloIdx), channelOf(soloIdx), sr, soloF, soloQ);
    };

    if (phase == PhaseLinear) {
        const bool soloActive = soloIdx >= 0;
        if (soloActive != wasSolo_) {
            linDirty_ = true;
            wasSolo_ = soloActive;
        }
        if (soloActive) {
            if (linDirty_) {
                bool offBands[kBands]{};
                int dummyI[kBands]{};
                double dummyD[kBands]{};
                dsp::BiquadCoeffs dummyC[kBands][kMaxSec]{};
                linPhase_.updateKernels(
                    offBands, dummyI, dummyI, dummyI, dummyD, dummyD, dummyD, dummyC, dummyI, kBands, cachedScale_);
                linDirty_ = false;
            }
            linPhase_.process(buf, frames);
            runSolo();
        } else {
            if (lastSoloKey_ >= 0) {
                soloCascade_.reset();
                lastSoloKey_ = -1;
            }
            if (linDirty_ || anyMoving_) {
                const double linGlide = anyMoving_ ? (1.0 - std::exp(-static_cast<double>(frames) / (0.02 * sr))) : 0.0;
                double curF[kBands]{}, curG[kBands]{}, curQ[kBands]{};
                dsp::BiquadCoeffs curCoeffs[kBands][kMaxSec];
                int curSec[kBands]{};
                bool anyStill = false;
                for (int a = 0; a < nAct_; ++a) {
                    const int b = act_[a];
                    if (glMoving_[b]) {
                        glF_[b] = settle(glF_[b] + (cachedTf_[b] - glF_[b]) * linGlide, cachedTf_[b], 1e-5);
                        glG_[b] = settle(glG_[b] + (cachedTg_[b] - glG_[b]) * linGlide, cachedTg_[b], 1e-4);
                        glQ_[b] = settle(glQ_[b] + (cachedTq_[b] - glQ_[b]) * linGlide, cachedTq_[b], 1e-5);
                        glMoving_[b] = glF_[b] != cachedTf_[b] || glG_[b] != cachedTg_[b] || glQ_[b] != cachedTq_[b];
                        linDirty_ = true;
                        anyStill |= glMoving_[b];
                    }
                    curF[b] = fast_math::exp2f(static_cast<float>(glF_[b]));
                    curG[b] = glG_[b];
                    curQ[b] = fast_math::exp2f(static_cast<float>(glQ_[b]));
                    curSec[b] = buildBand(
                        curCoeffs[b], cachedTy_[b], cachedSl_[b], sr, curF[b], curG[b], curQ[b], cachedAdaptiveQ_);
                }
                anyMoving_ = anyStill;
                if (linDirty_) {
                    linPhase_.updateKernels(cachedOn_, cachedTy_, cachedSl_, cachedCh_, curF, curG, curQ, curCoeffs,
                        curSec, kBands, cachedScale_);
                    linDirty_ = false;
                }
            }
            linPhase_.process(buf, frames);
        }
    } else {
        wasSolo_ = false;
        if (soloIdx >= 0) {
            runSolo();
        } else {
            if (lastSoloKey_ >= 0) {
                soloCascade_.reset();
                lastSoloKey_ = -1;
            }
            if (phase == PhaseZero && allStereo_ && !anyMoving_) {
                devices::runFlatStereoCascades<kBands, kMaxSec>(buf, frames, bands_, act_, nAct_);
            } else {
                for (int32_t chunkOff = 0; chunkOff < frames; chunkOff += maxOsBlock_) {
                    const int32_t cf = std::min(frames - chunkOff, maxOsBlock_);
                    processBlockZeroOrNatural(buf + chunkOff * 2, cf, phase == PhaseNatural, soloIdx, cachedOn_,
                        cachedTy_, cachedCh_, cachedSl_, cachedTf_, cachedTg_, cachedTq_, cachedAdaptiveQ_);
                }
                anyMoving_ = false;
                for (int a = 0; a < nAct_; ++a) anyMoving_ |= glMoving_[act_[a]];
            }
        }
    }

    if (cachedWarm_) {
        if (!lastWarm_) {
            warmDcY1_[0] = warmDcY1_[1] = 0.0f;
            lastWarm_ = true;
        }
        // ~10 Hz DC-estimate subtraction strips even-harmonic DC bias with flat passband gain.
        const float alpha = static_cast<float>(std::clamp((math::tau<double> * 10.0) / sr, 1.0e-5, 0.05));
        for (int32_t i = 0; i < frames; ++i) {
            for (int c = 0; c < 2; ++c) {
                const int32_t idx = i * 2 + c;
                const float x = warmShape(buf[idx]);
                const float dc = warmDcY1_[c] + alpha * (x - warmDcY1_[c]);
                warmDcY1_[c] = dc;
                buf[idx] = x - dc;
            }
        }
    } else {
        lastWarm_ = false;
    }

    float outPk = 0.0f;
    const bool gainRamping = std::fabs(autoTarget - autoCur_) >= 1e-12 || std::fabs(outTarget - outCur_) >= 1e-12;
    if (!gainRamping) {
        autoCur_ = autoTarget;
        outCur_ = outTarget;
        const float g = static_cast<float>(autoCur_ * outCur_);
        if (std::fabs(g - 1.0f) > 1e-7f) simd_audio::scaleStereo(buf, buf, g, g, frames);
        outPk = devices::writeMidRingWithPeak(ringOk0 ? ring_[1].data() : nullptr, ringMask_, w0, buf, frames);
    } else {
        if (cachedGlideSr_ != sr) {
            cachedGlide_ = 1.0 - std::exp(-1.0 / (0.02 * sr));
            cachedGlideSr_ = sr;
        }
        const double glide = cachedGlide_;
        uint32_t w = w0;
        for (int32_t i = 0; i < frames; ++i) {
            autoCur_ += (autoTarget - autoCur_) * glide;
            outCur_ += (outTarget - outCur_) * glide;
            const double g = autoCur_ * outCur_;
            const float ol = static_cast<float>(buf[i * 2] * g), orr = static_cast<float>(buf[i * 2 + 1] * g);
            buf[i * 2] = ol;
            buf[i * 2 + 1] = orr;
            const float a = std::fabs(ol) > std::fabs(orr) ? std::fabs(ol) : std::fabs(orr);
            if (a > outPk) outPk = a;
            if (ringOk0) ring_[1][w & ringMask_] = 0.5f * (ol + orr);
            ++w;
        }
    }
    if (ringOk0) ringW_.store(w0 + static_cast<uint32_t>(frames), std::memory_order_release);

    if (inSilent && outPk <= 1.0e-5f) quietSamples_ += static_cast<uint64_t>(frames);
    else
        quietSamples_ = 0;
    idle_ = quietSamples_ > kIdleSamples;

    if (resetPk_.exchange(false, std::memory_order_acquire)) inPk_ = outPk_ = 0.0f;
    inPk_ = std::max(inPk, inPk_ * fall);
    outPk_ = std::max(outPk, outPk_ * fall);
    inPkA_.store(db(inPk_), std::memory_order_relaxed);
    outPkA_.store(db(outPk_), std::memory_order_relaxed);
    autoA_.store(cachedAutoOn_ ? static_cast<float>(autoDb_) : 0.0f, std::memory_order_relaxed);
}

void Eq::processBlockZeroOrNatural(float* buf, int32_t frames, bool natural, int /*soloIdx*/, const bool* /*on*/,
    const int* ty, const int* /*ch*/, const int* sl, const double* tF, const double* tG, const double* tQ,
    bool adaptiveQ) {
    if (nAct_ == 0) return;

    if (!natural && allStereo_ && !anyMoving_) {
        devices::runFlatStereoCascades<kBands, kMaxSec>(buf, frames, bands_, act_, nAct_);
        return;
    }

    const double dspSr = natural ? sr_ * 2.0 : sr_;
    const double glideC = anyMoving_ ? (1.0 - std::exp(-static_cast<double>(kCtrl) / (0.02 * dspSr))) : 0.0;

    if (!natural) {
        for (int32_t off = 0; off < frames;) {
            if (ctrlLeft_ <= 0) {
                if (anyMoving_) {
                    for (int a = 0; a < nAct_; ++a) {
                        const int b = act_[a];
                        if (!glMoving_[b]) continue;
                        glF_[b] = settle(glF_[b] + (tF[b] - glF_[b]) * glideC, tF[b], 1e-5);
                        glG_[b] = settle(glG_[b] + (tG[b] - glG_[b]) * glideC, tG[b], 1e-4);
                        glQ_[b] = settle(glQ_[b] + (tQ[b] - glQ_[b]) * glideC, tQ[b], 1e-5);
                        dsp::BiquadCoeffs cb[kMaxSec];
                        const int n = buildBand(cb, ty[b], sl[b], dspSr, fast_math::exp2f(static_cast<float>(glF_[b])),
                            glG_[b], fast_math::exp2f(static_cast<float>(glQ_[b])), adaptiveQ);
                        bands_[b].setStages(n);
                        for (int k = 0; k < n; ++k) bands_[b].setSection(k, cb[k]);
                        glMoving_[b] = glF_[b] != tF[b] || glG_[b] != tG[b] || glQ_[b] != tQ[b];
                        if (!glMoving_[b]) {
                            bandCache_[b].nSec = n;
                            for (int k = 0; k < n; ++k) bandCache_[b].coeffs[k] = cb[k];
                            bandCache_[b].settled = true;
                        }
                    }
                }
                ctrlLeft_ = kCtrl;
            }
            const int32_t m = std::min(ctrlLeft_, frames - off);
            ctrlLeft_ -= m;
            float* p = buf + off * 2;
            for (int32_t i = 0; i < m; ++i) {
                double l = p[i * 2], r = p[i * 2 + 1];
                for (int a = 0; a < nAct_; ++a) {
                    const int b = act_[a];
                    bands_[b].processFrame(l, r, rt_[b]);
                }
                p[i * 2] = static_cast<float>(l);
                p[i * 2 + 1] = static_cast<float>(r);
            }
            off += m;
        }
        return;
    }

    bool moving = anyMoving_;
    os_.process(buf, frames, [&](float& l, float& r, int32_t) noexcept {
        if (ctrlPos_ == 0 && moving) {
            bool anyStill = false;
            for (int a = 0; a < nAct_; ++a) {
                const int b = act_[a];
                if (!glMoving_[b]) continue;
                glF_[b] = settle(glF_[b] + (tF[b] - glF_[b]) * glideC, tF[b], 1e-5);
                glG_[b] = settle(glG_[b] + (tG[b] - glG_[b]) * glideC, tG[b], 1e-4);
                glQ_[b] = settle(glQ_[b] + (tQ[b] - glQ_[b]) * glideC, tQ[b], 1e-5);
                dsp::BiquadCoeffs cb[kMaxSec];
                const int n = buildBand(cb, ty[b], sl[b], dspSr, fast_math::exp2f(static_cast<float>(glF_[b])), glG_[b],
                    fast_math::exp2f(static_cast<float>(glQ_[b])), adaptiveQ);
                bands_[b].setStages(n);
                for (int k = 0; k < n; ++k) bands_[b].setSection(k, cb[k]);
                glMoving_[b] = glF_[b] != tF[b] || glG_[b] != tG[b] || glQ_[b] != tQ[b];
                if (!glMoving_[b]) {
                    bandCache_[b].nSec = n;
                    for (int k = 0; k < n; ++k) bandCache_[b].coeffs[k] = cb[k];
                    bandCache_[b].settled = true;
                }
                anyStill |= glMoving_[b];
            }
            moving = anyStill;
        }
        ctrlPos_ = (ctrlPos_ + 1) & (kCtrl - 1);
        double dl = l, dr = r;
        for (int a = 0; a < nAct_; ++a) {
            const int b = act_[a];
            bands_[b].processFrame(dl, dr, rt_[b]);
        }
        l = static_cast<float>(dl);
        r = static_cast<float>(dr);
    });
}

} // namespace nota
