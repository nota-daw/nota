<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Assessment: One grouped edit drops several old undo steps when the history is full

- **Slug**: issue-1551
- **Created**: 2026-12-28
- **Source**: https://github.com/nota-daw/nota/issues/1551 (host: `github.com`, policy: allowlisted)
- **Verdict**: valid
- **Severity**: medium

## Report

Found in review of #1532: with a full 128-step history and a controller changing the same Arp lane
during a drag, up to 16 old undo steps are lost instead of one.

## Symptom

An undo group costs a full history one old step per edit in it. It should cost one, and none when
the group is cancelled.

## Reproduction

Native tests on develop (09cb7b60), Windows, 128 steps in the history before the action:

| Action | Steps left | Expected |
|---|---|---|
| Group of 16 volume gestures | 113 | 128 |
| Two graph edits and three gestures in one group | 125 | 128 |
| Four gestures in nested groups, undone once | 124 | 127 |
| Group of 8 EQ band texts, undone once | 120 | 127 |
| Group of 16 gestures and a new track, cancelled | 111 | 128 |
| Group of 256 gestures on one volume | 0 | 128 |

Two related cases pass with room in the history and fail when it is full: a retried take leaves an
Undo step that changes nothing when a mixer gesture was made during it, and a recorded Session
performance with mixer gestures takes more than one Undo.

## Suspected Code Paths

Under `src/native/nota.engine/modules/engine/src/`:

- `core/EngineHistory.cpp`, `endMixGesture`: pushes an entry and drops the oldest one at once, also
  in an open group. Moves `undoGroupBase_` only.
- `devices/EngineDeviceParams.cpp`, `pushDeviceStateStep`, and `devices/EngineDevices.cpp`,
  `pushInstrumentEdit`: the same copy of the limit.
- `core/EngineHistory.cpp`, `pushUndo`: also moves `takeAttempt_.undoBase` and `passUndoBase_`.
- `core/EngineLifecycle.cpp`, `endUndoGroup`: combines the entries after the old ones are gone.
  `cancelUndoGroup` can only give back what is still there.

## Root Cause Hypothesis

Confidence: **high**. The limit counts entries, but a user action is one entry only once its group
has ended. The limit is written out four times, and three copies do not move the take's and the
pass's marks.

## Proposed Remediation

**Preferred**: one function applies the limit and moves every mark into the history. It does nothing
while a group is open; `endUndoGroup` calls it after combining. `cancelUndoGroup` combines without
applying the limit.

**Alternatives**:

- Merge each mix entry into the group's first one as it is pushed. Keeps the stack short, but
  touches how a take's checkpoints and a gesture opened inside the group are combined.
- Write values back in the managed callers. Tried in #1532 and removed: the arpeggiator reads them
  live, so it was audible.

**Files likely to change**: the four above, `core/EngineRuntime.h`,
`tests/engine_cpp/test_undo_group.cpp`, `tests/Nota.ModularUiTest/MidiViewChecks.cs`, `CHANGELOG.md`.

**Tests to add or update**: the cases in the table with undo and redo values, the take and the
Session performance with 10 and 200 steps before them, and an Arp drag over the whole lane while a
controller moves its steps.

## Risks & Considerations

- The history grows past 128 entries while a group is open. Only its first graph is kept, so the
  extra entries hold parameter values and small saved states.
- Marks into the history must follow the drop: group, take, Session pass, open gestures.
- Message thread only. No C ABI or project-format change.

## Open Questions

None.
