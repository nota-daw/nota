<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Tasks: Advanced envelope editing

**Input**: design documents in `specs/146-advanced-envelope-editing/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md. nota-daw/nota#1435 lands first.

**Tests**: required by the constitution (principle IV); maths in unit tests, gestures in the headless UI run.

## Phase 1: Setup

- [X] T001 Build the stacked base, and confirm `--envelope-editing` passes in `tests/Nota.ModularUiTest` before any change

## Phase 2: Foundational

- [X] T002 [P] Unit-test selection carry-over, moving, separate limits, equal times and 1,000 points in `tests/Nota.UnitTests/Editing/EnvelopeSelectionTests.cs`
- [X] T003 Implement `EnvelopeItem`, `EnvelopeBounds`, `EnvelopeSpan` and `EnvelopeMove` (R1, R2) in `src/managed/Nota.Application/Editing/EnvelopeSelection.cs`
- [X] T004 Move drawing out of the editor into `src/managed/Nota.App/ClipEnvelopeDrawing.cs`, and describe each kind of envelope in `src/managed/Nota.App/ClipEnvelopes.cs`
- [X] T005 Move the target picker and envelope loading out of `src/managed/Nota.App/AudioClipEditorView.cs` into `src/managed/Nota.App/EnvelopeMenus.cs` and `src/managed/Nota.App/ClipEnvelopeEditor.cs` (R9)
- [X] T006 Add the Envelope key scope in `src/managed/Nota.Application/Input/KeyScope.cs`, `src/managed/Nota.App/PreferencesWindow.Shortcuts.cs` and `src/managed/Nota.App/MainWindow.Input.cs` (R4)

## Phase 3: User Story 1 - Select points and move them together (P1)

**Goal**: FR-001…FR-007, FR-009…FR-011, FR-014, FR-024 (selection part), FR-026…FR-029

**Independent test**: frame four points, drag one, compare spacing, undo once

- [X] T007 [US1] Check by pointer and keys on audio Volume and Pan and on a MIDI clip: frame, Shift and Ctrl, group move, limits, one direction, fine, off the grid, arrows, Delete, Esc, click to add, Draw, one undo step, nothing reaching clips or notes, in `tests/Nota.ModularUiTest/EnvelopeSelectionChecks.cs`
- [X] T008 [US1] Implement selecting, the frame, group moves and commands (R2, R3, R5) in `src/managed/Nota.App/ClipEnvelopeEditor.cs`
- [X] T009 [US1] Draw selected points and segments, the dashed frame, the old line and the read-out with position, value and limit in `src/managed/Nota.App/ClipEnvelopeDrawing.cs`
- [X] T010 [US1] Add the move actions in `src/managed/Nota.Application/Input/KeyActionCatalog.cs`, handle keys in `src/managed/Nota.App/EnvelopeKeys.cs`, and route Edit commands in `src/managed/Nota.App/MainWindow.Commands.cs`
- [X] T011 [US1] Host it in `src/managed/Nota.App/AudioClipEditorView.cs`: tools, focus, positions as on the ruler, status line
- [X] T012 [US1] Host it in `src/managed/Nota.App/ClipEditorView.cs`: Draw and Select (FR-002), grid, positions, status line
- [X] T013 [US1] Add the right-click menu with Delete points, Select all, Invert selection and Clear selection in `src/managed/Nota.App/EnvelopeMenus.cs`
- [X] T014 [US1] List the new gestures in `src/managed/Nota.Application/Input/ShortcutLayout.cs` and add strings to `src/managed/Nota.Application/Localization/en.json`

## Phase 4: User Story 2 - Reset one envelope (P1)

**Goal**: FR-020, FR-021, FR-029

**Independent test**: reset Pan with both drawn; Volume is identical; undo once

- [X] T015 [US2] Check both menus, unavailable entries, Reset all as one step and the empty state in `tests/Nota.ModularUiTest/EnvelopeSelectionChecks.cs`
- [X] T016 [US2] Add the Reset menu and its right-click entry in `src/managed/Nota.App/EnvelopeMenus.cs`, beside the picker in `src/managed/Nota.App/AudioClipEditorView.cs` and beside the chip in `src/managed/Nota.App/ClipEditorView.cs`
- [X] T017 [US2] Draw the default line and what plays for an empty envelope in `src/managed/Nota.App/ClipEnvelopeDrawing.cs`
- [X] T018 [US2] Check that a reset clip renders like one never edited, and that edits survive saving, in `tests/Nota.SmokeTest/EnvelopeEditingTests.cs`

## Phase 5: User Story 3 - Stretch, scale and tilt (P2)

**Goal**: FR-008, FR-011, FR-012 · **Independent test**: drag each handle; the far side stays

- [X] T019 [P] [US3] Unit-test stretch, dB and linear scale, silence, tilt, reverse twice, flip and group limits in `tests/Nota.UnitTests/Editing/EnvelopeTransformTests.cs`
- [X] T020 [US3] Implement them (R7) in `src/managed/Nota.Application/Editing/EnvelopeTransform.cs`
- [X] T021 [US3] Add the handles, the anchor mark and their read-outs in `src/managed/Nota.App/EnvelopeHandles.cs` and `src/managed/Nota.App/ClipEnvelopeEditor.cs`
- [X] T022 [US3] Add the Transform section (Anchor, Time, Tilt, Values, Around, Scale in, Reverse time, Flip values) in `src/managed/Nota.App/EnvelopePanel.cs` and host it in both editors
- [X] T023 [US3] Check handles and panel in `tests/Nota.ModularUiTest/EnvelopeSelectionChecks.cs`

## Phase 6: User Story 4 - Work on a stretch of time (P2)

**Goal**: FR-004, FR-013, FR-017, FR-020 · **Independent test**: move a range on a slope without points; the line outside is unchanged

- [X] T024 [P] [US4] Unit-test edges, repeated moves, the clip's ends and reset in `tests/Nota.UnitTests/Editing/EnvelopeRangeTests.cs`
- [X] T025 [US4] Share the cutting code of `src/managed/Nota.Application/Editing/AutomationRangeShift.cs` (`AutomationCut.cs`) and implement `src/managed/Nota.Application/Editing/EnvelopeRange.cs` (R8)
- [X] T026 [US4] Add Shift-drag, the range's look and move, and Reset range in `src/managed/Nota.App/ClipEnvelopeEditor.cs`, `src/managed/Nota.App/ClipEnvelopeDrawing.cs` and `src/managed/Nota.App/EnvelopeMenus.cs`
- [X] T027 [US4] Check it in `tests/Nota.ModularUiTest/EnvelopeSelectionChecks.cs`

## Phase 7: User Story 5 - Copy, paste and duplicate (P2)

**Goal**: FR-015…FR-017 · **Independent test**: paste into another clip; spacing, values and bends match

- [X] T028 [P] [US5] Unit-test replace, merge, clip end, conversion and duplicate in `tests/Nota.UnitTests/Editing/EnvelopeClipboardTests.cs`
- [X] T029 [US5] Implement `src/managed/Nota.Application/Editing/EnvelopeClipboard.cs`
- [X] T030 [US5] Wire the keys, menu, paste position and status texts in `src/managed/Nota.App/EnvelopeCopies.cs`, `src/managed/Nota.App/EnvelopeKeys.cs`, `src/managed/Nota.App/EnvelopeMenus.cs` and `src/managed/Nota.App/ClipEnvelopeEditor.cs`
- [X] T031 [US5] Check it in `tests/Nota.ModularUiTest/EnvelopeSelectionChecks.cs`

## Phase 8: User Story 6 - Read and set exact values (P2)

**Goal**: FR-015, FR-022, FR-023, FR-030 · **Independent test**: type −6 with three points selected

- [X] T032 [P] [US6] Unit-test segment types, Mixed, relative entry and typed positions in `tests/Nota.UnitTests/Editing/EnvelopeSegmentsTests.cs`
- [X] T033 [US6] Implement `src/managed/Nota.Application/Editing/EnvelopeSegments.cs`, and bend all selected segments in `src/managed/Nota.App/ClipEnvelopeEditor.cs`
- [X] T034 [US6] Add the Points section (Position, Value, Line, Curve) in `src/managed/Nota.App/EnvelopePointsSection.cs`, its fields in `src/managed/Nota.App/EnvelopeFields.cs` and typed positions in `src/managed/Nota.App/ClipEditor/EnvelopeRuler.cs`
- [X] T035 [US6] Check it in `tests/Nota.ModularUiTest/EnvelopeSelectionChecks.cs`

## Phase 9: User Story 7 - Insert a shape (P3)

**Goal**: FR-017, FR-018 · **Independent test**: insert each shape in both modes and compare with the preview

- [X] T036 [P] [US7] Unit-test the shapes and both modes in `tests/Nota.UnitTests/Editing/EnvelopeShapesTests.cs`
- [X] T037 [US7] Implement `src/managed/Nota.Application/Editing/EnvelopeShapes.cs`
- [X] T038 [US7] Add the Shapes section and the preview in `src/managed/Nota.App/EnvelopePanel.cs` and `src/managed/Nota.App/ClipEnvelopeDrawing.cs`, and check them in `tests/Nota.ModularUiTest/EnvelopeSelectionChecks.cs`

## Phase 10: User Story 8 - Clean up a dense envelope (P3)

**Goal**: FR-018, FR-019 · **Independent test**: simplify 200 points; ends and protected points stay

- [X] T039 [P] [US8] Unit-test the tolerance, ends and protected points in `tests/Nota.UnitTests/Editing/EnvelopeCleanUpTests.cs`
- [X] T040 [US8] Implement `src/managed/Nota.Application/Editing/EnvelopeCleanUp.cs`
- [X] T041 [US8] Add the Clean up section in `src/managed/Nota.App/EnvelopePanel.cs` and check it in `tests/Nota.ModularUiTest/EnvelopeSelectionChecks.cs`

## Phase 11: Polish

- [X] T042 Offer the envelope commands in the palette (FR-025) in `src/managed/Nota.Application/Palette/CommandCatalog.cs` and `src/managed/Nota.App/MainWindow.Commands.cs`
- [X] T043 [P] Update `CHANGELOG.md`, `FEATURES.md` and the user docs (EN + RU)
- [X] T044 [P] Register new types in `tests/Nota.ArchitectureTests/Inventory/` and lower the ceilings in `tests/Nota.ArchitectureTests/Baseline.json`
- [ ] T045 Run every gate in `scripts/build-win.ps1` and the by-hand list in `specs/146-advanced-envelope-editing/quickstart.md`

## Nota compliance

- [X] AGPL SPDX header on every new source file; no new dependency
- [X] No native change and no new `nota_*` import, so AR-4…AR-7 and the native gates are not touched
- [X] User-visible change recorded in `CHANGELOG.md` `[Unreleased]`
- [ ] UI follows `DESIGN.md`; smoke test green

## Dependencies

- Phase 2 blocks everything. US1 blocks US3…US8: they act on a selection. US2 needs only Phase 2.
- US3, US4 and US5 are independent of each other. US6 shares `EnvelopePanel.cs` with US3, US7 and US8, so these four go one after another.

## Parallel example

T019, T024 and T028 are separate test files over pure maths and can be written together.

## Strategy

MVP is US1 + US2, the issue's two core requests. Each later phase leaves a working editor.
