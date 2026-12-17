// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "nota/pluginhost/PluginHostModule.h"

#include <chrono>
#include <functional>
#include <thread>

#include <catch2/catch_test_macros.hpp>

namespace nota::test {

/// Services async plugin loads until the state function reports 0 (loaded) or 100 polls elapse.
/// Returns true when the plugin ended up loaded, so callers can CHECK it.
inline bool waitLoaded(nota::pluginhost::PluginHostImpl& host, const std::function<int32_t()>& getState) {
    for (int i = 0; i < 100 && getState() != 0; ++i) {
        (void)host.servicePluginLoads();
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
    return getState() == 0;
}

} // namespace nota::test
