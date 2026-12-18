<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->

# Automation review verification

## Summary
Local Release checks on macOS after integrating develop through d83a26695.

## Checks performed
- Native tests passed 61/61, including undo and redo of removed and shifted overrides.
- Managed unit tests passed 248/248. Automation discoverability passed 26 checks. The clip copy gesture finished on a track with automation visible.
- Detail selection passed on repeat. The first run missed one double-click on an Arrangement header.
- Architecture self-tests and full audit passed with no growth above approved limits. MainWindow is at 8686 and ArrangementView at 6573.

## Residual risks and recommendation
Verify the subsequent Avalonia update and platform builds in CI. The view tests cover automation selection and copy directly, not every physical shortcut.

## Follow-up checks on Avalonia 12.2.2
The full host build passed before the follow-up. After the follow-up the automation, clip copy and detail selection suites passed. Added cases for all-hidden views, clip priority, slider markers and both rack types against real engine lanes.
