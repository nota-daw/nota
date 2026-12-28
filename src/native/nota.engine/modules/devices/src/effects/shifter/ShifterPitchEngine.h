// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Stereo-linked WSOLA pitch shifter with 6th-order TPT Butterworth anti-aliasing,
// 6-point Lagrange interpolation, correlation-adaptive crossfading, and onset-aware splicing.
#pragma once
#include <nota/dsp/primitives/SvfFilter.h>
#include <nota/math/Constants.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <vector>

namespace nota::devices::shifter {

class StereoPitchEngine {
  public:
    static constexpr float kMargin = 4.0f;

    void prepare(double sr) {
        sr_ = sr >= 8000.0 ? sr : 48000.0;
        const int32_t needed = static_cast<int32_t>(sr_ * 0.35) + 64;
        int32_t size = 1024;
        while (size < needed) size <<= 1;
        size_ = size;
        mask_ = size - 1;
        for (auto& b : buf_) b.assign(static_cast<std::size_t>(size_), 0.0f);
        for (auto& bank : aaFilter_)
            for (auto& f : bank) f.setSampleRate(sr_);
        onsetHpCoef_ = static_cast<float>(std::exp(-math::tau<double> * 250.0 / sr_));
        envFastCoef_ = static_cast<float>(1.0 - std::exp(-1.0 / (0.001 * sr_)));
        envSlowCoef_ = static_cast<float>(1.0 - std::exp(-1.0 / (0.030 * sr_)));
        refractorySamples_ = static_cast<int32_t>(0.040 * sr_);
        relinkInc_ = static_cast<float>(1.0 / std::max(1.0, 0.005 * sr_));
        reset();
    }

    void reset() noexcept {
        for (auto& b : buf_) std::fill(b.begin(), b.end(), 0.0f);
        pos_ = 0;
        for (auto& bank : aaFilter_)
            for (auto& f : bank) f.reset();
        aaRatio_.fill(1.0f);
        for (auto& t : taps_) {
            t.phase = 0.0;
            t.delay = {kMargin + 256.0, kMargin + 512.0};
            t.corrExp = 1.0f;
            t.initialized = false;
        }
        relinkTap_ = TapPair{};
        wasLinked_ = true;
        relinkMix_ = 1.0f;
        onsetHpX_ = onsetHpY_ = 0.0f;
        envFast_ = envSlow_ = 0.0f;
        onsetAge_ = size_;
        refractory_ = 0;
    }

    bool prepared() const noexcept { return size_ > 0; }

    float searchRadius(float window) const noexcept {
        return std::min(0.35f * window, static_cast<float>(0.012 * sr_));
    }

    // Nominal average latency of the WSOLA engine (used to keep feedback Delay tempo-locked).
    float effectiveGroupDelay(float window) const noexcept { return kMargin + searchRadius(window) + 0.5f * window; }

    float maxLatencySamples(float window) const noexcept { return kMargin + 2.0f * searchRadius(window) + window; }

    // Push dry samples into history without advancing read taps (keeps ring warm during bypass).
    void pushDry(float l, float r) noexcept {
        if (size_ <= 0) return;
        writeFrame(l, r);
        updateOnset(l, r);
    }

    void process(float inL, float inR, float stL, float stR, float window, float& outL, float& outR) noexcept {
        if (size_ <= 0) {
            outL = inL;
            outR = inR;
            return;
        }
        const float rL = std::exp2(std::clamp(stL, -48.0f, 48.0f) / 12.0f);
        const float rR = std::exp2(std::clamp(stR, -48.0f, 48.0f) / 12.0f);
        const float w = std::clamp(window, 64.0f, static_cast<float>(size_) * 0.4f);

        // Apply ratio-tracking 6th-order Butterworth anti-aliasing before buffering when pitching up.
        const float filtL = antiAlias(0, inL, rL);
        const float filtR = antiAlias(1, inR, rR);
        writeFrame(filtL, filtR);
        updateOnset(inL, inR);

        const bool linked = std::abs(stL - stR) < 1.0e-3f;
        if (linked) {
            if (!wasLinked_) {
                relinkTap_ = taps_[1];
                relinkMix_ = 0.0f;
                wasLinked_ = true;
            }
            advanceTapPair(taps_[0], rL, w, -1);
            taps_[1] = taps_[0];
            outL = renderChannel(0, taps_[0]);
            outR = renderChannel(1, taps_[0]);
        } else {
            wasLinked_ = false;
            advanceTapPair(taps_[0], rL, w, 0);
            advanceTapPair(taps_[1], rR, w, 1);
            outL = renderChannel(0, taps_[0]);
            outR = renderChannel(1, taps_[1]);
        }
        if (relinkMix_ < 1.0f) {
            advanceTapPair(relinkTap_, rR, w, 1);
            const float prevR = renderChannel(1, relinkTap_);
            relinkMix_ = std::min(1.0f, relinkMix_ + relinkInc_);
            outR = std::lerp(prevR, outR, relinkMix_);
        }
    }

