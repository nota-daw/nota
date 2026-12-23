<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Trim preview verification

2026-12-19 · macOS arm64 · #1345

- Before the fix, all four audio/MIDI and left/right combinations showed four beats in the lane when the pointer preview was three. The engine committed three at release.
- After the fix, the main-window BPM reproduction showed three beats during the drag and three after release.
- The headless --arrangement-trim-preview suite covers 32 assertions, including live refresh, continued movement in both directions, release, undo, multi-selection and cancellation.
- Arrangement clip copy, loop and MIDI stretch checks passed. The managed unit suite passed 257 tests.

The reported project was unavailable. A live refresh is a confirmed trigger. A drag without one worked on the unmodified headless build. Native desktop input and other platforms remain unverified.

Nota.ArchitectureTests --check reported 0 above candidate limits.
