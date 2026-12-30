// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/lv2/Lv2EditorView.h"

#include <lv2/ui/ui.h>

#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>

namespace nota::pluginhost::detail::lv2 {

const char* nativeUiClass() noexcept {
    return LV2_UI__WindowsUI;
}

bool attachWidget(void*, void*) noexcept {
    return false;
}

void detachWidget(void*) noexcept {}

bool widgetSize(void* widget, int& width, int& height) noexcept {
    RECT bounds{};
    if (!GetWindowRect(static_cast<HWND>(widget), &bounds)) return false;
    width = static_cast<int>(bounds.right - bounds.left);
    height = static_cast<int>(bounds.bottom - bounds.top);
    return true;
}

} // namespace nota::pluginhost::detail::lv2
