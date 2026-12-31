// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// macOS Objective-C++ bridges for PluginEditorWindow: app activation & local NSEvent keyboard monitor.

#if defined(__APPLE__)

#include "hosting/MacBridges.h"

#import <AppKit/AppKit.h>

#include <memory>
#include <utility>

namespace nota::pluginhost::detail::mac {
namespace {

bool takesTyping(NSResponder* responder) {
    if (responder == nil) return false;
    if ([responder isKindOfClass:[NSText class]]) return true;
    if ([responder conformsToProtocol:@protocol(NSTextInputClient)]) {
        return [(id<NSTextInputClient>)responder selectedRange].location != NSNotFound;
    }
    return false;
}

bool hasFocus(NSView* view) {
    NSResponder* responder = view.window.firstResponder;
    return [responder isKindOfClass:[NSView class]] && [static_cast<NSView*>(responder) isDescendantOf:view];
}

struct MonitorHolder {
    id monitor = nil;
    EditorKeyCallback callback;

    explicit MonitorHolder(EditorKeyCallback cb) : callback(std::move(cb)) {}
    ~MonitorHolder() {
        if (monitor != nil) {
            [NSEvent removeMonitor:monitor];
            [monitor release];
            monitor = nil;
        }
    }
};

} // namespace

} // namespace nota::pluginhost::detail::mac

@interface NotaPluginHostNSView : NSView
@end

@implementation NotaPluginHostNSView

- (BOOL)isOpaque {
    return YES;
}

- (BOOL)clipsToBounds {
    return YES;
}

- (void)didAddSubview:(NSView*)subview {
    [super didAddSubview:subview];
    NotaPluginHostNSView* retainedSelf = [self retain];
    dispatch_async(dispatch_get_main_queue(), ^{
      if (retainedSelf.superview != nil) {
          const NSRect frame = retainedSelf.frame;
          if (frame.size.width > 0.0 && frame.size.height > 0.0) {
              // Nudge frame once asynchronously so Cocoa/OpenGL/Metal VST2 plug-in views flush layout.
              [retainedSelf
                  setFrame:NSMakeRect(frame.origin.x, frame.origin.y, frame.size.width, frame.size.height + 1.0)];
              [retainedSelf setFrame:frame];
              [retainedSelf setNeedsDisplay:YES];
          }
      }
      [retainedSelf release];
    });
}

@end

namespace nota::pluginhost::detail::mac {

void activateApplication() {
    [NSApp activateIgnoringOtherApps:YES];
}

void* createPluginContainerNsView(int32_t width, int32_t height) {
    const CGFloat w = static_cast<CGFloat>(width > 0 ? width : 640);
    const CGFloat h = static_cast<CGFloat>(height > 0 ? height : 400);
    NotaPluginHostNSView* view = [[NotaPluginHostNSView alloc] initWithFrame:NSMakeRect(0.0, 0.0, w, h)];
    [view setWantsLayer:YES];
    return view;
}

void releasePluginContainerNsView(void* nsViewHandle) {
    if (nsViewHandle == nullptr) return;
    auto* view = static_cast<NSView*>(nsViewHandle);
    [view release];
}

ScopedEditorKeyMonitor installEditorKeyMonitor(void* nsViewHandle, EditorKeyCallback callback, bool focusedOnly) {
    auto holder = std::make_shared<MonitorHolder>(std::move(callback));
    MonitorHolder* raw = holder.get();
    raw->monitor = [[NSEvent
        addLocalMonitorForEventsMatchingMask:(NSEventMaskKeyDown | NSEventMaskKeyUp)
                                     handler:^NSEvent*(NSEvent* ev) {
                                       if (nsViewHandle == nullptr) return ev;
                                       auto* view = static_cast<NSView*>(nsViewHandle);
                                       if (ev.window != view.window) return ev;

                                       NSString* chars = ev.charactersIgnoringModifiers;
                                       const int32_t ch =
                                           chars.length > 0 ? static_cast<int32_t>([chars characterAtIndex:0]) : 0;
                                       const int code = static_cast<int>(ev.keyCode);
                                       const bool isKeyDown = (ev.type == NSEventTypeKeyDown);
                                       // A key that was taken is let go wherever the focus went.
                                       if (focusedOnly && isKeyDown && !hasFocus(view)) return ev;
                                       const bool hasMods =
                                           (ev.modifierFlags &
                                               (NSEventModifierFlagCommand | NSEventModifierFlagControl |
                                                   NSEventModifierFlagOption | NSEventModifierFlagShift)) != 0;

                                       if (isKeyDown && !hasMods && takesTyping(ev.window.firstResponder)) {
                                           return ev;
                                       }
                                       const bool consumed =
                                           raw->callback && raw->callback(ch, code, isKeyDown, hasMods);
                                       return consumed ? nil : ev;
                                     }] retain];
    return holder;
}

} // namespace nota::pluginhost::detail::mac

#endif // defined(__APPLE__)
