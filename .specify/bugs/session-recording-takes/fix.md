# Bug Fix: Session recording loses or replaces recorded material

- **Slug**: session-recording-takes
- **Fixed**: 2026-12-29
- **Assessment**: ./assessment.md
- **Status**: partial (#1052 and #1024 fixed; #1026 no longer loses audio, but the two takes still can't run together)

## Summary

A per-track stop only ends a take its track is in (#1052). A Session audio slot is refused, with a
reason, while an Arrangement audio take runs (#1026). The Session pass keeps the clip it played when
that clip leaves its slot, and follows rows that move (#1024).

## Changes

| File | Change | Notes |
|------|--------|-------|
| `session/EngineSession.cpp` | modified | `stopSessionRecordSlot` returns unless the track records a slot; `recordSessionSlot` refuses with start status 4; slot edits call `keepPassSlot` |
| `session/SessionPass.h/.cpp` | modified | `KeptClip`, `keep()`, `moveRows()`, `onReport()` for late reports, `settle()`, self-test |
| `session/EngineSessionPass.cpp`, `SessionOps.h` | modified | `keepPassSlot`, `keepPassOverHistory`; the pass is written from the kept clip; launch reports name the clip they played |
| `session/EngineSessionScenes.cpp`, `EngineSessionSlots.cpp`, `recording/EngineRecordingAudio.cpp` | modified | every edit that replaces a slot keeps what the pass played; rows are followed |
| `core/EngineHistory.cpp`, `model/Track.h/.cpp` | modified | the same for Undo / Redo; `SessionSlot::contentId` tells one clip in a slot from another |
| `nota_engine.h`, `Recorder.cs` | modified | start status 4, `ArrangementTakeRunning`; a pass span's slot <= -2 is a kept clip, which the slot getters read |
| `SessionSlotRecording.cs`, `SessionView.*.cs`, `en.json`, `SessionTools.cs` | modified | the reason in the status bar and as an MCP error |

## Tests Added or Updated

- `tests/Nota.SmokeTest/SessionTakeSafetyTests.cs` (`--session-take-safety`, part of the full run) — 36 checks for the three issues with their controls
- `tests/Nota.ModularUiTest/SessionGridChecks.cs` — the refusal is said in the status line
- `sessionPassSelfTest` — kept, split and moved spans, and reports that arrive after an edit

## Deviations from Assessment

#1026 asks for hardware-input and Session recording at once; the engine has one audio capture
mode, position and loop layout, so that is a feature with its own spec, not part of this fix.

After review: clips in a slot are told apart by number instead of "the slot is occupied", so Undo to
another clip and a launch reported after the edit both resolve to the clip that was heard; the running
take's preview reads a kept clip; a scene take clears an earlier refusal.

## Follow-ups

- #1026: record audio in the Arrangement and in Session slots at the same time.
