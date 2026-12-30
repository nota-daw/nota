// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "Lv2ProbeUi.h"

#import <AppKit/AppKit.h>

void* probeUiCreate(void*) {
    NSView* view = [[NSView alloc] initWithFrame:NSMakeRect(0, 0, 320, 200)];
    return (__bridge_retained void*)view;
}

void probeUiDestroy(void* widget) {
    NSView* view = (__bridge_transfer NSView*)widget;
    (void)view;
}
