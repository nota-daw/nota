// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SelfTests — runtime verification helpers for built-in effects, SIMD math & ring-buffer wrapping.

#include "nota/devices/Register.h"
#include <nota/math/Constants.h>

#include "common/EqFilterBank.h"
#include "effects/compressor/Compressor.h"
#include "effects/delay/Delay.h"
#include "effects/dynamic_eq/DynamicEq.h"
#include "effects/eq/Eq.h"
#include "effects/forge/Forge.h"
#include "effects/reverb/Reverb.h"
#include "effects/utility/Utility.h"
#include "nota/math/BufferOps.h"

#include <nota/dsp/primitives/BiquadCascade.h>
#include <nota/dsp/primitives/Convolution.h>
#include <nota/math/ComplexOps.h>
#include <nota/math/FastMath.h>
#include <nota/math/SimdVec.h>
#include <nota/math/StereoOps.h>

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdio>
#include <string>
#include <vector>

namespace nota::devices {

bool reverbCombWrapSelfTest() {
    return Reverb::combWrapSelfTest();
}

bool runBuiltinFxSelfTest() {
    constexpr int N = 2048;
    constexpr double sr = 44100.0;

    auto sine = [&](std::vector<float>& b, double f) {
        b.assign(static_cast<size_t>(N) * 2u, 0.0f);
        for (int i = 0; i < N; ++i) {
            const float s = 0.3f * static_cast<float>(std::sin(2.0 * nota::math::pi<double> * f * i / sr));
            b[static_cast<size_t>(i) * 2u] = s;
            b[static_cast<size_t>(i) * 2u + 1u] = s;
        }
    };
    auto rms = [&](const std::vector<float>& b) {
        double s = 0.0;
        for (float v : b) s += static_cast<double>(v) * static_cast<double>(v);
        return std::sqrt(s / static_cast<double>(b.size()));
    };

    std::vector<float> a;
    sine(a, 440.0);
    const double in = rms(a);

    {
        Eq eq;
        eq.setSampleRate(sr, N);
        eq.process(a.data(), N);
    }
    const double flat = rms(a);

    std::vector<float> b2;
    sine(b2, 440.0);
    {
        Eq eq;
        eq.setSampleRate(sr, N);
        eq.setParam(2 * Eq::kPerBand + Eq::Freq, 440.0f);
        eq.setParam(2 * Eq::kPerBand + Eq::Gain, -18.0f);
        eq.setParam(2 * Eq::kPerBand + Eq::Q, 2.0f);
        eq.process(b2.data(), N);
    }
    const double cut = rms(b2);

    std::vector<float> c;
    sine(c, 440.0);
    float compGr = 0.0f;
    {
        Compressor comp;
        comp.setSampleRate(sr, N);
        comp.setParam(Compressor::Threshold, -24.0f);
        comp.process(c.data(), N);
        compGr = comp.gainReductionDb();
    }
    const double comp = rms(c);

    std::vector<float> rv;
    sine(rv, 440.0);
    {
        Reverb r;
        r.setSampleRate(sr, N);
        r.setParam(Reverb::PreDelay, 0.0f);
        r.setParam(Reverb::DryWet, 1.0f);
        r.process(rv.data(), N);
    }
    const double rev = rms(rv);

    std::vector<float> dl;
    sine(dl, 440.0);
    {
        Delay d;
        d.setSampleRate(sr, N);
        d.setParam(Delay::DryWet, 0.5f);
        d.setParam(Delay::SyncMode, 0.0f);
        d.setParam(Delay::TimeL, 0.01f);
        d.setParam(Delay::Feedback, 0.5f);
        d.process(dl.data(), N);
    }
    const double del = rms(dl);

    std::vector<float> ut;
    sine(ut, 440.0);
    {
        Utility u;
        u.setSampleRate(sr, N);
        u.setParam(Utility::Gain, 6.0f);
        u.process(ut.data(), N);
    }
    const double util = rms(ut);

    const double aliasHz = sr - 3.0 * (0.3 * sr);
    auto goertzel = [&](const std::vector<float>& b, double f) {
        const double w = 2.0 * nota::math::pi<double> * f / sr;
        const double cw = std::cos(w);
        const double coef = 2.0 * cw;
        const double sw = std::sin(w);
        double s1 = 0.0;
        double s2 = 0.0;
        for (int i = 512; i < N; ++i) {
            const double x = b[static_cast<size_t>(i) * 2u];
            const double s0 = x + coef * s1 - s2;
            s2 = s1;
            s1 = s0;
        }
        const double re = s1 - s2 * cw;
        const double im = s2 * sw;
        return std::sqrt(re * re + im * im) / (N - 512);
    };
    auto forgeClip = [&](std::vector<float>& out, float os) {
        sine(out, 0.3 * sr);
        Forge f;
        f.setSampleRate(sr, N);
        f.setParam(Forge::Amount, 1.0f);
        f.setParam(Forge::Wet, 1.0f);
        f.setParam(Forge::Output, 0.5f);
        f.setParam(Forge::Bias, 0.5f);
        f.setParam(Forge::Routing, 0.0f);
        f.setParam(Forge::S1Type, 4.0f / 5.0f);
        f.setParam(Forge::S1Drive, 1.0f);
        f.setParam(Forge::S1On, 1.0f);
        f.setParam(Forge::S2On, 0.0f);
        f.setParam(Forge::S3On, 0.0f);
        f.setParam(Forge::Oversampling, os);
        f.process(out.data(), N);
    };
    std::vector<float> fg1;
    std::vector<float> fg8;
    forgeClip(fg1, 0.0f);
    forgeClip(fg8, 1.0f);
    const double alias1 = goertzel(fg1, aliasHz);
    const double alias8 = goertzel(fg8, aliasHz);
    const double forgeRms = rms(fg8);
    const double aliasDrop = alias1 > 1e-9 ? 20.0 * std::log10(alias8 / alias1) : 0.0;
    std::fprintf(stderr, "  Forge oversampling: alias 1x=%.5f  8x=%.5f  (%.1f dB)\n", alias1, alias8, aliasDrop);

    bool p4Ok = [&]() -> bool {
        for (int bins : {17, 513}) {
            if (bins <= 0) return false;
            std::vector<float> ar0(static_cast<size_t>(bins), 0.125f);
            std::vector<float> ai0(static_cast<size_t>(bins), -0.25f);
            std::vector<float> ar1 = ar0, ai1 = ai0, arRef = ar0, aiRef = ai0;
            std::vector<float> arRaw = ar0, aiRaw = ai0, arRawRef = ar0, aiRawRef = ai0;
            std::vector<float> xr(static_cast<size_t>(bins)), xi(static_cast<size_t>(bins));
            std::vector<float> hr(static_cast<size_t>(bins)), hi(static_cast<size_t>(bins));
            for (int i = 0; i < bins; ++i) {
                const size_t k = static_cast<size_t>(i);
                xr[k] = static_cast<float>((i % 53) - 26) * 0.02f;
                xi[k] = static_cast<float>(31 - (i % 61)) * 0.015f;
                hr[k] = static_cast<float>((i % 37) - 18) * 0.01f;
                hi[k] = static_cast<float>((i % 43) - 21) * 0.012f;
            }
            arRef[0] += xr[0] * hr[0];
            aiRef[0] += xi[0] * hi[0];
            for (int i = 1; i < bins; ++i) {
                const size_t k = static_cast<size_t>(i);
                arRef[k] += xr[k] * hr[k] - xi[k] * hi[k];
                aiRef[k] += xr[k] * hi[k] + xi[k] * hr[k];
            }
            for (int i = 0; i < bins; ++i) {
                const size_t k = static_cast<size_t>(i);
                arRawRef[k] += xr[k] * hr[k] - xi[k] * hi[k];
                aiRawRef[k] += xr[k] * hi[k] + xi[k] * hr[k];
            }
            dsp::accumulatePackedSpectrum(ar1.data(), ai1.data(), xr.data(), xi.data(), hr.data(), hi.data(), bins);
            math::complexMulAdd(arRaw.data(), aiRaw.data(), xr.data(), xi.data(), hr.data(), hi.data(), bins);
            for (size_t k = 0; k < static_cast<size_t>(bins); ++k) {
                if (std::fabs(ar1[k] - arRef[k]) > 1e-5f || std::fabs(ai1[k] - aiRef[k]) > 1e-5f ||
                    std::fabs(arRaw[k] - arRawRef[k]) > 1e-5f || std::fabs(aiRaw[k] - aiRawRef[k]) > 1e-5f) {
                    return false;
                }
            }
        }

        for (int count : {17, 64, 4096}) {
            std::vector<float> va(static_cast<size_t>(count)), vb(static_cast<size_t>(count));
            float pkRef = 0.0f;
            double sqRef = 0.0;
            double dotRef = 0.0;
            for (int i = 0; i < count; ++i) {
                const size_t k = static_cast<size_t>(i);
                va[k] = static_cast<float>((i % 97) - 48) * 0.015f;
                vb[k] = static_cast<float>(97 - (i % 97)) * 0.01f;
                pkRef = std::max(pkRef, std::fabs(va[k]));
                sqRef += static_cast<double>(va[k]) * static_cast<double>(va[k]);
                dotRef += static_cast<double>(va[k]) * static_cast<double>(vb[k]);
            }
            const float pkSimd = math::maxAbs(va.data(), count);
            const float pkAudio = math::peakAbs(va.data(), count);
            float p0 = 0.0f, p1 = 0.0f;
            double s0 = 0.0, s1 = 0.0;
            math::peakAndSumSquares(va.data(), count, p0, s0);
            math::peakAndSumSquares(va.data(), count, p1, s1);
            const float dotGot = math::dot(va.data(), vb.data(), count);
            const double sqTol = std::max(1e-3, sqRef * 1e-5);
            if (std::fabs(pkSimd - pkRef) > 1e-6f || std::fabs(pkAudio - pkRef) > 1e-6f ||
                std::fabs(p0 - pkRef) > 1e-6f || std::fabs(p1 - pkRef) > 1e-6f || std::fabs(s0 - sqRef) > sqTol ||
                std::fabs(s1 - sqRef) > sqTol ||
                std::fabs(static_cast<double>(dotGot) - dotRef) > std::max(1e-4, std::fabs(dotRef) * 1e-5)) {
                return false;
            }
        }
        return true;
    }();

    {
        Eq eqP4;
        eqP4.setSampleRate(sr, 512);
        auto cfgBand = [&](int b, float on, int ty, float freq, float gain, float q, int slope) {
            eqP4.setParam(b * Eq::kPerBand + Eq::On, on);
            eqP4.setParam(b * Eq::kPerBand + Eq::Type, static_cast<float>(ty));
            eqP4.setParam(b * Eq::kPerBand + Eq::Freq, freq);
            eqP4.setParam(b * Eq::kPerBand + Eq::Gain, gain);
            eqP4.setParam(b * Eq::kPerBand + Eq::Q, q);
            eqP4.setParam(Eq::SlopeBase + b, static_cast<float>(slope));
            eqP4.setParam(Eq::ChannelBase + b, static_cast<float>(Eq::ChStereo));
        };
        cfgBand(0, 1.0f, Eq::LowCut, 120.0f, 0.0f, 1.0f, 1);
        cfgBand(1, 1.0f, Eq::LowShelf, 250.0f, -3.5f, 0.7f, 0);
        cfgBand(2, 1.0f, Eq::Bell, 1200.0f, 5.5f, 1.4f, 0);
        cfgBand(3, 1.0f, Eq::Notch, 3500.0f, 0.0f, 3.0f, 0);
        cfgBand(4, 1.0f, Eq::HighShelf, 7500.0f, 2.5f, 0.7f, 0);
        cfgBand(5, 1.0f, Eq::HighCut, 14000.0f, 0.0f, nota::math::rounded::invSqrt2To3Places<float>, 1);
        cfgBand(6, 0.0f, Eq::Bell, 800.0f, 0.0f, 0.7f, 0);
        cfgBand(7, 0.0f, Eq::Bell, 5000.0f, 0.0f, 0.7f, 0);

        std::vector<dsp::BiquadSection> refL, refR;
        auto pushBandRef = [&](int ty, double f, double g, double q, int slope) {
            const float f0 = math::exp2f(math::log2f(static_cast<float>(f)));
            const float q0 = math::exp2f(math::log2f(static_cast<float>(q)));
            dsp::BiquadCoeffs coeffs[devices::EqFilterBank::kMaxSections]{};
            const int n = devices::EqFilterBank::buildBand(coeffs, ty, slope, sr, f0, g, q0);
            for (int k = 0; k < n; ++k) {
                dsp::BiquadSection s;
                s.c = coeffs[k];
                refL.push_back(s);
                refR.push_back(s);
            }
        };
        pushBandRef(Eq::LowCut, 120.0, 0.0, 1.0, 1);
        pushBandRef(Eq::LowShelf, 250.0, -3.5, 0.7, 0);
        pushBandRef(Eq::Bell, 1200.0, 5.5, 1.4, 0);
        pushBandRef(Eq::Notch, 3500.0, 0.0, 3.0, 0);
        pushBandRef(Eq::HighShelf, 7500.0, 2.5, 0.7, 0);
        pushBandRef(Eq::HighCut, 14000.0, 0.0, nota::math::rounded::invSqrt2To3Places<double>, 1);

        double maxDiff = 0.0;
        for (int blk = 0; blk < 4; ++blk) {
            std::vector<float> test(512u * 2u), ref(512u * 2u);
            for (int i = 0; i < 512; ++i) {
                const int idx = blk * 512 + i;
                const float sl =
                    0.25f * static_cast<float>(std::sin(2.0 * nota::math::pi<double> * 1100.0 * idx / sr)) +
                    0.15f * static_cast<float>(std::sin(2.0 * nota::math::pi<double> * 240.0 * idx / sr));
                const float rr =
                    0.20f * static_cast<float>(std::cos(2.0 * nota::math::pi<double> * 6000.0 * idx / sr)) +
                    0.10f * static_cast<float>(std::sin(2.0 * nota::math::pi<double> * 3500.0 * idx / sr));
                test[static_cast<size_t>(i) * 2u] = sl;
                test[static_cast<size_t>(i) * 2u + 1u] = rr;
                double l = sl;
                double r = rr;
                for (auto& sec : refL) l = sec.run(l);
                for (auto& sec : refR) r = sec.run(r);
                ref[static_cast<size_t>(i) * 2u] = static_cast<float>(l);
                ref[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(r);
            }
            eqP4.process(test.data(), 512);
            for (size_t k = 0; k < test.size(); ++k) {
                if (!std::isfinite(test[k])) p4Ok = false;
                maxDiff = std::max(maxDiff, static_cast<double>(std::fabs(test[k] - ref[k])));
            }
        }
        p4Ok = p4Ok && maxDiff < 1.0e-6;
    }

    bool eqProOk = true;
    {
        auto measureToneGainDb = [&](int phaseMode, bool withBell) -> double {
            Eq eq;
            eq.setSampleRate(sr, 512);
            eq.setParam(Eq::PhaseMode, static_cast<float>(phaseMode));
            eq.setParam(Eq::LinQuality, 1.0f); // Med = 1024 smp
            if (withBell) {
                eq.setParam(2 * Eq::kPerBand + Eq::On, 1.0f);
                eq.setParam(2 * Eq::kPerBand + Eq::Type, static_cast<float>(Eq::Bell));
                eq.setParam(2 * Eq::kPerBand + Eq::Freq, 1000.0f);
                eq.setParam(2 * Eq::kPerBand + Eq::Gain, 6.0f);
                eq.setParam(2 * Eq::kPerBand + Eq::Q, 1.0f);
            }
            constexpr int blk = 512;
            constexpr int blks = 40; // ~0.46s so UPOLS latency (1024) settles completely
            double inSq = 0.0, outSq = 0.0;
            int phase = 0;
            for (int b = 0; b < blks; ++b) {
                std::vector<float> buf(static_cast<size_t>(blk) * 2u);
                for (int i = 0; i < blk; ++i) {
                    const float s = 0.25f * static_cast<float>(std::sin(nota::math::tau<double> * 1000.0 * phase / sr));
                    buf[static_cast<size_t>(i) * 2u] = s;
                    buf[static_cast<size_t>(i) * 2u + 1u] = s;
                    if (b >= 12) inSq += static_cast<double>(s) * s;
                    ++phase;
                }
                eq.process(buf.data(), blk);
                if (b >= 12) {
                    for (int i = 0; i < blk; ++i) {
                        const double y =
                            0.5 * (buf[static_cast<size_t>(i) * 2u] + buf[static_cast<size_t>(i) * 2u + 1u]);
                        outSq += y * y;
                    }
                }
            }
            return 10.0 * std::log10((outSq + 1.0e-30) / (inSq + 1.0e-30));
        };
        const double lpFlat = measureToneGainDb(Eq::PhaseLinear, false);
        const double lpBell = measureToneGainDb(Eq::PhaseLinear, true);
        const double npFlat = measureToneGainDb(Eq::PhaseNatural, false);
        if (!std::isfinite(lpFlat) || std::fabs(lpFlat) > 0.05 || !std::isfinite(lpBell) ||
            std::fabs(lpBell - 6.0) > 0.35 || !std::isfinite(npFlat) || std::fabs(npFlat) > 0.05) {
            eqProOk = false;
        }
        // HighCut lowpass must attenuate far above cutoff and avoid near-Nyquist notch dip at 20 kHz.
        {
            dsp::BiquadCoeffs lp1k[devices::EqFilterBank::kMaxSections]{};
            const int n1k = devices::EqFilterBank::buildBand(
                lp1k, Eq::HighCut, devices::EqFilterBank::Slope12, 44100.0, 1000.0, 0.0, 0.70710678);
            const double pass1k =
                devices::EqFilterBank::bandMagDb(lp1k, n1k, nota::math::tau<double> * 1000.0 / 44100.0);
            const double stop20k =
                devices::EqFilterBank::bandMagDb(lp1k, n1k, nota::math::tau<double> * 20000.0 / 44100.0);
            dsp::BiquadCoeffs lp20k[devices::EqFilterBank::kMaxSections]{};
            const int n20k = devices::EqFilterBank::buildBand(
                lp20k, Eq::HighCut, devices::EqFilterBank::Slope12, 44100.0, 20000.0, 0.0, 0.70710678);
            const double mid13k =
                devices::EqFilterBank::bandMagDb(lp20k, n20k, nota::math::tau<double> * 13000.0 / 44100.0);
            const double cut20k =
                devices::EqFilterBank::bandMagDb(lp20k, n20k, nota::math::tau<double> * 20000.0 / 44100.0);
            if (!std::isfinite(pass1k) || pass1k < -4.0 || pass1k > -2.0 || stop20k > -45.0 || !std::isfinite(mid13k) ||
                mid13k < -2.5 || cut20k > -2.0) {
                eqProOk = false;
            }
            // Steep cut slopes (72 dB/oct, 96 dB/oct, Brickwall) must diverge clearly in stopband attenuation.
            dsp::BiquadCoeffs hp72[devices::EqFilterBank::kMaxSections]{};
            dsp::BiquadCoeffs hp96[devices::EqFilterBank::kMaxSections]{};
            dsp::BiquadCoeffs hpBr[devices::EqFilterBank::kMaxSections]{};
            const int n72 = devices::EqFilterBank::buildBand(
                hp72, Eq::LowCut, devices::EqFilterBank::Slope72, 44100.0, 1000.0, 0.0, 0.70710678);
            const int n96 = devices::EqFilterBank::buildBand(
                hp96, Eq::LowCut, devices::EqFilterBank::Slope96, 44100.0, 1000.0, 0.0, 0.70710678);
            const int nBr = devices::EqFilterBank::buildBand(
                hpBr, Eq::LowCut, devices::EqFilterBank::SlopeBrickwall, 44100.0, 1000.0, 0.0, 0.70710678);
            const double wSub = nota::math::tau<double> * 707.0 / 44100.0;
            const double d72 = devices::EqFilterBank::bandMagDb(hp72, n72, wSub);
            const double d96 = devices::EqFilterBank::bandMagDb(hp96, n96, wSub);
            const double dBr = devices::EqFilterBank::bandMagDb(hpBr, nBr, wSub);
            if (n72 != 6 || n96 != 8 || nBr != 12 || !(d96 < d72 - 4.0) || !(dBr < d96 - 6.0)) { eqProOk = false; }
        }

        // Character: Warm produces measurable non-linear harmonics with negligible DC offset.
        Eq eqWarm;
        eqWarm.setSampleRate(sr, 512);
        eqWarm.setParam(Eq::Character, 1.0f);
        double dcSum = 0.0, diffSq = 0.0;
        const double warmFreq = sr / 32.0; // Exact integer cycle count per 512-frame block.
        for (int b = 0; b < 32; ++b) {
            std::vector<float> buf(1024u);
            std::vector<float> dry(1024u);
            for (int i = 0; i < 512; ++i) {
                const int idx = b * 512 + i;
                const float s = 0.7f * static_cast<float>(std::sin(nota::math::tau<double> * warmFreq * idx / sr));
                buf[static_cast<size_t>(i) * 2u] = buf[static_cast<size_t>(i) * 2u + 1u] = s;
                dry[static_cast<size_t>(i) * 2u] = dry[static_cast<size_t>(i) * 2u + 1u] = s;
            }
            eqWarm.process(buf.data(), 512);
            if (b >= 16) {
                for (size_t k = 0; k < buf.size(); ++k) {
                    if (!std::isfinite(buf[k])) eqProOk = false;
                    dcSum += buf[k];
                    const double d = buf[k] - dry[k];
                    diffSq += d * d;
                }
            }
        }
        const double meanDc = std::fabs(dcSum / (16.0 * 1024.0));
        const double warmRmsDiff = std::sqrt(diffSq / (16.0 * 1024.0));
        if (!std::isfinite(meanDc) || meanDc > 2.0e-4 || warmRmsDiff < 1.0e-4) { eqProOk = false; }

        // Dynamic EQ-8 exposes 137 params including Analyzer Speed (136) and solo band helper works cleanly.
        DynamicEq deq;
        if (deq.paramCount() != 137 || std::fabs(deq.getParam(DynamicEq::AnaSpeed) - 1.0f) > 1e-4f ||
            std::string(deq.paramName(DynamicEq::AnaSpeed)) != "Analyzer Speed") {
            eqProOk = false;
        }
        dsp::BiquadCoeffs soloC[devices::EqFilterBank::kMaxSections]{};
        if (devices::EqFilterBank::buildSoloBand(soloC, Eq::Bell, 0, sr, 1000.0, 1.0) != 1 ||
            devices::EqFilterBank::buildSoloBand(soloC, Eq::LowCut, 2, sr, 120.0, 0.71) <= 0) {
            eqProOk = false;
        }

        // Linear Phase + Solo must preserve latencySamples() alignment and FDL history across solo exit.
        Eq eqLinSolo;
        eqLinSolo.setSampleRate(sr, 512);
        eqLinSolo.setParam(Eq::PhaseMode, static_cast<float>(Eq::PhaseLinear));
        eqLinSolo.setParam(Eq::LinQuality, static_cast<float>(devices::EqLinearPhase::Low));
        eqLinSolo.setParam(Eq::SoloBand, 3.0f);
        eqLinSolo.setParam(2 * Eq::kPerBand + Eq::Freq, 1000.0f);
        eqLinSolo.setParam(2 * Eq::kPerBand + Eq::Q, 0.71f);
        const int32_t linLat = eqLinSolo.latencySamples(); // 512
        std::vector<float> imp(static_cast<size_t>(linLat) * 4u, 0.0f);
        imp[0] = imp[1] = 1.0f;
        eqLinSolo.process(imp.data(), linLat * 2);
        float maxBefore = 0.0f, maxAfter = 0.0f;
        for (int32_t i = 0; i < linLat; ++i)
            maxBefore = std::max(maxBefore, std::fabs(imp[static_cast<size_t>(i) * 2u]));
        for (int32_t i = linLat; i < linLat + 128; ++i)
            maxAfter = std::max(maxAfter, std::fabs(imp[static_cast<size_t>(i) * 2u]));
        if (linLat != 512 || maxBefore > 1.0e-5f || maxAfter < 0.02f) eqProOk = false;

        // EqLinearPhase routing fade: Mid/Side -> Stereo crossfade keeps old bank's LR cross-terms during blend
        // and clears LR/RL on the new Stereo bank so future switches never leak stale cross-channel responses.
        devices::EqLinearPhase lp;
        lp.prepare(sr);
        lp.setQuality(devices::EqLinearPhase::Low);
        bool rOn[Eq::kBands]{true};
        int rTy[Eq::kBands]{Eq::LowShelf}, rSl[Eq::kBands]{0}, rCh[Eq::kBands]{Eq::ChMid}, rSec[Eq::kBands]{1};
        double rF[Eq::kBands]{1000.0}, rG[Eq::kBands]{12.0}, rQ[Eq::kBands]{0.71};
        dsp::BiquadCoeffs rC[Eq::kBands][devices::EqFilterBank::kMaxSections]{};
        rSec[0] = devices::EqFilterBank::buildBand(rC[0], rTy[0], rSl[0], sr, rF[0], rG[0], rQ[0]);
        lp.updateKernels(rOn, rTy, rSl, rCh, rF, rG, rQ, rC, rSec, Eq::kBands, 1.0);
        // Warm FDL past 512-sample latency with L=0.5, R=0 (Mid gain creates cross-channel signal in R).
        std::vector<float> lrFade(1024u * 2u, 0.0f);
        for (int32_t i = 0; i < 1024; ++i) lrFade[static_cast<size_t>(i) * 2u] = 0.5f;
        lp.process(lrFade.data(), 1024);
        // Switch band to Stereo; first processed block crossfades old Mid bank -> new Stereo bank.
        rCh[0] = Eq::ChStereo;
        lp.updateKernels(rOn, rTy, rSl, rCh, rF, rG, rQ, rC, rSec, Eq::kBands, 1.0);
        std::vector<float> fadeBlk(256u * 2u, 0.0f);
        for (int32_t i = 0; i < 256; ++i) fadeBlk[static_cast<size_t>(i) * 2u] = 0.5f;
        lp.process(fadeBlk.data(), 256);
        float maxFadeR = 0.0f;
        for (int32_t i = 0; i < 128; ++i)
            maxFadeR = std::max(maxFadeR, std::fabs(fadeBlk[static_cast<size_t>(i) * 2u + 1u]));
        if (maxFadeR < 0.02f) eqProOk = false;
        // Settle Stereo output across 2048 frames: R must return to 0 with no residual cross-talk.
        std::vector<float> settleSt(2048u * 2u, 0.0f);
        for (int32_t i = 0; i < 2048; ++i) settleSt[static_cast<size_t>(i) * 2u] = 0.5f;
        lp.process(settleSt.data(), 2048);
        float tailR = 0.0f;
        for (int32_t i = 1920; i < 2048; ++i)
            tailR = std::max(tailR, std::fabs(settleSt[static_cast<size_t>(i) * 2u + 1u]));
        if (tailR > 1.0e-4f) eqProOk = false;

        // Channel-specific Listen / Solo must isolate ONLY the band's routed component in both EQ-8 and Dynamic EQ-8.
        auto checkSoloIsolation = [&](auto& eqDev, int perBand, int chBase, int soloParam,
                                      bool tiltPassthrough) -> bool {
            eqDev.setSampleRate(sr, 512);
            eqDev.setParam(perBand + 2, 1000.0f); // Freq
            eqDev.setParam(perBand + 4, 0.71f);   // Q
            eqDev.setParam(soloParam, 2.0f);      // Solo band 1 (index 1)
            if (tiltPassthrough) eqDev.setParam(perBand + 1, static_cast<float>(Eq::FlatTilt));

            constexpr int nFrames = 512;
            auto runTest = [&](int chRoute, float inL, float inR, float& outL, float& outR) {
                eqDev.setParam(chBase + 1, static_cast<float>(chRoute));
                std::vector<float> sb(nFrames * 2u);
                for (int i = 0; i < nFrames; ++i) {
                    const float env = static_cast<float>(std::sin(nota::math::tau<double> * 1000.0 * i / sr));
                    sb[static_cast<size_t>(i) * 2u] = inL * env;
                    sb[static_cast<size_t>(i) * 2u + 1u] = inR * env;
                }
                eqDev.process(sb.data(), nFrames);
                outL = outR = 0.0f;
                for (int i = 64; i < nFrames; ++i) {
                    outL = std::max(outL, std::fabs(sb[static_cast<size_t>(i) * 2u]));
                    outR = std::max(outR, std::fabs(sb[static_cast<size_t>(i) * 2u + 1u]));
                }
            };
            float oL = 0.0f, oR = 0.0f;
            // Side solo on pure Mid input must produce silence; Side solo on pure Side must pass cleanly.
            runTest(Eq::ChSide, 0.5f, 0.5f, oL, oR);
            if (oL > 1.0e-5f || oR > 1.0e-5f) return false;
            runTest(Eq::ChSide, 0.5f, -0.5f, oL, oR);
            if (oL < 0.05f || oR < 0.05f) return false;
            // Mid solo on pure Side input must produce silence; Left/Right must mute the opposite channel.
            runTest(Eq::ChMid, 0.5f, -0.5f, oL, oR);
            if (oL > 1.0e-5f || oR > 1.0e-5f) return false;
            runTest(Eq::ChLeft, 0.4f, 0.7f, oL, oR);
            if (oL < 0.05f || oR > 1.0e-5f) return false;
            runTest(Eq::ChRight, 0.7f, 0.4f, oL, oR);
            if (oL > 1.0e-5f || oR < 0.05f) return false;
            return true;
        };
        {
            Eq eqSoloCh;
            DynamicEq deqSoloCh;
            Eq eqSoloTilt;
            if (!checkSoloIsolation(eqSoloCh, Eq::kPerBand, Eq::ChannelBase, Eq::SoloBand, false) ||
                !checkSoloIsolation(deqSoloCh, DynamicEq::kPerBand, DynamicEq::ChannelBase, DynamicEq::Solo, false) ||
                !checkSoloIsolation(eqSoloTilt, Eq::kPerBand, Eq::ChannelBase, Eq::SoloBand, true)) {
                eqProOk = false;
            }
        }

        // paramGen_ cache invalidation: mid-stream setParam updates after steady-state blocks must apply cleanly.
        {
            constexpr int nFrames = 512;
            auto runBurstRms = [&](auto& dev, int blocks, float amp) -> double {
                double rms = 0.0;
                for (int blk = 0; blk < blocks; ++blk) {
                    std::vector<float> sb(static_cast<size_t>(nFrames) * 2u);
                    for (int i = 0; i < nFrames; ++i) {
                        const int idx = blk * nFrames + i;
                        const float v = amp * static_cast<float>(std::sin(nota::math::tau<double> * 1000.0 * idx / sr));
                        sb[static_cast<size_t>(i) * 2u] = sb[static_cast<size_t>(i) * 2u + 1u] = v;
                    }
                    dev.process(sb.data(), nFrames);
                    if (blk == blocks - 1) {
                        double sq = 0.0;
                        for (float x : sb) sq += static_cast<double>(x) * x;
                        rms = std::sqrt(sq / static_cast<double>(sb.size()));
                    }
                }
                return rms;
            };

            Eq eqGen;
            eqGen.setSampleRate(sr, nFrames);
            const double eqFlatRms = runBurstRms(eqGen, 6, 0.5f);
            eqGen.setParam(1 * Eq::kPerBand + Eq::On, 1.0f);
            eqGen.setParam(1 * Eq::kPerBand + Eq::Type, static_cast<float>(Eq::Bell));
            eqGen.setParam(1 * Eq::kPerBand + Eq::Freq, 1000.0f);
            eqGen.setParam(1 * Eq::kPerBand + Eq::Gain, -12.0f);
            const double eqCutRms = runBurstRms(eqGen, 8, 0.5f);
            eqGen.setParam(1 * Eq::kPerBand + Eq::Gain, 0.0f);
            const double eqRestoredRms = runBurstRms(eqGen, 8, 0.5f);
            if (!(eqFlatRms > 0.3 && eqCutRms < eqFlatRms * 0.45 && eqRestoredRms > eqFlatRms * 0.9)) {
                eqProOk = false;
            }

            DynamicEq deqGen;
            deqGen.setSampleRate(sr, nFrames);
            const double deqFlatRms = runBurstRms(deqGen, 6, 0.5f);
            deqGen.setParam(DynamicEq::Dynamics, 1.0f);
            deqGen.setParam(1 * DynamicEq::kPerBand + DynamicEq::On, 1.0f);
            deqGen.setParam(1 * DynamicEq::kPerBand + DynamicEq::Type, static_cast<float>(DynamicEq::Bell));
            deqGen.setParam(1 * DynamicEq::kPerBand + DynamicEq::Freq, 1000.0f);
            deqGen.setParam(1 * DynamicEq::kPerBand + DynamicEq::Mode, static_cast<float>(DynamicEq::DynAbove));
            deqGen.setParam(1 * DynamicEq::kPerBand + DynamicEq::Thresh, -30.0f);
            deqGen.setParam(1 * DynamicEq::kPerBand + DynamicEq::Range, -12.0f);
            deqGen.setParam(1 * DynamicEq::kPerBand + DynamicEq::Attack, 1.0f);
            deqGen.setParam(1 * DynamicEq::kPerBand + DynamicEq::Release, 20.0f);
            const double deqDuckRms = runBurstRms(deqGen, 8, 0.5f);
            float tele[DynamicEq::kTele]{};
            const int32_t teleN = deqGen.scopeRead(tele, DynamicEq::kTele);
            if (teleN != DynamicEq::kTele || !(deqFlatRms > 0.3 && deqDuckRms < deqFlatRms * 0.65) ||
                !(tele[DynamicEq::S_Gain + 1] < -3.0f) || !(tele[DynamicEq::S_OutPeak] > -40.0f)) {
                eqProOk = false;
            }

            // DynamicEq cache invariants with fixed band geometry (On/Type/Slope/Channel/Freq/Gain/Q unchanged):
            // 1) Switching settled Static -> Duck applies slow Attack (300 ms), then editing Attack -> 0.1 ms / Release -> 5 ms takes effect.
            // 2) Switching Duck -> DynOff or Dynamics = 0 immediately rebuilds static filter coefficients cleanly.
            DynamicEq deqCache;
            deqCache.setSampleRate(sr, nFrames);
            deqCache.setParam(DynamicEq::Dynamics, 1.0f);
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::On, 1.0f);
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Type, static_cast<float>(DynamicEq::Bell));
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Freq, 1000.0f);
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Gain, 0.0f);
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Q, 1.0f);
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Mode, static_cast<float>(DynamicEq::DynOff));
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Thresh, -30.0f);
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Range, -12.0f);
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Attack, 300.0f);
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Release, 2000.0f);
            const double cacheStaticRms = runBurstRms(deqCache, 6, 0.5f);

            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Mode, static_cast<float>(DynamicEq::DynAbove));
            (void)runBurstRms(deqCache, 1, 0.5f);
            float teleSlow[DynamicEq::kTele]{};
            deqCache.scopeRead(teleSlow, DynamicEq::kTele);

            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Attack, 0.1f);
            const double cacheDuckRms = runBurstRms(deqCache, 2, 0.5f);
            float teleFast[DynamicEq::kTele]{};
            deqCache.scopeRead(teleFast, DynamicEq::kTele);

            // Let signal drop below threshold with Release = 2000 ms vs 5 ms to confirm Release edits apply.
            (void)runBurstRms(deqCache, 2, 0.001f);
            float teleSlowRel[DynamicEq::kTele]{};
            deqCache.scopeRead(teleSlowRel, DynamicEq::kTele);
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Release, 5.0f);
            (void)runBurstRms(deqCache, 4, 0.001f);
            float teleFastRel[DynamicEq::kTele]{};
            deqCache.scopeRead(teleFastRel, DynamicEq::kTele);

            (void)runBurstRms(deqCache, 3, 0.5f);
            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Mode, static_cast<float>(DynamicEq::DynOff));
            const double cacheModeOffRms = runBurstRms(deqCache, 2, 0.5f);
            float teleModeOff[DynamicEq::kTele]{};
            deqCache.scopeRead(teleModeOff, DynamicEq::kTele);

            deqCache.setParam(1 * DynamicEq::kPerBand + DynamicEq::Mode, static_cast<float>(DynamicEq::DynAbove));
            const double cacheReduckRms = runBurstRms(deqCache, 3, 0.5f);
            deqCache.setParam(DynamicEq::Dynamics, 0.0f);
            const double cacheDynOffRms = runBurstRms(deqCache, 2, 0.5f);
            float teleDynOff[DynamicEq::kTele]{};
            deqCache.scopeRead(teleDynOff, DynamicEq::kTele);

            if (!(cacheStaticRms > 0.3 && teleSlow[DynamicEq::S_Gain + 1] > -3.0f &&
                    teleFast[DynamicEq::S_Gain + 1] < teleSlow[DynamicEq::S_Gain + 1] - 4.0f &&
                    cacheDuckRms < cacheStaticRms * 0.65 &&
                    teleFastRel[DynamicEq::S_Gain + 1] > teleSlowRel[DynamicEq::S_Gain + 1] + 2.0f &&
                    cacheModeOffRms > cacheStaticRms * 0.95 && std::fabs(teleModeOff[DynamicEq::S_Gain + 1]) < 1e-5f &&
                    cacheReduckRms < cacheStaticRms * 0.65 && cacheDynOffRms > cacheStaticRms * 0.95 &&
                    std::fabs(teleDynOff[DynamicEq::S_Gain + 1]) < 1e-5f)) {
                eqProOk = false;
            }
        }
    }

    return p4Ok && eqProOk && flat > in * 0.7 && flat < in * 1.3 && cut < in * 0.7 && cut > in * 0.02 &&
           comp > in * 0.1 && compGr > 0.5f && rev > in * 0.02 && del > in * 0.3 && util > in * 1.5 &&
           forgeRms > 0.05 && std::isfinite(forgeRms) && alias8 < alias1 * 0.3;
}

} // namespace nota::devices
