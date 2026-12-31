// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// Lv2Model — what the scan and host backends both need to read from a bundle: owned lilv nodes,
// port classification and the features Nota offers. Private to the two LV2 targets.

#pragma once

#include <lilv/lilv.h>
#include <lv2/atom/atom.h>
#include <lv2/buf-size/buf-size.h>
#include <lv2/core/lv2.h>
#include <lv2/midi/midi.h>
#include <lv2/options/options.h>
#include <lv2/state/state.h>
#include <lv2/time/time.h>
#include <lv2/urid/urid.h>
#include <lv2/worker/worker.h>

#include <algorithm>
#include <cstdint>
#include <memory>
#include <string>
#include <string_view>
#include <vector>

namespace nota::lv2model {

inline constexpr std::string_view kIdentifierPrefix = "LV2:";

struct WorldDeleter {
    void operator()(LilvWorld* w) const noexcept { lilv_world_free(w); }
};
struct NodeDeleter {
    void operator()(LilvNode* n) const noexcept { lilv_node_free(n); }
};
struct NodesDeleter {
    void operator()(LilvNodes* n) const noexcept { lilv_nodes_free(n); }
};
using World = std::unique_ptr<LilvWorld, WorldDeleter>;
using Node = std::unique_ptr<LilvNode, NodeDeleter>;
using Nodes = std::unique_ptr<LilvNodes, NodesDeleter>;

inline Node uri(LilvWorld* world, const char* text) {
    return Node(lilv_new_uri(world, text));
}

/// A world holding only the given bundle (an absolute directory path).
inline World loadBundle(const std::string& directory) {
    World world(lilv_world_new());
    if (!world) return world;
    std::string path = directory;
    if (path.empty() || (path.back() != '/' && path.back() != '\\')) path += '/';
    const Node bundle(lilv_new_file_uri(world.get(), nullptr, path.c_str()));
    if (!bundle) return {};
    lilv_world_load_bundle(world.get(), bundle.get());
    return world;
}

enum class PortKind : uint8_t { AudioIn, AudioOut, ControlIn, ControlOut, AtomIn, AtomOut, Cv, Unused };

struct Port {
    PortKind kind = PortKind::Unused;
    bool midi = false;     // atom port that carries MIDI
    bool position = false; // atom port that accepts time:Position
};

struct Ports {
    std::vector<Port> list;
    uint32_t audioIns = 0;
    uint32_t audioOuts = 0;
    bool midiIn = false;
};

/// False when a port of an unknown type cannot be left unconnected.
inline bool readPorts(LilvWorld* world, const LilvPlugin* plugin, Ports& out) {
    const Node input = uri(world, LV2_CORE__InputPort);
    const Node output = uri(world, LV2_CORE__OutputPort);
    const Node audio = uri(world, LV2_CORE__AudioPort);
    const Node control = uri(world, LV2_CORE__ControlPort);
    const Node cv = uri(world, LV2_CORE__CVPort);
    const Node atom = uri(world, LV2_ATOM__AtomPort);
    const Node midi = uri(world, LV2_MIDI__MidiEvent);
    const Node position = uri(world, LV2_TIME__Position);
    const Node optional = uri(world, LV2_CORE__connectionOptional);
    const uint32_t count = lilv_plugin_get_num_ports(plugin);
    if (count > 4096) return false;
    out = {};
    out.list.resize(count);
    for (uint32_t i = 0; i < count; ++i) {
        const LilvPort* port = lilv_plugin_get_port_by_index(plugin, i);
        const bool in = lilv_port_is_a(plugin, port, input.get());
        if (!in && !lilv_port_is_a(plugin, port, output.get())) return false;
        Port& p = out.list[i];
        if (lilv_port_is_a(plugin, port, audio.get())) {
            p.kind = in ? PortKind::AudioIn : PortKind::AudioOut;
            ++(in ? out.audioIns : out.audioOuts);
        } else if (lilv_port_is_a(plugin, port, control.get())) {
            p.kind = in ? PortKind::ControlIn : PortKind::ControlOut;
        } else if (lilv_port_is_a(plugin, port, atom.get())) {
            p.kind = in ? PortKind::AtomIn : PortKind::AtomOut;
            p.midi = lilv_port_supports_event(plugin, port, midi.get());
            p.position = lilv_port_supports_event(plugin, port, position.get());
            out.midiIn |= in && p.midi;
        } else if (lilv_port_is_a(plugin, port, cv.get())) {
            p.kind = PortKind::Cv;
        } else if (!lilv_port_has_property(plugin, port, optional.get())) {
            return false;
        }
    }
    return true;
}

inline bool featureSupported(std::string_view feature) {
    static constexpr std::string_view known[] = {LV2_URID__map, LV2_URID__unmap, LV2_OPTIONS__options,
        LV2_BUF_SIZE__boundedBlockLength, LV2_WORKER__schedule, LV2_STATE__loadDefaultState,
        LV2_STATE__threadSafeRestore, LV2_CORE__isLive, LV2_CORE__inPlaceBroken};
    return std::find(std::begin(known), std::end(known), feature) != std::end(known);
}

inline bool requiredFeaturesSupported(const LilvPlugin* plugin) {
    const Nodes required(lilv_plugin_get_required_features(plugin));
    LILV_FOREACH(nodes, i, required.get()) {
        const char* text = lilv_node_as_uri(lilv_nodes_get(required.get(), i));
        if (!text || !featureSupported(text)) return false;
    }
    return true;
}

inline bool hasType(LilvWorld* world, const LilvPlugin* plugin, const char* type) {
    const Node predicate = uri(world, "http://www.w3.org/1999/02/22-rdf-syntax-ns#type");
    const Node object = uri(world, type);
    return lilv_world_ask(world, lilv_plugin_get_uri(plugin), predicate.get(), object.get());
}

/// Nota hosts mono/stereo main buses; an effect needs an input, an instrument needs notes.
inline bool hostable(LilvWorld* world, const LilvPlugin* plugin, Ports& ports, bool& instrument) {
    if (!lilv_plugin_verify(plugin) || !requiredFeaturesSupported(plugin) || !readPorts(world, plugin, ports))
        return false;
    instrument = hasType(world, plugin, LV2_CORE__InstrumentPlugin) || (ports.midiIn && ports.audioIns == 0);
    if (!ports.audioOuts || ports.audioOuts > 64 || ports.audioIns > 64) return false;
    return instrument ? ports.midiIn : ports.audioIns > 0;
}

} // namespace nota::lv2model
