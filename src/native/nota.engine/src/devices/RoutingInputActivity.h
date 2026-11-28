// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include <atomic>
#include <bit>
#include <cstdint>

namespace nota {

// Audio is the peak across segments of one callback. MIDI uses a persistent
// event serial so a complete note can fall between UI polls.
class RoutingInputActivity {
  public:
    void observeAudio(uint32_t block, float peak) noexcept {
        const uint64_t old = audio_.load(std::memory_order_relaxed);
        if (block == uint32_t(old >> 32) && peak <= std::bit_cast<float>(uint32_t(old))) return;
        audio_.store((uint64_t(block) << 32) | std::bit_cast<uint32_t>(peak), std::memory_order_relaxed);
    }
    float peak(uint32_t block) const noexcept {
        const uint64_t value = audio_.load(std::memory_order_relaxed);
        return block != 0 && block == uint32_t(value >> 32) ? std::bit_cast<float>(uint32_t(value)) : 0.0f;
    }
    void observeMidi() noexcept { midi_.fetch_add(1, std::memory_order_relaxed); }
    uint64_t midiSerial() const noexcept { return midi_.load(std::memory_order_relaxed); }

  private:
    std::atomic<uint64_t> audio_{0};
    std::atomic<uint64_t> midi_{0};
};

} // namespace nota
