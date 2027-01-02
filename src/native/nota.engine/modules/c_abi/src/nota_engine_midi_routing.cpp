// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// C ABI — MIDI routing (specs/115): main outputs and sends, MIDI sources and input lists,
// routing objects and their activity, sidechain keys, CV routes, External MIDI, project MIDI
// output roles, MIDI outputs and the test ports' outputs.

#include "nota/nota_engine.h"
#include "nota/engine/ModelTypes.h"
#include "nota/engine/MidiRouting.h"
#include "nota/engine/ModulationTypes.h"
#include "nota/io/midi/MidiTypes.h"
#include "nota_engine_internal.h"

#include <algorithm>
#include <cstdint>
#include <cstring>
#include <string>
#include <utility>
#include <vector>
#include <span>

namespace {

using nota::c_abi::ceng;
using nota::c_abi::eng;

// Copies s into out (NUL-terminated, truncated to cap) and returns its full length.
int32_t copyText(const std::string& s, char* out, int32_t cap) {
    if (out && cap > 0) {
        const size_t n = std::min(s.size(), static_cast<size_t>(cap - 1));
        std::memcpy(out, s.data(), n);
        out[n] = '\0';
    }
    return static_cast<int32_t>(s.size());
}

} // namespace

extern "C" {

// ---- Tracks ---------------------------------------------------------------------

NotaResult nota_track_set_send_connections(
    NotaEngine* e, int32_t track, const int32_t* returns, const float* levels, int32_t count) {
    if (!e || count < 0 || count > nota::engine::kMaxReturns || (count > 0 && (!returns || !levels)))
        return NOTA_ERR_INVALID_ARG;
    std::vector<std::pair<int32_t, float>> sends;
    sends.reserve(static_cast<size_t>(count));
    for (int32_t i = 0; i < count; ++i) sends.emplace_back(returns[i], levels[i]);
    return eng(e).midiRouting().setSendConnections(track, sends) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}

NotaMainOutputResult nota_track_set_main_output(NotaEngine* e, int32_t track, int32_t destination) {
    return e ? static_cast<NotaMainOutputResult>(eng(e).midiRouting().setMainOutput(track, destination))
             : NOTA_MAIN_OUTPUT_INVALID_SOURCE;
}
int32_t nota_track_main_output(const NotaEngine* e, int32_t track) {
    return e ? ceng(e).midiRouting().mainOutput(track) : -3;
}

NotaResult nota_track_set_midi_sources(NotaEngine* e, int32_t track, const int32_t* sources, int32_t count) {
    if (!e || count < 0 || count > 256 || (count > 0 && !sources)) return NOTA_ERR_INVALID_ARG;
    std::vector<int32_t> ids;
    if (count > 0) ids.assign(sources, sources + count);
    return eng(e).midiRouting().setMidiSources(track, ids) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_midi_source_count(const NotaEngine* e, int32_t track) {
    return e ? ceng(e).midiRouting().midiSourceCount(track) : 0;
}
int32_t nota_track_midi_source_at(const NotaEngine* e, int32_t track, int32_t index) {
    return e ? ceng(e).midiRouting().midiSourceAt(track, index) : -1;
}

NotaResult nota_track_set_midi_inputs(NotaEngine* e, int32_t trackId, int32_t all, uint16_t allChannels,
    const char* const* uids, const char* const* names, const uint16_t* masks, int32_t count) {
    if (!e || count < 0 || (count > 0 && (!uids || !masks))) return NOTA_ERR_INVALID_ARG;
    std::vector<nota::engine::MidiInputRouteSpec> routes;
    for (int32_t i = 0; i < count; ++i)
        if (uids[i]) routes.push_back({uids[i], names && names[i] ? names[i] : "", masks[i]});
    return eng(e).midiRouting().setMidiInputs(trackId, all != 0, allChannels, std::move(routes)) ? NOTA_OK
                                                                                                 : NOTA_ERR_INVALID_ARG;
}
int32_t nota_track_midi_input_count(const NotaEngine* e, int32_t trackId) {
    nota::engine::MidiInputListInfo list;
    if (!e || !ceng(e).midiRouting().midiInputs(trackId, list) || !list.instrument) return -2;
    return list.all ? -1 : static_cast<int32_t>(list.routes.size());
}
uint16_t nota_track_midi_input_all_channels(const NotaEngine* e, int32_t trackId) {
    nota::engine::MidiInputListInfo list;
    return e && ceng(e).midiRouting().midiInputs(trackId, list) ? list.allChannels : 0;
}
int32_t nota_track_midi_input_at(
    const NotaEngine* e, int32_t trackId, int32_t index, int32_t field, char* out, int32_t cap, uint16_t* mask) {
    nota::engine::MidiInputListInfo list;
    if (!e || !ceng(e).midiRouting().midiInputs(trackId, list) || list.all || index < 0 ||
        index >= static_cast<int32_t>(list.routes.size()))
        return -1;
    const auto& r = list.routes[static_cast<size_t>(index)];
    if (mask) *mask = r.channels;
    return copyText(field == 1 ? r.name : r.uid, out, cap);
}

// ---- Routing objects and activity -------------------------------------------------

uint64_t nota_routing_object_id(
    const NotaEngine* e, int32_t track, int32_t rack, int32_t chain, int32_t kind, int32_t slot) {
    return e ? ceng(e).midiRouting().objectId(track, rack, chain, kind, slot) : 0;
}

uint64_t nota_routing_midi_output_serial(const NotaEngine* e, int32_t track, uint64_t identity) {
    return e ? ceng(e).midiRouting().midiOutputSerial(track, identity) : 0;
}

void nota_routing_request_key_activity(NotaEngine* e) {
    if (e) eng(e).midiRouting().requestKeyActivity();
}

void nota_routing_key_activity(const NotaEngine* e, int32_t track, int32_t rack, int32_t chain, int32_t kind,
    int32_t slot, uint64_t identity, float* peak, uint64_t* midi) {
    if (!peak || !midi) return;
    *peak = 0;
    *midi = 0;
    if (e) ceng(e).midiRouting().keyActivity(track, rack, chain, kind, slot, identity, *peak, *midi);
}

void nota_routing_output_activity(const NotaEngine* e, int32_t track, int32_t rack, int32_t chain, int32_t kind,
    int32_t slot, uint64_t identity, float* peak, uint64_t* midi) {
    if (!peak || !midi) return;
    *peak = 0;
    *midi = 0;
    if (e) ceng(e).midiRouting().outputActivity(track, rack, chain, kind, slot, identity, *peak, *midi);
}

// ---- Sidechain keys ---------------------------------------------------------------

int32_t nota_routing_sidechain_kind(
    const NotaEngine* e, int32_t track, int32_t rack, int32_t chain, int32_t kind, int32_t slot) {
    return e ? ceng(e).midiRouting().sidechainKind(track, rack, chain, kind, slot) : 0;
}
int32_t nota_routing_set_sidechain(NotaEngine* e, int32_t track, int32_t rack, int32_t chain, int32_t kind,
    int32_t slot, int32_t source, int32_t part, int32_t pre, float gain, float mix) {
    return e ? eng(e).midiRouting().setSidechain(track, rack, chain, kind, slot, source, part, pre, gain, mix) : -1;
}
int32_t nota_routing_sidechain(const NotaEngine* e, int32_t track, int32_t rack, int32_t chain, int32_t kind,
    int32_t slot, int32_t* source, int32_t* part, int32_t* pre, float* gain, float* mix) {
    nota::engine::SidechainInfo info;
    if (!e || !ceng(e).midiRouting().sidechain(track, rack, chain, kind, slot, info)) return 0;
    if (source) *source = info.source;
    if (part) *part = info.part;
    if (pre) *pre = info.pre;
    if (gain) *gain = info.gain;
    if (mix) *mix = info.mix;
    return 1;
}

// ---- CV routes --------------------------------------------------------------------

static nota::engine::CvRouteSpec cvSpec(const NotaCvRoute& route) {
    return {route.source_kind, route.source_mod, route.source_device, route.source_chain, route.source_slot,
        route.source_param, route.target_kind, route.target_track, route.target_device, route.target_chain,
        route.target_slot, route.target_param, route.depth, route.mode};
}

int32_t nota_routing_set_cv(NotaEngine* e, int32_t owner, uint64_t id, const NotaCvRoute* route) {
    return e && route ? eng(e).midiRouting().setCv(owner, id, cvSpec(*route)) : -1;
}
NotaCvRouteStatus nota_routing_edit_cv(NotaEngine* e, int32_t owner, uint64_t id, const NotaCvRoute* route,
    const NotaCvEndpointIdentity* source, const NotaCvEndpointIdentity* target, const NotaCvRoute* expected) {
    if (!e || !route || !source || !target) return NOTA_CV_INVALID;
    const auto previous = expected ? cvSpec(*expected) : nota::engine::CvRouteSpec{};
    const auto status = eng(e).midiRouting().editCv(owner, id, cvSpec(*route), {source->track, source->object},
        {target->track, target->object}, expected ? &previous : nullptr);
    return static_cast<NotaCvRouteStatus>(status);
}
int32_t nota_routing_cv_info(const NotaEngine* e, int32_t owner, int32_t index, NotaCvRouteInfo* out) {
    nota::engine::CvRouteInfo info;
    if (!e || !out || !ceng(e).midiRouting().cvRoute(owner, index, info)) return 0;
    const auto& route = info.route;
    *out = {info.identity,
        {route.source_kind, route.source_mod, route.source_device, route.source_chain, route.source_slot,
            route.source_param, route.target_kind, route.target_track, route.target_device, route.target_chain,
            route.target_slot, route.target_param, route.depth, route.mode},
        info.base, info.number};
    return 1;
}
int32_t nota_routing_restore_cv(NotaEngine* e, int32_t owner, const NotaCvRoute* route, float base) {
    return e && route && eng(e).midiRouting().restoreCv(owner, cvSpec(*route), base) ? 1 : 0;
}
int32_t nota_routing_set_cv_live_settings(
    NotaEngine* e, int32_t owner, uint64_t id, const float* depth, const int32_t* mode) {
    return e && eng(e).midiRouting().setCvLiveSettings(owner, id, depth, mode) ? 1 : 0;
}
uint64_t nota_routing_cv_id(const NotaEngine* e, int32_t owner, int32_t index) {
    return e ? ceng(e).midiRouting().cvId(owner, index) : 0;
}
int32_t nota_routing_remove_cv(NotaEngine* e, int32_t owner, uint64_t id) {
    return e && eng(e).midiRouting().removeCv(owner, id) ? 1 : 0;
}
int32_t nota_routing_set_mod_input(NotaEngine* e, int32_t track, int32_t target, int32_t field, int32_t source) {
    return e && eng(e).midiRouting().setModInput(track, target, field, source) ? 1 : 0;
}

static NotaModulatorEndpoint modEndpoint(const nota::engine::ModulatorEndpoint& source) {
    return {source.identity, source.track_identity, source.track, source.id};
}

static NotaCvPortAddress cvPortAddress(const nota::engine::CvPortAddress& address) {
    return {{address.identity.track, address.identity.object}, address.track, address.rack, address.chain, address.slot,
        address.parameter, static_cast<int32_t>(address.kind)};
}

void nota_routing_cv_topology(const NotaEngine* e, NotaCvTopologyLink* links, int32_t link_capacity,
    NotaCvTopologyModulator* modulators, int32_t modulator_capacity, NotaCvTopologySize* size) {
    if (!size) return;
    *size = {};
    if (!e) return;
    const auto snapshot = ceng(e).midiRouting().cvTopology();
    *size = {static_cast<int32_t>(snapshot.links.size()), static_cast<int32_t>(snapshot.modulators.size())};
    if (link_capacity < size->links || modulator_capacity < size->modulators || (!links && size->links) ||
        (!modulators && size->modulators))
        return;
    for (const auto& link : snapshot.links)
        *links++ = {cvPortAddress(link.source), cvPortAddress(link.target), link.identity, link.index};
    for (const auto& mod : snapshot.modulators)
        *modulators++ = {
            modEndpoint(mod.endpoint), modEndpoint(mod.inputA), modEndpoint(mod.inputB), mod.kind, mod.inputs};
}

int32_t nota_routing_cv_parameter_ports(
    const NotaEngine* e, const NotaCvPortAddress* device, int32_t first, uint8_t* ports, int32_t capacity) {
    if (!e || !device || capacity < 0 || (!ports && capacity != 0)) return 0;
    const nota::engine::CvPortAddress address{{device->identity.track, device->identity.object}, device->track,
        device->rack, device->chain, device->slot, device->parameter,
        static_cast<nota::engine::CvObjectKind>(device->kind)};
    return ceng(e).midiRouting().cvParameterPorts(address, first, {ports, static_cast<size_t>(capacity)});
}

void nota_routing_mod_input(
    const NotaEngine* e, int32_t track, int32_t target, int32_t field, NotaModulatorEndpoint* out) {
    if (!out) return;
    const auto source = e ? ceng(e).midiRouting().modInput(track, target, field) : nota::engine::ModulatorEndpoint{};
    *out = modEndpoint(source);
}
NotaModulatorInputResult nota_routing_edit_mod_input(NotaEngine* e, int32_t track, const NotaModulatorInputEdit* edit) {
    if (!e || !edit) return NOTA_MOD_INPUT_INVALID;
    const auto endpoint = [](const NotaModulatorEndpoint& value) {
        return nota::engine::ModulatorEndpoint{value.identity, value.track_identity, value.track, value.id};
    };
    const nota::engine::ModulatorInputEdit spec{
        endpoint(edit->target), endpoint(edit->expected), endpoint(edit->source), edit->field};
    return static_cast<NotaModulatorInputResult>(eng(e).midiRouting().editModInput(track, spec));
}

// ---- External MIDI and output roles -------------------------------------------------

int32_t nota_engine_add_external_midi_track(NotaEngine* e) {
    return e ? eng(e).midiRouting().addExternalMidiTrack() : 0;
}
NotaResult nota_external_midi_set(
    NotaEngine* e, int32_t trackId, const char* uid, const char* name, const char* role, int32_t channel) {
    if (!e) return NOTA_ERR_INVALID_ARG;
    return eng(e).midiRouting().setExternalMidi(trackId, uid ? uid : "", channel, name ? name : "", role ? role : "")
               ? NOTA_OK
               : NOTA_ERR_INVALID_ARG;
}
int32_t nota_external_midi_text(const NotaEngine* e, int32_t trackId, int32_t field, char* out, int32_t cap) {
    nota::engine::ExternalMidiInfo info;
    if (!e || field < 0 || field > 2 || !ceng(e).midiRouting().externalMidi(trackId, info)) return -1;
    return copyText(field == 0 ? info.outputUid : field == 1 ? info.outputName : info.roleId, out, cap);
}
int32_t nota_external_midi_channel(const NotaEngine* e, int32_t trackId) {
    nota::engine::ExternalMidiInfo info;
    return e && ceng(e).midiRouting().externalMidi(trackId, info) ? info.channel : -1;
}
int32_t nota_external_midi_status(const NotaEngine* e, int32_t trackId) {
    return e ? ceng(e).midiRouting().externalMidiStatus(trackId) : -1;
}
uint32_t nota_external_midi_dropped(const NotaEngine* e, int32_t trackId) {
    return e ? ceng(e).midiRouting().externalMidiDropped(trackId) : 0;
}
NotaResult nota_midi_roles_set(NotaEngine* e, const char* const* ids, const char* const* names, const char* const* uids,
    const char* const* outNames, int32_t count) {
    if (!e || count < 0 || (count > 0 && (!ids || !names))) return NOTA_ERR_INVALID_ARG;
    std::vector<nota::engine::MidiOutputRoleSpec> roles;
    roles.reserve(static_cast<size_t>(count));
    for (int32_t i = 0; i < count; ++i) {
        if (!ids[i] || !*ids[i]) return NOTA_ERR_INVALID_ARG;
        roles.push_back({ids[i], names[i] ? names[i] : "", uids && uids[i] ? uids[i] : "",
            outNames && outNames[i] ? outNames[i] : ""});
    }
    return eng(e).midiRouting().setRoles(std::move(roles)) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_midi_role_count(const NotaEngine* e) {
    return e ? static_cast<int32_t>(ceng(e).midiRouting().roles().size()) : 0;
}
int32_t nota_midi_role_text(const NotaEngine* e, int32_t index, int32_t field, char* out, int32_t cap) {
    if (!e) return -1;
    const auto roles = ceng(e).midiRouting().roles();
    if (index < 0 || index >= static_cast<int32_t>(roles.size()) || field < 0 || field > 3) return -1;
    const auto& r = roles[static_cast<size_t>(index)];
    return copyText(field == 0 ? r.id : field == 1 ? r.name : field == 2 ? r.outputUid : r.outputName, out, cap);
}
NotaResult nota_midi_role_rebind(NotaEngine* e, const char* roleId, const char* uid, const char* name) {
    if (!e || !roleId) return NOTA_ERR_INVALID_ARG;
    return eng(e).midiRouting().rebindRole(roleId, uid ? uid : "", name ? name : "") ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}

// ---- MIDI outputs, source indices and test ports -------------------------------------

int32_t nota_engine_midi_index_selftest(int32_t n) {
    if (n < 0) return 1;
    std::vector<bool> seen(static_cast<size_t>(nota::io::midi::kMaxMidiSources), false);
    for (int32_t i = 0; i < n; ++i) {
        const int32_t s = nota::io::midi::midiSourceForPort(i);
        if (i < nota::io::midi::kMaxMidiSources) {
            if (s != i) return 2;                       // the first 16 keep their own index
            if (seen[static_cast<size_t>(s)]) return 3; // and never share one
            seen[static_cast<size_t>(s)] = true;
        } else if (s != -1) {
            return 4; // past the limit: no index (#1011)
        }
    }
    return 0;
}
int32_t nota_midi_output_count(NotaEngine* e) {
    if (!e) return 0;
    e->midiOutputsCache = eng(e).midiRouting().outputPorts();
    return static_cast<int32_t>(e->midiOutputsCache.size());
}
const char* nota_midi_output_uid(const NotaEngine* e, int32_t i) {
    if (!e || i < 0 || i >= static_cast<int32_t>(e->midiOutputsCache.size())) return nullptr;
    return e->midiOutputsCache[static_cast<size_t>(i)].uid.c_str();
}
const char* nota_midi_output_name(const NotaEngine* e, int32_t i) {
    if (!e || i < 0 || i >= static_cast<int32_t>(e->midiOutputsCache.size())) return nullptr;
    return e->midiOutputsCache[static_cast<size_t>(i)].name.c_str();
}

NotaResult nota_midi_test_port_remove(NotaEngine* e, const char* name) {
    if (!e || !name) return NOTA_ERR_INVALID_ARG;
    return eng(e).midiRouting().removeTestPort(name) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}
int32_t nota_midi_test_output_read(NotaEngine* e, const char* name, uint8_t* bytes, int32_t bytesCap, uint64_t* dueNs,
    int32_t* lens, int32_t maxMsgs) {
    return (e && name) ? eng(e).midiRouting().readTestOutput(name, bytes, bytesCap, dueNs, lens, maxMsgs) : 0;
}

} // extern "C"
