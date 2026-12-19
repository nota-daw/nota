# Tasks · Preserve transport timing and audio-device status

[Local acceptance](spec.md) · [Scope and dependencies](plan.md) · [Shared PR checks](../../delivery.md)

## Phase 1 · US1 · Verify and deliver

Follow ID order. Adjacent [P] items may overlap after earlier prerequisites. Use paths relative to the repository root.

- [x] T001 [US1] Characterize the current path in `src/managed/Nota.Presentation/ViewModels/TransportViewModel.cs` and record the owner and before-state in `tests/Nota.ArchitectureTests/Inventory/transport.tsv`. Include linked assets and callers.
- [x] T002 [US1] Add or link focused tests for both outcomes in `tests/Nota.UnitTests/Areas/TransportTests.cs`. Keep pure visual cases in the existing desktop or headless route and record their case IDs instead of creating an empty test suite. Extract the seek, play and stop launch-anchor sequence from tests/Nota.SmokeTest/Program.cs into TransportPlaybackChecks.cs in that project. Pass the running engine and render context explicitly, preserve subsequent state and verify its place in full smoke. Keep actual playback outside xUnit.
- [x] T003 [US1] Capture the base performance run before changing `src/managed/Nota.Presentation/ViewModels/TransportViewModel.cs`. Use the matched protocol in quickstart.md for playback, record preview, focus changes and export suspension.
- [x] T004 [US1] Separate playback state from audio device and display projections. Start at `src/managed/Nota.Presentation/ViewModels/TransportViewModel.cs`.
- [x] T005 [US1] Keep display frames separate from the 33 ms clock and test suspension with fake timers. Start at `src/managed/Nota.App/MainWindow.Playhead.cs`.
- [x] T006 [US1] Release obsolete preview state at recording end. Start at `src/managed/Nota.App/RecordPreview.cs`.
- [x] T007 [US1] Extract device application and autosave coordination from `src/managed/Nota.Presentation/ViewModels/MainWindowViewModel.cs`. Check error and success paths against the render owner. Coordinate this shared path with 012.
- [x] T008 [US1] Replay both cases and verify all 12 assigned seed paths plus replacements in `tests/Nota.ArchitectureTests/Inventory/transport.tsv`. For each decision record its owner, test ID, observed result and retained-code rationale where applicable.
- [x] T009 [US1] Compare candidate traces for playback, record preview, focus changes and export suspension against the recorded base in `specs/128-avalonia-ui-refactor/evidence/transport.md`. Investigate regressions and rerun before submission.

## Phase 2 · Review

- [x] T010 Run the platform build and smoke per `specs/128-avalonia-ui-refactor/quickstart.md`, including the required managed suites. Update the affected entries in `tests/Nota.ArchitectureTests/Inventory/` and lower improved ceilings in `tests/Nota.ArchitectureTests/Baseline.json`. Record local SC-001/002 evidence, address applicable licensing and user documentation gates and run convergence on this directory before submission.
