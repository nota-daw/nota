// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Vst2StateCodec — serializes/deserializes VST2 chunk and parameter/program state cleanly.

#pragma once

#include <cstdint>
#include <functional>
#include <vector>

namespace nota::pluginhost::detail::vst2 {

struct Vst2StateAccess {
    int32_t uniqueId = 0;
    bool supportsChunks = false;
    int32_t numParams = 0;
    std::function<int32_t()> getProgram;
    std::function<void(int32_t)> setProgram;
    std::function<float(int32_t)> getParameter;
    std::function<void(int32_t, float)> setParameter;
    std::function<int32_t(bool isBank, const void*& outPtr)> getChunk;
    std::function<bool(bool isBank, const void* data, int32_t size)> setChunk;
};

[[nodiscard]] std::vector<uint8_t> encodeVst2State(const Vst2StateAccess& access);
bool decodeVst2State(const Vst2StateAccess& access, const uint8_t* data, int32_t size);

} // namespace nota::pluginhost::detail::vst2
