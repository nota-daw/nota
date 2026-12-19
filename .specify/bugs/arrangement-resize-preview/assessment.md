<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Arrangement resize preview

2026-12-19 · Valid · Medium · User report and #1345

## Reproduction

In the headless main window at 46ee6b9e7 press an audio or MIDI clip edge, change BPM, then drag one beat inward. The active clip has length 3 but the lane shows 4 until release. Refreshing without rebuilding headers reproduces this directly. An ordinary drag without a refresh worked in this fixture.

## Cause and history

ArrangementView.Refresh replaces ClipVM instances. LaneControl keeps the press-time instance through BeginEdgeDrag. The original import e5e2a5bf8 already combines those two behaviors. Commit 2aca441bf added the tempo refresh path in October. The specific trigger in the reported project remains unknown.

## Remediation and risks

Bind a trim to the current lane model and retain preview geometry across another refresh. Cover both edges, both clip types, partners, release and cancellation. Keep the engine unchanged until release and preserve refreshes for unrelated tracks.
