// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "Shifter.h"
#include "ShifterLfo.h"
#include "ShifterParams.h"
#include <nota/dsp/Device.h>
#include <nota/dsp/MidiTypes.h>
#include <nota/math/Constants.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <utility>

namespace nota::devices {
using namespace shifter;
Shifter::Shifter() {
    for (std::size_t i = 0; i < slots.size(); ++i) params_[i].store(slots[i].initial, std::memory_order_relaxed);
}

const char* Shifter::paramName(int32_t i) const {
    return i >= 0 && i < Count ? slots[static_cast<std::size_t>(i)].name : "";
}
float Shifter::getParam(int32_t i) const {
    return i >= 0 && i < Count ? params_[static_cast<std::size_t>(i)].load(std::memory_order_relaxed) : 0;
}
void Shifter::setParam(int32_t i, float v) {
    if (i < 0 || i >= Count) return;
    const auto index = static_cast<std::size_t>(i);
    params_[index].store(std::isfinite(v) ? std::clamp(v, 0.f, 1.f) : slots[index].initial, std::memory_order_relaxed);
}
Values Shifter::values() const {
    Values p{};
    for (int32_t i = 0; i < Count; ++i) p[static_cast<std::size_t>(i)] = getParam(i);
    return p;
}
std::shared_ptr<dsp::Device> Shifter::clone() const {
    auto copy = std::make_shared<Shifter>();
    for (int32_t i = 0; i < Count; ++i) copy->setParam(i, getParam(i));
    copy->setSidechainSourceTrackId(sidechainSourceTrackId());
    copy->setSampleRate(sr_, 0);
    return copy;
}

void Shifter::setSampleRate(double sr, int32_t) {
    sr_ = sr >= 8000 ? sr : 48000;
    spb_ = sr_ * .5;
    for (auto& c : channels_) {
        c.pitch.prepare(static_cast<int32_t>(sr_ * .17) + 8);
        c.echo.prepare(static_cast<int32_t>(sr_ * 12) + 8);
        c.carrier = c.grain = 0;
        c.previous = c.elapsed = c.period = c.stablePeriod = c.adaptedWindow = 0;
        c.low = c.shift = c.shiftedMix = c.previousWet = c.transitionFrom = 0;
        c.hilbert.reset();
    }
    clock_.reset();
    follower_.setSampleRate(sr_);
    follower_.reset();
    cycles_ = spinCycles_ = 0;
    key_ = {};
    note_ = -1;
    transition_ = 1;
    first_ = true;
    wake();
}
void Shifter::wake() {
    silent_ = echoAge_ = 0;
    idle_ = false;
}
void Shifter::setTransport(double beat, double spb, bool playing) {
    if (spb > 1) spb_ = spb;
    clock_.transport(beat, spb_, playing);
}

int32_t Shifter::stereoLfoPreview(float* l, float* r, int32_t count, float& phase) const {
    if (!l || !r || count < 2) return 0;
    const Lfo lfo(values());
    const double current = previewCycles_.load(std::memory_order_relaxed);
    const double right = previewSpin_.load(std::memory_order_relaxed);
    const double start = 2 * std::floor(current * .5);
    phase = static_cast<float>(current - start);
    for (int32_t i = 0; i < count; ++i) {
        const double t = start + 2. * i / (count - 1);
        l[i] = lfo.at(t, false);
        r[i] = lfo.at(lfo.spin > 0 ? right + (t - current) * (1 + lfo.spin) : t, true);
    }
    return count;
}

// Avoid cancelling the fundamental when the half-window lands between
// periods. Require two matching cycles. Irregular signals keep the chosen
// window. Interpolate the crossing to avoid rounding the period to samples.
float Shifter::Channel::windowFor(float x, float requested) {
    elapsed = std::min(elapsed + 1, 2 * requested);
    if (previous <= 0 && x > 0 && x - previous > 1.e-7f) {
        const float fraction = x / (x - previous);
        const float length = elapsed - fraction;
        elapsed = fraction;
        const bool regular = length >= 4 && length <= requested * .5f && std::abs(period - length) < .01f * length;
        if (!regular) stablePeriod = 0;
        else if (stablePeriod == 0)
            stablePeriod = (period + length) * .5f;
        else
            stablePeriod += .25f * (length - stablePeriod);
        period = length;
    }
    previous = x;
    if (elapsed > requested) stablePeriod = 0;
    float target = requested;
    if (stablePeriod > 0 && stablePeriod <= requested * .5f) {
        const float pair = 2 * stablePeriod;
        // Hold the previous integer near half-way points to prevent chatter.
        const float count = std::round(adaptedWindow / pair);
        const float desired = requested / pair;
        target = pair * (count >= 1 && std::abs(desired - count) < .55f ? count : std::round(desired));
    }
    if (adaptedWindow == 0) adaptedWindow = requested;
    adaptedWindow += (target - adaptedWindow) * std::min(.05f, 16.f / requested);
    return adaptedWindow;
}

// Two Hann crossfaded taps half a window apart. Their delay slope is one
// minus the target pitch ratio, so each head wraps while its gain is zero.
float Shifter::Channel::transpose(float x, float st, float window) {
    window = windowFor(x, window);
    // History is kept warm in every mode so switching back cannot replay old audio.
    if (std::abs(st) < .0001f && shiftedMix == 0) return x;
    grain += (1 - std::exp2(std::clamp(st, -48.f, 48.f) / 12)) / window;
    grain -= std::floor(grain);
    const float a = static_cast<float>(grain);
    const float b = a < .5f ? a + .5f : a - .5f;
    const float w = .5f - .5f * std::cos(math::tau<float> * a);
    return std::lerp(pitch.readHermite4p(1 + b * window), pitch.readHermite4p(1 + a * window), w);
}

float Shifter::Channel::modulate(float x, double hz, int mode, double sr) {
    const float angle = static_cast<float>(math::tau<double> * carrier);
    carrier += std::clamp(hz / sr, -.49, .49);
    carrier -= std::floor(carrier);
    if (mode == 2) return x * std::cos(angle);
    float re = 0, im = 0;
    hilbert.process(x, re, im);
    return re * std::cos(angle) - im * std::sin(angle);
}

namespace {
int heldNote(const dsp::MidiKeyNotes& keys, int last) {
    if (last >= 0 && keys.held[static_cast<std::size_t>(last)]) return last;
    if (keys.mask)
        for (int i = 127; i >= 0; --i)
            if (keys.held[static_cast<std::size_t>(i)]) return i;
    return -1;
}
} // namespace

void Shifter::process(float* buf, int32_t frames) {
    const auto key = std::exchange(key_, {});
    if (!buf || frames <= 0 || !channels_[0].pitch.capacity()) return;
    const Values p = values();
    const auto sr = static_cast<float>(sr_);
    const int mode = static_cast<int>(std::lround(2 * p[Mode]));
    const bool pitch = mode == 0, delay = p[Delay] >= .5f, midi = p[Midi] >= .5f;
    const float coarse = pitch ? std::round(24 * bipolar(p[Coarse])) : 10000 * signedSquare(p[Frequency]);
    const float fine = pitch ? bipolar(p[Fine]) : 10 * bipolar(p[FineHz]);
    const float depth = pitch ? 24 * p[Depth] : 10000 * p[DepthHz] * p[DepthHz];
    const float env = p[Envelope] < .5f ? 0 : pitch ? 24 * bipolar(p[EnvAmount]) : 10000 * signedSquare(p[EnvHz]);
    const float drive = p[Drive] >= .5f ? std::pow(10.f, 1.5f * p[Gain]) : 0;
    const float smooth = 1 - std::exp(-1 / (.003f * sr));
    const float lowpass = 1 - std::exp(-math::tau<float> * 100 * std::pow(220.f, p[Tone]) / sr);
    const float time = std::clamp(
        p[DelaySync] >= .5f ? static_cast<float>(spb_ * beats(p[Division])) : .001f * sr * std::pow(2000.f, p[Time]),
        1.f, 12 * sr);
    const float window = sr * (.01f + .1f * p[Window]);
    follower_.setTimes(.0001f * std::pow(10000.f, p[Attack]), .001f * std::pow(10000.f, p[Release]));
    const Lfo lfo(p);
    const bool sync = p[Sync] >= .5f;
    const double inc = sync ? 1 / (spb_ * beats(p[Beat])) : .01 * std::pow(4000., p[Rate]) / sr_;
    if (clock_.restart() || (sync && clock_.playing())) {
        cycles_ = clock_.cyclesAt(inc);
        spinCycles_ = cycles_ * (1 + lfo.spin);
    }
    clock_.advance(frames);
    const bool routed = midi && key.start && key.sourceTrack >= 0 && key.sourceTrack == renderedSidechainSource();
    auto keys = routed ? *key.start : dsp::MidiKeyNotes{};
    int event = 0;
    note_ = heldNote(keys, note_);
    const float glide = p[Glide] > 0 ? 1 - std::exp(-1 / (sr * 2 * p[Glide] * p[Glide])) : 1;
    const bool switched = !first_ && (mode != lastMode_ || delay != lastDelay_);
    if (switched) {
        transition_ = 0;
        for (auto& channel : channels_) {
            channel.transitionFrom = channel.previousWet;
            channel.hilbert.reset();
            channel.stablePeriod = channel.period = channel.elapsed = channel.previous = 0;
            channel.adaptedWindow = 0;
            channel.carrier = 0;
        }
    }
    lastMode_ = mode;
    lastDelay_ = delay;
    if (!delay) echoAge_ = 0;
    if (first_) {
        mix_ = p[Wet];
        window_ = window;
        delaySamples_ = time;
        feedback_ = p[Feedback] * .98f;
        if (note_ >= 0) glideNote_ = static_cast<float>(note_);
    }
    for (int32_t i = 0; i < frames; ++i) {
        while (routed && event < key.count && key.events[event].off <= i) {
            const auto& ev = key.events[event++];
            keys.apply(ev);
            const int next = heldNote(keys, ev.on && ev.vel > 0 && ev.pitch < 128 ? ev.pitch : note_);
            if (note_ < 0 && next >= 0) glideNote_ = static_cast<float>(next);
            note_ = next;
        }
        float base = midi ? 0 : coarse;
        if (note_ >= 0) {
            glideNote_ += glide * (static_cast<float>(note_) - glideNote_);
            const float wheel = key.wheel ? key.wheel[i] : 0;
            const float note = glideNote_ + wheel * std::round(p[Bend] * 24);
            base = pitch ? note - 60 : 440 * std::exp2((note - 69) / 12);
        }
        float* frame = buf + 2 * i;
        const float peak = std::max(std::abs(frame[0]), std::abs(frame[1]));
        const float follow = follower_.process(peak) * env;
        mix_ += smooth * (p[Wet] - mix_);
        feedback_ += smooth * (p[Feedback] * .98f - feedback_);
        window_ += smooth * (window - window_);
        delaySamples_ += smooth * (time - delaySamples_);
        float activity = peak;
        for (std::size_t ch = 0; ch < 2; ++ch) {
            auto& c = channels_[ch];
            const float x = frame[ch];
            const float detune = midi ? 0 : (ch && p[Wide] >= .5f ? -fine : fine);
            const double cycle = ch && lfo.spin > 0 ? spinCycles_ : cycles_;
            const float modulation = depth > 0 ? depth * lfo.at(cycle, ch != 0) : 0;
            const float target = base + detune + modulation + follow;
            c.shift = first_ || (switched && i == 0) ? target : c.shift + smooth * (target - c.shift);
            const float input = !delay                                          ? x
                                : static_cast<float>(echoAge_) >= delaySamples_ ? c.echo.readLinear(delaySamples_ - 1)
                                                                                : 0;
            c.pitch.push(input);
            const float shifted = std::abs(c.shift) > .0001f ? 1.f : 0.f;
            c.shiftedMix = first_ ? shifted : c.shiftedMix + std::clamp(shifted - c.shiftedMix, -smooth, smooth);
            const float transformed =
                pitch ? c.transpose(input, c.shift, window_) : c.modulate(input, c.shift, mode, sr_);
            float wet = std::lerp(input, transformed, c.shiftedMix);
            if (delay) {
                c.low += lowpass * (wet - c.low);
                c.echo.push(x + feedback_ * std::tanh(c.low));
            } else
                c.low = 0;
            // Keep Ring drive outside the feedback loop so gain cannot sustain silence.
            if (mode == 2 && drive > 0) wet = std::tanh(drive * wet);
            c.previousWet = std::lerp(c.transitionFrom, wet, transition_);
            frame[ch] = std::lerp(x, c.previousWet, mix_);
            activity = std::max(activity, std::abs(wet));
        }
        transition_ = std::min(1.f, transition_ + smooth);
        first_ = false;
        if (delay && echoAge_ < channels_[0].echo.capacity()) ++echoAge_;
        cycles_ += inc;
        spinCycles_ += inc * (1 + lfo.spin);
        silent_ = activity > 1e-7f ? 0 : std::min(silent_ + 1, static_cast<int32_t>(sr * 14));
    }
    idle_ = static_cast<float>(silent_) > (delay ? delaySamples_ : 0) + window_ + .1f * sr;
    previewCycles_.store(cycles_, std::memory_order_relaxed);
    previewSpin_.store(spinCycles_, std::memory_order_relaxed);
}
} // namespace nota::devices
