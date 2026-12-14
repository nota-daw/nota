// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "program/Program.h"

#include "intrinsics/IntrinsicRegistry.h"
#include "vm/Interpreter.h"

#include <algorithm>
#include <cmath>

namespace nota::customdevice {

LoadedProgram::LoadedProgram(std::shared_ptr<const ProgramImage> image, const VerifiedLayout& layout, double sampleRate)
    : image_(std::move(image)), layout_(layout), sampleRate_(sampleRate) {
    const auto& img = *image_;
    registers_.assign(kMaxRegisters, 0.0); // every 8-bit field addresses a register, used or not
    state_.assign(static_cast<size_t>(img.deviceSlots) + layout.siteSlots, 0.0);
    int64_t total = 0;
    for (const auto& b : img.buffers) total += bufferLength(b, sampleRate) * b.channels;
    bufferData_.assign(static_cast<size_t>(total), 0.0f);
    float* at = bufferData_.data();
    for (const auto& b : img.buffers) {
        BufferView v;
        v.data = at;
        v.length = bufferLength(b, sampleRate);
        v.channels = b.channels;
        v.table = b.type == 1;
        at += v.length * b.channels;
        buffers_.push_back(v);
    }
    smoothed_.assign(kMaxParams, 0.0);
    smoothCoef_.assign(kMaxParams, 0.0f);
    for (const auto& p : img.params) {
        smoothed_[p.slot] = p.def;
        const double ms = std::max(0.1, static_cast<double>(p.smoothingMs));
        smoothCoef_[p.slot] = p.smoothed ? static_cast<float>(std::exp(-1000.0 / (ms * sampleRate))) : 0.0f;
    }
    const auto& reg = IntrinsicRegistry::instance();
    for (const auto& site : img.sites) {
        const Intrinsic* fn = reg.find(site.intrinsic);
        kernels_.push_back(fn->kernel);
        chunkKernels_.push_back(fn->chunk);
        siteIn_.push_back(fn->inputs());
        siteOut_.push_back(fn->outputs);
    }
    if (img.kind == 2) {
        voiceCount_ = img.voices;
        voiceStride_ = static_cast<size_t>(img.voiceSlots) + layout.siteSlots;
        voiceMemory_.assign(voiceStride_ * static_cast<size_t>(voiceCount_), 0.0);
    }
    process_ = img.entry(Role::Process);
    if (process_ == nullptr) process_ = img.entry(Role::VoiceProcess);
    chunked_ = process_ != nullptr && chunkable(img, *process_);
    if (chunked_) {
        chunkRegisters_.assign(static_cast<size_t>(process_->registers) * kChunk, 0.0);
        smoothedChunk_.assign(static_cast<size_t>(kMaxParams) * kChunk, 0.0);
    }
    reset();
}

void LoadedProgram::reset() noexcept {
    const auto& img = *image_;
    std::fill(state_.begin(), state_.end(), 0.0);
    std::copy(img.stateInit.begin(), img.stateInit.end(), state_.begin());
    std::fill(bufferData_.begin(), bufferData_.end(), 0.0f);
    for (size_t i = 0; i < buffers_.size(); ++i) {
        buffers_[i].head = 0;
        const auto& init = img.buffers[i].init;
        std::copy(init.begin(), init.end(), buffers_[i].data);
    }
    std::fill(registers_.begin(), registers_.end(), 0.0);
    std::fill(chunkRegisters_.begin(), chunkRegisters_.end(), 0.0);
    for (int32_t v = 0; v < voiceCount_; ++v) resetVoice(v, true);
    initialised = false;
}

void LoadedProgram::resetVoice(int32_t v, bool sites) noexcept {
    double* s = voiceState(v);
    const auto& init = image_->voiceInit;
    std::copy(init.begin(), init.end(), s);
    if (sites) std::fill(s + init.size(), s + voiceStride_, 0.0);
}

void LoadedProgramDeleter::operator()(LoadedProgram* p) const noexcept {
    std::default_delete<LoadedProgram>{}(p);
}

ProgramPtr loadProgram(const uint8_t* bytes, int32_t length, double sampleRate, LoadError& error) {
    error = {};
    auto img = std::make_shared<ProgramImage>();
    if (!parseProgram(bytes, length, *img, error)) return nullptr;
    VerifiedLayout layout;
    const double sr = sampleRate > 0 ? sampleRate : 48000.0;
    if (!verifyProgram(*img, sr, layout, error)) return nullptr;
    return ProgramPtr(std::make_unique<LoadedProgram>(std::move(img), layout, sr).release());
}

std::string intrinsicsJson(int32_t kind) {
    return IntrinsicRegistry::instance().json(kind);
}

} // namespace nota::customdevice
