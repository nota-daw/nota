// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/io/audio/IAudioDriver.h"

#include <memory>
#include <utility>

namespace nota::io::audio::detail {

#if defined(__APPLE__)
std::shared_ptr<const IAudioDriver> createCoreAudioDriver();
#elif defined(_WIN32)
std::shared_ptr<const IAudioDriver> createMiniaudioDriver();
#elif defined(__linux__)
std::shared_ptr<const IAudioDriver> createMiniaudioDriver();
std::shared_ptr<const IAudioDriver> createLinuxDriver();
std::shared_ptr<const IAudioDriver> selectLinuxDriver(bool pipewireAvailable);

template <typename PipewireFactory, typename MiniaudioFactory>
auto selectLinuxDriver(bool pipewireAvailable, PipewireFactory&& pipewireFactory, MiniaudioFactory&& miniaudioFactory) {
    if (pipewireAvailable) return std::forward<PipewireFactory>(pipewireFactory)();
    return std::forward<MiniaudioFactory>(miniaudioFactory)();
}
#endif

#if defined(NOTA_HAS_ASIO)
std::shared_ptr<const IAudioDriver> createAsioDriver();
#endif

} // namespace nota::io::audio::detail
