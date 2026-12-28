// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <cstdint>
#include <vector>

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

enum class CvObjectKind : int32_t { Instrument = 0, AudioEffect = 1, MidiEffect = 2, Modulator = 5 };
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
