// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include "nota/io/gamepad/IGamepadDriver.h"

#include <memory>

namespace nota::io::gamepad::detail {

std::unique_ptr<IGamepadDriver> createPlatformGamepadDriver();

} // namespace nota::io::gamepad::detail
