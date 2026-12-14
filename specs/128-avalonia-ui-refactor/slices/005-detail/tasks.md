# Tasks · Follow selection without losing the active editor

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [ ] T001 [P] [US1] Write D1–D6 decision tables in `tests/Nota.UnitTests/Detail/DetailSelectionTests.cs` covering Devices, empty slots, Pattern fallback, multi-selection, floating hosts and Track mode. Include structural reindexing.
- [ ] T002 [P] [US1] Capture current D1–D6 outcomes, focus, docking round-trip, arm-on-select and Undo in `specs/128-avalonia-ui-refactor/evidence/detail.md` using the desktop comparison guide. Apply the [existing test review](../../delivery.md#existing-test-review) to the D1–D6 paths. Distinguish existing editor checks from missing decision coverage. Keep focus, docking and Undo on the real host.
- [ ] T003 [US1] Model workspace facts and selection in `src/managed/Nota.Presentation/Detail/DetailSelection.cs`. “Use a discriminated target (none, arrangement, session) rather than passing sentinel values around.” “Never treat a scene as an arrangement index.”
- [ ] T004 [US1] Implement `src/managed/Nota.Presentation/Detail/DetailDecision.cs` for FollowTrack, FollowSessionSlot and FollowClips. “Keep, clear and replace are distinct.” Return visible surface, editor action, hidden target, device track and selection effects together.
- [ ] T005 [US1] Test reentrancy, ordering, stale indices and docking lifetimes with fake effects in `tests/Nota.UnitTests/Detail/DetailCoordinatorTests.cs`. Verify arming precedes the multi-selection early return.
- [ ] T006 [US1] Implement sequencing in `src/managed/Nota.Presentation/Detail/DetailCoordinator.cs`. Keep the current guard and one effect application per transition. “Re-read indices after structural edits or project replacement.”
- [ ] T007 [US1] Adapt `src/managed/Nota.App/MainWindow.Detail.cs` and `src/managed/Nota.App/MainWindow.DetailWindow.cs` to capture facts once and apply outcomes in `src/managed/Nota.App/Shell/DetailHost.cs`. Preserve focus and avoid double subscriptions across host transfers.
- [ ] T008 [US1] Route commands and automatic selection through the same operation in `src/managed/Nota.App/MainWindow.Detail.cs`. Remove fabricated routed events and duplicate Content-based decisions after parity. Preserve reflected test entry points or migrate callers.
- [ ] T009 [US1] Replay D1–D6, loss of selection, docking and Undo. Log outcomes and unit case IDs in `specs/128-avalonia-ui-refactor/evidence/detail.md` and close verified entries in `tests/Nota.ArchitectureTests/Inventory/detail.tsv`. Map each legacy case or coverage gap to its xUnit decision test and any distinct host check in detail.md.

## Phase 2 · Review

- [ ] T010 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
