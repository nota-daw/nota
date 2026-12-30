// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/clap/ClapEditor.h"

#import <AppKit/AppKit.h>

#include <clap/clap.h>

#include <cstdint>
#include <memory>
#include <string>

namespace nota::pluginhost::detail::clap {
namespace {

class CocoaWindow final : public ClapWindow {
  public:
    ~CocoaWindow() override { [window_ close]; }

    bool create(const std::string& title, uint32_t width, uint32_t height, clap_window_t& parent) override {
        if (![NSThread isMainThread] || !NSApp) return false;
        const auto style = NSWindowStyleMaskTitled | NSWindowStyleMaskClosable | NSWindowStyleMaskMiniaturizable;
        window_ = [[NSWindow alloc] initWithContentRect:NSMakeRect(0, 0, width, height)
                                              styleMask:style
                                                backing:NSBackingStoreBuffered
                                                  defer:NO];
        window_.releasedWhenClosed = NO;
        window_.title = [NSString stringWithUTF8String:title.c_str()];
        [window_ center];
        parent.cocoa = (__bridge void*)window_.contentView;
        return parent.cocoa != nullptr;
    }

    void resize(uint32_t width, uint32_t height) override { [window_ setContentSize:NSMakeSize(width, height)]; }
    void allowResize() override { window_.styleMask |= NSWindowStyleMaskResizable; }
    bool size(uint32_t& width, uint32_t& height) const override {
        const auto bounds = window_.contentView.bounds.size;
        width = static_cast<uint32_t>(bounds.width);
        height = static_cast<uint32_t>(bounds.height);
        return true;
    }
    void show() override { [window_ makeKeyAndOrderFront:nil]; }
    bool poll() override { return window_.visible || window_.miniaturized || NSApp.hidden; }

  private:
    NSWindow* window_ = nil;
};

} // namespace

std::unique_ptr<ClapWindow> makeWindow() {
    return std::make_unique<CocoaWindow>();
}

} // namespace nota::pluginhost::detail::clap
