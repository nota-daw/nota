// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/dsp/Export.h"
#include "nota/dsp/capabilities/ILfoPreview.h"

#include <cstdint>

namespace nota::dsp::capabilities {

struct AutoFilterLfoPreview {
    double cycles = 0.0, seconds = 0.0;
    float amount = 0.0f;
    LfoPreviewPosition position;
    bool synced = false, stereo = false;
};

class NOTA_DSP_API IAutoFilterLfoPreview {
  public:
    virtual ~IAutoFilterLfoPreview();
    // Control-thread read of the unsmoothed left trace and both smoothed traces.
    virtual int32_t autoFilterLfoPreview(
        double bpm, float* raw, float* left, float* right, int32_t count, AutoFilterLfoPreview& info) const = 0;
};

} // namespace nota::dsp::capabilities
