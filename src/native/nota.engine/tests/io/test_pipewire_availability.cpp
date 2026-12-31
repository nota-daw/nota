// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "audio/drivers/AudioDrivers.h"
#include "audio/drivers/PipewireDriverAvailability_linux.h"
#include "fixtures/FakePipewireProbeStreams.h"
#include "nota/io/audio/AudioDriverRegistry.h"
#include "nota/io/audio/NullAudioDriver.h"

#include <catch2/catch_test_macros.hpp>

#include <chrono>
#include <limits>
#include <memory>

#if defined(__linux__)

namespace {

namespace audio = nota::io::audio;
using nota::test::FakePipewireInputStream;
using nota::test::FakePipewireOutputStream;
using nota::test::FakePipewireProbeState;
using nota::test::FakePipewireScenario;

TEST_CASE("IO: PipeWire availability accepts responsive full-duplex streams") {
    FakePipewireProbeState state;
    FakePipewireOutputStream output(state);
    FakePipewireInputStream input(state);
    const auto deadline = std::chrono::steady_clock::now() + std::chrono::seconds(1);

    CHECK(audio::detail::probePipewireStreams(output, input, deadline));
    CHECK(state.outputStarts == 1);
    CHECK(state.inputStarts == 1);
    CHECK(state.outputStops == 1);
    CHECK(state.inputStops == 1);
    CHECK(state.outputDeadline == deadline);
    CHECK(state.inputDeadline == deadline);
}

TEST_CASE("IO: PipeWire availability falls back for every failed direction") {
    SECTION("refused output does not open input") {
        FakePipewireProbeState state;
        state.scenario = FakePipewireScenario::Refused;
        FakePipewireOutputStream output(state);
        FakePipewireInputStream input(state);

        CHECK_FALSE(audio::detail::probePipewireStreams(
            output, input, std::chrono::steady_clock::now() + std::chrono::seconds(1)));
        CHECK(state.outputStops == 1);
        CHECK(state.inputStarts == 0);
        CHECK(state.inputStops == 0);
    }

    SECTION("missing output") {
        FakePipewireProbeState state;
        state.scenario = FakePipewireScenario::MissingOutput;
        FakePipewireOutputStream output(state);
        FakePipewireInputStream input(state);

        CHECK_FALSE(audio::detail::probePipewireStreams(
            output, input, std::chrono::steady_clock::now() + std::chrono::seconds(1)));
        CHECK(state.outputStops == 1);
        CHECK(state.inputStarts == 0);
    }

    SECTION("missing input stops both attempts") {
        FakePipewireProbeState state;
        state.scenario = FakePipewireScenario::MissingInput;
        FakePipewireOutputStream output(state);
        FakePipewireInputStream input(state);

        CHECK_FALSE(audio::detail::probePipewireStreams(
            output, input, std::chrono::steady_clock::now() + std::chrono::seconds(1)));
        CHECK(state.outputStops == 1);
        CHECK(state.inputStarts == 1);
        CHECK(state.inputStops == 1);
    }
}

TEST_CASE("IO: PipeWire availability honors a non-responsive deadline and cleans up") {
    FakePipewireProbeState state;
    state.scenario = FakePipewireScenario::Timeout;
    FakePipewireOutputStream output(state);
    FakePipewireInputStream input(state);
    const auto started = std::chrono::steady_clock::now();
    const auto deadline = started + std::chrono::milliseconds(50);

    CHECK_FALSE(audio::detail::probePipewireStreams(output, input, deadline));
    const auto elapsed = std::chrono::steady_clock::now() - started;
    CHECK(elapsed < std::chrono::seconds(2));
    CHECK(state.outputDeadline == deadline);
    CHECK(state.outputStops == 1);
    CHECK(state.inputStarts == 0);
}

TEST_CASE("IO: PipeWire availability does not start streams after the deadline") {
    FakePipewireProbeState state;
    FakePipewireOutputStream output(state);
    FakePipewireInputStream input(state);

    CHECK_FALSE(audio::detail::probePipewireStreams(
        output, input, std::chrono::steady_clock::now() - std::chrono::milliseconds(1)));
    CHECK(state.outputStarts == 0);
    CHECK(state.inputStarts == 0);
    CHECK(state.outputStops == 0);
    CHECK(state.inputStops == 0);
}

TEST_CASE("IO: PipeWire buffer frames use the current quantum when negotiation is incomplete") {
    CHECK(audio::detail::selectPipewireBufferFrames(0, 0, 2048) == 2048);
    CHECK(audio::detail::selectPipewireBufferFrames(512, 256, 2048) == 512);
    CHECK(audio::detail::selectPipewireBufferFrames(0, 256, 0) == 256);
    CHECK(audio::detail::selectPipewireBufferFrames(0, 0, std::numeric_limits<uint64_t>::max()) == 0);
}

TEST_CASE("IO: Linux production selection preserves the full-duplex invariant") {
    audio::registerBuiltinAudioDrivers();
    const auto driver = audio::AudioDriverRegistry::instance().defaultDriver();
    REQUIRE(driver != nullptr);

    const auto outputs = audio::enumerateAudioDevices(false);
    const auto inputs = audio::enumerateAudioDevices(true);
    if (driver->id() == "pipewire") {
        CHECK_FALSE(outputs.empty());
        CHECK_FALSE(inputs.empty());
        for (const auto& device : outputs) CHECK(device.uid.starts_with("pw:"));
        for (const auto& device : inputs) CHECK(device.uid.starts_with("pw:"));
    } else {
        CHECK(driver->id() == "miniaudio");
    }
}

TEST_CASE("IO: Linux driver selection uses the supplied availability result") {
    int pipewireCalls = 0;
    int miniaudioCalls = 0;
    const auto pipewire = std::make_shared<audio::NullAudioDriver>();
    const auto miniaudio = std::make_shared<audio::NullAudioDriver>();
    const auto pipewireFactory = [&] {
        ++pipewireCalls;
        return pipewire;
    };
    const auto miniaudioFactory = [&] {
        ++miniaudioCalls;
        return miniaudio;
    };

    CHECK(audio::detail::selectLinuxDriver(true, pipewireFactory, miniaudioFactory) == pipewire);
    CHECK(pipewireCalls == 1);
    CHECK(miniaudioCalls == 0);

    CHECK(audio::detail::selectLinuxDriver(false, pipewireFactory, miniaudioFactory) == miniaudio);
    CHECK(pipewireCalls == 1);
    CHECK(miniaudioCalls == 1);
}

} // namespace

#endif
