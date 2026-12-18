// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "FusionMorphDsp.h"

#include <algorithm>
#include <bit>
#include <cmath>
#include <cstdint>
#include <nota/math/Constants.h>

namespace nota::devices::fusion {

void FusionMorphDsp::prepare(double sr) {
    sr_ = sr > 8000.0 ? sr : 44100.0;
    srScale_ = srScaleFor(sr_);
    declickTotal_ = std::max<int32_t>(64, static_cast<int32_t>(0.008 * sr_));

    for (size_t ch = 0; ch < 2; ++ch) {
        inRingA_[ch].assign(static_cast<size_t>(kMaxWindow), 0.0f);
        inRingB_[ch].assign(static_cast<size_t>(kMaxWindow), 0.0f);
        outRingU_[ch].assign(static_cast<size_t>(kRingSize), 0.0f);
        outRingV_[ch].assign(static_cast<size_t>(kRingSize), 0.0f);
    }
    timeScratch_.resize(kMaxWindow);
    bandLimited_.resize(kMaxWindow);
    auto allocate = [](Spectrum& spectrum) {
        for (auto& channel : spectrum) channel.resize(kMaxBins);
    };
    for (auto* frame : {&frameA_, &frameB_}) {
        allocate(frame->bins);
        allocate(frame->previous);
        frame->mag.resize(kMaxBins + 1);
        frame->envelope.resize(kMaxBins);
        frame->peaks.resize(kMaxBins / 2);
        frame->history.resize(kMaxBins / 2);
    }
    allocate(hybrid_);
    allocate(product_);
    warpedMag_.resize(kMaxBins);
    warpedEnv_.resize(kMaxBins);
    powerSum_.resize(kMaxBins + 1);
    for (size_t d = 0; d < 2; ++d) {
        bleedState_[d].resize(kMaxBins);
        allocate(resState_[d]);
    }

    // All window changes during rendering select a prepared plan.
    for (size_t index = 0; index < plans_.size(); ++index) {
        const int32_t win = kMinWindow << index;
        auto& plan = plans_[index];
        plan.fft.resize(win);
        plan.window.resize(static_cast<size_t>(win));
        plan.erbPosition.resize(static_cast<size_t>(win / 2 + 1));
        const double rateToErb = 0.00437 * sr_ / static_cast<double>(win);
        const double maximumErb = std::log1p(rateToErb * static_cast<double>(win / 2));
        for (size_t bin = 0; bin < plan.erbPosition.size(); ++bin)
            plan.erbPosition[bin] = static_cast<float>(std::log1p(rateToErb * static_cast<double>(bin)) / maximumErb);
        for (int32_t i = 0; i < win; ++i) {
            const double phase = nota::math::tau<double> * static_cast<double>(i) / static_cast<double>(win);
            plan.window[static_cast<size_t>(i)] = static_cast<float>(std::sqrt(0.5 - 0.5 * std::cos(phase)));
        }
    }

    const float nyqLimit = static_cast<float>(0.46 * sr_);
    for (int32_t b = 0; b < kShapeBands; ++b) {
        const double t = static_cast<double>(b) / static_cast<double>(kShapeBands - 1);
        const float fc = std::min(nyqLimit, static_cast<float>(45.0 * std::pow(18000.0 / 45.0, t)));
        for (size_t ch = 0; ch < 2; ++ch) {
            shape_[ch].svfA[static_cast<size_t>(b)].setSampleRate(sr_);
            shape_[ch].svfA[static_cast<size_t>(b)].setParams(fc, 2.2f, dsp::SvfFilter::Mode::BandPass);
            shape_[ch].svfB[static_cast<size_t>(b)].setSampleRate(sr_);
            shape_[ch].svfB[static_cast<size_t>(b)].setParams(fc, 2.2f, dsp::SvfFilter::Mode::BandPass);
        }
    }

    prepared_ = true;
    reconfigureWindow(activeAlgo_, activeRes_);
    reset();
}

void FusionMorphDsp::reconfigureWindow(int32_t algo, int32_t res) noexcept {
    activeAlgo_ = algo;
    activeRes_ = res;
    const int32_t win = windowSamplesFor(algo, res, srScale_);
    activeWin_ = win;
    activeHop_ = win / 4;
    if (win > 0) {
        planIndex_ = static_cast<size_t>(std::countr_zero(static_cast<unsigned>(win / kMinWindow)));
    } else {
        const bool crisp = algo == AlgoShapeCrisp;
        const auto pole = [&](double seconds) { return static_cast<float>(std::exp(-1.0 / (seconds * sr_))); };
        shapePoles_ = {pole(crisp ? 0.0006 : 0.008), pole(crisp ? 0.018 : 0.060), pole(crisp ? 0.045 : 0.140)};
    }
}

void FusionMorphDsp::reset() noexcept {
    sample_ = 0;
    declickRem_ = 0;
    prevOut_ = {0.0f, 0.0f, 0.0f, 0.0f};
    for (size_t ch = 0; ch < 2; ++ch) {
        std::fill(inRingA_[ch].begin(), inRingA_[ch].end(), 0.0f);
        std::fill(inRingB_[ch].begin(), inRingB_[ch].end(), 0.0f);
        std::fill(outRingU_[ch].begin(), outRingU_[ch].end(), 0.0f);
        std::fill(outRingV_[ch].begin(), outRingV_[ch].end(), 0.0f);
        for (int32_t b = 0; b < kShapeBands; ++b) {
            const size_t bi = static_cast<size_t>(b);
            shape_[ch].svfA[bi].reset();
            shape_[ch].svfB[bi].reset();
            shape_[ch].fastA[bi] = shape_[ch].slowA[bi] = 0.0f;
            shape_[ch].fastB[bi] = shape_[ch].slowB[bi] = 0.0f;
        }
    }
    for (auto* frame : {&frameA_, &frameB_}) {
        frame->peakCount = 0;
        for (auto& channel : frame->bins) std::fill(channel.begin(), channel.end(), Complex{});
    }
    for (size_t d = 0; d < 2; ++d) {
        std::fill(bleedState_[d].begin(), bleedState_[d].end(), 0.0f);
        for (auto& channel : resState_[d]) std::fill(channel.begin(), channel.end(), Complex{});
    }
    for (auto& value : contourPreview_) value.store(0.0f, std::memory_order_relaxed);
}

void FusionMorphDsp::processSample(float aL, float aR, float bL, float bR, const MorphControls& ctl, float& outU_L,
    float& outU_R, float& outV_L, float& outV_R) noexcept {
    if (!prepared_) {
        outU_L = aL;
        outU_R = aR;
        outV_L = bL;
        outV_R = bR;
        return;
    }

    if (ctl.algo != activeAlgo_ || ctl.res != activeRes_) {
        const uint64_t savedClock = sample_;
        const auto savedPrev = prevOut_;
        reconfigureWindow(ctl.algo, ctl.res);
        reset();
        sample_ = savedClock;
        prevOut_ = savedPrev;
        declickRem_ = declickTotal_;
    }

    if (activeWin_ == 0) {
        processShapeSample(0, aL, bL, ctl, outU_L, outV_L);
        processShapeSample(1, aR, bR, ctl, outU_R, outV_R);
        ++sample_;
    } else {
        const size_t inSlot = static_cast<size_t>(sample_ % static_cast<uint64_t>(kMaxWindow));
        const size_t outSlot = static_cast<size_t>(sample_ % static_cast<uint64_t>(kRingSize));
        inRingA_[0][inSlot] = aL;
        inRingA_[1][inSlot] = aR;
        inRingB_[0][inSlot] = bL;
        inRingB_[1][inSlot] = bR;

        outU_L = outRingU_[0][outSlot];
        outU_R = outRingU_[1][outSlot];
        outV_L = outRingV_[0][outSlot];
        outV_R = outRingV_[1][outSlot];
        outRingU_[0][outSlot] = 0.0f;
        outRingU_[1][outSlot] = 0.0f;
        outRingV_[0][outSlot] = 0.0f;
        outRingV_[1][outSlot] = 0.0f;

        ++sample_;
        if ((sample_ % static_cast<uint64_t>(activeHop_)) == 0) { runStftHop(ctl); }
    }

    if (declickRem_ > 0) {
        const float t = 1.0f - static_cast<float>(declickRem_) / static_cast<float>(declickTotal_);
        --declickRem_;
        outU_L = prevOut_[0] + (outU_L - prevOut_[0]) * t;
        outU_R = prevOut_[1] + (outU_R - prevOut_[1]) * t;
        outV_L = prevOut_[2] + (outV_L - prevOut_[2]) * t;
        outV_R = prevOut_[3] + (outV_R - prevOut_[3]) * t;
    }
    prevOut_ = {outU_L, outU_R, outV_L, outV_R};
}

void FusionMorphDsp::runStftHop(const MorphControls& ctl) noexcept {
    auto& plan = plans_[planIndex_];
    const auto win = static_cast<size_t>(activeWin_);
    const auto start = static_cast<size_t>(sample_) + kMaxWindow - win;
    frameA_.bins.swap(frameA_.previous);
    frameB_.bins.swap(frameB_.previous);
    for (size_t ch = 0; ch < 2; ++ch) {
        const auto transform = [&](const auto& ring, Spectrum& bins) {
            for (size_t i = 0; i < win; ++i) timeScratch_[i] = ring[ch][(start + i) % kMaxWindow] * plan.window[i];
            plan.fft.forwardPacked(timeScratch_.data(), bins[ch].data());
        };
        transform(inRingA_, frameA_.bins);
        transform(inRingB_, frameB_.bins);
        if (ctl.algo == AlgoBraid) {
            // The product creates sum frequencies. Taper both inputs below
            // half Nyquist before multiplication to keep them in band.
            auto limit = [&](const Frame& input, float* dst) {
                auto& scratch = hybrid_[ch];
                scratch[0] = {};
                for (size_t k = 1; k < win / 2; ++k) {
                    const float t = static_cast<float>(k) / static_cast<float>(win);
                    scratch[k] = input.bins[ch][k] * std::clamp(5.0f - 20.0f * t, 0.0f, 1.0f);
                }
                plan.fft.inversePacked(scratch.data(), dst);
            };
            limit(frameA_, bandLimited_.data());
            limit(frameB_, timeScratch_.data());
            const float scale = 1.0f / static_cast<float>(win * win);
            for (size_t i = 0; i < win; ++i) timeScratch_[i] *= bandLimited_[i] * scale;
            plan.fft.forwardPacked(timeScratch_.data(), product_[ch].data());
        }
    }
    analyse(frameA_, ctl);
    analyse(frameB_, ctl);
    // Four overlapping squared windows sum to two. The inverse FFT is unscaled.
    const float norm = 0.5f / static_cast<float>(win);
    for (size_t d = 0; d < 2; ++d) {
        if (d == 0) synthesize(d, frameB_, frameA_, ctl);
        else
            synthesize(d, frameA_, frameB_, ctl);
        auto& output = d == 0 ? outRingU_ : outRingV_;
        for (size_t ch = 0; ch < 2; ++ch) {
            plan.fft.inversePacked(hybrid_[ch].data(), timeScratch_.data());
            for (size_t i = 0; i < win; ++i) {
                const auto dst = (static_cast<size_t>(sample_) + i) % kRingSize;
                output[ch][dst] += timeScratch_[i] * plan.window[i] * norm;
            }
        }
    }
}

void FusionMorphDsp::processShapeSample(
    int32_t ch, float a, float b, const MorphControls& ctl, float& u, float& v) noexcept {
    auto& sc = shape_[static_cast<size_t>(ch)];
    const auto [fastAtk, fastRel, slowPole] = shapePoles_;

    const float m = std::clamp(ctl.morph, 0.0f, 1.0f);
    const float interior = 4.0f * m * (1.0f - m);
    const float gammaExp = 0.6f + 0.4f * ctl.gamma;
    const float crestAmt = ctl.crest * 0.55f;

    std::array<float, kShapeBands> bpA{};
    std::array<float, kShapeBands> bpB{};
    std::array<float, kShapeBands> envA{};
    std::array<float, kShapeBands> envB{};

    for (int32_t i = 0; i < kShapeBands; ++i) {
        const size_t bi = static_cast<size_t>(i);
        const float xa = sc.svfA[bi].process(a);
        const float xb = sc.svfB[bi].process(b);
        bpA[bi] = xa;
        bpB[bi] = xb;
        const float aa = std::abs(xa);
        const float ab = std::abs(xb);
        sc.fastA[bi] = aa > sc.fastA[bi] ? aa + fastAtk * (sc.fastA[bi] - aa) : aa + fastRel * (sc.fastA[bi] - aa);
        sc.fastB[bi] = ab > sc.fastB[bi] ? ab + fastAtk * (sc.fastB[bi] - ab) : ab + fastRel * (sc.fastB[bi] - ab);
        sc.slowA[bi] = aa + slowPole * (sc.slowA[bi] - aa);
        sc.slowB[bi] = ab + slowPole * (sc.slowB[bi] - ab);

        const auto accent = [crestAmt](float fast, float slow) {
            const float attack = std::clamp(fast / (slow + 1e-5f) - 1.5f, 0.0f, 2.0f);
            return fast * (1.0f + crestAmt * attack);
        };
        envA[bi] = accent(sc.fastA[bi], sc.slowA[bi]);
        envB[bi] = accent(sc.fastB[bi], sc.slowB[bi]);
    }

    // Band spacing across 45..18000 Hz (23 intervals) is ~4.51 semitones per band
    const float bandShift = ctl.formantOn ? (-ctl.formantSemitones / 4.508f) : 0.0f;
    auto sampleEnv = [&](const std::array<float, kShapeBands>& env, int32_t idx) -> float {
        const float pos = std::clamp(static_cast<float>(idx) + bandShift, 0.0f, static_cast<float>(kShapeBands - 1));
        const int32_t i0 = static_cast<int32_t>(pos);
        const int32_t i1 = std::min<int32_t>(kShapeBands - 1, i0 + 1);
        const float frac = pos - static_cast<float>(i0);
        return env[static_cast<size_t>(i0)] + (env[static_cast<size_t>(i1)] - env[static_cast<size_t>(i0)]) * frac;
    };

    float sumU = 0.0f;
    float sumV = 0.0f;
    for (int32_t i = 0; i < kShapeBands; ++i) {
        const size_t bi = static_cast<size_t>(i);
        const float eA = sampleEnv(envA, i);
        const float eB = sampleEnv(envB, i);
        // Keep only the carrier waveform in each band. The guide supplies its
        // articulation. Limit the gain of quiet bands during consonants and rests.
        const auto imprint = [gammaExp](float guide, float carrier) {
            return std::min(std::pow(guide / (carrier + 0.0001f), gammaExp), 12.0f);
        };
        sumU += bpB[bi] * imprint(eA, sc.fastB[bi]);
        sumV += bpA[bi] * imprint(eB, sc.fastA[bi]);
        if (bandShift != 0) {
            const auto delta = [](float shifted, float original) {
                return std::clamp((shifted + 1e-5f) / (original + 1e-5f), 0.2f, 5.0f) - 1;
            };
            a += 0.3f * bpA[bi] * delta(eA, envA[bi]);
            b += 0.3f * bpB[bi] * delta(eB, envB[bi]);
        }
        if (ch == 0) contourPreview_[bi * 2].store(std::clamp(eB * 4.0f, 0.0f, 1.0f), std::memory_order_relaxed);
    }

    const float depth = interior * interior;
    // Adjacent unnormalised SVF bandpasses overlap coherently. Compensate
    // the bank gain before the equal-power sum of the two directions.
    const float wet = 0.145f * depth;
    const float dry = 1.0f - depth;
    u = dry * (m < 0.5f ? a : b) + wet * sumU;
    v = dry * (m < 0.5f ? b : a) + wet * sumV;
}

void FusionMorphDsp::readContour(float* dst, int32_t count) const noexcept {
    if (!dst || count <= 0) return;
    const int32_t n = std::min<int32_t>(count, 64);
    for (int32_t i = 0; i < n; ++i) dst[i] = contourPreview_[static_cast<size_t>(i)].load(std::memory_order_relaxed);
}

} // namespace nota::devices::fusion
