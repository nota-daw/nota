// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota EQ-8 audio-thread DSP: SIMD stereo cascade, 2x Natural Phase, UPOLS Linear Phase,
// Solo bandpass audition, Adaptive Q, Character warmth, Perceptual AutoGain, and Pre/Post/Sc rings.

#include "Eq.h"
#include "common/DeviceMath.h"
#include "common/EqFilterBank.h"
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

void Eq::runFlatStereoChain(
    float* buf, int32_t frames, dsp::BiquadSection* chL, dsp::BiquadSection* chR, int n) noexcept {
    if (frames <= 0 || n <= 0) return;
#if defined(NOTA_SIMD_NEON)
    alignas(16) float64x2_t z1[kBands * kMaxSec];
    alignas(16) float64x2_t z2[kBands * kMaxSec];
    for (int k = 0; k < n; ++k) {
        const double z1v[2] = {chL[k].z1, chR[k].z1};
        const double z2v[2] = {chL[k].z2, chR[k].z2};
        z1[k] = vld1q_f64(z1v);
        z2[k] = vld1q_f64(z2v);
    }
    for (int32_t i = 0; i < frames; ++i) {
        float64x2_t x = vcvt_f64_f32(vld1_f32(buf + static_cast<size_t>(i) * 2));
        for (int k = 0; k < n; ++k) {
            const dsp::BiquadCoeffs& cf = chL[k].c;
            const float64x2_t y = vfmaq_n_f64(z1[k], x, cf.b0);
            const float64x2_t nz1 = vaddq_f64(vfmsq_n_f64(z2[k], y, cf.a1), vmulq_n_f64(x, cf.b1));
            const float64x2_t nz2 = vfmsq_n_f64(vmulq_n_f64(x, cf.b2), y, cf.a2);
            z1[k] = nz1;
            z2[k] = nz2;
            x = y;
        }
        vst1_f32(buf + static_cast<size_t>(i) * 2, vcvt_f32_f64(x));
    }
    for (int k = 0; k < n; ++k) {
        double z1v[2], z2v[2];
        vst1q_f64(z1v, z1[k]);
        vst1q_f64(z2v, z2[k]);
        chL[k].z1 = z1v[0];
        chR[k].z1 = z1v[1];
        chL[k].z2 = z2v[0];
        chR[k].z2 = z2v[1];
    }
#elif defined(NOTA_SIMD_SSE)
    alignas(16) __m128d z1[kBands * kMaxSec];
    alignas(16) __m128d z2[kBands * kMaxSec];
    for (int k = 0; k < n; ++k) {
        z1[k] = _mm_set_pd(chR[k].z1, chL[k].z1);
        z2[k] = _mm_set_pd(chR[k].z2, chL[k].z2);
    }
    for (int32_t i = 0; i < frames; ++i) {
        __m128d x = _mm_cvtps_pd(
            _mm_castsi128_ps(_mm_loadl_epi64(reinterpret_cast<const __m128i*>(buf + static_cast<size_t>(i) * 2))));
        for (int k = 0; k < n; ++k) {
            const dsp::BiquadCoeffs& cf = chL[k].c;
            const __m128d y = _mm_add_pd(_mm_mul_pd(_mm_set1_pd(cf.b0), x), z1[k]);
            const __m128d nz1 =
                _mm_add_pd(_mm_sub_pd(_mm_mul_pd(_mm_set1_pd(cf.b1), x), _mm_mul_pd(_mm_set1_pd(cf.a1), y)), z2[k]);
            const __m128d nz2 = _mm_sub_pd(_mm_mul_pd(_mm_set1_pd(cf.b2), x), _mm_mul_pd(_mm_set1_pd(cf.a2), y));
            z1[k] = nz1;
            z2[k] = nz2;
            x = y;
        }
        _mm_storel_pi(reinterpret_cast<__m64*>(buf + static_cast<size_t>(i) * 2), _mm_cvtpd_ps(x));
    }
    for (int k = 0; k < n; ++k) {
        alignas(16) double z1v[2], z2v[2];
        _mm_store_pd(z1v, z1[k]);
        _mm_store_pd(z2v, z2[k]);
        chL[k].z1 = z1v[0];
        chR[k].z1 = z1v[1];
        chL[k].z2 = z2v[0];
        chR[k].z2 = z2v[1];
    }
#else
    for (int32_t i = 0; i < frames; ++i) {
        double l = buf[static_cast<size_t>(i) * 2], r = buf[static_cast<size_t>(i) * 2 + 1];
        for (int k = 0; k < n; ++k) {
            l = chL[k].run(l);
            r = chR[k].run(r);
        }
        buf[static_cast<size_t>(i) * 2] = static_cast<float>(l);
        buf[static_cast<size_t>(i) * 2 + 1] = static_cast<float>(r);
    }
#endif
}

