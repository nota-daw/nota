// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MacBridges — pure C++ declarations for Objective-C++ macOS bridges implemented in *_mac.mm.

#pragma once

#include <cstdint>
#include <functional>
#include <memory>
#include <string>
#include <vector>

namespace nota::pluginhost::detail::mac {

void cacheCurrentApplication();
void retainWorkgroup(void* osWorkgroup);
void* copyAuWorkgroupObserver(void* audioUnitPtr);
void releaseWorkgroupObserver(void* observerBlock);
void invokeWorkgroupObserver(void* observerBlock, void* osWorkgroup);
void setAuOfflineRender(void* audioUnitPtr, bool offline);

void activateApplication();
using EditorKeyCallback = std::function<bool(int32_t ch, int keyCode, bool isKeyDown, bool hasModifiers)>;
using ScopedEditorKeyMonitor = std::shared_ptr<void>;
ScopedEditorKeyMonitor installEditorKeyMonitor(void* nsViewHandle, EditorKeyCallback callback);

bool captureEditorImage(void* nsViewHandle, int bx, int by, int bw, int bh, int shortSide, int longSide,
    std::vector<uint8_t>& outBgraPremul, int& outWidth, int& outHeight);

void* createPluginContainerNsView(int32_t width, int32_t height);
void releasePluginContainerNsView(void* nsViewHandle);

bool preloadAudioUnitComponent(const std::string& componentId, std::string& error);

} // namespace nota::pluginhost::detail::mac
