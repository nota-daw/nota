// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// CustomAudioEffect, audio-thread side: adopt a new program, run init / block / process,
// cross-fade a replaced program out, smooth parameters, and guard the output (non-finite
// samples, a block that took longer than it lasts, an exhausted budget). No allocation, no
// locks: the program's memory was made at load.

#include "devices/CustomAudioEffect.h"
#include "nota/math/CpuFeatures.h"

#include <algorithm>
#include <chrono>
#include <cmath>

namespace nota::customdevice {

void CustomAudioEffect::retire(LoadedProgram* p) noexcept {
    if (p != nullptr && !retired_.push(p)) {
        // The message thread has not emptied the queue: keep it running silently rather than
        // free it here. Never happens in practice (32 swaps between two UI polls).
        p->reset();
    }
}

void CustomAudioEffect::adoptPending() noexcept {
    if (pending_.load(std::memory_order_relaxed) == nullptr) return;
    if (fading_ != nullptr) {
        retire(fading_);
        fading_ = nullptr;
    }
    LoadedProgram* next = pending_.exchange(nullptr, std::memory_order_acq_rel);
    if (next == nullptr) return;
    fading_ = current_;
    fadeLeft_ = fading_ != nullptr ? fadeLength_ : 0;
    current_ = next;
}

void CustomAudioEffect::writeTap(void* self, int32_t tap, float value) noexcept {
    if (tap < 0 || tap >= kMaxTaps) return;
    Tap& t = static_cast<CustomAudioEffect*>(self)->taps_[static_cast<size_t>(tap)];
    const uint32_t w = t.written.load(std::memory_order_relaxed);
    t.data[w % kTapLength] = std::isfinite(value) ? value : 0.0f;
    t.written.store(w + 1, std::memory_order_release);
}

void CustomAudioEffect::raiseFault(Fault f, int32_t offset, float overrunMs) noexcept {
    if (fault_.load(std::memory_order_relaxed) != 0) return;
    faultOffset_.store(offset, std::memory_order_relaxed);
    faultOverrunMs_.store(overrunMs, std::memory_order_relaxed);
    faultBeat_.store(beat_, std::memory_order_relaxed);
    fault_.store(static_cast<int32_t>(f), std::memory_order_release);
}

void CustomAudioEffect::updateTargets(const LoadedProgram& p) noexcept {
    for (const auto& def : p.image().params)
        targets_[def.slot] = customdevice::paramDisplay(def, norm_[def.slot].load(std::memory_order_relaxed));
}

void CustomAudioEffect::smoothParams(LoadedProgram& p) noexcept {
    double* s = p.smoothed();
    const float* coef = p.smoothingCoefficient();
    for (const auto& def : p.image().params) {
        const double c = coef[def.slot];
        s[def.slot] = targets_[def.slot] + c * (s[def.slot] - targets_[def.slot]);
    }
}

bool CustomAudioEffect::runSample(LoadedProgram& p, Frame& f, int64_t& budget, int32_t& faultAt) noexcept {
    smoothParams(p);
    f.out[0] = f.in[0];
    f.out[1] = f.in[1];
    const EntryDef* e = p.image().entry(Role::Process);
    const bool ok = e == nullptr || runEntry(p, *e, f, budget, faultAt);
    p.advanceBuffers();
    return ok;
}

void CustomAudioEffect::setTransport(double beatStart, double samplesPerBeat, bool playing) {
    beat_ = beatStart;
    beatsPerSample_ = samplesPerBeat > 0 ? 1.0 / samplesPerBeat : 0.0;
    if (samplesPerBeat > 0) bpm_ = 60.0 * sampleRate_.load(std::memory_order_relaxed) / samplesPerBeat;
    playing_ = playing;
}

void CustomAudioEffect::setTransportInfo(const dsp::TransportInfo& info) {
    beat_ = info.ppqPosition;
    bpm_ = info.bpm > 0 ? info.bpm : 120.0;
    beatsPerSample_ = bpm_ / 60.0 / sampleRate_.load(std::memory_order_relaxed);
    playing_ = info.isPlaying;
}

void CustomAudioEffect::process(float* buf, int32_t frames) {
    if (buf == nullptr || frames <= 0) return;
    const math::ScopedNoDenormals noDenormals;
    adoptPending();
    if (resetRequested_.exchange(false, std::memory_order_acq_rel)) {
        if (current_ != nullptr) current_->reset();
        if (fading_ != nullptr) {
            retire(fading_);
            fading_ = nullptr;
        }
    }
    const bool stopped =
        current_ == nullptr || !trusted_.load(std::memory_order_relaxed) || fault_.load(std::memory_order_acquire) != 0;
    if (stopped) {
        if (fading_ != nullptr) {
            retire(fading_);
            fading_ = nullptr;
        }
        if (playing_) beat_ += beatsPerSample_ * frames;
        return; // pass the audio through
    }

    const auto started = std::chrono::steady_clock::now();
    const double sr = current_->sampleRate();
    Frame f;
    f.params = targets_.data();
    f.intrinsics.sampleRate = sr;
    f.intrinsics.tapWrite = &CustomAudioEffect::writeTap;
    f.intrinsics.tapUser = this;
    f.globals[static_cast<int>(Global::SampleRate)] = sr;
    f.globals[static_cast<int>(Global::Bpm)] = bpm_;
    f.globals[static_cast<int>(Global::Playing)] = playing_ ? 1.0 : 0.0;
    f.globals[static_cast<int>(Global::BlockSize)] = frames;
    f.globals[static_cast<int>(Global::Beat)] = beat_;

    // The backstop: the verifier bounds every entry, so this only trips on a bug.
    const int64_t perSample = std::max<int64_t>(1, current_->layout().costPerSample);
    int64_t budget = 2 * kMaxCostPerCall + 2 * perSample * frames;
    int32_t faultAt = -1;
    bool ok = true;

    updateTargets(*current_);
    if (!current_->initialised) {
        current_->initialised = true;
        if (const EntryDef* e = current_->image().entry(Role::Init)) ok = runEntry(*current_, *e, f, budget, faultAt);
    }
    if (ok)
        if (const EntryDef* e = current_->image().entry(Role::Block)) ok = runEntry(*current_, *e, f, budget, faultAt);

    int64_t fadeBudget = 2 * kMaxCostPerCall + 2 * perSample * frames;
    bool finite = true;
    for (int32_t i = 0; i < frames && ok; ++i) {
        float* s = buf + 2 * i;
        f.in[0] = s[0];
        f.in[1] = s[1];
        f.globals[static_cast<int>(Global::Beat)] = beat_;
        ok = runSample(*current_, f, budget, faultAt);
        double l = f.out[0], r = f.out[1];
        if (fading_ != nullptr) {
            const double g = static_cast<double>(fadeLeft_) / fadeLength_;
            int32_t ignored = -1;
            if (runSample(*fading_, f, fadeBudget, ignored)) {
                l = l * (1.0 - g) + f.out[0] * g;
                r = r * (1.0 - g) + f.out[1] * g;
            }
            if (--fadeLeft_ <= 0) {
                retire(fading_);
                fading_ = nullptr;
            }
        }
        s[0] = static_cast<float>(l);
        s[1] = static_cast<float>(r);
        finite = finite && std::isfinite(s[0]) && std::isfinite(s[1]); // what the engine receives
        if (playing_) beat_ += beatsPerSample_;
    }

    if (!ok) {
        raiseFault(Fault::Overrun, faultAt, 0.0f);
        return;
    }
    if (!finite) {
        std::fill(buf, buf + 2 * frames, 0.0f);
        raiseFault(Fault::NonFinite, -1, 0.0f);
        return;
    }
    // A block that took longer than it lasts made the audio drop out (FR-026), never offline.
    if (dropoutCheck_.load(std::memory_order_relaxed) && !offlineRender()) {
        const double tookMs =
            std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - started).count();
        const double lastsMs = 1000.0 * frames / sr;
        if (tookMs >= lastsMs) raiseFault(Fault::Dropout, -1, static_cast<float>(tookMs - lastsMs));
    }
}

} // namespace nota::customdevice
