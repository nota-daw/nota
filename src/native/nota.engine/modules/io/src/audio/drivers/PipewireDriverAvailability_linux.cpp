// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "audio/drivers/PipewireDriverAvailability_linux.h"

#if defined(__linux__)

#include "audio/drivers/PipewireDriverApi_linux.h"
#include "audio/drivers/PipewireDriver_linux.h"

#include <chrono>

namespace nota::io::audio::detail {

bool isPipewireAvailable() noexcept {
    try {
        const PipewireApi* api = pipewireApi();
        if (!api || !api->threadLoopGetTime || !api->threadLoopTimedWaitFull) return false;

        const auto deadline = std::chrono::steady_clock::now() + std::chrono::seconds(1);
        PipewireOutputStream output;
        PipewireInputStream input;
        return probePipewireStreams(output, input, deadline);
    } catch (...) { return false; }
}

} // namespace nota::io::audio::detail

#else

namespace nota::io::audio::detail {
// Keep a valid translation unit on non-Linux platforms.
struct PipewireDriverAvailabilityUnused {};
} // namespace nota::io::audio::detail

#endif
