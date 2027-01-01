# Data model: Send automation and Undo

No saved data changes. Lanes and returns are as in [specs/142](../142-stable-automation-lanes/spec.md).

## Send lane (exists)

`TrackLane` with target `Send`.

| Field | Meaning |
|---|---|
| `id` | Lane id, kept through undo, moves and saving |
| `returnId` | Track id of the return. The only identity of the destination |
| `points` | Values 0–1; limited to that range when played |
| `suppressRead` | True while overridden or being recorded |

Rules:

- At most one per track and return; never on the master.
- Deleted with its return; undo restores it.
- With points it connects the send for routing while it plays. Without points, or overridden, it has no effect on sound
  or routing.
- It may not close an audio loop: refused when it is added, gets its first points, is pasted or is re-enabled.

## Compiled send target (new, in memory)

Part of the render plan, built on the message thread at every publish.

| Field | Meaning |
|---|---|
| kind | `Send` |
| bus | Position of the lane's return in this graph, or none: the lane is then skipped |

## Send undo step (new use of `MixChange`)

| Field | Meaning |
|---|---|
| kind | `TrackSend` |
| `trackId` | The sending track |
| `deviceIndex` | The **return's track id** (the C ABI passes a bus; converted when the gesture begins) |
| `before`, `after` | Levels; equal values make no step |

Two changes match when track and return match. A recorded gesture stores this in the same history entry as the lane snapshot.

## Running write (changed)

`ActiveWrite` gains `returnId`, set when the write begins. If the return goes, the write ends and writes nothing more.

## States of an automated send

| State | Level comes from | Dot | Lane |
|---|---|---|---|
| No points | The control | None | Line at the current level |
| Playing | The lane | Filled | Normal |
| Overridden | The hand | Hollow | Dimmed |
| Recording | The hand, written to the lane | As for Volume | Follows the hand |

- Playing → Overridden: moved with record off.
- Playing or No points → Recording: moved with record on during playback. Back to Playing on release, or on stop for
  latching hardware controls.
- Overridden → Playing: re-enabled from the control, the lane's menu, or for everything.
- Any → No points: automation deleted. The level stays where it is.

## Project file (format v43)

`AutomationLaneDto.overridden`: true on a send lane that is not playing, absent otherwise. v42 to v43 sets it on every
send lane with points (FR-012a).
