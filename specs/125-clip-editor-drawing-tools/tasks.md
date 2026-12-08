---

description: "Tasks for 125 — clip editor drawing tools and a lighter layout"
---

# Tasks: Clip editor drawing tools and a lighter layout

**Input**: Design documents from `specs/125-clip-editor-drawing-tools/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/ui-contract.md](contracts/ui-contract.md), [quickstart.md](quickstart.md)

**Tests**: The spec asks for none explicitly, but constitution IV (verification gate) and the
plan require the pure layout and stroke code to be driven by `tests/Nota.SmokeTest`. Those
smoke-test tasks are included; there are no UI automation tests.

**Organization**: by user story, grouped into the three pull requests from plan.md. US6 (P2)
ships in PR 1 with the layout, so it comes before US3 (P1) in execution order.

| PR | Phases | Stories | Closes |
|---|---|---|---|
| PR 1 — Layout | 1, 2, 3, 4, 5, 5b | US1, US2, US6, US7 | Refs #1224 |
| PR 2 — Select, Draw, Erase, bend | 6, 6b | US3, US9, US8 (Select/Draw/Erase) | Refs #1224, Closes #554 |
| PR 3 — More tools | 7, 8, 8b, 9 | US4, US5, US8 (Paint/Line) | Closes #1224 |

Tasks T072–T085 were added after the first task list (Track-mode strip, MPE expression,
segment bend); they keep their numbers so the earlier IDs do not move.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: the user story from spec.md (US1…US6)

## Path conventions

- Managed app: `src/managed/Nota.App/`, `src/managed/Nota.Application/`
- Smoke test: `tests/Nota.SmokeTest/`
- Every new `.cs` file starts with the two-line AGPL-3.0-only SPDX header and a comment
  saying why the file exists (constitution III, V).
- All new user-visible text: a key in `src/managed/Nota.Application/Localization/en.json`,
  read through `Loc.T` / `Loc.F`, sentence case. All colours through `NotaPalette` (no
  literals, no snapshots), sizes through `NotaSize` / `NotaSpace` / `NotaRadius`, icons through
  `Glyph` (DESIGN.md non-negotiables).

---

## Phase 1: Setup (PR 1)

**Purpose**: branch and baseline

- [X] T001 Confirm #1224 carries `approved` (`gh issue view 1224 --repo nota-daw/nota`) and work on `feat/clip-editor-drawing-tools-1224` (branched from `origin/develop`, holds `specs/125-clip-editor-drawing-tools/`) for PR 1
- [ ] T002 Run `scripts/build-win.ps1` (or `scripts/build.sh` / `scripts/build-linux.sh`) on the untouched branch and record that the smoke test is green as the baseline
- [ ] T003 [P] Take "before" screenshots of the MIDI and audio clip editors (docked, 300 px and full height) for the PR evidence the nota-pr skill asks for; keep them outside the repo

---

## Phase 2: Foundational (PR 1, blocks every story)

**Purpose**: settings, glyphs and the pure panel layout that every story builds on

- [X] T004 Add settings to `src/managed/Nota.Application/Settings.cs`: `ClipPanelSide` (enum `Left` | `Right`, default `Left`), `MidiClipPanelShown` / `AudioClipPanelShown` (bool, default `true`), `MidiClipPanelSection` (default `Notes`; values Clip, Notes, Scale, Display, Generate) and `AudioClipPanelSection` (default `Clip`; values Clip, Playback, Warp, Display), each with a change event like `PianoRollAudition`
- [X] T005 [P] Add `GlyphKind` entries with one-line comments and their paths on the 24-unit grid in `src/managed/Nota.App/Controls/Glyph.cs`: `PanelLeft`, `PanelRight`, `SectionClip`, `SectionNotes`, `SectionScale`, `SectionDisplay`, `SectionGenerate`, `SectionPlayback`, `SectionWarp` (shapes as in the mockup's rail)
- [X] T006 [P] Create the pure layout `src/managed/Nota.App/ClipEditor/PanelSections.cs` (no Avalonia): `Plan Choose(ReadOnlySpan<double> sectionHeights, int pickedIndex, int generateIndex, double available, double gap, ReadOnlySpan<double> secondaryHeights)` returning `Stack`, `Single` or `SingleWithOverflow` per data-model.md § PanelSections — Generate never stacks; invariant: no plan needs scrolling at an available height ≥ 240 px
- [X] T007 [P] Add `PanelSections` cases to `tests/Nota.SmokeTest/ClipEditorTests.cs` (tall → Stack, short → Single, very short → SingleWithOverflow, Generate picked → Single, heights scaled by +2 pt text) and link `ClipEditor/PanelSections.cs` into the smoke-test project the way `PanelColumns.cs` is linked today
- [X] T008 Add the new localisation keys to `src/managed/Nota.Application/Localization/en.json` for the panel (section names, "Hide the panel", "Show the panel", "More…", "Clip panel", "Left", "Right"), the Hear toggle ("Hear" / "Silent" or the copy the label check accepts) and the status line

**Checkpoint**: settings, glyphs and `PanelSections` exist and the smoke test is green.

---

## Phase 3: User Story 1 — A clip editor on one header row (Priority: P1) 🎯 MVP

**Goal**: one header row for MIDI and audio; the settings strip, the Tools column and the
audio inspector columns become side-panel sections; a status line under the editor.

**Independent Test**: open a MIDI and an audio clip; one header row; every row of spec
FR-030 is reachable in its new home; hint and selection summary are in the status line.

- [X] T009 [US1] Create `src/managed/Nota.App/ClipEditor/ClipStatusLine.cs`: a 26 px flat bar (`Panel` fill, `Seam` top rule) with the left text (hint, ink 3) and the right text (selection summary or file details, ink 3), both trimmed with a tooltip
- [X] T010 [US1] Create `src/managed/Nota.App/ClipEditor/ClipSidePanel.cs`: a control holding a section rail (38 px, icon buttons 28 px using the picked look for the current section, a rule before Generate, a hide button at the foot) and a content host that lays out the section controls with `PanelSections.Choose` from their measured heights; it exposes `Picked`, `PickedChanged`, `Side` and reads `ClipPanelSide`; the rail sits on the outer edge for either side
- [X] T011 [US1] Rework `ClipEditorKit.Header` in `src/managed/Nota.App/ClipEditorKit.cs` to one row: clip cell, modes, a slot for the tool palette and its options (empty in PR 1), flex, right-hand controls; drop the `inspector` / `flow` / `cellW` width-reservation parameters and the `Inspector()` / `Sections()` helpers that only `ColumnFlow` used
- [X] T012 [US1] Split `src/managed/Nota.App/ClipPropsView.cs` into two section controls — Clip (Clip | Track, Start, Length, Loop and its length) and Notes (velocity read-out for the selection, Quantize step + Quantize + Strength, Transpose − value +) — keeping every handler and read-out as it is; the selection summary text moves to the status line
- [X] T013 [US1] Turn `src/managed/Nota.App/MidiToolsView.cs` into the Generate section: Generate | Transform, the tool list as a dropdown, parameters, seed, Replace | Add, Apply, Revert, Defaults, all behaviour unchanged; preview starts when the Generate section is shown and drops when it is hidden (today's `SetActive` rule)
- [X] T014 [US1] Rebuild `src/managed/Nota.App/ClipEditorView.cs`: one-row header (Notes | Envelopes, snap chip, scale chip, Fit, Hear, panel toggle), `ClipSidePanel` with Clip, Notes, Scale (Fold, Remove out of scale, scale on/key/mode mirror), Display (articulation colours) and Generate, `ClipStatusLine` with the note-grid hint and the selection summary; remove the Tools toggle and the settings strip; Envelopes still hides Generate's preview
- [X] T015 [US1] Merge the scale switch, key and mode into one header chip in `src/managed/Nota.App/ClipEditorView.cs` (switch toggles; the rest opens a menu with key and mode), replacing `ScaleControls()`'s row of four controls
- [X] T016 [US1] Rebuild the audio editor frame in `src/managed/Nota.App/AudioClipEditorView.cs`: one-row header (Sample | Envelope | ADSR, snap chip, a Warp chip with switch and tempo, Fit, panel toggle), `ClipSidePanel` with Clip, Playback, Warp and Display sections from today's inspector, `ClipStatusLine` with the file details and "Snap needs Warp"; Start and Length on separate rows
- [X] T017 [US1] Delete `src/managed/Nota.App/ClipPanelColumns.cs` and `src/managed/Nota.App/ClipEditor/PanelColumns.cs`, remove their smoke-test cases from `tests/Nota.SmokeTest/ClipEditorTests.cs`, and fix every remaining reference (`git grep -n "ColumnFlow\|SectionColumns\|PanelColumns"` must be empty)
- [ ] T018 [US1] Check the editor in the detached detail window (`src/managed/Nota.App/DetailWindow.cs`), on a Session slot and in multi-clip editing: header, panel and status line follow the active clip as the old header did (`OnActiveClipChanged`)
- [x] T019 [US1] Walk the FR-030 table in `specs/125-clip-editor-drawing-tools/spec.md` control by control in the running app and tick each off in the PR description; any control without a home blocks the PR

**Checkpoint**: both editors have one header row; nothing is lost; panel stacks (no rail
switching needed yet at full height).

---

## Phase 4: User Story 2 — A side panel that never scrolls (Priority: P1)

**Goal**: rail switching at short heights, panel side setting, remembered state.

**Independent Test**: resize the docked editor from tallest to shortest (also at Text size
+2): no scroll bar, every control reachable; switch Left/Right in Preferences.

- [X] T020 [US2] In `src/managed/Nota.App/ClipEditor/ClipSidePanel.cs`, re-plan on every size change and text-size change; in Single mode show only the picked section; in SingleWithOverflow move the section's rows marked secondary into a "More…" menu at the section's foot (mark as secondary: Clip — Clip | Track; Notes — Strength; Warp — Detected; Generate — Defaults)
- [X] T021 [US2] Persist the picked section and shown/hidden state per editor kind through `MidiClipPanelSection` / `AudioClipPanelSection` / `MidiClipPanelShown` / `AudioClipPanelShown` in `src/managed/Nota.App/ClipEditor/ClipSidePanel.cs`; switching clips of the same kind keeps the pick
- [X] T022 [US2] Wire the header panel toggle and the rail's hide button in `src/managed/Nota.App/ClipEditorView.cs` and `src/managed/Nota.App/AudioClipEditorView.cs`; the header toggle's glyph is `PanelLeft` or `PanelRight` following `ClipPanelSide`; hidden → the canvas takes the full width
- [X] T023 [US2] Add Preferences › Editing › "Clip panel" with a Left | Right segment in `src/managed/Nota.App/PreferencesWindow.Editing.cs`, bound to `ClipPanelSide`; open editors re-dock at once
- [X] T024 [US2] Verify no `ScrollViewer` remains inside the side panel and that at 240 px editor height every section of both editors is usable (quickstart § Step 1.2); record the measured stack threshold at default text size in the PR — checked Dec 8 in headless shots: no `ScrollViewer` in the panel; Notes, Clip (MIDI) and Clip (audio) fit at 240 px; all MIDI sections stack from about 700 px of editor height; below that, the panel now stacks the neighbours that fit around the picked section (FR-005 revised the same day)

**Checkpoint**: the panel never scrolls; side and state are remembered.

---

## Phase 5: User Story 6 — See the scale and Hear at a glance (Priority: P2)

**Goal**: three-shade scale rows, scale-aware keyboard, hatched out-of-scale notes, a
labelled Hear toggle.

**Independent Test**: scale on/off in all four themes; an out-of-scale note is hatched;
Hear's label and look follow its state.

- [X] T025 [P] [US6] Replace the audition chip in `ClipEditorView.AuditionControl()` (`src/managed/Nota.App/ClipEditorView.cs`) with a labelled toggle chip: `Speaker` glyph + label when on (picked look: `AccentSoft` fill, orange ink), `SpeakerMute` glyph + label when off (plain look); still drives `PianoRollView.SetAuditionEnabled` and `Settings.PianoRollAudition`
- [X] T026 [P] [US6] In the note grid's row painting in `src/managed/Nota.App/PianoRollView.cs`, draw in-scale, out-of-scale and root rows as three distinct shades derived from the grid slots with `NotaPalette.Wash` / `Derived` inside `Render` while the scale is on; scale off keeps today's rows
- [X] T027 [P] [US6] In `KeysColumn` (`src/managed/Nota.App/PianoRollView.cs`), with the scale on, label every scale note (root with its octave, weight 600), dim out-of-scale keys and mark the root with a 3 px ink-1 edge on the grid side
- [X] T028 [US6] Draw a hatch over out-of-scale notes' track fill (no red edge — clarification Q3) in the note painting in `src/managed/Nota.App/PianoRollView.cs`, using a brush built inside `Render` so it follows the theme
- [X] T029 [US6] Check the readability bar for the three row shades in all four themes (`src/managed/Nota.App/Theme/Themes/*.json`); only if a theme fails, add a token to every theme file, `NotaPalette` and DESIGN.md, and run `python3 scripts/design-html.py`

---

## Phase 5b: User Story 7 — Track mode without a tower of clip bars (Priority: P2) — PR 1

**Goal**: the clip strip is one row per track, at most three rows, overlaps layered, the rest behind menus.

**Independent test**: quickstart § Step 1.6.

- [X] T072 [P] [US7] Create the pure `src/managed/Nota.Application/Editing/ClipStripLayout.cs` per data-model.md § ClipStripLayout: one row per track (edited track row 0, then reference tracks in arrangement order), overlapping bars → layers (later start on top) with an overlap count, max rows 3, overflow tracks listed; `Pick(row, beat, lastPick)` steps down on a repeated click at the same spot
- [X] T073 [P] [US7] Add `ClipStripLayout` cases to `tests/Nota.SmokeTest/ClipEditorTests.cs`: 30 clips with two overlaps → 1 row, 2 layered spots with count 2; 5 reference tracks → 3 rows + 3 overflow; repeated `Pick` cycles top → below → top
- [X] T074 [US7] Rewrite `Relayout` and the painting in `src/managed/Nota.App/PianoRollView.ClipStrip.cs` on `ClipStripLayout`: height `rows × RowH` with rows ≤ 3, eye toggles only for shown rows, layered bars with the count, clip names in bars that fit, the active clip with the ink-1 selected-clip outline (never orange); click uses `Pick` and keeps `FocusTrackClip` as the way to activate
- [X] T075 [US7] Add the "+N" chip (overflow tracks with their eye toggles, via `SetGhostTrackVisible`) and the clip menu at the strip's left end (every clip of the open tracks by name and bar position; picking activates and scrolls to it) in `src/managed/Nota.App/PianoRollView.ClipStrip.cs`; new labels in `src/managed/Nota.Application/Localization/en.json`; glyphs from `Controls/Glyph.cs` only

## Phase 5c: User Story 10 — Set a clip's start, length and loop from the Clip section (Priority: P2) — PR 1

**Goal**: The Clip section's Start, Length and Loop (and the loop's length) edit the clip instead of only showing it (FR-032–FR-034).

**Independent Test**: spec.md § User Story 10.

- [X] T086 [US10] Engine: add `ClipOps::clearArrangementClipLoop(trackId, clipIndex, checkpoint)` in `src/native/nota.engine/modules/engine/src/clips/ClipPersistenceOps.cpp` (MIDI clips: reset `loopRegion`, keep `lengthBeats`; audio clips refused), `Engine::Clip::clearArrangementLoop` in the public clip API and `nota_clip_clear_arrangement_loop(engine, track_id, clip_index, checkpoint)` in `modules/c_abi` (additive); run `clang-format -i` on every touched native file
- [X] T087 [P] [US10] Interop: `NativeMethods.ClipClearArrangementLoop` and `NotaEngine.ClearArrangementClipLoop` in `src/managed/Nota.Infrastructure/Interop/`, plus the `IAudioEngine` member and every fake engine that implements it
- [X] T088 [US10] `ClipGeometry` hooks (start, length, loop, loop length — each a getter and a setter that reports success) passed to `src/managed/Nota.App/ClipPropsView.cs`; Start and Length become value controls (typed bars.beats.16ths via `ValueEntry`, vertical drag by the snap step), the Loop switch is enabled, and a loop-length read-out beside it is editable while Loop is on; a refused change repaints the clip's value
- [X] T089 [US10] Wire the hooks in `src/managed/Nota.App/MainWindow.Detail.cs`: arrangement editor → `MoveClip` / `TrimClip` / `SetArrangementClipLoop` / `ClearArrangementClipLoop` on the active clip, then `Timeline.Refresh()` and the editor reload; Session slot → `SetSessionSlotLength`, no Start, Loop on and unavailable; values follow arrangement drags and undo (FR-034)
- [X] T090 [P] [US10] Smoke tests: clearing a MIDI clip's loop keeps its length and plays its notes once, is one undo step and is refused for audio clips (engine checks in `tests/Nota.SmokeTest/`); the bars.beats.16ths parse for Start and Length round-trips `Position` / `Duration`
- [X] T091 [US10] Labels and tooltips in `src/managed/Nota.Application/Localization/en.json` (loop length, "A Session slot always loops", refusal messages); remove `clip_props.clips_always_loop` if nothing uses it

**Checkpoint (PR 1 done)**: US1, US2, US6, US7 and US10 work; run Phase 9's PR 1 tasks, then open PR 1.

---

## Phase 6: User Story 3 — Draw and erase notes without double-clicking (Priority: P1) — PR 2

**Goal**: the tool palette with Select, Draw and Erase in the grid, lanes and audio envelope.

**Independent Test**: eight notes with eight clicks in Draw; Erase four in one drag; one
undo restores them; lanes and audio envelope respond to Draw.

- [X] T030 [US3] Branch `feat/clip-editor-draw-erase-1224` from `origin/develop` after PR 1 merges; check whether #1185 (CC redraw leaves old points) is fixed — if not, fix it first under #1185 or confirm with a core contributor that PR 2 may include it — done: branched from PR 1's branch (stacked, PR 1 not merged yet); #1185 is closed
- [X] T031 [P] [US3] Create `src/managed/Nota.Application/Editing/EditTools/EditTool.cs`: `enum EditTool { Select, Draw, Paint, Line, Erase, Split, Mute }`, `OfferedBy(EditorKind)` (MIDI: all seven; audio: "Select, Draw, Line, Erase, Split"), and a `ToolState` with `PrimaryTool` (session-wide, starts `Select`), `SecondaryTool` (persisted as `ClipSecondaryTool` in `src/managed/Nota.Application/Settings.cs`, default `Draw`), `SecondaryHeld`, `ActiveFor(EditorKind)` = held ? secondary : primary (secondary not offered by the editor → primary) and a change event
- [X] T032 [P] [US3] Create `src/managed/Nota.Application/Editing/EditTools/ToolOptions.cs` with the records for Select (`Shape`: Marquee | Lasso, default Marquee), Draw (`Length`: LastUsed | a `GridStep`, default LastUsed; `Velocity` 1–127, default 100; `Chord`, default Off) and Erase (`Target`: Notes | Lane | Both, default Notes); "velocity clamps to 1–127; a `GridStep` must be one the snap chip offers; an unknown chord id reads as Off"; persist them in `src/managed/Nota.Application/Settings.cs`
- [X] T033 [P] [US3] Create `src/managed/Nota.Application/Editing/EditTools/HitSet.cs`: the note indices a pointer path (beat, pitch samples) touches, with row height and note ownership (specs/029) respected
- [X] T034 [P] [US3] Add `tests/Nota.SmokeTest/EditToolTests.cs` (registered with the smoke-test runner) covering `EditTool.OfferedBy`, `ToolState.ActiveFor` (held/not held, secondary not offered in audio, same tool for both), option clamping and `HitSet` (straight, diagonal and backtracking paths; notes of another clip ignored)
- [X] T035 [P] [US3] Add `GlyphKind.Pencil`, `Eraser` (and reuse `Select`) with paths in `src/managed/Nota.App/Controls/Glyph.cs`
- [X] T036 [US3] Create `src/managed/Nota.App/ClipEditor/ToolPalette.cs`: the palette segment for the tools the editor offers (16 px glyphs, picked look for the primary tool, a small ink-2 corner mark on the secondary tool, click sets primary, right-click sets secondary, tooltip "Draw (2) · right-click — secondary, hold Tab"), the current tool's options next to it (Select: Marquee | Lasso; Draw: Length, Velocity, Chord; Erase: Notes | Lane | Both), and the tool name; plug it into the header slot from T011 in both editors
- [X] T037 [US3] Add catalog entries `clip.tool.select` (`1`), `clip.tool.draw` (`2`), `clip.tool.erase` (`5`) in `src/managed/Nota.Application/Input/KeyActionCatalog.cs` for `KeyScope.PianoRoll` and `KeyScope.AudioEditor`, plus `clip.tool.secondary.*` on Shift + the same digits and `clip.tool.holdSecondary` (default `Tab`), all consumed in `PianoRollView.OnKeyDown` / `OnKeyUp` and the audio editor's key handlers: Tab down (ignore repeat) sets `SecondaryHeld` and never moves focus; Tab up clears it and, if no pointer gesture started during the hold, runs `view.cycleDetailTab` as today; Esc picks the primary tool only after marquee and placement cancel have had it; add the right-click-delete gesture row to `src/managed/Nota.Application/Input/ShortcutLayout.cs`; extend `tests/Nota.SmokeTest/KeyBindingTests.cs` for no conflicts (the global `view.cycleDetailTab` on Tab is intentionally shadowed by the hold in these two scopes)
- [X] T038 [US3] Create `src/managed/Nota.App/PianoRollView.Tools.cs`: before `NoteGrid`'s `Mode` switch, resolve the active tool from `ToolState.ActiveFor` at gesture start (a Tab pressed mid-drag does not switch the running gesture; the cursor and status-line hint follow the active tool while Tab is held), handle right-click delete for every tool, and route Draw (single-press placement through `NotePlacementDrag` + `_placementPending` overwrite, length by drag on the snap grid, press on a note → move) and Erase (collect `HitSet` along the drag, show the touched notes faint, remove them in one `Commit`); Select keeps today's code path untouched
- [X] T039 [US3] Give Draw its options in `src/managed/Nota.App/PianoRollView.Tools.cs`: Length (Last used or the chosen step), Velocity, and audition of each placed note when Hear is on (FR-027); name the undo steps "Draw notes" / "Erase notes"
- [X] T040 [US3] Route Draw and Erase in the controller and velocity lanes in `src/managed/Nota.App/PianoRollView.ControllerLanes.cs` and `VelocityLane` in `src/managed/Nota.App/PianoRollView.cs`: Draw sets values under the pointer along the drag through `ControllerStroke` (velocity: each touched bar takes the pointer's value); Erase removes the points it crosses when its target is Lane or Both
- [X] T041 [US3] Create `src/managed/Nota.App/AudioClipEditorView.Tools.cs`: Select keeps today's behaviour; Draw adds and moves envelope points; Erase deletes envelope points and warp markers it crosses; right-click deletes
- [X] T042 [US3] Show each tool's hint in the status line (`ClipStatusLine`) for both editors; add the hint keys to `src/managed/Nota.Application/Localization/en.json`
- [ ] T043 [US3] Comment on #554 (`gh issue comment 554 --repo nota-daw/nota`) linking PR 2 and saying it closes that issue — only with the user's go-ahead

---

## Phase 6b: User Stories 9 and 8 (part) — Bend segments; Select, Draw, Erase in MPE lanes — PR 2

**Goal**: dragging a segment bends it in every curve lane; the three core tools work in Bend, Pressure and Slide.

**Independent test**: quickstart § Step 2.7 and 2.8.

- [X] T076 [P] [US9] Create the pure `src/managed/Nota.Application/Editing/SegmentBend.cs` per data-model.md § SegmentBend: `Hit` (segment under the pointer, outside the point tolerance), `Bend` via `AutomationCurve.FromMidpoint` with the fraction clamped to 0.01–0.99, 0 for equal values
- [X] T077 [P] [US9] Add `SegmentBend` cases to `tests/Nota.SmokeTest/EditToolTests.cs` (hit near a point → none; equal values → 0; pointer above the midpoint of a rising segment → curve sign as in the audio envelope; moving an end point keeps the curve)
- [X] T078 [US9] Bend segments in the piano roll's controller lanes in `src/managed/Nota.App/PianoRollView.Controllers.cs` with Select and Draw: drag a segment → `Curve` of its left point; double-click → 0; one undo step "Bend segment"; the bend is not snapped
- [X] T079 [US9] Move the segment hit test and cursor of the audio envelope (`src/managed/Nota.App/AudioClipEditorView.cs`), the clip envelopes (`EnvCanvas` in `src/managed/Nota.App/ClipEditorView.cs`) and arrangement automation (`src/managed/Nota.App/ArrangementView.AutoEditor.cs`) onto `SegmentBend`, keeping their behaviour, so all four match (FR-028b)
- [X] T080 [US8] Create `src/managed/Nota.App/PianoRollView.Expression.Tools.cs` (the expression file is already 654 lines): route Select (box-select and move points, kept inside the note's span), Draw (freehand, as today's drag) and Erase (points the drag crosses; an emptied curve returns to neutral) in the Bend, Pressure and Slide lanes; a gesture starting outside every note does nothing and the status line says so; values clamped to the lane range (Bend: the ± range shown)
- [X] T081 [US8] Keep today's expression gestures working under every tool (⌥-drag straight line, double-click add/delete, right-click Clear) in `src/managed/Nota.App/PianoRollView.Expression.cs`; each gesture stores one new curve and is one undo step ("Draw expression", "Erase expression")
- [X] T082 [US8] Hide Split and Mute's effect in the expression lanes (they act on notes only) and show the expression hints in `ClipStatusLine`; hint keys in `src/managed/Nota.Application/Localization/en.json`

**Checkpoint (PR 2 done)**: Select, Draw, Erase work everywhere including MPE; segments bend in
every curve lane; run Phase 9's PR 2 tasks, then open PR 2 with `Closes #554`.

---

## Phase 7: User Story 4 — Paint runs, draw lines, split and mute (Priority: P2) — PR 3

**Goal**: Paint, Line, Split and Mute in the grid, lanes and audio.

**Independent Test**: a 16-step run in one Paint drag; a velocity ramp in one Line drag;
Shift-split a chord; mute two notes in one drag.

- [X] T044 [US4] Branch `feat/clip-editor-more-tools-1224` from `origin/develop` after PR 2 merges — done: branched from PR 2's branch (stacked)
- [X] T045 [P] [US4] Extend `src/managed/Nota.Application/Editing/EditTools/ToolOptions.cs` with Paint (`Step` default 1/16; `Pattern`: Repeat | Up | Down | Random, default Repeat; `Velocity` 1–127, default 100), Line (`Shape`: Line | Curve | Steps, default Line; `Step` default 1/16) and Split (`CutAt`: Grid | Pointer, default Grid; `AllUnderCut` bool, default false)
- [X] T046 [P] [US4] Create `src/managed/Nota.Application/Editing/EditTools/PaintStroke.cs`: one note per step along the path; Repeat keeps the pitch under the pointer; Up/Down step through the scale (chromatic with the scale off); Random uses a seeded generator
- [X] T047 [P] [US4] Create `src/managed/Nota.Application/Editing/EditTools/LineStroke.cs`: notes at each step along a line in the grid (both ends always placed); for lanes a replacement segment of shape Line, Curve (through `AutomationCurve`) or Steps; for audio, a fade length from a clip edge
- [X] T048 [P] [US4] Create `src/managed/Nota.Application/Editing/EditTools/NoteSplit.cs` (cut the hit note at a time; with all-under-cut, every note crossing it; nothing when the time is on an edge or outside) and `NoteMute.cs` (the touched notes all muted if any was unmuted, else all unmuted — the rule in `PianoRollView.Articulations.cs`, moved here and reused there)
- [X] T049 [P] [US4] Add Paint, Line, Split and Mute cases to `tests/Nota.SmokeTest/EditToolTests.cs` (16 notes for one bar at 1/16 Repeat; Up through C minor; seeded Random reproducible; Line ends always placed; Curve and Steps shapes; split on an edge does nothing; mute all-or-none)
- [X] T050 [P] [US4] Add `GlyphKind.Brush`, `LineTool`, `Knife` (or reuse `Split` if it reads as a cut) and `MuteNote` in `src/managed/Nota.App/Controls/Glyph.cs`
- [X] T051 [US4] Add `clip.tool.paint` (`3`), `clip.tool.line` (`4`), `clip.tool.split` (`6`), `clip.tool.mute` (`7`) to `src/managed/Nota.Application/Input/KeyActionCatalog.cs` (audio scope: line and split only) and extend `tests/Nota.SmokeTest/KeyBindingTests.cs`
- [X] T052 [US4] Add the four tools and their options strips to `src/managed/Nota.App/ClipEditor/ToolPalette.cs` (Paint: Step, Repeat | Up | Down | Random, Velocity; Line: Line | Curve | Steps, Step; Split: Cut at, Every note under the cut; Mute: no options)
- [X] T053 [US4] Route Paint, Line, Split (Shift → all under the cut) and Mute in `src/managed/Nota.App/PianoRollView.Tools.cs`, previewing the stroke during the drag and committing once ("Paint notes", "Draw line", "Split notes", "Mute notes"); Paint and Line keep the replace-on-land rule and audition when Hear is on
- [X] T054 [US4] Route Paint and Line in lanes in `src/managed/Nota.App/PianoRollView.ControllerLanes.cs` and `VelocityLane` (`src/managed/Nota.App/PianoRollView.cs`): Paint sets one value per step; Line writes the shaped ramp through `ControllerStroke`
- [X] T055 [US4] Add Line (envelope ramp; a drag starting at a clip edge sets the fade) and Split (splits the clip through the existing arrangement split) to `src/managed/Nota.App/AudioClipEditorView.Tools.cs`
- [X] T056 [US4] Add the four hints to `ClipStatusLine` and `src/managed/Nota.Application/Localization/en.json`

**Checkpoint**: Paint, Line, Split, Mute work in every surface they are offered on.

---

## Phase 8: User Story 5 — Draw chords and stay in the scale (Priority: P3) — PR 3

**Goal**: Draw's chord stamp and Keep drawn notes in the scale.

**Independent Test**: one click with Chord = triad → three notes, one undo; with C minor and
Keep on, a Paint Up run stays in C minor; moving an out-of-scale note is not constrained.

- [X] T057 [P] [US5] Create `src/managed/Nota.Application/Editing/EditTools/Chords.cs` with the set Off, major, minor, diminished, augmented, sus2, sus4, major 7, minor 7, dominant 7 as pitch offsets from the clicked pitch
- [X] T058 [P] [US5] Create `src/managed/Nota.Application/Editing/EditTools/ScaleSnap.cs`: nearest in-scale pitch for a root and mode (ties go down)
- [X] T059 [P] [US5] Add chord and `ScaleSnap` cases to `tests/Nota.SmokeTest/EditToolTests.cs` (each chord's offsets; snapping every pitch of an octave in C minor; ties down)
- [X] T060 [US5] Add `KeepInScale` (bool, default off) to `src/managed/Nota.Application/Settings.cs` and a "Keep drawn notes in the scale" switch to the Scale section in `src/managed/Nota.App/ClipEditorView.cs`, shown unavailable (`TextDisabled`, via `Inactive.Set`) while the clip's scale is off
- [X] T061 [US5] Apply the chord stamp and `ScaleSnap` to placing in `src/managed/Nota.App/PianoRollView.Tools.cs` (Draw, Paint, Line and each chord tone when Keep is on; never on move or resize); a chord is one undo step

---

## Phase 8b: User Story 8 (part) — Paint and Line in MPE lanes — PR 3

- [X] T083 [US8] Route Line (Line / Curve / Steps written as points via `LineStroke`) and Paint (one value per Step via `PaintStroke`) into the expression lanes in `src/managed/Nota.App/PianoRollView.Expression.Tools.cs`, clipped to the note's span and range
- [X] T084 [P] [US8] Add expression cases to `tests/Nota.SmokeTest/EditToolTests.cs`: Line › Curve inside one note gives monotonic points between the ends; Paint at 1/16 over one beat gives 4 values; nothing is written past the note's end

**Checkpoint (PR 3 code done)**: all seven tools, chords, keep-in-scale and the MPE tools work.

---

## Phase 9: Polish & cross-cutting (per PR)

**Purpose**: docs, design guide, verification — run the PR 1 items before PR 1, the PR 2
items before PR 2, and so on.

- [x] T062 (PR 1) Rewrite DESIGN.md § Editor settings strip and § Audio editor for the one-row header, status line and side panel with rail; add the #1224 control move to § Accepted exceptions; run `python3 scripts/design-html.py`
- [x] T063 (PR 1) Rewrite the file header comments of `src/managed/Nota.App/ClipEditorView.cs`, `AudioClipEditorView.cs`, `ClipPropsView.cs`, `MidiToolsView.cs` and `ClipEditorKit.cs`, which describe the old 38 px header, settings strip and two-column panels
- [X] T064 [P] CHANGELOG.md `[Unreleased]` entry per PR (Changed: the layout; Added: the tools; Added: chords and keep in scale)
- [ ] T065 [P] Run the nota-features skill for FEATURES.md per PR
- [ ] T066 [P] Run the nota-docs skill per PR (clip editor and piano roll pages, EN + RU, new screenshots)
- [ ] T067 [P] Run the nota-shortcuts skill in PR 2 and PR 3 (tool keys, Shift+key for the secondary tool, the Tab hold, right-click delete, segment bend and its double-click on the Shortcuts screen)
- [ ] T085 (PR 2) Open a follow-up issue draft for a per-segment curve in MPE expression (`NotaExprPoint` gains a curve; C ABI change) and show it to the user before filing — not part of #1224
- [ ] T068 Run `scripts/build-win.ps1` (or the macOS / Linux sibling) per PR: native + managed build and smoke test green, `DesignTokenCheck` (`RunStudio`, `RunThemes`, `RunLabels`, `RunIcons`) green
- [ ] T069 Walk the `specs/125-clip-editor-drawing-tools/quickstart.md` scenarios for the PR's step in the running app, in all four themes, docked and detached
- [ ] T070 Run `/speckit-converge` against `specs/125-clip-editor-drawing-tools/` for the PR's scope; it must report Converged
- [ ] T071 Open the PR with the nota-pr skill: before/after screenshots (T003), `Refs #1224` / `Closes #554` / `Closes #1224` as in the table at the top

---

## Dependencies & execution order

- **Phase 1 → Phase 2** blocks everything.
- **PR 1**: US1 (Phase 3) → US2 (Phase 4, needs `ClipSidePanel` from T010); US6 (Phase 5)
  only needs Phase 2 and can run beside Phases 3–4 (different code: row painting, keyboard,
  audition chip), but the Hear chip (T025) lands in the header rebuilt by T014.
- **US7** (Phase 5b) needs only Phase 2; it touches `PianoRollView.ClipStrip.cs`, which no other PR 1 task touches.
- **PR 2** (US3) needs PR 1 merged (header slot T011, status line T009). US9 (T076–T079) needs
  nothing from US3 and can go first; US8's part (T080–T082) needs `EditTool` and `HitSet`.
- **PR 3** (US4, US5) needs PR 2 merged (`EditTool`, `ToolPalette`, `PianoRollView.Tools.cs`).
  US5 needs US4's `PaintStroke` / `LineStroke` for keep-in-scale on Paint and Line; the chord
  stamp only needs PR 2's Draw.
- Phase 9 items run at the end of each PR.

## Parallel examples

- **Phase 2**: T005 (glyphs), T006 (PanelSections) and T007 (its tests) in parallel; T004
  and T008 touch shared files, do them in sequence.
- **US6**: T025 (Hear chip), T026 (row shades) and T027 (keyboard) in parallel.
- **US3**: T031–T035 in parallel (separate new files); T036–T042 in sequence.
- **US4**: T045–T050 in parallel; then T051–T056.
- **US5**: T057–T059 in parallel; then T060, T061.
- **US7**: T072 and T073 in parallel; then T074, T075.
- **US10**: T086, then T087 and T088 in parallel; then T089, T090, T091.
- **US9**: T076 and T077 in parallel; T078 and T079 in parallel after them.

## Implementation strategy

- **MVP**: PR 1 (US1 + US2, with US6) — the lighter editor on its own fixes the crowding and
  the scrolling panel and gives the palette a place.
- **Most-requested value**: PR 2 (US3) — drawing and erasing, closing #554.
- **Then**: PR 3 (US4 + US5, and Paint/Line in the MPE lanes).
- Each PR is shippable on its own and goes through build, quickstart, converge and review
  before the next branch starts.
