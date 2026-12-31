// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/lv2/Lv2EditorView.h"

#import <AppKit/AppKit.h>

#include <lv2/ui/ui.h>

namespace nota::pluginhost::detail::lv2 {

const char* nativeUiClass() noexcept {
    return LV2_UI__CocoaUI;
}

bool attachWidget(void* parent, void* widget) noexcept {
    NSView* host = (__bridge NSView*)parent;
    NSView* view = (__bridge NSView*)widget;
    if (view == host || [view isDescendantOf:host]) return false;
    [host addSubview:view];
    return true;
}

void detachWidget(void* widget) noexcept {
    [(__bridge NSView*)widget removeFromSuperview];
}

bool widgetSize(void* widget, int& width, int& height) noexcept {
    const NSSize size = ((__bridge NSView*)widget).frame.size;
    width = static_cast<int>(size.width);
    height = static_cast<int>(size.height);
    return true;
}

} // namespace nota::pluginhost::detail::lv2
