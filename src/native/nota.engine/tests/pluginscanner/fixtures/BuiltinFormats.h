// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "nota/pluginscanner/PluginFormatRegistry.h"
#include "nota/pluginscanner/PluginScannerModule.h"

namespace nota::test {

/// Idempotent builtin format backend registration for TEST_CASEs: catch_discover_tests runs
/// every TEST_CASE in its own process, so registration can no longer be relied upon from
/// another test case (legacy single-binary behaviour). Returns true when backends are listed.
inline bool ensureBuiltinFormatBackendsRegistered() {
    nota::pluginscanner::registerBuiltinFormatBackends();
    return !nota::pluginscanner::PluginFormatRegistry::instance().listFormats().empty();
}

} // namespace nota::test
