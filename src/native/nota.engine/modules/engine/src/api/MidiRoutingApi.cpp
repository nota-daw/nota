// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Engine::MidiRouting: the routing editor's public surface (specs/115), forwarding to the runtime.

#include "api/ApiImpl.h"
#include "automation/AutomationOps.h"
#include "core/EngineRuntime.h"
#include "devices/DeviceOps.h"
#include "io/IoOps.h"
#include "model/Graph.h"
#include "model/SidechainRouting.h"
#include "model/Track.h"
#include "nota/devices/ExternalMidi.h"
#include "nota/engine/Engine.h"
#include "nota/engine/MidiRouting.h"
#include "nota/engine/ModelTypes.h"
#include "nota/engine/ModulationTypes.h"
#include "nota/engine/Types.h"

#include <cstdint>
#include <span>
#include <string>
#include <utility>
#include <vector>

namespace nota {

static_assert(engine::kMaxReturns == detail::kMaxReturns, "the public returns limit follows the model");

Engine::MidiRouting Engine::midiRouting() {
    return MidiRouting(impl_);
}
const Engine::MidiRouting Engine::midiRouting() const {
    return MidiRouting(impl_);
}

// ---- Tracks -----------------------------------------------------------------

bool Engine::MidiRouting::setSendConnections(int32_t trackId, const std::vector<std::pair<int32_t, float>>& sends) {
    auto p = impl_.lock();
    return p && p->runtime.setTrackSendConnections(trackId, sends);
}
engine::MainOutputResult Engine::MidiRouting::setMainOutput(int32_t trackId, int32_t destination) {
    auto p = impl_.lock();
    return p ? p->runtime.setTrackMainOutput(trackId, destination) : engine::MainOutputResult::InvalidSource;
}
int32_t Engine::MidiRouting::mainOutput(int32_t trackId) const {
    auto p = impl_.lock();
    return p ? p->runtime.trackMainOutput(trackId) : -3;
}
bool Engine::MidiRouting::setMidiSources(int32_t trackId, const std::vector<int32_t>& sources) {
    auto p = impl_.lock();
    return p && p->runtime.setTrackMidiSources(trackId, sources);
}
int32_t Engine::MidiRouting::midiSourceCount(int32_t trackId) const {
    auto p = impl_.lock();
    return p ? p->runtime.trackMidiSourceCount(trackId) : 0;
}
int32_t Engine::MidiRouting::midiSourceAt(int32_t trackId, int32_t index) const {
    auto p = impl_.lock();
    return p ? p->runtime.trackMidiSourceAt(trackId, index) : -1;
}
bool Engine::MidiRouting::setMidiInputs(
    int32_t trackId, bool all, uint16_t allChannels, std::vector<engine::MidiInputRouteSpec> routes) {
    auto p = impl_.lock();
    if (!p) return false;
    std::vector<detail::Track::InputRoute> native;
    native.reserve(routes.size());
    for (auto& r : routes) native.push_back({std::move(r.uid), std::move(r.name), r.channels});
    return p->runtime.setTrackMidiInputs(trackId, all, allChannels, std::move(native));
}
bool Engine::MidiRouting::midiInputs(int32_t trackId, engine::MidiInputListInfo& out) const {
    out = {};
    auto p = impl_.lock();
    const auto t = p ? p->runtime.trackForMidiInput(trackId) : nullptr;
    if (!t) return false;
    out.instrument = t->type() == detail::TrackType::Instrument;
    out.all = t->midiInputAll;
    out.allChannels = t->midiInputAllChannels;
    out.routes.reserve(t->midiInputRoutes.size());
    for (const auto& r : t->midiInputRoutes) out.routes.push_back({r.uid, r.name, r.channels});
    return true;
}

// ---- Routing objects and activity ------------------------------------------

uint64_t Engine::MidiRouting::objectId(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot) const {
    auto p = impl_.lock();
    return p ? p->runtime.routingObjectId(trackId, rack, chain, kind, slot) : 0;
}
uint64_t Engine::MidiRouting::midiOutputSerial(int32_t trackId, uint64_t identity) const {
    auto p = impl_.lock();
    return p ? p->runtime.routingMidiOutputSerial(trackId, identity) : 0;
}
void Engine::MidiRouting::requestKeyActivity() {
    if (auto p = impl_.lock()) p->runtime.requestKeyActivity();
}
void Engine::MidiRouting::keyActivity(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot,
    uint64_t identity, float& peak, uint64_t& midi) const {
    peak = 0;
    midi = 0;
    if (auto p = impl_.lock()) p->runtime.addressedKeyActivity(trackId, rack, chain, kind, slot, identity, peak, midi);
}
void Engine::MidiRouting::outputActivity(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot,
    uint64_t identity, float& peak, uint64_t& midi) const {
    peak = 0;
    midi = 0;
    if (auto p = impl_.lock())
        p->runtime.addressedOutputActivity(trackId, rack, chain, kind, slot, identity, peak, midi);
}

// ---- Sidechain keys -----------------------------------------------------------

int32_t Engine::MidiRouting::sidechainKind(
    int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot) const {
    auto p = impl_.lock();
    return p ? p->runtime.addressedSidechainKind(trackId, rack, chain, kind, slot) : 0;
}
int32_t Engine::MidiRouting::setSidechain(int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot,
    int32_t source, int32_t part, int32_t pre, float gain, float mix) {
    auto p = impl_.lock();
    return p ? p->runtime.setAddressedSidechain(trackId, rack, chain, kind, slot, source, part, pre, gain, mix) : -1;
}
bool Engine::MidiRouting::sidechain(
    int32_t trackId, int32_t rack, int32_t chain, int32_t kind, int32_t slot, engine::SidechainInfo& out) const {
    out = {};
    auto p = impl_.lock();
    detail::SidechainSettings settings;
    if (!p || !p->runtime.addressedSidechain(trackId, rack, chain, kind, slot, settings)) return false;
    out.source = settings.source;
    out.part = settings.source < 0 ? -1 : p->runtime.devices().partIndexOf(settings.source, settings.part);
    out.pre = settings.pre;
    out.gain = settings.gain;
    out.mix = settings.mix;
    return true;
}

// ---- CV routes ----------------------------------------------------------------

int32_t Engine::MidiRouting::setCv(int32_t owner, uint64_t id, const engine::CvRouteSpec& route) {
    auto p = impl_.lock();
    return p ? p->runtime.automation().setRoutingCv(owner, id, route) : -1;
}
engine::CvRouteStatus Engine::MidiRouting::editCv(int32_t owner, uint64_t id, const engine::CvRouteSpec& route,
    engine::CvEndpointIdentity source, engine::CvEndpointIdentity target, const engine::CvRouteSpec* expected) {
    auto p = impl_.lock();
    return p ? p->runtime.automation().editRoutingCv(owner, id, route, source, target, expected)
             : engine::CvRouteStatus::Stale;
}
bool Engine::MidiRouting::cvRoute(int32_t owner, int32_t index, engine::CvRouteInfo& out) const {
    auto p = impl_.lock();
    return p && p->runtime.automation().routingCv(owner, index, out);
}
engine::CvTopology Engine::MidiRouting::cvTopology() const {
    auto p = impl_.lock();
    return p ? p->runtime.automation().cvTopology() : engine::CvTopology{};
}
int32_t Engine::MidiRouting::cvParameterPorts(
    const engine::CvPortAddress& address, int32_t first, std::span<uint8_t> ports) const {
    auto p = impl_.lock();
    return p ? p->runtime.automation().cvParameterPorts(address, first, ports) : 0;
}
bool Engine::MidiRouting::restoreCv(int32_t owner, const engine::CvRouteSpec& route, float base, int32_t number) {
    auto p = impl_.lock();
    return p && p->runtime.automation().restoreRoutingCv(owner, route, base, number);
}
bool Engine::MidiRouting::cvCurve(int32_t owner, uint64_t id, engine::CvCurve& out) const {
    auto p = impl_.lock();
    return p && p->runtime.automation().routingCvCurve(owner, id, out);
}
bool Engine::MidiRouting::setCvCurve(int32_t owner, uint64_t id, const engine::CvCurve& curve) {
    auto p = impl_.lock();
    return p && p->runtime.automation().setRoutingCvCurve(owner, id, curve);
}
bool Engine::MidiRouting::cvLive(int32_t owner, uint64_t id, engine::CvLive& out) const {
    auto p = impl_.lock();
    return p && p->runtime.automation().routingCvLive(owner, id, out);
}
bool Engine::MidiRouting::cvTarget(int32_t owner, const engine::CvRouteSpec& route, engine::CvTargetState& out) const {
    auto p = impl_.lock();
    return p && p->runtime.automation().routingCvTarget(owner, route, out);
}
int32_t Engine::MidiRouting::clearCvTarget(int32_t owner, const engine::CvRouteSpec& route) {
    auto p = impl_.lock();
    return p ? p->runtime.automation().clearRoutingCvTarget(owner, route) : 0;
}
bool Engine::MidiRouting::setCvLiveSettings(int32_t owner, uint64_t id, const float* depth, const int32_t* mode) {
    auto p = impl_.lock();
    return p && p->runtime.automation().setRoutingCvLiveSettings(owner, id, depth, mode);
}
uint64_t Engine::MidiRouting::cvId(int32_t owner, int32_t index) const {
    auto p = impl_.lock();
    return p ? p->runtime.automation().routingCvId(owner, index) : 0;
}
bool Engine::MidiRouting::removeCv(int32_t owner, uint64_t id) {
    auto p = impl_.lock();
    return p && p->runtime.automation().removeRoutingCv(owner, id);
}
bool Engine::MidiRouting::setModInput(int32_t trackId, int32_t target, int32_t field, int32_t source) {
    auto p = impl_.lock();
    return p && p->runtime.automation().setRoutingModInput(trackId, target, field, source);
}
engine::ModulatorEndpoint Engine::MidiRouting::modInput(int32_t trackId, int32_t target, int32_t field) const {
    auto p = impl_.lock();
    return p ? p->runtime.automation().routingModInput(trackId, target, field) : engine::ModulatorEndpoint{};
}
engine::ModulatorInputResult Engine::MidiRouting::editModInput(
    int32_t trackId, const engine::ModulatorInputEdit& edit) {
    auto p = impl_.lock();
    return p ? p->runtime.automation().editRoutingModInput(trackId, edit) : engine::ModulatorInputResult::Stale;
}

// ---- External MIDI and output roles ----------------------------------------------

int32_t Engine::MidiRouting::addExternalMidiTrack() {
    auto p = impl_.lock();
    return p ? p->runtime.addExternalMidiTrack() : 0;
}
bool Engine::MidiRouting::setExternalMidi(
    int32_t trackId, const std::string& uid, int32_t channel, const std::string& name, const std::string& roleId) {
    auto p = impl_.lock();
    return p && p->runtime.setExternalMidi(trackId, uid, channel, name, roleId);
}
bool Engine::MidiRouting::externalMidi(int32_t trackId, engine::ExternalMidiInfo& out) const {
    out = {};
    auto p = impl_.lock();
    const auto em = p ? p->runtime.externalMidiAt(trackId) : nullptr;
    if (!em) return false;
    out.outputUid = em->outputUid();
    out.outputName = em->outputName();
    out.roleId = em->roleId();
    out.channel = em->channel();
    return true;
}
int32_t Engine::MidiRouting::externalMidiStatus(int32_t trackId) const {
    auto p = impl_.lock();
    return p ? p->runtime.externalMidiStatus(trackId) : -1;
}
uint32_t Engine::MidiRouting::externalMidiDropped(int32_t trackId) const {
    auto p = impl_.lock();
    return p ? p->runtime.externalMidiDropped(trackId) : 0;
}
bool Engine::MidiRouting::setRoles(std::vector<engine::MidiOutputRoleSpec> roles) {
    auto p = impl_.lock();
    if (!p) return false;
    std::vector<detail::MidiOutputRole> native;
    native.reserve(roles.size());
    for (auto& r : roles)
        native.push_back({std::move(r.id), std::move(r.name), std::move(r.outputUid), std::move(r.outputName)});
    return p->runtime.setMidiRoles(std::move(native));
}
std::vector<engine::MidiOutputRoleSpec> Engine::MidiRouting::roles() const {
    std::vector<engine::MidiOutputRoleSpec> out;
    auto p = impl_.lock();
    if (!p) return out;
    for (const auto& r : p->runtime.midiRoles()) out.push_back({r.id, r.name, r.outputUid, r.outputName});
    return out;
}
bool Engine::MidiRouting::rebindRole(const std::string& roleId, const std::string& uid, const std::string& name) {
    auto p = impl_.lock();
    return p && p->runtime.rebindMidiRole(roleId, uid, name);
}

// ---- MIDI outputs and test ports ---------------------------------------------------

uint32_t Engine::MidiRouting::testPortsGeneration() {
    return detail::IoOps::testPortsGeneration();
}
std::vector<engine::MidiOutputRow> Engine::MidiRouting::outputPorts() {
    std::vector<engine::MidiOutputRow> out;
    auto p = impl_.lock();
    if (!p) return out;
    for (const auto& port : p->runtime.io().midiOutputPorts()) out.push_back({port.uid, port.name});
    return out;
}
std::vector<engine::MidiOutputRow> Engine::MidiRouting::outputRows() const {
    std::vector<engine::MidiOutputRow> out;
    auto p = impl_.lock();
    if (!p) return out;
    for (const auto& port : p->runtime.io().midiOutputRows()) out.push_back({port.uid, port.name});
    return out;
}
int32_t Engine::MidiRouting::addTestPort(const std::string& name) {
    auto p = impl_.lock();
    if (!p) return -1;
    const int32_t source = p->runtime.io().addTestMidiPort(name);
    p->runtime.resolveAllMidiInputs(); // a track listing it by uid hears it now (specs/115)
    return source;
}
bool Engine::MidiRouting::removeTestPort(const std::string& name) {
    auto p = impl_.lock();
    if (!p) return false;
    const bool ok = p->runtime.io().removeTestMidiPort(name);
    p->runtime.resolveAllMidiInputs(); // its listeners stop hearing it, their held notes end (FR-005)
    return ok;
}
int32_t Engine::MidiRouting::readTestOutput(
    const std::string& name, uint8_t* bytes, int32_t bytesCap, uint64_t* dueNs, int32_t* lens, int32_t maxMsgs) {
    auto p = impl_.lock();
    return p ? p->runtime.io().readTestMidiOutput(name, bytes, bytesCap, dueNs, lens, maxMsgs) : 0;
}

} // namespace nota
