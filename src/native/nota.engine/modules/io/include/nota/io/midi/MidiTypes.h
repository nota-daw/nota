// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace nota::io::midi {

inline constexpr int32_t kMaxMidiSources = 16;

struct MidiDeviceInfo {
    std::string uid;
    std::string name;
};

struct MidiPortInfo {
    int32_t source = 0;
    std::string uid;
    std::string name;
    std::string outputUid;
    // Enabled and connected to the system, but past kMaxMidiSources: not opened, so it sends
    // nothing and has no source index (source = -1). Sharing the last index instead routed
    // one port's notes as another's (#1011) and mixed their partial messages in one parser.
    bool overLimit = false;
};

// The source index of the enabled port at `enabledIndex` (0 = the first one opened), or -1
// when it is over the limit and must not be opened. Every driver assigns indices only
// through this, so no two ports ever share one (specs/115 R7).
inline constexpr int32_t midiSourceForPort(int32_t enabledIndex) noexcept {
    return enabledIndex >= 0 && enabledIndex < kMaxMidiSources ? enabledIndex : -1;
}

struct MidiConfig {
    std::vector<std::string> disabledInputUids;
    bool mpe = true;
    int32_t mpeBendRange = 48;
};

} // namespace nota::io::midi
