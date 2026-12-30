// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/dsp/rt/SpscRingBuffer.h"

#include <array>
#include <cstdint>
#include <cstring>

namespace nota::pluginhost::detail::lv2 {

/// A bounded message passed between threads: worker traffic, and atoms to and from an editor.
struct Message {
    static constexpr uint32_t capacity = 2048;
    uint32_t port = 0;
    uint32_t size = 0;
    alignas(8) std::array<uint8_t, capacity> data{};

    bool assign(uint32_t index, const void* source, uint32_t length) noexcept {
        if (length > capacity || (length && !source)) return false;
        port = index;
        size = length;
        if (length) std::memcpy(data.data(), source, length);
        return true;
    }
};

using MessageQueue = dsp::SpscRingBuffer<Message, 64>;

} // namespace nota::pluginhost::detail::lv2
