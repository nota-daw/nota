// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "nota/dsp/PluginContracts.h"
#include "nota/dsp/capabilities/IAutoFilterLfoPreview.h"
#include "nota/dsp/capabilities/IChorusLfoPreview.h"
#include "nota/dsp/capabilities/ILfoPreview.h"
#include "nota/dsp/capabilities/IMosaicInstrument.h"
#include "nota/dsp/capabilities/IRack.h"
#include "nota/dsp/capabilities/IRhythmInstrument.h"
#include "nota/dsp/capabilities/ISampleInstrument.h"
#include "nota/dsp/capabilities/ISlotAnnotationDevice.h"
#include "nota/dsp/capabilities/IStereoLfoPreview.h"
#include "nota/dsp/capabilities/IWavetableInstrument.h"

namespace nota::dsp {
namespace {
thread_local uint64_t saveFailures = 0;
}
uint64_t pluginSaveFailures() noexcept {
    return saveFailures;
}
void reportPluginSaveFailure() noexcept {
    ++saveFailures;
}

// Anchor vtables and RTTI typeinfo cleanly inside libnota_dsp across shared library boundaries.
IPluginCatalog::~IPluginCatalog() = default;
IPluginScanner::~IPluginScanner() = default;
IPluginHost::~IPluginHost() = default;

namespace capabilities {

ISlotAnnotationDevice::~ISlotAnnotationDevice() = default;
IStereoLfoPreview::~IStereoLfoPreview() = default;
IChorusLfoPreview::~IChorusLfoPreview() = default;
ISampleInstrument::~ISampleInstrument() = default;
ILfoPreview::~ILfoPreview() = default;
IAutoFilterLfoPreview::~IAutoFilterLfoPreview() = default;
IMosaicInstrument::~IMosaicInstrument() = default;
IWavetableInstrument::~IWavetableInstrument() = default;
IRhythmInstrument::~IRhythmInstrument() = default;
IRack::~IRack() = default;

} // namespace capabilities
} // namespace nota::dsp
