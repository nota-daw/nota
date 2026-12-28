// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/pluginscanner/PluginFormatRegistry.h"

#include <optional>
#include <string_view>

namespace nota::pluginscanner::detail {

void registerJuceFormatBackends(PluginFormatRegistry& registry, std::optional<std::string_view> only);

} // namespace nota::pluginscanner::detail
