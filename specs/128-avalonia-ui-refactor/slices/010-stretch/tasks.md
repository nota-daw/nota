# Tasks · Stretch notes across clips and undo reliably

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [ ] T001 [P] [US1] Add G3 in `tests/Nota.UnitTests/Piano/StretchTests.cs`. Cover both edges, scale bounds, multiple owners, free and snapped input, a meter change and no legal grid line. Repeated preview must use the original notes.
- [ ] T002 [P] [US1] Record the matched base traces for this gesture in `specs/128-avalonia-ui-refactor/evidence/stretch-timing.md` following quickstart.md. Include original owners, clip lengths, focus loss and macOS release order.
- [ ] T003 [US1] Implement `src/managed/Nota.Presentation/Piano/StretchPolicy.cs` over original notes, direction, anchor, legal scale and meter-aware grid input. “Preview is always derived from original values.” Preserve the original edge when no grid line fits.
- [ ] T004 [US1] Integrate BeginStretch and UpdateStretch in `src/managed/Nota.App/PianoRollView.cs` without per-move note collection copies. “Commit uses the last valid result.” Keep scrolling, pointer capture and live preview delivery in App.
- [ ] T005 [US1] Test cancellation, project replacement and one-step Undo in `tests/Nota.ModularUiTest/StretchChecks.cs` and register in `tests/Nota.ModularUiTest/Program.cs`. “Cancellation restores the original notes, lengths and owners.” Preserve existing recording and follow checks. Add the dedicated --piano-roll-stretch dispatcher with a named positive case count, nonzero failure exit and rejection of zero tests.
- [ ] T006 [US1] Run `dotnet run --project tests/Nota.ModularUiTest -c Release -- --piano-roll-stretch` separately in `scripts/build.macos.sh`, `scripts/build-linux.sh` and `scripts/build-win.ps1`. Assert G3 dispatch, propagated failure and positive case count on all three platforms.
- [ ] T007 [US1] After integrating selection effects recheck D1–D6 in `src/managed/Nota.App/MainWindow.Detail.cs`. Confirm that an edit reaches the original intended clip.
- [ ] T008 [US1] Compare this gesture against the base in `specs/128-avalonia-ui-refactor/evidence/stretch-timing.md`. Investigate new dropouts, repeated p99 spikes and p95 slowdown above 10% in at least two of three pairs. Rerun mitigations before acceptance.

## Phase 2 · Review

- [ ] T009 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
