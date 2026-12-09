// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "SamplerProgram.h"

#include <algorithm>
#include <bit>
#include <cmath>
#include <limits>

namespace nota {
namespace {

constexpr uint32_t kMagicV1 = 0x31434c53; // SLC1
constexpr uint32_t kMagicV2 = 0x32434c53; // SLC2

template <typename UInt> void write(std::vector<uint8_t>& out, UInt value) {
    for (unsigned shift = 0; shift < sizeof(UInt) * 8; shift += 8) out.push_back(static_cast<uint8_t>(value >> shift));
}

template <typename UInt> UInt read(std::span<const uint8_t>& data) {
    UInt value = 0;
    for (unsigned i = 0; i < sizeof(UInt); ++i) value |= static_cast<UInt>(data[i]) << (8 * i);
    data = data.subspan(sizeof(UInt));
    return value;
}

int64_t frame(int64_t cut) {
    return cut < 0 ? -cut : cut;
}

bool decodeParams(std::span<const uint8_t> data, std::span<float> params, std::size_t* decodedParamCount) {
    if (decodedParamCount) *decodedParamCount = 0;
    if (params.empty()) return data.empty();
    if (data.empty() || (data.size() % sizeof(float)) != 0) return false;
    const auto n = data.size() / sizeof(float);
    if (n > params.size()) return false;
    for (std::size_t i = 0; i < n; ++i) {
        const float v = std::bit_cast<float>(read<uint32_t>(data));
        if (!std::isfinite(v) || v < 0.0f || v > 1.0f) return false;
        params[i] = v;
    }
    if (decodedParamCount) *decodedParamCount = n;
    return true;
}

bool decodeV1(
    std::span<const uint8_t> data, SamplerProgram& program, std::span<float> params, std::size_t* decodedParamCount) {
    if (data.size() < SamplerProgram::kHeaderV1 - 4) return false;
    const auto flags = read<uint32_t>(data);
    const auto key = read<uint32_t>(data);
    const auto count = read<uint32_t>(data);
    const auto bpm = std::bit_cast<double>(read<uint64_t>(data));
    const auto cutBytes = static_cast<std::size_t>(count) * sizeof(int64_t);
    if ((flags >> 2) > 2 || key > 127 || count > static_cast<uint32_t>(SamplerProgram::kMaxCuts) ||
        !std::isfinite(bpm) || (bpm != 0.0 && (bpm < 20.0 || bpm > 400.0)) || data.size() < cutBytes)
        return false;
    program = {};
    program.sliced = (flags & 1u) != 0;
    program.policy = (flags & 2u) != 0 ? SamplerSlicePolicy::Gate : SamplerSlicePolicy::Trigger;
    program.playback = static_cast<SamplerPlayback>(flags >> 2);
    program.firstNote = static_cast<int32_t>(key);
    program.count = static_cast<int32_t>(count);
    program.sourceBpm = bpm;
    int64_t previous = 0;
    for (uint32_t i = 0; i < count; ++i) {
        const auto cut = std::bit_cast<int64_t>(read<uint64_t>(data));
        if (cut == std::numeric_limits<int64_t>::min() || frame(cut) <= previous) return false;
        program.cuts[i] = cut;
        previous = frame(cut);
    }
    return decodeParams(data, params, decodedParamCount);
}

bool decodeV2(
    std::span<const uint8_t> data, SamplerProgram& program, std::span<float> params, std::size_t* decodedParamCount) {
    if (data.size() < SamplerProgram::kHeaderV2 - 4) return false;
    const auto flags = read<uint32_t>(data);
    const auto key = read<uint32_t>(data);
    const auto count = read<uint32_t>(data);
    const auto bpm = std::bit_cast<double>(read<uint64_t>(data));
    const auto voiceLimit = read<uint32_t>(data);
    const auto warpCount = read<uint32_t>(data);
    const float fadeIn = std::bit_cast<float>(read<uint32_t>(data));
    const float fadeOut = std::bit_cast<float>(read<uint32_t>(data));
    const float formant = std::bit_cast<float>(read<uint32_t>(data));
    (void)read<uint32_t>(data); // reserved

    const auto policyVal = (flags >> 1) & 3u;
    const auto playbackVal = (flags >> 3) & 3u;
    const auto loopVal = (flags >> 5) & 3u;
    const auto warpVal = (flags >> 7) & 7u;
    if (policyVal > 2 || playbackVal > 2 || loopVal > 2 || warpVal > 4 || key > 127 ||
        count > static_cast<uint32_t>(SamplerProgram::kMaxCuts) ||
        warpCount > static_cast<uint32_t>(SamplerProgram::kMaxWarpMarkers) || voiceLimit > 16 || !std::isfinite(bpm) ||
        (bpm != 0.0 && (bpm < 20.0 || bpm > 400.0)) || !std::isfinite(fadeIn) || fadeIn < 0.0f || fadeIn > 0.5f ||
        !std::isfinite(fadeOut) || fadeOut < 0.0f || fadeOut > 0.5f || !std::isfinite(formant) || formant < -12.0f ||
        formant > 12.0f)
        return false;

    const auto bodyBytes = static_cast<std::size_t>(count) * sizeof(int64_t) +
                           static_cast<std::size_t>(warpCount) * (sizeof(int64_t) + sizeof(double));
    if (data.size() < bodyBytes) return false;

    program = {};
    program.sliced = (flags & 1u) != 0;
    program.policy = static_cast<SamplerSlicePolicy>(policyVal);
    program.playback = static_cast<SamplerPlayback>(playbackVal);
    program.sliceLoop = static_cast<SamplerSliceLoop>(loopVal);
    program.warpMode = static_cast<SamplerWarpMode>(warpVal);
    program.oneShotPad = ((flags >> 10) & 1u) != 0;
    program.firstNote = static_cast<int32_t>(key);
    program.count = static_cast<int32_t>(count);
    program.sourceBpm = bpm;
    program.voiceLimit = voiceLimit == 0 ? 16 : static_cast<int32_t>(voiceLimit);
    program.warpCount = static_cast<int32_t>(warpCount);
    program.fadeInSec = fadeIn;
    program.fadeOutSec = fadeOut;
    program.formantShift = formant;

    int64_t previous = 0;
    for (uint32_t i = 0; i < count; ++i) {
        const auto cut = std::bit_cast<int64_t>(read<uint64_t>(data));
        if (cut == std::numeric_limits<int64_t>::min() || frame(cut) <= previous) return false;
        program.cuts[i] = cut;
        previous = frame(cut);
    }

    int64_t prevFrame = -1;
    double prevBeat = -1.0;
    for (uint32_t i = 0; i < warpCount; ++i) {
        const auto wf = std::bit_cast<int64_t>(read<uint64_t>(data));
        const double wb = std::bit_cast<double>(read<uint64_t>(data));
        if (wf < 0 || wf <= prevFrame || !std::isfinite(wb) || wb < 0.0 || wb <= prevBeat) return false;
        program.warpMarkers[i] = {wf, wb};
        prevFrame = wf;
        prevBeat = wb;
    }

    return decodeParams(data, params, decodedParamCount);
}

} // namespace

std::vector<uint8_t> SamplerProgram::encode(std::span<const float> params) const {
    const int32_t safeCuts = std::clamp(count, 0, kMaxCuts);
    const int32_t safeWarps = std::clamp(warpCount, 0, kMaxWarpMarkers);
    std::vector<uint8_t> out;
    out.reserve(kHeaderV2 + static_cast<std::size_t>(safeCuts) * sizeof(int64_t) +
                static_cast<std::size_t>(safeWarps) * 16 + params.size_bytes());
    write(out, kMagicV2);
    const uint32_t flags = (sliced ? 1u : 0u) | (static_cast<uint32_t>(policy) << 1) |
                           (static_cast<uint32_t>(playback) << 3) | (static_cast<uint32_t>(sliceLoop) << 5) |
                           (static_cast<uint32_t>(warpMode) << 7) | (oneShotPad ? (1u << 10) : 0u);
    write(out, flags);
    write(out, static_cast<uint32_t>(std::clamp(firstNote, 0, 127)));
    write(out, static_cast<uint32_t>(safeCuts));
    write(out, std::bit_cast<uint64_t>(sourceBpm));
    write(out, static_cast<uint32_t>(std::clamp(voiceLimit, 1, 16)));
    write(out, static_cast<uint32_t>(safeWarps));
    write(out, std::bit_cast<uint32_t>(std::clamp(fadeInSec, 0.0f, 0.5f)));
    write(out, std::bit_cast<uint32_t>(std::clamp(fadeOutSec, 0.0f, 0.5f)));
    write(out, std::bit_cast<uint32_t>(std::clamp(formantShift, -12.0f, 12.0f)));
    write(out, uint32_t{0});
    for (int32_t i = 0; i < safeCuts; ++i) write(out, std::bit_cast<uint64_t>(cuts[static_cast<std::size_t>(i)]));
    for (int32_t i = 0; i < safeWarps; ++i) {
        write(out, std::bit_cast<uint64_t>(warpMarkers[static_cast<std::size_t>(i)].frame));
        write(out, std::bit_cast<uint64_t>(warpMarkers[static_cast<std::size_t>(i)].beat));
    }
    for (float v : params) write(out, std::bit_cast<uint32_t>(v));
    return out;
}

bool SamplerProgram::decode(
    std::span<const uint8_t> data, SamplerProgram& program, std::span<float> params, std::size_t* decodedParamCount) {
    if (decodedParamCount) *decodedParamCount = 0;
    if (data.size() < 4) return false;
    const uint32_t magic = read<uint32_t>(data);
    if (magic == kMagicV1) return decodeV1(data, program, params, decodedParamCount);
    if (magic == kMagicV2) return decodeV2(data, program, params, decodedParamCount);
    return false;
}

bool SamplerProgram::bounds(int32_t key, double& start, double& end) const noexcept {
    int32_t playable = 1;
    for (int32_t i = 0; i < count; ++i) {
        const double cut = static_cast<double>(frame(cuts[static_cast<std::size_t>(i)]));
        if (cut > start && cut < end) ++playable;
    }
    const auto index = key - std::min(firstNote, 128 - playable);
    if (index < 0 || index >= playable || key > 127) return false;
    int32_t region = 0;
    for (int32_t i = 0; i < count; ++i) {
        const double cut = static_cast<double>(frame(cuts[static_cast<std::size_t>(i)]));
        if (cut <= start || cut >= end) continue;
        if (region == index) {
            end = cut;
            return true;
        }
        ++region;
        start = cut;
    }
    return region == index;
}

double SamplerProgram::warpFrameAtBeat(double beat, double framesPerBeat) const noexcept {
    if (warpCount < 2 || framesPerBeat <= 0.0) return beat * framesPerBeat;
    const double baseBeat = warpMarkers[0].beat;
    const double targetBeat = baseBeat + beat;
    if (targetBeat <= warpMarkers[0].beat) {
        const double f0 = static_cast<double>(warpMarkers[0].frame);
        return f0 - (warpMarkers[0].beat - targetBeat) * framesPerBeat;
    }
    for (int32_t i = 0; i + 1 < warpCount; ++i) {
        const auto& a = warpMarkers[static_cast<std::size_t>(i)];
        const auto& b = warpMarkers[static_cast<std::size_t>(i + 1)];
        if (targetBeat <= b.beat) {
            const double db = b.beat - a.beat;
            const double t = db > 0.0 ? (targetBeat - a.beat) / db : 0.0;
            return static_cast<double>(a.frame) + static_cast<double>(b.frame - a.frame) * t;
        }
    }
    const auto& last = warpMarkers[static_cast<std::size_t>(warpCount - 1)];
    return static_cast<double>(last.frame) + (targetBeat - last.beat) * framesPerBeat;
}

double SamplerProgram::warpBeatAtFrame(double framePos, double framesPerBeat) const noexcept {
    if (warpCount < 2 || framesPerBeat <= 0.0) return framesPerBeat > 0.0 ? framePos / framesPerBeat : 0.0;
    if (framePos <= static_cast<double>(warpMarkers[0].frame))
        return warpMarkers[0].beat - (static_cast<double>(warpMarkers[0].frame) - framePos) / framesPerBeat;
    for (int32_t i = 0; i + 1 < warpCount; ++i) {
        const auto& a = warpMarkers[static_cast<std::size_t>(i)];
        const auto& b = warpMarkers[static_cast<std::size_t>(i + 1)];
        if (framePos <= static_cast<double>(b.frame)) {
            const double df = static_cast<double>(b.frame - a.frame);
            const double t = df > 0.0 ? (framePos - static_cast<double>(a.frame)) / df : 0.0;
            return a.beat + (b.beat - a.beat) * t;
        }
    }
    const auto& last = warpMarkers[static_cast<std::size_t>(warpCount - 1)];
    return last.beat + (framePos - static_cast<double>(last.frame)) / framesPerBeat;
}

double SamplerProgram::warpBeatSpan(double startFrame, double endFrame, double framesPerBeat) const noexcept {
    if (warpCount < 2 || framesPerBeat <= 0.0)
        return std::max(0.0, (endFrame - startFrame) / std::max(1.0, framesPerBeat));
    const double baseBeat = warpMarkers[0].beat;
    return std::max(
        0.0, warpBeatAtFrame(endFrame, framesPerBeat) - std::max(baseBeat, warpBeatAtFrame(startFrame, framesPerBeat)));
}

} // namespace nota
