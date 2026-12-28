// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Voice intrinsics (specs/127 step 6, research R16): the envelope a voice shapes itself with
// and playback of the samples an instrument loaded into its slots. Each call site keeps its
// own state, and in an instrument every voice has its own copy, so `adsr(note.gate, …)` and
// `s.play(…)` follow that voice's note. A slot with nothing loaded plays silence.

#include "intrinsics/IntrinsicRegistry.h"
#include "program/Format.h"

#include <algorithm>
#include <cmath>

namespace nota::customdevice {

namespace {

enum Stage : int { Idle = 0, Attack = 1, Decay = 2, Sustain = 3, Release = 4 };

double samplesOf(double ms, double sr) noexcept {
    return std::isfinite(ms) && ms > 0.0 ? ms * 0.001 * sr : 0.0;
}

// adsr(gate, attack ms, decay ms, sustain 0..1, release ms). Linear segments: attack from where
// the level is to 1, decay to sustain, release from where it is to 0. State: stage, level, the
// release step.
void adsr(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    const bool gate = in[0] >= 0.5;
    const double sustain = std::clamp(std::isfinite(in[3]) ? in[3] : 0.0, 0.0, 1.0);
    auto stage = static_cast<int>(s[0]);
    double level = std::isfinite(s[1]) ? s[1] : 0.0;
    if (gate && (stage == Idle || stage == Release)) stage = Attack;
    if (!gate && stage != Idle && stage != Release) {
        stage = Release;
        const double n = samplesOf(in[4], c.sampleRate);
        s[2] = n > 0.0 ? level / n : level;
    }
    switch (stage) {
    case Attack: {
        const double n = samplesOf(in[1], c.sampleRate);
        level = n > 0.0 ? level + 1.0 / n : 1.0;
        if (level >= 1.0) {
            level = 1.0;
            stage = Decay;
        }
        break;
    }
    case Decay: {
        const double n = samplesOf(in[2], c.sampleRate);
        level = n > 0.0 ? level - (1.0 - sustain) / n : sustain;
        if (level <= sustain) {
            level = sustain;
            stage = Sustain;
        }
        break;
    }
    case Sustain: level = sustain; break;
    case Release:
        level -= s[2];
        if (level <= 0.0) {
            level = 0.0;
            stage = Idle;
        }
        break;
    default: level = 0.0; break;
    }
    s[0] = stage;
    s[1] = level;
    out[0] = level;
}

const SampleView* slotOf(double slot, const IntrinsicContext& c) noexcept {
    if (c.samples == nullptr || !std::isfinite(slot)) return nullptr;
    const auto i = static_cast<int32_t>(slot);
    if (i < 0 || i >= kMaxSamples) return nullptr;
    const SampleView* v = &c.samples[i];
    return v->data != nullptr && v->frames > 1 && v->channels > 0 ? v : nullptr;
}

// Channel `ch` of a sample at frame position `pos`, interpolated; 0 outside it.
double at(const SampleView& v, int32_t ch, double pos) noexcept {
    if (!(pos >= 0.0) || pos > static_cast<double>(v.frames - 1)) return 0.0;
    const auto i = static_cast<int64_t>(pos);
    const double frac = pos - static_cast<double>(i);
    const float* d = v.data + static_cast<int64_t>(std::min(ch, v.channels - 1)) * v.frames;
    const float x1 = i + 1 < v.frames ? d[i + 1] : d[i];
    return d[i] + frac * (static_cast<double>(x1) - d[i]);
}

// The play position, wrapped when looping; returns whether there is anything to play.
bool step(const SampleView& v, double speed, bool loop, double* s, const IntrinsicContext& c, double& pos) noexcept {
    pos = std::isfinite(s[0]) ? s[0] : 0.0;
    const double len = static_cast<double>(v.frames);
    if (loop && (pos >= len || pos < 0.0)) pos -= len * std::floor(pos / len);
    const double inc = (std::isfinite(speed) ? speed : 0.0) * v.rate / c.sampleRate;
    s[0] = pos + inc;
    return pos >= 0.0 && pos < len;
}

// samplePlay(slot, speed, loop): the slot's sample from its start (each new note starts it
// again), speed 1 at its own pitch, both channels mixed.
void samplePlay(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    out[0] = 0.0;
    const SampleView* v = slotOf(in[0], c);
    double pos = 0.0;
    if (v == nullptr || !step(*v, in[1], in[2] >= 0.5, s, c, pos)) return;
    double sum = 0.0;
    for (int32_t ch = 0; ch < v->channels; ++ch) sum += at(*v, ch, pos);
    out[0] = sum / v->channels;
}

// samplePlay2: the same, left and right (a mono sample on both).
void samplePlay2(const double* in, double* out, double* s, const IntrinsicContext& c) noexcept {
    out[0] = out[1] = 0.0;
    const SampleView* v = slotOf(in[0], c);
    double pos = 0.0;
    if (v == nullptr || !step(*v, in[1], in[2] >= 0.5, s, c, pos)) return;
    out[0] = at(*v, 0, pos);
    out[1] = at(*v, 1, pos);
}

void sampleRead(const double* in, double* out, double*, const IntrinsicContext& c) noexcept {
    const SampleView* v = slotOf(in[0], c);
    const double ch = std::isfinite(in[2]) ? std::max(0.0, in[2]) : 0.0;
    out[0] = v != nullptr ? at(*v, static_cast<int32_t>(std::min(ch, 1.0)), in[1]) : 0.0;
}

void sampleLength(const double* in, double* out, double*, const IntrinsicContext& c) noexcept {
    const SampleView* v = slotOf(in[0], c);
    out[0] = v != nullptr ? static_cast<double>(v->frames) : 0.0;
}

void sampleRate(const double* in, double* out, double*, const IntrinsicContext& c) noexcept {
    const SampleView* v = slotOf(in[0], c);
    out[0] = v != nullptr ? v->rate : 0.0;
}

} // namespace

void registerVoice(IntrinsicRegistry& r) {
    r.add("voice", "adsr", {{"gate"}, {"attack"}, {"decay"}, {"sustain"}, {"release"}}, 1, 3, 8, adsr,
        "An envelope from 0 to 1: rises over attack ms while gate is on, falls over decay ms to sustain (0–1), "
        "falls to 0 over release ms once gate is off.");
    r.add("voice", "samplePlay", {{"slot"}, {"speed", 1.0, true}, {"loop", 0.0, true}}, 1, 1, 8, samplePlay,
        "Play a loaded sample from its start (each note starts it again); speed 1 is its own pitch. Mono.",
        Rate::Sample);
    r.add("voice", "samplePlay2", {{"slot"}, {"speed", 1.0, true}, {"loop", 0.0, true}}, 2, 1, 10, samplePlay2,
        "Play a loaded sample from its start, left and right.", Rate::Sample);
    r.add("voice", "sampleRead", {{"slot"}, {"position"}, {"channel", 0.0, true}}, 1, 0, 4, sampleRead,
        "A loaded sample's value at a frame position, interpolated; 0 outside it.");
    r.add("voice", "sampleLength", {{"slot"}}, 1, 0, 1, sampleLength, "A loaded sample's length in frames.");
    r.add("voice", "sampleRate", {{"slot"}}, 1, 0, 1, sampleRate, "A loaded sample's own sample rate.");
}

} // namespace nota::customdevice
