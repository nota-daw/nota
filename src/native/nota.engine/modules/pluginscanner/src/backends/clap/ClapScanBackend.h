// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

namespace nota::pluginscanner {
class PluginFormatRegistry;
} // namespace nota::pluginscanner

namespace nota::pluginscanner::detail {

void registerClapFormatBackend(PluginFormatRegistry& registry);

} // namespace nota::pluginscanner::detail
