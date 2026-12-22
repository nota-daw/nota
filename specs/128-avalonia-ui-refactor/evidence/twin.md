# 032 · Separate Twin section layout from parameter gestures

Base b98b22a08, implementation fa22f8c87. Apple M4 Max, macOS 26.6.2 arm64,
.NET 10.0.100, Release, disposable headless fixtures.

## SC-001 and SC-002 · cases and ownership

TwinInstrumentCard.Build used to own the index map, write brackets and
section layout. The card retains part and side selection, multi-axis grouping,
matrix route creation and per-row readout lists.

1. TwinTests.AContinuousGestureAndASwitchEachBracketOneEdit recorded one
   begin/end pair for a drag with two writes and one for a switch. Bounds
   were clamped and a missing id did nothing. A two-move pointer drag on
   the real Twin card changed only lo.a.noiselevel. One Undo restored every
   parameter with no earlier edit left. Redo restored the drag.
2. ARebuildReadsExistingValuesAndUsesOnlyTheCurrentTarget preserved the
   current value and used the new index with zero calls to the old target.
   The --twin suite retains engine, pattern history and preset tests.

Build FLOW fell from 224 to 213 and SIZE from 1047 to 1008.

A temporary headless DeviceChainView replay compared the base and the five
changes together. Switching to an audio track removed the old live callback,
refreshers and faders. Reopening installed distinct bindings and retained the
full parameter vector. The check covers host registrations, not GC timing.

## Verification

[Platform build and smoke](https://github.com/nota-daw/nota/actions/runs/50883758913) passed on Linux.

Local checks passed for 306 unit tests, --device-tabs, --imports,
--localization and the changed-file architecture check (3 keys, 0 above candidate limits).
The combined 028–032 check on b98b22a08 passed 310 unit tests and the
architecture self-test, with 34 measured keys and none over their limits.
Existing smoke and headless registrations remain in place.

The local arm64 base smoke run exceeded two render overload timing limits under concurrent load. No limits changed.

No user-visible or file-format change. No new dependencies or native edits.
New sources carry the project headers. Spec Kit convergence review for
032-twin at fa22f8c87 found no open acceptance gaps.