void Eq::processSolo(float* buf, int32_t frames, int soloIdx, int ty, int sl, int ch, double sr, double f0, double q) {
    dsp::BiquadCoeffs soloC[kMaxSec]{};
    const int soloN = devices::EqFilterBank::buildSoloBand(soloC, ty, sl, sr, f0, q);
    const int key = soloIdx * 1024 + soloN * 64 + ty * 4 + ch;
    if (lastSoloKey_ != key) {
        soloCascade_.reset();
        lastSoloKey_ = key;
    }
    if (soloN <= 0) return;

    soloCascade_.setStages(soloN);
    for (int k = 0; k < soloN; ++k) soloCascade_.setSection(k, soloC[k]);
    const auto route = devices::EqFilterBank::routing(ch);
    for (int32_t i = 0; i < frames; ++i) {
        double l = buf[static_cast<size_t>(i) * 2];
        double r = buf[static_cast<size_t>(i) * 2 + 1];
        soloCascade_.processFrame(l, r, route);
        buf[static_cast<size_t>(i) * 2] = static_cast<float>(l);
        buf[static_cast<size_t>(i) * 2 + 1] = static_cast<float>(r);
    }
}

void Eq::process(float* buf, int32_t frames) {
    if (!buf || frames <= 0) return;
    const auto cpuTimer = blockTimer(frames, sr_);
    const double sr = sr_;
    const float* sc = (scBuf_ && scFrames_ >= frames) ? scBuf_ : nullptr;
    const double scGain = sc ? fast_math::dbToLin(sidechainGainDb()) : 0.0;
    const double scale = clampd(get(Scale), 0.0, 200.0) / 100.0;
    const int phase = phaseMode();
    const bool adaptiveQ = get(AdaptiveQ) >= 0.5f;
    const bool warm = get(Character) >= 0.5f;
    const int soloIdx = std::clamp(static_cast<int>(std::lround(get(SoloBand))), 0, kBands) - 1;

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
    if (phase == PhaseLinear) {
        const int q = linQuality();
        if (q != lastLinQuality_) {
            linPhase_.setQuality(q);
            linPhase_.reset();
            lastLinQuality_ = q;
            linDirty_ = true;
        }
    }

    const bool inSilent = simd_audio::isSilent(buf, frames * 2);
    const bool scSilent = sc == nullptr || simd_audio::isSilent(sc, frames * 2);
    uint32_t w0 = ringW_.load(std::memory_order_relaxed);
    const bool ringOk0 = !ring_[0].empty();
    if (inSilent && scSilent && idle_) {
        scBuf_ = nullptr;
        scFrames_ = 0;
        keyLive_.store(sc ? 1.0f : 0.0f, std::memory_order_relaxed);
        if (ringOk0) {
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

    const double dspSr = (phase == PhaseNatural) ? sr * 2.0 : sr;
    bool on[kBands]{};
    int ty[kBands]{}, ch[kBands]{}, sl[kBands]{}, nSec[kBands]{};
    double tF[kBands]{}, tG[kBands]{}, tQ[kBands]{};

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
                         bc.rawOn == rawOn && bc.rawType == rawType && bc.rawFreq == rawFreq && bc.rawGain == rawGain &&
                         bc.rawQ == rawQ && bc.rawSlope == rawSlope && bc.rawCh == rawCh;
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
        on[b] = bc.on;
        if (!on[b]) {
            cfgKey_[b] = -1;
            bc.settled = false;
            continue;
        }
        ty[b] = bc.ty;
        ch[b] = bc.ch;
        sl[b] = bc.sl;
        tF[b] = bc.tF;
        tG[b] = bc.tG;
        tQ[b] = bc.tQ;
        const bool fresh = !primed_ || cfgKey_[b] < 0;
        if (fresh) {
            glF_[b] = tF[b];
            glG_[b] = tG[b];
            glQ_[b] = tQ[b];
            bc.settled = false;
        }
        const bool bandMoving = glF_[b] != tF[b] || glG_[b] != tG[b] || glQ_[b] != tQ[b];
        glMoving_[b] = bandMoving;
        if (bc.settled && !bandMoving && !fresh) {
            nSec[b] = bc.nSec;
            continue;
        }
        dsp::BiquadCoeffs cb[kMaxSec];
        nSec[b] = buildBand(cb, ty[b], sl[b], dspSr, fast_math::exp2f(static_cast<float>(glF_[b])), glG_[b],
            fast_math::exp2f(static_cast<float>(glQ_[b])), adaptiveQ);
        bc.nSec = nSec[b];
        const int key = nSec[b] * 10 + ch[b];
        if (key != cfgKey_[b]) {
            bands_[b].reset();
            cfgKey_[b] = key;
        }
        bands_[b].setStages(nSec[b]);
        for (int k = 0; k < nSec[b]; ++k) bands_[b].setSection(k, cb[k]);
        if (!bandMoving) {
            for (int k = 0; k < nSec[b]; ++k) bc.coeffs[k] = cb[k];
            bc.settled = true;
        } else {
            bc.settled = false;
        }
    }

    const bool autoOn = get(AutoGain) >= 0.5f;
    if (autoOn) {
        bool moved = autoSr_ != sr || autoLastAdaptive_ != adaptiveQ;
        for (int i = 0; i < kAutoKeys && !moved; ++i) moved = autoKey_[i] != get(i);
        if (moved) {
            for (int i = 0; i < kAutoKeys; ++i) autoKey_[i] = get(i);
            autoSr_ = sr;
            autoLastAdaptive_ = adaptiveQ;
            dsp::BiquadCoeffs ct[kBands][kMaxSec];
            int ctSec[kBands]{};
            for (int b = 0; b < kBands; ++b) {
                if (!on[b]) continue;
                ctSec[b] = buildBand(ct[b], ty[b], sl[b], sr, fast_math::exp2f(static_cast<float>(tF[b])), tG[b],
                    fast_math::exp2f(static_cast<float>(tQ[b])), adaptiveQ);
            }
            autoDb_ = clampd(-devices::EqFilterBank::averageDb(on, ty, ch, ct, ctSec, kBands, sr), -12.0, 12.0);
        }
    }
    const double autoTarget = autoOn ? fast_math::dbToLin(static_cast<float>(autoDb_)) : 1.0;
    const double outTarget = fast_math::dbToLin(static_cast<float>(clampd(get(Output), -24.0, 24.0)));
    if (!primed_) {
        autoCur_ = autoTarget;
        outCur_ = outTarget;
        primed_ = true;
    }

    const float inPk = simd_audio::peakAbs(buf, frames * 2);
    if (ringOk0) {
        devices::EqFilterBank::writeMidRing(ring_[0].data(), ringMask_, w0, buf, frames);
        if (sc) {
            devices::EqFilterBank::writeMidRing(ring_[2].data(), ringMask_, w0, sc, frames, static_cast<float>(scGain));
        } else {
            devices::EqFilterBank::clearRing(ring_[2].data(), ringMask_, w0, frames);
        }
    }
    keyLive_.store(sc ? 1.0f : 0.0f, std::memory_order_relaxed);
    scBuf_ = nullptr;
    scFrames_ = 0;

    auto runSolo = [&]() {
        const double soloF = clampd(bp(soloIdx, Freq), 20.0, sr * 0.49);
        const double soloQ = clampd(bp(soloIdx, Q), 0.025, 40.0);
        processSolo(buf, frames, soloIdx, typeOf(soloIdx), slopeOf(soloIdx), channelOf(soloIdx), sr, soloF, soloQ);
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
                    offBands, dummyI, dummyI, dummyI, dummyD, dummyD, dummyD, dummyC, dummyI, kBands, scale);
                linDirty_ = false;
            }
            linPhase_.process(buf, frames);
            runSolo();
        } else {
            if (lastSoloKey_ >= 0) {
                soloCascade_.reset();
                lastSoloKey_ = -1;
            }
            const double linGlide = 1.0 - std::exp(-static_cast<double>(frames) / (0.02 * sr));
            double curF[kBands]{}, curG[kBands]{}, curQ[kBands]{};
            dsp::BiquadCoeffs curCoeffs[kBands][kMaxSec];
            int curSec[kBands]{};
            for (int b = 0; b < kBands; ++b) {
                if (!on[b]) continue;
                if (glMoving_[b]) {
                    glF_[b] = settle(glF_[b] + (tF[b] - glF_[b]) * linGlide, tF[b], 1e-5);
                    glG_[b] = settle(glG_[b] + (tG[b] - glG_[b]) * linGlide, tG[b], 1e-4);
                    glQ_[b] = settle(glQ_[b] + (tQ[b] - glQ_[b]) * linGlide, tQ[b], 1e-5);
                    glMoving_[b] = glF_[b] != tF[b] || glG_[b] != tG[b] || glQ_[b] != tQ[b];
                    linDirty_ = true;
                }
                curF[b] = fast_math::exp2f(static_cast<float>(glF_[b]));
                curG[b] = glG_[b];
                curQ[b] = fast_math::exp2f(static_cast<float>(glQ_[b]));
                curSec[b] = buildBand(curCoeffs[b], ty[b], sl[b], sr, curF[b], curG[b], curQ[b], adaptiveQ);
            }
            if (linDirty_) {
                linPhase_.updateKernels(on, ty, sl, ch, curF, curG, curQ, curCoeffs, curSec, kBands, scale);
                linDirty_ = false;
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
            for (int32_t chunkOff = 0; chunkOff < frames; chunkOff += maxOsBlock_) {
                const int32_t cf = std::min(frames - chunkOff, maxOsBlock_);
                processBlockZeroOrNatural(
                    buf + chunkOff * 2, cf, phase == PhaseNatural, soloIdx, on, ty, ch, sl, tF, tG, tQ, adaptiveQ);
            }
        }
    }

    if (warm) {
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

    const double glide = 1.0 - std::exp(-1.0 / (0.02 * sr));
    float outPk = 0.0f;
    const bool gainRamping = std::fabs(autoTarget - autoCur_) >= 1e-12 || std::fabs(outTarget - outCur_) >= 1e-12;
    if (!gainRamping) {
        autoCur_ = autoTarget;
        outCur_ = outTarget;
        const float g = static_cast<float>(autoCur_ * outCur_);
        if (std::fabs(g - 1.0f) > 1e-7f) simd_audio::scaleStereo(buf, buf, g, g, frames);
        outPk = simd_audio::peakAbs(buf, frames * 2);
        if (ringOk0) devices::EqFilterBank::writeMidRing(ring_[1].data(), ringMask_, w0, buf, frames);
    } else {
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

    const double blockS = frames > 0 ? frames / sr : 0.0;
    if (resetPk_.exchange(false, std::memory_order_acquire)) inPk_ = outPk_ = 0.0f;
    const float fall = static_cast<float>(std::exp(-blockS / 0.3));
    inPk_ = std::max(inPk, inPk_ * fall);
    outPk_ = std::max(outPk, outPk_ * fall);
    inPkA_.store(db(inPk_), std::memory_order_relaxed);
    outPkA_.store(db(outPk_), std::memory_order_relaxed);
    autoA_.store(autoOn ? static_cast<float>(autoDb_) : 0.0f, std::memory_order_relaxed);
}

void Eq::processBlockZeroOrNatural(float* buf, int32_t frames, bool natural, int /*soloIdx*/, const bool* on,
    const int* ty, const int* ch, const int* sl, const double* tF, const double* tG, const double* tQ, bool adaptiveQ) {
    const double dspSr = natural ? sr_ * 2.0 : sr_;
    const double glideC = 1.0 - std::exp(-static_cast<double>(kCtrl) / (0.02 * dspSr));

    int act[kBands], nAct = 0;
    dsp::BiquadChannel rt[kBands];
    bool moving = false;
    for (int b = 0; b < kBands; ++b) {
        if (on[b]) {
            rt[b] = devices::EqFilterBank::routing(ch[b]);
            act[nAct++] = b;
            moving |= glMoving_[b];
        }
    }
    if (nAct == 0) return;

    bool flat = !natural && !moving;
    for (int a = 0; a < nAct && flat; ++a) flat = rt[act[a]] == dsp::BiquadChannel::Stereo;
    if (flat) {
        dsp::BiquadSection chL[kBands * kMaxSec], chR[kBands * kMaxSec];
        int n = 0;
        for (int a = 0; a < nAct; ++a) {
            dsp::BiquadCascade& bc = bands_[act[a]];
            for (int k = 0; k < bc.stages(); ++k, ++n) {
                chL[n] = bc.bank(0)[k];
                chR[n] = bc.bank(1)[k];
            }
        }
        if (n > 0) {
            runFlatStereoChain(buf, frames, chL, chR, n);
            n = 0;
            for (int a = 0; a < nAct; ++a) {
                dsp::BiquadCascade& bc = bands_[act[a]];
                for (int k = 0; k < bc.stages(); ++k, ++n) {
                    bc.bank(0)[k] = chL[n];
                    bc.bank(1)[k] = chR[n];
                }
            }
        }
        return;
    }

    if (!natural) {
        for (int32_t off = 0; off < frames; off += kCtrl) {
            const int32_t m = std::min(kCtrl, frames - off);
            for (int a = 0; a < nAct; ++a) {
                const int b = act[a];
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
            }
            float* p = buf + off * 2;
            for (int32_t i = 0; i < m; ++i) {
                double l = p[i * 2], r = p[i * 2 + 1];
                for (int a = 0; a < nAct; ++a) bands_[act[a]].processFrame(l, r, rt[act[a]]);
                p[i * 2] = static_cast<float>(l);
                p[i * 2 + 1] = static_cast<float>(r);
            }
        }
        return;
    }

    int subCounter = 0;
    os_.process(buf, frames, [&](float& l, float& r, int32_t) noexcept {
        if ((subCounter & (kCtrl - 1)) == 0 && moving) {
            bool anyStill = false;
            for (int a = 0; a < nAct; ++a) {
                const int b = act[a];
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
        ++subCounter;
        double dl = l, dr = r;
        for (int a = 0; a < nAct; ++a) bands_[act[a]].processFrame(dl, dr, rt[act[a]]);
        l = static_cast<float>(dl);
        r = static_cast<float>(dr);
    });
}

} // namespace nota
