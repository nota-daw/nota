<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Waveform alignment during trim

2026-12-19 · #1322 · PR #1324

ArrangementView.TimeAxis.cs now supplies a shared WaveformAxis for rest and drag. ArrangementView.LaneControl.cs samples and paints against the original content bounds. The moving rectangle only limits the visible area. The time conversion preserves warped and elapsed-time behavior. Both architecture ceilings decreased.

The headless test in Nota.ModularUiTest exercises both axes, clip styles and endpoint insets. CHANGELOG.md and four screenshots in pr-assets/issue-1322 document the fix.
