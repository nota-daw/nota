// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/clap/ClapPluginInstance.h"

#include <clap/clap.h>

#include <cstdint>
#include <string_view>
#include <thread>

namespace nota::pluginhost::detail::clap {

using Host = const clap_host_t*;

const void* ClapPluginInstance::hostExtension(Host, const char* id) {
    if (!id) return nullptr;
    static const clap_host_thread_check_t threads = {
        [](Host h) { return std::this_thread::get_id() == from(h).registration_->owner; },
        [](Host h) { return audioThread_ == &from(h); }};
    static const clap_host_latency_t latency = {[](Host h) { from(h).timingChanged_ = true; }};
    static const clap_host_tail_t tail = {[](Host h) { from(h).timingChanged_ = true; }};
    static const clap_host_params_t params = {[](Host h, uint32_t flags) {
                                                  if (flags & (CLAP_PARAM_RESCAN_ALL | CLAP_PARAM_RESCAN_INFO))
                                                      from(h).restartRequested_ = true;
                                                  else
                                                      from(h).rescanRequested_ = true;
                                              },
        [](Host, clap_id, uint32_t) {},
        [](Host h) {
            from(h).flushRequested_ = true;
            from(h).processRequested_ = true;
        }};
    static const clap_host_state_t state = {[](Host h) { from(h).rescanRequested_ = true; }};
    static const clap_host_audio_ports_t audio = {
        [](Host, uint32_t flag) {
            return (flag & (CLAP_AUDIO_PORTS_RESCAN_NAMES | CLAP_AUDIO_PORTS_RESCAN_LIST |
                               CLAP_AUDIO_PORTS_RESCAN_CHANNEL_COUNT | CLAP_AUDIO_PORTS_RESCAN_PORT_TYPE |
                               CLAP_AUDIO_PORTS_RESCAN_FLAGS | CLAP_AUDIO_PORTS_RESCAN_IN_PLACE_PAIR)) != 0;
        },
        [](Host h, uint32_t) { from(h).restartRequested_ = true; }};
    static const clap_host_note_ports_t notes = {
        [](Host) -> uint32_t { return CLAP_NOTE_DIALECT_CLAP | CLAP_NOTE_DIALECT_MIDI; },
        [](Host h, uint32_t) { from(h).restartRequested_ = true; }};
    static const clap_host_gui_t gui = {[](Host) {},
        [](Host h, uint32_t w, uint32_t height) { return from(h).editor_.resize(w, height); },
        [](Host h) {
            from(h).editor_.showRequested = true;
            return true;
        },
        [](Host h) {
            from(h).editor_.hideRequested = true;
            return true;
        },
        [](Host h, bool destroyed) {
            auto& editor = from(h).editor_;
            editor.destroyed = destroyed;
            editor.hideRequested = true;
        }};
    static const clap_host_timer_support_t timers = {
        [](Host h, uint32_t ms, clap_id* timer) { return from(h).editor_.addTimer(ms, timer); },
        [](Host h, clap_id timer) { return from(h).editor_.removeTimer(timer); }};
    const std::string_view key(id);
    if (key == CLAP_EXT_THREAD_CHECK) return &threads;
    if (key == CLAP_EXT_LATENCY) return &latency;
    if (key == CLAP_EXT_TAIL) return &tail;
    if (key == CLAP_EXT_PARAMS) return &params;
    if (key == CLAP_EXT_STATE) return &state;
    if (key == CLAP_EXT_AUDIO_PORTS) return &audio;
    if (key == CLAP_EXT_NOTE_PORTS) return &notes;
    if (key == CLAP_EXT_GUI) return &gui;
    if (key == CLAP_EXT_TIMER_SUPPORT) return &timers;
#if defined(__linux__) || defined(__FreeBSD__)
    static const clap_host_posix_fd_support_t fds = {
        [](Host h, int fd, uint32_t flags) { return from(h).editor_.updateFd(fd, flags, true); },
        [](Host h, int fd, uint32_t flags) { return from(h).editor_.updateFd(fd, flags, false); },
        [](Host h, int fd) { return from(h).editor_.removeFd(fd); }};
    if (key == CLAP_EXT_POSIX_FD_SUPPORT) return &fds;
#endif
    return nullptr;
}

} // namespace nota::pluginhost::detail::clap
