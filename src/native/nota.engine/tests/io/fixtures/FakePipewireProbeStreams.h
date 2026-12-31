// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/io/audio/AudioIoTypes.h"

#include <chrono>
#include <thread>

namespace nota::test {

enum class FakePipewireScenario {
    Responsive,
    Refused,
    MissingOutput,
    MissingInput,
    Timeout,
};

struct FakePipewireProbeState {
    FakePipewireScenario scenario = FakePipewireScenario::Responsive;
    int outputStarts = 0;
    int inputStarts = 0;
    int outputStops = 0;
    int inputStops = 0;
    std::chrono::steady_clock::time_point outputDeadline{};
    std::chrono::steady_clock::time_point inputDeadline{};
};

class FakePipewireOutputStream {
  public:
    explicit FakePipewireOutputStream(FakePipewireProbeState& state) : state_(state) {}

    bool startForAvailability(nota::io::audio::RenderCallback, const nota::io::audio::OutputStreamConfig&,
        std::chrono::steady_clock::time_point deadline) {
        ++state_.outputStarts;
        state_.outputDeadline = deadline;
        if (state_.scenario == FakePipewireScenario::Timeout) std::this_thread::sleep_until(deadline);
        return state_.scenario != FakePipewireScenario::Refused &&
               state_.scenario != FakePipewireScenario::MissingOutput &&
               state_.scenario != FakePipewireScenario::Timeout;
    }

    void stop() { ++state_.outputStops; }

  private:
    FakePipewireProbeState& state_;
};

class FakePipewireInputStream {
  public:
    explicit FakePipewireInputStream(FakePipewireProbeState& state) : state_(state) {}

    bool startForAvailability(nota::io::audio::InputCallback, double, std::chrono::steady_clock::time_point deadline) {
        ++state_.inputStarts;
        state_.inputDeadline = deadline;
        if (state_.scenario == FakePipewireScenario::Timeout) std::this_thread::sleep_until(deadline);
        return state_.scenario != FakePipewireScenario::Refused &&
               state_.scenario != FakePipewireScenario::MissingInput &&
               state_.scenario != FakePipewireScenario::Timeout;
    }

    void stop() { ++state_.inputStops; }

  private:
    FakePipewireProbeState& state_;
};

} // namespace nota::test