  private:
    struct TapPair {
        double phase = 0.0;
        std::array<double, 2> delay{kMargin + 256.0, kMargin + 512.0};
        float corrExp = 1.0f;
        bool initialized = false;
    };

    void writeFrame(float l, float r) noexcept {
        buf_[0][static_cast<std::size_t>(pos_)] = l;
        buf_[1][static_cast<std::size_t>(pos_)] = r;
        pos_ = (pos_ + 1) & mask_;
    }

    float at(std::size_t ch, int32_t delaySamples) const noexcept {
        const int32_t idx = (pos_ - 1 - delaySamples) & mask_;
        return buf_[ch][static_cast<std::size_t>(idx)];
    }

    // 6-point 5th-order Lagrange interpolation across nodes {-2, -1, 0, 1, 2, 3}.
    float readLagrange6p(std::size_t ch, double delay) const noexcept {
        const double maxD = static_cast<double>(size_ - 4);
        const double clamped = std::clamp(delay, 3.0, maxD);
        const int32_t d = static_cast<int32_t>(clamped);
        const float t = static_cast<float>(clamped - static_cast<double>(d));

        const float y0 = at(ch, d - 2);
        const float y1 = at(ch, d - 1);
        const float y2 = at(ch, d);
        const float y3 = at(ch, d + 1);
        const float y4 = at(ch, d + 2);
        const float y5 = at(ch, d + 3);

        const float tm2 = t + 2.0f;
        const float tm1 = t + 1.0f;
        const float t0 = t;
        const float t1 = t - 1.0f;
        const float t2 = t - 2.0f;
        const float t3 = t - 3.0f;

        const float c0 = (tm1 * t0 * t1 * t2 * t3) * (-1.0f / 120.0f);
        const float c1 = (tm2 * t0 * t1 * t2 * t3) * (1.0f / 24.0f);
        const float c2 = (tm2 * tm1 * t1 * t2 * t3) * (-1.0f / 12.0f);
        const float c3 = (tm2 * tm1 * t0 * t2 * t3) * (1.0f / 12.0f);
        const float c4 = (tm2 * tm1 * t0 * t1 * t3) * (-1.0f / 24.0f);
        const float c5 = (tm2 * tm1 * t0 * t1 * t2) * (1.0f / 120.0f);
        return c0 * y0 + c1 * y1 + c2 * y2 + c3 * y3 + c4 * y4 + c5 * y5;
    }

    float antiAlias(std::size_t ch, float x, float ratio) noexcept {
        if (ratio <= 1.001f) {
            if (aaRatio_[ch] > 1.001f) {
                for (auto& f : aaFilter_[ch]) f.reset();
                aaRatio_[ch] = 1.0f;
            }
            return x;
        }
        // Update 6th-order Butterworth SVF cascade when ratio changes by > 0.5%.
        if (std::abs(ratio - aaRatio_[ch]) > 0.005f * ratio || aaRatio_[ch] <= 1.001f) {
            static constexpr std::array<float, 3> kButterworth6Q{
                0.51763809f,
                math::invSqrt2<float>,
                1.93185165f,
            };
            const float fc = std::clamp(static_cast<float>(0.43 * sr_) / ratio, 80.0f, static_cast<float>(0.45 * sr_));
            for (std::size_t s = 0; s < 3; ++s)
                aaFilter_[ch][s].setParams(fc, kButterworth6Q[s], dsp::SvfFilter::Mode::LowPass);
            aaRatio_[ch] = ratio;
        }
        float y = x;
        for (auto& f : aaFilter_[ch]) y = f.process(y);
        const float blend = std::clamp((ratio - 1.001f) / 0.079f, 0.0f, 1.0f);
        return std::lerp(x, y, blend);
    }

    void updateOnset(float l, float r) noexcept {
        const float mono = 0.5f * (l + r);
        const float hp = mono - onsetHpX_ + onsetHpCoef_ * onsetHpY_;
        onsetHpX_ = mono;
        onsetHpY_ = std::abs(hp) < 1e-20f ? 0.0f : hp;
        const float mag = std::max(std::abs(hp), 0.5f * std::max(std::abs(l), std::abs(r)));
        envFast_ += envFastCoef_ * (mag - envFast_);
        envSlow_ += envSlowCoef_ * (mag - envSlow_);
        if (onsetAge_ < size_) ++onsetAge_;
        if (refractory_ > 0) --refractory_;
        if (refractory_ == 0 && envFast_ > 0.02f && envFast_ > 2.8f * envSlow_) {
            onsetAge_ = 0;
            refractory_ = refractorySamples_;
        }
    }

