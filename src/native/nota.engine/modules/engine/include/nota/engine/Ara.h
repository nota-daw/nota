// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/engine/Engine.h"
#include "nota/engine/Export.h"
#include "nota/engine/ModelTypes.h"

#include <cstdint>
#include <memory>
#include <utility>
#include <vector>

namespace nota {

/// Plug-ins that work on a track's clips through ARA (specs/155). Message thread.
class NOTA_ENGINE_CORE_API Engine::Ara {
  public:
    Ara() = default;
    explicit Ara(std::weak_ptr<Engine::Impl> impl) noexcept : impl_(std::move(impl)) {}

    /// The device of the track that has its clips, -1 for none.
    int32_t device(int32_t trackId) const;
    engine::AraDeviceInfo deviceInfo(int32_t trackId, int32_t deviceIndex) const;
    engine::AraClipInfo clipInfo(int32_t trackId, int32_t clipIndex) const;
    std::vector<engine::AraClipNote> clipNotes(int32_t trackId, int32_t clipIndex) const;
    /// Clips of the project whose plug-in still analyses them.
    int32_t pendingClips() const;
    /// Counts up when something the clips show changes.
    int32_t revision() const;
    bool showClip(int32_t trackId, int32_t clipIndex);

    // Which edited version a clip or take has, for project files; 0 for none. Not undoable.
    int32_t clipVersion(int32_t trackId, int32_t clipIndex) const;
    bool restoreClipVersion(int32_t trackId, int32_t clipIndex, int32_t version);
    int32_t takeVersion(int32_t trackId, int32_t takeId) const;
    bool restoreTakeVersion(int32_t trackId, int32_t takeId, int32_t version);

    // The plug-in's editor inside a window of the app, in that window's pixels. `width` and
    // `height` come back as the plug-in took them.
    bool attachEditor(int32_t trackId, int32_t deviceIndex, void* parentWindow, int32_t& width, int32_t& height);
    bool resizeEditor(int32_t trackId, int32_t deviceIndex, int32_t& width, int32_t& height);
    bool clipEditor(int32_t trackId, int32_t deviceIndex, int32_t x, int32_t y, int32_t width, int32_t height);
    void detachEditor(int32_t trackId, int32_t deviceIndex);

  private:
    std::weak_ptr<Engine::Impl> impl_;
};

} // namespace nota
