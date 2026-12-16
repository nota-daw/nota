// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SoundFontBank — one SF2 file loaded into memory: its 16-bit (+ optional 24-bit) sample
// data and every preset flattened into regions. Banks are shared process-wide by path through
// a weak cache, so ten tracks playing one 500 MB file hold it once (FR-013), and they load on
// a thread of their own so neither the interface nor the audio thread waits (FR-012).
//
// Threads. acquireBank runs on the message thread. The loader thread fills the bank and then
// publishes `state` = Ready with release order; nothing in the bank changes after that, so the
// audio thread reads it without locks once it has seen Ready.

#pragma once

#include "instruments/soundfont/SoundFontRegions.h"
#include "instruments/soundfont/Sf2Reader.h"

#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::soundfont {

// Instrument status codes (telemetry index 0, data-model.md) — APPEND-ONLY.
enum class BankState : int32_t { Empty = 0, Loading = 1, Ready = 2, Missing = 3, Unplayable = 4 };

struct SoundFontBank {
    std::string path;
    std::atomic<int32_t> state{static_cast<int32_t>(BankState::Loading)};
    std::atomic<int32_t> reason{0}; // Sf2Error when Unplayable
    std::atomic<int64_t> bytesRead{0};
    std::atomic<int64_t> fileBytes{0};
    std::atomic<bool> cancel{false};

    // Valid once state == Ready.
    std::vector<int16_t> smpl;
    std::vector<uint8_t> sm24;
    std::vector<PresetRegions> presets; // sorted by bank, then program
    std::string bankName;

    bool ready() const noexcept {
        return state.load(std::memory_order_acquire) == static_cast<int32_t>(BankState::Ready);
    }
    float progress() const noexcept {
        const int64_t total = fileBytes.load(std::memory_order_relaxed);
        return total > 0 ? static_cast<float>(static_cast<double>(bytesRead.load(std::memory_order_relaxed)) /
                                              static_cast<double>(total))
                         : 0.0f;
    }
    // One sample frame as −1 … +1, 24-bit when the file has the extra byte.
    float frame(int64_t i) const noexcept {
        const auto u = static_cast<size_t>(i);
        if (!sm24.empty()) return static_cast<float>((static_cast<int32_t>(smpl[u]) * 256) | sm24[u]) / 8388608.0f;
        return static_cast<float>(smpl[u]) / 32768.0f;
    }
    // The preset for (bank, program); −1/−1, or a pair the file doesn't have, gives the first.
    // `found` reports whether the pair itself was there. Only on a Ready bank; no allocation.
    int32_t findPreset(int32_t bank, int32_t program, bool* found = nullptr) const noexcept;
};

// The bank for `path`: the one already loaded or loading, else a new one whose loader thread
// starts now. A bank that failed (file missing or unplayable) is read again. Message thread.
std::shared_ptr<SoundFontBank> acquireBank(const std::string& path);

// Loads `b` on the calling thread (what the loader thread runs; tests call it directly).
void loadBank(SoundFontBank& b);

} // namespace nota::soundfont
