# Tasks: Pattern step sequencer for every MIDI track

**Input**: [plan.md](plan.md), [spec.md](spec.md), [data-model.md](data-model.md), [contracts/pattern-ui.md](contracts/pattern-ui.md), [research.md](research.md)
**Tests**: required by the constitution (IV) and the plan. Logic tests go in `tests/Nota.SmokeTest/PatternGridTests.cs`.

## Phase 1: Setup

- [x] T001 Create the folders `src/managed/Nota.Presentation/Pattern/` and `src/managed/Nota.App/Pattern/`. Every new file starts with the two-line AGPL SPDX header.

## Phase 2: Foundational (blocks every story)

- [x] T002 [P] `StepResolution` in `src/managed/Nota.Presentation/Pattern/StepResolution.cs`:
  - the 8 ids and beats `1/4=1, 1/8=1/2, 1/16=1/4, 1/32=1/8, 1/4T=2/3, 1/8T=1/3, 1/16T=1/6, 1/32T=1/12`;
  - `StepCount(len)` with a partial last step;
  - `StepOf(beat)`, `BeatOf(step)` and `NoteLength(step, len)`;
  - `OnGrid(beat)` with "±1/64 beat" tolerance;
  - `Parse` / `Id`, and `DetectOrder` (1/4, 1/4T, 1/8, 1/8T, 1/16, 1/16T, 1/32, 1/32T).
- [x] T003 [P] `PatternNoteEdits` in `src/managed/Nota.Presentation/Pattern/PatternNoteEdits.cs`. Pure functions over `List<NotaNote>` per the data-model table:
  - Toggle, Paint, SetVelocity, Accent, Repitch, RemoveRow, Clear, Unmapped, and `CellsOf(pitch, res, len)` giving a step → note indices map plus the off-grid flags;
  - default velocity 0.78, accent 1.0, accent floor 0.95.
- [x] T004 `PatternGridTests` scaffold in `tests/Nota.SmokeTest/PatternGridTests.cs`, registered in `tests/Nota.SmokeTest/Program.cs` next to the other `Run*` checks. Cover:
  - step counts for all 8 resolutions on a 4-beat clip (16 / 8 / 12 / 4 for 1/16, 1/8, 1/8T, 1/4 — SC-002);
  - the partial step on 3 beats at 1/8T;
  - Toggle and Paint add and remove;
  - Clear leaves other pitches (SC-006).

## Phase 3: User Story 1 — any instrument, own rows (P1) 🎯 MVP

**Independent test**: quickstart steps 2–3.

- [x] T005 [P] [US1] `PatternRow` record and `RowBuilder` in `src/managed/Nota.Presentation/Pattern/PatternRow.cs`. Build order:
  1. Drum Rack pads (`DrumPads.Scan`, shared notes collapsed, names applied);
  2. saved rows;
  3. one row per distinct pitch in the clip;
  4. the GM starter set: 36 Kick, 38 Snare, 39 Clap, 42 Closed hat, 45 Low tom, 46 Open hat, 49 Crash, 51 Ride.

  Pitch must be unique. "A name is trimmed, and an empty name clears the custom name. A name is capped at 48 characters."
- [x] T006 [US1] `PatternRowStore` in `src/managed/Nota.Presentation/Pattern/PatternRowStore.cs`:
  - per-track state by track id (`Rows`, `Names`, `Resolutions`, `LastPicked`);
  - add, remove, rename and repitch row metadata with duplicate-pitch refusal;
  - `Save(bundleDir, indexOf)` / `Load(bundleDir, idAt)` for `pattern-rows.json` (version 1, absent when empty, newer or corrupt files ignored, an out-of-range index skipped, never throws).
- [x] T007 [US1] Tests in `tests/Nota.SmokeTest/PatternGridTests.cs`:
  - RowBuilder for all four sources;
  - duplicate pitch refused;
  - Repitch moves only that pitch;
  - RemoveRow deletes only that pitch;
  - Unmapped count;
  - sidecar round trip through a temp dir, including the absent, corrupt and newer-version cases.
- [x] T008 [US1] `PatternRowHeader` in `src/managed/Nota.App/Pattern/PatternRowHeader.cs`, per the contract "Row header" section:
  - swatch, name with the custom dot, pitch, step count and resolution chip;
  - press and hold auditions with `TrackNoteOn` / `TrackNoteOff`, released on capture loss and on rebuild;
  - double-click renames in place;
  - context menu Rename · Pitch ▸ · Detect resolution · Remove row, where a Drum Rack offers only Rename and Detect.
- [x] T009 [US1] Replace `src/managed/Nota.App/DrumPatternView.cs` with `src/managed/Nota.App/Pattern/PatternView.cs` and `PatternView.Header.cs`:
  - keep the constructor contract `(engine, trackId, title, get, set, length, setLive)` plus `Changed`, `Reload()`, `SetPlayhead()` and `TrackId`;
  - the header holds the title, the summary, "N notes on other pitches · Add rows", Clear and the bar pages;
  - **+ Add row** sits under the rows on non-rack tracks;
  - the empty state is used only on a Drum Rack with no pads.
