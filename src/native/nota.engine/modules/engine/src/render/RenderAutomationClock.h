// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "core/Transport.h"
#include "nota/dsp/rt/AutomationRender.h"

namespace nota::detail {

inline dsp::AutomationRenderClock automationRenderClock(
    const Transport& transport, double startSample, double samplesPerBeat, bool rolling) {
    const auto mappedBeatAtSample = [](const void* clock, double sample) {
        return static_cast<const Transport*>(clock)->beatAtSamples(sample);
    };
    const auto mappedSampleAtBeat = [](const void* clock, double beat) {
        return static_cast<const Transport*>(clock)->samplesAtBeat(beat);
    };
    const auto transportInfoAtSample = [](const void* clock, double sample) {
        return static_cast<const Transport*>(clock)->transportInfo(sample);
    };
    return {startSample, samplesPerBeat, transport.hasTempoMap() ? &transport : nullptr, mappedBeatAtSample, rolling,
        mappedSampleAtBeat, &transport, transportInfoAtSample};
}

} // namespace nota::detail
