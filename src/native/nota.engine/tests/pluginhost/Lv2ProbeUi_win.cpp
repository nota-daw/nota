// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Lv2ProbeUi.h"

#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>

void* probeUiCreate(void* parent) {
    return CreateWindowExW(0, L"STATIC", L"probe", WS_CHILD | WS_VISIBLE, 0, 0, 320, 200, static_cast<HWND>(parent),
        nullptr, nullptr, nullptr);
}

void probeUiDestroy(void* widget) {
    DestroyWindow(static_cast<HWND>(widget));
}
