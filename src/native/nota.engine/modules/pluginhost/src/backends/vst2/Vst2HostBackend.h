// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Vst2HostBackend — internal registration for native JUCE-free VST2 hosting via Xaymar/vst2sdk.

#pragma once

namespace nota::pluginhost {
class PluginHostBackendRegistry;
} // namespace nota::pluginhost

namespace nota::pluginhost::detail {

void registerVst2HostBackend(PluginHostBackendRegistry& registry);

} // namespace nota::pluginhost::detail
