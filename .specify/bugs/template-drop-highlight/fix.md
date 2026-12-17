<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Bug Fix: Template insertion marker

- **Slug**: template-drop-highlight
- **Fixed**: 2026-12-17
- **Assessment**: ./assessment.md
- **Status**: applied

## Summary
Template drag feedback uses a gap across the header and arrangement lanes.

## Changes
ArrangementView routes template drags to TrackDropFeedback. Visible row depth determines the end of a group. LaneControl draws the marker over clips. Ordinary drops retain the row wash and border. The drop handler is unchanged.

## Tests Added or Updated
ArrangementClipCopyChecks covers changing the hover type, groups, append and clearing the marker.

## Local Verification
The Release headless arrangement suite passed 58 checks. All 38 template checks passed.

## Deviations from Assessment
None.

## Follow-ups
Check the OS drag session visually on Windows.