    void advanceTapPair(TapPair& tp, float ratio, float window, int chMode) noexcept {
        const double dMin = static_cast<double>(kMargin + searchRadius(window));
        const double maxSafe = static_cast<double>(size_ - 6);
        if (!tp.initialized) {
            tp.phase = 0.0;
            tp.delay[0] = std::clamp(ratio >= 1.0f ? dMin + window : dMin, static_cast<double>(kMargin), maxSafe);
            tp.delay[1] = std::clamp(dMin + 0.5 * window, static_cast<double>(kMargin), maxSafe);
            tp.corrExp = 1.0f;
            tp.initialized = true;
        }

        const double slope = 1.0 - static_cast<double>(ratio);
        const double inc = std::abs(slope) / static_cast<double>(window);
        const double prevPhase = tp.phase;
        tp.phase += inc;

        if (tp.phase >= 1.0) {
            tp.phase -= std::floor(tp.phase);
            searchSplice(tp, 0, 1, ratio, window, dMin, chMode);
        } else if (prevPhase < 0.5 && tp.phase >= 0.5) {
            searchSplice(tp, 1, 0, ratio, window, dMin, chMode);
        }

        tp.delay[0] = std::clamp(tp.delay[0] + slope, static_cast<double>(kMargin), maxSafe);
        tp.delay[1] = std::clamp(tp.delay[1] + slope, static_cast<double>(kMargin), maxSafe);
    }

    // Coarse-to-fine normalized cross-correlation splice alignment with parabolic refinement
    // and transient double-hit avoidance. chMode: -1 = stereo-linked (L+R energy), 0 = L, 1 = R.
    void searchSplice(TapPair& tp, std::size_t tapIn, std::size_t tapOut, float ratio, float window, double dMin,
        int chMode) noexcept {
        const double dOut = tp.delay[tapOut];
        const double dNom = ratio >= 1.0f ? dMin + static_cast<double>(window) : dMin;
        const int32_t stepDir = ratio >= 1.0f ? -1 : 1;
        const int32_t M =
            std::clamp(static_cast<int32_t>(std::min(0.5 * static_cast<double>(window), 0.012 * sr_)), 32, 640);
        int32_t S = static_cast<int32_t>(searchRadius(window));

        int32_t baseOut = static_cast<int32_t>(std::llround(dOut));
        const int32_t baseNom = static_cast<int32_t>(std::llround(dNom));
        const int32_t marginI = static_cast<int32_t>(kMargin);

        if (stepDir < 0) {
            if (baseOut - M < marginI) baseOut = marginI + M;
            S = std::min(S, baseNom - M - marginI);
        } else {
            const int32_t maxIdx = size_ - marginI - 2;
            if (baseOut + M > maxIdx) baseOut = maxIdx - M;
            S = std::min(S, maxIdx - M - baseNom);
        }

        if (S < 2) {
            tp.delay[tapIn] = dNom;
            tp.corrExp = 0.5f;
            return;
        }

        // Prevent drum/pluck flamming: if the outgoing tap already passed a fresh transient
        // (onsetAge_ > dOut) and the nominal splice sits behind it, shift search bounds ahead of
        // the transient when possible so the incoming tap does not replay the same attack.
        int32_t lagMin = -S;
        int32_t lagMax = S;
        const int32_t guard = std::max<int32_t>(16, static_cast<int32_t>(0.002 * sr_));
        if (onsetAge_ < size_ / 2 && dOut < static_cast<double>(onsetAge_) && baseNom + lagMin < onsetAge_ - guard &&
            baseNom + lagMax > onsetAge_ - guard) {
            lagMax = std::clamp(onsetAge_ - guard - baseNom, lagMin, lagMax);
        }
        if (lagMax - lagMin < 2) {
            lagMin = -S;
            lagMax = S;
        }

        auto evalCorr = [&](int32_t lag, int32_t len, int32_t stride, double& outScore) noexcept -> bool {
            const int32_t cBase = baseNom + lag;
            double dot = 0.0;
            double eT = 0.0;
            double eC = 0.0;
            if (chMode < 0) {
                for (int32_t k = 0; k < len; k += stride) {
                    const int32_t off = stepDir * k;
                    const double tL = static_cast<double>(at(0, baseOut + off));
                    const double tR = static_cast<double>(at(1, baseOut + off));
                    const double cL = static_cast<double>(at(0, cBase + off));
                    const double cR = static_cast<double>(at(1, cBase + off));
                    dot += tL * cL + tR * cR;
                    eT += tL * tL + tR * tR;
                    eC += cL * cL + cR * cR;
                }
            } else {
                const auto ch = static_cast<std::size_t>(chMode);
                for (int32_t k = 0; k < len; k += stride) {
                    const int32_t off = stepDir * k;
                    const double tV = static_cast<double>(at(ch, baseOut + off));
                    const double cV = static_cast<double>(at(ch, cBase + off));
                    dot += tV * cV;
                    eT += tV * tV;
                    eC += cV * cV;
                }
            }
            const double denom = std::sqrt(eT * eC);
            if (denom < 1.0e-12) {
                outScore = 0.0;
                return false;
            }
            outScore = dot / denom;
            return true;
        };

        // Stage 1: coarse search across [lagMin..lagMax].
        const int32_t span = lagMax - lagMin;
        const int32_t stride = span >= 96 ? 6 : (span >= 24 ? 2 : 1);
        int32_t bestLag = std::clamp(0, lagMin, lagMax);
        double bestScore = -2.0;
        bool hasEnergy = false;
        for (int32_t lag = lagMin; lag <= lagMax; lag += stride) {
            double score = 0.0;
            if (evalCorr(lag, M, stride, score)) hasEnergy = true;
            if (score > bestScore) {
                bestScore = score;
                bestLag = lag;
            }
        }
        if (!hasEnergy) {
            tp.delay[tapIn] = dNom;
            tp.corrExp = 0.5f;
            return;
        }

        // Stage 2: full-resolution fine search around bestLag +/- stride.
        const int32_t fineLo = std::max(lagMin, bestLag - stride);
        const int32_t fineHi = std::min(lagMax, bestLag + stride);
        const int32_t fineM = std::min<int32_t>(M, 256);
        std::array<double, 15> fineScores{};
        const int32_t fineCount = std::min<int32_t>(fineHi - fineLo + 1, static_cast<int32_t>(fineScores.size()));
        int32_t bestIdx = 0;
        double bestFine = -2.0;
        for (int32_t i = 0; i < fineCount; ++i) {
            double score = 0.0;
            evalCorr(fineLo + i, fineM, 1, score);
            fineScores[static_cast<std::size_t>(i)] = score;
            if (score > bestFine) {
                bestFine = score;
                bestIdx = i;
            }
        }

        // Stage 3: 3-point parabolic sub-sample refinement.
        double frac = 0.0;
        if (bestIdx > 0 && bestIdx + 1 < fineCount) {
            const double ym = fineScores[static_cast<std::size_t>(bestIdx - 1)];
            const double y0 = fineScores[static_cast<std::size_t>(bestIdx)];
            const double yp = fineScores[static_cast<std::size_t>(bestIdx + 1)];
            const double denom = ym - 2.0 * y0 + yp;
            if (denom < -1.0e-9) frac = std::clamp(0.5 * (ym - yp) / denom, -0.5, 0.5);
        }

        const double outFrac = dOut - static_cast<double>(baseOut);
        const double chosen = static_cast<double>(baseNom + fineLo + bestIdx) + frac + outFrac;
        tp.delay[tapIn] = std::clamp(chosen, static_cast<double>(kMargin), static_cast<double>(size_ - 6));
        // Adapt window exponent between equal-power (0.5, uncorrelated/noisy) and Hann (1.0, phase-locked).
        const float rClamped = static_cast<float>(std::clamp(bestFine, 0.0, 1.0));
        tp.corrExp = 0.5f + 0.5f * rClamped;
    }

