<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Verification checklist

- [x] Render all 14 cursors through the Windows backend and compare the 32 and 96 pixel artwork with the Penpot paths.
- [x] Test tool changes with a stationary pointer, an empty erase target, the scissors hotspot at double scale and Alt on a note edge.
- [x] Test both clip edges, Alt over a loop corner and overview zoom, capture and release.
- [x] Run the Release build, unit tests, changed desktop architecture check and editor regressions.

For manual follow-up on macOS and Linux, check cursor size when changing screens. Compare the clock on an Alt edge with the lower-right loop handle. Verify that the Ratchet well changes cursor above the toggle row, and Alt bends an arrangement segment while a nearby point remains draggable.
