// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "nota/media/Warp.h"
#include "nota/media/AudioCodecRegistry.h"
#include "nota/media/IAudioDecoder.h"
#include "nota/media/SampleBuffer.h"

#include <memory>
#include <cstdint>
#include <cstddef>
#include <signalsmith-stretch/signalsmith-stretch.h>

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <vector>

namespace nota::media {

namespace {

constexpr int kMaxBlock = 16384;
constexpr double kMaxRatio = 4.0;
constexpr double kNoPos = -1e18;

// Cache building runs off the audio callback. A private decoder gives it complete PCM
// without competing with playback for pages or inheriting its silence-on-miss policy.
class WarpSampleReader {
  public:
    void setSample(const SampleBuffer& sample) {
        if (sample_ == &sample) return;
        sample_ = &sample;
        fallbackHint_ = -1;
        for (auto& block : blocks_) block.first = -1;
        decoder_ = sample.isStreaming() ? AudioCodecRegistry::instance().openDecoder(sample.source->path()) : nullptr;
        if (decoder_ && decoder_->info().channels != sample.channels) decoder_.reset();
    }

    std::array<float, 2> stereo(int64_t frame) {
        if (frame < 0 || frame >= sample_->frames) return {};
        if (!decoder_) {
            std::array<float, 2> pair{};
            sample_->readStereoFast(frame, fallbackHint_, true, pair[0], pair[1]);
            return pair;
        }

        const int64_t index = frame / kFramesPerBlock;
        auto& block = blocks_[static_cast<size_t>(index) % blocks_.size()];
        const int64_t first = index * kFramesPerBlock;
        if (block.first != first) load(block, first);
        const int64_t offset = frame - first;
        if (offset >= block.frames) return {};
        const auto* pcm = block.pcm.data() + offset * sample_->channels;
        return {pcm[0], sample_->channels > 1 ? pcm[1] : pcm[0]};
    }

  private:
    static constexpr int64_t kFramesPerBlock = 16384;
    struct Block {
        int64_t first = -1;
        int64_t frames = 0;
        std::vector<float> pcm;
    };

    void load(Block& block, int64_t first) {
        block.first = first;
        block.frames = 0;
        if (!decoder_->seekToFrame(first)) return;
        const int64_t count = std::min(kFramesPerBlock, sample_->frames - first);
        block.pcm.resize(static_cast<size_t>(count * sample_->channels));
        while (block.frames < count) {
            const auto got =
                decoder_->readFrames(count - block.frames, block.pcm.data() + block.frames * sample_->channels);
            if (got <= 0) break;
            block.frames += got;
        }
    }

    const SampleBuffer* sample_ = nullptr;
    std::unique_ptr<IAudioDecoder> decoder_;
    std::array<Block, 2> blocks_;
    int32_t fallbackHint_ = -1;
};

void configureForMode(signalsmith::stretch::SignalsmithStretch<float>& st, WarpMode mode, int channels, double sr) {
    const int ch = std::max(1, channels);
    switch (mode) {
    case WarpMode::Beats: st.configure(ch, static_cast<int>(sr * 0.06), static_cast<int>(sr * 0.012)); break;
    case WarpMode::Tones: st.configure(ch, static_cast<int>(sr * 0.10), static_cast<int>(sr * 0.025)); break;
    case WarpMode::Texture: st.configure(ch, static_cast<int>(sr * 0.22), static_cast<int>(sr * 0.055)); break;
    case WarpMode::ComplexPro:
    case WarpMode::Complex:
    default: st.presetDefault(ch, static_cast<float>(sr)); break;
    }
}

} // namespace

struct ClipWarpStream::Impl {
    signalsmith::stretch::SignalsmithStretch<float> st;
    WarpSampleReader reader;
    std::array<std::vector<float>, 2> in, out;
    std::array<float*, 2> inPtr{}, outPtr{};
    int channels = 0;
    WarpMode mode = WarpMode::Complex;
    float pitch = 0.0f;
    double devSR = 0.0;
    bool rePitch = false;
    bool reverseSource = false;
    std::atomic<bool> ready{false};

    double expectedOutPos = kNoPos;
    int64_t fedInt = 0;
    double lead = 0.0;

    int inputCap() const { return static_cast<int>(kMaxBlock * kMaxRatio) + 8192; }

    static double srcAtOutput(double o, const std::vector<WarpMarker>& m, double /*warpBeats*/, double spb) {
        if (m.size() < 2 || spb <= 0.0) return 0.0;
        const double beat = o / spb;
        if (beat <= m.front().beat) return m.front().srcFrame;
        if (beat >= m.back().beat) return m.back().srcFrame;
        for (size_t i = 0; i + 1 < m.size(); ++i) {
            if (beat < m[i + 1].beat) {
                const double span = m[i + 1].beat - m[i].beat;
                if (span <= 0.0) return m[i].srcFrame;
                const double t = (beat - m[i].beat) / span;
                return m[i].srcFrame + (m[i + 1].srcFrame - m[i].srcFrame) * t;
            }
        }
        return m.back().srcFrame;
    }

    static double ratioAt(double o, const std::vector<WarpMarker>& m, double warpBeats, double spb) {
        const double a = srcAtOutput(o, m, warpBeats, spb);
        const double b = srcAtOutput(o + spb, m, warpBeats, spb);
        double r = (b - a) / spb;
        if (!(r > 0.0)) r = 1.0;
        return std::clamp(r, 1.0 / kMaxRatio, kMaxRatio);
    }

