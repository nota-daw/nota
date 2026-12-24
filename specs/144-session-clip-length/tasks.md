# Tasks: Session clip length you can find and set freely

**Input**: Design documents from `specs/144-session-clip-length/`

**Prerequisites**: plan.md, spec.md, research.md, quickstart.md, mockup.html

**Tests**: unit tests for the length arithmetic; headless UI checks for the toolbar switch.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to

## Phase 1: Foundation

- [x] T001 Add `SessionClipLength` (MinBeats, MaxBars, InRange, Doubled, Halved, Presets) in `src/managed/Nota.Application/Editing/SessionClipLength.cs`
- [x] T002 [P] Unit tests in `tests/Nota.UnitTests/Editing/SessionClipLengthTests.cs`: range edges, 3/4 meter, double / halve at the bounds, presets
- [x] T003 [P] Strings in `src/managed/Nota.Application/Localization/en.json`: `session.inspector.length_presets`, `session.grid.double_length`, `session.grid.halve_length`

## Phase 2: User Story 1 — drag a Session clip's end (P1) 🎯

- [x] T004 [US1] `PianoRollView.CommitEndTrim`; `RulerLane` hit-test / drawing / release take the end-only hook (`src/managed/Nota.App/PianoRollView.cs`)
- [x] T005 [US1] Wire `CommitEndTrim` for the Session roll and add the range check to `SessionGeometry.Resize`; refresh the Clip panel after a drag (`src/managed/Nota.App/MainWindow.Detail.cs`)

## Phase 3: User Story 2 — type any length in the inspector (P1)

- [x] T006 [US2] Length well = `ClipBeatField` + ▾ preset chip using `SessionClipLength.Presets`, range-checked setter (`src/managed/Nota.App/SessionView.Inspector.cs`)

## Phase 4: User Story 3 — Double / Halve from the slot menu (P2)

- [x] T007 [US3] *Double length* / *Halve length* group in the filled MIDI slot menu (`src/managed/Nota.App/SessionView.Grid.cs`)

## Phase 5: User Story 4 — no dead Envelopes switch (P2)

- [x] T008 [US4] Hide the Notes | Envelopes switch when the editor has no clip envelope (`src/managed/Nota.App/ClipEditorView.cs`, `MidiClipToolbar.cs` if its layout needs it)
- [x] T009 [US4] UI check: switch hidden for a Session-style editor, shown for an arrangement clip (`tests/Nota.ModularUiTest/MidiToolbarChecks.cs`)

## Phase 6: User Story 5 — docs (P3) and polish

- [x] T010 [P] [US5] CHANGELOG `[Unreleased]`, FEATURES.md (nota-features)
- [x] T011 [P] [US5] nota-docs Session view page, EN + RU (nota-docs)
- [ ] T012 Build (`scripts/build-windows` sibling of `scripts/build.sh`), unit tests, UI checks; run quickstart manual steps in the app where possible
- [x] T013 Re-check the Nota Compliance Checklist in spec.md (SPDX header on new files, no native code)

> T012: the managed build and the unit tests pass locally; the native build, the smoke test
> and the headless UI checks could not run on the author's machine (disk full) and are left
> to CI. T011 is in nota-daw/nota-docs on `docs/315-session-clip-length`.

## Dependencies

T001 → T002, T005, T006, T007. T003 → T006, T007. T004 → T005. T008 → T009. T010–T013 last.
