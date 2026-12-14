// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// CustomMidiEffect, audio-thread side: adopt a new program (releasing the old one's notes),
// run onTick and the note entries, place each send() now or in the queue, and keep track of
// the notes it holds. No allocation, no locks.

#include "devices/CustomMidiEffect.h"

#include <algorithm>
#include <chrono>
#include <cmath>

namespace nota::customdevice {

namespace {

constexpr double field(const double* r, EventField f) noexcept {
    return r[static_cast<int>(f)];
}

int32_t channelOf(const dsp::NoteRoute& r) noexcept {
    return r.valid() ? r.channel() : 1;
}

} // namespace

void CustomMidiEffect::adoptPending() noexcept {
    if (!hasPending()) return;
    LoadedProgram* next = takePending();
    if (next == nullptr) return;
    takeFault(); // a fault belongs to the displaced program
    // The old program's notes end now; what it queued for later never plays (FR-023).
    releaseAll();
    if (current_ != nullptr) retire(current_);
    current_ = next;
}

void CustomMidiEffect::emit(int64_t at, const dsp::MidiEv& ev) noexcept {
    // A note-off for a note this device does not hold would only confuse the instrument.
    const auto p = static_cast<size_t>(ev.pitch);
    if (!ev.on && held_[p] == 0) return;
    if (at < clock_) at = clock_;
    if (at < clock_ + frames_) {
        if (outN_ >= static_cast<int32_t>(outBuf_.size())) {
            dropped_.fetch_add(1, std::memory_order_relaxed);
            return;
        }
        dsp::MidiEv e = ev;
        e.off = static_cast<int32_t>(at - clock_);
        outBuf_[static_cast<size_t>(outN_++)] = e;
    } else {
        if (queued_ >= kQueue) {
            dropped_.fetch_add(1, std::memory_order_relaxed);
            return;
        }
        queue_[static_cast<size_t>(queued_++)] = Queued{at, ev};
    }
    // Held counts follow what is sent, queued or not, so a release covers every note started.
    if (ev.on) {
        if (held_[p] < UINT16_MAX) ++held_[p];
        heldRoute_[p] = ev.route;
    } else
        --held_[p];
}

void CustomMidiEffect::onSend(void* self, const double* r) noexcept {
    auto& d = *static_cast<CustomMidiEffect*>(self);
    const double pitch = field(r, EventField::Pitch), vel = field(r, EventField::Velocity),
                 at = field(r, EventField::At);
    if (!std::isfinite(pitch) || !std::isfinite(vel) || !std::isfinite(at)) {
        d.dropped_.fetch_add(1, std::memory_order_relaxed);
        return;
    }
    const auto p = static_cast<int32_t>(std::lround(pitch));
    if (p < 0 || p > 127) return; // out of the keyboard: nothing to play
    const bool on = field(r, EventField::On) != 0.0;
    dsp::MidiEv ev{};
    ev.on = on;
    ev.pitch = p;
    ev.vel =
        on ? std::clamp(static_cast<float>(vel), 1.0f / 127.0f, 1.0f) : std::clamp(static_cast<float>(vel), 0.0f, 1.0f);
    ev.dur = 0.0f;
    ev.route = d.source_ != nullptr ? d.source_->route : dsp::NoteRoute{};
    const double offset = std::clamp(at, 0.0, 1e9);
    const int64_t abs = d.clock_ + static_cast<int64_t>(std::llround(offset));
    // A note-on onNote starts is released with its input note when there is no onNoteOff.
    if (on && d.recording_ && d.source_ != nullptr) {
        const auto src = static_cast<size_t>(d.source_->pitch);
        if (d.startedN_[src] < kPerInput)
            d.started_[src][d.startedN_[src]++] = Started{p, abs - (d.clock_ + d.source_->off), ev.route};
    }
    d.emit(abs, ev);
}

void CustomMidiEffect::releaseAll() noexcept {
    queued_ = 0; // queued notes never start; queued note-offs are covered below
    for (size_t p = 0; p < held_.size(); ++p) {
        while (held_[p] > 0) {
            dsp::MidiEv off{0, false, static_cast<int32_t>(p), 0.0f, 0.0f, heldRoute_[p]};
            const uint16_t before = held_[p];
            emit(clock_, off);
            if (held_[p] == before) break; // the output was full
        }
    }
    startedN_.fill(0);
}

void CustomMidiEffect::passThrough(const dsp::MidiEv* in, int nIn) noexcept {
    for (int i = 0; i < nIn; ++i) {
        const dsp::MidiEv& e = in[i];
        if (e.pitch < 0 || e.pitch > 127) continue;
        emit(clock_ + e.off, e);
    }
}

bool CustomMidiEffect::runNote(const dsp::MidiEv& e, Frame& f, int64_t& budget, int32_t& faultAt) noexcept {
    const auto src = static_cast<size_t>(e.pitch);
    const ProgramImage& img = current_->image();
    f.event[static_cast<int>(EventField::On)] = e.on ? 1.0 : 0.0;
    f.event[static_cast<int>(EventField::Pitch)] = e.pitch;
    f.event[static_cast<int>(EventField::Velocity)] = e.vel;
    f.event[static_cast<int>(EventField::Channel)] = channelOf(e.route);
    f.event[static_cast<int>(EventField::At)] = e.off;
    f.event[static_cast<int>(EventField::Id)] = e.route.noteId;
    f.globals[static_cast<int>(Global::Beat)] = beat_ + beatsPerSample_ * e.off;
    source_ = &e;
    bool ok = true;
    if (e.on) {
        startedN_[src] = 0;
        if (const EntryDef* entry = img.entry(Role::OnNote)) {
            recording_ = true;
            ok = runEntry(*current_, *entry, f, budget, faultAt);
            recording_ = false;
        } else {
            emit(clock_ + e.off, e);
            startedN_[src] = 1;
            started_[src][0] = Started{e.pitch, 0, e.route};
        }
    } else if (const EntryDef* entry = img.entry(Role::OnNoteOff)) {
        ok = runEntry(*current_, *entry, f, budget, faultAt);
    } else {
        // Release what this note started, each as late as it started.
        for (uint8_t k = 0; k < startedN_[src]; ++k) {
            const Started& s = started_[src][k];
            emit(clock_ + e.off + s.delay, dsp::MidiEv{0, false, s.pitch, e.vel, 0.0f, s.route});
        }
        startedN_[src] = 0;
    }
    source_ = nullptr;
    return ok;
}

void CustomMidiEffect::process(const dsp::MidiEv* in, int nIn, dsp::MidiEv* out, int& nOut, int maxOut, int32_t frames,
    double beatStart, double spb, bool playing) {
    nOut = 0;
    frames_ = std::max<int32_t>(0, frames);
    beat_ = beatStart;
    beatsPerSample_ = playing && spb > 0 ? 1.0 / spb : 0.0;
    outN_ = 0;
    adoptPending();
    if (takeReset()) {
        releaseAll();
        if (current_ != nullptr) current_->reset();
    }
    if (releaseRequested_.exchange(false, std::memory_order_acq_rel)) releaseAll();

    // What was queued for this block plays first (kept in order of arrival).
    int32_t keep = 0;
    for (int32_t i = 0; i < queued_; ++i) {
        const Queued& q = queue_[static_cast<size_t>(i)];
        if (q.at < clock_ + frames_) {
            if (outN_ < static_cast<int32_t>(outBuf_.size())) {
                dsp::MidiEv e = q.ev;
                e.off = static_cast<int32_t>(std::max<int64_t>(0, q.at - clock_));
                outBuf_[static_cast<size_t>(outN_++)] = e;
            } else
                dropped_.fetch_add(1, std::memory_order_relaxed);
        } else
            queue_[static_cast<size_t>(keep++)] = q;
    }
    queued_ = keep;

    const bool running = current_ != nullptr && trusted() && !faulted() && !bypassed();
    if (!running) {
        if (wasRunning_) releaseAll(); // stopped, bypassed or untrusted: nothing it started hangs
        wasRunning_ = false;
        setLoad(0.0f);
        passThrough(in, nIn);
    } else {
        wasRunning_ = true;
        const bool timed = dropoutCheck() && !offlineRender();
        const auto started = timed ? std::chrono::steady_clock::now() : std::chrono::steady_clock::time_point{};
        const double sr = current_->sampleRate();
        Frame f;
        updateTargets(*current_);
        std::copy(targets_.begin(), targets_.end(), current_->smoothed()); // events need no smoothing
        f.params = targets_.data();
        f.send = &CustomMidiEffect::onSend;
        f.sendUser = this;
        f.intrinsics.sampleRate = sr;
        f.intrinsics.tapWrite = &CustomDeviceCore::writeTap;
        f.intrinsics.tapUser = static_cast<CustomDeviceCore*>(this);
        f.globals[static_cast<int>(Global::SampleRate)] = sr;
        f.globals[static_cast<int>(Global::Bpm)] = spb > 0 ? 60.0 * sr / spb : 120.0;
        f.globals[static_cast<int>(Global::Playing)] = playing ? 1.0 : 0.0;
        f.globals[static_cast<int>(Global::BlockSize)] = frames_;
        f.globals[static_cast<int>(Global::Beat)] = beat_;

        // The backstop: the verifier bounds every entry, so this only trips on a bug.
        int64_t budget = 2 * kMaxCostPerCall * (2 + static_cast<int64_t>(nIn));
        int32_t faultAt = -1;
        bool ok = true;
        const ProgramImage& img = current_->image();
        if (!current_->initialised) {
            current_->initialised = true;
            if (const EntryDef* e = img.entry(Role::Init)) ok = runEntry(*current_, *e, f, budget, faultAt);
        }
        if (ok)
            if (const EntryDef* e = img.entry(Role::OnTick)) {
                std::fill(std::begin(f.event), std::end(f.event), 0.0);
                f.event[static_cast<int>(EventField::TickFrom)] = beat_;
                f.event[static_cast<int>(EventField::TickTo)] = beat_ + beatsPerSample_ * frames_;
                ok = runEntry(*current_, *e, f, budget, faultAt);
            }
        for (int i = 0; i < nIn && ok; ++i) {
            const dsp::MidiEv& e = in[i];
            if (e.pitch < 0 || e.pitch > 127) continue;
            ok = runNote(e, f, budget, faultAt);
        }
        if (!ok) {
            raiseFault(Fault::Overrun, faultAt, 0.0f, beat_);
            releaseAll();
            wasRunning_ = false;
        }
        if (timed) {
            const double tookMs =
                std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - started).count();
            const double lastsMs = frames_ > 0 ? 1000.0 * frames_ / sr : 1.0;
            const float was = load();
            setLoad(was + 0.05f * (static_cast<float>(tookMs / lastsMs) - was));
            if (tookMs >= lastsMs) {
                raiseFault(Fault::Dropout, -1, static_cast<float>(tookMs - lastsMs), beat_);
                releaseAll();
                wasRunning_ = false;
            }
        }
    }

    // Into the caller's buffer in time order (a stable sort: same-sample notes keep their order).
    std::stable_sort(outBuf_.begin(), outBuf_.begin() + outN_,
        [](const dsp::MidiEv& a, const dsp::MidiEv& b) { return a.off < b.off; });
    for (int32_t i = 0; i < outN_ && nOut < maxOut; ++i) out[nOut++] = outBuf_[static_cast<size_t>(i)];
    if (outN_ > nOut) dropped_.fetch_add(outN_ - nOut, std::memory_order_relaxed);
    bool holding = queued_ > 0;
    for (uint16_t h : held_) holding = holding || h > 0;
    idle_.store(!holding, std::memory_order_relaxed);
    clock_ += frames_;
}

} // namespace nota::customdevice
