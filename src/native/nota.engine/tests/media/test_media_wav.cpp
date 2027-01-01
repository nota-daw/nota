// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "fixtures/test_media_shared.h"

#include "nota/media/AudioCodecRegistry.h"
#include "nota/media/AudioCodecTypes.h"
#include "nota/media/AudioFile.h"
#include "nota/media/IAudioDecoder.h"
#include "nota/media/SampleAnalysis.h"
#include "nota/media/StreamingAudioSource.h"
#include "nota/media/Warp.h"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <filesystem>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

TEST_CASE("Media: WAV codec round-trip, streaming, analysis and warp") {
    namespace fs = std::filesystem;
    const fs::path tmpDir = fs::temp_directory_path() / "nota_test_media_wav";
    fs::create_directories(tmpDir);

    constexpr int32_t kSr = 44100;
    const auto stereo = nota::media::test::makeMusicalTestSignal(kSr, 8.0, 120.0);
    const int32_t totalFrames = static_cast<int32_t>(stereo.size() / 2);

    auto& reg = nota::media::AudioCodecRegistry::instance();

    const fs::path wavPath = tmpDir / "test_24.wav";
    {
        nota::media::AudioEncodeConfig cfg;
        cfg.channels = 2;
        cfg.sampleRate = kSr;
        cfg.bitsPerSample = 24;
        auto enc = reg.openEncoder("wav", wavPath.string(), cfg);
        REQUIRE(enc != nullptr);
        CHECK(enc->writeFrames(stereo.data(), totalFrames));
        CHECK(enc->close());
    }

    auto wavBuf = nota::media::decodeAudioFile(wavPath.string());
    REQUIRE(wavBuf != nullptr);
    CHECK(wavBuf->frames == totalFrames);
    CHECK(wavBuf->channels == 2);
    CHECK((wavBuf->hasPeakTable() && wavBuf->hasRmsTable()));

    SECTION("Streaming round-trip") {
        nota::media::AudioDecodeOptions streamOpts;
        streamOpts.policy = nota::media::SampleLoadPolicy::StreamAlways;
        auto streamBuf = nota::media::decodeAudioFile(wavPath.string(), streamOpts);
        REQUIRE(streamBuf != nullptr);
        CHECK(streamBuf->isStreaming());
        float sl = 0.0f, sr = 0.0f;
        streamBuf->source->primeAround(kSr * 2);
        streamBuf->readStereo(kSr * 2, sl, sr);
        CHECK_THAT(sl, Catch::Matchers::WithinAbs(wavBuf->at(kSr * 2, 0), 1e-4f));
    }

    SECTION("Retained stream reads bounded chunks after the original path disappears") {
        nota::media::AudioDecodeOptions opts;
        opts.policy = nota::media::SampleLoadPolicy::StreamAlways;
        auto buffer = nota::media::decodeAudioFile(wavPath.string(), opts);
        REQUIRE(buffer != nullptr);
        auto* stream = dynamic_cast<nota::media::StreamingAudioSource*>(buffer->source.get());
        REQUIRE(stream != nullptr);
        REQUIRE(stream->openCopyDecoder() != nullptr);
#ifndef _WIN32
        REQUIRE(fs::remove(wavPath));
        REQUIRE(stream->openCopyDecoder() == nullptr);
        nota::media::AudioEncodeConfig cfg;
        cfg.channels = 2;
        cfg.sampleRate = kSr;
        cfg.bitsPerSample = 24;
        auto replacement = reg.openEncoder("wav", wavPath.string(), cfg);
        REQUIRE(replacement);
        const std::vector<float> silent(stereo.size(), 0.0f);
        REQUIRE(replacement->writeFrames(silent.data(), totalFrames));
        REQUIRE(replacement->close());
        REQUIRE(stream->openCopyDecoder() == nullptr);
#endif
        float chunk[8]{};
        REQUIRE(stream->readFramesAt(kSr + 17, chunk, 4) == 4);
        CHECK_THAT(chunk[6], Catch::Matchers::WithinAbs(wavBuf->at(kSr + 20, 0), 1e-4f));
        REQUIRE(stream->readFramesAt(totalFrames - 1, chunk, 4) == 1);
        CHECK_THAT(chunk[1], Catch::Matchers::WithinAbs(wavBuf->at(totalFrames - 1, 1), 1e-4f));
    }

    SECTION("Shared streaming windows") {
        nota::media::test::checkSharedStreamingWindows(wavPath.string(), *wavBuf);
    }

    SECTION("Analysis") {
        const auto features = nota::media::analyzeSample(*wavBuf, wavBuf->frames);
        CHECK((features.bpm >= 118.0 && features.bpm <= 122.0));
        CHECK(features.keyTonic == 0); // C
    }

    SECTION("Clip warp stream") {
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
    }

    fs::remove_all(tmpDir);
}
