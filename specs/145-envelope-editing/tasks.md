<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Tasks: Envelope editing you can move, hear and bend

**Input**: design documents in `specs/145-envelope-editing/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/

**Tests**: required by the constitution (principle IV) for engine behaviour, and by the plan for the pure maths.

## Phase 1: Setup

- [x] T001 Build the unmodified native engine in `src/native/nota.engine/build` as a baseline

## Phase 2: Foundational

- [x] T002 Add `LiveEnvelopeEdit` (hold, update, commit, cancel, lost; research R1) in `src/managed/Nota.Application/Editing/LiveEnvelopeEdit.cs`
- [x] T003 Add the headless UI check group `--envelope-editing` in `tests/Nota.ModularUiTest/EnvelopeEditingChecks.cs` and `tests/Nota.ModularUiTest/Program.cs`, and run it from `scripts/build-win.ps1`, `scripts/build.macos.sh` and `scripts/build-linux.sh`

## Phase 3: User Story 1 - Move a selected range of automation (P1)

**Goal**: drag a selected range up or down (FR-001…FR-007, FR-020, FR-021)

**Independent test**: select, drag, compare the lane inside and outside the range

- [x] T004 [P] [US1] Unit-test edges, cut bends, limits, levels, empty lane, start at beat 0 and repeated moves in `tests/Nota.UnitTests/Editing/AutomationRangeShiftTests.cs`
- [x] T005 [US1] Implement the range maths (R2, R3) in `src/managed/Nota.Application/Editing/AutomationRangeShift.cs`
- [x] T006 [US1] Implement press, move, release, cancel, hover cursor, orange line, ghost line and read-out in `src/managed/Nota.App/ArrangementView.AutoRangeMove.cs`
- [x] T007 [US1] Route the gesture from `src/managed/Nota.App/ArrangementView.AutoEditor.cs` and add strings to `src/managed/Nota.Application/Localization/en.json`
- [x] T008 [US1] Check the gesture by pointer on a track and the master: move, one undo, Esc, click, stepped lane, in `tests/Nota.ModularUiTest/EnvelopeEditingChecks.cs`

## Phase 4: User Story 2 - Hear a clip envelope while dragging it (P2)

**Goal**: point drag, bend and Line tool are live, with one undo step and a clean Esc (FR-008…FR-012)

**Independent test**: hold a point over a playing clip; the level changes before release

- [x] T009 [P] [US2] Unit-test `LiveEnvelopeEdit` against an engine in `tests/Nota.SmokeTest/EnvelopeEditingTests.cs`: one step, none for a no-op, cancel, redo branch kept, foreign change; and hear a change during playback for audio Volume and Pan and MIDI Volume and Velocity
- [x] T010 [US2] Move the Line tool's envelope maths to `src/managed/Nota.Application/Editing/EnvelopeLine.cs`
- [x] T011 [US2] Make point drag, bend and Line live in `src/managed/Nota.App/AudioClipEditorView.cs`, with the value read-out, Esc and capture loss (R6)
- [x] T012 [US2] Do the same in `src/managed/Nota.App/ClipEditorView.cs`, and route Esc to it in `src/managed/Nota.App/MainWindow.Input.cs`
- [x] T013 [US2] Check both editors by pointer: engine changed before release, one undo, Esc, in `tests/Nota.ModularUiTest/EnvelopeEditingChecks.cs`

## Phase 5: User Story 3 - Bend the ADSR stages of an audio clip (P3)

**Goal**: curved attack, decay and release, drawn, played, saved and exported alike (FR-013…FR-019)

**Independent test**: bend a release on the Arrangement clip, save, reopen, export

- [x] T014 [US3] Add the three curves ("−1…1", default 0; a zero-length stage has curve 0) to `ClipAdsr`, `gainAt`, sanitising and split in `src/native/nota.engine/modules/engine/`
- [x] T015 [US3] Extend `NotaClipAdsr` per `contracts/clip-adsr-abi.md` in `src/native/nota.engine/modules/c_abi/`, and mirror it in `src/managed/Nota.Engine/ClipCollection.Audio.cs` and `src/managed/Nota.Engine/Interop/WireTypes.Tracks.cs`
- [x] T016 [P] [US3] Test round trip, clamping and shape natively in `src/native/nota.engine/tests/c_abi/test_c_abi.cpp`
- [x] T017 [US3] Save the curves: format 39 in `src/managed/Nota.Infrastructure/Persistence/{ProjectModel,ProjectMigrations,ProjectService}.cs`
- [x] T018 [US3] Add curves to `GainAt`, and the line hit test and bend, in `src/managed/Nota.Application/Editing/ClipAdsrEditing.cs`, unit-tested in `tests/Nota.UnitTests/Editing/ClipAdsrCurveTests.cs`
- [x] T019 [US3] Extend `src/managed/Nota.App/ClipAdsrKit.cs` (curve handles, drawing, read-out) and share the drag through `src/managed/Nota.App/AdsrGesture.cs`
- [x] T020 [US3] Use it in `src/managed/Nota.App/ArrangementView.LaneControl.cs`: bend, double-click on a bent line, linked clips, Alt-click unchanged
- [x] T021 [US3] Use it in `src/managed/Nota.App/AudioClipEditorView.cs`, and add the Curve column with `src/managed/Nota.App/Controls/CurveCell.cs`
- [x] T022 [US3] Smoke-test rendered shape against the drawn one, split, save and reopen, an old project, warped and unwarped clips, in `tests/Nota.SmokeTest/EnvelopeEditingTests.cs`; check both views by pointer in `tests/Nota.ModularUiTest/EnvelopeEditingChecks.cs`

## Phase 6: Polish

- [x] T023 [P] List the gestures in `src/managed/Nota.Application/Input/ShortcutLayout.cs` (FR-022) and update the editors' hint lines in `src/managed/Nota.Application/Localization/en.json`
- [x] T024 [P] Update `CHANGELOG.md`, `FEATURES.md` and the user docs (`../nota-docs`, EN and RU)
- [x] T025 `clang-format`, `scripts/build-win.ps1`, native tests, and `tests/Nota.ArchitectureTests` with lowered ceilings
- [x] T026 Screenshots before and after for each state, `/speckit-converge`, pull request

## Dependencies

- T002 blocks US2 (and T006 uses the same undo group). T003 blocks T008, T013 and T022.
- US1 and US2 need no engine change. US3 runs T014 → T015 → T017, T018 → T019 → T020, T021.
- The stories are independent of each other.

## Parallel examples

- T004 with T014. T009 with T010. T016 with T018.

## Implementation strategy

US1 alone is the MVP. Each story leaves the app shippable.

## Nota compliance

- [x] SPDX header on every new file; no new dependency
- [x] No allocation, lock or I/O on the audio thread
- [x] C ABI only in `nota_engine.h`; P/Invoke only in `Nota.Engine/Interop`
- [x] `clang-format -i` on changed native files; strict warnings
- [x] Smoke test extended; CHANGELOG entry; DESIGN.md followed

## Phase 7: Convergence

- [x] T027 Move a range by pointer on the master lane and on a stepped lane in `tests/Nota.ModularUiTest/EnvelopeEditingChecks.cs` per FR-006, FR-007 (partial)
- [x] T028 Hold the rendered shape to 0.1 dB of the drawn one above −60 dB in `tests/Nota.SmokeTest/EnvelopeEditingTests.cs` per SC-006 (partial)
