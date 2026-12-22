<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Keep the visible trim preview bound to the current lane

2026-12-19 · #1345

LaneControl resolves the pressed clip again after selection. When ArrangementView.Refresh rebuilds the rows during an active trim, RebindTrimPreview transfers the preview bounds to the current primary clip and reattaches visible partners. The previous engine commit and cancel paths remain in place. TrimTarget keeps the same per-partner minimum length and opposite edge.

The headless --arrangement-trim-preview test in Nota.ModularUiTest reads the visible row and the engine independently. CHANGELOG.md describes the user-visible behavior.
