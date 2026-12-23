<!-- SPDX-License-Identifier: AGPL-3.0-only -->
# Tasks: The clip's wave as it sounds

**Input**: [`spec.md`](spec.md), [`plan.md`](plan.md). Needs specs/146 (nota-daw/nota#116).

## Phase 1: Foundational

- [X] T001 [P] Unit-test `ClipLoudness`: no points, before, between and after points, bends, equal times, ADSR × Volume, loops in `tests/Nota.UnitTests/Editing/ClipLoudnessTests.cs`
- [X] T002 Implement `ClipLoudness` in `src/managed/Nota.Application/Editing/ClipLoudness.cs`

## Phase 2: User Story 1 - See what the volume does to the wave (P1)

- [X] T003 [US1] Check in `tests/Nota.ModularUiTest/ClipShapeChecks.cs`: wave heights, live drag and cancel in both views, Pan, trimmed clip, loop, undo
- [X] T004 [US1] Put the envelope over the played region and fit it in Envelope mode, in `src/managed/Nota.App/AudioClipEditorView.cs`
- [X] T005 [US1] Shape the wave and draw the outline in `src/managed/Nota.App/AudioClipEditorView.cs`
- [X] T006 [US1] Shape arrangement waves (plain, stereo, loop, resize) in `src/managed/Nota.App/StereoWaveforms.cs` and `src/managed/Nota.App/ArrangementView.LaneControl.cs`
- [X] T007 [US1] Follow the editor live in `src/managed/Nota.App/ClipEditorLink.cs`
- [X] T008 [US1] Compare drawn loudness with rendered audio in `tests/Nota.SmokeTest/EnvelopeEditingTests.cs`

## Phase 3: User Story 2 - One place for everything that shapes the clip (P1)

- [X] T009 [US2] Check the list, reset, panel title, tools and faint lines in `tests/Nota.ModularUiTest/ClipShapeChecks.cs`, and reach ADSR through the list in the existing checks
- [X] T010 [US2] Put ADSR into the list and Reset in `src/managed/Nota.App/EnvelopeMenus.cs`; remove the tab in `src/managed/Nota.App/AudioClipEditorView.cs`
- [X] T011 [US2] Draw the other line faintly with its name, and turn off tools that do nothing in `src/managed/Nota.App/ClipToolPalette.cs`

## Phase 4: User Story 3 - Clips with a filled title band (P2)

- [X] T012 [US3] Check band, name contrast in all themes, short rows, selection and ADSR hit areas in `tests/Nota.ModularUiTest/ClipShapeChecks.cs`
- [X] T013 [US3] Draw the band in `src/managed/Nota.App/ArrangementView.LaneControl.cs`

## Phase 5: Polish

- [X] T014 CHANGELOG, FEATURES.md, DESIGN.md, `tests/Nota.ArchitectureTests/Inventory/clip.tsv`
- [X] T015 Unit, UI, smoke and architecture runs; screenshots in both Studio themes
- [X] T016 Open the GitHub issue: [#1456](https://github.com/nota-daw/nota/issues/1456)
- [X] T017 User docs EN and RU in `../nota-docs`
