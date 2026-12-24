// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Tests for the External MIDI instrument's parked-release fix (specs/115): a release the
// outgoing ring cannot take is parked (never dropped) while the 16-slot parking list has
// room, retried ahead of newer messages, and only a 17th concurrent release overflows the
// list — counted in `dropped` and covered by a flush. Runs the device directly, with no
// MIDI out thread: the ring stays exactly as the test leaves it, so every step is
// deterministic (the smoke test could not promise that).

#include "nota/devices/ExternalMidi.h"

#include <cstdint>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace {

using nota::devices::ExternalMidi;
using nota::devices::MidiRenderClock;
using nota::devices::OutMidiEv;

constexpr uint8_t kStatusMask = 0xF0;
constexpr uint8_t kNoteOn = 0x90;
constexpr uint8_t kNoteOff = 0x80;

// Drains the ring into a plain list, the way the MIDI out thread would.
std::vector<OutMidiEv> drain(ExternalMidi& dev) {
    std::vector<OutMidiEv> out;
    OutMidiEv ev;
    while (dev.ring().pop(ev)) out.push_back(ev);
    return out;
}

// Fills the ring by pushing Note Ons until one is refused: with no consumer thread, the
// ring stays full and `dropped` starts counting — a deterministic saturation.
void saturate(ExternalMidi& dev) {
    for (int i = 0; i < static_cast<int>(ExternalMidi::kRingSize) * 2; ++i) dev.noteOn(36 + (i % 48), 0.8f);
    REQUIRE(dev.dropped.load(std::memory_order_relaxed) > 0u); // the ring is full
}

TEST_CASE("Devices: External MIDI parked releases") {
    SECTION("a full ring parks releases; only the 17th overflows") {
        MidiRenderClock clock{.sampleRate = 48000.0};
        ExternalMidi dev("test:park", 1, "Test out", {});
        dev.attachClock(&clock);
        saturate(dev);
        const uint32_t saturated = dev.dropped.load(std::memory_order_relaxed);

        // 17 releases (pitches 60..76) while the ring stays full: the first 16 park — none
        // drops, none reaches the ring — and the 17th overflows the parking list.
        for (int pitch = 60; pitch < 77; ++pitch) dev.noteOff(pitch);
        CHECK(dev.dropped.load(std::memory_order_relaxed) == saturated + 1u);
        auto sent = drain(dev);
        size_t offs = 0;
        for (const auto& ev : sent)
            if (ev.len != 0 && (ev.b[0] & kStatusMask) == kNoteOff) ++offs;
        CHECK(offs == 0u); // parked, not queued
    }

    SECTION("parked releases are retried ahead of newer messages once the ring has room") {
        MidiRenderClock clock{.sampleRate = 48000.0};
        ExternalMidi dev("test:park", 1, "Test out", {});
        dev.attachClock(&clock);
        saturate(dev);
        const uint32_t saturated = dev.dropped.load(std::memory_order_relaxed);
        for (int pitch = 60; pitch < 76; ++pitch) dev.noteOff(pitch); // park 16, none drops
        CHECK(dev.dropped.load(std::memory_order_relaxed) == saturated);
        (void)drain(dev); // the ring has room again

        // An audio-thread block retries the parked releases.
        float out[64 * 2] = {}; // stereo
        dev.render(out, 64);

        auto sent = drain(dev);
        REQUIRE(sent.size() == 16u); // exactly the 16 parked Note Offs, in order
        for (size_t i = 0; i < sent.size(); ++i) {
            CHECK(sent[i].len == 3);
            CHECK((sent[i].b[0] & kStatusMask) == kNoteOff);
            CHECK(sent[i].b[1] == 60 + i); // parking order preserved
        }
        CHECK(dev.dropped.load(std::memory_order_relaxed) == saturated); // still no drop
    }

    SECTION("the 17th overflow requests a flush that covers the parked releases") {
        MidiRenderClock clock{.sampleRate = 48000.0};
        ExternalMidi dev("test:park", 1, "Test out", {});
        dev.attachClock(&clock);
        saturate(dev);
        const uint32_t saturated = dev.dropped.load(std::memory_order_relaxed);
        for (int pitch = 60; pitch < 77; ++pitch) dev.noteOff(pitch); // 16 park, the 17th overflows
        (void)drain(dev);                                             // the ring has room again

        float out[64 * 2] = {}; // stereo
        dev.render(out, 64);    // takes the pending overflow flush

        // The flush (len 0) goes out first and covers the parked Note Offs: the MIDI out
        // thread releases everything the route holds, so the synth cannot hang a note.
        auto sent = drain(dev);
        REQUIRE(sent.size() == 1u);
        CHECK(sent[0].len == 0);                                              // the flush
        CHECK(dev.dropped.load(std::memory_order_relaxed) == saturated + 1u); // the 17th
    }

    SECTION("a dropped note-on never parks or hangs the synth") {
        MidiRenderClock clock{.sampleRate = 48000.0};
        ExternalMidi dev("test:park", 1, "Test out", {});
        dev.attachClock(&clock);
        saturate(dev);
        const uint32_t before = dev.dropped.load(std::memory_order_relaxed);
        // A non-release under a full ring drops immediately (transient glitch): the next
        // message of its stream corrects it, so nothing is parked and nothing hangs.
        dev.controller(74, 0.5f); // a mod-wheel-style CC: droppable
        CHECK(dev.dropped.load(std::memory_order_relaxed) == before + 1u);
    }
}

} // namespace
