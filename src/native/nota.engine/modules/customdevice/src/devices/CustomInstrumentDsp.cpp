// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// CustomInstrument, audio-thread side: adopt a new program and samples, start, release and
// steal voices, run voice.process for every sounding voice (a chunk at a time when the program
// allows it), fade a replaced program's voices out, and guard the output (non-finite samples, a
// block that took longer than it lasts, an exhausted budget). No allocation, no locks.

#include "devices/CustomInstrument.h"
#include "nota/math/CpuFeatures.h"

#include <algorithm>
#include <chrono>
#include <cmath>

namespace nota::customdevice {

namespace {

constexpr double kSilence = 1e-5;      // about −100 dBFS
constexpr double kQuietSeconds = 0.05; // a released voice silent this long ends

void smoothStep(LoadedProgram& p, const double* targets) noexcept {
    double* s = p.smoothed();
    const float* coef = p.smoothingCoefficient();
    for (const auto& def : p.image().params) {
        const double c = coef[def.slot];
        s[def.slot] = targets[def.slot] + c * (s[def.slot] - targets[def.slot]);
    }
}

// Every smoothed parameter's n values for this chunk, into the program's lanes.
const double* smoothLanes(LoadedProgram& p, const double* targets, int32_t n) noexcept {
    double* lanes = p.smoothedChunk();
    double* s = p.smoothed();
    const float* coef = p.smoothingCoefficient();
    for (const auto& def : p.image().params) {
        const double t = targets[def.slot], c = coef[def.slot];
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
    return lanes;
}

} // namespace

void CustomInstrument::adoptSamples() noexcept {
    for (int32_t i = 0; i < kMaxSamples; ++i) {
        const auto at = static_cast<size_t>(i);
        const SampleData* s = pendingSample_[at].load(std::memory_order_seq_cst);
        if (s == nullptr) continue;
        activeSample_[at].store(s, std::memory_order_seq_cst);
        pendingSample_[at].compare_exchange_strong(s, nullptr, std::memory_order_seq_cst);
        views_[at] = s->view;
    }
    sampleEpoch_.fetch_add(1, std::memory_order_seq_cst);
}

void CustomInstrument::adoptPending() noexcept {
    if (!hasPending()) return;
    if (fading_ != nullptr) {
        retire(fading_);
        fading_ = nullptr;
    }
    LoadedProgram* next = takePending();
    if (next == nullptr) return;
    // A fault belongs to the displaced program: never fade its bad output into the fix.
    if (takeFault() && current_ != nullptr) {
        retire(current_);
        current_ = nullptr;
        voices_ = Voices{};
    }
    fading_ = current_;
    fadeVoices_ = voices_;
    fadeTargets_ = targets_; // still the displaced program's: updateTargets last ran for it
    fadeLength_ = std::max(1, static_cast<int32_t>(next->sampleRate() * 0.01));
    fadeLeft_ = fading_ != nullptr ? fadeLength_ : 0;
    voices_ = Voices{};
    current_ = next;
}

void CustomInstrument::fillNote(const Voice& v, double* event) const noexcept {
    event[static_cast<int>(NoteField::Pitch)] = v.pitch;
    event[static_cast<int>(NoteField::Hz)] = 440.0 * std::exp2((v.pitch + v.bend - 69.0) / 12.0);
    event[static_cast<int>(NoteField::Velocity)] = v.velocity;
    event[static_cast<int>(NoteField::Gate)] = v.released ? 0.0 : 1.0;
    event[static_cast<int>(NoteField::Pressure)] = v.pressure;
    event[static_cast<int>(NoteField::Slide)] = v.slide;
}

Frame CustomInstrument::frameFor(LoadedProgram& p) noexcept {
    Frame f;
    const double sr = p.sampleRate();
    f.params = targets_.data();
    f.intrinsics.sampleRate = sr;
    f.intrinsics.tapWrite = &CustomDeviceCore::writeTap;
    f.intrinsics.tapUser = static_cast<CustomDeviceCore*>(this);
    f.intrinsics.samples = views_.data();
    f.globals[static_cast<int>(Global::SampleRate)] = sr;
    f.globals[static_cast<int>(Global::Bpm)] = bpm_;
    f.globals[static_cast<int>(Global::Playing)] = playing_ ? 1.0 : 0.0;
    f.globals[static_cast<int>(Global::Beat)] = beat_;
    return f;
}

bool CustomInstrument::runVoiceEntry(LoadedProgram& p, int32_t index, Role role) noexcept {
    int64_t budget = 2 * kMaxCostPerCall;
    int32_t faultAt = -1;
    Frame f = frameFor(p);
    if (!p.initialised) {
        p.initialised = true;
        if (const EntryDef* e = p.image().entry(Role::Init); e != nullptr && !runEntry(p, *e, f, budget, faultAt)) {
            raiseFault(Fault::Overrun, faultAt, 0.0f, beat_);
            return false;
        }
    }
    const EntryDef* e = p.image().entry(role);
    if (e == nullptr) return true;
    budget = 2 * kMaxCostPerCall;
    fillNote(voices_[static_cast<size_t>(index)], f.event);
    f.siteState = p.voiceSites(index);
    f.voice = p.voiceState(index);
    if (runEntry(p, *e, f, budget, faultAt)) return true;
    raiseFault(Fault::Overrun, faultAt, 0.0f, beat_);
    return false;
}

// The built-in instruments' rule (dsp::PolyVoiceManager): a held pitch retriggers its own
// voice, then a free voice, then the oldest released voice, then the oldest.
int32_t CustomInstrument::pickVoice(int32_t pitch) noexcept {
    const int32_t n = current_->voiceCount();
    for (int32_t i = 0; i < n; ++i) {
        const Voice& v = voices_[static_cast<size_t>(i)];
        if (v.active && v.pitch == pitch && !v.released) return i;
    }
    for (int32_t i = 0; i < n; ++i)
        if (!voices_[static_cast<size_t>(i)].active) return i;
    int32_t best = 0;
    for (int32_t i = 1; i < n; ++i) {
        const Voice& v = voices_[static_cast<size_t>(i)];
        const Voice& b = voices_[static_cast<size_t>(best)];
        if ((v.released && !b.released) || (v.released == b.released && v.order < b.order)) best = i;
    }
    return best;
}

void CustomInstrument::noteOn(int32_t pitch, float velocity) {
    adoptPending();
    adoptSamples(); // a note can come before render(): its noteOn must read the samples loaded now
    applyReset();   // and a reset asked for before it must not end the voice it starts
    if (current_ == nullptr || !trusted() || faulted() || pitch < 0 || pitch > 127) return;
    updateTargets(*current_);
    const int32_t i = pickVoice(pitch);
    Voice& v = voices_[static_cast<size_t>(i)];
    v = Voice{};
    v.active = true;
    v.pitch = pitch;
    v.velocity = std::clamp(std::isfinite(velocity) ? static_cast<double>(velocity) : 0.0, 0.0, 1.0);
    v.order = ++order_;
    v.bend = channel_[0];
    v.pressure = channel_[1];
    v.slide = channel_[2];
    // Every note starts its voice afresh: its state, oscillators, envelopes and sample players.
    current_->resetVoice(i, true);
    runVoiceEntry(*current_, i, Role::VoiceOn);
    idle_.store(false, std::memory_order_relaxed);
}

void CustomInstrument::noteOff(int32_t pitch) {
    if (current_ == nullptr) return;
    const int32_t n = current_->voiceCount();
    for (int32_t i = 0; i < n; ++i) {
        Voice& v = voices_[static_cast<size_t>(i)];
        if (!v.active || v.released || v.pitch != pitch) continue;
        v.released = true;
        if (trusted() && !faulted()) runVoiceEntry(*current_, i, Role::VoiceOff);
    }
}

void CustomInstrument::allNotesOff() {
    channel_ = {};
    voices_ = Voices{};
    fadeVoices_ = Voices{};
}

void CustomInstrument::noteExpression(int32_t pitch, int32_t dim, float value) {
    const double x = std::isfinite(value) ? static_cast<double>(value) : 0.0;
    if (pitch < 0 && dim >= 0 && dim < 3)
        channel_[static_cast<size_t>(dim)] = dim == 0 ? std::clamp(x, -96.0, 96.0) : std::clamp(x, 0.0, 1.0);
    for (auto& v : voices_) {
        if (!v.active || (pitch >= 0 && v.pitch != pitch)) continue;
        if (dim == 0) v.bend = std::clamp(x, -96.0, 96.0);
        else if (dim == 1)
            v.pressure = std::clamp(x, 0.0, 1.0);
        else if (dim == 2)
            v.slide = std::clamp(x, 0.0, 1.0);
    }
}

void CustomInstrument::applyReset() noexcept {
    if (!takeReset()) return;
    if (current_ != nullptr) current_->reset();
    stopAll();
}

void CustomInstrument::stopAll() noexcept {
    voices_ = Voices{};
    fadeVoices_ = Voices{};
    if (fading_ != nullptr) {
        retire(fading_);
        fading_ = nullptr;
    }
}

bool CustomInstrument::renderVoices(LoadedProgram& p, Voices& voices, const double* targets, ChunkFrame& cf, Frame& f,
    int32_t n, int64_t& budget, int32_t& faultAt) noexcept {
    Scratch& x = scratch_;
    std::fill_n(x.sumL.data(), n, 0.0);
    std::fill_n(x.sumR.data(), n, 0.0);
    const int32_t count = p.voiceCount();
    const EntryDef* e = p.process();
    std::array<double, kMaxVoices> peak{};
    if (p.chunked()) {
        cf.n = n;
        cf.smoothed = smoothLanes(p, targets, n);
        cf.out[0] = x.outL.data();
        cf.out[1] = x.outR.data();
        for (int32_t k = 0; k < count; ++k) {
            const Voice& v = voices[static_cast<size_t>(k)];
            if (!v.active) continue;
            fillNote(v, cf.event);
            cf.siteState = p.voiceSites(k);
            cf.voice = p.voiceState(k);
            std::fill_n(x.outL.data(), n, 0.0); // what a process() that writes nothing plays
            std::fill_n(x.outR.data(), n, 0.0);
            if (!runEntryChunk(p, *e, cf, budget, faultAt)) return false;
            double m = 0.0;
            for (int32_t i = 0; i < n; ++i) {
                const auto at = static_cast<size_t>(i);
                x.sumL[at] += x.outL[at];
                x.sumR[at] += x.outR[at];
                m = std::max(m, std::max(std::fabs(x.outL[at]), std::fabs(x.outR[at])));
            }
            peak[static_cast<size_t>(k)] = m;
        }
        p.advanceBuffers(n);
    } else {
        for (int32_t i = 0; i < n; ++i) {
            const auto at = static_cast<size_t>(i);
            smoothStep(p, targets);
            f.globals[static_cast<int>(Global::Beat)] = cf.beat[i];
            for (int32_t k = 0; k < count; ++k) {
                const Voice& v = voices[static_cast<size_t>(k)];
                if (!v.active) continue;
                fillNote(v, f.event);
                f.siteState = p.voiceSites(k);
                f.voice = p.voiceState(k);
                f.out[0] = f.out[1] = 0.0;
                if (!runEntry(p, *e, f, budget, faultAt)) return false;
                x.sumL[at] += f.out[0];
                x.sumR[at] += f.out[1];
                auto& m = peak[static_cast<size_t>(k)];
                m = std::max(m, std::max(std::fabs(f.out[0]), std::fabs(f.out[1])));
            }
            p.advanceBuffers();
        }
    }
    // A released voice that has gone quiet ends.
    const auto quietSamples = static_cast<int32_t>(p.sampleRate() * kQuietSeconds);
    for (int32_t k = 0; k < count; ++k) {
        Voice& v = voices[static_cast<size_t>(k)];
        if (!v.active || !v.released) continue;
        v.quiet = peak[static_cast<size_t>(k)] < kSilence ? v.quiet + n : 0;
        if (v.quiet >= quietSamples) v.active = false;
    }
    return true;
}

void CustomInstrument::setTransport(double beatStart, double samplesPerBeat, bool playing) {
    beat_ = beatStart;
    beatsPerSample_ = samplesPerBeat > 0 ? 1.0 / samplesPerBeat : 0.0;
    if (samplesPerBeat > 0) bpm_ = 60.0 * rate() / samplesPerBeat;
    playing_ = playing;
}

void CustomInstrument::setTransportInfo(const dsp::TransportInfo& info) {
    beat_ = info.ppqPosition;
    bpm_ = info.bpm > 0 ? info.bpm : 120.0;
    beatsPerSample_ = bpm_ / 60.0 / rate();
    playing_ = info.isPlaying;
}

void CustomInstrument::render(float* out, int32_t frames) {
    if (out == nullptr || frames <= 0) return;
    const math::ScopedNoDenormals noDenormals;
    adoptPending();
    adoptSamples();
    applyReset();
    const double step = playing_ ? beatsPerSample_ : 0.0;
    if (current_ == nullptr || !trusted() || faulted()) {
        setLoad(0.0f);
        stopAll();
        idle_.store(true, std::memory_order_relaxed);
        active_.store(0, std::memory_order_relaxed);
        beat_ += step * frames;
        return; // silent
    }

    // The clock is read only when a dropout is to be blamed: in real time, never offline.
    const bool timed = dropoutCheck() && !offlineRender();
    const auto started = timed ? std::chrono::steady_clock::now() : std::chrono::steady_clock::time_point{};
    const double sr = current_->sampleRate();
    Frame f = frameFor(*current_);
    f.globals[static_cast<int>(Global::BlockSize)] = frames;

    // The backstop: the verifier bounds every entry, so this only trips on a bug.
    const int64_t perSample = std::max<int64_t>(1, current_->layout().costPerSample);
    const int64_t voiceSamples = static_cast<int64_t>(frames) * current_->voiceCount();
    int64_t budget = 2 * kMaxCostPerCall + 2 * perSample * voiceSamples;
    // The fading program's own cost and voices: a cheaper new program must not cut its fade short.
    int64_t fadeBudget = 0;
    if (fading_ != nullptr)
        fadeBudget = 2 * kMaxCostPerCall + 2 * std::max<int64_t>(1, fading_->layout().costPerSample) *
                                               static_cast<int64_t>(frames) * fading_->voiceCount();
    int32_t faultAt = -1;
    bool ok = true;

    updateTargets(*current_);
    if (!current_->initialised) {
        current_->initialised = true;
        if (const EntryDef* e = current_->image().entry(Role::Init)) ok = runEntry(*current_, *e, f, budget, faultAt);
    }
    if (ok)
        if (const EntryDef* e = current_->image().entry(Role::Block)) ok = runEntry(*current_, *e, f, budget, faultAt);

    Scratch& x = scratch_;
    std::array<double, kChunk> curL{}, curR{};
    ChunkFrame cf;
    cf.params = targets_.data();
    cf.intrinsics = f.intrinsics;
    std::copy(std::begin(f.globals), std::end(f.globals), std::begin(cf.globals));
    cf.in[0] = cf.in[1] = cf.in[2] = cf.in[3] = x.zero.data();
    cf.beat = x.beat.data();
    float poison = 0.0f; // stays 0 while every sample is finite (x * 0 is NaN for inf and NaN)
    for (int32_t start = 0; start < frames && ok; start += kChunk) {
        const int32_t n = std::min(kChunk, frames - start);
        for (int32_t i = 0; i < n; ++i) x.beat[static_cast<size_t>(i)] = beat_ + step * i;
        ok = renderVoices(*current_, voices_, targets_.data(), cf, f, n, budget, faultAt);
        if (!ok) break;
        std::copy_n(x.sumL.data(), n, curL.data());
        std::copy_n(x.sumR.data(), n, curR.data());
        if (fading_ != nullptr) {
            int32_t ignored = -1;
            Frame ff = frameFor(*fading_);
            ff.params = fadeTargets_.data();
            ChunkFrame fcf = cf;
            fcf.params = fadeTargets_.data();
            if (renderVoices(*fading_, fadeVoices_, fadeTargets_.data(), fcf, ff, n, fadeBudget, ignored)) {
                for (int32_t i = 0; i < n; ++i) {
                    const auto at = static_cast<size_t>(i);
                    const double g = static_cast<double>(std::max(0, fadeLeft_ - i)) / fadeLength_;
                    curL[at] += x.sumL[at] * g;
                    curR[at] += x.sumR[at] * g;
                }
            }
            fadeLeft_ -= n;
            if (fadeLeft_ <= 0) {
                retire(fading_);
                fading_ = nullptr;
                fadeVoices_ = Voices{};
            }
        }
        float* o = out + 2 * start;
        for (int32_t i = 0; i < n; ++i) { // checked as the engine receives it: as float
            const auto l = static_cast<float>(curL[static_cast<size_t>(i)]);
            const auto r = static_cast<float>(curR[static_cast<size_t>(i)]);
            poison += l * 0.0f + r * 0.0f;
            if (poison != 0.0f || poison != poison) break;
            o[2 * i] += l;
            o[2 * i + 1] += r;
        }
        if (poison != 0.0f || poison != poison) break;
        beat_ += step * n;
    }

    int32_t sounding = 0;
    for (int32_t k = 0; k < current_->voiceCount(); ++k) sounding += voices_[static_cast<size_t>(k)].active ? 1 : 0;
    active_.store(sounding, std::memory_order_relaxed);
    idle_.store(sounding == 0 && fading_ == nullptr, std::memory_order_relaxed);

    if (!ok) {
        raiseFault(Fault::Overrun, faultAt, 0.0f, beat_);
        stopAll();
        return;
    }
    if (poison != 0.0f || poison != poison) {
        raiseFault(Fault::NonFinite, -1, 0.0f, beat_);
        stopAll();
        return;
    }
    if (timed) {
        const double tookMs =
            std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - started).count();
        const double lastsMs = 1000.0 * frames / sr;
        // The editor's CPU chip: a one-pole average over about 20 blocks.
        const float share = static_cast<float>(tookMs / lastsMs);
        const float was = load();
        setLoad(was + 0.05f * (share - was));
        if (tookMs >= lastsMs) raiseFault(Fault::Dropout, -1, static_cast<float>(tookMs - lastsMs), beat_);
    }
}

} // namespace nota::customdevice
