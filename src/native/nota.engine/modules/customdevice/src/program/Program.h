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
    ChunkKernel chunkKernel(uint32_t site) const noexcept { return chunkKernels_[site]; }
    const Kernel* kernels() const noexcept { return kernels_.data(); }      // per call site
    const uint8_t* siteInputs() const noexcept { return siteIn_.data(); }   // per call site
    const uint8_t* siteOutputs() const noexcept { return siteOut_.data(); } // per call site

    /// An instrument's voices: each has its voice state, then its own copy of the call-site state.
    int32_t voiceCount() const noexcept { return voiceCount_; }
    double* voiceState(int32_t v) noexcept { return voiceMemory_.data() + static_cast<size_t>(v) * voiceStride_; }
    double* voiceSites(int32_t v) noexcept { return voiceState(v) + image_->voiceSlots; }
    /// A voice starting a note: its state from STAT; its call sites from zero when `sites`.
    void resetVoice(int32_t v, bool sites = true) noexcept;

    /// The per-sample entry (process, or an instrument's voice.process), or null; and whether
    /// it runs a chunk at a time (vm/Interpreter.h).
    const EntryDef* process() const noexcept { return process_; }
    bool chunked() const noexcept { return chunked_; }
    double* chunkRegisters() noexcept { return chunkRegisters_.data(); } // register * kChunk + sample
    double* smoothedChunk() noexcept { return smoothedChunk_.data(); }   // slot * kChunk + sample

    /// Back to the state a fresh load has: state from STAT, call sites and buffers zero.
    void reset() noexcept;
    /// Advance every delay buffer by one sample (after each process call).
    void advanceBuffers() noexcept {
        for (auto& b : buffers_)
            if (!b.table && ++b.head >= b.length) b.head = 0;
    }
    void advanceBuffers(int32_t samples) noexcept {
        for (auto& b : buffers_)
            if (!b.table && b.length > 0) b.head = (b.head + samples) % b.length;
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
    std::vector<ChunkKernel> chunkKernels_;
    std::vector<uint8_t> siteIn_, siteOut_;
    const EntryDef* process_ = nullptr;
    bool chunked_ = false;
    std::vector<double> voiceMemory_;
    size_t voiceStride_ = 0;
    int32_t voiceCount_ = 0;
    std::vector<double> chunkRegisters_;
    std::vector<double> smoothedChunk_;
};

} // namespace nota::customdevice
