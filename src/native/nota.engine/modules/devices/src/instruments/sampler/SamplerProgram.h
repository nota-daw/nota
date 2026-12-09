// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <span>
#include <vector>

namespace nota {

enum class SamplerPlayback : uint8_t { Repitch, Stretch, Sync };
enum class SamplerSlicePolicy : uint8_t { Trigger, Gate, Thru };
enum class SamplerSliceLoop : uint8_t { Off, Forward, PingPong };
enum class SamplerWarpMode : uint8_t { Complex, ComplexPro, Beats, Tones, Texture };

struct SamplerWarpMarker {
    int64_t frame = 0;
    double beat = 0.0;
};

struct SamplerProgram {
    static constexpr int32_t kMaxCuts = 63;
    static constexpr int32_t kMaxWarpMarkers = 64;
    static constexpr std::size_t kHeaderV1 = 24;
    static constexpr std::size_t kHeaderV2 = 48;

    SamplerPlayback playback = SamplerPlayback::Repitch;
    SamplerSlicePolicy policy = SamplerSlicePolicy::Trigger;
    SamplerSliceLoop sliceLoop = SamplerSliceLoop::Off;
    SamplerWarpMode warpMode = SamplerWarpMode::Complex;
    bool sliced = false;
    bool oneShotPad = false;
    int32_t firstNote = 36;
    int32_t voiceLimit = 16;
    double sourceBpm = 0.0;
    float fadeInSec = 0.001f;
    float fadeOutSec = 0.001f;
    float formantShift = 0.0f;
    int32_t count = 0;
    int32_t warpCount = 0;
    // Signed frames distinguish editable hand-placed cuts (positive) from generated ones.
    std::array<int64_t, kMaxCuts> cuts{};
    std::array<SamplerWarpMarker, kMaxWarpMarkers> warpMarkers{};

    std::vector<uint8_t> encode(std::span<const float> params = {}) const;
    static bool decode(std::span<const uint8_t> data, SamplerProgram& program, std::span<float> params,
        std::size_t* decodedParamCount = nullptr);
    bool bounds(int32_t key, double& start, double& end) const noexcept;
    double warpFrameAtBeat(double beat, double framesPerBeat) const noexcept;
    double warpBeatAtFrame(double frame, double framesPerBeat) const noexcept;
    double warpBeatSpan(double startFrame, double endFrame, double framesPerBeat) const noexcept;
};

} // namespace nota
