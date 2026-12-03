// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "common/EqLinearPhase.h"
#include "common/EqFilterBank.h"

#include <complex>
#include <cstddef>
#include <cstdint>
#include <nota/math/Constants.h>
#include <nota/dsp/primitives/BiquadCascade.h>
#include <nota/dsp/rt/RtAttributes.h>
#include <nota/math/Fft.h>

#include <algorithm>
#include <cmath>

namespace nota::devices {
namespace {

int32_t latencyForQuality(int q) noexcept {
    switch (std::clamp(q, 0, 3)) {
    case EqLinearPhase::Low: return 512;
    case EqLinearPhase::Med: return 1024;
    case EqLinearPhase::High: return 2048;
    default: return 4096;
    }
}

int synthSizeForQuality(int q) noexcept {
    switch (std::clamp(q, 0, 3)) {
    case EqLinearPhase::Low: return 2048;
    case EqLinearPhase::Med: return 4096;
    case EqLinearPhase::High: return 8192;
    default: return 16384;
    }
}

inline std::complex<float> cMul(std::complex<float> a, std::complex<float> b) noexcept {
    return {a.real() * b.real() - a.imag() * b.imag(), a.imag() * b.real() + a.real() * b.imag()};
}

} // namespace

void EqLinearPhase::prepare(double sr) {
    sr_ = sr > 1.0 ? sr : 44100.0;
    partFft_.resize(kPartFft);
    for (int q = 0; q < 4; ++q) synthFft_[static_cast<size_t>(q)].resize(synthSizeForQuality(q));

    for (int b = 0; b < 2; ++b) { kernelBank_[b].assign(static_cast<size_t>(kMaxParts), PartitionKernel{}); }
    fdlL_.assign(static_cast<size_t>(kMaxParts) * static_cast<size_t>(kBins), {});
    fdlR_.assign(static_cast<size_t>(kMaxParts) * static_cast<size_t>(kBins), {});

    constexpr size_t maxSynthN = 16384u;
    kaiserWin_.assign(maxSynthN, 0.0f);
    synthTime_.assign(maxSynthN, 0.0f);
    synthFreq_.assign(maxSynthN / 2u, {});
    for (auto& m : brickMag_) m.assign(maxSynthN / 2u + 1u, 0.0f);

    initialized_ = true;
    setQuality(quality_);
    reset();
}

void EqLinearPhase::reset() noexcept {
    std::fill(fdlL_.begin(), fdlL_.end(), std::complex<float>{});
    std::fill(fdlR_.begin(), fdlR_.end(), std::complex<float>{});
    inHistL_.fill(0.0f);
    inHistR_.fill(0.0f);
    inAccL_.fill(0.0f);
    inAccR_.fill(0.0f);
    outFifoL_.fill(0.0f);
    outFifoR_.fill(0.0f);
    fdlHead_ = 0;
    fifoPos_ = 0;
    crossfadeNextBlock_ = false;
}

void EqLinearPhase::setQuality(int quality) noexcept {
    const int clamped = std::clamp(quality, 0, 3);
    const int32_t newLat = latencyForQuality(clamped);
    quality_ = clamped;
    latency_ = newLat;
    // Center tap M = latency - kBlock; FIR length = 2*M + 1 <= kMaxParts * kBlock.
    const int firLen = 2 * (latency_ - kBlock) + 1;
    numParts_ = std::min(kMaxParts, (firLen + kBlock - 1) / kBlock);
}

void EqLinearPhase::buildChannelKernel(
    int bankIdx, int partCount, int synthN, int firLen, int centerTap, int chIndex, const float* magSpec) {
    auto& fft = synthFft_[static_cast<size_t>(quality_)];
    const int halfBins = synthN / 2;
    synthFreq_[0] = {magSpec[0], magSpec[halfBins]};
    for (int k = 1; k < halfBins; ++k) { synthFreq_[static_cast<size_t>(k)] = {magSpec[k], 0.0f}; }
    fft.inversePacked(synthFreq_.data(), synthTime_.data());

    const float invSynthN = 1.0f / static_cast<float>(synthN);
    const float invPartN = 1.0f / static_cast<float>(kPartFft);
    const float totalScale = invSynthN * invPartN;

    for (int p = 0; p < partCount; ++p) {
        scratchTime_.fill(0.0f);
        const int baseT = p * kBlock;
        for (int s = 0; s < kBlock; ++s) {
            const int tap = baseT + s;
            if (tap >= firLen) break;
            int srcIdx = tap - centerTap;
            if (srcIdx < 0) srcIdx += synthN;
            const float val =
                synthTime_[static_cast<size_t>(srcIdx)] * kaiserWin_[static_cast<size_t>(tap)] * totalScale;
            scratchTime_[static_cast<size_t>(s)] = val;
        }
        partFft_.forwardPacked(scratchTime_.data(), accSpecL_.data());
        auto& dst = kernelBank_[bankIdx][static_cast<size_t>(p)];
        if (chIndex == 0) dst.ll = accSpecL_;
        else if (chIndex == 1)
            dst.lr = accSpecL_;
        else if (chIndex == 2)
            dst.rl = accSpecL_;
        else
            dst.rr = accSpecL_;
    }
}

void EqLinearPhase::updateKernels(const bool* bandOn, const int* bandType, const int* bandSlope, const int* bandCh,
    const double* bandFreq, const double* bandGainDb, const double* bandQ,
    const dsp::BiquadCoeffs (*bandCoeffs)[EqFilterBank::kMaxSections], const int* bandNSec, int numBands,
    double scale) {
    if (!initialized_) return;

    const int nextBank = 1 - activeBank_;
    const int qIdx = std::clamp(quality_, 0, 3);
    const int synthN = synthSizeForQuality(qIdx);
    const int halfBins = synthN / 2;
    const int centerTap = latency_ - kBlock;
    const int firLen = 2 * centerTap + 1;

    math::Windowing::fillKaiser(kaiserWin_.data(), firLen, 7.5f, true);

    bool anyMixMatrix = false;
    for (int b = 0; b < numBands; ++b) {
        if (bandOn[b] && bandCh[b] != EqFilterBank::ChStereo) {
            anyMixMatrix = true;
            break;
        }
    }
    bankHasMatrix_[nextBank] = anyMixMatrix;

    const double binStep = sr_ / static_cast<double>(synthN);
    for (int k = 0; k <= halfBins; ++k) {
        const double fk = static_cast<double>(k) * binStep;
        const double wk = math::tau<double> * fk / sr_;
        double ll = 1.0, lr = 0.0, rl = 0.0, rr = 1.0;

        for (int b = 0; b < numBands; ++b) {
            if (!bandOn[b]) continue;
            const int ty = bandType[b];
            double h = 1.0;
            if (ty == EqFilterBank::AllPass) {
                h = 1.0; // Phase shift removed by definition in Linear Phase mode.
            } else if ((ty == EqFilterBank::LowCut || ty == EqFilterBank::HighCut) &&
                       bandSlope[b] == EqFilterBank::SlopeBrickwall) {
                const double fc = bandFreq[b];
                const double trans = std::max(binStep * 1.5, fc * 0.015);
                if (ty == EqFilterBank::LowCut) {
                    if (fk <= fc - trans) h = 0.0;
                    else if (fk >= fc + trans)
                        h = 1.0;
                    else
                        h = 0.5 - 0.5 * std::cos(math::pi<double> * (fk - (fc - trans)) / (2.0 * trans));
                } else {
                    if (fk >= fc + trans) h = 0.0;
                    else if (fk <= fc - trans)
                        h = 1.0;
                    else
                        h = 0.5 + 0.5 * std::cos(math::pi<double> * (fk - (fc - trans)) / (2.0 * trans));
                }
            } else {
                const int nSec = bandNSec[b];
                double m2 = 1.0;
                for (int s = 0; s < nSec; ++s) m2 *= EqFilterBank::magSq(bandCoeffs[b][s], wk);
                h = std::sqrt(std::max(m2, 0.0));
                if (ty == EqFilterBank::Bell && std::fabs(scale - 1.0) > 1.0e-4 && std::fabs(bandGainDb[b]) > 1.0e-5) {
                    // Scaled gain is already baked into bandCoeffs by caller.
                    (void)bandQ;
                }
            }

            const int ch = bandCh[b];
            if (ch == EqFilterBank::ChStereo) {
                ll *= h;
                lr *= h;
                rl *= h;
                rr *= h;
            } else if (ch == EqFilterBank::ChLeft) {
                ll *= h;
                lr *= h;
            } else if (ch == EqFilterBank::ChRight) {
                rl *= h;
                rr *= h;
            } else if (ch == EqFilterBank::ChMid) {
                const double a = 0.5 * (h + 1.0);
                const double c = 0.5 * (h - 1.0);
                const double nll = a * ll + c * rl;
                const double nlr = a * lr + c * rr;
                const double nrl = c * ll + a * rl;
                const double nrr = c * lr + a * rr;
                ll = nll;
                lr = nlr;
                rl = nrl;
                rr = nrr;
            } else if (ch == EqFilterBank::ChSide) {
                const double a = 0.5 * (1.0 + h);
                const double c = 0.5 * (1.0 - h);
                const double nll = a * ll + c * rl;
                const double nlr = a * lr + c * rr;
                const double nrl = c * ll + a * rl;
                const double nrr = c * lr + a * rr;
                ll = nll;
                lr = nlr;
                rl = nrl;
                rr = nrr;
            }
        }

        brickMag_[0][static_cast<size_t>(k)] = static_cast<float>(ll);
        brickMag_[1][static_cast<size_t>(k)] = static_cast<float>(lr);
        brickMag_[2][static_cast<size_t>(k)] = static_cast<float>(rl);
        brickMag_[3][static_cast<size_t>(k)] = static_cast<float>(rr);
    }

    buildChannelKernel(nextBank, numParts_, synthN, firLen, centerTap, 0, brickMag_[0].data());
    if (anyMixMatrix) {
        buildChannelKernel(nextBank, numParts_, synthN, firLen, centerTap, 1, brickMag_[1].data());
        buildChannelKernel(nextBank, numParts_, synthN, firLen, centerTap, 2, brickMag_[2].data());
        buildChannelKernel(nextBank, numParts_, synthN, firLen, centerTap, 3, brickMag_[3].data());
    } else {
        for (int p = 0; p < numParts_; ++p) {
            auto& dst = kernelBank_[nextBank][static_cast<size_t>(p)];
            dst.rr = dst.ll;
            dst.lr.fill({});
            dst.rl.fill({});
        }
    }

    activeBank_ = nextBank;
    crossfadeNextBlock_ = true;
}

void EqLinearPhase::runPartitionBlock(int bankIdx, float* outL, float* outR) NOTA_RT_SAFE {
    accSpecL_.fill({});
    accSpecR_.fill({});

    for (int p = 0; p < numParts_; ++p) {
        int slot = fdlHead_ - p;
        if (slot < 0) slot += kMaxParts;
        const size_t offset = static_cast<size_t>(slot) * static_cast<size_t>(kBins);
        const std::complex<float>* xl = fdlL_.data() + offset;
        const std::complex<float>* xr = fdlR_.data() + offset;
        const auto& kn = kernelBank_[bankIdx][static_cast<size_t>(p)];

        if (!bankHasMatrix_[bankIdx]) {
            // Packed bin 0 stores real DC in .real() and real Nyquist in .imag() — real products don't mix!
            accSpecL_[0] += std::complex<float>{xl[0].real() * kn.ll[0].real(), xl[0].imag() * kn.ll[0].imag()};
            accSpecR_[0] += std::complex<float>{xr[0].real() * kn.rr[0].real(), xr[0].imag() * kn.rr[0].imag()};
            for (int k = 1; k < kBins; ++k) {
                const size_t uk = static_cast<size_t>(k);
                accSpecL_[uk] += cMul(xl[uk], kn.ll[uk]);
                accSpecR_[uk] += cMul(xr[uk], kn.rr[uk]);
            }
        } else {
            accSpecL_[0] += std::complex<float>{
                xl[0].real() * kn.ll[0].real() + xr[0].real() * kn.lr[0].real(),
                xl[0].imag() * kn.ll[0].imag() + xr[0].imag() * kn.lr[0].imag(),
            };
            accSpecR_[0] += std::complex<float>{
                xl[0].real() * kn.rl[0].real() + xr[0].real() * kn.rr[0].real(),
                xl[0].imag() * kn.rl[0].imag() + xr[0].imag() * kn.rr[0].imag(),
            };
            for (int k = 1; k < kBins; ++k) {
                const size_t uk = static_cast<size_t>(k);
                accSpecL_[uk] += cMul(xl[uk], kn.ll[uk]) + cMul(xr[uk], kn.lr[uk]);
                accSpecR_[uk] += cMul(xl[uk], kn.rl[uk]) + cMul(xr[uk], kn.rr[uk]);
            }
        }
    }

    partFft_.inversePacked(accSpecL_.data(), scratchTime_.data());
    for (int s = 0; s < kBlock; ++s) outL[s] = scratchTime_[static_cast<size_t>(kBlock + s)];

    partFft_.inversePacked(accSpecR_.data(), scratchTime_.data());
    for (int s = 0; s < kBlock; ++s) outR[s] = scratchTime_[static_cast<size_t>(kBlock + s)];
}

void EqLinearPhase::process(float* buf, int32_t frames) NOTA_RT_SAFE {
    if (!initialized_ || !buf || frames <= 0) return;

    for (int32_t i = 0; i < frames; ++i) {
        const float inL = buf[i * 2];
        const float inR = buf[i * 2 + 1];

        const float yL = outFifoL_[static_cast<size_t>(fifoPos_)];
        const float yR = outFifoR_[static_cast<size_t>(fifoPos_)];
        buf[i * 2] = yL;
        buf[i * 2 + 1] = yR;

        inAccL_[static_cast<size_t>(fifoPos_)] = inL;
        inAccR_[static_cast<size_t>(fifoPos_)] = inR;
        ++fifoPos_;

        if (fifoPos_ == kBlock) {
            fifoPos_ = 0;
            // Shift 2*kBlock input history left by kBlock and append latest kBlock samples.
            std::copy(inHistL_.begin() + kBlock, inHistL_.end(), inHistL_.begin());
            std::copy(inAccL_.begin(), inAccL_.end(), inHistL_.begin() + kBlock);
            std::copy(inHistR_.begin() + kBlock, inHistR_.end(), inHistR_.begin());
            std::copy(inAccR_.begin(), inAccR_.end(), inHistR_.begin() + kBlock);

            fdlHead_ = (fdlHead_ + 1) % kMaxParts;
            const size_t offset = static_cast<size_t>(fdlHead_) * static_cast<size_t>(kBins);
            partFft_.forwardPacked(inHistL_.data(), fdlL_.data() + offset);
            partFft_.forwardPacked(inHistR_.data(), fdlR_.data() + offset);

            runPartitionBlock(activeBank_, outFifoL_.data(), outFifoR_.data());
            if (crossfadeNextBlock_) {
                runPartitionBlock(1 - activeBank_, altOutL_.data(), altOutR_.data());
                for (int s = 0; s < kBlock; ++s) {
                    const float t = static_cast<float>(s + 1) / static_cast<float>(kBlock);
                    outFifoL_[static_cast<size_t>(s)] =
                        altOutL_[static_cast<size_t>(s)] * (1.0f - t) + outFifoL_[static_cast<size_t>(s)] * t;
                    outFifoR_[static_cast<size_t>(s)] =
                        altOutR_[static_cast<size_t>(s)] * (1.0f - t) + outFifoR_[static_cast<size_t>(s)] * t;
                }
                crossfadeNextBlock_ = false;
            }
        }
    }
}

} // namespace nota::devices
