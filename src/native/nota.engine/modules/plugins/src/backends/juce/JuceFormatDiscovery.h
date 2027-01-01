// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// JuceFormatDiscovery — headless VST3 and AudioUnit candidate discovery inside nota_plugins.

#pragma once

namespace nota::plugins {
class PluginFormatRegistry;

namespace detail {
void registerJuceFormatBackends(PluginFormatRegistry& registry);
} // namespace detail
} // namespace nota::plugins