    float renderChannel(std::size_t ch, const TapPair& tp) const noexcept {
        const float w0 = 0.5f - 0.5f * std::cos(math::tau<float> * static_cast<float>(tp.phase));
        const float w1 = 1.0f - w0;
        const float g0 = w0 > 0.0f ? std::pow(w0, tp.corrExp) : 0.0f;
        const float g1 = w1 > 0.0f ? std::pow(w1, tp.corrExp) : 0.0f;
        return g0 * readLagrange6p(ch, tp.delay[0]) + g1 * readLagrange6p(ch, tp.delay[1]);
    }

    double sr_ = 48000.0;
    int32_t size_ = 0;
    int32_t mask_ = 0;
    int32_t pos_ = 0;
    std::array<std::vector<float>, 2> buf_{};
    std::array<std::array<dsp::SvfFilter, 3>, 2> aaFilter_{};
    std::array<float, 2> aaRatio_{1.0f, 1.0f};
    std::array<TapPair, 2> taps_{};
    TapPair relinkTap_{};
    bool wasLinked_ = true;
    float relinkMix_ = 1.0f;
    float relinkInc_ = 0.004f;

    // Onset detector state
    float onsetHpCoef_ = 0.96f;
    float onsetHpX_ = 0.0f;
    float onsetHpY_ = 0.0f;
    float envFastCoef_ = 0.02f;
    float envSlowCoef_ = 0.001f;
    float envFast_ = 0.0f;
    float envSlow_ = 0.0f;
    int32_t onsetAge_ = 0;
    int32_t refractory_ = 0;
    int32_t refractorySamples_ = 1920;
};

} // namespace nota::devices::shifter
