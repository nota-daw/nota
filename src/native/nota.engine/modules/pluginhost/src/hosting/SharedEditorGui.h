// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

#include <cstdint>

namespace nota::pluginhost::detail {

void prepareSharedEditor();
bool openEditorTestWindow();
int32_t pumpEditorMessages();

} // namespace nota::pluginhost::detail
