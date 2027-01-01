// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <array>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace nota::dsp {
struct WavetableAsset;
}

namespace nota::engine {

// A parameter CV route. Chain -1 is track-level.
struct CvRouteSpec {
    int32_t source_kind = 0, source_mod = 0, source_device = 0, source_chain = -1, source_slot = 0, source_param = 0;
    int32_t target_kind = 0, target_track = 0, target_device = 0, target_chain = -1, target_slot = 0, target_param = 0;
    float depth = 0.0f;
    int32_t mode = 0;
    bool operator==(const CvRouteSpec&) const = default;
};

struct CvEndpointIdentity {
    uint64_t track = 0;
    uint64_t object = 0;
};

struct CvRouteInfo {
    uint64_t identity = 0;
    CvRouteSpec route;
    float base = 0.0f;
    int32_t number = 0; // stays the same while the track lives; other cables and the project name it
};

enum class CvRouteStatus : int32_t { Changed, Unchanged, Invalid, Duplicate, Stale };

struct ModulatorSettings {
    int32_t waveform = 0;
    bool tempoSync = true;
    float rateHz = 1.0f, rateSyncBeats = 0.5f;
    float depth = 1.0f, phase = 0.0f;
    float attack = 10.0f, release = 120.0f, decay = 200.0f, sustain = 0.7f;
    float mathOffset = 0.0f;
    float scopeWindowMs = 1000.0f;
    bool scopeSync = false;
    float scopeWindowBeats = 4.0f;
    int32_t scopeZoom = 1, scopeTrigger = 0;
    float scopeHeight = 76.0f;
    // The cycle of LFO, Random and Steps (specs/170).
    int32_t rateUnit = 0;  // 0 note, 1 Hz, 2 ms, 3 s, 4 pitch
    int32_t phaseUnit = 0; // 0 degrees, 1 note, 2 ms, 3 s
    float phaseBeats = 0.0f, phaseMs = 0.0f;
    int32_t retrigger = 3; // 0 off, 1 note, 2 note with random phase, 3 song
    float min = -1.0f, max = 1.0f;
    float slideAfter = 0.0f; // in its unit: 0 share of the step, 1 beats, 2 and 3 ms
    int32_t slideAfterUnit = 0;
    float slideBefore = 0.0f;
    int32_t slideBeforeUnit = 0;
    int32_t stepCount = 16, stepMode = 0; // 0 hold, 1 gate, 2 trigger
    float gateLength = 0.5f, wavePosition = 0.0f;
    int32_t seed = 0;
};

inline constexpr int32_t kModShapePoints = 64, kModWarps = 16, kModSteps = 32, kCvCurvePoints = 32;
enum class ModWarp : int32_t { Bend = 0, Skew, Mirror, Fold, Sync, Quantize, Smooth, Count };

// An LFO's drawn shape and warps, and a Steps pattern. Values run 0..1 from Min to Max.
struct ModulatorShape {
    int32_t pointCount = 0;
    std::array<float, kModShapePoints> x{}, y{};
    int32_t warpCount = 0;
    std::array<int32_t, kModWarps> warps{}; // ModWarp
    std::array<float, kModWarps> amounts{};
    std::array<float, kModSteps> steps{};
    bool operator==(const ModulatorShape&) const = default;
};

// An LFO's wavetable: a bank of Nota Aurora, or a table of its own.
struct ModulatorTable {
    std::shared_ptr<const dsp::WavetableAsset> table;
    int32_t bank = -1;
    std::string missing; // the name of a table that could not be restored; `table` may hold its saved frame
};

// How a cable answers its source. Linear passes it on unchanged.
enum class CvCurveKind : int32_t { Linear = 0, Exp, Log, S, Drawn };
struct CvCurve {
    int32_t kind = 0;
    int32_t pointCount = 0;
    std::array<float, kCvCurvePoints> x{}, y{};
    bool operator==(const CvCurve&) const = default;
};

struct CvLive {
    float depth = 0.0f, source = 0.0f; // as other cables move the depth, and what the source gives
    float low = 0.0f, high = 1.0f;     // what the source can reach
};

// A cable target, as shares of its range.
struct CvTargetState {
    float base = 0.0f, low = 0.0f, high = 0.0f, live = 0.0f;
    int32_t sources = 0;
};

struct ModulatorState {
    int32_t id = -1, kind = 0;
    ModulatorSettings settings;
    int32_t inputA = -1, inputB = -1;
};

struct ModulatorEndpoint {
    uint64_t identity = 0;
    uint64_t track_identity = 0;
    int32_t track = -1;
    int32_t id = -1;
    bool operator==(const ModulatorEndpoint&) const = default;
};

struct ModulatorInputEdit {
    ModulatorEndpoint target, expected, source;
    int32_t field = 0;
};

enum class ModulatorInputResult : int32_t { Changed, Unchanged, Invalid, Stale };

enum class CvObjectKind : int32_t { Instrument = 0, AudioEffect = 1, MidiEffect = 2, Modulator = 5, Cable = 6 };
enum CvParameterPort : uint8_t { CvParameterInput = 1, CvParameterOutput = 2 };

// Device and chain slots use the routing-object address space, including MIDI slots.
struct CvPortAddress {
    CvEndpointIdentity identity;
    int32_t track = -1, rack = -1, chain = -1, slot = -1, parameter = -1;
    CvObjectKind kind = CvObjectKind::AudioEffect;
};

struct CvTopologyLink {
    CvPortAddress source, target;
    uint64_t identity = 0;
    int32_t index = -1;
};

struct CvTopologyModulator {
    ModulatorEndpoint endpoint, inputA, inputB;
    int32_t kind = 0;
    uint32_t inputs = 0;
};

struct CvTopology {
    std::vector<CvTopologyLink> links;
    std::vector<CvTopologyModulator> modulators;
};

} // namespace nota::engine
