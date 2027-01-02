# Quickstart: checking send automation and Undo

## Prerequisites

The build tools from [`BUILD.md`](../../BUILD.md). On Windows:

```powershell
scripts/build-win.ps1
```

It builds the engine and the app and runs the whole smoke test. To run only this area after a build:

```powershell
dotnet run --project tests/Nota.SmokeTest -- --sends
```

```powershell
dotnet run --project tests/Nota.SmokeTest -- --lane-ids
```

Each ends with `SENDS PASSED` or `LANE IDS PASSED`.

## Automated checks

`SendAutomationTests` asserts today that sends are not undoable or automatable. Those checks are replaced, not kept beside
the new ones. The checks that the plain setter makes no step, and that undoing another edit keeps the send, stay.

| Check | Covers |
|---|---|
| Gesture, one-off change and MCP `set_send`: one step; same value: none | US1, FR-001 to FR-003 |
| Send change, delete an earlier return, undo both, redo both | US1.5, FR-004 |
| Return deleted during an open gesture and during recording | Edge case, FR-011 |
| Ramp, curve, jump, loop and seek against the expected gain, within 0.1 dB | US2, SC-002 |
| The same with a group send, and with Modular routing, starting at 0 | R2 |
| Playback and export give the same result | US2.3 |
| Rendering with several block sizes gives the same result | FR-006, R1 |
| Record creates the lane; one undo restores lane and level; redo | US3.1, US3.2 |
| Override one of two lanes, then re-enable | US3.3 to US3.5 |
| Four lanes: delete each return, undo, redo, save, reopen, then compare levels | US4, SC-003 |
| A lane that would close a loop is refused and changes nothing | R2 |
| MCP: add, repeat add, read, write, remove, every refusal | US5, FR-013 |
| A script run with `set_send` undoes as one step; a listener restores on stop | FR-004a |
| MCP tool list size | FR-014 |
| Output without send lanes is identical to `develop` | SC-006 |

Engine checks also run under `dev-asan`. The perf gate (`scripts/perf-gate.sh`, a bash
script) covers the processing-time half of SC-006.

## By hand

1. New project, a track with a loop, returns A and B. At the Large height, drag Send A, then Undo and Redo. Repeat in the
   Mixer, Session mixer, Sends card and Modular.
2. Show automation, pick "Send A · Reverb", draw a ramp and play. All send controls move together, with a filled dot.
3. Switch on automation record and move Send B while playing. Undo once: lane and level both return.
4. Switch record off and move Send A. The dot is hollow and the lane dimmed. Re-enable it from the right-click menu.
5. Delete return A. B's lane stays on its return, now labelled A. Undo.
6. Save, reopen, play, and export. Compare the export with playback.
7. Compare each state with the mockup in Studio Dark and Studio Light, and take the pull request screenshots.
