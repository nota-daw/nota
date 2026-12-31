// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/plugins/PluginDescriptor.h"

#include <string>
#include <vector>

namespace nota::pluginscanner::worker {
using Products = std::vector<plugins::PluginDescriptor>;
using Probe = bool(const std::string&, Products&);

Probe probeClap;
Probe probeVst2;
Probe probeLv2;
Probe probeVst3;
#if defined(__APPLE__)
Probe probeAudioUnit;
#endif
} // namespace nota::pluginscanner::worker
