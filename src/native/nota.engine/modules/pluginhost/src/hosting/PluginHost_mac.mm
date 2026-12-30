// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// macOS Objective-C++ bridges for PluginHost: NSRunningApplication caching and AU workgroup hand-off.

#if defined(__APPLE__)

#include "hosting/MacBridges.h"

#import <AppKit/AppKit.h>
#include <AudioToolbox/AudioToolbox.h>
#include <Block.h>
#include <objc/runtime.h>
#include <os/workgroup.h>

#include <algorithm>
#include <cstdint>
#include <mutex>
#include <vector>

namespace nota::pluginhost::detail::mac {
void cacheCurrentApplication() {
    static std::once_flag once;
    std::call_once(once, [] {
        Class cls = [NSRunningApplication class];
        Method current = class_getClassMethod(cls, @selector(currentApplication));
        Method name = class_getInstanceMethod(cls, @selector(localizedName));
        if (current == nullptr || name == nullptr) return;
        using CurrentFn = NSRunningApplication* (*)(id, SEL);
        using NameFn = NSString* (*)(id, SEL);
        const auto originalCurrent = reinterpret_cast<CurrentFn>(method_getImplementation(current));
        static const auto originalName = reinterpret_cast<NameFn>(method_getImplementation(name));
        static NSRunningApplication* own = [originalCurrent(cls, @selector(currentApplication)) retain];
        static NSString* ownName = [originalName(own, @selector(localizedName)) copy];
        method_setImplementation(current, imp_implementationWithBlock(^NSRunningApplication*(id) { return own; }));
        method_setImplementation(name, imp_implementationWithBlock(^NSString*(NSRunningApplication* app) {
          return app == own ? ownName : originalName(app, @selector(localizedName));
        }));
    });
}

void retainWorkgroup(void* osWorkgroup) {
    if (osWorkgroup == nullptr) return;
    static std::mutex mx;
    static std::vector<void*> kept;
    const std::lock_guard<std::mutex> lock(mx);
    if (std::find(kept.begin(), kept.end(), osWorkgroup) == kept.end()) {
        if (@available(macOS 11.0, *)) os_retain(static_cast<os_workgroup_t>(osWorkgroup));
        kept.push_back(osWorkgroup);
    }
}

void* copyAuWorkgroupObserver(void* audioUnitPtr) {
    if (audioUnitPtr == nullptr) return nullptr;
    if (@available(macOS 12.0, *)) {
        AudioUnit au = static_cast<AudioUnit>(audioUnitPtr);
        AURenderContextObserver obs = nullptr;
        UInt32 size = sizeof(obs);
        if (AudioUnitGetProperty(
                au, kAudioUnitProperty_RenderContextObserver, kAudioUnitScope_Global, 0, &obs, &size) == noErr &&
            obs != nullptr) {
            return reinterpret_cast<void*>(Block_copy(obs));
        }
    }
    return nullptr;
}

void releaseWorkgroupObserver(void* observerBlock) {
    if (observerBlock != nullptr) { Block_release(observerBlock); }
}

void invokeWorkgroupObserver(void* observerBlock, void* osWorkgroup) {
    if (observerBlock == nullptr) return;
    if (@available(macOS 12.0, *)) {
        AudioUnitRenderContext ctx{};
        ctx.workgroup = static_cast<os_workgroup_t>(osWorkgroup);
        reinterpret_cast<AURenderContextObserver>(observerBlock)(&ctx);
    }
}

void setAuOfflineRender(void* audioUnitPtr, bool offline) {
    if (audioUnitPtr == nullptr) return;
    AudioUnit au = static_cast<AudioUnit>(audioUnitPtr);
    UInt32 flag = offline ? 1u : 0u;
    AudioUnitSetProperty(au, kAudioUnitProperty_OfflineRender, kAudioUnitScope_Global, 0, &flag, sizeof(flag));
}

} // namespace nota::pluginhost::detail::mac

#endif // defined(__APPLE__)
