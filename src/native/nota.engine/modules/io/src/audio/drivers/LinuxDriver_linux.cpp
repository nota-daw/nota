// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include <nota/io/audio/IAudioDriver.h>
#include <nota/io/audio/AudioDriverRegistry.h>
#include "audio/drivers/AudioDrivers.h"
#include "audio/drivers/PipewireDriverAvailability_linux.h"
#include "audio/drivers/PipewireDriver_linux.h"

#include <memory>

#if defined(__linux__)

namespace nota::io::audio::detail {

std::shared_ptr<const IAudioDriver> selectLinuxDriver(bool pipewireAvailable) {
    return selectLinuxDriver(
        pipewireAvailable, [] { return createPipewireDriver(true); }, [] { return createMiniaudioDriver(); });
}

// PipeWire requires working playback and capture; otherwise use PulseAudio/ALSA/null.
std::shared_ptr<const IAudioDriver> createLinuxDriver() {
    return selectLinuxDriver(isPipewireAvailable());
}

} // namespace nota::io::audio::detail

#endif
