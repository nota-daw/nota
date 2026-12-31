// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Lv2TestWindow.h"

#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>

Lv2TestWindow::Lv2TestWindow()
    : window_(
          CreateWindowExW(0, L"STATIC", L"host", WS_OVERLAPPED, 0, 0, 400, 300, nullptr, nullptr, nullptr, nullptr)) {}

Lv2TestWindow::~Lv2TestWindow() {
    if (window_) DestroyWindow(static_cast<HWND>(window_));
}

void* Lv2TestWindow::handle() const {
    return window_;
}

int Lv2TestWindow::childCount() const {
    int count = 0;
    for (HWND child = GetWindow(static_cast<HWND>(window_), GW_CHILD); child; child = GetWindow(child, GW_HWNDNEXT))
        ++count;
    return count;
}
