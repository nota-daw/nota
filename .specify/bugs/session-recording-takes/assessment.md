<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->

# Bug Assessment: Session recording loses or replaces recorded material

- **Slug**: session-recording-takes (auto-generated)
- **Created**: 2026-12-29
- **Source**: https://github.com/nota-daw/nota/issues/1052, https://github.com/nota-daw/nota/issues/1026, https://github.com/nota-daw/nota/issues/1024 (host: github.com, allowlisted)
- **Revision inspected**: 09cb7b60
- **Verdict**: valid
- **Severity**: high — each case silently loses or replaces a recording that cannot be played again

## Report (summarized)

- **#1052** — stopping one track's Session slot a second time, or stopping a track that records nothing, ends the take of another track.
- **#1026** — Record Here on an empty Session slot during an Arrangement audio take clears what that take has captured.
- **#1024** — a Session clip played into an Arrangement pass is lost when its slot is cleared before the pass ends, and becomes another clip when its scene is moved.

#1045 (a note held for exactly one loop) is out of scope.

## Symptom

An action on one track or scene changes or drops what another take has already recorded. Expected: recorded material stays as it was heard.

## Reproduction

`tests/Nota.SmokeTest/SessionTakeSafetyTests.cs` reproduces every case without an audio device (`--session-take-safety`).

1. #1052: record slots on A and B, stop B, stop B again (or stop an idle track C). A stops as well.
2. #1026: record Arrangement audio on A, then record into a slot of audio track B. A's lane is gone.
3. #1024: launch clip A during an Arrangement take, stop it, then clear its slot or move its scene past clip B, and stop the take.

## Suspected Code Paths

- `session/EngineSession.cpp: stopSessionRecordSlot()` — with no matching lane it falls through to `finalizeSessionRecord(true)`.
- `session/EngineSession.cpp: recordSessionSlot()` — joins only a running Session take, otherwise calls `startAudioRecording()`.
- `recording/EngineRecording.cpp: startAudioRecordingLanes()` — clears the capture lanes before anything else.
- `session/EngineSessionPass.cpp: writePassTrack()` — reads the clip by slot index at the end of the pass.
- `session/EngineSessionScenes.cpp: remapPlayers()` — moves players and take lanes with their row, but not the played spans.

## Root Cause Hypothesis

Confidence: high.

- #1052: "no such slot is recording" is not told apart from "this is the last slot recording".
- #1026: the engine has one audio take with one mode flag, one cursor and one loop layout. A second take of another kind replaces it.
- #1024: a played span identifies its clip only by row number, which scene edits, clearing and Undo change.

## Proposed Remediation

**Preferred**

- #1052: do nothing unless the named track has a slot recording. `stop_session_record` still ends the whole take.
- #1026: refuse the Session audio slot before anything changes, report why (a new start status, shown in the status bar and returned to MCP), and leave the Arrangement take running.
- #1024: played spans follow their row. When the clip leaves its slot (cleared, replaced, its row removed, Undo or Redo), the span keeps the content it played. A span still playing is split at the playhead. Note edits inside the same clip are still read at the end of the pass.

**Alternative for #1026**: record both kinds in one take. It needs the mode, cursor, loop layout, retry and landing to become per lane, which is a feature with its own spec.

**Files likely to change**: the files above, `session/SessionPass.*`, `core/EngineHistory.cpp`, `model/Graph.*`, `Nota.Engine/Recorder.cs`, `SessionView*`, `SessionTools.cs`, `en.json`.

**Tests to add**: every case above, plus controls: note edits in place, a repeated stop in a MIDI take, removing a row and replacing a clip while it plays, Undo of a scene move.

## Risks & Considerations

- The audio thread is not touched. All changes run on the message thread.
- Undo and Redo do extra work only while a pass is running.
- #1026 stays partly open: recording a Session audio slot alongside an Arrangement audio take is refused, not supported.

## Open Questions

None that block the fix.
