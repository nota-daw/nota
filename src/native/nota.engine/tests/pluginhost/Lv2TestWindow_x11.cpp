// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Lv2TestWindow.h"

#include <X11/Xlib.h>

Lv2TestWindow::Lv2TestWindow() {
    Display* display = XOpenDisplay(nullptr);
    if (!display) return;
    const Window window = XCreateSimpleWindow(display, DefaultRootWindow(display), 0, 0, 400, 300, 0, 0, 0);
    XMapWindow(display, window);
    XSync(display, False);
    display_ = display;
    window_ = reinterpret_cast<void*>(window);
}

Lv2TestWindow::~Lv2TestWindow() {
    if (!display_) return;
    XDestroyWindow(static_cast<Display*>(display_), reinterpret_cast<Window>(window_));
    XCloseDisplay(static_cast<Display*>(display_));
}

void* Lv2TestWindow::handle() const {
    return window_;
}

int Lv2TestWindow::childCount() const {
    auto* display = static_cast<Display*>(display_);
    XSync(display, False);
    Window root = 0, up = 0, *children = nullptr;
    unsigned count = 0;
    if (!XQueryTree(display, reinterpret_cast<Window>(window_), &root, &up, &children, &count)) return -1;
    if (children) XFree(children);
    return static_cast<int>(count);
}
