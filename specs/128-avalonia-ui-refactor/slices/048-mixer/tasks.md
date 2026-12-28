# Tasks · Preserve routing and meter lifetimes

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [x] T001 [US1] Characterize the current path in `src/managed/Nota.App/MixerView.cs` and record the owner and before-state in `tests/Nota.ArchitectureTests/Inventory/mixer.tsv`. Include linked assets and callers.
- [x] T002 [US1] Add or link focused tests for both outcomes in `tests/Nota.UnitTests/Areas/MixerTests.cs`. Keep pure visual cases in the existing desktop or headless route and record their case IDs instead of creating an empty test suite.
- [x] T003 [US1] Capture the base performance run before changing `src/managed/Nota.App/MixerView.cs`. Use the matched protocol in quickstart.md for docked, detached, hidden and restored meters.
- [x] T004 [US1] Separate routing and sends from fader rendering. Start at `src/managed/Nota.App/MixerView.cs`.
- [x] T005 [US1] Keep cue decisions independent of docked and detached meter ownership. Start at `src/managed/Nota.App/MixerView.Cue.cs`.
- [x] T006 [US1] Reuse routing decisions for inspector edits. Start at `src/managed/Nota.App/TrackInspectorView.cs`.
- [x] T007 [US1] Replay both cases and verify all 9 assigned seed paths plus replacements in `tests/Nota.ArchitectureTests/Inventory/mixer.tsv`. For each decision record its owner, test ID, observed result and retained-code rationale where applicable.
- [x] T008 [US1] Compare candidate traces for docked, detached, hidden and restored meters against the recorded base in `specs/128-avalonia-ui-refactor/evidence/mixer.md`. Investigate regressions and rerun before submission.

## Phase 2 · Review

- [x] T009 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
