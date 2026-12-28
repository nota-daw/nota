// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/pluginscanner/PluginFormatRegistry.h"

namespace nota::pluginscanner::detail {

void registerJuceFormatBackends(PluginFormatRegistry& registry);

} // namespace nota::pluginscanner::detail
