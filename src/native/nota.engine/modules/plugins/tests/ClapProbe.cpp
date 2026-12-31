// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include <clap/clap.h>

#include <array>
#include <atomic>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <memory>

namespace {
constexpr const char* synth[] = {CLAP_PLUGIN_FEATURE_INSTRUMENT, nullptr};
constexpr const char* effect[] = {CLAP_PLUGIN_FEATURE_AUDIO_EFFECT, nullptr};
constexpr clap_plugin_descriptor_t products[] = {
    {CLAP_VERSION, "org.nota.probe.synth", "Nota CLAP Synth", "Nota", "", "", "", "1", "", synth},
    {CLAP_VERSION, "org.nota.probe.gain", "Nota CLAP Gain", "Nota", "", "", "", "1", "", effect}};
constexpr clap_plugin_descriptor_t unicodeProduct{
    CLAP_VERSION, "org.nota.probe.caf\xc3\xa9+fx/1", "Nota CLAP Caf\xc3\xa9", "Nota", "", "", "", "1", "", effect};

enum class ProbeMode { Standard, SingleProduct, UnicodeId, NoState };
ProbeMode g_mode = ProbeMode::Standard;

struct Probe {
    clap_plugin_t api{};
    const clap_host_t* host{};
    bool instrument{}, on{}, active{}, started{}, offline{};
    bool editorCreated = false;
    bool noState = false;
    bool reorderParams = false;
    bool hideSteps = false;
    bool extraParam = false;
    bool dontRecordNext = false;
    std::atomic<bool> editRequested{false};
    std::atomic<double> gain{1};
    std::atomic<double> steps{1};
    std::atomic<double> extra{0};
    uint32_t delay{}, cursor{}, tailFrames{};
    uint32_t renderCalls{};
    std::array<std::array<float, 113>, 2> ring{};
};

using P = const clap_plugin_t*;
Probe& self(P p) {
    return *static_cast<Probe*>(p->plugin_data);
}

void apply(Probe& s, const clap_event_header_t* e) {
    if (e->type == CLAP_EVENT_PARAM_VALUE) {
        const auto* pv = reinterpret_cast<const clap_event_param_value_t*>(e);
        if (pv->param_id == 123456) {
            s.gain = pv->value;
            if (!s.instrument && s.active && (s.gain > 1.5) != (s.delay == 113)) s.host->request_restart(s.host);
        } else if (pv->param_id == 234567) {
            s.steps = pv->value;
            const auto* controls =
                static_cast<const clap_host_params_t*>(s.host->get_extension(s.host, CLAP_EXT_PARAMS));
            const auto* tailHost = static_cast<const clap_host_tail_t*>(s.host->get_extension(s.host, CLAP_EXT_TAIL));
            if (pv->value >= 2.5 && !s.hideSteps) {
                s.hideSteps = true;
                if (controls && controls->rescan) controls->rescan(s.host, CLAP_PARAM_RESCAN_ALL);
            } else if (pv->value >= 1.5 && pv->value < 2.5 && !s.reorderParams) {
                s.reorderParams = true;
                s.extraParam = true;
                s.tailFrames = 4800;
                if (tailHost && tailHost->changed) tailHost->changed(s.host);
                if (controls && controls->rescan) controls->rescan(s.host, CLAP_PARAM_RESCAN_ALL);
            }
        } else if (pv->param_id == 567890) {
            s.extra = pv->value;
        }
    }
    if (e->type == CLAP_EVENT_NOTE_ON || e->type == CLAP_EVENT_NOTE_OFF) s.on = e->type == CLAP_EVENT_NOTE_ON;
}

const clap_plugin_audio_ports_t audio = {[](P p, bool in) -> uint32_t { return in && self(p).instrument ? 0u : 1u; },
    [](P, uint32_t i, bool, clap_audio_port_info_t* info) {
        *info = {};
        info->id = 0;
        info->flags = CLAP_AUDIO_PORT_IS_MAIN;
        info->channel_count = 2;
        info->port_type = CLAP_PORT_STEREO;
        return i == 0;
    }};
const clap_plugin_note_ports_t notes = {[](P p, bool in) -> uint32_t { return in && self(p).instrument ? 1u : 0u; },
    [](P, uint32_t i, bool, clap_note_port_info_t* info) {
        *info = {};
        info->supported_dialects = info->preferred_dialect = CLAP_NOTE_DIALECT_CLAP;
        return i == 0;
    }};
const clap_plugin_params_t params = {
    [](P p) -> uint32_t { return (self(p).hideSteps ? 3u : 4u) + (self(p).extraParam ? 1u : 0u); },
    [](P p, uint32_t i, clap_param_info_t* out) {
        const auto& probe = self(p);
        *out = {};
        const uint32_t gainSlot = (!probe.hideSteps && probe.reorderParams) ? 1u : 0u;
        const uint32_t stepsSlot = probe.reorderParams ? 0u : 1u;
        if (i == gainSlot) {
            out->id = 123456;
            out->max_value = 2;
            out->default_value = 1;
            out->flags = CLAP_PARAM_IS_AUTOMATABLE;
            std::snprintf(out->name, sizeof out->name, "Gain");
            return true;
        }
        if (!probe.hideSteps && i == stepsSlot) {
            out->id = 234567;
            out->min_value = 0;
            out->max_value = 3;
            out->default_value = 1;
            out->flags = CLAP_PARAM_IS_AUTOMATABLE | CLAP_PARAM_IS_STEPPED;
            std::snprintf(out->name, sizeof out->name, "Steps");
            return true;
        }
        const uint32_t extra = probe.hideSteps ? i - 1u : i - 2u;
        if (extra == 0) {
            out->id = 345678;
            out->max_value = 1;
            out->default_value = 0;
            out->flags = CLAP_PARAM_IS_READONLY;
            std::snprintf(out->name, sizeof out->name, "ReadOnly");
            return true;
        }
        if (extra == 1) {
            out->id = 456789;
            out->max_value = 1;
            out->default_value = 0;
            out->flags = CLAP_PARAM_IS_HIDDEN | CLAP_PARAM_IS_AUTOMATABLE;
            std::snprintf(out->name, sizeof out->name, "Hidden");
            return true;
        }
        if (probe.extraParam && extra == 2) {
            out->id = 567890;
            out->max_value = 1;
            out->default_value = 0;
            out->flags = CLAP_PARAM_IS_AUTOMATABLE;
            std::snprintf(out->name, sizeof out->name, "Extra");
            return true;
        }
        return false;
    },
    [](P p, clap_id id, double* v) {
        if (id == 123456) {
            *v = self(p).gain.load();
            return true;
        }
        if (id == 234567 && !self(p).hideSteps) {
            *v = self(p).steps.load();
            return true;
        }
        if (id == 567890 && self(p).extraParam) {
            *v = self(p).extra.load();
            return true;
        }
        return false;
    },
    [](P p, clap_id id, double v, char* out, uint32_t size) {
        if (id == 123456 && self(p).offline) return std::snprintf(out, size, "%.3f offline", v) > 0;
        return std::snprintf(out, size, "%.3f", v) > 0;
    },
    [](P, clap_id, const char*, double*) { return false; },
    [](P p, const clap_input_events_t* in, const clap_output_events_t* out) {
        auto& probe = self(p);
        for (uint32_t i = 0; i < in->size(in); i++) apply(probe, in->get(in, i));
        if (!probe.editRequested.exchange(false)) return;

        // A stopped edit must still be flushed in the audio role while active.
        const auto* threads =
            static_cast<const clap_host_thread_check_t*>(probe.host->get_extension(probe.host, CLAP_EXT_THREAD_CHECK));
        if (!threads || !threads->is_audio_thread(probe.host)) return;

        const uint32_t flags = probe.dontRecordNext ? CLAP_EVENT_DONT_RECORD : 0u;
        probe.dontRecordNext = false;
        clap_event_param_gesture_t gesture{
            {sizeof gesture, 0, CLAP_CORE_EVENT_SPACE_ID, CLAP_EVENT_PARAM_GESTURE_BEGIN, flags}, 123456};
        const clap_event_param_value_t value{{sizeof value, 0, CLAP_CORE_EVENT_SPACE_ID, CLAP_EVENT_PARAM_VALUE, flags},
            123456, nullptr, -1, -1, -1, -1, 1.5};
        out->try_push(out, &gesture.header);
        probe.gain = value.value;
        out->try_push(out, &value.header);
        gesture.header.type = CLAP_EVENT_PARAM_GESTURE_END;
        out->try_push(out, &gesture.header);
    }};

const clap_plugin_state_t state = {
    [](P p, const clap_ostream_t* out) {
        if (!self(p).instrument && self(p).gain.load() == 0.0 && self(p).steps.load() >= 0.5) return false;
        double g = self(p).gain.load();
        double st = self(p).steps.load();
        // Write in two chunks to exercise multi-call stream handling.
        return out->write(out, &g, sizeof g) == sizeof g && out->write(out, &st, sizeof st) == sizeof st;
    },
    [](P p, const clap_istream_t* in) {
        double g{}, st{1.0};
        if (in->read(in, &g, sizeof g) != sizeof g) return false;
        const auto second = in->read(in, &st, sizeof st);
        if (second != sizeof st && second != 0) return false;
        self(p).gain = g;
        self(p).steps = st;
        return true;
    }};
const clap_plugin_latency_t latency = {[](P p) { return self(p).delay; }};
const clap_plugin_tail_t tailExt = {[](P p) { return self(p).tailFrames; }};
const clap_plugin_render_t renderExt = {[](P) { return false; },
    [](P p, clap_plugin_render_mode mode) {
        self(p).offline = mode == CLAP_RENDER_OFFLINE;
        return true;
    }};

const clap_plugin_gui_t gui = [] {
    clap_plugin_gui_t api{};
    api.is_api_supported = [](P, const char*, bool floating) { return floating; };
    api.create = [](P plugin, const char*, bool floating) {
        auto& probe = self(plugin);
        if (!floating || probe.editorCreated) return false;
        probe.editorCreated = true;
        return true;
    };
    api.show = [](P plugin) {
        auto& probe = self(plugin);
        if (!probe.editorCreated) return false;
        probe.dontRecordNext = probe.steps.load() < 0.5;
        probe.host->request_callback(probe.host);
        return true;
    };
    api.hide = [](P plugin) { return self(plugin).editorCreated; };
    api.destroy = [](P plugin) { self(plugin).editorCreated = false; };
    return api;
}();

const void* extension(P plugin, const char* id) {
    if (self(plugin).instrument && !std::strcmp(id, CLAP_EXT_GUI)) return &gui;
    if (!std::strcmp(id, CLAP_EXT_AUDIO_PORTS)) return &audio;
    if (!std::strcmp(id, CLAP_EXT_NOTE_PORTS)) return &notes;
    if (!std::strcmp(id, CLAP_EXT_PARAMS)) return &params;
    if (!self(plugin).noState && !std::strcmp(id, CLAP_EXT_STATE)) return &state;
    if (!std::strcmp(id, CLAP_EXT_LATENCY)) return &latency;
    if (!std::strcmp(id, CLAP_EXT_TAIL)) return &tailExt;
    if (!std::strcmp(id, CLAP_EXT_RENDER)) return &renderExt;
    return nullptr;
}

void onMainThread(P plugin) {
    auto& probe = self(plugin);
    if (!probe.editorCreated) return;
    const auto* controls =
        static_cast<const clap_host_params_t*>(probe.host->get_extension(probe.host, CLAP_EXT_PARAMS));
    if (!controls) return;
    probe.editRequested = true;
    controls->request_flush(probe.host);
}

clap_process_status render(P p, const clap_process_t* block) {
    auto& s = self(p);
    if (!s.started || !s.active || !block->frames_count) return CLAP_PROCESS_ERROR;
    ++s.renderCalls;
    if (s.instrument && block->transport && (block->transport->flags & CLAP_TRANSPORT_IS_PLAYING)) s.on = true;
    const auto* in = block->in_events;
    uint32_t pos = 0;
    for (uint32_t i = 0; i < block->frames_count; i++) {
        while (pos < in->size(in) && in->get(in, pos)->time == i) apply(s, in->get(in, pos++));
        if (!s.instrument && s.gain.load() == 0.0 && s.steps.load() < 0.5) return CLAP_PROCESS_ERROR;
        for (uint32_t c = 0; c < 2; c++) {
            const float x = (s.instrument ? (s.on ? 0.25f : 0.0f) : block->audio_inputs[0].data32[c][i]) *
                            static_cast<float>(s.gain.load());
            block->audio_outputs[0].data32[c][i] = s.delay ? s.ring[c][s.cursor] : x;
            s.ring[c][s.cursor] = x;
        }
        if (++s.cursor >= s.delay) s.cursor = 0;
    }
    if (s.instrument && !s.on && s.steps.load() < 0.5) return CLAP_PROCESS_SLEEP;
    return CLAP_PROCESS_CONTINUE;
}

const clap_plugin_descriptor_t* descriptorAt(uint32_t i) {
    if (g_mode == ProbeMode::SingleProduct) return i == 0 ? &products[0] : nullptr;
    if (g_mode == ProbeMode::UnicodeId) return i == 0 ? &unicodeProduct : nullptr;
    return i < 2 ? &products[i] : nullptr;
}

uint32_t descriptorCount() {
    return (g_mode == ProbeMode::SingleProduct || g_mode == ProbeMode::UnicodeId) ? 1u : 2u;
}

P create(const clap_plugin_factory_t*, const clap_host_t* host, const char* id) {
    for (uint32_t i = 0; i < descriptorCount(); ++i) {
        const auto* d = descriptorAt(i);
        if (!std::strcmp(id, d->id)) {
            auto s = std::make_unique<Probe>();
            s->host = host;
            s->instrument = d == &products[0];
            s->noState = g_mode == ProbeMode::NoState;
            s->api = {d, s.get(), [](P) { return true; }, [](P p) { const std::unique_ptr<Probe> owner(&self(p)); },
                [](P p, double, uint32_t, uint32_t) {
                    auto& a = self(p);
                    if (a.active) return false;
                    a.active = true;
                    a.cursor = 0;
                    a.ring = {};
                    a.delay = a.instrument ? 0u : (a.gain > 1.5 ? 113u : 17u);
                    return true;
                },
                [](P p) { self(p).active = false; },
                [](P p) {
                    self(p).started = true;
                    return self(p).active;
                },
                [](P p) { self(p).started = false; },
                [](P p) {
                    self(p).on = false;
                    self(p).ring = {};
                },
                render, extension, onMainThread};
            return &s.release()->api;
        }
    }
    return nullptr;
}

const clap_plugin_factory_t factory = {[](const clap_plugin_factory_t*) { return descriptorCount(); },
    [](const clap_plugin_factory_t*, uint32_t i) -> const clap_plugin_descriptor_t* { return descriptorAt(i); },
    create};

} // namespace

extern "C" CLAP_EXPORT const clap_plugin_entry_t clap_entry = {CLAP_VERSION,
    [](const char* path) {
        if (std::strstr(path, "nota-worker-crash.clap")) std::_Exit(42);
        if (std::strstr(path, "nota-single-product.clap")) g_mode = ProbeMode::SingleProduct;
        else if (std::strstr(path, "nota-unicode-id.clap"))
            g_mode = ProbeMode::UnicodeId;
        else if (std::strstr(path, "nota-no-state.clap"))
            g_mode = ProbeMode::NoState;
        else
            g_mode = ProbeMode::Standard;
        return true;
    },
    []() {},
    [](const char* id) -> const void* { return std::strcmp(id, CLAP_PLUGIN_FACTORY_ID) == 0 ? &factory : nullptr; }};
