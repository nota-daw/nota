// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/clap/ClapEditor.h"

#include <clap/clap.h>

#include <chrono>
#include <cstdint>
#include <functional>
#include <utility>
#include <vector>

#if defined(__linux__) || defined(__FreeBSD__)
#include <poll.h>
#endif

namespace nota::pluginhost::detail::clap {
namespace {

#if defined(__APPLE__)
constexpr auto kWindowApi = CLAP_WINDOW_API_COCOA;
#elif defined(_WIN32)
constexpr auto kWindowApi = CLAP_WINDOW_API_WIN32;
#else
constexpr auto kWindowApi = CLAP_WINDOW_API_X11;
#endif

bool validSize(uint32_t width, uint32_t height) {
    constexpr uint32_t kMaxDimension = 16384;
    return width && height && width <= kMaxDimension && height <= kMaxDimension;
}

} // namespace

void ClapEditor::init(const clap_plugin_t* plugin) {
    plugin_ = plugin;
    gui_ = static_cast<const clap_plugin_gui_t*>(plugin->get_extension(plugin, CLAP_EXT_GUI));
    if (!gui_ || !gui_->is_api_supported || !gui_->create || !gui_->destroy || !gui_->show || !gui_->hide)
        gui_ = nullptr;
}

bool ClapEditor::open(std::function<void()> closed) {
    if (!gui_) return false;
    if (created_) {
        if (window_) window_->show();
        return gui_->show(plugin_);
    }

    if (gui_->set_parent && gui_->get_size && gui_->is_api_supported(plugin_, kWindowApi, false) &&
        gui_->create(plugin_, kWindowApi, false)) {
        uint32_t width = 0, height = 0;
        clap_window_t parent{};
        parent.api = kWindowApi;
        window_ = makeWindow();
        created_ = gui_->get_size(plugin_, &width, &height) && validSize(width, height) &&
                   window_->create(plugin_->desc->name, width, height, parent) && gui_->set_parent(plugin_, &parent);
        if (created_) {
#if defined(_WIN32)
            if (gui_->set_scale) gui_->set_scale(plugin_, window_->scale());
#endif
            resizable_ = gui_->can_resize && gui_->can_resize(plugin_) && gui_->set_size;
            if (resizable_) window_->allowResize();
            if (!gui_->get_size(plugin_, &width_, &height_) || !validSize(width_, height_)) {
                width_ = width;
                height_ = height;
            }
            window_->resize(width_, height_);
        } else {
            gui_->destroy(plugin_);
            window_.reset();
        }
    }

    if (!created_) {
        // A floating editor is also usable when the desktop has no embeddable X11 parent.
        const char* api = kWindowApi;
        bool floating = false;
        if (!gui_->is_api_supported(plugin_, api, true)) {
            if (!gui_->get_preferred_api || !gui_->get_preferred_api(plugin_, &api, &floating) || !floating)
                return false;
        }
        if (!gui_->create(plugin_, api, true)) return false;
        created_ = true;
        if (gui_->suggest_title) gui_->suggest_title(plugin_, plugin_->desc->name);
    }

    if (!gui_->show(plugin_)) {
        close();
        return false;
    }
    if (window_) window_->show();
    closed_ = std::move(closed);
    return true;
}

void ClapEditor::close() {
    if (!created_) return;
    created_ = false;
    if (!destroyed.exchange(false)) gui_->hide(plugin_);
    gui_->destroy(plugin_);
    window_.reset();
    size_ = 0;
    showRequested = hideRequested = false;
    if (auto notify = std::exchange(closed_, {})) notify();
}

bool ClapEditor::resize(uint32_t width, uint32_t height) {
    if (!validSize(width, height)) return false;
    // The plug-in can ask from another thread. Only the owner touches the native window.
    size_.store((static_cast<uint64_t>(width) << 32) | height, std::memory_order_release);
    return true;
}

bool ClapEditor::addTimer(uint32_t ms, clap_id* id) {
    if (!id || !ms || timers_.size() >= 256 || nextId_ == CLAP_INVALID_ID) return false;
    const auto period = std::chrono::milliseconds(ms);
    *id = nextId_++;
    timers_.emplace(*id, Timer{period, Clock::now() + period});
    return true;
}

bool ClapEditor::updateFd(int fd, uint32_t flags, bool create) {
    if (fd < 0 || fds_.contains(fd) == create) return false;
    fds_[fd] = flags;
    return true;
}

// A plug-in resize request already represents its new size. Only a change
// initiated by the window manager needs adjust_size / set_size negotiation.
void ClapEditor::syncSize() {
    const auto request = size_.exchange(0);
    if (request) {
        width_ = static_cast<uint32_t>(request >> 32);
        height_ = static_cast<uint32_t>(request);
        window_->resize(width_, height_);
        return;
    }
    uint32_t width = 0, height = 0;
    if (!resizable_ || !window_->size(width, height) || !validSize(width, height) ||
        (width == width_ && height == height_))
        return;

    auto adjustedWidth = width;
    auto adjustedHeight = height;
    if ((!gui_->adjust_size || gui_->adjust_size(plugin_, &adjustedWidth, &adjustedHeight)) &&
        validSize(adjustedWidth, adjustedHeight) && gui_->set_size(plugin_, adjustedWidth, adjustedHeight)) {
        width_ = adjustedWidth;
        height_ = adjustedHeight;
    }
    if (width_ != width || height_ != height) window_->resize(width_, height_);
}

void ClapEditor::tick() {
    if (!plugin_) return;
    if (!timers_.empty()) {
        const auto* timers =
            static_cast<const clap_plugin_timer_support_t*>(plugin_->get_extension(plugin_, CLAP_EXT_TIMER_SUPPORT));
        const auto now = Clock::now();
        // on_timer may unregister itself or another timer.
        std::vector<clap_id> due;
        for (auto& [id, timer] : timers_) {
            if (timer.next > now) continue;
            timer.next = now + timer.period;
            due.push_back(id);
        }
        if (timers && timers->on_timer) {
            for (auto id : due) {
                if (timers_.contains(id)) timers->on_timer(plugin_, id);
            }
        }
    }

#if defined(__linux__) || defined(__FreeBSD__)
    if (!fds_.empty()) {
        const auto* source = static_cast<const clap_plugin_posix_fd_support_t*>(
            plugin_->get_extension(plugin_, CLAP_EXT_POSIX_FD_SUPPORT));
        std::vector<pollfd> pending;
        for (const auto& [fd, flags] : fds_) {
            short events = 0;
            if (flags & CLAP_POSIX_FD_READ) events |= POLLIN;
            if (flags & CLAP_POSIX_FD_WRITE) events |= POLLOUT;
            pending.push_back({fd, events, 0});
        }
        if (source && source->on_fd && ::poll(pending.data(), pending.size(), 0) > 0) {
            for (const auto& fd : pending) {
                if (!fd.revents || !fds_.contains(fd.fd)) continue;
                uint32_t flags = 0;
                if (fd.revents & POLLIN) flags |= CLAP_POSIX_FD_READ;
                if (fd.revents & POLLOUT) flags |= CLAP_POSIX_FD_WRITE;
                if (fd.revents & (POLLERR | POLLHUP | POLLNVAL)) flags |= CLAP_POSIX_FD_ERROR;
                source->on_fd(plugin_, fd.fd, flags);
            }
        }
    }
#endif
    if (hideRequested.exchange(false) || (window_ && !window_->poll())) {
        close();
        return;
    }
    if (showRequested.exchange(false) && created_) {
        gui_->show(plugin_);
        if (window_) window_->show();
    }
    if (window_) syncSize();
}

} // namespace nota::pluginhost::detail::clap
