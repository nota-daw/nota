// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace nota::pluginhost::detail {

/// The edits of some versions, as the plug-in wrote them.
struct AraArchive {
    struct Entry {
        int32_t versionId = 0;
        std::string key;     // the version's id inside the archive
        std::string audioId; // AraAudio::id, the recording's id inside the archive
        // What else is known of the recording, for one whose samples were rewritten since.
        int64_t frames = 0;
        double sampleRate = 0.0;
        int32_t channels = 0;
        bool operator==(const Entry&) const = default;
    };
    std::string formatId; // the plug-in's own name for its archive format
    std::vector<Entry> entries;
    std::vector<uint8_t> bytes;
    bool operator==(const AraArchive&) const = default;
};

/// The saved state of a plug-in that has an ARA document: its own state and its edits, in one blob
/// (specs/155, research R8).
struct AraState {
    std::vector<uint8_t> plugin;
    std::vector<AraArchive> archives;
};

/// The id a version gets inside the plug-in's archives.
std::string araVersionPersistentId(int32_t versionId, const std::string& audioId);

bool isAraState(const uint8_t* data, int64_t size) noexcept;
std::vector<uint8_t> packAraState(const AraState& state);
/// False for anything that is not a whole, well-formed state; `out` is then unchanged.
bool unpackAraState(const uint8_t* data, int64_t size, AraState& out);

} // namespace nota::pluginhost::detail
