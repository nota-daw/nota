// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/media/AudioCodecRegistry.h"
#include "nota/media/AudioCodecTypes.h"
#include "nota/media/AudioFile.h"
#include "nota/media/IAudioDecoder.h"
#include "nota/media/SampleBuffer.h"

#include <algorithm>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

namespace {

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

TEST_CASE("Media: Codec registry and mock decoder") {
    auto& reg = nota::media::AudioCodecRegistry::instance();

    nota::media::AudioCodecDescriptor mockDesc;
    mockDesc.formatId = "mockfmt";
    mockDesc.displayName = "Mock Test Format";
    mockDesc.extensions = {"mck"};
    mockDesc.canDecode = true;
    reg.registerDecoder(mockDesc, [] { return std::make_unique<MockDecoder>(); });

    SECTION("Codec registry") {
        CHECK(reg.supportsDecodeExtension(".WAV"));
        CHECK(reg.supportsDecodeExtension("song.flac"));
        CHECK(reg.supportsDecodeExtension("mp3"));
        CHECK(reg.supportsEncodeFormat("wav"));
        CHECK(reg.supportsEncodeFormat("flac"));
        CHECK(reg.supportsEncodeFormat("mp3"));
        CHECK(!reg.supportsDecodeExtension("ogg"));
        CHECK(reg.supportsDecodeExtension("path/to/AUDIO.MCK"));
    }

    SECTION("Mock decoder") {
        auto buf = nota::media::decodeAudioFile("/virtual/sample.MCK");
        REQUIRE(buf != nullptr);
        CHECK(buf->frames == 4800);
        CHECK(buf->channels == 2);
        CHECK_THAT(buf->at(10, 0), Catch::Matchers::WithinAbs(0.25f, 1e-6f));
        CHECK_THAT(buf->at(10, 1), Catch::Matchers::WithinAbs(-0.25f, 1e-6f));
    }

    SECTION("Streamed stereo sample fills L/R overview tables in a single scan") {
        nota::media::AudioDecodeOptions opts;
        opts.policy = nota::media::SampleLoadPolicy::StreamAlways;
        auto buf = nota::media::decodeAudioFile("/virtual/sample.MCK", opts);
        REQUIRE(buf != nullptr);
        REQUIRE(buf->isStreaming());
        REQUIRE(buf->hasStereoPeakTables());
        REQUIRE(buf->hasStereoRmsTables());
        float mn = 0.0f, mx = 0.0f, rms = 0.0f;
        buf->displayLevels(0, buf->frames, mn, mx, &rms, nota::media::PeakChannel::Mix);
        CHECK_THAT(mx, Catch::Matchers::WithinAbs(0.0f, 1e-5f));
        buf->displayLevels(0, buf->frames, mn, mx, &rms, nota::media::PeakChannel::Left);
        CHECK_THAT(mx, Catch::Matchers::WithinAbs(0.25f, 1e-5f));
        CHECK_THAT(rms, Catch::Matchers::WithinAbs(0.25f, 1e-5f));
        buf->displayLevels(0, buf->frames, mn, mx, &rms, nota::media::PeakChannel::Right);
        CHECK_THAT(mn, Catch::Matchers::WithinAbs(-0.25f, 1e-5f));
        CHECK_THAT(rms, Catch::Matchers::WithinAbs(0.25f, 1e-5f));
    }
}

TEST_CASE("Media: SampleBuffer per-channel stereo peaks and mono fallback") {
    SECTION("In-memory stereo keeps independent L, R, and Mix tables") {
        nota::media::SampleBuffer buf;
        buf.channels = 2;
        buf.frames = 4096;
        buf.samples.resize(static_cast<size_t>(buf.frames * 2));
        for (int64_t f = 0; f < buf.frames; ++f) {
            buf.samples[static_cast<size_t>(f * 2)] = 0.8f;
            buf.samples[static_cast<size_t>(f * 2 + 1)] = -0.2f;
        }
        buf.buildPeakTable();
        REQUIRE(buf.hasStereoPeakTables());
        REQUIRE(buf.hasStereoRmsTables());
        float mn = 0.0f, mx = 0.0f;
        buf.peakRange(0, buf.frames, mn, mx, nota::media::PeakChannel::Left);
        CHECK_THAT(mn, Catch::Matchers::WithinAbs(0.8f, 1e-5f));
        CHECK_THAT(mx, Catch::Matchers::WithinAbs(0.8f, 1e-5f));
        CHECK_THAT(buf.rmsRange(0, buf.frames, nota::media::PeakChannel::Left), Catch::Matchers::WithinAbs(0.8f, 1e-5f));
        buf.peakRange(0, buf.frames, mn, mx, nota::media::PeakChannel::Right);
        CHECK_THAT(mn, Catch::Matchers::WithinAbs(-0.2f, 1e-5f));
        CHECK_THAT(mx, Catch::Matchers::WithinAbs(-0.2f, 1e-5f));
        CHECK_THAT(buf.rmsRange(0, buf.frames, nota::media::PeakChannel::Right), Catch::Matchers::WithinAbs(0.2f, 1e-5f));
        buf.peakRange(0, buf.frames, mn, mx, nota::media::PeakChannel::Mix);
        CHECK_THAT(mx, Catch::Matchers::WithinAbs(0.3f, 1e-5f));
    }

    SECTION("Mono buffer skips stereo tables and falls back to Mix") {
        nota::media::SampleBuffer buf;
        buf.channels = 1;
        buf.frames = 2048;
        buf.samples.assign(static_cast<size_t>(buf.frames), 0.5f);
        buf.buildPeakTable();
        CHECK(buf.peakTableL.empty());
        CHECK(buf.peakTableR.empty());
        float mn = 0.0f, mx = 0.0f;
        buf.peakRange(0, buf.frames, mn, mx, nota::media::PeakChannel::Left);
        CHECK_THAT(mx, Catch::Matchers::WithinAbs(0.5f, 1e-5f));
        buf.peakRange(0, buf.frames, mn, mx, nota::media::PeakChannel::Right);
        CHECK_THAT(mx, Catch::Matchers::WithinAbs(0.5f, 1e-5f));
    }
}

} // namespace
