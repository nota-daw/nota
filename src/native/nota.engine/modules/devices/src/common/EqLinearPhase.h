// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// EqLinearPhase — uniform-partitioned (UPOLS) zero-allocation linear-phase FIR EQ processor
// with exact PDC latency (Low=512, Med=1024, High=2048, Max=4096) and full M/S + L/R matrix.

#pragma once

#include "common/EqFilterBank.h"
#include <nota/dsp/rt/RtAttributes.h>
#include <nota/math/Fft.h>

#include <array>
#include <complex>
#include <cstdint>
#include <vector>

namespace nota::devices {

class EqLinearPhase {
  public:
    static constexpr int kBlock = 128;          // Streaming FIFO hop/block (128 samples)
    static constexpr int kPartFft = kBlock * 2; // 256-pt overlap-save partition FFT
    static constexpr int kBins = kPartFft / 2;  // 128 packed complex bins
    static constexpr int kMaxLatency = 4096;
    static constexpr int kMaxParts = (kMaxLatency * 2) / kBlock; // 64 partitions max (up to 8192 taps)

    enum Quality { Low = 0, Med = 1, High = 2, Max = 3 };

    EqLinearPhase() = default;

    /// Pre-allocate all FFT, FDL, and kernel bank storage off the audio thread.
    void prepare(double sr);

    /// Reset delay lines and FIFOs without releasing memory.
    void reset() noexcept;

    /// Configure quality tier (0..3 -> 512 / 1024 / 2048 / 4096 latency samples).
    void setQuality(int quality) noexcept;
    int quality() const noexcept { return quality_; }
    int32_t latencySamples() const noexcept { return latency_; }

    /// Update linear-phase FIR kernels from the active band list (rebuilds in pre-allocated scratch).
    void updateKernels(const bool* bandOn, const int* bandType, const int* bandSlope, const int* bandCh,
        const double* bandFreq, const double* bandGainDb, const double* bandQ,
        const dsp::BiquadCoeffs (*bandCoeffs)[EqFilterBank::kMaxSections], const int* bandNSec, int numBands,
        double scale);

    /// Process interleaved stereo audio in-place with exact `latencySamples()` delay.
    void process(float* buf, int32_t frames) NOTA_RT_SAFE;

  private:
    struct PartitionKernel {
        std::array<std::complex<float>, kBins> ll{};
        std::array<std::complex<float>, kBins> lr{};
        std::array<std::complex<float>, kBins> rl{};
        std::array<std::complex<float>, kBins> rr{};
    };

    void runPartitionBlock(int bankIdx, float* outL, float* outR) NOTA_RT_SAFE;
    void buildChannelKernel(
        int bankIdx, int partCount, int synthN, int firLen, int centerTap, int chIndex, const float* magSpec);

    double sr_ = 44100.0;
    int quality_ = Med;
    int32_t latency_ = 1024;
    int numParts_ = 15;
    int activeBank_ = 0;
    bool crossfadeNextBlock_ = false;
    bool bankHasMatrix_[2]{};
    bool initialized_ = false;

    // Partition FFT + synthesis FFTs (one per power-of-2 quality size up to 16384, pre-allocated in prepare)
    math::RealFft partFft_{};
    std::array<math::RealFft, 4> synthFft_{};

    // Double-buffered kernel partitions (`[2][kMaxParts]`)
    std::vector<PartitionKernel> kernelBank_[2];

    // Frequency delay line `[2 = L/R][kMaxParts][kBins]` stored flattened as `[part * kBins + bin]`
    std::vector<std::complex<float>> fdlL_;
    std::vector<std::complex<float>> fdlR_;
    int fdlHead_ = 0;

    // Input overlap-save 2*kBlock sliding buffers + streaming output FIFOs
    std::array<float, kPartFft> inHistL_{};
    std::array<float, kPartFft> inHistR_{};
    std::array<float, kBlock> inAccL_{};
    std::array<float, kBlock> inAccR_{};
    std::array<float, kBlock> outFifoL_{};
    std::array<float, kBlock> outFifoR_{};
    int fifoPos_ = 0;

    // Pre-allocated RT scratch buffers (0 heap allocations in audio/update path)
    std::array<float, kPartFft> scratchTime_{};
    std::array<float, kBlock> altOutL_{};
    std::array<float, kBlock> altOutR_{};
    std::array<std::complex<float>, kBins> accSpecL_{};
    std::array<std::complex<float>, kBins> accSpecR_{};
    std::vector<float> kaiserWin_{};
    std::vector<float> synthTime_{};
    std::vector<std::complex<float>> synthFreq_{};
    std::vector<float> brickMag_[4]{}; // LL, LR, RL, RR
};

} // namespace nota::devices
