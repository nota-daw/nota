# Tasks: Send automation and Undo

**Input**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/](contracts/), [quickstart.md](quickstart.md)

Native paths are under `src/native/nota.engine/modules/engine/src/`, app paths under `src/managed/`. Tests are in
`tests/Nota.SmokeTest/`; the spec asks for them.

## Phase 1: Setup

- [x] T001 Measure the MCP tool list against its budget (`McpToolsetTests.cs`, 179,921 bytes; 179,868 with this change). `develop` was not built here: its timings were read from another worktree built at the base commit

## Phase 2: Foundational

- [x] T002 Make `SendControl` take the return id, resolve the bus on each move, and bracket a gesture (undo, then write) in `Nota.App/SendControl.cs`

## Phase 3: User Story 1 - Undo a send change (P1)

**Goal**: one undo step per send gesture from every surface. **Independent test**: move a send from each surface, undo, redo.

- [x] T003 [US1] Accept `TrackSend` in `core/EngineHistory.cpp` and `model/EngineTypes.h`: bus to return id at begin, back at restore, through `setTrackSend`; equal values make no step
- [x] T004 [US1] Use `SendControl` in `Nota.App/ArrangementView.cs`, `ArrangementView.Sends.cs`, `MixerView.cs`, `MixerView.Compact.cs`, `DeviceChainView.cs`, `SessionView.Mixer.cs`
- [x] T005 [US1] Bracket the Modular route slider in `Nota.App/ModularView.GlobalRouting.cs`
- [x] T006 [US1] Handle sends in motor-fader touch and release in `Nota.App/Controllers/ControlApplier.cs`
- [x] T007 [US1] Make `set_send` one undo step in `Nota.Mcp/Tools/TrackTools.cs`
- [x] T008 [US1] Move `set_send` from `Covered` to `Restorable`, keyed by return id, in `Nota.Scripting/Runtime/EditJournal.cs`
- [x] T009 [US1] Replace the specs/069 undo checks in `SendAutomationTests.cs`; cover deletion of an earlier return, also during a gesture

## Phase 4: User Story 2 - Draw and hear (P1)

**Goal**: a send lane plays, live and in export. **Independent test**: a 0 to 100 % ramp over two bars, played and exported.

- [x] T010 [US2] Compile a `Send` endpoint (bus from return id) in `render/RenderRoutingPlan.h` and `.cpp`
- [x] T011 [US2] Write the lane value, limited to 0–1, to the send in both paths of `automation/EngineAutomation.cpp`
- [x] T012 [US2] Add per-sample send gain in `render/RenderMixerAutomation.h` and `.cpp`; use it in `render/RenderGraphWaves.cpp`, `render/RenderGraphExecutor.cpp` and `render/RenderMainAudio.cpp`
- [x] T013 [US2] Count a send lane with points as a connection in `routing/EngineRouting.cpp` and `tracks/TrackLifecycle.cpp`
- [x] T014 [US2] Refuse a send lane, or its first points, that would close a loop in `automation/EngineAutomationLaneIds.cpp` and `EngineAutomationWrite.cpp`
- [x] T015 [US2] List sends after Pan and in the top list, and handle a refused drawing, in `Nota.App/ArrangementView.Automation.cs`
- [x] T016 [US2] Give send controls a marker address in `Nota.App/Automation/AutomationMarker.cs`, `AutomationAddress.cs`, `AutomationContextMenu.cs`
- [x] T017 [US2] Test ramp, curve, jump, seek, block sizes, export, group send and loop refusal in `SendAutomationTests.cs`

## Phase 5: User Story 3 - Record and override (P2)

**Goal**: sends record and override like Volume. **Independent test**: record a move, undo once; override and re-enable.

- [x] T018 [US3] Match, find, create and sample send writes by return id in `automation/EngineAutomationWrite.cpp` and `automation/AutomationTypes.h`
- [x] T019 [US3] Let send writes switch the shown lane in `Nota.App/ArrangementView.Automation.cs`
- [x] T020 [US3] Test recording, one-step undo, override of one of two lanes, and re-enable in `SendAutomationTests.cs`

## Phase 6: User Story 4 - Automation stays with its return (P2)

**Goal**: lanes play on their own return. **Independent test**: four lanes; delete each return, undo, redo, save, reopen.

- [x] T021 [US4] Test played levels after deletion, undo, redo and reopening, and a return deleted while recording, in `SendAutomationTests.cs`

## Phase 7: User Story 5 - MCP (P3)

**Goal**: agents automate sends. **Independent test**: add, write, read and remove a send lane through the tools only.

- [x] T022 [US5] Add `returnTrackId` and the refusals in `Nota.Mcp/Tools/AutomationTools.cs` and `LaneAddress.cs`
- [x] T023 [US5] Test the tools and refusals in `SendAutomationTests.cs` and `AutomationLaneIdTests.cs`; keep the list within its budget

## Phase 8: Polish

- [x] T024 [P] Rewrite the specs/069 comments in `c_abi/include/nota/nota_engine.h`, `automation/AutomationOps.h` and `core/EngineRuntime.h`
- [x] T025 [P] Update `CHANGELOG.md`, `FEATURES.md` and the manual (`../nota-docs`, EN and RU)
- [x] T025a Keep send lanes of older projects silent: format v43, `overridden` on send lanes, `nota_track_add_silent_send_automation_lane` (FR-012a)
- [x] T026 Run `clang-format -i` on changed native files and the full `scripts/build-win.ps1`
- [x] T027 Take screenshots beside the mockup and open the pull request

## Dependencies

- T002 before T004. T003 before T009. US1 is complete on its own and is the smallest useful delivery.
- T010 to T012 before T017; T013 before T014. US3 and US4 need US2 to be heard. US5 needs T014.
- Tasks in one test file run in order. T024 and T025 can run beside anything.

## Strategy

US1, then US2, then US3 to US5, each checked with `--sends` before the next. One pull request.
