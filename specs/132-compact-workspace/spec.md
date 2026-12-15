<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms. -->
# Compact recording and editing workspace

Issue #1273, 2026-12-15. See the four design previews on the issue.

## User scenarios and testing

### US1 (P1) Select how to record
With recording idle, open the arrow after Record. Choose Replace, then Overdub. Check the active mode, explanation and unchanged transport at wide and narrow widths.

### US2 (P1) Edit notes in a dock or window
Open a long-named MIDI clip. Find the selection tools, options and view commands on one row. Shrink and expand it and detach the editor. Keyboard and pointer users can discover every command.

### US3 (P1) Audition the click
Edit a 32-step pattern, select accents by cycling and context menu, save and reload it. Preview it at project tempo and stop midway without changing transport state.

### US4 (P1) Diagnose performance
Open the monitor from the DSP meter or overflow. Inspect a dropout, switch history length, pause, resume, reset, expand and open Audio settings. Inspect cores and audio threads in Advanced while recording continues.

## Requirements

- FR1 Keep Stop, Play and Record together. Independently explain and check Overdub and Replace. Preserve recording semantics, shortcuts, range, meters and overflow.
- FR2 Merge dock and MIDI commands. Keep the picker beside its truncated name, grid and scale text, named icons, hover and focus help, marquee, lasso, options, Freeze and window actions accessible even in overflow.
- FR3 Keep meter region, three tabs, count-in, grid and sound associations. Number and wrap 1–32 pads, using ring, dot and dash. Highlight the sounding step. Place Save beside presets. Preview independently of playback, recording and playhead.
- FR4 Show DSP budget percentage and estimated elapsed and available buffer time, rate, frames and process CPU. Inspect 10/30/60 second samples with mean, peak, dropout counts and markers. Freeze display only on pause. Reset local history only.
- FR5 Show used, total, percent, available, private resident Nota and other RAM without adding shared pages twice. Group logical CPU readings by physical core, emphasize busiest and show callback and each render worker separately relative to one logical CPU. Show unavailable data explicitly.

## Edge cases and assumptions

Handle stopped devices, missing counters, varying thread counts, empty histories and narrow windows. Keep arrangement, returns, master and piano roll content unchanged. Monitor history is session-local. No new project format or recording mode.

## Success criteria

Each scenario passes without transport side effects. One MIDI toolbar row at docked width. All 32 steps reachable. All three history intervals exclude older samples. Unsupported measurements never masquerade as zero.
