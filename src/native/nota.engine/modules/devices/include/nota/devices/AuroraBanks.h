// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Aurora's four built-in banks as wavetables, for anything else that plays one (an LFO, specs/170).

#pragma once

#include "nota/devices/Export.h"
#include "nota/dsp/capabilities/IWavetableInstrument.h"

#include <cstdint>
#include <memory>

namespace nota::devices {

inline constexpr int32_t kAuroraBanks = 4; // Analog, Pulse, Formant, Chroma

// Built the first time it is asked for, then shared. Null for an unknown bank. Not for the audio thread.
NOTA_DEVICES_API std::shared_ptr<const dsp::WavetableAsset> auroraBank(int32_t bank);

} // namespace nota::devices
