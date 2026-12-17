// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Tests for the Arpeggiator built-in MIDI effect: event timing and partition independence.

#include "fixtures/BuiltinDevices.h"
#include "nota/devices/DeviceIds.h"
#include "nota/dsp/DeviceRegistry.h"
#include "nota/dsp/MidiDevice.h"
#include "nota/dsp/MidiTypes.h"

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <tuple>
#include <vector>

#include <catch2/catch_test_macros.hpp>

namespace
{

using nota::dsp::DeviceRegistry;
namespace devices = nota::devices;

TEST_CASE("Devices: Arp event timing")
{
    REQUIRE(nota::test::ensureBuiltinDevicesRegistered());
    for (const int block : {64, 127, 256, 8192}) {
        auto arp = DeviceRegistry::createMidiEffect(static_cast<int32_t>(devices::MidiEffectKind::Arpeggiator));
        REQUIRE(arp != nullptr);
        arp->setSampleRate(48000, block);
        arp->setParam(9, 0); // Retrig Off keeps the grid anchored at beat zero.
        std::vector<int> ons, offs;
        for (int start = 0; start < 12000; start += block) {
            const int frames = std::min(block, 12000 - start);
            nota::dsp::MidiEv input[2]{};
            int count = 0;
            for (const int at : {128, 6128}) {
                if (at >= start && at < start + frames)
                    input[count++] = {at - start, at == 128, 60, 1.0f, 0.0f};
            }
            nota::dsp::MidiEv output[16]{};
            int produced = 0;
            arp->process(input, count, output, produced, 16, frames, start / 24000.0, 24000.0, true);
            for (int i = 0; i < produced; ++i)
                (output[i].on ? ons : offs).push_back(start + output[i].off);
        }
        CHECK(ons == std::vector<int>{6000});
        CHECK(offs == std::vector<int>{11400});
    }
}

// Overlapping gates and ratchets: a later step must cancel a pending release the same way
// whether the steps land in one call or many (#1214 review).
TEST_CASE("Devices: Arp overlap partitions")
{
    REQUIRE(nota::test::ensureBuiltinDevicesRegistered());
    struct Event {
        int at, pitch;
        bool on;
        bool operator==(const Event &) const = default;
    };
    constexpr int total = 48000;
    auto render = [](int block) {
        auto arp = DeviceRegistry::createMidiEffect(static_cast<int32_t>(devices::MidiEffectKind::Arpeggiator));
        REQUIRE(arp != nullptr);
        arp->setSampleRate(48000, block);
        arp->setParam(9, 0);               // Retrig Off: the grid stays anchored at beat zero
        arp->setParam(3, 1.2f);            // Gate 1.2: each note overlaps the next step
        arp->setParam(13 + 3 * 16 + 1, 3); // step 2 ratchets three times
        std::vector<Event> events;
        for (int start = 0; start < total; start += block) {
            const int frames = std::min(block, total - start);
            nota::dsp::MidiEv input[4]{};
            int count = 0;
            for (const auto &[at, on, pitch] : {std::tuple{128, true, 60}, std::tuple{128, true, 64},
                                                std::tuple{30001, false, 60}, std::tuple{30001, false, 64}}) {
                if (at >= start && at < start + frames)
                    input[count++] = {at - start, on, pitch, 1.0f, 0.0f};
            }
            nota::dsp::MidiEv output[256]{};
            int produced = 0;
            arp->process(input, count, output, produced, 256, frames, start / 24000.0, 24000.0, true);
            for (int i = 0; i < produced; ++i)
                events.push_back({start + output[i].off, output[i].pitch, output[i].on});
        }
        std::stable_sort(events.begin(), events.end(), [](const Event &a, const Event &b) {
            return a.at < b.at;
        });
        return events;
    };
    const auto reference = render(64);
    CHECK(reference.size() > 8u);
    for (const int block : {1, 127, 509, 8192, 48000})
        CHECK(render(block) == reference);
}

// Chord order over five octaves with eight ratchets queues 160 repeats in one step: none may
// be dropped, in one call or many (#1214 review).
TEST_CASE("Devices: Arp chord ratchet capacity")
{
    REQUIRE(nota::test::ensureBuiltinDevicesRegistered());
    constexpr int total = 24000, perStep = 4 * 5 * 8;
    auto render = [](int block) {
        auto arp = DeviceRegistry::createMidiEffect(static_cast<int32_t>(devices::MidiEffectKind::Arpeggiator));
        REQUIRE(arp != nullptr);
        arp->setSampleRate(48000, block);
        arp->setParam(9, 0); // Retrig Off
        arp->setParam(4, 5); // Octaves 5
        arp->setParam(6, 5); // Order: Chord
        for (int step = 0; step < 16; ++step)
            arp->setParam(13 + 3 * 16 + step, 8); // 8 ratchets everywhere
        std::vector<int> ons;
        std::vector<nota::dsp::MidiEv> output(4096);
        for (int start = 0; start < total; start += block) {
            const int frames = std::min(block, total - start);
            nota::dsp::MidiEv input[4]{};
            int count = 0;
            if (start == 0)
                for (const int pitch : {48, 52, 55, 59})
                    input[count++] = {0, true, pitch, 1.0f, 0.0f};
            int produced = 0;
            arp->process(input, count, output.data(), produced, static_cast<int>(output.size()), frames,
                         start / 24000.0, 24000.0, true);
            for (int i = 0; i < produced; ++i) {
                if (output[static_cast<size_t>(i)].on)
                    ons.push_back(start + output[static_cast<size_t>(i)].off);
            }
        }
        return ons;
    };
    const auto reference = render(64);
    CHECK((!reference.empty() && reference.size() % perStep == 0));
    for (const int block : {1, 509, 24000})
        CHECK(render(block) == reference);
}

} // namespace
