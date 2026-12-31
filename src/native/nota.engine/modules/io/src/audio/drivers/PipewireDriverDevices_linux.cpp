// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "audio/drivers/PipewireDriverDevices_linux.h"

#include "audio/drivers/PipewireDriverApi_linux.h"

#if defined(__linux__)

#pragma GCC diagnostic push // C99 extensions / C idioms used by the PipeWire & SPA headers
#pragma GCC diagnostic ignored "-Wpedantic"
#pragma GCC diagnostic ignored "-Wold-style-cast"
#include <spa/param/audio/format-utils.h>
#include <spa/pod/iter.h>
#include <pipewire/pipewire.h>
#include <pipewire/extensions/metadata.h>
#pragma GCC diagnostic pop

#include <cstddef>
#include <cstring>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

namespace nota::io::audio::detail {
namespace {

// Owns the short-lived core connection used by registry queries. Derived contexts
// remove their hooks before this destructor releases the corresponding objects.
struct OneShotCore {
    const PipewireApi* api = nullptr;
    pw_main_loop* loop = nullptr;
    pw_context* context = nullptr;
    pw_core* core = nullptr;
    pw_registry* registry = nullptr;
    int pending = 0;
    spa_hook coreHook{};

    explicit OneShotCore(const PipewireApi* api_) : api(api_) {
        loop = api->mainLoopNew(nullptr);
        if (!loop) return;
        context = api->contextNew(api->mainLoopGetLoop(loop), nullptr, 0);
        core = context ? api->contextConnect(context, nullptr, 0) : nullptr;
        if (core) registry = pw_core_get_registry(core, PW_VERSION_REGISTRY, 0);
    }

    OneShotCore(const OneShotCore&) = delete;
    OneShotCore& operator=(const OneShotCore&) = delete;

    ~OneShotCore() {
        if (registry) api->proxyDestroy(reinterpret_cast<pw_proxy*>(registry));
        if (core) api->coreDisconnect(core);
        if (context) api->contextDestroy(context);
        if (loop) api->mainLoopDestroy(loop);
    }

    bool valid() const { return registry != nullptr; }

    void run() {
        pending = pw_core_sync(core, PW_ID_CORE, 0);
        api->mainLoopRun(loop);
    }
};

void onCoreDone(void* data, uint32_t id, int seq) {
    auto* ctx = static_cast<OneShotCore*>(data);
    if (id == PW_ID_CORE && seq == ctx->pending) ctx->api->mainLoopQuit(ctx->loop);
}

constexpr pw_core_events kCoreEvents = {
    .version = PW_VERSION_CORE_EVENTS,
    .info = nullptr,
    .done = onCoreDone,
    .ping = nullptr,
    .error = nullptr,
    .remove_id = nullptr,
    .bound_id = nullptr,
    .add_mem = nullptr,
    .remove_mem = nullptr,
    .bound_props = nullptr,
};

// ---------------------------------------------------------------------------
// Device enumeration: registry globals filtered on media.class, synchronised
// through a one-shot pw_main_loop (registry events, then core done).
// ---------------------------------------------------------------------------
struct EnumContext : OneShotCore {
    using OneShotCore::OneShotCore;

    ~EnumContext() {
        if (listening) {
            spa_hook_remove(&registryHook);
            spa_hook_remove(&coreHook);
        }
        if (meta) {
            spa_hook_remove(&metaHook);
            api->proxyDestroy(reinterpret_cast<pw_proxy*>(meta));
        }
    }

