// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// EqSimdChain — shared SIMD stereo DF2T biquad cascade runner and mid-ring/peak helpers.

#pragma once

#include "common/DeviceMath.h"
#include "nota/dsp/primitives/BiquadCascade.h"

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <cstdint>

namespace nota::devices {

inline float writeMidSlicePeak(float* dst, const float* src, int32_t count) noexcept {
#if defined(NOTA_SIMD_NEON)
    float32x4_t vpk = vdupq_n_f32(0.0f);
    const float32x4_t half = vdupq_n_f32(0.5f);
    int32_t i = 0;
    for (; i + 4 <= count; i += 4) {
        const float32x4x2_t lr = vld2q_f32(src + static_cast<size_t>(i) * 2u);
        vst1q_f32(dst + i, vmulq_f32(vaddq_f32(lr.val[0], lr.val[1]), half));
        vpk = vmaxq_f32(vpk, vmaxq_f32(vabsq_f32(lr.val[0]), vabsq_f32(lr.val[1])));
    }
    float pk = vmaxvq_f32(vpk);
#elif defined(NOTA_SIMD_SSE)
    __m128 vpk = _mm_setzero_ps();
    const __m128 absMask = _mm_castsi128_ps(_mm_set1_epi32(0x7fffffff));
    const __m128 half = _mm_set1_ps(0.5f);
    int32_t i = 0;
    for (; i + 4 <= count; i += 4) {
        const __m128 a = _mm_loadu_ps(src + static_cast<size_t>(i) * 2u);
        const __m128 b = _mm_loadu_ps(src + static_cast<size_t>(i) * 2u + 4u);
        vpk = _mm_max_ps(vpk, _mm_max_ps(_mm_and_ps(a, absMask), _mm_and_ps(b, absMask)));
        const __m128 l = _mm_shuffle_ps(a, b, _MM_SHUFFLE(2, 0, 2, 0));
        const __m128 r = _mm_shuffle_ps(a, b, _MM_SHUFFLE(3, 1, 3, 1));
        _mm_storeu_ps(dst + i, _mm_mul_ps(_mm_add_ps(l, r), half));
    }
    const __m128 m1 = _mm_max_ps(vpk, _mm_movehl_ps(vpk, vpk));
    const __m128 m2 = _mm_max_ss(m1, _mm_shuffle_ps(m1, m1, _MM_SHUFFLE(1, 1, 1, 1)));
    float pk = _mm_cvtss_f32(m2);
#else
    float pk = 0.0f;
    int32_t i = 0;
#endif
    for (; i < count; ++i) {
        const float l = src[static_cast<size_t>(i) * 2u];
        const float r = src[static_cast<size_t>(i) * 2u + 1u];
        dst[i] = 0.5f * (l + r);
        const float a = std::max(std::fabs(l), std::fabs(r));
        if (a > pk) pk = a;
    }
    return pk;
}

inline float writeMidRingWithPeak(float* ring, uint32_t mask, uint32_t w0, const float* buf, int32_t frames) noexcept {
    if (!buf || frames <= 0) return 0.0f;
    if (!ring) return simd_audio::peakAbs(buf, frames * 2);
    const uint32_t cap = mask + 1u;
    float headPk = 0.0f;
    if (static_cast<uint32_t>(frames) > cap) {
        const int32_t skip = frames - static_cast<int32_t>(cap);
        headPk = simd_audio::peakAbs(buf, skip * 2);
        buf += static_cast<size_t>(skip) * 2u;
        w0 += static_cast<uint32_t>(skip);
        frames = static_cast<int32_t>(cap);
    }
    const uint32_t idx = w0 & mask;
    const uint32_t first = std::min<uint32_t>(static_cast<uint32_t>(frames), cap - idx);
    float pk = std::max(headPk, writeMidSlicePeak(ring + idx, buf, static_cast<int32_t>(first)));
    const uint32_t rest = static_cast<uint32_t>(frames) - first;
    if (rest > 0u)
        pk = std::max(pk, writeMidSlicePeak(ring, buf + static_cast<size_t>(first) * 2u, static_cast<int32_t>(rest)));
    return pk;
}

template <int kCap, int kFixedStages = 0>
inline void runFlatStereoCascadesCap(
    float* buf, int32_t frames, dsp::BiquadCascade* bands, const int* act, int nAct, int totalStages) noexcept {
    const int stages = kFixedStages > 0 ? kFixedStages : totalStages;
    dsp::BiquadCoeffs cf[kCap];
#if defined(NOTA_SIMD_NEON)
    alignas(16) float64x2_t z1[kCap];
    alignas(16) float64x2_t z2[kCap];
    int n = 0;
    for (int a = 0; a < nAct; ++a) {
        dsp::BiquadCascade& bc = bands[act[a]];
        const int st = bc.stages();
        const dsp::BiquadSection* bL = bc.bank(0);
        const dsp::BiquadSection* bR = bc.bank(1);
        for (int k = 0; k < st; ++k, ++n) {
            cf[n] = bL[k].c;
            const double z1v[2] = {bL[k].z1, bR[k].z1};
            const double z2v[2] = {bL[k].z2, bR[k].z2};
            z1[n] = vld1q_f64(z1v);
            z2[n] = vld1q_f64(z2v);
        }
    }
    for (int32_t i = 0; i < frames; ++i) {
        float64x2_t x = vcvt_f64_f32(vld1_f32(buf + static_cast<size_t>(i) * 2));
        for (int k = 0; k < stages; ++k) {
            const dsp::BiquadCoeffs& c = cf[k];
            const float64x2_t y = vfmaq_n_f64(z1[k], x, c.b0);
            const float64x2_t nz1 = vaddq_f64(vfmsq_n_f64(z2[k], y, c.a1), vmulq_n_f64(x, c.b1));
            const float64x2_t nz2 = vfmsq_n_f64(vmulq_n_f64(x, c.b2), y, c.a2);
            z1[k] = nz1;
            z2[k] = nz2;
            x = y;
        }
        vst1_f32(buf + static_cast<size_t>(i) * 2, vcvt_f32_f64(x));
    }
    n = 0;
    for (int a = 0; a < nAct; ++a) {
        dsp::BiquadCascade& bc = bands[act[a]];
        const int st = bc.stages();
        dsp::BiquadSection* bL = bc.bank(0);
        dsp::BiquadSection* bR = bc.bank(1);
        for (int k = 0; k < st; ++k, ++n) {
            double z1v[2], z2v[2];
            vst1q_f64(z1v, z1[n]);
            vst1q_f64(z2v, z2[n]);
            bL[k].z1 = z1v[0];
            bR[k].z1 = z1v[1];
            bL[k].z2 = z2v[0];
            bR[k].z2 = z2v[1];
        }
    }
#elif defined(NOTA_SIMD_SSE)
    alignas(16) __m128d z1[kCap];
    alignas(16) __m128d z2[kCap];
    int n = 0;
    for (int a = 0; a < nAct; ++a) {
        dsp::BiquadCascade& bc = bands[act[a]];
        const int st = bc.stages();
        const dsp::BiquadSection* bL = bc.bank(0);
        const dsp::BiquadSection* bR = bc.bank(1);
        for (int k = 0; k < st; ++k, ++n) {
            cf[n] = bL[k].c;
            z1[n] = _mm_set_pd(bR[k].z1, bL[k].z1);
            z2[n] = _mm_set_pd(bR[k].z2, bL[k].z2);
        }
    }
    for (int32_t i = 0; i < frames; ++i) {
        __m128d x = _mm_cvtps_pd(
            _mm_castsi128_ps(_mm_loadl_epi64(reinterpret_cast<const __m128i*>(buf + static_cast<size_t>(i) * 2))));
        for (int k = 0; k < stages; ++k) {
            const dsp::BiquadCoeffs& c = cf[k];
            const __m128d y = _mm_add_pd(_mm_mul_pd(_mm_set1_pd(c.b0), x), z1[k]);
            const __m128d nz1 =
                _mm_add_pd(_mm_sub_pd(_mm_mul_pd(_mm_set1_pd(c.b1), x), _mm_mul_pd(_mm_set1_pd(c.a1), y)), z2[k]);
            const __m128d nz2 = _mm_sub_pd(_mm_mul_pd(_mm_set1_pd(c.b2), x), _mm_mul_pd(_mm_set1_pd(c.a2), y));
            z1[k] = nz1;
            z2[k] = nz2;
            x = y;
        }
        _mm_storel_pi(reinterpret_cast<__m64*>(buf + static_cast<size_t>(i) * 2), _mm_cvtpd_ps(x));
    }
    n = 0;
    for (int a = 0; a < nAct; ++a) {
        dsp::BiquadCascade& bc = bands[act[a]];
        const int st = bc.stages();
        dsp::BiquadSection* bL = bc.bank(0);
        dsp::BiquadSection* bR = bc.bank(1);
        for (int k = 0; k < st; ++k, ++n) {
            alignas(16) double z1v[2], z2v[2];
            _mm_store_pd(z1v, z1[n]);
            _mm_store_pd(z2v, z2[n]);
            bL[k].z1 = z1v[0];
            bR[k].z1 = z1v[1];
            bL[k].z2 = z2v[0];
            bR[k].z2 = z2v[1];
        }
    }
#else
    double zl1[kCap], zl2[kCap], zr1[kCap], zr2[kCap];
    int n = 0;
    for (int a = 0; a < nAct; ++a) {
        dsp::BiquadCascade& bc = bands[act[a]];
        const int st = bc.stages();
        const dsp::BiquadSection* bL = bc.bank(0);
        const dsp::BiquadSection* bR = bc.bank(1);
        for (int k = 0; k < st; ++k, ++n) {
            cf[n] = bL[k].c;
            zl1[n] = bL[k].z1;
            zl2[n] = bL[k].z2;
            zr1[n] = bR[k].z1;
            zr2[n] = bR[k].z2;
        }
    }
    for (int32_t i = 0; i < frames; ++i) {
        double l = buf[static_cast<size_t>(i) * 2], r = buf[static_cast<size_t>(i) * 2 + 1];
        for (int k = 0; k < stages; ++k) {
            const dsp::BiquadCoeffs& c = cf[k];
            const double yl = c.b0 * l + zl1[k];
            zl1[k] = c.b1 * l - c.a1 * yl + zl2[k];
            zl2[k] = c.b2 * l - c.a2 * yl;
            l = yl;
            const double yr = c.b0 * r + zr1[k];
            zr1[k] = c.b1 * r - c.a1 * yr + zr2[k];
            zr2[k] = c.b2 * r - c.a2 * yr;
            r = yr;
        }
        buf[static_cast<size_t>(i) * 2] = static_cast<float>(l);
        buf[static_cast<size_t>(i) * 2 + 1] = static_cast<float>(r);
    }
    n = 0;
    for (int a = 0; a < nAct; ++a) {
        dsp::BiquadCascade& bc = bands[act[a]];
        const int st = bc.stages();
        dsp::BiquadSection* bL = bc.bank(0);
        dsp::BiquadSection* bR = bc.bank(1);
        for (int k = 0; k < st; ++k, ++n) {
            bL[k].z1 = zl1[n];
            bL[k].z2 = zl2[n];
            bR[k].z1 = zr1[n];
            bR[k].z2 = zr2[n];
        }
    }
#endif
}

template <int kBands, int kMaxSec>
inline void runFlatStereoCascades(
    float* buf, int32_t frames, dsp::BiquadCascade* bands, const int* act, int nAct) noexcept {
    if (frames <= 0 || nAct <= 0) return;
    int n = 0;
    for (int a = 0; a < nAct; ++a) n += bands[act[a]].stages();
    if (n <= 0) return;
    if (n == 4) runFlatStereoCascadesCap<4, 4>(buf, frames, bands, act, nAct, n);
    else if (n == 6)
        runFlatStereoCascadesCap<6, 6>(buf, frames, bands, act, nAct, n);
    else if (n <= 8)
        runFlatStereoCascadesCap<8>(buf, frames, bands, act, nAct, n);
    else if (n <= 16)
        runFlatStereoCascadesCap<16>(buf, frames, bands, act, nAct, n);
    else if (n <= 32)
        runFlatStereoCascadesCap<32>(buf, frames, bands, act, nAct, n);
    else
        runFlatStereoCascadesCap<kBands * kMaxSec>(buf, frames, bands, act, nAct, n);
}

} // namespace nota::devices
