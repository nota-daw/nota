// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "audio/drivers/PipewireDriverApi_linux.h"

#if defined(__linux__)

#include <dlfcn.h>
#include <iostream>

namespace nota::io::audio::detail {
namespace {

template <typename Fn> bool loadSymbol(void* handle, const char* name, Fn& out) {
    void* sym = dlsym(handle, name);
    out = reinterpret_cast<Fn>(sym);
    return sym != nullptr;
}

PipewireApi loadPipewireApi() {
    PipewireApi api;
    dlerror();
    void* handle = dlopen("libpipewire-0.3.so.0", RTLD_NOW | RTLD_LOCAL);
    if (!handle) {
        const char* firstError = dlerror();
        handle = dlopen("libpipewire-0.3.so", RTLD_NOW | RTLD_LOCAL);
        if (!handle) {
            std::cerr << "pipewire driver: libpipewire-0.3 not loaded (" << (firstError ? firstError : "dlopen failed")
                      << ")\n";
            return api;
        }
    }
    std::cerr << "pipewire driver: libpipewire-0.3 loaded\n";

    const bool ok = loadSymbol(handle, "pw_init", api.init) &&
                    loadSymbol(handle, "pw_get_library_version", api.getLibraryVersion) &&
                    loadSymbol(handle, "pw_main_loop_new", api.mainLoopNew) &&
                    loadSymbol(handle, "pw_main_loop_get_loop", api.mainLoopGetLoop) &&
                    loadSymbol(handle, "pw_main_loop_run", api.mainLoopRun) &&
                    loadSymbol(handle, "pw_main_loop_quit", api.mainLoopQuit) &&
                    loadSymbol(handle, "pw_main_loop_destroy", api.mainLoopDestroy) &&
                    loadSymbol(handle, "pw_context_new", api.contextNew) &&
                    loadSymbol(handle, "pw_context_destroy", api.contextDestroy) &&
                    loadSymbol(handle, "pw_context_connect", api.contextConnect) &&
                    loadSymbol(handle, "pw_core_disconnect", api.coreDisconnect) &&
                    loadSymbol(handle, "pw_proxy_destroy", api.proxyDestroy) &&
                    loadSymbol(handle, "pw_thread_loop_new", api.threadLoopNew) &&
                    loadSymbol(handle, "pw_thread_loop_destroy", api.threadLoopDestroy) &&
                    loadSymbol(handle, "pw_thread_loop_get_loop", api.threadLoopGetLoop) &&
                    loadSymbol(handle, "pw_thread_loop_start", api.threadLoopStart) &&
                    loadSymbol(handle, "pw_thread_loop_stop", api.threadLoopStop) &&
                    loadSymbol(handle, "pw_thread_loop_lock", api.threadLoopLock) &&
                    loadSymbol(handle, "pw_thread_loop_unlock", api.threadLoopUnlock) &&
                    loadSymbol(handle, "pw_thread_loop_timed_wait", api.threadLoopTimedWait) &&
                    loadSymbol(handle, "pw_thread_loop_signal", api.threadLoopSignal) &&
                    loadSymbol(handle, "pw_stream_new_simple", api.streamNewSimple) &&
                    loadSymbol(handle, "pw_stream_destroy", api.streamDestroy) &&
                    loadSymbol(handle, "pw_stream_connect", api.streamConnect) &&
                    loadSymbol(handle, "pw_stream_dequeue_buffer", api.streamDequeueBuffer) &&
                    loadSymbol(handle, "pw_stream_queue_buffer", api.streamQueueBuffer) &&
                    loadSymbol(handle, "pw_properties_new_string", api.propertiesNewString) &&
                    loadSymbol(handle, "pw_properties_free", api.propertiesFree) &&
                    loadSymbol(handle, "pw_stream_state_as_string", api.streamStateAsString);
    // Precise deadline waits are optional for normal streams, but required by the
    // availability probe. Older libraries keep the legacy timed-wait fallback.
    loadSymbol(handle, "pw_thread_loop_get_time", api.threadLoopGetTime);
    loadSymbol(handle, "pw_thread_loop_timed_wait_full", api.threadLoopTimedWaitFull);
    loadSymbol(handle, "pw_stream_get_time_n", api.streamGetTimeN);
    if (!ok) {
        std::cerr << "pipewire driver: libpipewire-0.3 loaded but dlsym incomplete\n";
        return api;
    }

    api.init(nullptr, nullptr);
    api.initialised = true;
    std::cerr << "pipewire driver: initialised (libpipewire " << (api.getLibraryVersion ? api.getLibraryVersion() : "?")
              << ")\n";
    return api;
}

} // namespace

const PipewireApi* pipewireApi() {
    static const PipewireApi api = loadPipewireApi();
    return api.initialised ? &api : nullptr;
}

} // namespace nota::io::audio::detail

#else

namespace nota::io::audio::detail {
// Keep a valid translation unit on non-Linux platforms.
struct PipewireDriverApiUnused {};
} // namespace nota::io::audio::detail

#endif
