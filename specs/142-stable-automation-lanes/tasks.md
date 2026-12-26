# Tasks: Stable automation lanes and return-bound send lanes

**Input**: [spec.md](spec.md), [plan.md](plan.md)

## Engine

- [x] T001 `TrackLane::id` and `returnId`; the engine's lane id counter, reset with the project
- [x] T002 Every place that makes a lane gives it an id: add, plug-in, nested, tempo mapping, paste, track copies
- [x] T003 Ids and send lanes in `EngineAutomationLaneIds.cpp`; public `Engine::*` and the C ABI
- [x] T004 [US3] Deleting a return drops its own lanes only and keeps gestures and overrides on theirs
- [x] T005 [US3] Clip and track copies land on the same return; a missing return's envelopes are left out; clipboards forget them on reset

## Managed

- [x] T006 `AutomationLanes`: `GetId`, `IndexOf`, `RestoreId`, `AddSend`, `GetReturnId`; `TrackCollection.NextAutomationLaneId`
- [x] T007 Format 40: `id`, `returnTrack`, `nextLaneId`; the v39 migration; `AutomationLaneState`
- [x] T008 [US1] [US2] `LaneAddress` and the MCP lane tools

## Verification and docs

- [x] T009 Smoke tests: `AutomationLaneIdTests`, run alone with `--lane-ids`
- [ ] T010 `scripts/build-win.ps1` and the architecture check on the changed files. Run step by step on Windows: only wall-clock checks fail there, also on a branch without native changes. Open until CI is green
- [x] T011 CHANGELOG, FEATURES.md
- [x] T012 User docs EN + RU (nota-docs): nothing to change, the site does not describe these MCP tools
- [ ] T013 Follow-up issue: remove `laneIndex` in the release after (FR-009)
