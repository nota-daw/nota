// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "model/Graph.h"

namespace nota::detail {

void inheritGraphLevel(Graph& dst, const Graph& src) {
    dst.tempoMap = src.tempoMap;
    dst.tempoHeld = src.tempoHeld;
    dst.heldTempoMap = src.heldTempoMap;
    dst.flatBpm = src.flatBpm;
    dst.meterMap = src.meterMap;
    dst.sceneCount = src.sceneCount;
    dst.scenes = src.scenes;
    dst.sceneLayout = src.sceneLayout;
    dst.masterVolume = src.masterVolume;
    dst.masterTrack = src.masterTrack;
    dst.panLaw = src.panLaw;
    dst.sections = src.sections;
    dst.sidechainOverrides = src.sidechainOverrides;
    dst.midiRoles = src.midiRoles; // specs/115
}

} // namespace nota::detail
