// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <clap/clap.h>

#include <atomic>
#include <chrono>
#include <cstdint>
#include <functional>
#include <map>
#include <memory>
#include <string>

namespace nota::pluginhost::detail::clap {

struct ClapWindow {
    virtual ~ClapWindow() = default;
    virtual bool create(const std::string& title, uint32_t width, uint32_t height, clap_window_t& parent) = 0;
    virtual void resize(uint32_t width, uint32_t height) = 0;
    virtual void show() = 0;
    virtual void allowResize() = 0;
    virtual bool size(uint32_t& width, uint32_t& height) const = 0;
    virtual double scale() const { return 1.0; }
    virtual bool poll() = 0;
};

std::unique_ptr<ClapWindow> makeWindow();

class ClapEditor {
  public:
    void init(const clap_plugin_t*);
    bool open(std::function<void()> closed);
    void close();
    void tick();
    bool available() const { return gui_ != nullptr; }
    bool resize(uint32_t w, uint32_t h);
    std::atomic<bool> hideRequested{}, showRequested{}, destroyed{};
    bool addTimer(uint32_t ms, clap_id* id);
    bool removeTimer(clap_id id) { return timers_.erase(id) != 0; }
    bool updateFd(int fd, uint32_t flags, bool create);
    bool removeFd(int fd) { return fds_.erase(fd) != 0; }

  private:
    using Clock = std::chrono::steady_clock;
    struct Timer {
        std::chrono::milliseconds period;
        Clock::time_point next;
    };
    std::map<clap_id, Timer> timers_;
    std::map<int, uint32_t> fds_;
    clap_id nextId_ = 1;
    const clap_plugin_t* plugin_ = nullptr;
    const clap_plugin_gui_t* gui_ = nullptr;
    std::unique_ptr<ClapWindow> window_;
    std::function<void()> closed_;
    std::atomic<uint64_t> size_{};
    void syncSize();
    uint32_t width_ = 0, height_ = 0;
    bool resizable_ = false;
    bool created_ = false;
};

} // namespace nota::pluginhost::detail::clap