- [x] T010 [US1] Tab gate in `src/managed/Nota.App/MainWindow.Detail.cs`:
  - `PatternTarget` accepts any MIDI clip or Session MIDI slot;
  - `SyncClipTab` shows Pattern on tracks that take MIDI clips and hides it on audio, return, group and master;
  - `BuildPatternView` creates `PatternView`;
  - rename the `DrumPatternView` references in `MainWindow.axaml.cs` and `MainWindow.DetailWindow.cs`;
  - remove `IsDrumRackTrack` from the gate and keep it for the row source.
- [x] T011 [US1] Sidecar wiring in `src/managed/Nota.App/MainWindow.Files.cs`: call `PatternRowStore.Save` / `Load` next to `Timeline.SaveTrackView` / `LoadTrackView`, and reset the store on New project.

## Phase 4: User Story 2 — per-row resolution (P1)

**Independent test**: quickstart steps 4–5.

- [x] T012 [P] [US2] `ResolutionDetector` in `src/managed/Nota.Presentation/Pattern/ResolutionDetector.cs`:
  - the coarsest resolution in `DetectOrder` on which every note start fits `OnGrid`;
  - the fallback is 1/16;
  - `Choose(remembered, notes, lastPicked)` implements research R2.
- [x] T013 [US2] Tests in `tests/Nota.SmokeTest/PatternGridTests.cs`:
  - detection for straight and triplet grooves, a four-on-the-floor kick at 1/4, humanised ±1/100 beat, and the fallback;
  - `Choose` keeps a fitting remembered value and overrides one that does not fit (SC-003);
  - a resolution switch changes no note (SC-006).
- [x] T014 [US2] `PatternLane` in `src/managed/Nota.App/Pattern/PatternLane.cs`, a custom-drawn `Control` for all rows:
  - steps placed by time over one shared width, with a 2 px gap, `Radius.Cell`, and beat shading;
  - lit wash plus velocity fill, off-grid marks, and a playhead line drawn in `Accent`;
  - tokens only, per the contract "Drawing" section;
  - rows of different heights via `Settings.PatternRowHeight`;
  - paging keeps the finest row at a minimum width of 10 px per step.
- [x] T015 [US2] Resolution chip menu in `PatternRowHeader.cs`: the eight resolutions in two groups with step counts, then Detect from notes and Apply to all rows. Picking one stores it in `PatternRowStore` and sets `LastPicked`.
- [x] T016 [US2] The **All rows** segment group and More menu in `PatternView.Header.cs`, plus `SetPlayhead` stepping each row at its own resolution in `PatternLane.cs`.

## Phase 5: User Story 3 — velocity in the steps (P2)

**Independent test**: quickstart step 6.

- [x] T017 [US3] Velocity gestures in `src/managed/Nota.App/Pattern/PatternLane.cs`:
  - Shift-press with a vertical drag sets velocity from the height (1–127) and shows a `Velocity N` tooltip;
  - Shift-press on an empty step adds a note;
  - a sideways Shift-drag is a brush along the same row;
  - a Shift-click without movement toggles the accent;
  - Ctrl/⌘ + wheel nudges ±4/127 per notch, with one undo step per gesture closed 400 ms after the last notch.

  The first edit of a gesture goes through `set` and the rest through `setLive`.
- [x] T018 [US3] Remove the velocity lane code paths (none remain in the new view) and add a test in `tests/Nota.SmokeTest/PatternGridTests.cs` that `SetVelocity` on an empty step adds a note and on a lit step changes only velocity.

## Phase 6: User Story 4 — paint by dragging (P2)

**Independent test**: quickstart step 7.

- [x] T019 [US4] Paint stroke in `src/managed/Nota.App/Pattern/PatternLane.cs`:
  - press captures the pointer;
  - the first step decides on or off;
  - each move hit-tests the (row, step) under the pointer and fills every step crossed since the last move, so a fast drag skips none;
  - release or capture loss ends the stroke;
  - one undo step per stroke.
- [x] T020 [US4] Test in `tests/Nota.SmokeTest/PatternGridTests.cs`: Paint over a step range across two resolutions gives the expected notes, and painting a lit step on again is idempotent.

## Phase 7: Polish & cross-cutting

- [x] T021 [P] Localisation: add the `pattern.*` keys to `src/managed/Nota.Application/Localization/en.json` (header, menus, GM names, tooltips, status messages) and drop the unused `drum_pattern.*` keys. No literal strings stay in the views.
- [x] T022 [P] Preference: `PatternRowHeight` (Compact / Normal / Tall, default Normal) in `src/managed/Nota.Application/Settings.cs`, plus the Rows segment in the header.
- [x] T023 [P] Gestures on the Shortcuts screen in `src/managed/Nota.Application/Input/ShortcutLayout.cs`, following the nota-shortcuts skill.
- [x] T024 [P] `CHANGELOG.md` `[Unreleased]` entries (Added / Changed / Fixed) and the FEATURES.md "Pattern (step sequencer)" entry, following the nota-features skill.
- [ ] T025 Run `scripts/build-win.ps1`: the smoke test must pass, including `DesignTokenCheck`.
- [ ] T026 Check in the app (quickstart 2–10): all four themes, a Drum Rack project from 0.62, and a plug-in track. Take before and after screenshots for the PR.
- [x] T027 Run `/speckit-converge` until it reports Converged. The user docs (`nota-docs`, sibling repo) are noted for the PR.

