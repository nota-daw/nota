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

TEST_CASE("Media: Offline reads while slots are pinned") {
    namespace fs = std::filesystem;
    const fs::path tmpDir = fs::temp_directory_path() / "nota_test_media_offline";
    fs::create_directories(tmpDir);

    constexpr int32_t kSr = 44100;
    const auto stereo = nota::media::test::makeMusicalTestSignal(kSr, 8.0, 120.0);
    const int32_t totalFrames = static_cast<int32_t>(stereo.size() / 2);

    auto& reg = nota::media::AudioCodecRegistry::instance();

    const fs::path wavPath = tmpDir / "offline_24.wav";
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

    nota::media::test::checkOfflineReadsWhileSlotsArePinned(wavPath.string(), *wavBuf);

    fs::remove_all(tmpDir);
}
