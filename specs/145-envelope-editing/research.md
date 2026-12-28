<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Research: Envelope editing

## R1 — One undo step, live sound and a clean cancel

**Decision**: open an engine undo group (`History.BeginGroup`) at the first real change of a
gesture, write through the ordinary setters, then `EndGroup` on release or `CancelGroup` on Esc,
on capture loss, or when the gesture ends where it began.

**Rationale**: inside a group only the first snapshot is kept, so the whole drag is one step.
`CancelGroup` reverts it, leaves no step and puts the redo branch back. Every write publishes a
complete snapshot, so playback never sees half an envelope (FR-009).

**Alternatives**: `*_live` setters in the C ABI, as automation lanes have. They need four new
functions and still leave an undo step after Esc.

**Limit**: an edit made elsewhere during the hold (an MCP tool, for example) joins the same step
and Esc reverts it too. If the edited envelope or its clip changed under the drag, the gesture
closes the group and writes nothing more.

## R2 — Range edges

**Decision**: insert points at `start − ε`, `start`, `end`, `end + ε` where missing, each cut
keeping the drawn shape (`AutomationCurve.Sub`), and shift those from `start` to `end`.
ε = `ControllerStroke.Junction` (1/1024 beat, about 0.5 ms at 120 BPM).

**Rationale**: two points on the same beat have no defined order after the engine sorts them. The
gap also keeps a jump from clicking. A second move finds its four points and adds none (FR-005).

## R3 — Limits and steps

The shift is clamped so that no value leaves the parameter's range. The Tempo lane's visible
range is a view setting; its limit is 20–300 BPM. A stepped target moves in whole levels, counted
from the rounded values. Shift scales each pointer step by ¼, so pressing it mid-drag never jumps.

## R4 — ADSR curve family and sign

**Decision**: `gain = from + (to − from) · shape(t, curve)` with the automation shape (steepness
8). Positive reaches the stage's end value sooner. A curve of 0 takes the old expression, so old
projects render bit for bit as before (SC-007). A stage of zero length stores curve 0.

## R5 — Where the bend lives in the views

**Decision**: three more `AdsrHandle` values (attack, decay and release curve). Hover, press, drag,
read-out, reset, undo and linked clips then follow the handles' existing path in both views. The
press and drag state, written twice today, moves into one `AdsrGesture`.

**Rationale**: the architecture ceilings on `LaneControl` and `WaveformView` are at their limit.

**Details**: the bend is relative to the press (the middle moves with the pointer), so grabbing the
line off its middle does not make it jump. An Alt-press on an Arrangement clip's line picks the
clip alone only if it is released without a drag; during a bend the linked selection stays.

## R6 — Capture loss

On macOS, capture loss can come before the button-up. The envelope gestures therefore post the
cancel to the UI thread and drop it if the release got there first, as the tempo mapping does.
Arrangement gestures keep their rule: Esc and window deactivation cancel.

## R7 — Engine cost

No new audio-thread work for straight stages. The bent case matches the cost of a bent envelope
segment. The edit path is the one already used on release. `scripts/perf-gate.py` covers
`audio-warp-split`, which exercises the ADSR loop.
