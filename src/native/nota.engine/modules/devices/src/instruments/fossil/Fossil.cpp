// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
#include "Fossil.h"
#include <nota/math/Constants.h>
#include <algorithm>
#include <cmath>
#include <cstring>
namespace nota {
using namespace fossil;
Fossil::Fossil() {
    for (int i = 0; i < count; i++) params_[static_cast<size_t>(i)].store(parameters[static_cast<size_t>(i)].initial);
}
std::string Fossil::pluginParamId(int32_t i) const {
    return i >= 0 && i < count ? parameters[static_cast<size_t>(i)].id : "";
}
std::string Fossil::pluginParamName(int32_t i) const {
    return i >= 0 && i < count ? parameters[static_cast<size_t>(i)].name : "";
}
int32_t Fossil::pluginParamIndexOfId(const std::string& id) const {
    for (int i = 0; i < count; i++)
        if (id == parameters[static_cast<size_t>(i)].id) return i;
    return -1;
}
float Fossil::pluginParamGet(int32_t i) const {
    return i >= 0 && i < count ? params_[static_cast<size_t>(i)].load(std::memory_order_relaxed) : 0;
}
void Fossil::pluginParamSet(int32_t i, float v) {
    if (i >= 0 && i < count && std::isfinite(v))
        params_[static_cast<size_t>(i)].store(std::clamp(v, 0.f, 1.f), std::memory_order_relaxed);
}
std::vector<uint8_t> Fossil::getState() const {
    std::vector<uint8_t> bytes(count * sizeof(float));
    for (int i = 0; i < count; i++) {
        float v = pluginParamGet(i);
        std::memcpy(bytes.data() + static_cast<size_t>(i) * sizeof(float), &v, sizeof(float));
    }
    return bytes;
}
void Fossil::setState(const uint8_t* data, int32_t size) {
    if (!data || size != static_cast<int32_t>(count * sizeof(float))) return;
    for (int i = 0; i < count; i++) {
        float v;
        std::memcpy(&v, data + static_cast<size_t>(i) * sizeof(float), sizeof(float));
        pluginParamSet(i, v);
    }
}
std::shared_ptr<dsp::Instrument> Fossil::clone() const {
    auto copy = std::make_shared<Fossil>();
    copy->setSampleRate(rate_.load());
    for (int i = 0; i < count; i++) copy->pluginParamSet(i, pluginParamGet(i));
    return copy;
}
void Fossil::noteOn(int32_t pitch, float velocity) {
    if (pitch < 0 || pitch > 127 || !std::isfinite(velocity)) return;
    if (velocity <= 0) {
        noteOff(pitch);
        return;
    }
    int mode = static_cast<int>(std::round(pluginParamGet(Mode) * 2));
    int limit = mode ? 1 : 1 + static_cast<int>(std::round(pluginParamGet(Voices) * 15));
    Voice* chosen = &voices_[0];
    for (int i = 0; i < 16; i++) {
        auto& v = voices_[static_cast<size_t>(i)];
        if (i >= limit) {
            if (v.held) {
                v.held = false;
                v.env.gate(false);
            }
            continue;
        }
        if (!v.env.active() ||
            (chosen->env.active() && v.env.value() * v.velocity < chosen->env.value() * chosen->velocity))
            chosen = &v;
    }
    auto& v = *chosen;
    const float previous = v.frequency;
    if (mode != 2 || !v.held) {
        v = Voice{};
        v.seed = static_cast<uint32_t>(pitch + 1) * 2654435761u;
        v.env.setSampleRate(rate_.load());
        v.env.gate(true);
    }
    v.frequency = mode ? previous : 0;
    float offsets[dsp::kExprDims];
    expression_.offsets(2, offsets);
    v.expression.reset(offsets);
    v.held = true;
    v.pitch = pitch;
    v.velocity = std::min(velocity, 1.f);
    v.pan = static_cast<float>((pitch * 7) % 13 - 6) / 6;
    tick_ = 0;
    active_.store(static_cast<int>(
        std::count_if(voices_.begin(), voices_.end(), [](const Voice& voice) { return voice.env.active(); })));
}
void Fossil::noteOff(int32_t pitch) {
    for (auto& v : voices_)
        if (v.pitch == pitch && v.held) {
            v.held = false;
            v.env.gate(false);
        }
}
void Fossil::allNotesOff() {
    for (auto& v : voices_) v = Voice{};
    expression_.reset();
    wheel_ = vibrato_ = 0;
    left_.reset();
    right_.reset();
    tick_ = 0;
    lfo_ = 0;
    active_.store(0);
}
void Fossil::noteExpression(int32_t pitch, int32_t dim, float value) {
    if (!std::isfinite(value)) return;
    if (pitch < 0) {
        expression_.set(dim, value);
        return;
    }
    float offsets[dsp::kExprDims];
    expression_.offsets(2, offsets);
    for (auto& v : voices_)
        if (v.held && v.pitch == pitch) v.expression.set(dim, value, offsets);
}
void Fossil::controller(int32_t ctl, float value) {
    if (ctl == 1 && std::isfinite(value)) wheel_ = std::clamp(value, 0.f, 1.f);
    else
        dsp::Instrument::controller(ctl, value);
}
void Fossil::render(float* out, int32_t frames) {
    if (!out || frames <= 0 || isIdle()) return;
    float p[count]{};
    for (int i = 0; i < count; i++) p[i] = pluginParamGet(i);
    const float sr = rate_.load();
    float offsets[dsp::kExprDims];
    expression_.offsets(2, offsets);
    const float smoothing = dsp::exprSmoothCoef(sr);
    const float wheel = std::max(wheel_, p[count - 2]);
    if (sr != lastRate_) {
        left_.setSampleRate(sr);
        right_.setSampleRate(sr);
        for (auto& v : voices_) v.env.setSampleRate(sr);
        lastRate_ = sr;
    }
    for (auto& v : voices_)
        if (v.env.active())
            v.env.setParams(.001f + .2f * p[Attack], .002f + p[Decay], p[Sustain], .01f + 4 * p[Release]);
    float cutoff = 20 * std::pow(1000.f, p[Cutoff]) * (1 - .7f * p[Age]);
    for (auto* filter : {&left_, &right_})
        filter->setParams(std::min(.45f * sr, cutoff), .6f + 3 * p[Resonance], dsp::SvfFilter::Mode::LowPass);
    const float gain = .18f * std::pow(10.f, (p[Volume] - 1) * 1.25f);
    const float glide = p[Glide] > 0 ? 1 - std::exp(-16 / (sr * .5f * p[Glide])) : 1;
    const float hitDecay = std::exp(-1 / (sr * (.006f + .15f * p[Layers + 11])));
    const float bloomRise = 1 - std::exp(-1 / (sr * (.01f + .55f * p[Layers + 3 * stride + 11])));
    // Crossfade into the captured ambience on key-up without a step in the waveform.
    const float releaseRise = 1 - std::exp(-1 / (.012f * sr));
    float level[4]{};
    for (int j = 0; j < 4; j++) {
        int base = Layers + j * stride;
        level[j] = p[base] >= .5f ? p[base + 1] : 0;
    }
    for (int i = 0; i < frames; i++) {
        float l = 0, r = 0;
        bool sounding = false;
        float wave = std::sin(lfo_ * math::tau<float>);
        wave += p[Shape] * (1 - 4 * std::abs(lfo_ - .5f) - wave);
        lfo_ += (.05f + 5 * p[Rate]) / sr;
        if (lfo_ >= 1) lfo_ -= 1;
        vibrato_ += 5.3f / sr;
        if (vibrato_ >= 1) vibrato_ -= 1;
        const float vibrato = (tick_ & 15u) == 0 ? std::sin(vibrato_ * math::tau<float>) : 0;
        for (auto& v : voices_) {
            if (!v.env.active()) continue;
            sounding = true;
            v.expression.tick(offsets, smoothing);
            const float pressure = v.expression.pressure();
            const float slide = v.expression.slide();
            if ((tick_ & 15u) == 0) {
                float bend = (p[Tune] - .5f) * 48 + v.expression.bend() + vibrato * (.32f * wheel + .12f * pressure) +
                             (p[count - 3] - .5f) * 4 + wave * p[Drift] * .25f + v.pan * p[Age] * .16f;
                float target = 440 * std::exp2((static_cast<float>(v.pitch - 69) + bend) / 12);
                v.frequency = v.frequency == 0 ? target : v.frequency + glide * (target - v.frequency);
                v.step = std::min(.48f, v.frequency / sr);
            }
            float env = v.env.tick() * v.velocity;
            v.phase += v.step;
            if (v.phase >= 1) v.phase -= 1;
            v.hit *= hitDecay;
            v.bloom += (1 - v.bloom) * bloomRise;
            v.seed = v.seed * 1664525u + 1013904223u;
            float noise = static_cast<float>(v.seed >> 8) / 8388608.f - 1;
            v.noise += .12f * (noise - v.noise);
            // A slow relative phase shift lets the upper layer beat against the body.
            v.shimmer += v.step * p[Drift] * (.002f + .002f * v.pan);
            if (v.shimmer >= 1) v.shimmer -= 1;
            const float brightness =
                std::clamp(.56f + .45f * v.velocity + .24f * pressure + .16f * slide + .12f * v.hit, .35f, 1.f);
            float tilt = 1;
            const float a = v.phase * math::tau<float>;
            float prev = 0, current = std::sin(a), twiceCos = 2 * std::cos(a);
            const float upper = a + v.shimmer * math::tau<float>;
            float upperPrev = 0, upperNow = std::sin(upper), upperCos = 2 * std::cos(upper);
            float tones[4]{};
            for (int h = 0; h < 8 && v.step * static_cast<float>(h + 1) < .49f; h++) {
                for (int j = 0; j < 4; j++)
                    tones[j] += tilt * (j == 2 ? upperNow : current) * p[Layers + j * stride + 2 + h];
                tilt *= brightness;
                const float upperNext = upperCos * upperNow - upperPrev;
                upperPrev = upperNow;
                upperNow = upperNext;
                float next = twiceCos * current - prev;
                prev = current;
                current = next;
            }
            float mix =
                std::clamp(p[Blend] + .48f * slide + .22f * pressure + wave * (p[Motion] + wheel) * .45f, 0.f, 1.f);
            if (!v.held) v.releaseMix += (1 - v.releaseMix) * releaseRise;
            const float weights[4] = {v.hit * (.15f + 1.15f * v.velocity * v.velocity),
                (1 - .75f * mix) * (.5f + .5f * p[Layers + stride + 11]),
                mix * (.5f + .5f * p[Layers + 2 * stride + 11]), std::lerp(.45f * v.bloom, 1.f, v.releaseMix)};
            float sample = 0;
            for (int j = 0; j < 4; j++) {
                float n = p[Layers + j * stride + 10];
                sample += level[j] * weights[j] * ((1 - .8f * n) * tones[j] + n * (j == 0 ? noise : v.noise));
            }
            sample *= env * gain * (1 + .38f * pressure) * (1 + wave * p[Depth] * .4f);
            float pan = std::clamp(2 * p[Pan] - 1 + p[Width] * (.52f * v.pan + .24f * wave), -1.f, 1.f);
            l += sample * (1 - pan);
            r += sample * (1 + pan);
        }
        if (!sounding) break;
        ++tick_;
        out[i * 2] += left_.process(l);
        out[i * 2 + 1] += right_.process(r);
    }
    int active = 0;
    for (auto& v : voices_)
        if (v.env.active()) ++active;
    active_.store(active);
    if (!active) {
        left_.reset();
        right_.reset();
        tick_ = 0;
        lfo_ = vibrato_ = 0;
    }
}
} // namespace nota
