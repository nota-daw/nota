// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "SamplerStretch.h"

#include "nota/media/SampleBuffer.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstddef>
#include <signalsmith-stretch/signalsmith-stretch.h>

namespace nota {
namespace {

struct WarpWindowSpec {
    double winSec;
    double hopSec;
};

constexpr std::array<WarpWindowSpec, 5> kWarpSpecs{{
    {2048.0 / 48000.0, 512.0 / 48000.0}, // Complex
    {3072.0 / 48000.0, 768.0 / 48000.0}, // ComplexPro
    {0.060, 0.012},                      // Beats
    {0.100, 0.025},                      // Tones
    {0.220, 0.055},                      // Texture
}};

struct Source {
    const media::SampleBuffer& sample;
    double start;
    double end;
    double step;
    int direction;
    int64_t offset;
    mutable int32_t slotHint = -1;

    float read(int64_t frame, int channel) const noexcept {
        if (!sample.isStreaming()) return sample.at(frame, channel);
        float left, right;
        sample.readStereoFast(frame, slotHint, false, left, right);
        return channel == 0 ? left : right;
    }

    struct Channel {
        const Source& source;
        int channel;
        float operator[](int i) const noexcept {
            const double distance = static_cast<double>(source.offset + i) * source.step;
            if (distance < 0.0 || distance >= source.end - source.start) return 0.0f;
            const double pos = source.direction > 0 ? source.start + distance : source.end - 1.0 - distance;
            const double bounded = std::clamp(pos, source.start, source.end - 1.0);
            const auto frame = static_cast<int64_t>(bounded);
            const auto next = std::min(frame + 1, static_cast<int64_t>(source.end - 1.0));
            const float a = source.read(frame, channel);
            const float b = source.read(next, channel);
            return a + (b - a) * static_cast<float>(bounded - static_cast<double>(frame));
        }
    };

    Channel operator[](int channel) const noexcept { return {*this, std::min(channel, sample.channels - 1)}; }
};

} // namespace

struct SamplerStretchBank::Voice {
    signalsmith::stretch::SignalsmithStretch<float> dsp{0};
    std::array<float, kChunk> l{}, r{};
    double readStep = 1.0;
    double consumed = 0.0;
    int64_t fed = 0;
    bool prime = true;
};

SamplerStretchBank::SamplerStretchBank(double sampleRate, SamplerWarpMode mode)
    : sampleRate_(sampleRate), mode_(mode), voices_(std::make_unique<Voice[]>(kVoices)) {
    const auto& spec = kWarpSpecs[std::min<std::size_t>(static_cast<std::size_t>(mode), kWarpSpecs.size() - 1)];
    const auto window = std::clamp(static_cast<int>(sampleRate * spec.winSec), 512, 16384);
    const auto hop = std::clamp(static_cast<int>(sampleRate * spec.hopSec), 128, window / 2);
    for (std::size_t i = 0; i < kVoices; ++i) voices_[i].dsp.configure(2, window, hop, true);
}

SamplerStretchBank::~SamplerStretchBank() = default;

void SamplerStretchBank::begin(int index, double readStep, double initialOffset) noexcept {
    auto& v = voices_[static_cast<std::size_t>(index)];
    v.prime = true;
    v.readStep = readStep;
    v.consumed = initialOffset;
    v.fed = static_cast<int64_t>(std::llround(initialOffset));
}

void SamplerStretchBank::render(int index, const media::SampleBuffer& sample, double start, double end, int direction,
    double ratio, double pitchScale, float formantShift, int32_t frames) noexcept {
    auto& v = voices_[static_cast<std::size_t>(index)];
    v.dsp.setTransposeFactor(static_cast<float>(std::clamp(pitchScale, 0.0625, 16.0)));
    if (mode_ == SamplerWarpMode::ComplexPro)
        v.dsp.setFormantFactor(std::exp2(std::clamp(formantShift, -12.0f, 12.0f) / 12.0f), true);
    else
        v.dsp.setFormantFactor(1.0f, false);

    if (v.prime) {
        const auto preRoll = v.dsp.outputSeekLength(static_cast<float>(ratio));
        v.dsp.outputSeek(Source{sample, start, end, v.readStep, direction, v.fed}, preRoll);
        v.fed += preRoll;
        v.prime = false;
    }
    v.consumed += ratio * frames;
    const auto target = std::llround(v.consumed) + v.dsp.outputSeekLength(static_cast<float>(ratio));
    const auto input = static_cast<int>(std::clamp<int64_t>(
        target - v.fed, 0, std::max<int64_t>(frames, static_cast<int64_t>(std::ceil(2.0 * ratio * frames)))));
    float* out[] = {v.l.data(), v.r.data()};
    v.dsp.process(Source{sample, start, end, v.readStep, direction, v.fed}, input, out, frames);
    v.fed += input;
}

float SamplerStretchBank::left(int index, int offset) const noexcept {
    return voices_[static_cast<std::size_t>(index)].l[static_cast<std::size_t>(offset)];
}
float SamplerStretchBank::right(int index, int offset) const noexcept {
    return voices_[static_cast<std::size_t>(index)].r[static_cast<std::size_t>(offset)];
}

} // namespace nota
