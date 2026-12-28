// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/dsp/Export.h"

#include <cstdint>

namespace nota::dsp::capabilities {

struct LfoPreviewPosition {
    float phase = -1.0f;
    float value = 0.0f;
};

class NOTA_DSP_API ILfoPreview {
  public:
    virtual ~ILfoPreview();
    // Control-thread read. Indices are zero-based. An absent playhead has phase -1.
    virtual int32_t lfoPreview(
        int32_t part, int32_t side, int32_t lfo, float* output, int32_t count, LfoPreviewPosition& position) const = 0;
    // Normalized instrument effect modulation, with three voice slots per frame.
    // Returns the number of active traces.
    virtual int32_t modFxPreview(int32_t, int32_t, float*, int32_t) const { return 0; }
};

} // namespace nota::dsp::capabilities
