# Tasks · Keep linked clip movement consistent

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [X] T001 [P] [US1] Add G1–G2 in `tests/Nota.UnitTests/Arrangement/GroupMoveTests.cs`. Cover legal shifts, invalid destinations, mixed types, linked partners on move versus copy, group rows, zero delta and unchanged horizontal movement. Review RowShift in Nota.SmokeTest/ArrangementMovesTests.cs. Migrate the pure compatible-row and no-destination cases to xUnit where equivalent. Preserve the engine reindexing and undo cases in --moves and full smoke.
- [X] T002 [P] [US1] Record the matched base traces for this gesture in `specs/128-avalonia-ui-refactor/evidence/group-move-timing.md` following quickstart.md. Include original owners, clip lengths, focus loss and macOS release order.
- [X] T003 [US1] Implement `src/managed/Nota.Presentation/Arrangement/GroupMovePolicy.cs` over gesture-start rows and partner flags. “Preview and commit use one validity rule.” Reject the full vertical shift on any invalid required destination.
- [X] T004 [US1] Route both ClampRowDelta uses in `src/managed/Nota.App/ArrangementView.LaneControl.cs` through the policy. “If the project invalidates the row mapping, cancel and reload before applying any edit.” Keep capture and drawing local.
- [X] T005 [US1] Verify G1–G2 and --arrangement-clip-copy using `tests/Nota.ModularUiTest/Program.cs`. Record preview versus drop, focus loss and normal macOS release in `specs/128-avalonia-ui-refactor/evidence/group-move.md`. Extract the inline --arrangement-clip-copy scenario into ArrangementClipCopyChecks.cs in the same project. Keep the switch and failure status. Record parity for both runners and the migrated cases.
- [X] T006 [US1] After integrating selection effects recheck D1–D6 in `src/managed/Nota.App/MainWindow.Detail.cs`. Confirm that an edit reaches the original intended clip.
- [X] T007 [US1] Compare this gesture against the base in `specs/128-avalonia-ui-refactor/evidence/group-move-timing.md`. Investigate new dropouts, repeated p99 spikes and p95 slowdown above 10% in at least two of three pairs. Rerun mitigations before acceptance.

## Phase 2 · Review

- [X] T008 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.

## Phase 3: Convergence

- [X] T009 Run `--arrangement-clip-copy` from the three platform scripts so local builds and CI execute the G1–G2 checks that T005 verifies, per T005 (partial)
