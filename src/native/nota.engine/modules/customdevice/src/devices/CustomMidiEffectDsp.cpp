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

bool sameRoute(const dsp::NoteRoute& a, const dsp::NoteRoute& b) noexcept {
    return a.packed == b.packed && a.noteId == b.noteId;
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

// True when the note was taken (into this block or the queue): only then is its release kept.
bool CustomMidiEffect::emit(int64_t at, const dsp::MidiEv& ev) noexcept {
    // A note-off for a note this device has not started would only confuse the instrument.
    const auto p = static_cast<size_t>(ev.pitch);
    if (!ev.on && sent_[p] == 0) return false;
    if (at < clock_) at = clock_;
    if (at < clock_ + frames_) {
        dsp::MidiEv e = ev;
        e.off = static_cast<int32_t>(at - clock_);
        if (!deliver(e)) return false;
    } else {
        if (queued_ >= kQueue) {
            // A note-off that does not fit must still end its note: never let one hang.
            if (ev.on || !releaseInstead(ev)) dropped_.fetch_add(1, std::memory_order_relaxed);
            return false;
        }
        queue_[static_cast<size_t>(queued_++)] = Queued{at, ev};
    }
    if (ev.on) {
        if (sent_[p] < UINT16_MAX) ++sent_[p];
    } else
        --sent_[p];
    return true;
}

void CustomMidiEffect::orphan(const dsp::MidiEv& on) noexcept {
    if (orphansN_ >= kSounding) { // the oldest goes: a bounded list, never an allocation
        std::copy(orphans_.begin() + 1, orphans_.end(), orphans_.begin());
        --orphansN_;
    }
    orphans_[static_cast<size_t>(orphansN_++)] = Sounding{on.pitch, on.route};
}

// A note-off whose own note-on was dropped: it is used up here and ends nothing.
bool CustomMidiEffect::takeOrphan(const dsp::MidiEv& off) noexcept {
    for (int32_t i = 0; i < orphansN_; ++i) {
        const Sounding& o = orphans_[static_cast<size_t>(i)];
        if (o.pitch != off.pitch || !sameRoute(o.route, off.route)) continue;
        orphans_[static_cast<size_t>(i)] = orphans_[static_cast<size_t>(--orphansN_)];
        return true;
    }
    return false;
}

// A full queue has no room for a later note-off. If its note-on is still waiting in the queue,
// that note never starts; else the note is sounding, and it ends now instead of later.
bool CustomMidiEffect::releaseInstead(const dsp::MidiEv& off) noexcept {
    const auto p = static_cast<size_t>(off.pitch);
    for (int32_t i = queued_ - 1; i >= 0; --i) {
        const dsp::MidiEv& q = queue_[static_cast<size_t>(i)].ev;
        if (!q.on || q.pitch != off.pitch || !sameRoute(q.route, off.route)) continue;
        for (int32_t k = i + 1; k < queued_; ++k) queue_[static_cast<size_t>(k - 1)] = queue_[static_cast<size_t>(k)];
        --queued_;
        --sent_[p];
        return true;
    }
    dsp::MidiEv now = off;
    now.off = std::max(0, frames_ - 1);
    if (!deliver(now)) return false;
    --sent_[p];
    return true;
}

// The block keeps room to end every sounding note: outN_ + soundingN_ never passes the buffer,
// so a note-on that would eat a release's slot is dropped, and a release always fits.
bool CustomMidiEffect::deliver(const dsp::MidiEv& e) noexcept {
    const auto cap = static_cast<int32_t>(outBuf_.size());
    if (e.on) {
        if (soundingN_ >= kSounding || outN_ + soundingN_ + 2 > cap) {
            dropped_.fetch_add(1, std::memory_order_relaxed);
            return false;
        }
        outBuf_[static_cast<size_t>(outN_++)] = e;
        sounding_[static_cast<size_t>(soundingN_++)] = Sounding{e.pitch, e.route};
        return true;
    }
    const int32_t hit = findSounding(sounding_.data(), soundingN_, e);
    if (outN_ + soundingN_ + (hit < 0 ? 1 : 0) > cap) { // only an off that ends nothing can miss
        dropped_.fetch_add(1, std::memory_order_relaxed);
        return false;
    }
    outBuf_[static_cast<size_t>(outN_++)] = e;
    if (hit >= 0) sounding_[static_cast<size_t>(hit)] = sounding_[static_cast<size_t>(--soundingN_)];
    return true;
}

// A note-off ends the sounding note of its pitch and routing, else any of its pitch.
int32_t CustomMidiEffect::findSounding(const Sounding* notes, int32_t n, const dsp::MidiEv& off) noexcept {
    int32_t hit = -1;
    for (int32_t i = 0; i < n; ++i) {
        const Sounding& s = notes[i];
        if (s.pitch != off.pitch) continue;
        if (sameRoute(s.route, off.route)) return i;
        if (hit < 0) hit = i;
    }
    return hit;
}

// Into the caller's buffer in time order, and the sounding notes made again in that order from
// the block's start: a note-off sent before its note-on but timed after it still ends it, and
// one timed before it ends nothing (and is not sent), so the note stays known and a reset ends
// it. A note-off the caller has no room for waits for the next block, its note still known.
void CustomMidiEffect::settle(dsp::MidiEv* out, int& nOut, int maxOut) noexcept {
    // An insertion sort: stable (same-sample notes keep their order), allocation-free, and
    // quick on the nearly sorted output a block makes.
    for (int32_t i = 1; i < outN_; ++i) {
        const dsp::MidiEv e = outBuf_[static_cast<size_t>(i)];
        int32_t j = i;
        for (; j > 0 && outBuf_[static_cast<size_t>(j - 1)].off > e.off; --j)
            outBuf_[static_cast<size_t>(j)] = outBuf_[static_cast<size_t>(j - 1)];
        outBuf_[static_cast<size_t>(j)] = e;
    }
    std::copy_n(blockStart_.begin(), blockStartN_, sounding_.begin());
    soundingN_ = blockStartN_;
    carryN_ = 0;
    for (int32_t i = 0; i < outN_; ++i) {
        const dsp::MidiEv& e = outBuf_[static_cast<size_t>(i)];
        if (e.on) {
            if (nOut < maxOut && soundingN_ < kSounding) {
                out[nOut++] = e;
                sounding_[static_cast<size_t>(soundingN_++)] = Sounding{e.pitch, e.route};
            } else {
                dropped_.fetch_add(1, std::memory_order_relaxed);
                orphan(e);
            }
            continue;
        }
        const int32_t hit = findSounding(sounding_.data(), soundingN_, e);
        if (hit < 0) {
            takeOrphan(e); // its own note was dropped: nothing to end, nothing left to keep
            continue;
        }
        if (!sameRoute(sounding_[static_cast<size_t>(hit)].route, e.route) && takeOrphan(e)) continue;
        if (nOut < maxOut) {
            out[nOut++] = e;
            sounding_[static_cast<size_t>(hit)] = sounding_[static_cast<size_t>(--soundingN_)];
        } else if (carryN_ < kSounding) {
            carry_[static_cast<size_t>(carryN_++)] = e;
        }
    }
    // Note-ons sent (sounding or queued) minus queued note-offs, per pitch, as emit() needs.
    std::array<int32_t, 128> n{};
    for (int32_t i = 0; i < soundingN_; ++i) ++n[static_cast<size_t>(sounding_[static_cast<size_t>(i)].pitch)];
    for (int32_t i = 0; i < queued_; ++i) {
        const dsp::MidiEv& q = queue_[static_cast<size_t>(i)].ev;
        n[static_cast<size_t>(q.pitch)] += q.on ? 1 : -1;
    }
    for (size_t p = 0; p < n.size(); ++p) sent_[p] = static_cast<uint16_t>(std::clamp(n[p], 0, int32_t{UINT16_MAX}));
}

void CustomMidiEffect::onSend(void* self, const double* r) noexcept {
    auto& d = *static_cast<CustomMidiEffect*>(self);
    const double pitch = field(r, EventField::Pitch), vel = field(r, EventField::Velocity),
                 at = field(r, EventField::At);
    if (!std::isfinite(pitch) || !std::isfinite(vel) || !std::isfinite(at)) {
        d.dropped_.fetch_add(1, std::memory_order_relaxed);
        return;
    }
    if (pitch < -1.0 || pitch > 128.0) return; // out of the keyboard: nothing to play
    const auto p = static_cast<int32_t>(std::lround(pitch));
    if (p < 0 || p > 127) return; // checked after rounding: lround(-0.5) is −1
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
    // With no onNoteOff, a note-on onNote starts is released with its input note; one that
    // cannot be remembered for that is not played at all, so it can never hang.
    if (on && d.recording_ && d.source_ != nullptr) {
        Input* in = d.recordInto_;
        if (in == nullptr || in->n >= kPerInput) {
            d.dropped_.fetch_add(1, std::memory_order_relaxed);
            return;
        }
        // Remembered only when it was taken: a dropped note-on must not release another later.
        if (d.emit(abs, ev)) in->started[in->n++] = Started{p, abs - (d.clock_ + d.source_->off), ev.route};
        return;
    }
    d.emit(abs, ev);
}

void CustomMidiEffect::releaseAll() noexcept {
    queued_ = 0; // queued notes never start, so their queued note-offs are not needed either
    inputsN_ = 0;
    untracked_.fill(0);
    orphansN_ = 0;
    // The note-offs go after every note this block already holds, so none starts after them.
    int32_t at = 0;
    for (int32_t i = 0; i < outN_; ++i) at = std::max(at, outBuf_[static_cast<size_t>(i)].off);
    while (soundingN_ > 0) {
        const Sounding s = sounding_[static_cast<size_t>(soundingN_ - 1)];
        const int32_t before = soundingN_;
        deliver(dsp::MidiEv{at, false, s.pitch, 0.0f, 0.0f, s.route});
        if (soundingN_ == before) break; // the output is full: the next release tries again
    }
    sent_.fill(0);
    for (int32_t i = 0; i < soundingN_; ++i) ++sent_[static_cast<size_t>(sounding_[static_cast<size_t>(i)].pitch)];
}

CustomMidiEffect::Input* CustomMidiEffect::openInput(const dsp::MidiEv& e) noexcept {
    if (inputsN_ >= kInputs) {
        auto& n = untracked_[static_cast<size_t>(e.pitch)];
        if (n < UINT16_MAX) ++n;
        return nullptr;
    }
    Input& in = inputs_[static_cast<size_t>(inputsN_++)];
    in.seq = inputSeq_++;
    in.pitch = e.pitch;
    in.route = e.route;
    in.n = 0;
    return &in;
}

void CustomMidiEffect::closeInput(const dsp::MidiEv& e) noexcept {
    // The oldest held input of this pitch and routing, else the oldest of this pitch.
    int32_t hit = -1;
    bool exact = false;
    for (int32_t i = 0; i < inputsN_; ++i) {
        const Input& in = inputs_[static_cast<size_t>(i)];
        if (in.pitch != e.pitch) continue;
        const bool same = sameRoute(in.route, e.route);
        const bool older = hit >= 0 && static_cast<int32_t>(in.seq - inputs_[static_cast<size_t>(hit)].seq) < 0;
        if (hit < 0 || (same && !exact) || (same == exact && older)) {
            hit = i;
            exact = same;
        }
    }
    // An untracked input of this pitch owns this note-off unless a held input matches its routing.
    auto& untracked = untracked_[static_cast<size_t>(e.pitch)];
    if (untracked > 0 && !exact) {
        --untracked;
        return;
    }
    if (hit < 0) return;
    // Release what this note started, each as late as it started.
    const Input& in = inputs_[static_cast<size_t>(hit)];
    for (uint8_t k = 0; k < in.n; ++k) {
        const Started& s = in.started[k];
        emit(clock_ + e.off + s.delay, dsp::MidiEv{0, false, s.pitch, e.vel, 0.0f, s.route});
    }
    inputs_[static_cast<size_t>(hit)] = inputs_[static_cast<size_t>(--inputsN_)];
}

void CustomMidiEffect::passThrough(const dsp::MidiEv* in, int nIn) noexcept {
    for (int i = 0; i < nIn; ++i) {
        const dsp::MidiEv& e = in[i];
        if (e.pitch < 0 || e.pitch > 127) continue;
        emit(clock_ + e.off, e);
    }
}

bool CustomMidiEffect::runNote(const dsp::MidiEv& e, Frame& f, int64_t& budget, int32_t& faultAt) noexcept {
    const ProgramImage& img = current_->image();
    const bool releasesWithInput = img.entry(Role::OnNoteOff) == nullptr;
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
        Input* in = releasesWithInput ? openInput(e) : nullptr;
        if (const EntryDef* entry = img.entry(Role::OnNote)) {
            recording_ = releasesWithInput;
            recordInto_ = in;
            ok = runEntry(*current_, *entry, f, budget, faultAt);
            recording_ = false;
            recordInto_ = nullptr;
        } else if (!releasesWithInput || in != nullptr) {
            if (emit(clock_ + e.off, e) && in != nullptr) in->started[in->n++] = Started{e.pitch, 0, e.route};
        } else
            dropped_.fetch_add(1, std::memory_order_relaxed); // too many held notes to track
    } else if (!releasesWithInput) {
        ok = runEntry(*current_, *img.entry(Role::OnNoteOff), f, budget, faultAt);
    } else
        closeInput(e);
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
    std::copy_n(sounding_.begin(), soundingN_, blockStart_.begin());
    blockStartN_ = soundingN_;
    // What the caller had no room for last block ends its notes first.
    for (int32_t i = 0; i < carryN_; ++i) {
        dsp::MidiEv e = carry_[static_cast<size_t>(i)];
        e.off = 0;
        deliver(e);
    }
    carryN_ = 0;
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
            dsp::MidiEv e = q.ev;
            e.off = static_cast<int32_t>(std::max<int64_t>(0, q.at - clock_));
            if (!deliver(e) && e.on) orphan(e); // its release is already kept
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

    settle(out, nOut, maxOut);
    idle_.store(queued_ == 0 && soundingN_ == 0 && carryN_ == 0, std::memory_order_relaxed);
    clock_ += frames_;
}

} // namespace nota::customdevice
