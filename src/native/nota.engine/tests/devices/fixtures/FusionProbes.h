// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionProbes — deterministic stereo fixtures, aligned DSP measurements, and private stage probe helpers.

#pragma once

#include "BuiltinDevices.h"
#include "effects/fusion/FusionMorphDsp.h"
#include "effects/fusion/FusionParams.h"
#include "nota/devices/DeviceIds.h"
#include "nota/dsp/Device.h"
#include "nota/dsp/DeviceRegistry.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <complex>
#include <cstddef>
#include <cstdint>
#include <functional>
#include <memory>
#include <nota/math/Constants.h>
#include <vector>

namespace nota::test::fusion_probes {

namespace fd = nota::devices::fusion;

struct StereoPair {
    std::vector<float> a;
    std::vector<float> b;
    int32_t frames = 0;
    double sr = 48000.0;
};

inline float algoNorm(int32_t algo) noexcept {
    return static_cast<float>(algo) / static_cast<float>(fd::kAlgoCount - 1);
}

inline float resNorm(int32_t res) noexcept {
    return static_cast<float>(res) * 0.5f;
}

inline std::shared_ptr<nota::dsp::Device> createFusionDevice(double sr = 48000.0, int32_t maxBlock = 256) {
    ensureBuiltinDevicesRegistered();
    auto dev =
        nota::dsp::DeviceRegistry::createAudioEffect(static_cast<int32_t>(nota::devices::AudioEffectKind::Fusion));
    dev->setSampleRate(sr, maxBlock);
    dev->setSidechainSourceTrackId(1);
    dev->setParam(fd::Algorithm, algoNorm(fd::AlgoSpectral));
    dev->setParam(fd::Resolution, resNorm(1));
    dev->setParam(fd::Morph, 0.5f);
    dev->setParam(fd::Direction, 0.0f);
    dev->setParam(fd::LimiterOn, 1.0f);
    dev->setParam(fd::DryWet, 1.0f);
    return dev;
}

inline uint32_t xorshift32(uint32_t& state) noexcept {
    state ^= state << 13;
    state ^= state >> 17;
    state ^= state << 5;
    return state;
}

inline float randUni(uint32_t& state) noexcept {
    return static_cast<float>(xorshift32(state) & 0xFFFFFFu) / static_cast<float>(0x800000u) - 1.0f;
}

// ITU-R BS.1770-4 K-weighted integrated loudness (48 kHz exact coefficients, bilinearly adapted for other rates).
struct KWeightFilter {
    double b0 = 1.0, b1 = 0.0, b2 = 0.0, a1 = 0.0, a2 = 0.0;
    double z1 = 0.0, z2 = 0.0;
    double process(double x) noexcept {
        const double y = b0 * x + z1;
        z1 = b1 * x - a1 * y + z2;
        z2 = b2 * x - a2 * y;
        return y;
    }
};

inline std::array<KWeightFilter, 2> makeKWeight(double sr) noexcept {
    // Stage 1: pre-filter high shelf (+4 dB @ 1681.97 Hz, Q = 0.707175)
    const double f0 = 1681.974450955533;
    const double g = 3.999843853973347;
    const double q = 0.7071752369554196;
    const double k = std::tan(nota::math::pi<double> * f0 / sr);
    const double vh = std::pow(10.0, g / 20.0);
    const double vb = std::pow(vh, 0.4996667741545416);
    const double a0 = 1.0 + k / q + k * k;
    KWeightFilter shelf{};
    shelf.b0 = (vh + vb * k / q + k * k) / a0;
    shelf.b1 = 2.0 * (k * k - vh) / a0;
    shelf.b2 = (vh - vb * k / q + k * k) / a0;
    shelf.a1 = 2.0 * (k * k - 1.0) / a0;
    shelf.a2 = (1.0 - k / q + k * k) / a0;

    // Stage 2: RLB high-pass (38.135 Hz, Q = 0.500327)
    const double f1 = 38.13547087602444;
    const double q1 = 0.5003270373238773;
    const double k1 = std::tan(nota::math::pi<double> * f1 / sr);
    const double a0h = 1.0 + k1 / q1 + k1 * k1;
    KWeightFilter hp{};
    hp.b0 = 1.0 / a0h;
    hp.b1 = -2.0 / a0h;
    hp.b2 = 1.0 / a0h;
    hp.a1 = 2.0 * (k1 * k1 - 1.0) / a0h;
    hp.a2 = (1.0 - k1 / q1 + k1 * k1) / a0h;
    return {shelf, hp};
}

inline double integratedLufs(
    const std::vector<float>& stereo, double sr, int32_t startFrame = 0, int32_t endFrame = -1) {
    const int32_t total = static_cast<int32_t>(stereo.size() / 2);
    const int32_t s0 = std::clamp(startFrame, 0, total);
    const int32_t s1 = endFrame < 0 ? total : std::clamp(endFrame, s0, total);
    const int32_t n = s1 - s0;
    if (n <= 0) return -120.0;

    auto kwL = makeKWeight(sr);
    auto kwR = makeKWeight(sr);
    std::vector<double> powBuf(static_cast<size_t>(n), 0.0);
    for (int32_t i = 0; i < n; ++i) {
        const size_t idx = static_cast<size_t>(s0 + i) * 2u;
        const double l = kwL[1].process(kwL[0].process(static_cast<double>(stereo[idx])));
        const double r = kwR[1].process(kwR[0].process(static_cast<double>(stereo[idx + 1u])));
        powBuf[static_cast<size_t>(i)] = l * l + r * r;
    }

    const int32_t blockLen = std::max<int32_t>(1, static_cast<int32_t>(std::llround(0.4 * sr)));
    const int32_t stepLen = std::max<int32_t>(1, static_cast<int32_t>(std::llround(0.1 * sr)));
    if (n < blockLen) {
        double sum = 0.0;
        for (double v : powBuf) sum += v;
        return -0.691 + 10.0 * std::log10(std::max(1e-12, sum / static_cast<double>(n)));
    }

    std::vector<double> blockPow;
    for (int32_t pos = 0; pos + blockLen <= n; pos += stepLen) {
        double sum = 0.0;
        for (int32_t j = 0; j < blockLen; ++j) sum += powBuf[static_cast<size_t>(pos + j)];
        const double mean = sum / static_cast<double>(blockLen);
        const double lufs = -0.691 + 10.0 * std::log10(std::max(1e-12, mean));
        if (lufs > -70.0) blockPow.push_back(mean);
    }
    if (blockPow.empty()) return -120.0;

    double avg1 = 0.0;
    for (double v : blockPow) avg1 += v;
    avg1 /= static_cast<double>(blockPow.size());
    const double relThresh = avg1 * std::pow(10.0, -10.0 / 10.0);

    double avg2 = 0.0;
    size_t count2 = 0;
    for (double v : blockPow) {
        if (v >= relThresh) {
            avg2 += v;
            ++count2;
        }
    }
    if (count2 == 0) return -120.0;
    return -0.691 + 10.0 * std::log10(std::max(1e-12, avg2 / static_cast<double>(count2)));
}

inline void normalizeToLufs(std::vector<float>& stereo, double sr, double targetLufs = -23.0) {
    const double cur = integratedLufs(stereo, sr);
    if (cur <= -100.0) return;
    const float gain = static_cast<float>(std::pow(10.0, (targetLufs - cur) / 20.0));
    for (float& v : stereo) v *= gain;
}

inline double windowRms(
    const std::vector<float>& stereo, int32_t startFrame, int32_t lenFrames, int32_t ch = -1) noexcept {
    const int32_t total = static_cast<int32_t>(stereo.size() / 2);
    const int32_t s0 = std::clamp(startFrame, 0, total);
    const int32_t s1 = std::clamp(startFrame + lenFrames, s0, total);
    if (s1 <= s0) return 0.0;
    double sum = 0.0;
    int32_t count = 0;
    for (int32_t i = s0; i < s1; ++i) {
        if (ch < 0 || ch == 0) {
            const double v = static_cast<double>(stereo[static_cast<size_t>(i) * 2u]);
            sum += v * v;
            ++count;
        }
        if (ch < 0 || ch == 1) {
            const double v = static_cast<double>(stereo[static_cast<size_t>(i) * 2u + 1u]);
            sum += v * v;
            ++count;
        }
    }
    return count > 0 ? std::sqrt(sum / static_cast<double>(count)) : 0.0;
}

inline double rmsDb(double rms) noexcept {
    return 20.0 * std::log10(std::max(1e-12, rms));
}

inline float peakAbsError(
    const std::vector<float>& a, const std::vector<float>& b, int32_t startFrame, int32_t endFrame) noexcept {
    const int32_t total = static_cast<int32_t>(std::min(a.size(), b.size()) / 2);
    const int32_t s0 = std::clamp(startFrame, 0, total);
    const int32_t s1 = std::clamp(endFrame, s0, total);
    float worst = 0.0f;
    for (int32_t i = s0; i < s1; ++i) {
        const size_t idx = static_cast<size_t>(i) * 2u;
        worst = std::max(worst, std::abs(a[idx] - b[idx]));
        worst = std::max(worst, std::abs(a[idx + 1u] - b[idx + 1u]));
    }
    return worst;
}

inline float maxSampleStep(const std::vector<float>& stereo, int32_t startFrame, int32_t endFrame) noexcept {
    const int32_t total = static_cast<int32_t>(stereo.size() / 2);
    const int32_t s0 = std::clamp(startFrame, 1, total);
    const int32_t s1 = std::clamp(endFrame, s0, total);
    float worst = 0.0f;
    for (int32_t i = s0; i < s1; ++i) {
        const size_t cur = static_cast<size_t>(i) * 2u;
        const size_t prev = static_cast<size_t>(i - 1) * 2u;
        worst = std::max(worst, std::abs(stereo[cur] - stereo[prev]));
        worst = std::max(worst, std::abs(stereo[cur + 1u] - stereo[prev + 1u]));
    }
    return worst;
}

inline double goertzelAmp(const std::vector<float>& stereo, double sr, int32_t startFrame, int32_t lenFrames, double hz,
    int32_t ch = 0, bool hann = true) noexcept {
    const int32_t total = static_cast<int32_t>(stereo.size() / 2);
    const int32_t s0 = std::clamp(startFrame, 0, total);
    const int32_t n = std::min(lenFrames, total - s0);
    if (n <= 0) return 0.0;
    double re = 0.0, im = 0.0, wSum = 0.0;
    const double step = nota::math::tau<double> * hz / sr;
    for (int32_t i = 0; i < n; ++i) {
        const double w =
            hann ? (0.5 - 0.5 * std::cos(nota::math::tau<double> * static_cast<double>(i) / static_cast<double>(n)))
                 : 1.0;
        const double x = static_cast<double>(stereo[static_cast<size_t>(s0 + i) * 2u + static_cast<size_t>(ch)]) * w;
        const double ph = step * static_cast<double>(i);
        re += x * std::cos(ph);
        im += x * std::sin(ph);
        wSum += w;
    }
    return wSum > 0.0 ? (2.0 * std::hypot(re, im) / wSum) : 0.0;
}

// Parabolic interpolated peak frequency (Hz) and amplitude in [minHz, maxHz] using Hann-windowed DFT.
struct PeakEstimate {
    double freqHz = 0.0;
    double amp = 0.0;
};

inline PeakEstimate dominantPeakInBand(const std::vector<float>& stereo, double sr, int32_t startFrame,
    int32_t lenFrames, double minHz, double maxHz, int32_t ch = 0) {
    const int32_t total = static_cast<int32_t>(stereo.size() / 2);
    const int32_t s0 = std::clamp(startFrame, 0, total);
    const int32_t n = std::min(lenFrames, total - s0);
    if (n < 16) return {};

    // Coarse grid at 1 bin resolution (df = sr / n)
    const double df = sr / static_cast<double>(n);
    const int32_t kLo = std::max<int32_t>(1, static_cast<int32_t>(std::floor(minHz / df)));
    const int32_t kHi = std::min<int32_t>(n / 2 - 1, static_cast<int32_t>(std::ceil(maxHz / df)));
    if (kHi <= kLo) return {};

    double bestAmp = -1.0;
    int32_t bestK = kLo;
    std::vector<double> amps(static_cast<size_t>(kHi - kLo + 1), 0.0);
    for (int32_t k = kLo; k <= kHi; ++k) {
        const double a = goertzelAmp(stereo, sr, s0, n, static_cast<double>(k) * df, ch, true);
        amps[static_cast<size_t>(k - kLo)] = a;
        if (a > bestAmp) {
            bestAmp = a;
            bestK = k;
        }
    }
    double delta = 0.0;
    if (bestK > kLo && bestK < kHi) {
        const double y0 = std::log(std::max(1e-12, amps[static_cast<size_t>(bestK - 1 - kLo)]));
        const double y1 = std::log(std::max(1e-12, amps[static_cast<size_t>(bestK - kLo)]));
        const double y2 = std::log(std::max(1e-12, amps[static_cast<size_t>(bestK + 1 - kLo)]));
        const double denom = y0 - 2.0 * y1 + y2;
        if (std::abs(denom) > 1e-12) delta = std::clamp(0.5 * (y0 - y2) / denom, -0.5, 0.5);
    }
    const double freq = (static_cast<double>(bestK) + delta) * df;
    return {freq, goertzelAmp(stereo, sr, s0, n, freq, ch, true)};
}

// 1/3-octave band levels in dB from 100 Hz to 10 kHz (21 bands).
inline std::vector<double> thirdOctaveLevelsDb(
    const std::vector<float>& stereo, double sr, int32_t startFrame, int32_t lenFrames) {
    constexpr int32_t kBands = 21; // 100 * 2^(i/3) -> 100 Hz .. 10079 Hz
    const int32_t total = static_cast<int32_t>(stereo.size() / 2);
    const int32_t s0 = std::clamp(startFrame, 0, total);
    const int32_t n = std::min(lenFrames, total - s0);
    std::vector<double> out(kBands, -120.0);
    if (n < 64) return out;
    // Use 4096-point Hann FFT averaged over overlapping hops across [s0, s0 + n)
    constexpr int32_t kFft = 4096;
    constexpr int32_t kHop = 2048;
    nota::math::RealFft fft;
    fft.resize(kFft);
    std::vector<float> win(kFft, 0.0f);
    for (int32_t i = 0; i < kFft; ++i) {
        win[static_cast<size_t>(i)] = static_cast<float>(
            0.5 - 0.5 * std::cos(nota::math::tau<double> * static_cast<double>(i) / static_cast<double>(kFft)));
    }
    std::vector<float> buf(kFft, 0.0f);
    std::vector<std::complex<float>> spec(kFft / 2);
    std::vector<double> bandPow(kBands, 0.0);
    int32_t hops = 0;
    const double binHz = sr / static_cast<double>(kFft);
    const double halfBandRatio = std::pow(2.0, 1.0 / 6.0);
    for (int32_t pos = s0; pos + kFft <= s0 + n; pos += kHop) {
        for (int32_t ch = 0; ch < 2; ++ch) {
            for (int32_t i = 0; i < kFft; ++i) {
                buf[static_cast<size_t>(i)] =
                    stereo[static_cast<size_t>(pos + i) * 2u + static_cast<size_t>(ch)] * win[static_cast<size_t>(i)];
            }
            fft.forwardPacked(buf.data(), spec.data());
            for (int32_t b = 0; b < kBands; ++b) {
                const double fc = 100.0 * std::pow(2.0, static_cast<double>(b) / 3.0);
                const int32_t k0 = std::max<int32_t>(1, static_cast<int32_t>(std::ceil((fc / halfBandRatio) / binHz)));
                const int32_t k1 =
                    std::min<int32_t>(kFft / 2 - 1, static_cast<int32_t>(std::floor((fc * halfBandRatio) / binHz)));
                for (int32_t k = k0; k <= k1; ++k)
                    bandPow[static_cast<size_t>(b)] += static_cast<double>(std::norm(spec[static_cast<size_t>(k)]));
            }
        }
        ++hops;
    }
    if (hops > 0) {
        for (int32_t b = 0; b < kBands; ++b) {
            out[static_cast<size_t>(b)] =
                10.0 * std::log10(std::max(1e-18, bandPow[static_cast<size_t>(b)] / static_cast<double>(hops * 2)));
        }
    }
    return out;
}

// --- Deterministic stereo fixture generators ---

inline StereoPair makeSinePair(double sr, double sec, double fA = 220.0, double fB = 440.0, float amp = 0.24f) {
    const int32_t frames = static_cast<int32_t>(std::llround(sr * sec));
    StereoPair p{std::vector<float>(static_cast<size_t>(frames) * 2u),
        std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
    for (int32_t i = 0; i < frames; ++i) {
        const double t = static_cast<double>(i) / sr;
        const float sa = amp * static_cast<float>(std::sin(nota::math::tau<double> * fA * t));
        const float sb = amp * static_cast<float>(std::sin(nota::math::tau<double> * fB * t));
        p.a[static_cast<size_t>(i) * 2u] = p.a[static_cast<size_t>(i) * 2u + 1u] = sa;
        p.b[static_cast<size_t>(i) * 2u] = p.b[static_cast<size_t>(i) * 2u + 1u] = sb;
    }
    return p;
}

inline StereoPair makeDelayedStereoPair(double sr, double sec, double fA = 220.0, double fB = 440.0,
    int32_t delaySamples = 37, bool opposeB = false, float amp = 0.24f) {
    const int32_t frames = static_cast<int32_t>(std::llround(sr * sec));
    StereoPair p{std::vector<float>(static_cast<size_t>(frames) * 2u),
        std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
    for (int32_t i = 0; i < frames; ++i) {
        const double tL = static_cast<double>(i) / sr;
        const double tR = static_cast<double>(i - delaySamples) / sr;
        const float aL = amp * static_cast<float>(std::sin(nota::math::tau<double> * fA * tL) +
                                                  0.35 * std::sin(nota::math::tau<double> * fA * 2.0 * tL));
        const float aR = amp * static_cast<float>(std::sin(nota::math::tau<double> * fA * tR) +
                                                  0.35 * std::sin(nota::math::tau<double> * fA * 2.0 * tR));
        const float sign = opposeB ? -1.0f : 1.0f;
        const float bL = sign * amp *
                         static_cast<float>(std::sin(nota::math::tau<double> * fB * tL) +
                                            0.35 * std::sin(nota::math::tau<double> * fB * 2.0 * tL));
        const float bR = sign * amp *
                         static_cast<float>(std::sin(nota::math::tau<double> * fB * tR) +
                                            0.35 * std::sin(nota::math::tau<double> * fB * 2.0 * tR));
        p.a[static_cast<size_t>(i) * 2u] = aL;
        p.a[static_cast<size_t>(i) * 2u + 1u] = aR;
        p.b[static_cast<size_t>(i) * 2u] = bL;
        p.b[static_cast<size_t>(i) * 2u + 1u] = bR;
    }
    return p;
}

inline StereoPair makeVowelPair(double sr, double sec, double f0 = 130.0, double f1A = 400.0, double f2A = 900.0,
    double f1B = 350.0, double f2B = 2200.0) {
    const int32_t frames = static_cast<int32_t>(std::llround(sr * sec));
    StereoPair p{std::vector<float>(static_cast<size_t>(frames) * 2u),
        std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
    for (int32_t i = 0; i < frames; ++i) {
        const double t = static_cast<double>(i) / sr;
        double sa = 0.0, sb = 0.0;
        for (int h = 1; h <= 24; ++h) {
            const double hz = f0 * static_cast<double>(h);
            if (hz >= 0.45 * sr) break;
            const double ph = nota::math::tau<double> * hz * t;
            const double s = std::sin(ph);
            const double gA =
                1.0 / (1.0 + std::pow((hz - f1A) / 140.0, 2.0)) + 1.0 / (1.0 + std::pow((hz - f2A) / 180.0, 2.0));
            const double gB =
                1.0 / (1.0 + std::pow((hz - f1B) / 140.0, 2.0)) + 1.0 / (1.0 + std::pow((hz - f2B) / 180.0, 2.0));
            sa += 0.06 * gA * s;
            sb += 0.06 * gB * s;
        }
        p.a[static_cast<size_t>(i) * 2u] = p.a[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(sa);
        p.b[static_cast<size_t>(i) * 2u] = p.b[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(sb);
    }
    return p;
}

inline StereoPair makeMelodySynthPair(double sr, double sec = 4.0) {
    const int32_t frames = static_cast<int32_t>(std::llround(sr * sec));
    StereoPair p{std::vector<float>(static_cast<size_t>(frames) * 2u),
        std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
    constexpr std::array<double, 8> notes{220.0, 261.63, 293.66, 329.63, 392.0, 329.63, 293.66, 246.94};
    double phaseA = 0.0;
    for (int32_t i = 0; i < frames; ++i) {
        const double t = static_cast<double>(i) / sr;
        const size_t nIdx = static_cast<size_t>(t * 2.0) % notes.size();
        const double notePos = std::fmod(t * 2.0, 1.0);
        const double envA = std::min(1.0, notePos / 0.04) * std::exp(-1.5 * notePos);
        phaseA += nota::math::tau<double> * notes[nIdx] / sr;
        double sa = 0.0;
        for (int h = 1; h <= 6; ++h) sa += (1.0 / static_cast<double>(h)) * std::sin(phaseA * static_cast<double>(h));
        sa *= 0.25 * envA;

        // Steady warm synth chord (A3 + E4 + C#5)
        double sb = 0.0;
        for (double f : {110.0, 164.81, 220.0, 277.18, 329.63}) {
            sb += 0.08 * std::sin(nota::math::tau<double> * f * t) +
                  0.03 * std::sin(nota::math::tau<double> * 2.0 * f * t);
        }
        p.a[static_cast<size_t>(i) * 2u] = static_cast<float>(sa);
        p.a[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(sa);
        p.b[static_cast<size_t>(i) * 2u] = static_cast<float>(sb);
        p.b[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(sb);
    }
    normalizeToLufs(p.a, sr, -23.0);
    normalizeToLufs(p.b, sr, -23.0);
    return p;
}

inline StereoPair makeVowelPadPair(double sr, double sec = 4.0) {
    const int32_t frames = static_cast<int32_t>(std::llround(sr * sec));
    StereoPair p{std::vector<float>(static_cast<size_t>(frames) * 2u),
        std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
    for (int32_t i = 0; i < frames; ++i) {
        const double t = static_cast<double>(i) / sr;
        const double cyc = std::fmod(t * 2.0, 1.0);
        const double f1 = cyc < 0.5 ? 400.0 : 650.0;
        const double f2 = cyc < 0.5 ? 900.0 : 1850.0;
        const double sylEnv = std::sin(nota::math::pi<double> * std::min(1.0, cyc * 1.15));
        double sa = 0.0;
        for (int h = 1; h <= 20; ++h) {
            const double hz = 140.0 * static_cast<double>(h);
            const double g =
                1.0 / (1.0 + std::pow((hz - f1) / 140.0, 2.0)) + 1.0 / (1.0 + std::pow((hz - f2) / 180.0, 2.0));
            sa += 0.05 * g * std::sin(nota::math::tau<double> * hz * t);
        }
        sa *= std::max(0.15, sylEnv);
        double sb = 0.0;
        for (double f : {196.0, 246.94, 293.66, 392.0, 587.33}) {
            sb += 0.07 * std::sin(nota::math::tau<double> * f * t + 0.3 * std::sin(2.0 * t));
        }
        p.a[static_cast<size_t>(i) * 2u] = p.a[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(sa);
        p.b[static_cast<size_t>(i) * 2u] = p.b[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(sb);
    }
    normalizeToLufs(p.a, sr, -23.0);
    normalizeToLufs(p.b, sr, -23.0);
    return p;
}

inline StereoPair makeImpactPadPair(double sr, double sec = 4.0) {
    const int32_t frames = static_cast<int32_t>(std::llround(sr * sec));
    StereoPair p{std::vector<float>(static_cast<size_t>(frames) * 2u),
        std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
    uint32_t rng = 0x13579BDFu;
    for (int32_t i = 0; i < frames; ++i) {
        const double t = static_cast<double>(i) / sr;
        const double hitT = std::fmod(t, 0.5); // 120 BPM (500 ms)
        double env = 0.0;
        if (hitT < 0.010) {
            env = hitT / 0.010;
        } else {
            env = std::exp(-(hitT - 0.010) / 0.032); // ~80 ms decay
        }
        const float noise = randUni(rng);
        const double tone = std::sin(nota::math::tau<double> * (140.0 + 180.0 * std::exp(-hitT / 0.015)) * hitT);
        const float sa = static_cast<float>((0.55 * tone + 0.45 * static_cast<double>(noise)) * env);

        double sb = 0.0;
        for (double f : {196.0, 293.66, 392.0, 493.88, 587.33, 783.99, 1174.66}) {
            sb += 0.06 * std::sin(nota::math::tau<double> * f * t);
        }
        p.a[static_cast<size_t>(i) * 2u] = p.a[static_cast<size_t>(i) * 2u + 1u] = sa;
        p.b[static_cast<size_t>(i) * 2u] = p.b[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(sb);
    }
    normalizeToLufs(p.a, sr, -23.0);
    normalizeToLufs(p.b, sr, -23.0);
    return p;
}

inline StereoPair makeBroadbandPair(double sr, double sec = 3.0) {
    const int32_t frames = static_cast<int32_t>(std::llround(sr * sec));
    StereoPair p{std::vector<float>(static_cast<size_t>(frames) * 2u),
        std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
    uint32_t rngA = 0x2468ACE1u, rngB = 0xCAFEBABEu;
    float lpAL = 0.0f, lpAR = 0.0f, lpBL = 0.0f, lpBR = 0.0f;
    for (int32_t i = 0; i < frames; ++i) {
        const float wAL = randUni(rngA), wAR = randUni(rngA);
        const float wBL = randUni(rngB), wBR = randUni(rngB);
        lpAL = 0.85f * lpAL + 0.15f * wAL;
        lpAR = 0.85f * lpAR + 0.15f * wAR;
        lpBL = 0.72f * lpBL + 0.28f * wBL;
        lpBR = 0.72f * lpBR + 0.28f * wBR;
        p.a[static_cast<size_t>(i) * 2u] = 0.35f * lpAL + 0.12f * wAL;
        p.a[static_cast<size_t>(i) * 2u + 1u] = 0.35f * lpAR + 0.12f * wAR;
        p.b[static_cast<size_t>(i) * 2u] = 0.30f * lpBL + 0.15f * wBL;
        p.b[static_cast<size_t>(i) * 2u + 1u] = 0.30f * lpBR + 0.15f * wBR;
    }
    normalizeToLufs(p.a, sr, -23.0);
    normalizeToLufs(p.b, sr, -23.0);
    return p;
}

// SC-017: 200 ms identifiable bright burst at t = [0.2, 0.4] s in B among low sustained tones,
// then A queries with matching bright burst 2.0 s later (at t = [2.2, 2.4] s) and after expiry (> 2.5 s later, t = [3.1, 3.3] s).
inline StereoPair makeBrightBurstPair(double sr, double sec = 3.6) {
    const int32_t frames = static_cast<int32_t>(std::llround(sr * sec));
    StereoPair p{std::vector<float>(static_cast<size_t>(frames) * 2u),
        std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
    for (int32_t i = 0; i < frames; ++i) {
        const double t = static_cast<double>(i) / sr;
        const bool inB = (t >= 0.20 && t < 0.40);
        const bool inQuery1 = (t >= 2.20 && t < 2.40);
        const bool inQuery2 = (t >= 3.10 && t < 3.30);
        const double low = 0.22 * std::sin(nota::math::tau<double> * 120.0 * t);
        const double bright = 0.18 * (std::sin(nota::math::tau<double> * 4200.0 * t) +
                                         0.8 * std::sin(nota::math::tau<double> * 5600.0 * t) +
                                         0.6 * std::sin(nota::math::tau<double> * 7100.0 * t));
        const float sa = static_cast<float>((inQuery1 || inQuery2) ? bright : low);
        const float sb = static_cast<float>(inB ? bright : low);
        p.a[static_cast<size_t>(i) * 2u] = p.a[static_cast<size_t>(i) * 2u + 1u] = sa;
        p.b[static_cast<size_t>(i) * 2u] = p.b[static_cast<size_t>(i) * 2u + 1u] = sb;
    }
    return p;
}

inline StereoPair makeSteppedHarmonicPair(double sr, double sec = 2.0, bool withHeld1k = false) {
    const int32_t frames = static_cast<int32_t>(std::llround(sr * sec));
    StereoPair p{std::vector<float>(static_cast<size_t>(frames) * 2u),
        std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
    for (int32_t i = 0; i < frames; ++i) {
        const double t = static_cast<double>(i) / sr;
        const double f = t < 1.0 ? 225.0 : 750.0;
        double s = 0.22 * std::sin(nota::math::tau<double> * f * t);
        if (withHeld1k) s += 0.18 * std::sin(nota::math::tau<double> * 1000.0 * t);
        p.a[static_cast<size_t>(i) * 2u] = p.a[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(s);
        p.b[static_cast<size_t>(i) * 2u] = p.b[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(s);
    }
    return p;
}

inline StereoPair makeFormantStackPair(double sr, double sec = 2.0, double f0 = 100.0, double peakHz = 800.0) {
    const int32_t frames = static_cast<int32_t>(std::llround(sr * sec));
    StereoPair p{std::vector<float>(static_cast<size_t>(frames) * 2u),
        std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
    for (int32_t i = 0; i < frames; ++i) {
        const double t = static_cast<double>(i) / sr;
        double s = 0.0;
        for (int h = 1; h <= 36; ++h) {
            const double hz = f0 * static_cast<double>(h);
            const double env = 0.15 + 1.0 / (1.0 + std::pow((hz - peakHz) / 160.0, 2.0));
            s += 0.045 * env * std::sin(nota::math::tau<double> * hz * t);
        }
        p.a[static_cast<size_t>(i) * 2u] = p.a[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(s);
        p.b[static_cast<size_t>(i) * 2u] = p.b[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(s);
    }
    return p;
}

inline StereoPair makeDetunedStackPair(double sr, double sec = 1.5) {
    const int32_t frames = static_cast<int32_t>(std::llround(sr * sec));
    StereoPair p{std::vector<float>(static_cast<size_t>(frames) * 2u),
        std::vector<float>(static_cast<size_t>(frames) * 2u), frames, sr};
    for (int32_t i = 0; i < frames; ++i) {
        const double t = static_cast<double>(i) / sr;
        double sa = 0.0, sb = 0.0;
        for (int h = 1; h <= 20; ++h) {
            const double hzA = 137.3 * static_cast<double>(h);
            const double hzB = 191.7 * static_cast<double>(h);
            const double envA = 0.15 + 1.0 / (1.0 + std::pow((hzA - 850.0) / 180.0, 2.0));
            const double envB = 0.15 + 1.0 / (1.0 + std::pow((hzB - 2100.0) / 220.0, 2.0));
            sa += 0.05 * envA * std::sin(nota::math::tau<double> * hzA * t + 0.4 * static_cast<double>(h));
            sb += 0.05 * envB * std::sin(nota::math::tau<double> * hzB * t + 1.1 * static_cast<double>(h));
        }
        p.a[static_cast<size_t>(i) * 2u] = p.a[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(sa);
        p.b[static_cast<size_t>(i) * 2u] = p.b[static_cast<size_t>(i) * 2u + 1u] = static_cast<float>(sb);
    }
    return p;
}

inline double medianOf(std::vector<double> vals) {
    if (vals.empty()) return 0.0;
    std::sort(vals.begin(), vals.end());
    const size_t n = vals.size();
    return (n & 1u) ? vals[n / 2] : 0.5 * (vals[n / 2 - 1] + vals[n / 2]);
}

// SC-018: median RMS contrast (dB) of 0-12 ms vs 60-120 ms per hit after warm-up.
inline double attackBodyContrastDb(const std::vector<float>& stereo, double sr, double hitPeriodSec = 0.5,
    double firstHitSec = 1.0, int32_t numHits = 5) {
    const int32_t atkLen = static_cast<int32_t>(std::llround(0.012 * sr));
    const int32_t bodyOff = static_cast<int32_t>(std::llround(0.060 * sr));
    const int32_t bodyLen = static_cast<int32_t>(std::llround(0.060 * sr));
    std::vector<double> contrasts;
    for (int32_t h = 0; h < numHits; ++h) {
        const int32_t t0 =
            static_cast<int32_t>(std::llround((firstHitSec + static_cast<double>(h) * hitPeriodSec) * sr));
        const double atk = windowRms(stereo, t0, atkLen);
        const double body = windowRms(stereo, t0 + bodyOff, bodyLen);
        contrasts.push_back(rmsDb(atk) - rmsDb(body));
    }
    return medianOf(std::move(contrasts));
}

// Drive Fusion device across stereo pair with optional latency compensation + flush and per-block callback.
inline std::vector<float> renderDevice(nota::dsp::Device& dev, const StereoPair& pair, int32_t block = 256,
    bool compensateLatency = true, bool hasAux = true, double bpm = 120.0, bool transportPlaying = true,
    const std::function<void(int32_t samplePos)>& beforeBlock = nullptr) {
    const int32_t lat = compensateLatency ? dev.latencySamples() : 0;
    const int32_t totalIn = pair.frames;
    const int32_t totalRun = totalIn + lat;
    const double spb = pair.sr * 60.0 / bpm;

    std::vector<float> rawOut(static_cast<size_t>(totalRun) * 2u, 0.0f);
    std::vector<float> blkA(static_cast<size_t>(block) * 2u, 0.0f);
    std::vector<float> blkB(static_cast<size_t>(block) * 2u, 0.0f);

    for (int32_t pos = 0; pos < totalRun; pos += block) {
        const int32_t n = std::min(block, totalRun - pos);
        if (beforeBlock) beforeBlock(pos);
        for (int32_t i = 0; i < n; ++i) {
            const int32_t src = pos + i;
            if (src < totalIn) {
                blkA[static_cast<size_t>(i) * 2u] = pair.a[static_cast<size_t>(src) * 2u];
                blkA[static_cast<size_t>(i) * 2u + 1u] = pair.a[static_cast<size_t>(src) * 2u + 1u];
                blkB[static_cast<size_t>(i) * 2u] = pair.b[static_cast<size_t>(src) * 2u];
                blkB[static_cast<size_t>(i) * 2u + 1u] = pair.b[static_cast<size_t>(src) * 2u + 1u];
            } else {
                blkA[static_cast<size_t>(i) * 2u] = blkA[static_cast<size_t>(i) * 2u + 1u] = 0.0f;
                blkB[static_cast<size_t>(i) * 2u] = blkB[static_cast<size_t>(i) * 2u + 1u] = 0.0f;
            }
        }
        dev.setTransport(static_cast<double>(pos) / spb, spb, transportPlaying);
        if (hasAux) {
            dev.setSidechainSourceTrackId(1);
            dev.setSidechain(blkB.data(), n);
        } else {
            dev.setSidechainSourceTrackId(-1);
            dev.setSidechain(nullptr, 0);
        }
        dev.process(blkA.data(), n);
        for (int32_t i = 0; i < n; ++i) {
            rawOut[static_cast<size_t>(pos + i) * 2u] = blkA[static_cast<size_t>(i) * 2u];
            rawOut[static_cast<size_t>(pos + i) * 2u + 1u] = blkA[static_cast<size_t>(i) * 2u + 1u];
        }
    }

    if (!compensateLatency || lat == 0) return rawOut;
    std::vector<float> aligned(static_cast<size_t>(totalIn) * 2u, 0.0f);
    std::copy(rawOut.begin() + static_cast<std::ptrdiff_t>(lat * 2), rawOut.end(), aligned.begin());
    return aligned;
}

} // namespace nota::test::fusion_probes

namespace nota::devices::fusion {

// Test-only white-box stage probe (friend of FusionMorphDsp, compiled only into catch2_test_devices_fusion).
struct FusionStageProbe {
    static void hilbertQuadrature(double internalRate, double freqHz, double& phaseDiffDeg, double& magRatio) {
        FusionMorphPath::AllpassHilbert h{};
        h.reset();
        const int32_t settle = static_cast<int32_t>(std::llround(internalRate * 0.25));
        const int32_t meas = static_cast<int32_t>(std::llround(internalRate * 0.25));
        std::complex<double> accR{0.0, 0.0}, accI{0.0, 0.0};
        const double step = nota::math::tau<double> * freqHz / internalRate;
        for (int32_t i = 0; i < settle + meas; ++i) {
            const double ph = step * static_cast<double>(i);
            const float x = static_cast<float>(std::cos(ph));
            float r = 0.0f, im = 0.0f;
            h.process(x, r, im);
            if (i >= settle) {
                const std::complex<double> e = std::polar(1.0, -ph);
                accR += static_cast<double>(r) * e;
                accI += static_cast<double>(im) * e;
            }
        }
        const double deg = std::arg(accI * std::conj(accR)) * 180.0 / nota::math::pi<double>;
        phaseDiffDeg = std::abs(deg);
        magRatio = std::abs(accI) / std::max(1e-12, std::abs(accR));
    }

    static double hilbertSsbRejectionDb(double internalRate, double f1, double f2) {
        FusionMorphPath::AllpassHilbert hA{}, hB{};
        hA.reset();
        hB.reset();
        const int32_t settle = static_cast<int32_t>(std::llround(internalRate * 0.25));
        const int32_t meas = static_cast<int32_t>(std::llround(internalRate * 0.25));
        std::complex<double> sumAcc{0.0, 0.0}, diffAcc{0.0, 0.0};
        const double w1 = nota::math::tau<double> * f1 / internalRate;
        const double w2 = nota::math::tau<double> * f2 / internalRate;
        const double wSum = nota::math::tau<double> * (f1 + f2) / internalRate;
        const double wDiff = nota::math::tau<double> * std::abs(f2 - f1) / internalRate;
        for (int32_t i = 0; i < settle + meas; ++i) {
            const float xA = static_cast<float>(std::cos(w1 * static_cast<double>(i)));
            const float xB = static_cast<float>(std::cos(w2 * static_cast<double>(i)));
            float rA = 0.0f, iA = 0.0f, rB = 0.0f, iB = 0.0f;
            hA.process(xA, rA, iA);
            hB.process(xB, rB, iB);
            const double y = static_cast<double>(rA * rB - iA * iB);
            if (i >= settle) {
                sumAcc += y * std::polar(1.0, -wSum * static_cast<double>(i));
                diffAcc += y * std::polar(1.0, -wDiff * static_cast<double>(i));
            }
        }
        return 20.0 * std::log10(std::max(1e-12, std::abs(sumAcc)) / std::max(1e-12, std::abs(diffAcc)));
    }

    struct MosaicProbeResult {
        int32_t validDescriptorsAt2s = 0;
        uint64_t winningRecordSampleAt2s = 0;
        double brightEnergyAt2s = 0.0;
        double lowEnergyAt2s = 0.0;
        bool matchedBurstAt2s = false;
        bool expiredAfter2_5s = false;
        bool coldStartFinite = true;
    };

    static MosaicProbeResult probeMosaicHistory(
        double sr, const std::vector<float>& inA, const std::vector<float>& inB) {
        FusionMorphDsp dsp;
        dsp.prepare(sr);
        MorphControls ctl{};
        ctl.algo = AlgoMosaic;
        ctl.res = 1;
        ctl.morph = 0.5f;
        ctl.direction = 0.0f;
        ctl.detail = (0.080f - 0.020f) / 0.160f; // 80 ms grain
        ctl.gamma = 0.0f;                        // Inertia = 0

        const size_t totalFrames = std::min(inA.size(), inB.size()) / 2u;
        const size_t t2s = static_cast<size_t>(std::llround(sr * 2.28));  // middle of 2.2..2.4s query
        const size_t tExp = static_cast<size_t>(std::llround(sr * 3.18)); // middle of 3.1..3.3s expired query
        const uint64_t burstLo = static_cast<uint64_t>(std::llround(sr * 0.16));
        const uint64_t burstHi = static_cast<uint64_t>(std::llround(sr * 0.44));

        std::vector<float> outU(totalFrames * 2u, 0.0f);
        MosaicProbeResult res{};
        bool checked2s = false;
        bool checkedExp = false;

        for (size_t i = 0; i < totalFrames; ++i) {
            float uL = 0.0f, uR = 0.0f, vL = 0.0f, vR = 0.0f;
            dsp.processSample(inA[2u * i], inA[2u * i + 1u], inB[2u * i], inB[2u * i + 1u], ctl, uL, uR, vL, vR);
            if (!std::isfinite(uL) || !std::isfinite(uR) || !std::isfinite(vL) || !std::isfinite(vR)) {
                res.coldStartFinite = false;
            }
            outU[2u * i] = uL;
            outU[2u * i + 1u] = uR;

            const auto& path = dsp.paths_[static_cast<size_t>(dsp.activeIdx_)];
            const auto& st = path.mosaicState_[0];
            if (!checked2s && i == t2s) {
                checked2s = true;
                for (const auto& g : st.grains) {
                    if (g.valid) ++res.validDescriptorsAt2s;
                }
                const auto& h = st.heads[static_cast<size_t>(st.activeHead)];
                res.winningRecordSampleAt2s = h.active ? h.recordSample : 0u;
                res.matchedBurstAt2s = h.active && h.recordSample >= burstLo && h.recordSample <= burstHi;
            }
            if (!checkedExp && i == tExp) {
                checkedExp = true;
                const auto& h = st.heads[static_cast<size_t>(st.activeHead)];
                res.expiredAfter2_5s = !(h.active && h.recordSample >= burstLo && h.recordSample <= burstHi);
            }
        }
        // Measure bright (4.2/5.6/7.1 kHz) vs low (120 Hz) recovered energy during the 2.2..2.4s query window
        const int32_t qStart = static_cast<int32_t>(std::llround(sr * 2.24));
        const int32_t qLen = static_cast<int32_t>(std::llround(sr * 0.12));
        res.brightEnergyAt2s = nota::test::fusion_probes::goertzelAmp(outU, sr, qStart, qLen, 4200.0) +
                               nota::test::fusion_probes::goertzelAmp(outU, sr, qStart, qLen, 5600.0) +
                               nota::test::fusion_probes::goertzelAmp(outU, sr, qStart, qLen, 7100.0);
        res.lowEnergyAt2s = nota::test::fusion_probes::goertzelAmp(outU, sr, qStart, qLen, 120.0);
        return res;
    }

    struct FractureGridProbeResult {
        int32_t eventsDir0 = 0;
        int32_t eventsDir1 = 0;
        int32_t eventsWhileStopped = 0;
    };

    static FractureGridProbeResult probeFractureGrid(double sr, double bpm, double playSec, double stopSec) {
        FusionMorphDsp dsp;
        dsp.prepare(sr);
        MorphControls ctl{};
        ctl.algo = AlgoFracture;
        ctl.res = 1;
        ctl.morph = 0.5f;
        ctl.detail = 0.5f;
        ctl.gamma = 0.5f;
        ctl.samplesPerBeat = sr * 60.0 / bpm;

        const int32_t playFrames = static_cast<int32_t>(std::llround(sr * playSec));
        const int32_t stopFrames = static_cast<int32_t>(std::llround(sr * stopSec));
        FractureGridProbeResult res{};

        auto runStep = [&](int32_t i, bool playing, double beat) {
            ctl.transportPlaying = playing;
            ctl.beatPos = beat;
            const double t = static_cast<double>(i) / sr;
            const float sa = 0.2f * static_cast<float>(std::sin(nota::math::tau<double> * 220.0 * t));
            const float sb = 0.2f * static_cast<float>(std::sin(nota::math::tau<double> * 330.0 * t));
            float uL = 0.0f, uR = 0.0f, vL = 0.0f, vR = 0.0f;
            const int32_t prevHops = dsp.paths_[static_cast<size_t>(dsp.activeIdx_)].hopsRun_;
            dsp.processSample(sa, sa, sb, sb, ctl, uL, uR, vL, vR);
            const auto& path = dsp.paths_[static_cast<size_t>(dsp.activeIdx_)];
            if (path.hopsRun_ != prevHops && path.beatPulseThisHop_) {
                if (playing) {
                    ++res.eventsDir0;
                    ++res.eventsDir1;
                } else {
                    ++res.eventsWhileStopped;
                }
            }
        };

        for (int32_t i = 0; i < playFrames; ++i) { runStep(i, true, static_cast<double>(i) / ctl.samplesPerBeat); }
        for (int32_t i = 0; i < stopFrames; ++i) {
            runStep(playFrames + i, false, static_cast<double>(playFrames) / ctl.samplesPerBeat);
        }
        return res;
    }

    struct TransplantProbeResult {
        size_t peaksA = 0;
        size_t peaksB = 0;
        double medianPhaseErrDeg = 180.0;
    };

    static TransplantProbeResult probeTransplantPeaks(
        double sr, const std::vector<float>& inA, const std::vector<float>& inB) {
        FusionMorphDsp dsp;
        dsp.prepare(sr);
        MorphControls ctl{};
        ctl.algo = AlgoTransplant;
        ctl.res = 1;
        ctl.morph = 0.5f;
        ctl.detail = 0.65f;
        ctl.gamma = 0.5f;

        const size_t totalFrames = std::min(inA.size(), inB.size()) / 2u;
        const size_t probeAt = static_cast<size_t>(std::llround(sr * 0.8));
        TransplantProbeResult res{};
        std::vector<double> phaseErrors;

        for (size_t i = 0; i < totalFrames; ++i) {
            float uL = 0.0f, uR = 0.0f, vL = 0.0f, vR = 0.0f;
            const int32_t prevHops = dsp.paths_[static_cast<size_t>(dsp.activeIdx_)].hopsRun_;
            dsp.processSample(inA[2u * i], inA[2u * i + 1u], inB[2u * i], inB[2u * i + 1u], ctl, uL, uR, vL, vR);
            const auto& path = dsp.paths_[static_cast<size_t>(dsp.activeIdx_)];
            if (i >= probeAt && path.hopsRun_ != prevHops && phaseErrors.empty()) {
                res.peaksA = path.frameA_.peakCount;
                res.peaksB = path.frameB_.peakCount;
                // Check relative phase of strong tonal bins in direction 0 (carrier = frameB)
                auto& carrier = const_cast<FusionMorphPath::Frame&>(path.frameB_);
                auto& guide = const_cast<FusionMorphPath::Frame&>(path.frameA_);
                auto& mutablePath = const_cast<FusionMorphPath&>(path);
                mutablePath.synthesizeTransplant(0, carrier, guide, ctl);
                const auto bins = static_cast<size_t>(path.activeWin_ / 2);
                for (size_t p = 0; p < carrier.peakCount; ++p) {
                    const auto& pk = carrier.peaks[p];
                    const auto c = static_cast<size_t>(pk.bin);
                    if (c == 0 || c >= bins) continue;
                    const float peakMag = std::abs(carrier.bins[0][c]);
                    if (peakMag < 1e-4f) continue;
                    const auto srcPeakU = carrier.bins[0][c] / peakMag;
                    const float outPeakMag = std::abs(dsp.shared_.hybrid[0][c]);
                    if (outPeakMag < 1e-6f) continue;
                    const auto outPeakU = dsp.shared_.hybrid[0][c] / outPeakMag;
                    for (size_t k = static_cast<size_t>(pk.left); k < static_cast<size_t>(pk.right); ++k) {
                        if (k == c || carrier.tonality[k] <= 0.3f) continue;
                        const float mC = std::abs(carrier.bins[0][k]);
                        const float mO = std::abs(dsp.shared_.hybrid[0][k]);
                        if (mC < peakMag * 0.25f || mO < 1e-6f) continue; // within 12 dB of peak
                        const auto relSrc = (carrier.bins[0][k] / mC) * std::conj(srcPeakU);
                        const auto relOut = (dsp.shared_.hybrid[0][k] / mO) * std::conj(outPeakU);
                        const double errDeg =
                            std::abs(std::arg(relOut * std::conj(relSrc))) * 180.0 / nota::math::pi<double>;
                        phaseErrors.push_back(errDeg);
                    }
                }
            }
        }
        if (!phaseErrors.empty()) { res.medianPhaseErrDeg = nota::test::fusion_probes::medianOf(phaseErrors); }
        return res;
    }

    struct LatticeProbeResult {
        uint32_t fallbackCount = 0;
        float glide910 = 0.0f;
        float glide1430 = 0.0f;
        float glide2210 = 0.0f;
        float inv910 = 0.0f;
        float inv1430 = 0.0f;
        float inv2210 = 0.0f;
        float carEnv910 = 0.0f;
        float carEnv1430 = 0.0f;
        float carEnv2210 = 0.0f;
        float floorVal = 0.0f;
    };

    static LatticeProbeResult probeLattice(double sr, const std::vector<float>& inA, const std::vector<float>& inB) {
        FusionMorphDsp dsp;
        dsp.prepare(sr);
        MorphControls ctl{};
        ctl.algo = AlgoLattice;
        ctl.res = 1;
        ctl.morph = 0.75f;
        ctl.detail = 0.5f;
        ctl.gamma = 0.5f;
        const size_t total = std::min<size_t>(static_cast<size_t>(sr * 0.6), std::min(inA.size(), inB.size()) / 2u);
        for (size_t i = 0; i < total; ++i) {
            float uL = 0, uR = 0, vL = 0, vR = 0;
            dsp.processSample(inA[2u * i], inA[2u * i + 1u], inB[2u * i], inB[2u * i + 1u], ctl, uL, uR, vL, vR);
        }
        auto& path = dsp.paths_[static_cast<size_t>(dsp.activeIdx_)];
        LatticeProbeResult r{};
        r.fallbackCount = path.lsfFallbackCount_;
        const float binHz = static_cast<float>(sr / path.activeWin_);
        const size_t k910 = static_cast<size_t>(std::llround(910.0f / binHz));
        const size_t k1430 = static_cast<size_t>(std::llround(1430.0f / binHz));
        const size_t k2210 = static_cast<size_t>(std::llround(2210.0f / binHz));
        path.synthesizeLattice(path.frameB_, path.frameA_, ctl);
        r.glide910 = dsp.shared_.glideEnv[k910];
        r.glide1430 = dsp.shared_.glideEnv[k1430];
        r.glide2210 = dsp.shared_.glideEnv[k2210];
        r.inv910 = std::abs(dsp.shared_.convSpecA[k910]);
        r.inv1430 = std::abs(dsp.shared_.convSpecA[k1430]);
        r.inv2210 = std::abs(dsp.shared_.convSpecA[k2210]);
        r.carEnv910 = path.frameB_.envelope[k910];
        r.carEnv1430 = path.frameB_.envelope[k1430];
        r.carEnv2210 = path.frameB_.envelope[k2210];
        r.floorVal = std::max(std::sqrt(path.frameB_.energy), std::sqrt(path.frameA_.energy)) * 0.0007f;
        return r;
    }
};

} // namespace nota::devices::fusion
