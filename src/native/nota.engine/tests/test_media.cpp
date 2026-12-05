// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "nota/media/AudioCodecRegistry.h"
#include "nota/media/AudioCodecTypes.h"
#include "nota/media/AudioFile.h"
#include "nota/media/AudioImport.h"
#include "nota/media/IAudioDecoder.h"
#include "nota/media/SampleAnalysis.h"
#include "nota/media/StreamingAudioSource.h"
#include "nota/media/Warp.h"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <atomic>
#include <cstdio>
#include <filesystem>
#include <memory>
#include <nota/math/Constants.h>
#include <string>
#include <thread>
#include <vector>

namespace {

#define CHECK(cond)                                                                                                    \
    do {                                                                                                               \
        if (!(cond)) {                                                                                                 \
            std::fprintf(stderr, "FAIL %s:%d: %s\n", __FILE__, __LINE__, #cond);                                       \
            return 1;                                                                                                  \
        }                                                                                                              \
    } while (0)

class MockDecoder final : public nota::media::IAudioDecoder {
  public:
    bool open(const std::string& path) override {
        open_ = !path.empty();
        pos_ = 0;
        info_ = {2, 48000.0, 4800, nota::media::SampleFormat::Float32, true, "mockfmt"};
        return open_;
    }
    void close() noexcept override { open_ = false; }
    bool isOpen() const noexcept override { return open_; }
    nota::media::AudioStreamInfo info() const noexcept override { return info_; }
    bool seekToFrame(int64_t frame) override {
        pos_ = std::clamp<int64_t>(frame, 0, info_.totalFrames);
        return true;
    }
    int64_t readFrames(int64_t maxFrames, float* out) override {
        if (!open_ || !out || maxFrames <= 0) return 0;
        const int64_t n = std::min(maxFrames, info_.totalFrames - pos_);
        for (int64_t i = 0; i < n; ++i) {
            out[i * 2] = 0.25f;
            out[i * 2 + 1] = -0.25f;
        }
        pos_ += n;
        return n;
    }

  private:
    bool open_ = false;
    int64_t pos_ = 0;
    nota::media::AudioStreamInfo info_{};
};

int testRegistryAndMockDecoder() {
    auto& reg = nota::media::AudioCodecRegistry::instance();
    CHECK(reg.supportsDecodeExtension(".WAV"));
    CHECK(reg.supportsDecodeExtension("song.flac"));
    CHECK(reg.supportsDecodeExtension("mp3"));
    CHECK(reg.supportsEncodeFormat("wav"));
    CHECK(reg.supportsEncodeFormat("flac"));
    CHECK(reg.supportsEncodeFormat("mp3"));
    CHECK(!reg.supportsDecodeExtension("ogg"));

    nota::media::AudioCodecDescriptor mockDesc;
    mockDesc.formatId = "mockfmt";
    mockDesc.displayName = "Mock Test Format";
    mockDesc.extensions = {"mck"};
    mockDesc.canDecode = true;
    reg.registerDecoder(mockDesc, [] { return std::make_unique<MockDecoder>(); });
    CHECK(reg.supportsDecodeExtension("path/to/AUDIO.MCK"));

    auto buf = nota::media::decodeAudioFile("/virtual/sample.MCK");
    CHECK(buf != nullptr);
    CHECK(buf->frames == 4800);
    CHECK(buf->channels == 2);
    CHECK(std::fabs(buf->at(10, 0) - 0.25f) < 1e-6f);
    CHECK(std::fabs(buf->at(10, 1) + 0.25f) < 1e-6f);
    return 0;
}

std::vector<float> makeMusicalTestSignal(double sr, double seconds, double bpm) {
    const int64_t frames = static_cast<int64_t>(sr * seconds);
    const int64_t beatSamples = static_cast<int64_t>(sr * 60.0 / bpm);
    std::vector<float> pcm(static_cast<size_t>(frames) * 2, 0.0f);
    for (int64_t i = 0; i < frames; ++i) {
        const float t = static_cast<float>(static_cast<double>(i) / sr);
        const int64_t inBeat = i % beatSamples;
        const float beatPhase = static_cast<float>(inBeat) / static_cast<float>(sr);
        const float chordEnv = std::exp(-beatPhase * 8.0f);
        const float hitEnv = inBeat < static_cast<int64_t>(sr * 0.015)
                                 ? (1.0f - static_cast<float>(inBeat) / static_cast<float>(sr * 0.015))
                                 : 0.0f;
        const float chord = chordEnv * (0.25f * std::sin(nota::math::tau<float> * 261.63f * t) +
                                           0.20f * std::sin(nota::math::tau<float> * 329.63f * t) +
                                           0.18f * std::sin(nota::math::tau<float> * 392.00f * t));
        const float hit = 0.35f * hitEnv * std::sin(nota::math::tau<float> * 110.0f * t);
        const float sig = chord + hit;
        pcm[static_cast<size_t>(i) * 2] = sig * 0.85f;
        pcm[static_cast<size_t>(i) * 2 + 1] = sig * 0.65f;
    }
    return pcm;
}

int testSharedStreamingWindows(const std::string& path, const nota::media::SampleBuffer& decoded) {
    using nota::media::StreamingAudioSource;
    constexpr int64_t pageFrames = StreamingAudioSource::kPageFrames;
    constexpr int64_t first = 4 * pageFrames + 128;
    constexpr int64_t second = 28 * pageFrames + 128;
    auto source = StreamingAudioSource::open(path);
    CHECK(source);

    // Two playheads on the same file, moving in opposite directions.
    source->preparePlaybackWindow(first, first + 511, false, false);
    source->preparePlaybackWindow(second - 511, second, true, false);
    for (int i = 0; i < 8; ++i) source->servicePrefetchStep();
    CHECK(source->runtimeStats().pagesServedAsync >= 12);
    CHECK(source->runtimeStats().pagesServedSync == 0);

    auto matches = [&](int64_t frame, int32_t& hint) {
        float l, r;
        source->readStereoHinted(frame, hint, false, l, r);
        return l == decoded.at(frame, 0) && r == decoded.at(frame, 1);
    };
    int32_t firstHint = -1;
    int32_t secondHint = -1;
    for (int offset = 0; offset < 512; ++offset) {
        CHECK(matches(first + offset, firstHint));
        CHECK(matches(second - offset, secondHint));
    }

    // Force replacement in the same cache set while multiple workers read those pages.
    constexpr int64_t conflictingPages[] = {4, 12, 20, 28, 36};
    bool correct[2] = {true, true};
    int hits[2] = {};
    auto read = [&](int reader) {
        int32_t hint = -1;
        for (int i = 0; i < 200000; ++i) {
            const int64_t frame = conflictingPages[(i + reader) % 5] * pageFrames + 128;
            float l, r;
            source->readStereoHinted(frame, hint, false, l, r);
            if (l == 0.0f && r == 0.0f) continue; // a page can be absent during a seek
            if (l != decoded.at(frame, 0) || r != decoded.at(frame, 1)) correct[reader] = false;
            ++hits[reader];
        }
    };
    std::jthread a(read, 0);
    std::jthread b(read, 1);
    for (int i = 0; i < 2000; ++i) {
        const int64_t frame = conflictingPages[i % 5] * pageFrames;
        source->preparePlaybackWindow(frame, frame, false, true);
    }
    a.join();
    b.join();
    CHECK(correct[0] && correct[1]);
    CHECK(hits[0] > 0 && hits[1] > 0);
    return 0;
}

// An offline read (export, bounce) must return the file's samples even while parallel
// renderers keep every slot of the cache set pinned for a moment: it waits for a slot
// instead of writing silence.
int testOfflineReadsWhileSlotsArePinned(const std::string& path, const nota::media::SampleBuffer& decoded) {
    using nota::media::StreamingAudioSource;
    constexpr int64_t pageFrames = StreamingAudioSource::kPageFrames;
    constexpr int64_t sets = StreamingAudioSource::kNumSets;
    auto source = StreamingAudioSource::open(path);
    CHECK(source);

    // Five pages of one four-way set: cycling through them misses on every read, and the
    // live readers keep whichever four are resident pinned.
    constexpr int64_t pages[] = {4, 4 + sets, 4 + 2 * sets, 4 + 3 * sets, 4 + 4 * sets};
    CHECK((pages[4] + 1) * pageFrames <= decoded.frames);
    std::atomic<bool> stop{false};
    auto pin = [&](int reader) {
        int32_t hint = -1;
        while (!stop.load(std::memory_order_relaxed)) {
            float l, r;
            source->readStereoHinted(pages[reader % 5] * pageFrames + 64, hint, false, l, r);
        }
    };
    std::vector<std::jthread> readers;
    for (int i = 0; i < 15; ++i) readers.emplace_back(pin, i);

    // Offline reads: each one must load its page and return the file's samples.
    int silent = 0, reads = 0;
    for (int round = 0; round < 4000; ++round) {
        for (int64_t page : pages) {
            const int64_t frame = page * pageFrames + 256;
            int32_t hint = -1;
            float l, r;
            source->readStereoHinted(frame, hint, true, l, r);
            ++reads;
            if (l != decoded.at(frame, 0) || r != decoded.at(frame, 1)) ++silent;
        }
    }
    stop.store(true, std::memory_order_relaxed);
    readers.clear();
    std::printf("  offline reads under pinning: %d of %d wrong\n", silent, reads);
    CHECK(reads > 0);
    CHECK(silent == 0);
    return 0;
}

int testCodecsRoundTripImportStreamAnalysisAndWarp() {
    namespace fs = std::filesystem;
    const fs::path tmpDir = fs::temp_directory_path() / "nota_test_media_suite";
    fs::create_directories(tmpDir);

    constexpr int32_t kSr = 44100;
    const auto stereo = makeMusicalTestSignal(kSr, 8.0, 120.0);
    const int32_t totalFrames = static_cast<int32_t>(stereo.size() / 2);

    auto& reg = nota::media::AudioCodecRegistry::instance();

    const fs::path wavPath = tmpDir / "test_24.wav";
    const fs::path flacPath = tmpDir / "test_16_dither.flac";
    const fs::path mp3Path = tmpDir / "test_320.mp3";

    {
        nota::media::AudioEncodeConfig cfg;
        cfg.channels = 2;
        cfg.sampleRate = kSr;
        cfg.bitsPerSample = 24;
        auto enc = reg.openEncoder("wav", wavPath.string(), cfg);
        CHECK(enc != nullptr);
        CHECK(enc->writeFrames(stereo.data(), totalFrames));
        CHECK(enc->close());
    }
    {
        nota::media::AudioEncodeConfig cfg;
        cfg.channels = 2;
        cfg.sampleRate = kSr;
        cfg.bitsPerSample = 16;
        cfg.dither = true;
        auto enc = reg.openEncoder("flac", flacPath.string(), cfg);
        CHECK(enc != nullptr);
        CHECK(enc->writeFrames(stereo.data(), totalFrames));
        CHECK(enc->close());
    }
    {
        nota::media::AudioEncodeConfig cfg;
        cfg.channels = 2;
        cfg.sampleRate = kSr;
        cfg.bitrateKbps = 320;
        auto enc = reg.openEncoder("mp3", mp3Path.string(), cfg);
        CHECK(enc != nullptr);
        CHECK(enc->writeFrames(stereo.data(), totalFrames));
        CHECK(enc->close());
    }

    auto wavBuf = nota::media::decodeAudioFile(wavPath.string());
    CHECK(wavBuf && wavBuf->frames == totalFrames && wavBuf->channels == 2);
    CHECK(wavBuf->hasPeakTable() && wavBuf->hasRmsTable());

    auto flacBuf = nota::media::decodeAudioFile(flacPath.string());
    CHECK(flacBuf && flacBuf->frames == totalFrames && flacBuf->channels == 2);

    auto mp3Buf = nota::media::decodeAudioFile(mp3Path.string());
    CHECK(mp3Buf && mp3Buf->frames > totalFrames - 4096 && mp3Buf->channels == 2);

    // Compare sequential and random page reads with a full gapless decode.
    auto mp3Decoder = reg.openDecoder(mp3Path.string());
    CHECK(mp3Decoder != nullptr);
    std::vector<float> page(8192 * 2);
    for (const int64_t frame :
        {int64_t{0}, int64_t{8192}, int64_t{16384}, int64_t{100000}, int64_t{32768}, int64_t{40960}}) {
        CHECK(mp3Decoder->seekToFrame(frame));
        CHECK(mp3Decoder->readFrames(8192, page.data()) == 8192);
        for (int64_t i = 0; i < 8192 * 2; ++i)
            CHECK(
                std::fabs(page[static_cast<size_t>(i)] - mp3Buf->samples[static_cast<size_t>(frame * 2 + i)]) < 1e-6f);
    }
    mp3Decoder.reset();

    // Streaming round-trip
    nota::media::AudioDecodeOptions streamOpts;
    streamOpts.policy = nota::media::SampleLoadPolicy::StreamAlways;
    auto streamBuf = nota::media::decodeAudioFile(wavPath.string(), streamOpts);
    CHECK(streamBuf && streamBuf->isStreaming());
    float sl = 0.0f, sr = 0.0f;
    streamBuf->source->primeAround(kSr * 2);
    streamBuf->readStereo(kSr * 2, sl, sr);
    CHECK(std::fabs(sl - wavBuf->at(kSr * 2, 0)) < 1e-4f);

    CHECK(testSharedStreamingWindows(wavPath.string(), *wavBuf) == 0);
    CHECK(testOfflineReadsWhileSlotsArePinned(wavPath.string(), *wavBuf) == 0);

    // Incremental import job
    auto job = nota::media::AudioImportJob::open(flacPath.string());
    CHECK(job != nullptr);
    while (!job->done()) {
        const int32_t rc = job->step(16384);
        CHECK(rc >= 0);
    }
    CHECK(job->buffer() && job->decodedFrames() == totalFrames);

    // A cached preview must finish with measured peaks and RMS while staying streamed.
    auto seeded = nota::media::AudioImportJob::open(flacPath.string(), 0.0, streamOpts);
    CHECK(seeded != nullptr);
    const auto& measured = job->buffer();
    std::vector<float> preview(measured->peakTable.size(), 0.0f);
    CHECK(seeded->seedPeakTable(preview.data(), static_cast<int64_t>(preview.size())));
    while (!seeded->done()) CHECK(seeded->step(10000) >= 0);
    const auto& finished = seeded->buffer();
    CHECK(finished && finished->isStreaming() && finished->frames == totalFrames);
    CHECK(finished->peakTable == measured->peakTable);
    CHECK(finished->rmsTable == measured->rmsTable);
    const auto syncReads = finished->source->runtimeStats().pagesServedSync;
    CHECK(seeded->peaks(page.data(), 2048) == 2048);
    CHECK(finished->source->runtimeStats().pagesServedSync == syncReads);
    seeded.reset();

    // Tempo + analysis
    const double bpm = job->detectTempo();
    CHECK(bpm >= 118.0 && bpm <= 122.0);
    const auto features = nota::media::analyzeSample(*wavBuf, wavBuf->frames);
    CHECK(features.bpm >= 118.0 && features.bpm <= 122.0);
    CHECK(features.keyTonic == 0); // C

    // ClipWarpStream offline/RT render check (Complex + RePitch)
    nota::media::ClipWarpStream warp;
    warp.configure(2, nota::media::WarpMode::Complex, 0.0f, kSr, kSr, false);
    CHECK(warp.ready());
    const std::vector<nota::media::WarpMarker> markers{{0.0, 0.0}, {static_cast<double>(totalFrames), 8.0}};
    std::vector<float> warped(512 * 2, 0.0f);
    warp.render(warped.data(), 512, 0.0, markers, 8.0, *wavBuf, kSr * 0.5, kSr, 1.0f);
    float maxOut = 0.0f;
    for (float x : warped) maxOut = std::max(maxOut, std::fabs(x));
    CHECK(maxOut > 0.01f);

    // Drop shared streaming buffer before removing temp files
    streamBuf.reset();
    fs::remove_all(tmpDir);
    return 0;
}

} // namespace

int main() {
    if (testRegistryAndMockDecoder() != 0) return 1;
    if (testCodecsRoundTripImportStreamAnalysisAndWarp() != 0) return 2;
    std::printf("test_media: all checks passed\n");
    return 0;
}
