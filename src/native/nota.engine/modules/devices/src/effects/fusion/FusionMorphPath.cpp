// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// FusionMorphPath — shared plan preparation and per-path sample-clocked WOLA / bank / Mosaic processing.

#include "FusionMorphPath.h"
#include "FusionParams.h"

#include <algorithm>
#include <atomic>
#include <bit>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <nota/math/Constants.h>

namespace nota::devices::fusion {

void FusionSharedState::prepare(double sampleRate) {
    sr = sampleRate > 8000.0 ? sampleRate : 44100.0;
    srScale = srScaleFor(sr);
    braidSplitPole = static_cast<float>(std::exp(-nota::math::tau<double> * 900.0 / (sr * 2.0)));

    for (size_t ch = 0; ch < 2; ++ch) {
        inRingA[ch].assign(static_cast<size_t>(kMaxWindow), 0.0f);
        inRingB[ch].assign(static_cast<size_t>(kMaxWindow), 0.0f);
    }

    mosaicWindow = std::max<size_t>(44100, static_cast<size_t>(std::llround(sr * 2.5)));
    mosaicCap = mosaicWindow + static_cast<size_t>(std::llround(sr * 0.25)) + 1024u;
    for (size_t ch = 0; ch < 2; ++ch) {
        mosaicRingA[ch].assign(mosaicCap, 0.0f);
        mosaicRingB[ch].assign(mosaicCap, 0.0f);
    }
    mosaicWriteSample = 0;
    mosaicValidFrom = 0;

    timeScratch.assign(kMaxWindow, 0.0f);
    timeScratch2.assign(kMaxWindow, 0.0f);
    cepLog.assign(kMaxBins + 1, 0.0f);
    cepWork.assign(kMaxBins + 1, 0.0f);
    cepEnv.assign(kMaxBins + 1, 0.0f);
    cepTime.assign(kMaxWindow, 0.0f);
    cepSpec.assign(kMaxBins, Complex{});
    convSpecA.assign(kMaxBins, Complex{});
    convSpecB.assign(kMaxBins, Complex{});
    warpedMag.assign(kMaxBins + 1, 0.0f);
    warpedEnv.assign(kMaxBins + 1, 0.0f);
    warpedLog.assign(kMaxBins + 1, 0.0f);
    glideEnv.assign(kMaxBins + 1, 0.0f);
    lpcRespMix.assign(kMaxBins, Complex{1.0f, 0.0f});
    for (auto& ch : hybrid) ch.assign(kMaxBins, Complex{});
    for (auto& ch : product) ch.assign(kMaxBins, Complex{});

    for (size_t index = 0; index < plans.size(); ++index) {
        const int32_t win = kMinWindow << index;
        auto& plan = plans[index];
        plan.fft.resize(win);
        plan.window.resize(static_cast<size_t>(win));
        plan.erbPosition.resize(static_cast<size_t>(win / 2 + 1));
        const double rateToErb = 0.00437 * sr / static_cast<double>(win);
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
    for (auto& value : contourPreview) value.store(0.0f, std::memory_order_relaxed);
}

void FusionSharedState::resetRings() noexcept {
    for (size_t ch = 0; ch < 2; ++ch) {
        std::fill(inRingA[ch].begin(), inRingA[ch].end(), 0.0f);
        std::fill(inRingB[ch].begin(), inRingB[ch].end(), 0.0f);
    }
    // O(1) Mosaic ring invalidation: never bulk-fill 2.5 s of stereo audio on the audio thread.
    mosaicValidFrom = mosaicWriteSample;
    for (auto& value : contourPreview) value.store(0.0f, std::memory_order_relaxed);
}

float FusionMorphPath::directionalWeight(float m) noexcept {
    const float t = std::clamp(m, 0.0f, 1.0f);
    const float s = t * t * (3.0f - 2.0f * t);
    const float bias = 0.14f * std::sin(nota::math::pi<float> * t);
    return std::clamp((1.0f - s) + bias, 0.0f, 1.0f);
}

float FusionMorphPath::carrierStage(float m) noexcept {
    const float t = std::clamp(m * 2.0f, 0.0f, 1.0f);
    return t * t * (3.0f - 2.0f * t);
}

float FusionMorphPath::envelopeGuideStage(float m) noexcept {
    const float t = std::clamp((m - 0.5f) * 2.0f, 0.0f, 1.0f);
    return 1.0f - t * t * (3.0f - 2.0f * t);
}

float FusionMorphPath::deterministicPhase(uint64_t seed, size_t k, size_t ch) noexcept {
    uint64_t h = (seed ^ (static_cast<uint64_t>(k) * 0x9E3779B97F4A7C15ULL) ^
                  (static_cast<uint64_t>(ch) * 0xBF58476D1CE4E5B9ULL));
    h ^= h >> 30;
    h *= 0xBF58476D1CE4E5B9ULL;
    h ^= h >> 27;
    h *= 0x94D049BB133111EBULL;
    h ^= h >> 31;
    const float unit = static_cast<float>(h & 0xFFFFFFu) / static_cast<float>(0x1000000u);
    return unit * nota::math::tau<float> - nota::math::pi<float>;
}

void FusionMorphPath::prepare(FusionSharedState* shared) {
    s_ = shared;
    sr_ = shared->sr;
    srScale_ = shared->srScale;

    for (size_t ch = 0; ch < 2; ++ch) {
        braidRing_[ch].assign(static_cast<size_t>(kMaxWindow), 0.0f);
        outRingU_[ch].assign(static_cast<size_t>(kRingSize), 0.0f);
        outRingV_[ch].assign(static_cast<size_t>(kRingSize), 0.0f);
    }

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
        frame->percussive.assign(kMaxBins + 1, 0.0f);
        for (auto& hist : frame->magHist) hist.assign(kMaxBins + 1, 0.0f);
        frame->peaks.resize(kMaxBins / 2);
        frame->history.resize(kMaxBins / 2);
        frame->lpcResp.assign(kMaxBins, Complex{1.0f, 0.0f});
    }
    for (size_t d = 0; d < 2; ++d) {
        bleedState_[d].assign(kMaxBins, 0.0f);
        harmonicMask_[d].assign(kMaxBins, 0.5f);
        synthPhase_[d].assign(kMaxBins, 0.0f);
        allocateSpectrum(freezeSpec_[d]);
        freezeFreq_[d].assign(kMaxBins, 0.0f);
        peakPhaseRot_[d].assign(kMaxBins, Complex{1.0f, 0.0f});
        erbSmoothGain_[d].fill(1.0f);
    }

    reconfigureWindow(activeAlgo_, activeRes_);
    resetAll();
}

void FusionMorphPath::reconfigureWindow(int32_t algo, int32_t res) noexcept {
    activeAlgo_ = algo;
    activeRes_ = res;
    const int32_t win = windowSamplesFor(algo, res, srScale_);
    activeWin_ = win;
    activeHop_ = win / 4;
    if (win > 0) {
        planIndex_ = static_cast<size_t>(std::countr_zero(static_cast<unsigned>(win / FusionSharedState::kMinWindow)));
    } else {
        applyShapeResolution(res);
        const bool crisp = algo == AlgoShapeCrisp;
        const auto pole = [&](double seconds) { return static_cast<float>(std::exp(-1.0 / (seconds * sr_))); };
        shapePoles_ = {pole(crisp ? 0.00025 : 0.006), pole(crisp ? 0.014 : 0.055), pole(crisp ? 0.040 : 0.140)};
    }
}

void FusionMorphPath::resetFrameSlice(Frame& frame, size_t maxBinCount) noexcept {
    const size_t n = std::min<size_t>(maxBinCount, kMaxBins);
    const size_t n1 = std::min<size_t>(maxBinCount + 1, kMaxBins + 1);
    frame.peakCount = 0;
    frame.lpcOrder = 0;
    frame.histPos = 0;
    frame.energy = frame.l1Slope = frame.l2Slope = frame.fundamental = 0.0f;
    frame.transientStrength = frame.unvoicedScore = frame.centroid = frame.brightness = 0.0f;
    for (auto& channel : frame.bins) std::fill_n(channel.begin(), n, Complex{});
    for (auto& channel : frame.previous) std::fill_n(channel.begin(), n, Complex{});
    std::fill_n(frame.mag.begin(), n1, 0.0f);
    std::fill_n(frame.prevMag.begin(), n1, 0.0f);
    std::fill_n(frame.prevOffset.begin(), n1, 0.0f);
    std::fill_n(frame.tonality.begin(), n1, 0.0f);
    std::fill_n(frame.percussive.begin(), n1, 0.0f);
    for (auto& hist : frame.magHist) std::fill_n(hist.begin(), n1, 0.0f);
    frame.erbEnv.fill(0.0f);
    frame.prevErbEnv.fill(0.0f);
    frame.erbFlux.fill(0.0f);
    frame.atomEnergy.fill(0.0f);
    frame.prevAtomEnergy.fill(0.0f);
    frame.atomFlux.fill(0.0f);
    frame.lsf.fill(0.0f);
}

void FusionMorphPath::resetAll() noexcept {
    sample_ = 0;
    warmSamples_ = 0;
    hopsRun_ = 0;
    lastBeat16th_ = -1;
    beatPulseThisHop_ = false;
    for (size_t ch = 0; ch < 2; ++ch) {
        std::fill(braidRing_[ch].begin(), braidRing_[ch].end(), 0.0f);
        std::fill(outRingU_[ch].begin(), outRingU_[ch].end(), 0.0f);
        std::fill(outRingV_[ch].begin(), outRingV_[ch].end(), 0.0f);
        braidTime_[ch].reset();
    }
    resetFrameSlice(frameA_, kMaxBins);
    resetFrameSlice(frameB_, kMaxBins);
    for (size_t d = 0; d < 2; ++d) {
        std::fill(bleedState_[d].begin(), bleedState_[d].end(), 0.0f);
        std::fill(harmonicMask_[d].begin(), harmonicMask_[d].end(), 0.5f);
        std::fill(synthPhase_[d].begin(), synthPhase_[d].end(), 0.0f);
        for (auto& channel : freezeSpec_[d]) std::fill(channel.begin(), channel.end(), Complex{});
        std::fill(freezeFreq_[d].begin(), freezeFreq_[d].end(), 0.0f);
        freezeHold_[d].fill(0.0f);
        std::fill(peakPhaseRot_[d].begin(), peakPhaseRot_[d].end(), Complex{1.0f, 0.0f});
        erbSmoothGain_[d].fill(1.0f);
    }
    fractureSeed_ = {0x9E3779B9u, 0x85EBCA6Bu};
    smoothMakeup_ = {1.0f, 1.0f};
    unvoicedSmooth_ = {0.0f, 0.0f};
    convolveEnv_ = {0.0f, 0.0f};
    convolveDynGain_ = {1.0f, 1.0f};
    resetShapeBank();
    mosaicFormantMix_ = 0.0f;
    resetResonateBank();
    resetMosaic(s_ ? s_->mosaicWriteSample : 0);
    lsfFallbackCount_ = 0;
}

void FusionMorphPath::clearActiveTail(uint64_t currentSample) noexcept {
    if (activeWin_ <= 0 || activeAlgo_ == AlgoResonate || activeAlgo_ == AlgoMosaic) return;
    const auto win = static_cast<size_t>(activeWin_);
    for (size_t i = 0; i < win; ++i) {
        const size_t slot = static_cast<size_t>((currentSample + i) % static_cast<uint64_t>(kRingSize));
        outRingU_[0][slot] = 0.0f;
        outRingU_[1][slot] = 0.0f;
        outRingV_[0][slot] = 0.0f;
        outRingV_[1][slot] = 0.0f;
    }
}

void FusionMorphPath::configureForSwitch(int32_t algo, int32_t res, uint64_t currentSample) noexcept {
    reconfigureWindow(algo, res);
    sample_ = currentSample;
    warmSamples_ = 0;
    hopsRun_ = 0;
    lastBeat16th_ = -1;
    beatPulseThisHop_ = false;
    smoothMakeup_ = {1.0f, 1.0f};
    unvoicedSmooth_ = {0.0f, 0.0f};
    convolveEnv_ = {0.0f, 0.0f};
    convolveDynGain_ = {1.0f, 1.0f};

    if (activeWin_ == 0) {
        resetShapeBank();
        return;
    }

    const auto bins = static_cast<size_t>(activeWin_ / 2);
    resetFrameSlice(frameA_, bins);
    resetFrameSlice(frameB_, bins);

    if (algo == AlgoResonate) {
        resetResonateBank();
        return;
    }
    if (algo == AlgoMosaic) {
        applyShapeResolution(1);
        resetShapeBank();
        mosaicFormantMix_ = 0.0f;
        resetMosaic(s_ ? s_->mosaicWriteSample : 0);
        return;
    }
    if (algo == AlgoBraid) {
        const auto win = static_cast<size_t>(activeWin_);
        for (size_t ch = 0; ch < 2; ++ch) {
            braidTime_[ch].reset();
            for (size_t i = 0; i < win; ++i) {
                const size_t slot = static_cast<size_t>((currentSample + kMaxWindow - win + i) % kMaxWindow);
                braidRing_[ch][slot] = 0.0f;
            }
        }
    }
    for (size_t d = 0; d < 2; ++d) {
        if (algo == AlgoHarmonic) {
            std::fill_n(bleedState_[d].begin(), bins, 0.0f);
            std::fill_n(harmonicMask_[d].begin(), bins, 0.5f);
        }
        if (algo == AlgoClear || algo == AlgoVoice || algo == AlgoSpectral) {
            std::fill_n(synthPhase_[d].begin(), bins, 0.0f);
            erbSmoothGain_[d].fill(1.0f);
        }
        if (algo == AlgoFracture) {
            for (auto& channel : freezeSpec_[d]) std::fill_n(channel.begin(), bins, Complex{});
            std::fill_n(freezeFreq_[d].begin(), bins, 0.0f);
            freezeHold_[d].fill(0.0f);
        }
        std::fill_n(peakPhaseRot_[d].begin(), bins, Complex{1.0f, 0.0f});
    }
    fractureSeed_ = {0x9E3779B9u, 0x85EBCA6Bu};
}

bool FusionMorphPath::isWarm() const noexcept {
    if (activeWin_ == 0) {
        const auto need = static_cast<uint64_t>(std::max<int32_t>(128, static_cast<int32_t>(0.008 * sr_)));
        return warmSamples_ >= need;
    }
    if (activeAlgo_ == AlgoResonate) {
        const auto need = static_cast<uint64_t>(std::max<int32_t>(activeWin_, static_cast<int32_t>(0.020 * sr_)));
        return warmSamples_ >= need && hopsRun_ >= 4;
    }
    if (activeAlgo_ == AlgoMosaic) { return warmSamples_ >= static_cast<uint64_t>(activeWin_) && hopsRun_ >= 4; }
    // Wait 5 hops so all 4 overlapping WOLA frames contributing to outRing[sample_] had valid previous-frame history.
    return hopsRun_ >= 5;
}

void FusionMorphPath::processSample(uint64_t sampleClock, float aL, float aR, float bL, float bR,
    const MorphControls& ctl, bool writePreview, const FusionMorphPath* sharedAnalysis, float& outU_L, float& outU_R,
    float& outV_L, float& outV_R) noexcept {
    sample_ = sampleClock;
    ++warmSamples_;

    if (activeWin_ == 0) {
        processShapeSample(0, aL, bL, ctl, writePreview, outU_L, outV_L);
        processShapeSample(1, aR, bR, ctl, writePreview, outU_R, outV_R);
        return;
    }
    if (activeAlgo_ == AlgoResonate) {
        const size_t delSlot =
            static_cast<size_t>((sampleClock + static_cast<uint64_t>(kMaxWindow - activeWin_)) % kMaxWindow);
        const float dAL = s_->inRingA[0][delSlot];
        const float dAR = s_->inRingA[1][delSlot];
        const float dBL = s_->inRingB[0][delSlot];
        const float dBR = s_->inRingB[1][delSlot];

        const uint64_t nextSample = sampleClock + 1u;
        if ((nextSample % static_cast<uint64_t>(activeHop_)) == 0u) {
            sample_ = nextSample;
            runStftHop(ctl, writePreview, sharedAnalysis);
        }
        processResonateSample(dAL, dAR, dBL, dBR, ctl, outU_L, outU_R, outV_L, outV_R);
        return;
    }
    if (activeAlgo_ == AlgoMosaic) {
        const uint64_t nextSample = sampleClock + 1u;
        if ((nextSample % static_cast<uint64_t>(activeHop_)) == 0u) {
            sample_ = nextSample;
            runStftHop(ctl, writePreview, sharedAnalysis);
        }
        processMosaicSample(ctl, outU_L, outU_R, outV_L, outV_R);
        return;
    }

    const size_t inSlot = static_cast<size_t>(sampleClock % static_cast<uint64_t>(kMaxWindow));
    const size_t outSlot = static_cast<size_t>(sampleClock % static_cast<uint64_t>(kRingSize));
    if (activeAlgo_ == AlgoBraid) processBraidTimeSample(aL, aR, bL, bR, ctl.detail, inSlot);

    outU_L = outRingU_[0][outSlot];
    outU_R = outRingU_[1][outSlot];
    outV_L = outRingV_[0][outSlot];
    outV_R = outRingV_[1][outSlot];
    outRingU_[0][outSlot] = 0.0f;
    outRingU_[1][outSlot] = 0.0f;
    outRingV_[0][outSlot] = 0.0f;
    outRingV_[1][outSlot] = 0.0f;

    const uint64_t nextSample = sampleClock + 1u;
    if ((nextSample % static_cast<uint64_t>(activeHop_)) == 0u) {
        sample_ = nextSample;
        runStftHop(ctl, writePreview, sharedAnalysis);
    }
}

void FusionMorphPath::copyAnalysisFrom(const Frame& src, Frame& dst, size_t bins, bool preservePeakTracking) noexcept {
    for (size_t ch = 0; ch < 2; ++ch) {
        std::copy_n(src.bins[ch].begin(), bins, dst.bins[ch].begin());
        std::copy_n(src.previous[ch].begin(), bins, dst.previous[ch].begin());
    }
    const size_t n1 = bins + 1u;
    std::copy_n(src.mag.begin(), n1, dst.mag.begin());
    std::copy_n(src.prevMag.begin(), n1, dst.prevMag.begin());
    std::copy_n(src.envelope.begin(), n1, dst.envelope.begin());
    std::copy_n(src.logEnv.begin(), n1, dst.logEnv.begin());
    std::copy_n(src.gammaEnv.begin(), n1, dst.gammaEnv.begin());
    std::copy_n(src.instFreq.begin(), n1, dst.instFreq.begin());
    std::copy_n(src.prevOffset.begin(), n1, dst.prevOffset.begin());
    std::copy_n(src.tonality.begin(), n1, dst.tonality.begin());
    std::copy_n(src.percussive.begin(), n1, dst.percussive.begin());
    dst.histPos = src.histPos;
    for (size_t h = 0; h < kHprHistory; ++h) std::copy_n(src.magHist[h].begin(), n1, dst.magHist[h].begin());
    dst.energy = src.energy;
    dst.l1Slope = src.l1Slope;
    dst.l2Slope = src.l2Slope;
    dst.fundamental = src.fundamental;
    dst.transientStrength = src.transientStrength;
    dst.unvoicedScore = src.unvoicedScore;
    dst.centroid = src.centroid;
    dst.brightness = src.brightness;
    if (preservePeakTracking) {
        const size_t oldCount = dst.peakCount;
        dst.peaks.swap(dst.history);
        dst.peakCount = src.peakCount;
        size_t old = 0;
        for (size_t i = 0; i < src.peakCount; ++i) {
            auto p = src.peaks[i];
            p.rotation = {1.0f, 0.0f};
            p.shift = 0.0f;
            while (old + 1 < oldCount && std::abs(dst.history[old + 1].frequency - p.frequency) <
                                             std::abs(dst.history[old].frequency - p.frequency)) {
                ++old;
            }
            if (old < oldCount && std::abs(dst.history[old].frequency - p.frequency) < 1.8f) {
                p.rotation = dst.history[old].rotation;
                p.shift = dst.history[old].shift;
                ++old;
            }
            dst.peaks[i] = p;
        }
    } else {
        dst.peakCount = src.peakCount;
        std::copy_n(src.peaks.begin(), src.peakCount, dst.peaks.begin());
    }
}

void FusionMorphPath::runStftHop(
    const MorphControls& ctl, bool writePreview, const FusionMorphPath* sharedAnalysis) noexcept {
    ++hopsRun_;
    auto& plan = s_->plans[planIndex_];
    const auto win = static_cast<size_t>(activeWin_);
    const auto bins = win / 2u;

    // Only share analysis across modes with identical F0-adaptive True Envelope settings
    // (Braid and Convolve skip detectPartials and compute a non-pitch-capped envelope).
    auto isStandardTrueEnv = [](int32_t algo) noexcept {
        return algo == AlgoSpectral || algo == AlgoWeave || algo == AlgoClear || algo == AlgoFracture ||
               algo == AlgoTransplant;
    };
    const bool canReuse = sharedAnalysis != nullptr && sharedAnalysis->activeWin_ == activeWin_ &&
                          sharedAnalysis->sample_ == sample_ && isStandardTrueEnv(activeAlgo_) &&
                          isStandardTrueEnv(sharedAnalysis->activeAlgo_);

    if (canReuse) {
        const bool needTracking = (activeAlgo_ == AlgoSpectral);
        copyAnalysisFrom(sharedAnalysis->frameA_, frameA_, bins, needTracking);
        copyAnalysisFrom(sharedAnalysis->frameB_, frameB_, bins, needTracking);
        if (activeAlgo_ == AlgoBraid) {
            const auto start = static_cast<size_t>(sample_) + kMaxWindow - win;
            for (size_t ch = 0; ch < 2; ++ch) {
                for (size_t i = 0; i < win; ++i)
                    s_->timeScratch[i] = braidRing_[ch][(start + i) % kMaxWindow] * plan.window[i];
                plan.fft.forwardPacked(s_->timeScratch.data(), s_->product[ch].data());
            }
        }
        if (activeAlgo_ == AlgoFracture) {
            computeAtomFeatures(frameA_, ctl.detail);
            computeAtomFeatures(frameB_, ctl.detail);
        }
        if (activeAlgo_ == AlgoSpectral || activeAlgo_ == AlgoWeave || activeAlgo_ == AlgoClear ||
            activeAlgo_ == AlgoFracture || activeAlgo_ == AlgoTransplant) {
            if (frameA_.peakCount == 0 && frameA_.energy > 1e-10f) detectPartials(frameA_);
            if (frameB_.peakCount == 0 && frameB_.energy > 1e-10f) detectPartials(frameB_);
        }
    } else {
        const auto start = static_cast<size_t>(sample_) + kMaxWindow - win;
        frameA_.bins.swap(frameA_.previous);
        frameB_.bins.swap(frameB_.previous);
        for (size_t ch = 0; ch < 2; ++ch) {
            const auto transform = [&](const auto& ring, Spectrum& binsOut) {
                for (size_t i = 0; i < win; ++i)
                    s_->timeScratch[i] = ring[ch][(start + i) % kMaxWindow] * plan.window[i];
                plan.fft.forwardPacked(s_->timeScratch.data(), binsOut[ch].data());
            };
            transform(s_->inRingA, frameA_.bins);
            transform(s_->inRingB, frameB_.bins);
            if (activeAlgo_ == AlgoBraid) transform(braidRing_, s_->product);
        }

        analyse(frameA_, ctl);
        analyse(frameB_, ctl);
    }

    if (activeAlgo_ == AlgoResonate) {
        updateModalTargets(ctl, writePreview);
        return;
    }
    if (activeAlgo_ == AlgoMosaic) {
        recordMosaicHop(frameA_, frameB_, writePreview);
        return;
    }

    // Derive one sixteenth-note transport grid event per hop before running either Fracture direction.
    beatPulseThisHop_ = false;
    if (activeAlgo_ == AlgoFracture) {
        if (ctl.transportPlaying && ctl.samplesPerBeat > 1.0) {
            const auto cur16 = static_cast<int64_t>(std::floor(ctl.beatPos * 4.0 + 1e-9));
            if (cur16 != lastBeat16th_) {
                if (lastBeat16th_ >= 0 && cur16 > lastBeat16th_) beatPulseThisHop_ = true;
                lastBeat16th_ = cur16;
            }
        } else {
            lastBeat16th_ = -1;
        }
    }

    const float norm = 0.5f / static_cast<float>(win);
    for (size_t d = 0; d < 2; ++d) {
        if (d == 0) synthesize(d, frameB_, frameA_, ctl, writePreview);
        else
            synthesize(d, frameA_, frameB_, ctl, writePreview);
        auto& output = d == 0 ? outRingU_ : outRingV_;
        for (size_t ch = 0; ch < 2; ++ch) {
            plan.fft.inversePacked(s_->hybrid[ch].data(), s_->timeScratch.data());
            for (size_t i = 0; i < win; ++i) {
                const auto dst = (static_cast<size_t>(sample_) + i) % kRingSize;
                output[ch][dst] += s_->timeScratch[i] * plan.window[i] * norm;
            }
        }
    }
}

} // namespace nota::devices::fusion
