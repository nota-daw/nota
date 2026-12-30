<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Implementation plan

Rasterize the approved paths into Avalonia native cursors on first use per display size. Reuse palette geometry and cache resources on the UI thread. Keep decisions beside existing hit tests. Use the headless Skia test host for regression checks. No engine, persistence or shortcut changes.
