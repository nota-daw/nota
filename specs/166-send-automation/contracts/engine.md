# Contract: engine and C ABI

One function is added: `nota_track_add_silent_send_automation_lane(engine, track, return)` adds a send lane that starts
overridden, so a project load can keep an older send lane silent (FR-012a). It connects nothing, so a loop does not
refuse it. No struct changes. These meanings change.

| Call | Before | After |
|---|---|---|
| `nota_mix_gesture_begin` with `NOTA_MIX_TRACK_SEND` | Rejected, records nothing | Valid. `device_index` is the bus at the time of the call; the engine keeps the return it stands for. 0 if the track or return does not exist |
| `nota_track_begin_automation_write` / `_end_` with target Send | Found or made no lane when recording | `device_index` is the bus. Records or overrides the lane of that return |
| `nota_track_add_send_automation_lane` | Lane stored, not played | Lane plays. -1 also when it would close an audio loop |
| Setting points on a send lane | Stored, not played | Plays. Refused, with no change, if the first points would close a loop |
| `nota_track_reenable_automation_lane` on a send lane | Plays again | 0, and the lane stays overridden, while it would close a loop |
| `nota_track_add_automation_lane` with target Send | -1 | Still -1: a position does not identify a return |

Guarantees:

- The plain send setter never makes an undo step.
- A gesture that ends at its starting level makes none.
- Undo and redo address the return by id, and skip a track or return that is gone.
- In playback and in export a send lane gives the same levels.

The comments on `NOTA_MIX_TRACK_SEND` in `nota_engine.h`, `MixKind::TrackSend` in `EngineTypes.h` and the send lane in
`AutomationOps.h` are rewritten; they describe the specs/069 decision.
