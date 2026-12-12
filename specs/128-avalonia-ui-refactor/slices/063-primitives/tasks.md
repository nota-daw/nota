# Tasks · Keep shared control semantics and localization stable

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [ ] T001 [US1] Characterize the current path in `src/managed/Nota.App/Controls/ToggleSwitch.cs` and record the owner and before-state in `tests/Nota.ArchitectureTests/Inventory/shared.tsv`. Include linked assets and callers.
- [ ] T002 [US1] Add or link focused tests for both outcomes in `tests/Nota.UnitTests/Areas/PrimitivesTests.cs`. Keep pure visual cases in the existing desktop or headless route and record their case IDs instead of creating an empty test suite.
- [ ] T003 [US1] Consolidate equivalent state transitions. Start at `src/managed/Nota.App/Controls/ToggleSwitch.cs`.
- [ ] T004 [US1] Verify localization lookup and fallback in controls. Start at `src/managed/Nota.App/TExtension.cs`.
- [ ] T005 [US1] Keep batched changes independent of drawing. Start at `src/managed/Nota.Presentation/ViewModels/BulkObservableCollection.cs`.
- [ ] T006 [US1] Replay both cases and verify all 20 assigned seed paths plus replacements in `tests/Nota.ArchitectureTests/Inventory/shared.tsv`. For each decision record its owner, test ID, observed result and retained-code rationale where applicable.

## Phase 2 · Review

- [ ] T007 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
