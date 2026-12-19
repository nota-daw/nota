// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionMorphDsp — sample-clocked WOLA STFT frame, plan allocation, and dual-direction routing.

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

    timeScratch_.assign(kMaxWindow, 0.0f);
    bandLimitedA_.assign(kMaxWindow, 0.0f);
    bandLimitedB_.assign(kMaxWindow, 0.0f);
    cepLog_.assign(kMaxBins + 1, 0.0f);
    cepWork_.assign(kMaxBins + 1, 0.0f);
    cepEnv_.assign(kMaxBins + 1, 0.0f);
    cepTime_.assign(kMaxWindow, 0.0f);
    cepSpec_.assign(kMaxBins, Complex{});
    warpedMag_.assign(kMaxBins + 1, 0.0f);
    warpedEnv_.assign(kMaxBins + 1, 0.0f);
    warpedLog_.assign(kMaxBins + 1, 0.0f);
    lpcRespMix_.assign(kMaxBins, Complex{1.0f, 0.0f});

    auto allocateSpectrum = [](Spectrum& spectrum) {
        for (auto& channel : spectrum) channel.assign(kMaxBins, Complex{});
    };
    for (auto* frame : {&frameA_, &frameB_}) {
        allocateSpectrum(frame->bins);
        allocateSpectrum(frame->previous);
        frame->mag.assign(kMaxBins + 1, 0.0f);
        frame->prevMag.assign(kMaxBins + 1, 0.0f);
        frame->envelope.assign(kMaxBins + 1, 0.0f);
        frame->logEnv.assign(kMaxBins + 1, -20.0f);
        frame->gammaEnv.assign(kMaxBins + 1, 0.0f);
        frame->instFreq.assign(kMaxBins + 1, 0.0f);
        frame->prevOffset.assign(kMaxBins + 1, 0.0f);
        frame->tonality.assign(kMaxBins + 1, 0.0f);
        frame->peaks.resize(kMaxBins / 2);
        frame->history.resize(kMaxBins / 2);
        frame->lpcResp.assign(kMaxBins, Complex{1.0f, 0.0f});
    }
    allocateSpectrum(hybrid_);
    allocateSpectrum(product_);
    for (size_t d = 0; d < 2; ++d) {
        bleedState_[d].assign(kMaxBins, 0.0f);
        allocateSpectrum(freezeSpec_[d]);
        freezeFreq_[d].assign(kMaxBins, 0.0f);
        peakPhaseRot_[d].assign(kMaxBins, Complex{1.0f, 0.0f});
    }

    // Prepare every power-of-two STFT plan up front so runtime switches never allocate.
    for (size_t index = 0; index < plans_.size(); ++index) {
        const int32_t win = kMinWindow << index;
        auto& plan = plans_[index];
        plan.fft.resize(win);
        plan.window.resize(static_cast<size_t>(win));
        plan.erbPosition.resize(static_cast<size_t>(win / 2 + 1));
        const double rateToErb = 0.00437 * sr_ / static_cast<double>(win);
        const double maximumErb = std::log1p(rateToErb * static_cast<double>(win / 2));
        for (size_t bin = 0; bin < plan.erbPosition.size(); ++bin) {
            plan.erbPosition[bin] = static_cast<float>(std::log1p(rateToErb * static_cast<double>(bin)) / maximumErb);
        }
        for (int32_t i = 0; i < win; ++i) {
            const double phase = nota::math::tau<double> * static_cast<double>(i) / static_cast<double>(win);
            plan.window[static_cast<size_t>(i)] = static_cast<float>(std::sqrt(0.5 - 0.5 * std::cos(phase)));
        }
    }

    prepareShapeBank();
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
        // Analytic quadrature envelopes have zero 2*fc ripple, enabling 0.25 ms attacks in Crisp.
        shapePoles_ = {pole(crisp ? 0.00025 : 0.006), pole(crisp ? 0.014 : 0.055), pole(crisp ? 0.040 : 0.140)};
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
    }
    for (auto* frame : {&frameA_, &frameB_}) {
        frame->peakCount = 0;
        frame->lpcOrder = 0;
        frame->energy = frame->l1Slope = frame->l2Slope = frame->fundamental = 0.0f;
        for (auto& channel : frame->bins) std::fill(channel.begin(), channel.end(), Complex{});
        for (auto& channel : frame->previous) std::fill(channel.begin(), channel.end(), Complex{});
        std::fill(frame->mag.begin(), frame->mag.end(), 0.0f);
        std::fill(frame->prevMag.begin(), frame->prevMag.end(), 0.0f);
        std::fill(frame->prevOffset.begin(), frame->prevOffset.end(), 0.0f);
        frame->erbEnv.fill(0.0f);
        frame->prevErbEnv.fill(0.0f);
        frame->erbFlux.fill(0.0f);
        frame->atomEnergy.fill(0.0f);
        frame->prevAtomEnergy.fill(0.0f);
        frame->atomFlux.fill(0.0f);
        frame->lar.fill(0.0f);
    }
    for (size_t d = 0; d < 2; ++d) {
        std::fill(bleedState_[d].begin(), bleedState_[d].end(), 0.0f);
        for (auto& channel : freezeSpec_[d]) std::fill(channel.begin(), channel.end(), Complex{});
        std::fill(freezeFreq_[d].begin(), freezeFreq_[d].end(), 0.0f);
        freezeHold_[d].fill(0.0f);
        std::fill(peakPhaseRot_[d].begin(), peakPhaseRot_[d].end(), Complex{1.0f, 0.0f});
    }
    resetBanks();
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
    } else if (ctl.algo == AlgoResonate) {
        const size_t inSlot = static_cast<size_t>(sample_ % static_cast<uint64_t>(kMaxWindow));
        const size_t delSlot =
            static_cast<size_t>((sample_ + static_cast<uint64_t>(kMaxWindow - activeWin_)) % kMaxWindow);
        inRingA_[0][inSlot] = aL;
        inRingA_[1][inSlot] = aR;
        inRingB_[0][inSlot] = bL;
        inRingB_[1][inSlot] = bR;

        const float dAL = inRingA_[0][delSlot];
        const float dAR = inRingA_[1][delSlot];
        const float dBL = inRingB_[0][delSlot];
        const float dBR = inRingB_[1][delSlot];

        ++sample_;
        if ((sample_ % static_cast<uint64_t>(activeHop_)) == 0) { runStftHop(ctl); }
        processResonateSample(dAL, dAR, dBL, dBR, ctl, outU_L, outU_R, outV_L, outV_R);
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

void FusionMorphDsp::computeBraidProduct() noexcept {
    auto& plan = plans_[planIndex_];
    const auto win = static_cast<size_t>(activeWin_);
    const auto bins = win / 2;
    const float splitBin = static_cast<float>(900.0 * static_cast<double>(win) / sr_);
    const float scale = 1.0f / static_cast<float>(win * win);

    // Band-split nonlinear cross-modulation: keeps low-mid fundamentals from muddying upper formants
    // while creating crisp sum/difference sidebands within each region without aliasing above Nyquist.
    for (size_t ch = 0; ch < 2; ++ch) {
        std::fill_n(product_[ch].begin(), bins, Complex{});
        for (int band = 0; band < 2; ++band) {
            auto filterBand = [&](const Frame& input, float* dst) {
                auto& scratch = hybrid_[ch];
                scratch[0] = {};
                for (size_t k = 1; k < bins; ++k) {
                    const float kf = static_cast<float>(k);
                    const float norm = kf / static_cast<float>(win);
                    const float antiAlias = std::clamp(5.0f - 20.0f * norm, 0.0f, 1.0f);
                    const float loWeight =
                        std::clamp((splitBin * 1.15f - kf) / std::max(4.0f, 0.3f * splitBin), 0.0f, 1.0f);
                    const float bandW = (band == 0) ? loWeight : (1.0f - loWeight);
                    scratch[k] = input.bins[ch][k] * (antiAlias * bandW);
                }
                plan.fft.inversePacked(scratch.data(), dst);
            };
            filterBand(frameA_, bandLimitedA_.data());
            filterBand(frameB_, bandLimitedB_.data());
            for (size_t i = 0; i < win; ++i) timeScratch_[i] = bandLimitedA_[i] * bandLimitedB_[i] * scale;
            plan.fft.forwardPacked(timeScratch_.data(), hybrid_[ch].data());
            for (size_t k = 1; k < bins; ++k) product_[ch][k] += hybrid_[ch][k];
        }
    }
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
    }

    if (ctl.algo == AlgoBraid) computeBraidProduct();

    analyse(frameA_, ctl);
    analyse(frameB_, ctl);

    if (ctl.algo == AlgoResonate) {
        updateModalTargets(ctl);
        return;
    }

    // Four overlapping squared sqrt-Hann windows sum identically to 2.0; inverse FFT is unscaled.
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

void FusionMorphDsp::readContour(float* dst, int32_t count) const noexcept {
    if (!dst || count <= 0) return;
    const int32_t n = std::min<int32_t>(count, 64);
    for (int32_t i = 0; i < n; ++i) dst[i] = contourPreview_[static_cast<size_t>(i)].load(std::memory_order_relaxed);
}

} // namespace nota::devices::fusion
