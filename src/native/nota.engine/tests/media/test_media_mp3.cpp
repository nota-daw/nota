// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "fixtures/test_media_shared.h"

#include "nota/media/AudioCodecRegistry.h"
#include "nota/media/AudioCodecTypes.h"
#include "nota/media/AudioFile.h"

#include <cstdint>
#include <filesystem>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>
#include <catch2/matchers/catch_matchers_floating_point.hpp>

TEST_CASE("Media: MP3 codec round-trip and gapless reads") {
    namespace fs = std::filesystem;
    const fs::path tmpDir = fs::temp_directory_path() / "nota_test_media_mp3";
    fs::create_directories(tmpDir);

    constexpr int32_t kSr = 44100;
    const auto stereo = nota::media::test::makeMusicalTestSignal(kSr, 8.0, 120.0);
    const int32_t totalFrames = static_cast<int32_t>(stereo.size() / 2);

    auto& reg = nota::media::AudioCodecRegistry::instance();

    const fs::path mp3Path = tmpDir / "test_320.mp3";
    {
        nota::media::AudioEncodeConfig cfg;
        cfg.channels = 2;
        cfg.sampleRate = kSr;
        cfg.bitrateKbps = 320;
        auto enc = reg.openEncoder("mp3", mp3Path.string(), cfg);
        REQUIRE(enc != nullptr);
        CHECK(enc->writeFrames(stereo.data(), totalFrames));
        CHECK(enc->close());
    }

    auto mp3Buf = nota::media::decodeAudioFile(mp3Path.string());
    REQUIRE(mp3Buf != nullptr);
    CHECK(mp3Buf->frames > totalFrames - 4096);
    CHECK(mp3Buf->channels == 2);

    SECTION("Gapless mp3 page reads") {
        // Compare sequential and random page reads with a full gapless decode.
        auto mp3Decoder = reg.openDecoder(mp3Path.string());
        REQUIRE(mp3Decoder != nullptr);
        std::vector<float> page(8192 * 2);
        for (const int64_t frame :
            {int64_t{0}, int64_t{8192}, int64_t{16384}, int64_t{100000}, int64_t{32768}, int64_t{40960}}) {
            CHECK(mp3Decoder->seekToFrame(frame));
            CHECK(mp3Decoder->readFrames(8192, page.data()) == 8192);
            for (int64_t i = 0; i < 8192 * 2; ++i)
                CHECK_THAT(page[static_cast<size_t>(i)],
                    Catch::Matchers::WithinAbs(mp3Buf->samples[static_cast<size_t>(frame * 2 + i)], 1e-6f));
        }
        mp3Decoder.reset();
    }

    fs::remove_all(tmpDir);
}
