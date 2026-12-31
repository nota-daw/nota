// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/lv2/Lv2EditorView.h"

#include <lv2/ui/ui.h>

#include <X11/Xlib.h>

namespace nota::pluginhost::detail::lv2 {

const char* nativeUiClass() noexcept {
    return LV2_UI__X11UI;
}

bool attachWidget(void*, void*) noexcept {
    return false;
}

void detachWidget(void*) noexcept {}

bool widgetSize(void* widget, int& width, int& height) noexcept {
    Display* display = XOpenDisplay(nullptr);
    if (!display) return false;
    XWindowAttributes attributes{};
    XSync(display, False);
    const bool read = XGetWindowAttributes(display, reinterpret_cast<Window>(widget), &attributes) != 0;
    XCloseDisplay(display);
    if (!read) return false;
    width = attributes.width;
    height = attributes.height;
    return true;
}

} // namespace nota::pluginhost::detail::lv2
