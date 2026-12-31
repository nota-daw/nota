// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <nota/io/audio/AudioIoTypes.h>

#include <algorithm>
#include <chrono>
#include <cstddef>
#include <limits>

#if defined(__linux__)

namespace nota::io::audio::detail {

using PipewireProbeDeadline = std::chrono::steady_clock::time_point;

inline int32_t selectPipewireBufferFrames(int32_t negotiated, int32_t configured, uint64_t currentQuantum) noexcept {
    if (negotiated > 0) return negotiated;
    if (currentQuantum > 0 && currentQuantum <= static_cast<uint64_t>(std::numeric_limits<int32_t>::max()))
        return static_cast<int32_t>(currentQuantum);
    return configured;
}

// Probe the real stream contract with either real or fake stream classes. Both
// directions must start before the same deadline, and every attempt is stopped.
template <typename OutputStream, typename InputStream>
bool probePipewireStreams(OutputStream& output, InputStream& input, PipewireProbeDeadline deadline) {
    OutputStreamConfig cfg;
    cfg.sampleRate = 48000.0;
    cfg.bufferFrames = 256;

    const auto silentRender = [](float* main, float* cue, int32_t frames) {
        if (frames <= 0) return;
        const auto samples = static_cast<std::size_t>(frames) * 2;
        std::fill_n(main, samples, 0.0f);
        if (cue) std::fill_n(cue, samples, 0.0f);
    };

    if (std::chrono::steady_clock::now() >= deadline) return false;
    if (!output.startForAvailability(silentRender, cfg, deadline)) {
        output.stop();
        return false;
    }
    output.stop();

    if (std::chrono::steady_clock::now() >= deadline) return false;
    const auto ignoreInput = [](const float*, int32_t, int32_t) {};
    if (!input.startForAvailability(ignoreInput, cfg.sampleRate, deadline)) {
        input.stop();
        return false;
    }
    input.stop();
    return true;
}

bool isPipewireAvailable() noexcept;

} // namespace nota::io::audio::detail

#endif
