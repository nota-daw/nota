<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/. -->
# Tasks: MIDI Map tab redesign

**Input**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md),
[data-model.md](data-model.md), [quickstart.md](quickstart.md), [mockup.html](mockup.html)

**Format**: `[P]` can run beside its neighbours. `[US1]`…`[US4]` is the user story.
`App/` stands for `src/managed/Nota.App/`.

## Phase 1: Setup

- [x] T001 Build the native engine and the solution in this worktree
- [x] T002 Take "before" pictures of the tab with the current code

## Phase 2: Shared parts

- [x] T003 Add the `Shell` look, direction and vertical drag to `App/Controls/RangeSliderTrack.cs`; the device look is unchanged
- [x] T004 [P] Add the new texts to `src/managed/Nota.Application/Localization/en.json` and remove the unused one

## Phase 3: See what is mapped (US1)

- [x] T005 [US1] Write `App/MidiMap/MidiMapContents.cs`: groups, order, source and target texts, device names
- [x] T006 [US1] Write `App/MidiMap/MidiMapGroupView.cs`: heading with colour, name and count, kept in view while scrolling
- [x] T007 [US1] Write `App/MidiMap/MidiMapView.cs`: header, list, footer, refresh; pass tracks and the suspended check through `App/BrowserView.cs` and `App/MainWindow.axaml.cs`

## Phase 4: Adjust a mapping (US2)

- [x] T008 [US2] Write `App/MidiMap/PercentValue.cs`: drag, fine drag, typing
- [x] T009 [US2] Write `App/MidiMap/MidiMapRow.cs`: range, Invert, delete

## Phase 5: Narrow browser (US3)

- [x] T010 [US3] Lay the row out at the three widths, also with the largest Text size

## Phase 6: First mapping (US4)

- [x] T011 [US4] Add the three steps to the empty tab and record the exception in `DESIGN.md`

## Phase 7: Checks and documents

- [x] T012 Write `tests/Nota.ModularUiTest/MidiMapChecks.cs` for grouping, source types, names that change, editing, delete, widths and the empty tab; add `--midi-map` to the three build scripts
- [x] T013 [P] Update `CHANGELOG.md`, `FEATURES.md` and the user docs (English and Russian)
- [ ] T014 Run everything in `scripts/build-win.ps1` and the architecture check on changed files
- [x] T015 Take "after" pictures and compare them with the mockup
