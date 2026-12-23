// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Vst2AbiCompat — clean-room binary-ABI definitions extending Xaymar/vst2sdk v0.4.0 for
// missing @todo opcodes (GetTime 0x07, SetProcessPrecision 0x4D) and binary VstEvents ABI.
// Strictly private to modules/pluginhost/src/backends/vst2/ and modules/pluginscanner/src/backends/vst2/.

#pragma once

#include <cstddef>
#include <cstdint>

namespace nota::pluginhost::detail::vst2 {

/// FourCC 'VstP' matching vst_effect_t::magic_number without C-style casts.
inline constexpr int32_t kVst2MagicNumber = 0x56737450;

/// Maximum per-block MIDI events per VST2 effProcessEvents batch (aligned with PluginInstrument's 2048 reserve, AR-6).
inline constexpr int32_t kMaxMidiEventsPerBlock = 2048;

/// VST 2.x process-level return value for audioMasterGetCurrentProcessLevel (0x17) during offline bounce.
inline constexpr int32_t kVst2ProcessLevelOffline = 4;

/// Effect opcodes marked @todo in Xaymar/vst2sdk v0.4.0.
namespace Vst2EffectExtOpcode {
inline constexpr int32_t SetProcessPrecision = 0x4D;
inline constexpr int32_t GetNumMidiInputChannels = 0x4E;
inline constexpr int32_t GetNumMidiOutputChannels = 0x4F;
} // namespace Vst2EffectExtOpcode

/// Host opcodes marked @todo in Xaymar/vst2sdk v0.4.0.
namespace Vst2HostExtOpcode {
inline constexpr int32_t GetTime = 0x07;
inline constexpr int32_t TempoAt = 0x0A;
inline constexpr int32_t NeedIdle = 0x0E;
} // namespace Vst2HostExtOpcode

/// Bitmask flags for Vst2TimeInfo::flags.
namespace Vst2TimeInfoFlag {
inline constexpr int32_t TransportChanged = 1 << 0;
inline constexpr int32_t TransportPlaying = 1 << 1;
inline constexpr int32_t TransportCycleActive = 1 << 2;
inline constexpr int32_t TransportRecording = 1 << 3;
inline constexpr int32_t NanosValid = 1 << 8;
inline constexpr int32_t PpqPosValid = 1 << 9;
inline constexpr int32_t TempoValid = 1 << 10;
inline constexpr int32_t BarsValid = 1 << 11;
inline constexpr int32_t CyclePosValid = 1 << 12;
inline constexpr int32_t TimeSigValid = 1 << 13;
} // namespace Vst2TimeInfoFlag

#pragma pack(push, 8)
/// VST 2.x transport/timing payload returned by VST_HOST_OPCODE_07 (GetTime).
struct Vst2TimeInfo {
    double samplePos = 0.0;
    double sampleRate = 44100.0;
    double nanoSeconds = 0.0;
    double ppqPos = 0.0;
    double tempo = 120.0;
    double barStartPos = 0.0;
    double cycleStartPos = 0.0;
    double cycleEndPos = 0.0;
    int32_t timeSigNumerator = 4;
    int32_t timeSigDenominator = 4;
    int32_t smpteOffset = 0;
    int32_t smpteFrameRate = 0;
    int32_t samplesToNextClock = 0;
    int32_t flags = 0;
};

/// True VST 2.x binary VstMidiEvent layout (32 bytes, aligned on 8-byte packing).
struct Vst2MidiEventAbi {
    int32_t type = 1; // VST_EVENT_TYPE_MIDI
    int32_t byteSize = 32;
    int32_t deltaFrames = 0;
    int32_t flags = 1; // realtime bit
    int32_t noteLength = 0;
    int32_t noteOffset = 0;
    uint8_t midiData[4] = {};
    int8_t detune = 0;
    uint8_t noteOffVelocity = 0;
    uint8_t reserved1 = 0;
    uint8_t reserved2 = 0;
};
static_assert(sizeof(Vst2MidiEventAbi) == 32);

/// True VST 2.x binary VstEvents inline pointer container.
/// Note: Xaymar/vst2sdk v0.4.0 declares `vst_event_t** events`, whereas standard VST 2.x
/// binaries expect an inline `VstEvent* events[]` array immediately following `intptr_t reserved`.
struct alignas(8) Vst2EventsAbi {
    int32_t numEvents = 0;
    intptr_t reserved = 0;
    void* events[kMaxMidiEventsPerBlock] = {};
};
#if INTPTR_MAX == INT64_MAX
static_assert(offsetof(Vst2EventsAbi, events) == 16);
#endif
#pragma pack(pop)

} // namespace nota::pluginhost::detail::vst2
