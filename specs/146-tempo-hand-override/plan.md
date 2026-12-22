# Implementation Plan: Change BPM by hand while the tempo is automated

**Spec**: [spec.md](spec.md)

## Approach

1. **Graph.** `tempoHeld` says a hand leads although the lane has points (`suppressRead` on the
   master Tempo lane: an override, or a write being recorded). `deriveTempoMap` then publishes no
   map and keeps the old one in `heldTempoMap`, so giving back reuses the map and its warp caches.
   A hand-over reprojects no clip except audio with a retained physical time.
2. **Transport (audio thread).** When `tempoHeld` flips, `attachTempoMap` carries the playhead
   and the start anchor over by beat, not by sample. The held BPM arrives through an atomic, so
   the first block already has it. A BPM command during a hold keeps the beat too.
3. **Automation writes.** `beginAutomationWrite` on Tempo takes the BPM at the playhead as the
   authoring tempo, then uses the existing override and record paths. `currentTargetValue`
   returns the authoring BPM.
4. **Warp.** The hand-over defers stretching. Until the flat cache is ready the clip plays its
   mapped one.
5. **App.** `TransportViewModel` brackets a BPM change with a Tempo write; the field opens the
   bracket on the first change of a drag. `BpmEditable` becomes `TempoAutomated`. The marker uses
   `AutomationMarkers`.
6. **MCP.** `set_tempo` uses the same bracket.

## Constitution Check

No new dependency or ABI entry point. The audio thread gains two flags, one atomic load and
arithmetic: no allocation, lock or wait. Authoring state stays on the authoring thread.

## Verification

Native `tempoLaneSelfTest` and a smoke test for take-over, give-back, record, undo, clips and
playhead; MCP and view-model tests; the bug project in the app.
