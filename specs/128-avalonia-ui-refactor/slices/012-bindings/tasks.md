# Tasks · Own feature subscriptions for one window

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [ ] T001 [US1] Characterize the current path in `src/managed/Nota.App/MainWindow.axaml.cs` and record the owner and before-state in `tests/Nota.ArchitectureTests/Inventory/shell.tsv`. Include linked assets and callers.
- [ ] T002 [US1] Add or link focused tests for both outcomes in `tests/Nota.UnitTests/Areas/BindingsTests.cs`. Keep pure visual cases in the existing desktop or headless route and record their case IDs instead of creating an empty test suite.
- [ ] T003 [US1] Move subscriptions from OnDataContextChanged into Shell/WindowBindings.cs and keep diagnostics separate. Start at `src/managed/Nota.App/MainWindow.axaml.cs`.
- [ ] T004 [US1] Delegate view-only lifetimes to the host and retain one disposal path. Start at `src/managed/Nota.Presentation/ViewModels/MainWindowViewModel.cs`.
- [ ] T005 [US1] Repeat D1–D6 after the window binding change using `src/managed/Nota.App/MainWindow.DetailWindow.cs`. Record upper and lower pane targets.
- [ ] T006 [US1] Replay both cases and verify all 4 assigned seed paths plus replacements in `tests/Nota.ArchitectureTests/Inventory/shell.tsv`. For each decision record its owner, test ID, observed result and retained-code rationale where applicable.

## Phase 2 · Review

- [ ] T007 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
