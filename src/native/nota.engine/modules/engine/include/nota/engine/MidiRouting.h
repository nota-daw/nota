// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/engine/Engine.h"
#include "nota/engine/Export.h"
#include "nota/engine/ModelTypes.h"
#include "nota/engine/ModulationTypes.h"

#include <cstdint>
#include <memory>
#include <span>
#include <string>
#include <utility>
#include <vector>

namespace nota {

namespace engine {

// An External MIDI track's destination (specs/115).
struct ExternalMidiInfo {
    std::string outputUid;
    std::string outputName;
    std::string roleId;
    int32_t channel = -1;
};

// A track's MIDI input list (specs/115): every input on a channel mask, or the listed ports.
struct MidiInputListInfo {
    bool instrument = false; // only instrument tracks take a list
    bool all = true;
    uint16_t allChannels = 0;
    std::vector<MidiInputRouteSpec> routes;
};

// A device's sidechain key as the routing editor shows it; part is an index (-1 = whole track).
struct SidechainInfo {
    int32_t source = -1;
    int32_t part = -1;
    int32_t pre = 0;
    float gain = 0.0f;
    float mix = 1.0f;
};

} // namespace engine

// The routing editor's engine surface (specs/115): main outputs, sends, MIDI sources and input
// lists, sidechain keys, CV routes, External MIDI and project MIDI output roles.
class NOTA_ENGINE_CORE_API Engine::MidiRouting {
  public:
    MidiRouting() = default;
    explicit MidiRouting(std::weak_ptr<Engine::Impl> impl) noexcept : impl_(std::move(impl)) {}

    bool isValid() const noexcept { return !impl_.expired(); }
    explicit operator bool() const noexcept { return isValid(); }

    // Tracks
    bool setSendConnections(int32_t trackId, const std::vector<std::pair<int32_t, float>>& sends);
    engine::MainOutputResult setMainOutput(int32_t trackId, int32_t destination);
    int32_t mainOutput(int32_t trackId) const;
    bool setMidiSources(int32_t trackId, const std::vector<int32_t>& sources);
    int32_t midiSourceCount(int32_t trackId) const;
    int32_t midiSourceAt(int32_t trackId, int32_t index) const;
    bool setMidiInputs(int32_t trackId, bool all, uint16_t allChannels, std::vector<engine::MidiInputRouteSpec> routes);
    bool midiInputs(int32_t trackId, engine::MidiInputListInfo& out) const;

    // Routing objects and activity
    uint64_t objectId(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot) const;
    uint64_t midiOutputSerial(int32_t trackId, uint64_t identity) const;
    void requestKeyActivity();
    void keyActivity(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot, uint64_t identity,
        float& peak, uint64_t& midi) const;
    void outputActivity(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot, uint64_t identity,
        float& peak, uint64_t& midi) const;

    // Sidechain keys
    int32_t sidechainKind(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot) const;
    int32_t setSidechain(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot, int32_t source,
        int32_t part, int32_t pre, float gain, float mix);
    bool sidechain(
        int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot, engine::SidechainInfo& out) const;

    // CV routes
    int32_t setCv(int32_t owner, uint64_t id, const engine::CvRouteSpec& route);
    engine::CvRouteStatus editCv(int32_t owner, uint64_t id, const engine::CvRouteSpec& route,
        engine::CvEndpointIdentity source, engine::CvEndpointIdentity target, const engine::CvRouteSpec* expected);
    bool cvRoute(int32_t owner, int32_t index, engine::CvRouteInfo& out) const;
    engine::CvTopology cvTopology() const;
    int32_t cvParameterPorts(const engine::CvPortAddress& address, int32_t first, std::span<uint8_t> ports) const;
    bool restoreCv(int32_t owner, const engine::CvRouteSpec& route, float base, int32_t number = 0);
    bool cvCurve(int32_t owner, uint64_t id, engine::CvCurve& out) const;
    bool setCvCurve(int32_t owner, uint64_t id, const engine::CvCurve& curve);
    bool cvLive(int32_t owner, uint64_t id, engine::CvLive& out) const;
    bool cvTarget(int32_t owner, const engine::CvRouteSpec& route, engine::CvTargetState& out) const;
    int32_t clearCvTarget(int32_t owner, const engine::CvRouteSpec& route);
    bool setCvLiveSettings(int32_t owner, uint64_t id, const float* depth, const int32_t* mode);
    uint64_t cvId(int32_t owner, int32_t index) const;
    bool removeCv(int32_t owner, uint64_t id);
    bool setModInput(int32_t trackId, int32_t target, int32_t field, int32_t source);
    engine::ModulatorEndpoint modInput(int32_t trackId, int32_t target, int32_t field) const;
    engine::ModulatorInputResult editModInput(int32_t trackId, const engine::ModulatorInputEdit& edit);

    // External MIDI and output roles
    int32_t addExternalMidiTrack();
    bool setExternalMidi(
        int32_t trackId, const std::string& uid, int32_t channel, const std::string& name, const std::string& roleId);
    bool externalMidi(int32_t trackId, engine::ExternalMidiInfo& out) const;
    int32_t externalMidiStatus(int32_t trackId) const;
    uint32_t externalMidiDropped(int32_t trackId) const;
    bool setRoles(std::vector<engine::MidiOutputRoleSpec> roles);
    std::vector<engine::MidiOutputRoleSpec> roles() const;
    bool rebindRole(const std::string& roleId, const std::string& uid, const std::string& name);

    // MIDI outputs and test ports
    static uint32_t testPortsGeneration();
    std::vector<engine::MidiOutputRow> outputPorts();
    std::vector<engine::MidiOutputRow> outputRows() const;
    int32_t addTestPort(const std::string& name); // and every listed input picks it up
    bool removeTestPort(const std::string& name);
    int32_t readTestOutput(
        const std::string& name, uint8_t* bytes, int32_t bytesCap, uint64_t* dueNs, int32_t* lens, int32_t maxMsgs);

  private:
    std::weak_ptr<Engine::Impl> impl_;
};

} // namespace nota
