// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Engine::Ara (specs/155).

#include "api/ApiImpl.h"

#include "ara/AraOps.h"
#include "core/EngineRuntime.h"
#include "devices/DeviceOps.h"
#include "nota/engine/Ara.h"
#include "nota/engine/Engine.h"
#include "nota/engine/ModelTypes.h"

#include <cstdint>
#include <vector>

namespace nota {

Engine::Ara Engine::ara() {
    return Ara(impl_);
}
const Engine::Ara Engine::ara() const {
    return Ara(impl_);
}

int32_t Engine::Ara::device(int32_t trackId) const {
    auto p = impl_.lock();
    return p ? p->runtime.ara().deviceIndex(trackId) : -1;
}
engine::AraDeviceInfo Engine::Ara::deviceInfo(int32_t trackId, int32_t deviceIndex) const {
    auto p = impl_.lock();
    return p ? p->runtime.ara().deviceInfo(trackId, deviceIndex) : engine::AraDeviceInfo{};
}
engine::AraClipInfo Engine::Ara::clipInfo(int32_t trackId, int32_t clipIndex) const {
    auto p = impl_.lock();
    return p ? p->runtime.ara().clipInfo(trackId, clipIndex) : engine::AraClipInfo{};
}
std::vector<engine::AraClipNote> Engine::Ara::clipNotes(int32_t trackId, int32_t clipIndex) const {
    auto p = impl_.lock();
    return p ? p->runtime.ara().clipNotes(trackId, clipIndex) : std::vector<engine::AraClipNote>{};
}
int32_t Engine::Ara::pendingClips() const {
    auto p = impl_.lock();
    return p ? p->runtime.ara().pendingClips() : 0;
}
int32_t Engine::Ara::revision() const {
    auto p = impl_.lock();
    return p ? p->runtime.ara().revision() : 0;
}
bool Engine::Ara::showClip(int32_t trackId, int32_t clipIndex) {
    auto p = impl_.lock();
    return p && p->runtime.ara().showClip(trackId, clipIndex);
}

int32_t Engine::Ara::clipVersion(int32_t trackId, int32_t clipIndex) const {
    auto p = impl_.lock();
    return p ? p->runtime.ara().clipVersion(trackId, clipIndex) : 0;
}
bool Engine::Ara::restoreClipVersion(int32_t trackId, int32_t clipIndex, int32_t version) {
    auto p = impl_.lock();
    return p && p->runtime.ara().restoreClipVersion(trackId, clipIndex, version);
}
int32_t Engine::Ara::takeVersion(int32_t trackId, int32_t takeId) const {
    auto p = impl_.lock();
    return p ? p->runtime.ara().takeVersion(trackId, takeId) : 0;
}
bool Engine::Ara::restoreTakeVersion(int32_t trackId, int32_t takeId, int32_t version) {
    auto p = impl_.lock();
    return p && p->runtime.ara().restoreTakeVersion(trackId, takeId, version);
}

bool Engine::Ara::attachEditor(
    int32_t trackId, int32_t deviceIndex, void* parentWindow, int32_t& width, int32_t& height) {
    auto p = impl_.lock();
    return p && p->runtime.devices().attachTrackEditor(trackId, deviceIndex, parentWindow, width, height);
}
bool Engine::Ara::resizeEditor(int32_t trackId, int32_t deviceIndex, int32_t& width, int32_t& height) {
    auto p = impl_.lock();
    auto* d = p ? p->runtime.devices().editorDevice(trackId, deviceIndex) : nullptr;
    return d != nullptr && d->resizeEditor(width, height);
}
bool Engine::Ara::clipEditor(
    int32_t trackId, int32_t deviceIndex, int32_t x, int32_t y, int32_t width, int32_t height) {
    auto p = impl_.lock();
    auto* d = p ? p->runtime.devices().editorDevice(trackId, deviceIndex) : nullptr;
    return d != nullptr && d->clipEditor(x, y, width, height);
}
void Engine::Ara::detachEditor(int32_t trackId, int32_t deviceIndex) {
    auto p = impl_.lock();
    auto* d = p ? p->runtime.devices().editorDevice(trackId, deviceIndex) : nullptr;
    if (d != nullptr) d->detachEditor();
}

} // namespace nota
