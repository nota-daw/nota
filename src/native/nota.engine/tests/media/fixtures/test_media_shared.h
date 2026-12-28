// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <nota/media/SampleBuffer.h>
#include <nota/media/StreamingAudioSource.h>

#include <nota/math/Constants.h>

#include <atomic>
#include <cmath>
#include <cstdint>
#include <string>
#include <thread>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace nota::media::test {

inline std::vector<float> makeMusicalTestSignal(double sr, double seconds, double bpm) {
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

inline void checkSharedStreamingWindows(const std::string& path, const SampleBuffer& decoded) {
    constexpr int64_t pageFrames = StreamingAudioSource::kPageFrames;
    constexpr int64_t first = 4 * pageFrames + 128;
    constexpr int64_t second = 28 * pageFrames + 128;
    auto source = StreamingAudioSource::open(path);
    REQUIRE(source);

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
    CHECK((correct[0] && correct[1]));
    CHECK((hits[0] > 0 && hits[1] > 0));
}

// An offline read (export, bounce) must return the file's samples even while parallel
// renderers keep every slot of the cache set pinned for a moment: it waits for a slot
// instead of writing silence.
inline void checkOfflineReadsWhileSlotsArePinned(const std::string& path, const SampleBuffer& decoded) {
    constexpr int64_t pageFrames = StreamingAudioSource::kPageFrames;
    constexpr int64_t sets = StreamingAudioSource::kNumSets;
    auto source = StreamingAudioSource::open(path);
    REQUIRE(source);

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

    // Another offline renderer can evict a just-filled page before the first renderer copies it.
    int channelErrors = 0;
    std::jthread channelReader([&] {
        for (int round = 0; round < 4000; ++round) {
            for (int64_t page : pages) {
                const int64_t frame = page * pageFrames + 512;
                if (source->at(frame, 1) != decoded.at(frame, 1)) ++channelErrors;
            }
        }
    });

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
    channelReader.join();
    stop.store(true, std::memory_order_relaxed);
    readers.clear();
    INFO("offline reads under pinning: " << silent << " of " << reads << " wrong");
    CHECK(reads > 0);
    CHECK(silent == 0);
    CHECK(channelErrors == 0);
}

} // namespace nota::media::test
