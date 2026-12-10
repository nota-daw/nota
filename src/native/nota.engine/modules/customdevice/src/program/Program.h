// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// LoadedProgram — a verified program image plus one instance's memory: the register file,
// device state, call-site state and buffers, all allocated on the message thread at load.
// The audio thread only reads the image and writes this memory.

#pragma once

#include "intrinsics/IntrinsicRegistry.h"
#include "nota/customdevice/CustomDeviceApi.h"
#include "program/Format.h"
#include "program/Verifier.h"

#include <memory>
#include <vector>

namespace nota::customdevice {

struct BufferView {
    float* data = nullptr; // channel-major: channel k starts at data + k * length
    int64_t length = 0;
    int64_t head = 0; // delay buffers: where the next sample is written
    uint8_t channels = 1;
    bool table = false;
};

class LoadedProgram {
  public:
    LoadedProgram(std::shared_ptr<const ProgramImage> image, const VerifiedLayout& layout, double sampleRate);

    const ProgramImage& image() const noexcept { return *image_; }
    const std::shared_ptr<const ProgramImage>& shared() const noexcept { return image_; }
    const VerifiedLayout& layout() const noexcept { return layout_; }
    double sampleRate() const noexcept { return sampleRate_; }

    double* registers() noexcept { return registers_.data(); }
    double* state() noexcept { return state_.data(); } // device state
    double* siteState() noexcept { return state_.data() + image_->deviceSlots; }
    BufferView* buffers() noexcept { return buffers_.data(); }
    double* smoothed() noexcept { return smoothed_.data(); }              // per slot, display units
    float* smoothingCoefficient() noexcept { return smoothCoef_.data(); } // per slot, per sample
    const Kernel* kernels() const noexcept { return kernels_.data(); }    // per call site

    /// Back to the state a fresh load has: state from STAT, call sites and buffers zero.
    void reset() noexcept;
    /// Advance every delay buffer by one sample (after each process call).
    void advanceBuffers() noexcept {
        for (auto& b : buffers_)
            if (!b.table && ++b.head >= b.length) b.head = 0;
    }
    bool initialised = false; // init() ran on the audio thread

  private:
    std::shared_ptr<const ProgramImage> image_;
    VerifiedLayout layout_;
    double sampleRate_;
    std::vector<double> registers_;
    std::vector<double> state_;
    std::vector<float> bufferData_;
    std::vector<BufferView> buffers_;
    std::vector<double> smoothed_;
    std::vector<float> smoothCoef_;
    std::vector<Kernel> kernels_;
};

} // namespace nota::customdevice
