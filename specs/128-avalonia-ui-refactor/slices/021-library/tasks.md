# Tasks · Preserve browser library filters and expansion

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [x] T001 [US1] Characterize the current path in `src/managed/Nota.Presentation/ViewModels/BrowserViewModel.cs` and record the owner and before-state in `tests/Nota.ArchitectureTests/Inventory/browser.tsv`. Include linked assets and callers.
- [x] T002 [US1] Add or link focused tests for both outcomes in `tests/Nota.UnitTests/Areas/LibraryTests.cs`. Keep pure visual cases in the existing desktop or headless route and record their case IDs instead of creating an empty test suite.
- [x] T003 [US1] Give presets and sample tree filtering distinct owners and preserve batch publication. Start at `src/managed/Nota.Presentation/ViewModels/BrowserViewModel.cs`.
- [x] T004 [US1] Separate summary refresh from selection. Start at `src/managed/Nota.App/BrowserView.Projects.cs`.
- [x] T005 [US1] Replay both cases and verify all 5 assigned seed paths plus replacements in `tests/Nota.ArchitectureTests/Inventory/browser.tsv`. For each decision record its owner, test ID, observed result and retained-code rationale where applicable.

## Phase 2 · Review

- [ ] T006 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.

## Phase 3 · Convergence

- [ ] T007 [US1] Recheck T006 on an idle macOS host using `./scripts/build.sh`. Record the remaining smoke results in `specs/128-avalonia-ui-refactor/evidence/library.md` without weakening the timing thresholds.
