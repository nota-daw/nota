// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Sf2Reader — reads a SoundFont 2 file (RIFF "sfbk") so Nota Mosaic can play SF2 samples
// (specs/138; Sf2Samples.h reads them). It exists so SF2 plays without a third-party library:
// FluidSynth is LGPL (a copyleft dependency the project does not take) and TinySoundFont
// allocates while rendering. The reader validates every count and index it relies on, so a
// corrupt or truncated file is refused with a reason instead of being read out of bounds.
//
// Message / loader threads only — never the audio thread (it does file I/O and allocates).

#pragma once

#include <atomic>
#include <cstdint>
#include <string>
#include <vector>

namespace nota::soundfont {

// Why a file can't be played. The numbers are the instrument's telemetry reason codes
// (data-model.md § Telemetry) and are APPEND-ONLY.
enum class Sf2Error : int32_t {
    None = 0,
    NotSf2 = 1,       // not a RIFF "sfbk" file
    Truncated = 2,    // a chunk runs past the end of the file
    Unsupported = 3,  // SF3 (compressed samples) or ROM samples only
    Inconsistent = 4, // counts or indices that don't add up
    Missing = 5,      // the file isn't there (status "missing", not "unplayable")
};

struct Sf2PresetHeader {
    std::string name;
    uint16_t program = 0, bank = 0, bagIndex = 0;
};
struct Sf2Bag {
    uint16_t genIndex = 0;
};
struct Sf2Gen {
    uint16_t oper = 0;
    uint16_t amount = 0; // signed for most generators; lo/hi bytes for ranges
};
struct Sf2InstHeader {
    std::string name;
    uint16_t bagIndex = 0;
};
struct Sf2SampleHeader {
    std::string name;
    uint32_t start = 0, end = 0, loopStart = 0, loopEnd = 0, sampleRate = 0;
    uint8_t originalPitch = 60;
    int8_t pitchCorrection = 0;
    uint16_t sampleLink = 0, sampleType = 0;
};

// A parsed file. The record vectors keep the terminal records ("EOP", "EOI", "EOS") the
// format ends each list with, so record i's zones run up to record i + 1's index.
struct Sf2File {
    int32_t versionMajor = 0, versionMinor = 0;
    std::string bankName;
    std::vector<Sf2PresetHeader> presets;
    std::vector<Sf2Bag> presetBags;
    std::vector<Sf2Gen> presetGens;
    std::vector<Sf2InstHeader> instruments;
    std::vector<Sf2Bag> instBags;
    std::vector<Sf2Gen> instGens;
    std::vector<Sf2SampleHeader> samples;
    std::vector<int16_t> smpl; // the sample data (empty when read headers-only)
    std::vector<uint8_t> sm24; // 24-bit low bytes, one per frame; empty when absent
    int64_t sampleFrames = 0;  // frames in "smpl", known even headers-only
    int64_t smplOffset = -1;   // file offset of the "smpl" data
    int64_t sm24Offset = -1;   // file offset of matching "sm24" data, −1 when absent or the wrong size
};

struct Sf2ReadResult {
    Sf2Error error = Sf2Error::None;
    Sf2File file;
};

// Reads `path`. headersOnly skips the sample data (by seeking) and is what listing presets
// needs. progress (bytes read) and cancel are optional and polled while samples load.
Sf2ReadResult readSf2(const std::string& path, bool headersOnly = false, std::atomic<int64_t>* progress = nullptr,
    const std::atomic<bool>* cancel = nullptr);

// SF2 generator numbers this instrument reads (SoundFont 2.04 § 8.1.2).
namespace gen {
inline constexpr uint16_t StartAddrsOffset = 0, EndAddrsOffset = 1, StartloopAddrsOffset = 2, EndloopAddrsOffset = 3,
                          StartAddrsCoarseOffset = 4, EndAddrsCoarseOffset = 12, Pan = 17, DelayVolEnv = 33,
                          AttackVolEnv = 34, HoldVolEnv = 35, DecayVolEnv = 36, SustainVolEnv = 37, ReleaseVolEnv = 38,
                          KeynumToVolEnvHold = 39, KeynumToVolEnvDecay = 40, Instrument = 41, KeyRange = 43,
                          VelRange = 44, StartloopAddrsCoarseOffset = 45, Keynum = 46, Velocity = 47,
                          InitialAttenuation = 48, EndloopAddrsCoarseOffset = 50, CoarseTune = 51, FineTune = 52,
                          SampleID = 53, SampleModes = 54, ScaleTuning = 56, ExclusiveClass = 57,
                          OverridingRootKey = 58, Count = 61;
} // namespace gen

} // namespace nota::soundfont
