// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#include "backends/vst2/Vst2StateCodec.h"

#include <algorithm>
#include <array>
#include <cstdint>
#include <cstring>
#include <vector>

namespace nota::pluginhost::detail::vst2 {
namespace {

constexpr std::array<uint8_t, 4> kMagic = {'N', 'V', '2', 'S'};
constexpr uint32_t kFormatVersion = 1;
constexpr uint32_t kFlagChunk = 1u << 0;
constexpr uint32_t kFlagChunkBank = 1u << 1;
constexpr size_t kHeaderBytes = 24;

bool isRawFxpProgramBlob(const uint8_t* data, int32_t size) noexcept {
    if (data == nullptr || size < 12) return false;
    if (std::memcmp(data, "CcnK", 4) != 0) return false;
    return std::memcmp(data + 8, "FxCk", 4) == 0 || std::memcmp(data + 8, "FPCh", 4) == 0;
}

void writeU32(std::vector<uint8_t>& out, uint32_t v) {
    out.push_back(static_cast<uint8_t>(v & 0xFFu));
    out.push_back(static_cast<uint8_t>((v >> 8) & 0xFFu));
    out.push_back(static_cast<uint8_t>((v >> 16) & 0xFFu));
    out.push_back(static_cast<uint8_t>((v >> 24) & 0xFFu));
}

void writeI32(std::vector<uint8_t>& out, int32_t v) {
    uint32_t bits = 0;
    std::memcpy(&bits, &v, sizeof(bits));
    writeU32(out, bits);
}

void writeF32(std::vector<uint8_t>& out, float v) {
    uint32_t bits = 0;
    std::memcpy(&bits, &v, sizeof(bits));
    writeU32(out, bits);
}

uint32_t readU32(const uint8_t* p) {
    return static_cast<uint32_t>(p[0]) | (static_cast<uint32_t>(p[1]) << 8) | (static_cast<uint32_t>(p[2]) << 16) |
           (static_cast<uint32_t>(p[3]) << 24);
}

int32_t readI32(const uint8_t* p) {
    const uint32_t bits = readU32(p);
    int32_t v = 0;
    std::memcpy(&v, &bits, sizeof(v));
    return v;
}

float readF32(const uint8_t* p) {
    const uint32_t bits = readU32(p);
    float v = 0.0f;
    std::memcpy(&v, &bits, sizeof(v));
    return v;
}

} // namespace

std::vector<uint8_t> encodeVst2State(const Vst2StateAccess& access) {
    std::vector<uint8_t> out;
    const int32_t program = access.getProgram ? access.getProgram() : 0;

    if (access.supportsChunks && access.getChunk) {
        // Request full bank state first so multi-program plug-ins keep edits to every program;
        // fall back to current-program chunk only if the plug-in returns an empty bank chunk.
        bool isBank = true;
        const void* ptr = nullptr;
        int32_t chunkSize = access.getChunk(true, ptr);
        if (ptr == nullptr || chunkSize <= 0) {
            isBank = false;
            ptr = nullptr;
            chunkSize = access.getChunk(false, ptr);
        }
        if (ptr != nullptr && chunkSize > 0) {
            out.reserve(kHeaderBytes + static_cast<size_t>(chunkSize));
            out.insert(out.end(), kMagic.begin(), kMagic.end());
            writeU32(out, kFormatVersion);
            writeU32(out, kFlagChunk | (isBank ? kFlagChunkBank : 0u));
            writeI32(out, access.uniqueId);
            writeI32(out, program);
            writeU32(out, static_cast<uint32_t>(chunkSize));
            const auto* bytes = static_cast<const uint8_t*>(ptr);
            out.insert(out.end(), bytes, bytes + chunkSize);
            return out;
        }
    }

    const int32_t count = std::max<int32_t>(0, access.numParams);
    out.reserve(kHeaderBytes + static_cast<size_t>(count) * sizeof(uint32_t));
    out.insert(out.end(), kMagic.begin(), kMagic.end());
    writeU32(out, kFormatVersion);
    writeU32(out, 0u);
    writeI32(out, access.uniqueId);
    writeI32(out, program);
    writeU32(out, static_cast<uint32_t>(count));
    for (int32_t i = 0; i < count; ++i) { writeF32(out, access.getParameter ? access.getParameter(i) : 0.0f); }
    return out;
}

bool decodeVst2State(const Vst2StateAccess& access, const uint8_t* data, int32_t size) {
    if (data == nullptr || size <= 0) return false;
    const size_t total = static_cast<size_t>(size);

    if (total < kHeaderBytes || std::memcmp(data, kMagic.data(), kMagic.size()) != 0) {
        if (access.supportsChunks && access.setChunk) {
            return access.setChunk(!isRawFxpProgramBlob(data, size), data, size);
        }
        return false;
    }

    const uint32_t version = readU32(data + 4);
    if (version != kFormatVersion) return false;
    const uint32_t flags = readU32(data + 8);
    const int32_t savedUid = readI32(data + 12);
    const int32_t program = readI32(data + 16);
    const uint32_t countOrBytes = readU32(data + 20);
    if (access.uniqueId != 0 && savedUid != 0 && savedUid != access.uniqueId) return false;

    const uint8_t* payload = data + kHeaderBytes;
    const size_t avail = total - kHeaderBytes;

    if ((flags & kFlagChunk) != 0u) {
        if (static_cast<size_t>(countOrBytes) > avail) return false;
        if (!access.setChunk) return false;
        const bool isBank = (flags & kFlagChunkBank) != 0u;
        if (isBank) {
            const bool ok = access.setChunk(true, payload, static_cast<int32_t>(countOrBytes));
            if (access.setProgram && program >= 0) access.setProgram(program);
            return ok;
        }
        if (access.setProgram && program >= 0) access.setProgram(program);
        return access.setChunk(false, payload, static_cast<int32_t>(countOrBytes));
    }

    if (access.setProgram && program >= 0) access.setProgram(program);
    const size_t expectedParams = avail / sizeof(uint32_t);
    const int32_t n =
        std::min({access.numParams, static_cast<int32_t>(countOrBytes), static_cast<int32_t>(expectedParams)});
    if (access.setParameter) {
        for (int32_t i = 0; i < n; ++i) {
            access.setParameter(i, readF32(payload + static_cast<size_t>(i) * sizeof(uint32_t)));
        }
    }
    return true;
}

} // namespace nota::pluginhost::detail::vst2
