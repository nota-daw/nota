// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Lv2Probe — a gain effect, a gate "synth" and a native UI that expose what the host delivered.

#include "Lv2ProbeUi.h"

#include <lv2/atom/util.h>
#include <lv2/core/lv2.h>
#include <lv2/midi/midi.h>
#include <lv2/state/state.h>
#include <lv2/time/time.h>
#include <lv2/ui/ui.h>
#include <lv2/urid/urid.h>
#include <lv2/worker/worker.h>

#include <cstdint>
#include <cstring>

namespace {

struct Probe {
    bool synth = false;
    void* ports[12] = {};
    LV2_URID_Map* map = nullptr;
    const LV2_Worker_Schedule* schedule = nullptr;
    LV2_URID position = 0, tempo = 0, atomFloat = 0, atomObject = 0, midiEvent = 0, stored = 0, ping = 0, pinged = 0,
             heardCutoff = 0, heardTempo = 0, factoryKey = 0;
    float bpm = 0.0f, worked = 0.0f, restored = 0.0f, cutoff = 0.0f, factory = 0.0f;
    uint32_t pings = 0; // one bit per atom port the editor reached
    bool scheduled = false;
    int held = 0;
};

LV2_Handle instantiate(const LV2_Descriptor* d, double, const char*, const LV2_Feature* const* features) {
    auto* p = new Probe();
    p->synth = std::strcmp(d->URI, "urn:nota:probe:synth") == 0;
    for (auto f = features; *f; ++f) {
        if (!std::strcmp((*f)->URI, LV2_URID__map)) p->map = static_cast<LV2_URID_Map*>((*f)->data);
        if (!std::strcmp((*f)->URI, LV2_WORKER__schedule))
            p->schedule = static_cast<const LV2_Worker_Schedule*>((*f)->data);
    }
    const auto id = [p](const char* uri) { return p->map->map(p->map->handle, uri); };
    p->position = id(LV2_TIME__Position);
    p->tempo = id(LV2_TIME__beatsPerMinute);
    p->atomFloat = id("http://lv2plug.in/ns/ext/atom#Float");
    p->atomObject = id("http://lv2plug.in/ns/ext/atom#Object");
    p->midiEvent = id(LV2_MIDI__MidiEvent);
    p->stored = id("urn:nota:probe#stored");
    p->ping = id("urn:nota:probe#ping");
    p->pinged = id("urn:nota:probe#pinged");
    p->heardCutoff = id("urn:nota:probe#cutoff");
    p->heardTempo = id("urn:nota:probe#tempo");
    p->factoryKey = id("urn:nota:probe#factory");
    return p;
}

void connect(LV2_Handle h, uint32_t port, void* data) {
    if (port < 12) static_cast<Probe*>(h)->ports[port] = data;
}

void run(LV2_Handle h, uint32_t frames) {
    auto& p = *static_cast<Probe*>(h);
    if (p.synth) {
        const auto* seq = static_cast<const LV2_Atom_Sequence*>(p.ports[0]);
        auto* out = static_cast<float*>(p.ports[1]);
        uint32_t at = 0;
        const auto fill = [&](uint32_t end) {
            for (; at < end && at < frames; ++at) out[at] = p.held > 0 ? 0.5f : 0.0f;
        };
        LV2_ATOM_SEQUENCE_FOREACH(seq, ev) {
            if (ev->body.type != p.midiEvent) continue;
            fill(static_cast<uint32_t>(ev->time.frames));
            const auto* m = reinterpret_cast<const uint8_t*>(ev + 1);
            if ((m[0] & 0xf0) == 0x90 && m[2]) ++p.held;
            else if ((m[0] & 0xf0) == 0x80 || (m[0] & 0xf0) == 0x90)
                p.held = p.held > 0 ? p.held - 1 : 0;
            else if ((m[0] & 0xf0) == 0xb0 && m[1] == 123)
                p.held = 0;
        }
        fill(frames);
        return;
    }
    const auto* seq = static_cast<const LV2_Atom_Sequence*>(p.ports[4]);
    LV2_ATOM_SEQUENCE_FOREACH(seq, ev) {
        if (ev->body.type == p.ping) p.pings |= 1u;
        if (ev->body.type != p.atomObject) continue;
        const auto* object = reinterpret_cast<const LV2_Atom_Object*>(&ev->body);
        if (object->body.otype != p.position) continue;
        const LV2_Atom* tempo = nullptr;
        lv2_atom_object_get(object, p.tempo, &tempo, 0);
        if (tempo && tempo->type == p.atomFloat) p.bpm = reinterpret_cast<const LV2_Atom_Float*>(tempo)->body;
    }
    const auto* extra = static_cast<const LV2_Atom_Sequence*>(p.ports[11]);
    LV2_ATOM_SEQUENCE_FOREACH(extra, ev)
    if (ev->body.type == p.ping) p.pings |= 2u;
    p.cutoff = *static_cast<const float*>(p.ports[8]);
    if (!p.scheduled) {
        const float job = 42.0f;
        p.scheduled = p.schedule->schedule_work(p.schedule->handle, sizeof job, &job) == LV2_WORKER_SUCCESS;
    }
    const float gain = *static_cast<const float*>(p.ports[2]);
    const auto* in = static_cast<const float*>(p.ports[0]);
    auto* out = static_cast<float*>(p.ports[1]);
    for (uint32_t i = 0; i < frames; ++i) out[i] = in[i] * gain;
    *static_cast<float*>(p.ports[3]) = 16.0f;
    *static_cast<float*>(p.ports[5]) = p.bpm;
    *static_cast<float*>(p.ports[6]) = p.worked;
    *static_cast<float*>(p.ports[7]) = p.restored;
}

void cleanup(LV2_Handle h) {
    delete static_cast<Probe*>(h);
}

LV2_Worker_Status work(LV2_Handle, LV2_Worker_Respond_Function respond, LV2_Worker_Respond_Handle handle, uint32_t size,
    const void* data) {
    return respond(handle, size, data);
}

LV2_Worker_Status workResponse(LV2_Handle h, uint32_t size, const void* data) {
    if (size == sizeof(float)) std::memcpy(&static_cast<Probe*>(h)->worked, data, size);
    return LV2_WORKER_SUCCESS;
}

// Stores a property only the state interface can carry: the value the worker delivered.
LV2_State_Status save(
    LV2_Handle h, LV2_State_Store_Function store, LV2_State_Handle handle, uint32_t, const LV2_Feature* const*) {
    auto& p = *static_cast<Probe*>(h);
    const auto flags = LV2_STATE_IS_POD | LV2_STATE_IS_PORTABLE;
    const float pinged = p.pings == 3u ? 77.0f : 0.0f;
    store(handle, p.pinged, &pinged, sizeof pinged, p.atomFloat, flags);
    store(handle, p.factoryKey, &p.factory, sizeof p.factory, p.atomFloat, flags);
    store(handle, p.heardTempo, &p.bpm, sizeof p.bpm, p.atomFloat, flags);
    store(handle, p.heardCutoff, &p.cutoff, sizeof p.cutoff, p.atomFloat, flags);
    return store(handle, p.stored, &p.worked, sizeof p.worked, p.atomFloat, flags);
}

LV2_State_Status restore(
    LV2_Handle h, LV2_State_Retrieve_Function retrieve, LV2_State_Handle handle, uint32_t, const LV2_Feature* const*) {
    auto& p = *static_cast<Probe*>(h);
    size_t size = 0;
    uint32_t type = 0, flags = 0;
    const void* value = retrieve(handle, p.stored, &size, &type, &flags);
    if (value && size == sizeof(float) && type == p.atomFloat) std::memcpy(&p.restored, value, size);
    value = retrieve(handle, p.factoryKey, &size, &type, &flags);
    if (value && size == sizeof(float) && type == p.atomFloat) std::memcpy(&p.factory, value, size);
    return LV2_STATE_SUCCESS;
}

const void* extensionData(const char* uri) {
    static const LV2_Worker_Interface worker{work, workResponse, nullptr};
    static const LV2_State_Interface state{save, restore};
    if (!std::strcmp(uri, LV2_WORKER__interface)) return &worker;
    if (!std::strcmp(uri, LV2_STATE__interface)) return &state;
    return nullptr;
}

LV2UI_Handle uiInstantiate(const LV2UI_Descriptor*, const char*, const char*, LV2UI_Write_Function write,
    LV2UI_Controller controller, LV2UI_Widget* widget, const LV2_Feature* const* features) {
    void* parent = nullptr;
    void* dsp = nullptr; // required, as JUCE-built editors require it
    for (auto f = features; *f; ++f)
        if (!std::strcmp((*f)->URI, LV2_UI__parent)) parent = (*f)->data;
    for (auto f = features; *f; ++f)
        if (!std::strcmp((*f)->URI, "http://lv2plug.in/ns/ext/instance-access")) dsp = (*f)->data;
    if (!dsp || static_cast<const Probe*>(dsp)->synth) return nullptr;
    void* view = parent ? probeUiCreate(parent) : nullptr;
    if (!view) return nullptr;
    *widget = view;
    // A user gesture for the host to pick up: set Gain to 1.5.
    const float gain = 1.5f;
    write(controller, 2, sizeof gain, 0, &gain);
    // Two atoms, the higher port first.
    for (auto f = features; *f; ++f) {
        if (std::strcmp((*f)->URI, LV2_URID__map) != 0) continue;
        auto* map = static_cast<LV2_URID_Map*>((*f)->data);
        const LV2_Atom ping{0, map->map(map->handle, "urn:nota:probe#ping")};
        const LV2_URID transfer = map->map(map->handle, LV2_ATOM__eventTransfer);
        write(controller, 11, sizeof ping, transfer, &ping);
        write(controller, 4, sizeof ping, transfer, &ping);
    }
    return view;
}

void uiCleanup(LV2UI_Handle h) {
    probeUiDestroy(h);
}

} // namespace

LV2_SYMBOL_EXPORT const LV2_Descriptor* lv2_descriptor(uint32_t index) {
    static const LV2_Descriptor gain{
        "urn:nota:probe:gain", instantiate, connect, nullptr, run, nullptr, cleanup, extensionData};
    static const LV2_Descriptor synth{
        "urn:nota:probe:synth", instantiate, connect, nullptr, run, nullptr, cleanup, nullptr};
    return index == 0 ? &gain : index == 1 ? &synth : nullptr;
}

LV2_SYMBOL_EXPORT const LV2UI_Descriptor* lv2ui_descriptor(uint32_t index) {
    static const LV2UI_Descriptor ui{"urn:nota:probe:ui", uiInstantiate, uiCleanup, nullptr, nullptr};
    return index == 0 ? &ui : nullptr;
}
