<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Review fixes for automation

## Changes
- Navigation unfolds ancestors together and looks up the current row after refresh.
- Captured clip gestures retain pointer events. Editing commands use shown lanes and ignore hidden automation selections.
- Graph undo and redo rebuild override indices from suppressed lanes, excluding active writes. Re-enable resolves the target again at click time.
- The device switch binds its marker to the host and draws it last.
- The view file stores effective visibility, including the master, and reloads relative to the current toolbar setting.
- Master faders use the master track address and read or clear graph-level volume points via Mixer.

## Tests and local verification
Extended automation discoverability, clip copy across a shown lane and engine automation history tests. See [verification](test.md).

## Deviations and follow-ups
Combined both reductions to MainWindow during the develop merge and lowered the ArrangementView limit after removing an unused helper.

## Follow-up review
Slider rows bind marker state at style priority and render the marker after the bar. Instrument rack addresses keep their effect slot and MIDI rack addresses use the encoded MIDI slot. Empty visibility lists persist. ClipTransfer records whether automation was copied last, leaving explicit paste menus available.
