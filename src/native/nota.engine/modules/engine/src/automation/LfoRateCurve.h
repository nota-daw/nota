// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The cycles an LFO has run at a song position when its rate is automated (specs/164). An LFO
// has no memory: its phase is a function of the position. With a rate envelope that function is
// the integral of the rate from the start of the song, which keeps the phase continuous and the
// same for playback, a seek and an export. Built on the authoring thread, read-only in render.

#pragma once

#include "nota/dsp/rt/AutomationTypes.h"

#include <memory>
#include <vector>

namespace nota::detail {

class TempoMap;

class LfoRateCurve {
  public:
    // `synced`: the lane holds beats per cycle; otherwise Hz. Values are held to lo..hi (lo > 0).
    // `tempo` is null at a constant tempo. Returns null for a lane without points.
    static std::shared_ptr<const LfoRateCurve> build(
        const std::vector<dsp::AutomationPoint>& points, bool synced, float lo, float hi, const TempoMap* tempo);

    // `seconds` is the time of `beat`; a constant tempo is read from the two (so a tempo change
    // needs no rebuild).
    double cyclesAt(double beat, double seconds) const;

  private:
    // A cubic between two beats that meets the exact integral and the exact rate at both ends.
    struct Piece {
        double beat = 0.0, length = 0.0;
        double cycles = 0.0, gain = 0.0; // at the start, and what the piece adds
        double slope0 = 0.0, slope1 = 0.0;
    };
    double rawCyclesAt(double beat) const;

    std::vector<Piece> pieces_;
    double endBeat_ = 0.0, endCycles_ = 0.0, endSlope_ = 0.0;
    double origin_ = 0.0;    // raw cycles at beat 0
    bool perSecond_ = false; // Hz at a constant tempo: cycles are still to be scaled by seconds per beat
};

} // namespace nota::detail
