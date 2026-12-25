# Tasks · Preserve multi-clip note ownership and audition

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [x] T001 [US1] Characterize the current path in `src/managed/Nota.App/PianoRollView.cs` and record the owner and before-state in `tests/Nota.ArchitectureTests/Inventory/piano.tsv`. Include linked assets and callers.
- [x] T002 [US1] Add or link focused tests for both outcomes in `tests/Nota.UnitTests/Areas/NoteEditTests.cs`. Keep pure visual cases in the existing desktop or headless route and record their case IDs instead of creating an empty test suite. Compare FoldTests.Chromatic and ScaleFold with existing PianoRowMapTests. Move uncovered pure row-map cases to xUnit after parity checks. Keep the 2,000-note timing budget, engine-backed pad checks and persistence cases in `--piano-fold` and full smoke.
- [x] T003 [US1] Capture the base performance run before changing `src/managed/Nota.App/PianoRollView.cs`. Use the matched protocol in quickstart.md for playback follow and multi-clip preview.
- [x] T004 [US1] Separate selection and note preview cancellation from pointer handling. Start at `src/managed/Nota.App/PianoRollView.cs`.
- [x] T005 [US1] Retain the existing follow behavior and viewport limits. Start at `src/managed/Nota.App/PianoRollView.Follow.cs`.
- [x] T006 [US1] Replay both cases and verify all 8 assigned seed paths plus replacements in `tests/Nota.ArchitectureTests/Inventory/piano.tsv`. For each decision record its owner, test ID, observed result and retained-code rationale where applicable. Extract the inline --piano-roll-follow and --piano-roll-viewport scenarios into focused checks in Nota.ModularUiTest. Repeat both switches, including the Follow Playhead regressions from #1259.
- [x] T007 [US1] Compare candidate traces for playback follow and multi-clip preview against the recorded base in `specs/128-avalonia-ui-refactor/evidence/note-edit.md`. Investigate regressions and rerun before submission.

## Phase 2 · Review

- [x] T008 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
