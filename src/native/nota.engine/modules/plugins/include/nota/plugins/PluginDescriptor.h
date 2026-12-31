// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <cstdint>
#include <string>
#include <string_view>

namespace nota::plugins {

inline constexpr std::string_view kClapIdentifierPrefix = "CLAP:";

enum class PluginFormatKind : int32_t {
    Unknown = 0,
    Vst3 = 1,
    AudioUnit = 2,
    Clap = 3,
    Lv2 = 4,
    Vst2 = 5,
};

struct PluginFormatDescriptor {
    PluginFormatKind kind = PluginFormatKind::Unknown;
    std::string id;          // Canonical backend key: "VST3", "AudioUnit", "VST2", "CLAP", "LV2"
    std::string displayName; // Human-readable label
    bool supportsInProcessScan = false;
    bool supportsOutOfProcessScan = true;
    bool isFileBased = true; // True for folder-scanned formats (VST3, VST2, LV2, CLAP); false for AU
};

[[nodiscard]] inline PluginFormatDescriptor vst3FormatDescriptor() {
    return {PluginFormatKind::Vst3, "VST3", "VST3", false, true, true};
}

[[nodiscard]] inline PluginFormatDescriptor audioUnitFormatDescriptor() {
    return {PluginFormatKind::AudioUnit, "AudioUnit", "Audio Unit", false, true, false};
}

[[nodiscard]] inline PluginFormatDescriptor clapFormatDescriptor() {
    return {PluginFormatKind::Clap, "CLAP", "CLAP", false, true, true};
}

[[nodiscard]] inline PluginFormatDescriptor lv2FormatDescriptor() {
    return {PluginFormatKind::Lv2, "LV2", "LV2", false, true, true};
}

[[nodiscard]] inline PluginFormatDescriptor vst2FormatDescriptor() {
    return {PluginFormatKind::Vst2, "VST2", "VST2", false, true, true};
}

[[nodiscard]] inline PluginFormatKind pluginFormatKindFromId(std::string_view id) noexcept {
    if (id == "VST3") return PluginFormatKind::Vst3;
    if (id == "AudioUnit" || id == "AU") return PluginFormatKind::AudioUnit;
    if (id == "CLAP") return PluginFormatKind::Clap;
    if (id == "LV2") return PluginFormatKind::Lv2;
    if (id == "VST2" || id == "VST") return PluginFormatKind::Vst2;
    return PluginFormatKind::Unknown;
}

struct PluginDescriptor {
    std::string identifier; // Stable unique identifier (compatible with catalog indexOfId)
    std::string name;
    std::string descriptiveName;
    std::string formatName;
    PluginFormatKind format = PluginFormatKind::Unknown;
    std::string category;
    std::string manufacturerName;
    std::string version;
    std::string fileOrIdentifier;
    std::string serializedXml; // Lossless round-trip payload for legacy plugins.xml compatibility
    int32_t uniqueId = 0;
    int32_t deprecatedUid = 0;
    bool isInstrument = false;
    int32_t numInputChannels = 0;
    int32_t numOutputChannels = 0;
    bool hasSharedContainer = false;
    bool hasAra = false; // can work on a track's audio clips (specs/155)
    int64_t scanStampMs = 0;
};

} // namespace nota::plugins
