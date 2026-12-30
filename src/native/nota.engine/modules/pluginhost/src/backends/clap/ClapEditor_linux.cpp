// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/clap/ClapEditor.h"

#include <clap/clap.h>
#include <X11/Xlib.h>
#include <X11/Xutil.h>

#include <cstdint>
#include <memory>
#include <string>

namespace nota::pluginhost::detail::clap {
namespace {

// A dedicated connection keeps native child events separate from Avalonia's queue.
class X11Window final : public ClapWindow {
  public:
    ~X11Window() override {
        if (window_) XDestroyWindow(display_, window_);
        if (display_) XCloseDisplay(display_);
    }

    bool create(const std::string& title, uint32_t width, uint32_t height, clap_window_t& parent) override {
        display_ = XOpenDisplay(nullptr);
        if (!display_) return false;
        window_ = XCreateSimpleWindow(display_, DefaultRootWindow(display_), 0, 0, width, height, 0, 0, 0);
        if (!window_) return false;
        XSelectInput(display_, window_, StructureNotifyMask);
        XStoreName(display_, window_, title.c_str());
        close_ = XInternAtom(display_, "WM_DELETE_WINDOW", False);
        XSetWMProtocols(display_, window_, &close_, 1);
        resize(width, height);
        XSync(display_, False);
        parent.x11 = window_;
        return true;
    }

    void resize(uint32_t width, uint32_t height) override {
        XSizeHints hints{};
        width_ = width;
        height_ = height;
        hints.flags = resizable_ ? 0 : PMinSize | PMaxSize;
        hints.min_width = hints.max_width = static_cast<int>(width);
        hints.min_height = hints.max_height = static_cast<int>(height);
        XSetWMNormalHints(display_, window_, &hints);
        XResizeWindow(display_, window_, width, height);
        XFlush(display_);
    }

    void allowResize() override { resizable_ = true; }

    bool size(uint32_t& width, uint32_t& height) const override {
        width = width_;
        height = height_;
        return true;
    }

    void show() override {
        XMapRaised(display_, window_);
        XFlush(display_);
    }

    bool poll() override {
        while (XPending(display_)) {
            XEvent event{};
            XNextEvent(display_, &event);
            if (event.type == ConfigureNotify) {
                width_ = static_cast<uint32_t>(event.xconfigure.width);
                height_ = static_cast<uint32_t>(event.xconfigure.height);
            }
            if (event.type == ClientMessage && static_cast<Atom>(event.xclient.data.l[0]) == close_) return false;
        }
        return true;
    }

  private:
    Display* display_ = nullptr;
    Window window_ = 0;
    Atom close_ = 0;
    bool resizable_ = false;
    uint32_t width_ = 0, height_ = 0;
};

} // namespace

std::unique_ptr<ClapWindow> makeWindow() {
    return std::make_unique<X11Window>();
}

} // namespace nota::pluginhost::detail::clap
