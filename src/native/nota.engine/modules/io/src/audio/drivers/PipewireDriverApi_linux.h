// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#if defined(__linux__)

#pragma GCC diagnostic push // C99 extensions / C idioms used by the PipeWire & SPA headers
#pragma GCC diagnostic ignored "-Wpedantic"
#pragma GCC diagnostic ignored "-Wold-style-cast"
#include <pipewire/pipewire.h>
#pragma GCC diagnostic pop

#include <cstddef>
#include <cstdint>
#include <ctime>

namespace nota::io::audio::detail {

// ---------------------------------------------------------------------------
// Dynamically loaded libpipewire-0.3 entry points (no link-time dependency).
// The SPA helpers (spa_format_audio_raw_build/parse, pw_core_get_registry,
// pw_registry_add_listener, pw_registry_bind, pw_core_sync, ...) are static
// inline in the headers and need no symbol lookup; everything else is resolved
// once via dlsym. A missing library simply means the driver is unavailable.
// ---------------------------------------------------------------------------
struct PipewireApi {
    bool initialised = false;

    void (*init)(int* argc, char** argv[]) = nullptr;
    const char* (*getLibraryVersion)(void) = nullptr;

    struct pw_main_loop* (*mainLoopNew)(const struct spa_dict* props) = nullptr;
    struct pw_loop* (*mainLoopGetLoop)(struct pw_main_loop* loop) = nullptr;
    int (*mainLoopRun)(struct pw_main_loop* loop) = nullptr;
    int (*mainLoopQuit)(struct pw_main_loop* loop) = nullptr;
    void (*mainLoopDestroy)(struct pw_main_loop* loop) = nullptr;

    struct pw_context* (*contextNew)(
        struct pw_loop* mainLoop, struct pw_properties* props, std::size_t userDataSize) = nullptr;
    void (*contextDestroy)(struct pw_context* context) = nullptr;
    struct pw_core* (*contextConnect)(
        struct pw_context* context, struct pw_properties* props, std::size_t userDataSize) = nullptr;
    int (*coreDisconnect)(struct pw_core* core) = nullptr;
    void (*proxyDestroy)(struct pw_proxy* proxy) = nullptr;

    struct pw_thread_loop* (*threadLoopNew)(const char* name, const struct spa_dict* props) = nullptr;
    void (*threadLoopDestroy)(struct pw_thread_loop* loop) = nullptr;
    struct pw_loop* (*threadLoopGetLoop)(struct pw_thread_loop* loop) = nullptr;
    int (*threadLoopStart)(struct pw_thread_loop* loop) = nullptr;
    int (*threadLoopStop)(struct pw_thread_loop* loop) = nullptr;
    void (*threadLoopLock)(struct pw_thread_loop* loop) = nullptr;
    void (*threadLoopUnlock)(struct pw_thread_loop* loop) = nullptr;
    int (*threadLoopTimedWait)(struct pw_thread_loop* loop, int waitMaxSec) = nullptr;
    int (*threadLoopGetTime)(struct pw_thread_loop* loop, struct timespec* abstime, int64_t timeout) = nullptr;
    int (*threadLoopTimedWaitFull)(struct pw_thread_loop* loop, const struct timespec* abstime) = nullptr;
    void (*threadLoopSignal)(struct pw_thread_loop* loop, bool waitForAccept) = nullptr;

    struct pw_stream* (*streamNewSimple)(struct pw_loop* loop, const char* name, struct pw_properties* props,
        const struct pw_stream_events* events, void* data) = nullptr;
    void (*streamDestroy)(struct pw_stream* stream) = nullptr;
    int (*streamConnect)(struct pw_stream* stream, enum pw_direction direction, uint32_t targetId,
        enum pw_stream_flags flags, const struct spa_pod** params, uint32_t nParams) = nullptr;
    struct pw_buffer* (*streamDequeueBuffer)(struct pw_stream* stream) = nullptr;
    int (*streamQueueBuffer)(struct pw_stream* stream, struct pw_buffer* buffer) = nullptr;
    int (*streamGetTimeN)(struct pw_stream* stream, struct pw_time* time, std::size_t size) = nullptr;

    struct pw_properties* (*propertiesNewString)(const char* args) = nullptr;
    void (*propertiesFree)(struct pw_properties* props) = nullptr;
    const char* (*streamStateAsString)(enum pw_stream_state state) = nullptr;
};

const PipewireApi* pipewireApi();

} // namespace nota::io::audio::detail

#endif
