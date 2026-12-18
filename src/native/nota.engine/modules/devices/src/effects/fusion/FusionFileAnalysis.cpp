// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "FusionFileSource.h"

#include <algorithm>
#include <cmath>
#include <bit>
#include <nota/math/Constants.h>

namespace nota::devices::fusion {

namespace {
constexpr std::array<double, 3> lowHz{60, 100, 0};
constexpr std::array<double, 3> highHz{12000, 8000, 20000};

int32_t analysisFrames(double rate) {
    return std::max<int32_t>(32, static_cast<int32_t>(0.005 * rate));
}

constexpr std::array<const char*, 9> kBankNames{{
    "User file",
    "Glass shards",
    "Metal impacts",
    "Breath whisper",
    "Bowed strings",
    "Rain texture",
    "Synth pulses",
    "Creature growl",
    "Drum hits",
}};

float guessLoopBpm(double seconds) {
    if (seconds <= 0.15) return 120.0f;
    float best = 120.0f;
    double bestDist = 1e9;
    for (int bars : {1, 2, 4, 8}) {
        const double bpm = (static_cast<double>(bars) * 4.0 * 60.0) / seconds;
        if (bpm >= 65.0 && bpm <= 190.0) {
            const double dist = std::abs(bpm - 120.0);
            if (dist < bestDist) {
                bestDist = dist;
                best = static_cast<float>(bpm);
            }
        }
    }
    return best;
}

RawUserAudio synthesizeFactoryRaw(int32_t bankIdx) {
    RawUserAudio raw;
    raw.sampleRate = 44100.0;
    raw.channels = 2;
    raw.frames = 88200; // 2.0 s = 1 bar at 120 BPM (16 crisp 16th-note regions)
    raw.metadataBpm = 120.0f;
    raw.name = kBankNames[static_cast<size_t>(std::clamp(bankIdx, 1, 8))];
    raw.samples.assign(static_cast<size_t>(raw.frames * 2), 0.0f);

    uint32_t rng = 0x9E3779B9u ^ static_cast<uint32_t>(bankIdx * 7919);
    auto nextNoise = [&]() -> float {
        rng = rng * 1664525u + 1013904223u;
        return static_cast<float>(static_cast<int32_t>(rng >> 8)) / 8388608.0f - 1.0f;
    };

    const int32_t stepLen = raw.frames / 16;
    for (int32_t i = 0; i < raw.frames; ++i) {
        const int32_t step = std::min<int32_t>(15, i / stepLen);
        const double localT = static_cast<double>(i - step * stepLen) / raw.sampleRate;
        const double t = static_cast<double>(i) / raw.sampleRate;
        const float dyn = 0.2f + 0.8f * static_cast<float>((step * 5 + 3) % 16) / 15.0f;
        float sL = 0.0f, sR = 0.0f;

        switch (bankIdx) {
        case 1: { // Glass shards
            const double f0 = 1100.0 + 380.0 * static_cast<double>(step % 7);
            const float env = static_cast<float>(std::exp(-localT * (22.0 + step)));
            sL = env * dyn *
                 static_cast<float>(std::sin(nota::math::tau<double> * f0 * localT) +
                                    0.6 * std::sin(nota::math::tau<double> * f0 * 2.73 * localT));
            sR = env * dyn *
                 static_cast<float>(std::sin(nota::math::tau<double> * (f0 * 1.01) * localT) +
                                    0.6 * std::sin(nota::math::tau<double> * f0 * 3.17 * localT));
            break;
        }
        case 2: { // Metal impacts
            const double f0 = 240.0 + 95.0 * static_cast<double>(step % 5);
            const float env = static_cast<float>(std::exp(-localT * 11.0));
            const double mod = 2.5 * env * std::sin(nota::math::tau<double> * f0 * 1.414 * localT);
            sL = env * dyn * static_cast<float>(std::sin(nota::math::tau<double> * f0 * localT + mod));
            sR = env * dyn * static_cast<float>(std::sin(nota::math::tau<double> * (f0 * 1.007) * localT - mod));
            break;
        }
        case 3: { // Breath whisper
            const float swell = 0.5f - 0.5f * static_cast<float>(std::cos(nota::math::tau<double> * localT / 0.125));
            const float n1 = nextNoise(), n2 = nextNoise();
            sL = swell * dyn * n1 * 0.65f;
            sR = swell * dyn * n2 * 0.65f;
            break;
        }
        case 4: { // Bowed strings
            const double f0 = 110.0 * std::pow(2.0, static_cast<double>(step / 4) * 3.0 / 12.0);
            for (int h = 1; h <= 8; ++h) {
                const float amp = dyn / static_cast<float>(h);
                sL += amp * static_cast<float>(std::sin(nota::math::tau<double> * f0 * h * t));
                sR += amp * static_cast<float>(std::sin(nota::math::tau<double> * (f0 * 1.003) * h * t + 0.4 * h));
            }
            sL *= 0.35f;
            sR *= 0.35f;
            break;
        }
        case 5: { // Rain texture
            const float burst = ((i * 17 + step * 313) % 97 == 0) ? 1.0f : 0.18f;
            sL = nextNoise() * burst * dyn * 0.6f;
            sR = nextNoise() * burst * dyn * 0.6f;
            break;
        }
        case 6: { // Synth pulses
            const double f0 = 65.41 * ((step % 3 == 0) ? 2.0 : 1.0);
            const float env = static_cast<float>(std::exp(-localT * 14.0));
            const double ph = std::fmod(f0 * t, 1.0);
            const float pw = (ph < 0.25 + 0.03 * step) ? 0.7f : -0.7f;
            sL = pw * env * dyn;
            sR = -pw * env * dyn;
            break;
        }
        case 7: { // Creature growl
            const double f0 = 52.0 + 14.0 * std::sin(nota::math::tau<double> * 3.0 * t);
            const double fm = 3.2 * std::sin(nota::math::tau<double> * (180.0 + 40.0 * step) * t);
            sL = dyn * 0.65f * static_cast<float>(std::tanh(1.6 * std::sin(nota::math::tau<double> * f0 * t + fm)));
            sR = dyn * 0.65f * static_cast<float>(std::tanh(1.6 * std::sin(nota::math::tau<double> * f0 * t - fm)));
            break;
        }
        default: { // Drum hits
            const int kind = step % 4;
            const float env = static_cast<float>(std::exp(-localT * (kind == 0 ? 16.0 : (kind == 2 ? 22.0 : 45.0))));
            const double f = kind == 0 ? (55.0 + 110.0 * std::exp(-localT * 40.0)) : 210.0;
            const float tone = static_cast<float>(std::sin(nota::math::tau<double> * f * localT));
            const float nz = nextNoise();
            const float v = kind == 0 ? tone : (kind == 2 ? (0.4f * tone + 0.7f * nz) : 0.6f * nz);
            sL = v * env * dyn;
            sR = v * env * dyn;
            break;
        }
        }
        raw.samples[static_cast<size_t>(i * 2)] = std::clamp(sL, -1.0f, 1.0f);
        raw.samples[static_cast<size_t>(i * 2 + 1)] = std::clamp(sR, -1.0f, 1.0f);
    }
    return raw;
}
} // namespace

float BrightnessFrame::value(size_t range) const noexcept {
    if (magnitude[range] < 1e-10) return 0;
    const double hz = moment[range] / magnitude[range];
    // Log spacing gives voices and bass the same resolution as bright hits.
    return static_cast<float>(std::log1p(hz / 200.0) / std::log1p(highHz[range] / 200.0));
}

void BrightnessAnalyzer::prepare(double rate, int32_t frames) {
    const auto size = std::bit_ceil(static_cast<unsigned>(frames));
    fft_.resize(static_cast<int32_t>(size));
    samples_.assign(size, 0);
    spectrum_.resize(size / 2);
    window_.resize(static_cast<size_t>(frames));
    math::Windowing::fillHann(window_.data(), frames);
    binHz_ = rate / size;
    for (size_t r = 0; r < 3; ++r) {
        first_[r] = static_cast<size_t>(std::ceil(lowHz[r] / binHz_));
        end_[r] = std::min(spectrum_.size(), static_cast<size_t>(highHz[r] / binHz_) + 1);
    }
    reset();
}

BrightnessFrame BrightnessAnalyzer::analyse() noexcept {
    fft_.forwardPacked(samples_.data(), spectrum_.data());
    spectrum_[0].imag(0); // Packed Nyquist is outside the DC bin.
    BrightnessFrame frame;
    for (size_t k = 0; k < end_[2]; ++k) {
        const double magnitude = std::abs(spectrum_[k]);
        const double moment = magnitude * static_cast<double>(k) * binHz_;
        for (size_t r = 0; r < 3; ++r) {
            if (k < first_[r] || k >= end_[r]) continue;
            frame.magnitude[r] += magnitude;
            frame.moment[r] += moment;
        }
    }
    return frame;
}

void FusionFileSource::prepare(double sr) {
    sr_ = sr > 8000.0 ? sr : 44100.0;
    analyzer_.prepare(sr_, analysisFrames(sr_));
    rmsPole_ = static_cast<float>(std::exp(-1.0 / (0.035 * sr_)));

    // Process-wide factory model cache keyed by sample rate so multi-instance sessions build once
    static std::mutex sCacheMu;
    static double sCachedSr = 0.0;
    static std::array<std::shared_ptr<const PreparedFileModel>, kFactoryCount> sCached{};
    {
        std::lock_guard<std::mutex> lk(sCacheMu);
        if (std::abs(sCachedSr - sr_) > 1.0 || !sCached[0]) {
            for (int32_t b = 0; b < kFactoryCount; ++b) {
                const auto raw = synthesizeFactoryRaw(b + 1);
                sCached[static_cast<size_t>(b)] = buildPreparedModel(raw, sr_, static_cast<uint64_t>(b + 1));
            }
            sCachedSr = sr_;
        }
        factoryModels_ = sCached;
    }

    {
        std::lock_guard<std::mutex> lk(userMu_);
        if (rawUser_ && rawUser_->frames > 0) {
            publishPreparedUser(
                buildPreparedModel(*rawUser_, sr_, nextModelId_.fetch_add(1, std::memory_order_relaxed)));
        }
    }
    prepared_ = true;
    reset();
}

std::shared_ptr<PreparedFileModel> FusionFileSource::buildPreparedModel(
    const RawUserAudio& raw, double targetSr, uint64_t id) {
    auto m = std::make_shared<PreparedFileModel>();
    m->id = id;
    m->name = raw.name;
    m->sampleRate = targetSr;

    const double srcSr = raw.sampleRate > 1000.0 ? raw.sampleRate : 44100.0;
    const double ratio = srcSr / targetSr;
    const int32_t outFrames =
        std::max<int32_t>(16, static_cast<int32_t>(std::llround(static_cast<double>(raw.frames) / ratio)));
    m->frames = outFrames;
    m->stereo.resize(static_cast<size_t>(outFrames * 2), 0.0f);

    const auto sampleAt = [&](int32_t f, int32_t c) -> float {
        const int32_t fc = std::clamp(f, 0, raw.frames - 1);
        const int32_t ch = raw.channels > 1 ? c : 0;
        return raw.samples[static_cast<size_t>(fc * raw.channels + ch)];
    };

    // 4-point cubic Hermite resample
    for (int32_t i = 0; i < outFrames; ++i) {
        const double pos = static_cast<double>(i) * ratio;
        const int32_t i1 = static_cast<int32_t>(std::floor(pos));
        const float t = static_cast<float>(pos - static_cast<double>(i1));
        for (int32_t c = 0; c < 2; ++c) {
            const float y0 = sampleAt(i1 - 1, c);
            const float y1 = sampleAt(i1, c);
            const float y2 = sampleAt(i1 + 1, c);
            const float y3 = sampleAt(i1 + 2, c);
            const float c1 = 0.5f * (y2 - y0);
            const float c2 = y0 - 2.5f * y1 + 2.0f * y2 - 0.5f * y3;
            const float c3 = 0.5f * (y3 - y0) + 1.5f * (y1 - y2);
            m->stereo[static_cast<size_t>(i * 2 + c)] = ((c3 * t + c2) * t + c1) * t + y1;
        }
    }

    const double secs = static_cast<double>(outFrames) / targetSr;
    m->autoBpm = raw.metadataBpm >= 40.0f ? raw.metadataBpm : guessLoopBpm(secs);

    // 256-bin waveform overview
    float maxOverview = 1e-6f;
    for (int32_t b = 0; b < 256; ++b) {
        const int32_t f0 = static_cast<int32_t>(static_cast<int64_t>(b) * outFrames / 256);
        const int32_t f1 = std::max(f0 + 1, static_cast<int32_t>(static_cast<int64_t>(b + 1) * outFrames / 256));
        float pk = 0.0f;
        for (int32_t f = f0; f < f1 && f < outFrames; ++f) {
            pk = std::max(pk, std::max(std::abs(m->stereo[static_cast<size_t>(f * 2)]),
                                  std::abs(m->stereo[static_cast<size_t>(f * 2 + 1)])));
        }
        m->waveOverview[static_cast<size_t>(b)] = pk;
        maxOverview = std::max(maxOverview, pk);
    }
    for (float& v : m->waveOverview) v /= maxOverview;

    // 5 ms chunk prefix tables for instant zero-allocation audio-thread slicing
    m->chunkFrames = analysisFrames(targetSr);
    m->chunkCount = (outFrames + m->chunkFrames - 1) / m->chunkFrames;
    const size_t cc = static_cast<size_t>(m->chunkCount);
    m->prefixSq.assign(cc + 1, 0.0);
    m->chunkPeak.assign(cc, 0.0f);

    BrightnessAnalyzer analyzer;
    analyzer.prepare(targetSr, m->chunkFrames);
    for (size_t r = 0; r < 3; ++r) {
        m->prefixMagnitude[r].assign(cc + 1, 0.0);
        m->prefixMoment[r].assign(cc + 1, 0.0);
    }

    for (int32_t c = 0; c < m->chunkCount; ++c) {
        const int32_t f0 = c * m->chunkFrames;
        const int32_t f1 = std::min(outFrames, f0 + m->chunkFrames);
        double sq = 0.0;
        float pk = 0.0f;
        BrightnessFrame brightness;
        for (int32_t f = f0; f < f1; ++f) {
            const float l = m->stereo[static_cast<size_t>(f * 2)];
            const float rCh = m->stereo[static_cast<size_t>(f * 2 + 1)];
            const float mono = 0.5f * (l + rCh);
            sq += static_cast<double>(mono) * static_cast<double>(mono);
            pk = std::max(pk, std::max(std::abs(l), std::abs(rCh)));
            analyzer.push(mono, brightness);
        }
        for (int32_t f = f1; f < f0 + m->chunkFrames; ++f) analyzer.push(0, brightness);
        const size_t ci = static_cast<size_t>(c);
        m->prefixSq[ci + 1] = m->prefixSq[ci] + sq;
        m->chunkPeak[ci] = pk;
        for (size_t r = 0; r < 3; ++r) {
            m->prefixMagnitude[r][ci + 1] = m->prefixMagnitude[r][ci] + brightness.magnitude[r];
            m->prefixMoment[r][ci + 1] = m->prefixMoment[r][ci] + brightness.moment[r];
        }
    }
    prepareSliceTables(*m);
    // The playback snapshot only needs the finished slice tables.
    m->prefixSq = {};
    m->chunkPeak = {};
    m->prefixMoment = {};
    m->prefixMagnitude = {};
    return m;
}

int32_t FusionFileSource::readWaveform(int32_t bank, float* dst, int32_t maxSamples) const noexcept {
    if (!dst || maxSamples <= 0) return 0;
    std::lock_guard<std::mutex> lock(userMu_);
    const PreparedFileModel* model = nullptr;
    if (bank == 0) {
        const int32_t slot = publishedSlot_.load(std::memory_order_acquire);
        if (slot >= 0) model = userSlots_[static_cast<size_t>(slot)].get();
    } else {
        const int32_t fIdx = std::clamp(bank - 1, 0, kFactoryCount - 1);
        model = factoryModels_[static_cast<size_t>(fIdx)].get();
    }
    if (!model) return 0;
    const int32_t n = std::min<int32_t>(maxSamples, 256);
    for (int32_t i = 0; i < n; ++i) { dst[i] = model->waveOverview[static_cast<size_t>((i * 256) / n)]; }
    return n;
}

std::string FusionFileSource::displayName(int32_t bank) const {
    if (bank > 0 && bank <= kFactoryCount) return kBankNames[static_cast<size_t>(bank)];
    std::lock_guard<std::mutex> lk(userMu_);
    if (rawUser_ && !rawUser_->name.empty()) return rawUser_->name;
    if (!missingName_.empty()) return missingName_;
    return "";
}

std::string FusionFileSource::userPath() const {
    std::lock_guard<std::mutex> lk(userMu_);
    if (rawUser_) return rawUser_->originPath;
    return missingPath_;
}

} // namespace nota::devices::fusion
