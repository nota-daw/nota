// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

#pragma once

#include "nota/devices/Register.h"

namespace nota::test {

/// Idempotent builtin device registration for TEST_CASEs: catch_discover_tests runs every
/// TEST_CASE in its own process, so registration can no longer be relied upon from another
/// test case (legacy single-binary behaviour). Returns true when devices are registered.
inline bool ensureBuiltinDevicesRegistered() {
    nota::devices::registerBuiltinDevices();
    return nota::devices::builtinDevicesRegistered();
}

} // namespace nota::test
