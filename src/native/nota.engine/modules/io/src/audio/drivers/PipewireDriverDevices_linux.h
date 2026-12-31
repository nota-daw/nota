// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <nota/io/audio/AudioIoTypes.h>

#include <cstdint>
#include <string>
#include <string_view>
#include <vector>

#if defined(__linux__)

namespace nota::io::audio::detail {

struct PipewireApi;

struct PipewireDevices {
    std::vector<AudioDeviceInfo> infos;
    std::vector<std::string> nodeNames; // parallel to infos (PW_KEY_NODE_NAME)
    std::string defaultNodeName;
};

bool enumeratePipewire(const PipewireApi* api, bool inputScope, PipewireDevices& out);
uint32_t findDeviceIndex(const PipewireDevices& devices, std::string_view uid);
std::string uidForDeviceIndex(const PipewireDevices& devices, uint32_t oneBasedIndex);
std::string serialForUid(const std::string& uid);
std::string defaultDeviceUid(const PipewireDevices& devices);
uint32_t nodeCaptureFormat(const PipewireApi* api, const std::string& serial, uint32_t* positions);

} // namespace nota::io::audio::detail

#endif
