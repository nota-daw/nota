// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/dsp/Export.h"

#include <cstdint>

namespace nota::dsp::capabilities {

class NOTA_DSP_API IStereoLfoPreview {
  public:
    virtual ~IStereoLfoPreview();
    // Control-thread read of two cycles, including both endpoints. Samples
    // use device units (gain, milliseconds or hertz); phase is in cycles.
    virtual int32_t stereoLfoPreview(float* left, float* right, int32_t count, float& phase) const = 0;
};

} // namespace nota::dsp::capabilities
