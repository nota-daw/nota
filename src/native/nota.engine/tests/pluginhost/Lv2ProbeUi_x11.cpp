// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Lv2ProbeUi.h"

#include <X11/Xlib.h>

namespace {
struct Ui {
    Display* display = nullptr;
    Window window = 0;
};
Ui ui;
} // namespace

void* probeUiCreate(void* parent) {
    ui.display = XOpenDisplay(nullptr);
    if (!ui.display) return nullptr;
    ui.window = XCreateSimpleWindow(ui.display, reinterpret_cast<Window>(parent), 0, 0, 320, 200, 0, 0, 0);
    XMapWindow(ui.display, ui.window);
    XSync(ui.display, False);
    return reinterpret_cast<void*>(ui.window);
}

void probeUiDestroy(void*) {
    XDestroyWindow(ui.display, ui.window);
    XCloseDisplay(ui.display);
    ui = {};
}
