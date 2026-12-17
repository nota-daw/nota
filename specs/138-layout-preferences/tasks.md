# Tasks: Layout page in Preferences

**Input**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/ui-contract.md](contracts/ui-contract.md),
[quickstart.md](quickstart.md) · Issue [nota-daw/nota#1308](https://github.com/nota-daw/nota/issues/1308)

Paths are relative to the repository root. `[P]` = can run in parallel (different files, no
open dependency).

## Phase 1: Setup

- [X] T001 Add `enum DetailPlacement { Bottom = 0, Center = 1 }`, `Settings.DetailPanelPlacement` (default `Bottom`) and a static `DetailPlacements.Of(Settings)` that returns `Center` only when the stored value is exactly `Center`, otherwise `Bottom`, in src/managed/Nota.Application/Settings.cs
- [X] T002 [P] Add the strings for the Layout page (title, subtitle, section headings, captions, card titles and descriptions per contracts/ui-contract.md U1–U6) to src/managed/Nota.Application/Localization/en.json

## Phase 2: Foundational (blocks US1 and US3)

- [X] T003 Fold `BrowserGrid` into `BodyGrid` in src/managed/Nota.App/MainWindow.axaml: `BodyGrid` gets columns `344 (Min 160, Max 480) | Auto | *`; Browser in column 0, BrowserSplitter in column 1, MainContent in column 2, all row 0; Mixer and Detail elements span columns 0–2. Keep every x:Name except `BrowserGrid`
- [X] T004 Replace `BrowserGrid.ColumnDefinitions[0]` with `BodyGrid.ColumnDefinitions[0]` and add `ApplyBrowserColumn()` (folded → Auto/Min 0, Detail maximised → 0/Min 0, else remembered width/Min 160) used by the fold handler and `ResetBrowserWidth` in src/managed/Nota.App/MainWindow.Browser.cs, and by `FitAssistant` in src/managed/Nota.App/MainWindow.Assistant.cs
- [X] T005 In src/managed/Nota.App/MainWindow.Detail.cs make `SetDetailMaximized` hide Browser, BrowserSplitter and MainContent instead of `BrowserGrid`, and call `ApplyBrowserColumn()`; check Bottom still looks and behaves exactly as before (quickstart steps 3–5 with Bottom)

**Checkpoint**: app builds and runs identical to develop.

## Phase 3: US1 — Choose where the Detail panel docks (P1) 🎯 MVP

**Independent test**: pick Bottom / Center; the window rearranges at once and the choice survives a restart.

- [X] T006 [US1] In src/managed/Nota.App/MainWindow.Detail.cs add `_detailPlacement` and `ApplyDetailPlacement(DetailPlacement)`; `LayoutBottomPanels` sets, per research.md D1, Browser/BrowserSplitter `RowSpan` (1 or all rows) and Mixer/Detail elements `Column`/`ColumnSpan` (0/3 or 2/1; always 0/3 while maximised), then re-fits
- [X] T007 [US1] Apply `DetailPlacements.Of(settings)` at start-up and on `Settings.Changed` in src/managed/Nota.App/MainWindow.axaml.cs (next to `ApplyHeadersRight`)
- [X] T008 [P] [US1] Create `LayoutViewModel` (`Placement`, `HeadersRight`, `Highlight`, `ChoosePlacement`, `ChooseHeadersRight` — write + save only a changed value, then refresh; `Attach` keeps one `Changed` subscription, reattach re-reads; `Detach`) in src/managed/Nota.Presentation/Preferences/LayoutViewModel.cs
- [X] T009 [P] [US1] Create `ChoiceCards` (a row of equal-width `RadioButton` cards in one group, title + muted description, `AutomationProperties.Name` = title, class `choice-card`) in src/managed/Nota.App/Features/Preferences/ChoiceCards.cs, and the `choice-card` style (surface fill, 1px seam border; checked = soft accent tint + accent border; focus ring) in the app's Preferences styles
- [X] T010 [US1] Create `LayoutSection.Build(LayoutViewModel, …)` with the Detail panel section (Bottom / Center cards) in src/managed/Nota.App/Features/Preferences/LayoutSection.cs, attaching/detaching the view model with the visual tree like `AppearanceSection`
- [X] T011 [US1] Add `new Page("Layout", …)` after Appearance in the General group and `"Layout" => LayoutPane()` routing in src/managed/Nota.App/PreferencesWindow.cs (icon: an existing panel glyph)
- [X] T012 [P] [US1] Unit tests: placement write-once, attach/detach, normalisation of an unknown number to Bottom, in tests/Nota.UnitTests/Preferences/LayoutTests.cs

## Phase 4: US2 — Track-header side lives in Layout (P1)

**Independent test**: a saved Right shows as Right on Layout; switching moves headers at once; Appearance no longer has it.

- [X] T013 [US2] Add the Track headers section (Left / Right cards bound to `HeadersRight` / `ChooseHeadersRight`) in src/managed/Nota.App/Features/Preferences/LayoutSection.cs
- [X] T014 [US2] Remove the header picker from src/managed/Nota.App/Features/Preferences/AppearanceSection.cs and `HeadersRight` / `ChooseHeadersRight` from src/managed/Nota.Presentation/Preferences/AppearanceViewModel.cs
- [X] T015 [P] [US2] Move the header-side cases from tests/Nota.UnitTests/Preferences/AppearanceTests.cs to tests/Nota.UnitTests/Preferences/LayoutTests.cs (incl. "View menu change refreshes an attached model")
- [X] T016 [US2] Update tests/Nota.ArchitectureTests/Inventory/preferences.tsv for the moved members and new types; run the architecture tests

## Phase 5: US3 — Live preview (P2)

**Independent test**: each choice redraws the preview to match the window; hover/focus highlights the right block.

- [X] T017 [P] [US3] Create `LayoutSchematic.Blocks(DetailPlacement, bool headersRight)` and `SchematicBlock` / `LayoutBlock` in src/managed/Nota.Presentation/Preferences/LayoutSchematic.cs satisfying the invariants in data-model.md
- [X] T018 [P] [US3] Schematic invariant tests (no overlap; Bottom: Detail spans browser + main; Center: Detail under main only, browser full height; headers edge; side rightmost full height) in tests/Nota.UnitTests/Preferences/LayoutTests.cs
- [X] T019 [US3] Create `LayoutPreview` (Avalonia `Control`, draws blocks with theme brushes, highlighted block in soft accent tint + accent stroke, redraws on model and theme change) in src/managed/Nota.App/Features/Preferences/LayoutPreview.cs
- [X] T020 [US3] Put the preview on top of the page and set `Highlight` on pointer-over / focus-within of each section (Detail and Clip editor → Detail, Track headers → Headers, none → Detail) in src/managed/Nota.App/Features/Preferences/LayoutSection.cs

## Phase 6: US4 — Clip editor panel side lives in Layout (P3)

**Independent test**: a saved Right shows on Layout; switching moves open editors' panel; Editing no longer has it.

- [X] T021 [US4] Add the Clip editor panel section (Left / Right cards wired to `ClipPanelPrefs.Side` / `SetSide`, repaint on `ClipPanelPrefs.SideChanged`) in src/managed/Nota.App/Features/Preferences/LayoutSection.cs
- [X] T022 [US4] Remove the Clip editor section and `ClipPanelChoice` from src/managed/Nota.App/PreferencesWindow.Editing.cs

## Phase 7: Polish & cross-cutting

- [X] T023 [P] CHANGELOG.md `[Unreleased]` entries (Added: Layout page, Center placement; Changed: track headers and clip editor panel moved)
- [X] T024 [P] FEATURES.md via the nota-features skill
- [X] T025 [P] User docs EN + RU (Preferences pages, screenshots) via the nota-docs skill in ../nota-docs
- [ ] T026 Run quickstart.md manual pass in the four themes and keyboard-only; capture before/after screenshots for the PR — before/after captured headless in Studio Dark; the other three themes and the keyboard-only pass still to do by hand
- [X] T027 Run unit tests, architecture tests and `scripts/build.sh` (Windows sibling); fix anything red

## Dependencies

- T001 → T006–T008, T012. T003 → T004 → T005 → T006.
- US1 (Phase 3) before US2–US4 (they add sections to the page US1 creates).
- US2, US3, US4 are independent of each other once US1 is in.
- Polish last.

## Parallel examples

- Phase 1: T001 ∥ T002.
- US1: T008 ∥ T009 ∥ T012 while T006–T007 land in the main window.
- US3: T017 ∥ T018, then T019 → T020.

## Implementation strategy

MVP = Phases 1–3 (Center placement usable from a new Layout page). Then US2 (moves an existing
setting — release-blocking for the issue), US3 (preview), US4, Polish. One PR for #1308.

## Implementation notes

- The browser-column and placement logic lives in `MainWindow.BodyLayout`
  (src/managed/Nota.App/Shell/BodyLayout.cs), not in `MainWindow.Detail.cs` / `MainWindow.Browser.cs`:
  the architecture gate forbids `MainWindow` growing past its size ceiling. The `MainWindow` and
  `PreferencesWindow` ceilings in tests/Nota.ArchitectureTests/Baseline.json were lowered to match.
- A browser hidden with View ▸ Toggle browser now gives its column to the main view (its empty
  column stayed before), and stays hidden after the Detail panel leaves the full window.
- Headless UI check `--layout` (tests/Nota.ModularUiTest/LayoutChecks.cs) covers the cards, the moved
  rows and both placements in the real main window; it runs from the three build scripts.
  `--appearance` now checks Detail tab labels instead of the moved header side.
- User docs: nota-docs branch `feat/1308-layout-preferences` (EN + RU; FR lags by design). The docs
  screenshot harness does not build against current develop (pre-`Nota.Engine` types), so the
  Layout page ships without a screenshot for now.

## Nota compliance (re-check)

- [X] SPDX header on LayoutViewModel.cs, LayoutSchematic.cs, LayoutSection.cs, LayoutPreview.cs, ChoiceCards.cs, BodyLayout.cs, LayoutTests.cs, LayoutChecks.cs
- [X] No new dependency; no native code; no audio-thread impact
- [X] CHANGELOG / FEATURES / docs updated; UI follows DESIGN.md