    void readSource(const SampleBuffer& src, int64_t start, int n) {
        for (int i = 0; i < n; ++i) {
            const int64_t f = reverseSource ? src.frames - 1 - (start + i) : start + i;
            const auto [left, right] = reader.stereo(f);
            in[0][static_cast<size_t>(i)] = left;
            if (channels == 2) in[1][static_cast<size_t>(i)] = right;
        }
    }
};

ClipWarpStream::ClipWarpStream() : d_(std::make_unique<Impl>()) {}
ClipWarpStream::~ClipWarpStream() = default;

bool ClipWarpStream::ready() const {
    return d_->ready.load(std::memory_order_acquire);
}

void ClipWarpStream::configure(
    int channels, WarpMode mode, float pitchSemitones, double srcSR, double devSR, bool reverseSource) {
    Impl& d = *d_;
    d.ready.store(false, std::memory_order_release);
    d.channels = std::clamp(channels, 1, 2);
    d.mode = mode;
    d.pitch = pitchSemitones;
    d.devSR = devSR > 0.0 ? devSR : 44100.0;
    const double srSR = srcSR > 0.0 ? srcSR : d.devSR;
    d.rePitch = (mode == WarpMode::RePitch);
    d.reverseSource = reverseSource;
    d.expectedOutPos = kNoPos;
    d.fedInt = 0;
    d.lead = 0.0;
    d.reader = {};

    const int cap = d.inputCap();
    for (size_t c = 0; c < 2; ++c) {
        d.in[c].assign(static_cast<size_t>(cap), 0.0f);
        d.out[c].assign(static_cast<size_t>(kMaxBlock), 0.0f);
        d.inPtr[c] = d.in[c].data();
        d.outPtr[c] = d.out[c].data();
    }

    if (!d.rePitch) {
        configureForMode(d.st, mode, d.channels, d.devSR);
        const double factor = std::pow(2.0, static_cast<double>(pitchSemitones) / 12.0) * (srSR / d.devSR);
        d.st.setTransposeFactor(static_cast<float>(factor));
        if (mode == WarpMode::ComplexPro) { d.st.setFormantFactor(static_cast<float>(srSR / d.devSR), true); }
        d.st.reset();
        const int warmIn = std::min(cap, kMaxBlock);
        d.st.process(d.inPtr.data(), warmIn, d.outPtr.data(), kMaxBlock);
        d.st.seek(d.inPtr.data(), d.st.seekLength(), 1.0);
        const int warmSeek = std::min(cap, d.st.inputLatency() + d.st.outputLatency() + 1);
        d.st.outputSeek(d.inPtr.data(), warmSeek);
        d.st.reset();
    }
    d.ready.store(true, std::memory_order_release);
}

void ClipWarpStream::render(float* out, int frames, double outStartSamples, const std::vector<WarpMarker>& markers,
    double warpBeats, const SampleBuffer& src, double spb, double /*devSR*/, float gain) {
    Impl& d = *d_;
    if (frames <= 0 || markers.size() < 2 || spb <= 0.0) return;
    if (!d.ready.load(std::memory_order_acquire)) return;
    d.reader.setSample(src);

    if (d.rePitch) {
        for (int i = 0; i < frames; ++i) {
            const double sp = Impl::srcAtOutput(outStartSamples + i, markers, warpBeats, spb);
            const int64_t i0 = static_cast<int64_t>(sp);
            const double frac = sp - static_cast<double>(i0);
            const int64_t a = d.reverseSource ? src.frames - 1 - i0 : i0;
            const int64_t b = d.reverseSource ? a - 1 : a + 1;
            const auto [l0, r0] = d.reader.stereo(a);
            const auto [l1, r1] = d.reader.stereo(b);
            out[i * 2] += static_cast<float>(l0 + (l1 - l0) * frac) * gain;
            out[i * 2 + 1] += static_cast<float>(r0 + (r1 - r0) * frac) * gain;
        }
        return;
    }

    const double ratio = Impl::ratioAt(outStartSamples, markers, warpBeats, spb);

    if (d.expectedOutPos == kNoPos || std::fabs(outStartSamples - d.expectedOutPos) > 0.5) {
        const double srcTarget = Impl::srcAtOutput(outStartSamples, markers, warpBeats, spb);
        int inLen = d.st.inputLatency() + static_cast<int>(std::ceil(ratio * d.st.outputLatency()));
        inLen = std::clamp(inLen, 1, d.inputCap());
        const int64_t start = static_cast<int64_t>(std::llround(srcTarget));
        d.readSource(src, start, inLen);
        d.st.outputSeek(d.inPtr.data(), inLen);
        d.fedInt = start + inLen;
        d.lead = static_cast<double>(d.fedInt) - srcTarget;
        d.expectedOutPos = outStartSamples;
    }

    const double srcTargetAbs = Impl::srcAtOutput(outStartSamples + frames, markers, warpBeats, spb) + d.lead;
    const int srcLen = std::clamp(static_cast<int>(std::llround(srcTargetAbs) - d.fedInt), 0, d.inputCap());
    d.readSource(src, d.fedInt, srcLen);
    d.st.process(d.inPtr.data(), srcLen, d.outPtr.data(), frames);
    d.fedInt += srcLen;

    const float* o0 = d.out[0].data();
    const float* o1 = d.channels == 2 ? d.out[1].data() : d.out[0].data();
    for (int i = 0; i < frames; ++i) {
        out[i * 2] += o0[i] * gain;
        out[i * 2 + 1] += o1[i] * gain;
    }

    d.expectedOutPos = outStartSamples + frames;
}

} // namespace nota::media
