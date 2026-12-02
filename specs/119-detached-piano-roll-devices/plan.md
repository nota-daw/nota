<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Implementation plan

Reuse the detail window's two-row grid. Set visibility on the device host so its Auto row collapses and the star-sized clip row expands. Keep both controls hosted and reuse the normal docking flow. Store the preference through the existing settings service and follow its change event while the window is open. Use the existing chip and preferences switch styles with localized labels.

The change affects managed UI and settings only. It requires no dependency, ABI, graph or audio-thread changes.
