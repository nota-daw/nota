// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#pragma once

/// Creates a 320x200 child of the host's parent view; null on failure.
void* probeUiCreate(void* parent);
void probeUiDestroy(void* widget);
