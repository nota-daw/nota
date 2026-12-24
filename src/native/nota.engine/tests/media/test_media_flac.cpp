// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "fixtures/test_media_shared.h"

#include "nota/media/AudioCodecRegistry.h"
#include "nota/media/AudioCodecTypes.h"
#include "nota/media/AudioFile.h"
#include "nota/media/AudioImport.h"

#include <cstdint>
#include <filesystem>
#include <string>
#include <vector>

#include <catch2/catch_test_macros.hpp>

TEST_CASE("Media: FLAC codec round-trip, import and tempo detection") {
    namespace fs = std::filesystem;
    const fs::path tmpDir = fs::temp_directory_path() / "nota_test_media_flac";
    fs::create_directories(tmpDir);

    constexpr int32_t kSr = 44100;
    const auto stereo = nota::media::test::makeMusicalTestSignal(kSr, 8.0, 120.0);
    const int32_t totalFrames = static_cast<int32_t>(stereo.size() / 2);

    auto& reg = nota::media::AudioCodecRegistry::instance();

    const fs::path flacPath = tmpDir / "test_16_dither.flac";
    {
        nota::media::AudioEncodeConfig cfg;
        cfg.channels = 2;
        cfg.sampleRate = kSr;
        cfg.bitsPerSample = 16;
        cfg.dither = true;
        auto enc = reg.openEncoder("flac", flacPath.string(), cfg);
        REQUIRE(enc != nullptr);
        CHECK(enc->writeFrames(stereo.data(), totalFrames));
        CHECK(enc->close());
    }

    auto flacBuf = nota::media::decodeAudioFile(flacPath.string());
    REQUIRE(flacBuf != nullptr);
    CHECK(flacBuf->frames == totalFrames);
    CHECK(flacBuf->channels == 2);

    // Incremental import job
    auto job = nota::media::AudioImportJob::open(flacPath.string());
    REQUIRE(job != nullptr);
    while (!job->done()) {
        const int32_t rc = job->step(16384);
        CHECK(rc >= 0);
    }
    REQUIRE(job->buffer() != nullptr);
    CHECK(job->decodedFrames() == totalFrames);

    SECTION("Tempo detection") {
        const double bpm = job->detectTempo();
        CHECK((bpm >= 118.0 && bpm <= 122.0));
    }

    SECTION("Seeded cached preview") {
        // A cached preview must finish with measured peaks and RMS while staying streamed.
        nota::media::AudioDecodeOptions streamOpts;
        streamOpts.policy = nota::media::SampleLoadPolicy::StreamAlways;
        auto seeded = nota::media::AudioImportJob::open(flacPath.string(), 0.0, streamOpts);
        REQUIRE(seeded != nullptr);
        const auto& measured = job->buffer();
        std::vector<float> preview(measured->peakTable.size(), 0.0f);
        std::vector<float> page(8192 * 2);
        CHECK(seeded->seedPeakTable(preview.data(), static_cast<int64_t>(preview.size())));
        while (!seeded->done()) CHECK(seeded->step(10000) >= 0);
        const auto& finished = seeded->buffer();
        REQUIRE(finished != nullptr);
        CHECK(finished->isStreaming());
        CHECK(finished->frames == totalFrames);
        CHECK(finished->peakTable == measured->peakTable);
        CHECK(finished->rmsTable == measured->rmsTable);
        const auto syncReads = finished->source->runtimeStats().pagesServedSync;
        CHECK(seeded->peaks(page.data(), 2048) == 2048);
        CHECK(finished->source->runtimeStats().pagesServedSync == syncReads);
        seeded.reset();
    }

    fs::remove_all(tmpDir);
}

TEST_CASE("Media: FLAC import keeps the readable frames when the header overstates them") {
    namespace fs = std::filesystem;
    const fs::path tmpDir = fs::temp_directory_path() / "nota_test_media_flac_truncated";
    fs::create_directories(tmpDir);

    constexpr int32_t kSr = 44100;
    const auto signal = nota::media::test::makeMusicalTestSignal(kSr, 8.0, 120.0);
    const int32_t writtenFrames = static_cast<int32_t>(signal.size() / 2);

    auto& reg = nota::media::AudioCodecRegistry::instance();
    const fs::path flacPath = tmpDir / "overstated_header.flac";
    {
        nota::media::AudioEncodeConfig cfg;
        cfg.channels = 2;
        cfg.sampleRate = kSr;
        cfg.bitsPerSample = 16;
        auto enc = reg.openEncoder("flac", flacPath.string(), cfg);
        REQUIRE(enc != nullptr);
        CHECK(enc->writeFrames(signal.data(), writtenFrames));
        CHECK(enc->close());
    }

    // A FLAC header can declare more frames than the file really carries (a truncated file); the
    // import must report the frames it actually decoded, not the header's estimate.
    auto raw = fs::file_size(flacPath);
    REQUIRE(raw > 0);
    fs::resize_file(flacPath, raw - 1);
    auto truncated = nota::media::decodeAudioFile(flacPath.string());
    REQUIRE(truncated != nullptr);

    auto job = nota::media::AudioImportJob::open(flacPath.string());
    REQUIRE(job != nullptr);
    while (!job->done()) CHECK(job->step(16384) >= 0);
    REQUIRE(job->buffer() != nullptr);
    // The header still declares the full length; the job reports what was readable.
    CHECK(job->sourceFrames() == writtenFrames);
    CHECK(job->decodedFrames() == static_cast<int64_t>(truncated->frames));
    CHECK(job->decodedFrames() < writtenFrames);

    fs::remove_all(tmpDir);
}
