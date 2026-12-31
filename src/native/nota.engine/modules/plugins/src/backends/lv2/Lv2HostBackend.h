// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

namespace nota::plugins {
class PluginHostBackendRegistry;
} // namespace nota::plugins

namespace nota::plugins::detail {

void registerLv2HostBackend(PluginHostBackendRegistry& reg);

} // namespace nota::plugins::detail
