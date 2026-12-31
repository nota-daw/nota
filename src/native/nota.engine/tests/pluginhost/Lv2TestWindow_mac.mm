// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Lv2TestWindow.h"

#import <AppKit/AppKit.h>

Lv2TestWindow::Lv2TestWindow()
    : window_((__bridge_retained void*)[[NSView alloc] initWithFrame:NSMakeRect(0, 0, 400, 300)]) {}

Lv2TestWindow::~Lv2TestWindow() {
    NSView* view = (__bridge_transfer NSView*)window_;
    (void)view;
}

void* Lv2TestWindow::handle() const {
    return window_;
}

int Lv2TestWindow::childCount() const {
    return static_cast<int>(((__bridge NSView*)window_).subviews.count);
}
