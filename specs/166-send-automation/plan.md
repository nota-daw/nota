# Implementation Plan: Send automation and Undo

**Branch**: `feat/166-send-automation` | **Date**: 2027-01-01 | **Spec**: [spec.md](spec.md) |
**Issue**: [#637](https://github.com/nota-daw/nota/issues/637)

**Input**: [spec.md](spec.md), [mockup.html](mockup.html)

## Summary

Turn on the send lanes that specs/142 already stores, and accept the send undo step that the engine now rejects. Both
identify a send by its return's track id; the return's position (bus) is looked up only when a level is read or written.
The app wires every send control through one helper, as Volume is wired. Reasons and rejected options are in
[research.md](research.md).

Three things need more than removing a refusal:

1. **Smooth sends.** Volume lanes are computed per sample, but a send is one value per block. Send lanes get the same
   per-sample curve (R1).
2. **Routed projects.** The main-audio plan makes a connection only for a send above 0. A lane that starts at 0 would
   stay silent, so a lane with points counts as a connection, and may not close a loop (R2).
3. **Deletion during a gesture.** An open gesture and a running write must follow the return, not its position (R3, R4).

## Technical Context

**Language/Version**: C++20 engine, C# / .NET 10 app

**Primary Dependencies**: none added

**Storage**: project format 44 (research R10): a saved send lane that is not playing says so; lanes are saved by return since 40

**Audio-Thread Impact**: send lanes are read on the audio thread from the immutable graph snapshot (AR-5), through lane
targets compiled on the message thread. The level goes to the existing atomic. No allocation, lock or I/O (AR-6), no new
command. A track without a send lane keeps today's mixing path.

**Testing**: `tests/Nota.SmokeTest` (`--sends`, `--lane-ids`, the full run), native tests, `dev-asan`, the perf gate

**Target Platform**: Windows, macOS, Linux

**Project Type**: desktop app with a native engine

**Performance Goals**: no measurable cost without send lanes (SC-006); with one, comparable to a volume lane

**Constraints**: level within 0.1 dB of the envelope (SC-002); controls agree within 250 ms (SC-004); MCP tool list within
the smoke budget, 179,921 bytes (FR-014)

**Scale/Scope**: up to 4 returns, so at most 4 send lanes per track

## Constitution Check

Checked before research and again after the design, with the same result.

| Principle | Status |
|---|---|
| 0 Issue first | Pass: #637 |
| I Real-time safety | Pass: snapshot reads and existing atomics only |
| II Boundaries | Pass: one new C ABI function, `nota_track_add_silent_send_automation_lane` (FR-012a, research R10); one documented meaning changes ([contracts/engine.md](contracts/engine.md)). P/Invoke stays in `Nota.Engine/Interop` |
| III Licensing | Pass: SPDX header on new files, no dependency |
| IV Verification | The specs/069 refusal checks are replaced; see [quickstart.md](quickstart.md) |
| V One logical change | One pull request. Undo and automation share the return-based identity and the control helper |
| VI Docs | `CHANGELOG.md`, `FEATURES.md`, the user manual in EN and RU. No new shortcut |
| VII Spec and mockup first | Pass: both agreed on 2027-01-01 |
| VIII Rules not weakened | Pass |
| IX Native gates | `clang-format -i`, strict warnings, clean clangd, public headers under 180 lines. New native code goes into small files where the existing one is long |

No violations, so no complexity table.

## Design

### Engine

| Part | Change |
|---|---|
| Lane compilation, `render/RenderRoutingPlan` | A `Send` endpoint kind that holds the bus, resolved from the lane's return id. The plan is rebuilt on every publish, so the bus cannot go stale |
| Level, `automation/EngineAutomation.cpp` | Both lane paths write the lane's value, limited to 0–1, to the send's atomic, as Volume does. Controls read it from there |
| Smooth mixing, `render/RenderMixerAutomation` | A helper that adds a signal to a return with a per-sample lane gain. Used in the two flat mixing branches of `RenderGraphWaves.cpp` and for connections in `RenderMainAudio.cpp` |
| Active sends, `RenderGraphExecutor.cpp`, `RenderMainAudio.cpp` | A send with a playing lane counts as active even if the block starts at 0 |
| Routing, `routing/EngineRouting.cpp` | One "is this send connected" check (level above 0, or a lane with points that is not overridden) for the loop check, the decision to use the main-audio plan, and its connections. `setTrackSend` uses it too |
| Loop guard, `automation/` | Adding a send lane, giving one its first points, pasting one or re-enabling one, is refused if it would close a loop |
| Write and override, `automation/EngineAutomationWrite.cpp` | The send branch finds or creates the lane by return id. `ActiveWrite` carries the return id |
| Undo, `core/EngineHistory.cpp` | `TrackSend` accepted. The bus becomes a return id when the gesture begins; undo and redo resolve it back and go through `setTrackSend` |

`keepLiveMix` stays: a send moved without an undo step, by playback or a script listener, must still survive the undo of
another edit (R5). `HybridBufferController` needs no change: it already treats a send lane as mixer automation.

### App

| Part | Change |
|---|---|
| `SendControl.cs` | Takes the engine parts and the return id. Opens the undo gesture, then the automation write; closes them in reverse. Resolves the bus on each move. Sets the marker address |
| Callers | Arrangement header, Mixer (both layouts), Sends card; Session mixer moves onto the helper. Modular's slider gets the same gesture |
| `Automation/AutomationMarker`, `AutomationAddress`, `AutomationContextMenu` | A send target next to the existing master target, for controls with no MIDI Learn binding (R6) |
| `ArrangementView.Automation.cs` | Send entries after Pan and in the top list. The write-start guard keeps the master exception and lets sends through |
| `Controllers/ControlApplier.cs` | Motor-fader touch and release handle sends. The rest already does |
| Nota Remote, on-screen controller | No change expected: both already name a send gesture and write. Covered by tests |
| `Nota.Mcp/Tools` | `returnTrackId` on the lane tools, and an undo step for `set_send` ([contracts/mcp.md](contracts/mcp.md)) |
| `Nota.Scripting/Runtime/EditJournal.cs` | `set_send` moves from `Covered` to `Restorable`, keyed by return id: a run relies on undo, a listener still restores (R7) |

Load, flatten and live freeze keep using the plain setter and make no undo steps. Flatten and live freeze carry levels
only, as for Volume.

## Project Structure

### Documentation (this feature)

```text
specs/166-send-automation/
├── spec.md, mockup.html, checklists/
├── plan.md, research.md, data-model.md, quickstart.md
├── contracts/{engine,mcp,ui}.md
└── tasks.md                          # /speckit-tasks
```

### Source Code

```text
src/native/nota.engine/modules/
├── engine/src/automation/            # apply, write, override, lane add, ActiveWrite
├── engine/src/core/EngineHistory.cpp
├── engine/src/model/EngineTypes.h
├── engine/src/render/                # routing plan, mixer automation, both mixers
├── engine/src/routing/EngineRouting.cpp
├── engine/src/tracks/TrackLifecycle.cpp
└── c_abi/include/nota/nota_engine.h  # comment on NOTA_MIX_TRACK_SEND
src/managed/
├── Nota.App/                         # SendControl, Automation/, Arrangement, Session, Mixer, Modular, Controllers/
├── Nota.Mcp/Tools/                   # AutomationTools, LaneAddress, TrackTools
└── Nota.Scripting/Runtime/EditJournal.cs
tests/Nota.SmokeTest/                 # SendAutomationTests, AutomationLaneIdTests, ArrangementAutomationRenderTests
CHANGELOG.md, FEATURES.md, ../nota-docs
```

**Structure Decision**: existing modules only. New native code that would grow `EngineAutomationWrite.cpp` (774 lines) or
`EngineRouting.cpp` (1,010 lines, already over the limit) goes into a separate file.

## Requirement coverage

| Requirements | Where |
|---|---|
| FR-001, FR-003, FR-004 | Undo in `EngineHistory.cpp`; `SendControl`, Session, Modular, `ControlApplier` |
| FR-002, FR-013, FR-014 | `Nota.Mcp/Tools` |
| FR-004a | `EditJournal.cs` |
| FR-005, FR-010 | `ArrangementView.Automation.cs`; `AutomationAddress`, `AutomationContextMenu` |
| FR-006, FR-016 | Lane compilation, level, smooth mixing, routing |
| FR-007, FR-008 | `EngineAutomationWrite.cpp`; `SendControl` |
| FR-009 | Existing live-follow of each control; `AutomationMarker` |
| FR-011, FR-012 | Return ids throughout; specs/142 already removes and restores the lanes |
| FR-015 | No layout code is touched |

## Order of work

1. Engine undo, then `SendControl` and its callers. Delivers User Story 1.
2. Engine playback and routing, then the target menu, markers and right-click menu. User Story 2.
3. Recording and override. User Story 3.
4. Deletion, paste and reopen tests across all of it. User Story 4.
5. MCP and scripts. User Story 5 and FR-004a.
6. Docs, screenshots, the full build.

## Risks

| Risk | Answer |
|---|---|
| Two render paths (flat and main-audio) drift apart | One shared helper; every playback test runs in both |
| Playback lowers a level to 0 just as the routing is rebuilt | The connection check looks at the lane, not only the level (R2) |
| Overlap with the 0.65.2 bug-fix worktree (`CHANGELOG.md`, `FEATURES.md`, smoke `Program.cs`) | Update from `develop` before the pull request |
| Setting points throws in the app when the engine refuses them (a loop) | Drawing catches it, leaves the lane as it was and says why ([contracts/ui.md](contracts/ui.md)) |
| MCP budget: the current size was not measured for this plan | Measure before editing descriptions; shorten existing text if needed |
