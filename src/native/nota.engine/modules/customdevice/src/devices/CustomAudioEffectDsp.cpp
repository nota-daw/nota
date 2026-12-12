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
    // A fault belongs to the displaced program. Never crossfade its bad output into the fix.
    if (fault_.exchange(0, std::memory_order_acq_rel) != 0 && current_ != nullptr) {
        retire(current_);
        current_ = nullptr;
    }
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

bool CustomAudioEffect::runChunk(LoadedProgram& p, Frame& f, ChunkFrame& cf, double* outL, double* outR,
    int64_t& budget, int32_t& faultAt) noexcept {
    const int32_t n = cf.n;
    if (p.chunked()) {
        double* lanes = p.smoothedChunk();
        double* s = p.smoothed();
        const float* coef = p.smoothingCoefficient();
        for (const auto& def : p.image().params) {
            const double t = targets_[def.slot], c = coef[def.slot];
            double v = s[def.slot];
            double* lane = lanes + static_cast<ptrdiff_t>(def.slot) * kChunk;
            if (c == 0.0 || v == t) {
                std::fill_n(lane, n, t);
                s[def.slot] = t;
                continue;
            }
            for (int32_t i = 0; i < n; ++i) {
                v = t + c * (v - t);
                lane[i] = v;
            }
            s[def.slot] = v;
        }
        cf.smoothed = lanes;
        cf.out[0] = outL;
        cf.out[1] = outR;
        std::copy(cf.in[0], cf.in[0] + n, outL); // what a process() that writes nothing passes on
        std::copy(cf.in[1], cf.in[1] + n, outR);
        const bool ok = runEntryChunk(p, *p.process(), cf, budget, faultAt);
        p.advanceBuffers(n);
        return ok;
    }
    const EntryDef* e = p.process();
    for (int32_t i = 0; i < n; ++i) {
        f.in[0] = cf.in[0][i];
        f.in[1] = cf.in[1][i];
        f.globals[static_cast<int>(Global::Beat)] = cf.beat[i];
        smoothParams(p);
        f.out[0] = f.in[0];
        f.out[1] = f.in[1];
        if (e != nullptr && !runEntry(p, *e, f, budget, faultAt)) return false;
        p.advanceBuffers();
        outL[i] = f.out[0];
        outR[i] = f.out[1];
    }
    return true;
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
        load_.store(0.0f, std::memory_order_relaxed);
        if (fading_ != nullptr) {
            retire(fading_);
            fading_ = nullptr;
        }
        if (playing_) beat_ += beatsPerSample_ * frames;
        return; // pass the audio through
    }

    // The clock is read only when a dropout is to be blamed: in real time, never offline.
    const bool timed = dropoutCheck_.load(std::memory_order_relaxed) && !offlineRender();
    const auto started = timed ? std::chrono::steady_clock::now() : std::chrono::steady_clock::time_point{};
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
    float poison = 0.0f; // stays 0 while every sample is finite (x * 0 is NaN for inf and NaN)
    Scratch& x = scratch_;
    ChunkFrame cf;
    cf.params = targets_.data();
    cf.intrinsics = f.intrinsics;
    std::copy(std::begin(f.globals), std::end(f.globals), std::begin(cf.globals));
    cf.in[0] = x.inL.data();
    cf.in[1] = x.inR.data();
    cf.in[2] = cf.in[3] = x.zero.data();
    cf.beat = x.beat.data();
    for (int32_t start = 0; start < frames && ok; start += kChunk) {
        const int32_t n = std::min(kChunk, frames - start);
        float* s = buf + 2 * start;
        cf.n = n;
        const double step = playing_ ? beatsPerSample_ : 0.0;
        for (int32_t i = 0; i < n; ++i) {
            x.inL[static_cast<size_t>(i)] = s[2 * i];
            x.inR[static_cast<size_t>(i)] = s[2 * i + 1];
            x.beat[static_cast<size_t>(i)] = beat_ + step * i;
        }
        ok = runChunk(*current_, f, cf, x.outL.data(), x.outR.data(), budget, faultAt);
        if (!ok) break;
        if (fading_ != nullptr) {
            int32_t ignored = -1;
            const bool fadeOk = runChunk(*fading_, f, cf, x.fadeL.data(), x.fadeR.data(), fadeBudget, ignored);
            for (int32_t i = 0; i < n && fading_ != nullptr; ++i) {
                const auto at = static_cast<size_t>(i);
                if (fadeOk) {
                    const double g = static_cast<double>(fadeLeft_) / fadeLength_;
                    x.outL[at] = x.outL[at] * (1.0 - g) + x.fadeL[at] * g;
                    x.outR[at] = x.outR[at] * (1.0 - g) + x.fadeR[at] * g;
                }
                if (--fadeLeft_ <= 0) {
                    retire(fading_);
                    fading_ = nullptr;
                }
            }
        }
        for (int32_t i = 0; i < n; ++i) { // checked as the engine receives it: as float
            const auto l = static_cast<float>(x.outL[static_cast<size_t>(i)]);
            const auto r = static_cast<float>(x.outR[static_cast<size_t>(i)]);
            s[2 * i] = l;
            s[2 * i + 1] = r;
            poison += l * 0.0f + r * 0.0f;
        }
        beat_ += step * n;
    }

    if (!ok) {
        raiseFault(Fault::Overrun, faultAt, 0.0f);
        return;
    }
    if (poison != 0.0f || poison != poison) {
        std::fill(buf, buf + 2 * frames, 0.0f);
        raiseFault(Fault::NonFinite, -1, 0.0f);
        return;
    }
    // A block that took longer than it lasts made the audio drop out (FR-026), never offline.
    if (timed) {
        const double tookMs =
            std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - started).count();
        const double lastsMs = 1000.0 * frames / sr;
        // The editor's CPU chip: a one-pole average over about 20 blocks.
        const float share = static_cast<float>(tookMs / lastsMs);
        const float was = load_.load(std::memory_order_relaxed);
        load_.store(was + 0.05f * (share - was), std::memory_order_relaxed);
        if (tookMs >= lastsMs) raiseFault(Fault::Dropout, -1, static_cast<float>(tookMs - lastsMs));
    }
}

} // namespace nota::customdevice
