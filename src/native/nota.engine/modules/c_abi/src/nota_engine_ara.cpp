// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// C ABI — plug-ins that work on a track's clips through ARA (specs/155).

#include "nota/nota_engine.h"
#include "nota/engine/Ara.h"
#include "nota/engine/ModelTypes.h"
#include "nota_engine_internal.h"

#include <algorithm>
#include <cstddef>
#include <cstdint>

using nota::c_abi::ceng;
using nota::c_abi::eng;

extern "C" {

int32_t nota_ara_device(const NotaEngine* e, int32_t track_id) {
    return e ? ceng(e).ara().device(track_id) : -1;
}

NotaResult nota_ara_info(const NotaEngine* e, int32_t track_id, int32_t device_index, NotaAraInfo* out) {
    if (!e || !out) return NOTA_ERR_INVALID_ARG;
    const auto i = ceng(e).ara().deviceInfo(track_id, device_index);
    *out = {i.capable ? 1 : 0, i.hasDocument ? 1 : 0, i.playsClips ? 1 : 0, i.canStretch ? 1 : 0, i.sharesNotes ? 1 : 0,
        i.clips, i.analysing, i.editsUnsaved ? 1 : 0};
    return NOTA_OK;
}

NotaResult nota_ara_clip_info(const NotaEngine* e, int32_t track_id, int32_t clip_index, NotaAraClipInfo* out) {
    if (!e || !out) return NOTA_ERR_INVALID_ARG;
    const auto i = ceng(e).ara().clipInfo(track_id, clip_index);
    *out = {i.version, i.state, i.progress, i.stretches ? 1 : 0, i.plays ? 1 : 0};
    return NOTA_OK;
}

int32_t nota_ara_clip_notes(
    const NotaEngine* e, int32_t track_id, int32_t clip_index, NotaAraNote* out, int32_t capacity) {
    if (!e) return 0;
    const auto notes = ceng(e).ara().clipNotes(track_id, clip_index);
    const auto n = std::min(notes.size(), static_cast<size_t>(std::max(0, out ? capacity : 0)));
    for (size_t i = 0; i < n; ++i)
        out[i] = {notes[i].startBeat, notes[i].lengthBeats, notes[i].pitch, notes[i].velocity};
    return static_cast<int32_t>(notes.size());
}

int32_t nota_ara_pending(const NotaEngine* e) {
    return e ? ceng(e).ara().pendingClips() : 0;
}

int32_t nota_ara_revision(const NotaEngine* e) {
    return e ? ceng(e).ara().revision() : 0;
}

NotaResult nota_ara_show_clip(NotaEngine* e, int32_t track_id, int32_t clip_index) {
    return e && eng(e).ara().showClip(track_id, clip_index) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}

int32_t nota_ara_clip_version(const NotaEngine* e, int32_t track_id, int32_t clip_index) {
    return e ? ceng(e).ara().clipVersion(track_id, clip_index) : 0;
}

NotaResult nota_ara_restore_clip_version(NotaEngine* e, int32_t track_id, int32_t clip_index, int32_t version) {
    return e && eng(e).ara().restoreClipVersion(track_id, clip_index, version) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}

int32_t nota_ara_take_version(const NotaEngine* e, int32_t track_id, int32_t take_id) {
    return e ? ceng(e).ara().takeVersion(track_id, take_id) : 0;
}

NotaResult nota_ara_restore_take_version(NotaEngine* e, int32_t track_id, int32_t take_id, int32_t version) {
    return e && eng(e).ara().restoreTakeVersion(track_id, take_id, version) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}

NotaResult nota_ara_editor_attach(
    NotaEngine* e, int32_t track_id, int32_t device_index, void* parent_window, int32_t* width, int32_t* height) {
    if (!e || !parent_window || !width || !height) return NOTA_ERR_INVALID_ARG;
    return eng(e).ara().attachEditor(track_id, device_index, parent_window, *width, *height) ? NOTA_OK
                                                                                             : NOTA_ERR_INVALID_ARG;
}

NotaResult nota_ara_editor_resize(
    NotaEngine* e, int32_t track_id, int32_t device_index, int32_t* width, int32_t* height) {
    if (!e || !width || !height) return NOTA_ERR_INVALID_ARG;
    return eng(e).ara().resizeEditor(track_id, device_index, *width, *height) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}

NotaResult nota_ara_editor_clip(
    NotaEngine* e, int32_t track_id, int32_t device_index, int32_t x, int32_t y, int32_t width, int32_t height) {
    return e && eng(e).ara().clipEditor(track_id, device_index, x, y, width, height) ? NOTA_OK : NOTA_ERR_INVALID_ARG;
}

void nota_ara_editor_detach(NotaEngine* e, int32_t track_id, int32_t device_index) {
    if (e) eng(e).ara().detachEditor(track_id, device_index);
}

} // extern "C"