    bool inputScope = false;
    spa_hook registryHook{};
    spa_hook metaHook{};
    pw_metadata* meta = nullptr;
    bool listening = false;
    PipewireDevices result;
    std::string defaultAuto;       // WirePlumber default.audio.source/sink
    std::string defaultConfigured; // user's explicit choice, wins over auto
};

// Metadata values are JSON like {"name": "alsa_input.usb-..."}; extract the name.
std::string jsonNameValue(const char* value) {
    if (!value) return {};
    const std::string_view v(value);
    const auto colon = v.find("\"name\"");
    if (colon == std::string_view::npos) return {};
    const auto open = v.find('"', v.find(':', colon));
    if (open == std::string_view::npos) return {};
    const auto close = v.find('"', open + 1);
    if (close == std::string_view::npos) return {};
    return std::string(v.substr(open + 1, close - open - 1));
}

int onMetadataProperty(void* data, uint32_t, const char* key, const char*, const char* value) {
    auto* ctx = static_cast<EnumContext*>(data);
    if (!key || !value) return 0;
    const std::string_view k(key);
    const bool source = k == "default.audio.source" || k == "default.configured.audio.source";
    const bool sink = k == "default.audio.sink" || k == "default.configured.audio.sink";
    if (!(ctx->inputScope ? source : sink)) return 0;
    std::string name = jsonNameValue(value);
    if (name.empty()) return 0;
    if (k.find("configured") != std::string_view::npos)
        ctx->defaultConfigured = std::move(name); // user choice wins, whatever the event order
    else
        ctx->defaultAuto = std::move(name);
    return 0;
}

constexpr pw_metadata_events kMetadataEvents = {
    .version = PW_VERSION_METADATA_EVENTS,
    .property = onMetadataProperty,
};

void onRegistryGlobal(void* data, uint32_t id, uint32_t, const char* type, uint32_t, const spa_dict* props) {
    auto* ctx = static_cast<EnumContext*>(data);
    // The WirePlumber "default" metadata names the session's default source/sink — the
    // effective device when the user hasn't picked one (see effectiveDeviceUid).
    if (std::string_view(type) == PW_TYPE_INTERFACE_Metadata) {
        const char* mdName = spa_dict_lookup(props, PW_KEY_METADATA_NAME);
        if (mdName && std::string_view(mdName) == "default" && !ctx->meta) {
            ctx->meta = static_cast<pw_metadata*>(pw_registry_bind(ctx->registry, id, type, PW_VERSION_METADATA, 0));
            if (ctx->meta) {
                pw_metadata_add_listener(ctx->meta, &ctx->metaHook, &kMetadataEvents, ctx);
                // The metadata was bound after the initial sync went out: re-sync so the
                // loop outlives the current done() and the property events get through.
                ctx->pending = pw_core_sync(ctx->core, PW_ID_CORE, 0);
            }
        }
        return;
    }
    if (std::string_view(type) != PW_TYPE_INTERFACE_Node) return;
    const char* mediaClass = spa_dict_lookup(props, PW_KEY_MEDIA_CLASS);
    if (!mediaClass) return;
    const std::string_view cls(mediaClass);
    const bool isSink = cls == "Audio/Sink";
    const bool isSource = cls == "Audio/Source";
    if (ctx->inputScope ? !isSource : !isSink) return;
    if (ctx->inputScope) {
        // Monitor sources mirror a sink's output; keep plain capture devices.
        const char* nodeName = spa_dict_lookup(props, PW_KEY_NODE_NAME);
        if (nodeName && std::string_view(nodeName).find(".monitor") != std::string_view::npos) return;
    }

    const char* serial = spa_dict_lookup(props, PW_KEY_OBJECT_SERIAL);
    const char* name = spa_dict_lookup(props, PW_KEY_NODE_DESCRIPTION);
    if (!name) name = spa_dict_lookup(props, PW_KEY_NODE_NICK);
    if (!name) name = spa_dict_lookup(props, PW_KEY_NODE_NAME);

    AudioDeviceInfo d;
    d.uid = serial ? std::string("pw:") + serial : "pw:node-" + std::to_string(id);
    d.name = name ? name : d.uid;
    const char* nodeName = spa_dict_lookup(props, PW_KEY_NODE_NAME);
    ctx->result.nodeNames.push_back(nodeName ? nodeName : "");
    ctx->result.infos.push_back(std::move(d));
}

constexpr pw_registry_events kRegistryEvents = {
    .version = PW_VERSION_REGISTRY_EVENTS,
    .global = onRegistryGlobal,
    .global_remove = nullptr,
};

// --- native node format query (fuel-style: registry bind + node params) -----
// A capture stream left with channels=0 negotiates the session default
// (stereo) instead of the device's native channel count (e.g. the 18 AUX
// channels of an AudioBox 1818 VSL). Query the target node's EnumFormat on a
// one-shot main loop and mirror its channels/positions in our own format.
struct NodeFormatContext : OneShotCore {
    using OneShotCore::OneShotCore;

