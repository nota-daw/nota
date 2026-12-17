# Tasks: Browser panel side

**Input**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/ui-contract.md](contracts/ui-contract.md),
[quickstart.md](quickstart.md) · Issue [nota-daw/nota#624](https://github.com/nota-daw/nota/issues/624)

Paths are relative to the repository root. `[P]` = can run in parallel (different files, no
open dependency). Tests are part of the repo's binding gates (constitution IV), so test tasks
are included; unit tests are written to fail before the implementation they cover lands.

## Phase 1: Setup

- [x] T001 Add `enum BrowserSide { Left = 0, Right = 1 }`, `Settings.BrowserSide` (default `Left`) and a static `BrowserSides.Of(Settings)` that returns `Right` only when the stored value is exactly `Right`, otherwise `Left` — the `DetailPlacements.Of` pattern — in src/managed/Nota.Application/Settings.cs
- [x] T002 [P] Add the strings `preferences.layout.browser` ("Browser") and `preferences.layout.browser_caption` ("Which side of the main window the browser sits on.") next to the other `preferences.layout.*` keys in src/managed/Nota.Application/Localization/en.json (card titles reuse the existing `preferences.left` / `preferences.right`)

**Checkpoint**: app builds; settings file written by this version round-trips the new value.

## Phase 2: US1 — Browser on the right (P1) 🎯 MVP

**Goal**: the Layout page's Browser section moves the browser panel between the window's
left and right at once, persisted, defaulting to Left; the preview reflects it.

**Independent test**: pick Left / Right on Layout — the window rearranges at once, the choice
survives a restart, fold/resize/tab-switch work on both sides (quickstart steps 1–6).

- [x] T003 [US1] Extend src/managed/Nota.App/Shell/BodyLayout.cs per research.md D2–D5: track the side (`BrowserSides.Of`), swap `Browser` / `MainContent` / `BrowserSplitter` between columns 0 and 2, author both host columns' geometry in one place (browser column: remembered width / Auto folded / 0 gone, Min 160, Max 480; main column: `*`, Min 0, no Max), mirror the browser seam margin (`0,0,1,0` ↔ `1,0,0,0`) and the splitter grab margin (`-4,0,-2,0` ↔ `-2,0,-4,0`), keep `Remember` / `ResetBrowserWidth` / `Fold` / `ApplyBrowserColumn` on the browser's column, key `PlaceBottomPanels`' Center span off the main view's column, expose the browser column's actual width for `FitAssistant`, and apply the saved side in `Listen` (startup, before first paint) and on `Settings.Changed`
- [x] T004 [P] [US1] Add `BrowserSide` + `ChooseBrowserSide(BrowserSide)` to src/managed/Nota.Presentation/Preferences/LayoutViewModel.cs — write + save only a changed value, then refresh; `Refresh` re-reads `BrowserSides.Of` (mirrors `HeadersRight`)
- [x] T005 [P] [US1] Give src/managed/Nota.Presentation/Preferences/LayoutSchematic.cs `Blocks` the browser side (data-model.md: browser block at `bodyRight − BrowserW` when Right, main block from 0 with width browserX − Gap; headers / Centre-Detail / Bottom-Detail / side area unchanged) and pass it through src/managed/Nota.App/Features/Preferences/LayoutPreview.cs `Show`
- [x] T006 [US1] Add the Browser section to src/managed/Nota.App/Features/Preferences/LayoutSection.cs — `ChoiceCards` over the `BrowserSide` enum (`preferences.left` / `preferences.right`, caption `preferences.layout.browser_caption`), first choice section below the preview, highlight via the existing `LayoutBlock.Browser`, wired into `Show` / attach / detach like the other sections (depends on T002, T004, T005)
- [x] T007 [US1] Point `FitAssistant` in src/managed/Nota.App/MainWindow.Assistant.cs at the browser column's actual width through `BodyLayout` instead of `BodyGrid.ColumnDefinitions[0]` (depends on T003)
- [x] T008 [P] [US1] Unit tests in tests/Nota.UnitTests/Preferences/LayoutTests.cs: default is Left; `ChooseBrowserSide` writes only a changed value; an outside settings change refreshes an attached model; schematic geometry — browser right (block at the right edge, main at 0, gaps preserved, no overlap), right × Center (Detail under main only), headers stay inside main on both sides, Bottom Detail spans the body on both sides
- [x] T009 [US1] Headless checks in tests/Nota.ModularUiTest/LayoutChecks.cs: the Browser cards follow the write-once / outside-update flow (`[0, 0, 1, 0]`, reopen shows the saved side) against the real settings service; the real main window puts the browser right of the main view with the splitter visible, folds it to the right edge, and with Center + Right keeps the Detail panel under the main view with the browser full height; `NOTA_LAYOUT_SHOTS` captures the page and both window sides

**Checkpoint**: the browser moves left ↔ right live, persists, and every existing behaviour
(fold, resize, reset, tabs, Detail placements, maximise, pop-out, Assistant fit) holds on
both sides; unit + headless checks green.

## Phase 3: US2 — Note names verified, unchanged (P2)

**Goal**: confirm #624's note-names half still ships as the existing default-off option
(FR-009 / SC-005); no piano-roll code changes.

**Independent test**: toggling "Label every note in the piano roll" moves
`PianoRollView.LabelAllNotes` in both directions from a default-off settings file.

- [x] T010 [US2] Add a headless check (tests/Nota.ModularUiTest/LayoutChecks.cs or the closest startup/piano-roll check file) that with the default settings `PianoRollView.LabelAllNotes` is false, follows the setting on and off through `Settings.Changed`, and restores the original value — the wiring in src/managed/Nota.App/MainWindow.axaml.cs stays the single source

**Checkpoint**: the old behaviour is provably the default; nothing in the piano roll changed.

## Phase 4: Polish & cross-cutting

- [x] T011 [P] Add inventory rows for `LayoutViewModel.BrowserSide` and `LayoutViewModel.ChooseBrowserSide` (status `unreviewed`, case → the new unit tests) in tests/Nota.ArchitectureTests/Inventory/preferences.tsv, following the specs/138 rows; run the architecture tests
- [x] T012 [P] CHANGELOG.md `[Unreleased]` — Added: Settings → Layout browser side (#624); note that the default keeps the browser on the left
- [x] T013 [P] FEATURES.md via the `nota-features` skill (browser panel side; piano-roll note names already listed from #407 — verify the wording still matches)
- [x] T014 [P] User docs EN + RU via the `nota-docs` skill in ../nota-docs: Preferences → Layout page gains the Browser section (new screenshots from `NOTA_LAYOUT_SHOTS`); piano-roll "label every note" already documented — verify
- [x] T015 Run the quickstart.md manual pass (both sides × both Detail placements, restart, fresh profile) and `scripts/build.sh` (Linux/Windows siblings as applicable) until native + managed + smoke test are green

### Nota closing gates

- [x] T016 SPDX two-line header on every new source file — N/A expected (edits only; verify)
- [x] T017 New dependency — N/A (none added); `LICENSES/third-party.md` untouched
- [x] T018 Engine behaviour change — N/A (managed only); smoke test unaffected but must pass via T015

### Review follow-up

- [x] T019 Mirror the icon rail with the browser's side (review of d6b141a5b) —
  `BrowserView.SetSide(BrowserSide)` swaps the rail's grid column with the body's (and the
  `Auto,*` column definitions with it), moves the rail divider to the rail's body-facing edge
  (`0,0,1,0` ↔ `1,0,0,0`, gone while folded) and flags the root grid `rail-right` so the
  theme moves the active tab's tick to the rail's outer edge; `BodyLayout.ApplySide` calls it
  on every side change. L4/L5 checks: the rail hugs the left edge by default, the window's
  right edge on the right, and returns left on the way back.
  `src/managed/Nota.App/BrowserView.cs`, `src/managed/Nota.App/Shell/BodyLayout.cs`,
  `src/managed/Nota.App/Theme/NotaTheme.axaml`, `tests/Nota.ModularUiTest/LayoutChecks.cs`.

## Dependencies

- T001 → T003, T004. T002 → T006. T004 + T005 → T006. T003 → T007, T009.
- US1 (Phase 2) is the whole feature; US2 (Phase 3) is verification-only and independent.
- Polish (Phase 4) after the stories; T015 last.

## Parallel examples

- Phase 1: T001 ∥ T002.
- Phase 2: T004 ∥ T005 ∥ T008 while T003 lands in `BodyLayout`; T007 after T003; T006 after T002/T004/T005; T009 after T003.
- Phase 4: T011 ∥ T012 ∥ T013 ∥ T014, then T015.

## Notes

- No re-parenting of Browser / BrowserSplitter / MainContent (specs/138 constraint) — grid
  column swaps only; every control keeps its instance state.
- The axaml keeps browser-left as its static initial state; `Body.Listen` applies a saved
  Right during window init, before first presentation — no startup flash.
- `BrowserView` mirrors inside with the side since the review (T019): `SetSide` swaps the
  rail's column with the body's so the icon rail hugs the window's edge on either side
  (research.md D3); the body's contents (search, lists, text) are not mirrored.
- Native engine untouched → the `clang-format` gate does not apply; managed build + smoke
  test are the gates.