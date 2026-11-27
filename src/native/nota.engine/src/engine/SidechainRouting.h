// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
#pragma once

#include <array>
#include <cstdint>
#include <unordered_map>

namespace nota {

struct SidechainSettings {
    int32_t source = -1;
    uint64_t part = 0;
    int32_t pre = 0;
    float gain = 0, mix = 1;
    bool operator==(const SidechainSettings&) const = default;
};

// Settings belong to the graph; DSP instances and their tails remain shared.
// Separate identity namespaces: Device::lineage and Instrument::uid.
struct SidechainOverrides {
    std::unordered_map<uint64_t, SidechainSettings> devices, instruments;
};

struct SidechainSlots {
    static constexpr int32_t capacity = 16;
    struct Key { int32_t track = -1; uint64_t part = 0; bool operator==(const Key&) const = default; };
    std::array<Key, capacity> keys{};
    int32_t count = 0;
    int32_t find(int32_t track, uint64_t part) const {
        for (int32_t i = 0; i < count; ++i) if (keys[i] == Key{track, part}) return i;
        return -1;
    }
};

} // namespace nota
