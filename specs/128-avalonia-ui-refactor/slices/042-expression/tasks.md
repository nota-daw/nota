# Tasks · Preserve controller lane and expression ownership

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [ ] T001 [US1] Characterize the current path in `src/managed/Nota.App/PianoRollView.Expression.cs` and record the owner and before-state in `tests/Nota.ArchitectureTests/Inventory/piano.tsv`. Include linked assets and callers.
- [ ] T002 [US1] Add or link focused tests for both outcomes in `tests/Nota.UnitTests/Areas/ExpressionTests.cs`. Keep pure visual cases in the existing desktop or headless route and record their case IDs instead of creating an empty test suite.
- [ ] T003 [US1] Capture the base performance run before changing `src/managed/Nota.App/PianoRollView.Expression.cs`. Use the matched protocol in quickstart.md for expression and controller editing.
- [ ] T004 [US1] Isolate note expression rules from lane drawing. Start at `src/managed/Nota.App/PianoRollView.Expression.cs`.
- [ ] T005 [US1] Validate mappings against active clip identity. Start at `src/managed/Nota.App/PianoRollView.Articulations.cs`.
- [ ] T006 [US1] Replay both cases and verify all 7 assigned seed paths plus replacements in `tests/Nota.ArchitectureTests/Inventory/piano.tsv`. For each decision record its owner, test ID, observed result and retained-code rationale where applicable.
- [ ] T007 [US1] Compare candidate traces for expression and controller editing against the recorded base in `specs/128-avalonia-ui-refactor/evidence/expression.md`. Investigate regressions and rerun before submission.

## Phase 2 · Review

- [ ] T008 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
