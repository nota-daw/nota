// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Vst2HostBackend — internal registration for native JUCE-free VST2 hosting via Xaymar/vst2sdk.

#pragma once

namespace nota::plugins {
class PluginHostBackendRegistry;
} // namespace nota::plugins

namespace nota::plugins::detail {

void registerVst2HostBackend(PluginHostBackendRegistry& registry);

} // namespace nota::plugins::detail