## Dependencies

- Phase 2 must finish before every story.
- US1 (T005–T011) comes before US2's UI tasks (T014–T016), because the lane lives in `PatternView`.
- T012 and T013 can run in parallel with US1.
- US3 (T017–T018) and US4 (T019–T020) need T014. They touch the same file, so they run one after the other.
- Polish T021–T024 can run in parallel once the views exist.

## Parallel examples

- T002 ∥ T003. Then T005 ∥ T012.
- T021 ∥ T022 ∥ T023 ∥ T024.

## Implementation strategy

The MVP is Phases 1–3: the Pattern tab on any instrument with its own rows, still at one resolution. Then US2, the issue's headline. US3 and US4 finish the grid. All of it ships as one PR for #665.

## Phase 8: Convergence

- [x] T028 Make the default row height fit a typical 8-row kit in the default 260 px docked panel without scrolling (the default `Normal` step height plus gap currently fits about 5 rows under the header and ruler); adjust the Compact / Normal / Tall values in `src/managed/Nota.App/Pattern/PatternView.Header.cs`, `PatternView.cs` and the `Settings.PatternRowHeight` default in `src/managed/Nota.Application/Settings.cs` per FR-021 (partial)
- [x] T029 Shift-click without movement on an unlit step places the note at the pointer-height velocity instead of the accent velocity; lit steps keep the accent toggle, in `src/managed/Nota.App/Pattern/PatternLane.cs` `OnPointerReleased` per FR-014 / US3/AC3 (partial)
- [ ] T030 Check in the app: Ember Graphite and Ember Paper themes, a Drum Rack project saved by 0.62 (same rows, colours and lit steps), and a VST3 instrument track programmed without routing; take before/after screenshots for the PR per T026 / FR-020 / SC-001 / SC-007 (missing)
- [ ] T031 Get a green full smoke test: locally it is blocked by the factory preset test's memory use (nota-daw/nota#1194) and VST3 render-pool timing checks; confirm on CI per T025 (partial)
- [x] T032 Update the user docs in `../nota-docs` (EN + RU) for the Pattern tab on every MIDI track, per-row resolution and in-step velocity, via the nota-docs skill per T027 (missing)
- [x] T033 Replace the comments that still describe Pattern as Drum Rack-only in `src/managed/Nota.App/MainWindow.axaml.cs` (lines 68, 406) and `src/managed/Nota.App/MainWindow.Detail.cs` (lines 290, 358, 1768) per FR-001 (partial)
- [x] T034 Seed non-rack rows as every semitone of the octaves the clip's notes span, C2–B2 when empty (no GM drum names) in `src/managed/Nota.Presentation/Pattern/PatternRow.cs` per FR-002
- [x] T035 Add a per-track Pattern scale (key + mode, off by default) that folds rows outside it, saved in the pattern-rows sidecar and the project fingerprint, in `src/managed/Nota.Presentation/Pattern/PatternRowStore.cs`, `src/managed/Nota.App/Pattern/PatternView.cs` and `PatternView.Header.cs` per FR-022
- [x] T036 Add a per-row clear button (hover ×) and a **Clear row** menu item in `src/managed/Nota.App/Pattern/PatternRowHeader.cs` per FR-023
- [x] T037 Cover the new seed, scale fold, scale sidecar round-trip, fingerprint and Add-row-in-scale in `tests/Nota.SmokeTest/PatternGridTests.cs`
- [x] T038 Paint a new step at the velocity of the click's height and keep a paint stroke on its starting row in `src/managed/Nota.App/Pattern/PatternLane.cs` per FR-016
- [x] T039 Widen the step gap (4 px, 7 px at a beat) in `src/managed/Nota.App/Pattern/PatternLane.cs`; default the rows to Tall and remove Compact in `PatternView.Header.cs`, `PatternView.cs`, `src/managed/Nota.Application/Settings.cs` and `en.json` per FR-021
- [x] T040 Row mute / solo through the notes' mute flag: `RowMuted`, `RowSoloed`, `SetMuted`, `Solo` in `src/managed/Nota.Presentation/Pattern/PatternNoteEdits.cs`, `ToggleMute` / `ToggleSolo` / keep-muted on paint in `src/managed/Nota.App/Pattern/PatternView.cs`, the M / S keys in `PatternRowHeader.cs`, grey muted steps in `PatternLane.cs`, tests in `tests/Nota.SmokeTest/PatternGridTests.cs` per FR-024