    ~NodeFormatContext() {
        if (node) {
            spa_hook_remove(&nodeHook);
            api->proxyDestroy(reinterpret_cast<pw_proxy*>(node));
        }
        if (listening) {
            spa_hook_remove(&registryHook);
            spa_hook_remove(&coreHook);
        }
    }

    std::string serial;
    spa_hook registryHook{};
    spa_hook nodeHook{};
    pw_node* node = nullptr;
    bool listening = false;
    uint32_t channels = 0;
    uint32_t positions[SPA_AUDIO_MAX_CHANNELS] = {};
};

void onNodeQueryParam(void* data, int, uint32_t id, uint32_t, uint32_t, const struct spa_pod* param) {
    auto* ctx = static_cast<NodeFormatContext*>(data);
    if (id != SPA_PARAM_EnumFormat || !param) return;
    const auto* obj = reinterpret_cast<const spa_pod_object*>(param);

    if (ctx->channels == 0) {
        const spa_pod_prop* prop = spa_pod_object_find_prop(obj, nullptr, SPA_FORMAT_AUDIO_channels);
        if (prop) {
            uint32_t nValues = 0, choice = 0;
            // Choice or plain Int: the inner child pod is an Int either way
            // (a Choice's default is its first value).
            const struct spa_pod* values = spa_pod_get_values(&prop->value, &nValues, &choice);
            int32_t channels = 0;
            if (values && spa_pod_get_int(values, &channels) == 0 && channels > 0)
                ctx->channels = static_cast<uint32_t>(channels);
        }
    }
    if (ctx->channels > 0) {
        const spa_pod_prop* posProp = spa_pod_object_find_prop(obj, nullptr, SPA_FORMAT_AUDIO_position);
        if (posProp && posProp->value.type == SPA_TYPE_Array) {
            const auto* values = static_cast<const uint32_t*>(SPA_POD_ARRAY_VALUES(&posProp->value));
            const uint32_t n = SPA_POD_ARRAY_CHILD(&posProp->value)->size / sizeof(uint32_t);
            for (uint32_t i = 0; i < n && i < SPA_AUDIO_MAX_CHANNELS; ++i) ctx->positions[i] = values[i];
        }
    }
}

constexpr pw_node_events kNodeEvents = {
    .version = PW_VERSION_NODE_EVENTS,
    .info = nullptr,
    .param = onNodeQueryParam,
};

constexpr pw_registry_events kNodeQueryRegistryEvents = {
    .version = PW_VERSION_REGISTRY_EVENTS,
    .global =
        [](void* data, uint32_t id, uint32_t, const char* type, uint32_t, const spa_dict* props) {
            auto* ctx = static_cast<NodeFormatContext*>(data);
            if (ctx->node || std::string_view(type) != PW_TYPE_INTERFACE_Node) return;
            const char* serial = spa_dict_lookup(props, PW_KEY_OBJECT_SERIAL);
            if (!serial || std::string_view(serial) != ctx->serial) return;
            ctx->node = static_cast<pw_node*>(pw_registry_bind(ctx->registry, id, type, PW_VERSION_NODE, 0));
            if (!ctx->node) return;
            pw_node_add_listener(ctx->node, &ctx->nodeHook, &kNodeEvents, ctx);
            pw_node_enum_params(ctx->node, 0, SPA_PARAM_EnumFormat, 0, UINT32_MAX, nullptr);
            ctx->pending = pw_core_sync(ctx->core, PW_ID_CORE, 0);
        },
    .global_remove = nullptr,
};

} // namespace

bool enumeratePipewire(const PipewireApi* api, bool inputScope, PipewireDevices& out) {
    out = {};
    if (!api) return false;

    EnumContext ctx(api);
    ctx.inputScope = inputScope;
    if (!ctx.valid()) return false;

    pw_registry_add_listener(ctx.registry, &ctx.registryHook, &kRegistryEvents, &ctx);
    pw_core_add_listener(ctx.core, &ctx.coreHook, &kCoreEvents, static_cast<OneShotCore*>(&ctx));
    ctx.listening = true;
    ctx.run();

    out.infos = std::move(ctx.result.infos);
    out.nodeNames = std::move(ctx.result.nodeNames);
    out.defaultNodeName = !ctx.defaultConfigured.empty() ? ctx.defaultConfigured : ctx.defaultAuto;
    return true;
}

uint32_t findDeviceIndex(const PipewireDevices& devices, std::string_view uid) {
    for (std::size_t i = 0; i < devices.infos.size(); ++i) {
        if (devices.infos[i].uid == uid) return static_cast<uint32_t>(i + 1);
    }
    return 0u;
}

// Maps the driver's 1-based device index (as used by OutputStreamConfig.device)
// back to the stable "pw:<serial>" uid. PW_KEY_TARGET_OBJECT however expects the
// bare object serial (or a node name), not our prefixed uid — see serialForUid().
std::string uidForDeviceIndex(const PipewireDevices& devices, uint32_t oneBasedIndex) {
    if (oneBasedIndex == 0 || oneBasedIndex > devices.infos.size()) return {};
    return devices.infos[oneBasedIndex - 1].uid;
}

// Strips the driver's "pw:" uid prefix so the value fits PW_KEY_TARGET_OBJECT.
std::string serialForUid(const std::string& uid) {
    constexpr std::string_view kPrefix = "pw:";
    return uid.rfind(kPrefix, 0) == 0 ? uid.substr(kPrefix.size()) : uid;
}

// The session's default device uid (WirePlumber "default" metadata, user's configured
// choice winning over the auto pick), matched against the enumerated nodes; first
// enumerated node as fallback (bare pipewire). Empty when nothing is enumerated.
std::string defaultDeviceUid(const PipewireDevices& devices) {
    if (!devices.defaultNodeName.empty()) {
        for (std::size_t i = 0; i < devices.infos.size() && i < devices.nodeNames.size(); ++i) {
            if (devices.nodeNames[i] == devices.defaultNodeName) return devices.infos[i].uid;
        }
    }
    return devices.infos.empty() ? std::string{} : devices.infos.front().uid;
}

uint32_t nodeCaptureFormat(const PipewireApi* api, const std::string& serial, uint32_t* positions) {
    positions[0] = 0; // positions[0] == 0 marks "no native positions"
    if (serial.empty() || !api) return 0;

    NodeFormatContext ctx(api);
    ctx.serial = serial;
    if (!ctx.valid()) return 0;

    pw_registry_add_listener(ctx.registry, &ctx.registryHook, &kNodeQueryRegistryEvents, &ctx);
    pw_core_add_listener(ctx.core, &ctx.coreHook, &kCoreEvents, static_cast<OneShotCore*>(&ctx));
    ctx.listening = true;
    ctx.run();

    if (ctx.channels > 0 && ctx.positions[0] != 0)
        std::memcpy(positions, ctx.positions, sizeof(uint32_t) * SPA_AUDIO_MAX_CHANNELS);
    return ctx.channels;
}

} // namespace nota::io::audio::detail

#else

namespace nota::io::audio::detail {
// Keep a valid translation unit on non-Linux platforms.
struct PipewireDriverDevicesUnused {};
} // namespace nota::io::audio::detail

#endif
