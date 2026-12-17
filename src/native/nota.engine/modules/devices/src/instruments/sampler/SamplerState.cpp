// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "Sampler.h"

#include <algorithm>
#include <array>
#include <cstring>
#include <span>

namespace nota {

int32_t Sampler::scopeRead(float* out, int32_t maxN) const {
    if (!out || maxN <= 0) return 0;
    const int n = std::min<int>(maxN, kTele);
    for (int i = 0; i < n; ++i) out[i] = tele_[i].load(std::memory_order_relaxed);
    if (n > 6) tele_[6].store(0.0f, std::memory_order_relaxed);
    return n;
}

void Sampler::setSample(std::shared_ptr<media::SampleBuffer> s, int32_t rootNote, bool loop) {
    if (sample_ != s) {
        if (const auto current = program_.current();
            current && (current->count > 0 || current->warpCount > 0 || current->sourceBpm > 0.0)) {
            auto next = *current;
            next.count = 0;
            next.warpCount = 0;
            next.sourceBpm = 0.0;
            if (next.playback == SamplerPlayback::Sync) next.playback = SamplerPlayback::Stretch;
            publishProgram(std::move(next));
        }
    }
    sample_ = std::move(s);
    rootNote_.store(std::clamp(rootNote, 0, 127), std::memory_order_relaxed);
    if (loop != loopEnabled()) pn_[LoopMode].store(loop ? 0.5f : 0.0f, std::memory_order_relaxed);
    wake();
}

std::shared_ptr<dsp::Instrument> Sampler::clone() const {
    auto s = std::make_shared<Sampler>();
    s->sample_ = sample_;
    s->rootNote_.store(rootNote_.load(std::memory_order_relaxed), std::memory_order_relaxed);
    for (int i = 0; i < kNumParams; ++i)
        s->pn_[i].store(pn_[i].load(std::memory_order_relaxed), std::memory_order_relaxed);
    s->setSampleRate(sampleRate_);
    if (const auto program = program_.current()) s->publishProgram(*program);
    return s;
}

void Sampler::publishIdle() {
    lfoPosition_.store({}, std::memory_order_relaxed);
    playPos_.store(-1.0f, std::memory_order_relaxed);
    activeVoices_.store(0, std::memory_order_relaxed);
    tele_[0].store(0.0f, std::memory_order_relaxed);
    tele_[1].store(-1.0f, std::memory_order_relaxed);
    tele_[2].store(0.0f, std::memory_order_relaxed);
    tele_[3].store(-1.0f, std::memory_order_relaxed);
    tele_[4].store(-1.0f, std::memory_order_relaxed);
    tele_[5].store(-1.0f, std::memory_order_relaxed);
}

void Sampler::pushHeld(int32_t p) {
    popHeld(p);
    if (heldN_ == kHeld) {
        std::memmove(held_, held_ + 1, sizeof(int32_t) * (kHeld - 1));
        --heldN_;
    }
    held_[heldN_++] = p;
}

void Sampler::popHeld(int32_t p) {
    for (int i = 0; i < heldN_; ++i)
        if (held_[i] == p) {
            std::memmove(held_ + i, held_ + i + 1, sizeof(int32_t) * (static_cast<size_t>(heldN_ - i - 1)));
            --heldN_;
            return;
        }
}

bool Sampler::playsOneShot() const {
    const auto* program = program_.live();
    if (program && program->policy == SamplerSlicePolicy::Gate) return false;
    if (program && program->sliced) return true;
    const bool explicitTrigger = program && program->oneShotPad;
    return !loopEnabled() && (explicitTrigger || voiceModeOf() != 1);
}

void Sampler::setSampleRate(double sr) {
    const double rate = sr > 0.0 ? sr : 44100.0;
    if (const auto current = program_.current(); current && current->playback != SamplerPlayback::Repitch) {
        const auto curBank = stretch_.current();
        if (!curBank || curBank->sampleRate() != rate || curBank->warpMode() != current->warpMode) {
            stretch_.publish(std::make_shared<SamplerStretchBank>(rate, current->warpMode));
            allNotesOff();
        }
    }
    sampleRate_ = rate;
    wake();
}

void Sampler::setTransport(double, double samplesPerBeat, bool) {
    samplesPerBeat_ = samplesPerBeat;
}

void Sampler::publishProgram(SamplerProgram program) {
    if (program.playback != SamplerPlayback::Repitch) {
        const auto curBank = stretch_.current();
        if (!curBank || curBank->sampleRate() != sampleRate_ || curBank->warpMode() != program.warpMode)
            stretch_.publish(std::make_shared<SamplerStretchBank>(sampleRate_, program.warpMode));
    }
    program_.publish(std::make_shared<SamplerProgram>(std::move(program)));
}

std::vector<uint8_t> Sampler::getState() const {
    std::array<float, kNumParams> params{};
    for (int32_t i = 0; i < kNumParams; ++i) params[static_cast<std::size_t>(i)] = pluginParamGet(i);
    const auto program = program_.current();
    return (program ? *program : SamplerProgram{}).encode(params);
}

std::vector<uint8_t> Sampler::editState() const {
    const auto program = program_.current();
    return (program ? *program : SamplerProgram{}).encode();
}

void Sampler::setEditState(const uint8_t* data, int32_t size) {
    if (!data || size <= 0) return;
    SamplerProgram program;
    if (SamplerProgram::decode(std::span(data, static_cast<std::size_t>(size)), program, {}))
        publishProgram(std::move(program));
}

void Sampler::setState(const uint8_t* data, int32_t size) {
    if (!data || size <= 0) return;
    SamplerProgram program;
    const auto bytes = std::span(data, static_cast<std::size_t>(size));
    if (SamplerProgram::decode(bytes, program, {})) {
        publishProgram(std::move(program));
        return;
    }
    Sampler defaults;
    std::array<float, kNumParams> params{};
    for (int32_t i = 0; i < kNumParams; ++i) params[static_cast<std::size_t>(i)] = defaults.pluginParamGet(i);
    std::size_t decodedParams = 0;
    if (!SamplerProgram::decode(bytes, program, params, &decodedParams)) return;
    if (decodedParams > 0 && decodedParams <= FAttack) {
        params[FAttack] = params[Attack];
        params[FDecay] = params[Decay];
        params[FSustain] = params[Sustain];
        params[FRelease] = params[Release];
    }
    for (int32_t i = 0; i < kNumParams; ++i)
        pn_[i].store(params[static_cast<std::size_t>(i)], std::memory_order_relaxed);
    publishProgram(std::move(program));
}

void Sampler::action(int32_t id, int32_t note, float) {
    if (id == 1 && note >= 0 && note <= 127) preview_.store(note + 1, std::memory_order_relaxed);
}

} // namespace nota
