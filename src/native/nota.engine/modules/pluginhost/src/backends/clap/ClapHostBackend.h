// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

namespace nota::pluginhost {
class PluginHostBackendRegistry;
} // namespace nota::pluginhost

namespace nota::pluginhost::detail {

void registerClapHostBackend(PluginHostBackendRegistry& registry);
bool serviceClapInstances();

} // namespace nota::pluginhost::detail
