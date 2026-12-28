// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/dsp/Export.h"

#include <cstdint>

namespace nota::dsp::capabilities {

class NOTA_DSP_API IChorusLfoPreview {
  public:
    virtual ~IChorusLfoPreview();
    // Two cycles in milliseconds or cents, three voice slots per frame.
    // Returns the number of active voices.
    virtual int32_t chorusLfoPreview(double bpm, bool cents, float* output, int32_t frames) const = 0;
};

} // namespace nota::dsp::capabilities
