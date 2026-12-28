<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Fix: One grouped edit drops several old undo steps when the history is full

- **Slug**: issue-1551
- **Fixed**: 2026-12-28
- **Assessment**: [assessment](assessment.md)
- **Status**: applied

## Summary

The history limit now applies once per user action. `limitUndoHistory` is the only place that drops
old steps: it does nothing while a group is open, and `endUndoGroup` calls it after combining the
group's entries. A cancelled group drops nothing.

An open mix gesture holds the limit back too, until the last open one ends: the graph edits made in
it become part of its step (found in review of the pull request). Its end may never come, from a
plug-in's window for example, so until then the history is held to twice the limit.

## Changes

| File | Change |
| --- | --- |
| `core/EngineHistory.cpp` | `limitUndoHistory`, used by `pushUndo` and `endMixGesture`; `recordMixGesture` split out of the latter, so the limit applies however the gesture ends. Moves the marks of the take, the Session pass and the open gestures |
| `core/EngineLifecycle.cpp` | `combineUndoGroup` split out of `endUndoGroup`; `cancelUndoGroup` uses it without the limit |
| `core/EngineRuntime.h` | The declarations |
| `devices/EngineDeviceParams.cpp`, `devices/EngineDevices.cpp` | Use `limitUndoHistory` instead of their own copies |
| `CHANGELOG.md` | Fixed entry |

The group's own mark needs no move: nothing is dropped while a group is open.

## Tests Added or Updated

- `tests/engine_cpp/test_undo_group.cpp`: groups of gestures, graph edits, nested groups, EQ texts,
  more edits than the history holds, cancel, a gesture with graph edits in it, a retried take, a
  recorded Session performance. The last three run with 10 and with 200 steps before them.
- `tests/Nota.ModularUiTest/MidiViewChecks.cs`: an Arp drag over the whole lane with a full history
  while a controller moves one of its steps.

## Deviations from Assessment

An open gesture's mark into the history moves too. Without that, graph edits made in a gesture could
stay separate steps when they pushed old ones out.
