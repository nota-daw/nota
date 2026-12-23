# Research: Browser panel side (#624)

Decisions taken before planning; each one is a choice the spec left open or that the
codebase forces.

## D1 — Storage: a `BrowserSide` enum, not a bool

**Decision**: `Settings.BrowserSide` with `enum BrowserSide { Left = 0, Right = 1 }`, plus a
`BrowserSides.Of(Settings)` helper that reads anything other than Right as Left — the exact
pattern `DetailPlacements.Of` uses (specs/138).

**Rationale**: the Layout page's choice cards are typed (`ChoiceCards.Build<T>` over
`DetailPlacement` and `ClipPanelSide` today); a named enum keeps the card list, the view
model and the window code free of "what does `true` mean here" ambiguity, and leaves room
for a future side (e.g. a top rail) without a settings rename. Stored as a number like every
other enum in `Settings`.

**Alternatives considered**: a `bool BrowserRight` like `ArrangementHeadersRight` — rejected:
the bool pattern predates the Layout page and reads poorly once two "sides" live on one page.

## D2 — Moving the browser: swap grid columns, never re-parent

**Decision**: `BodyGrid` keeps its three columns `[0][splitter][2]`. The side choice moves
`Browser`, `MainContent` and `BrowserSplitter` between columns 0 and 2 and re-authors the two
host columns' geometry. `BodyLayout` — which already owns the browser column's width, min
width and fold — becomes the single owner of that geometry: one method writes both columns
(the browser's column gets the width/min/max and the fold behaviour; the other gets `*`,
min 0, no max), so no stale definition survives a side switch.

**Rationale**: specs/138 established that re-hosting a control drops pending layout entries;
moving `Grid.Column` + column definitions keeps every control instance alive with its state
(tab, fold, width memory). The axaml keeps today's browser-left arrangement as its static
initial state, and `Body.Listen(vm.Settings)` runs during window init (before first
presentation), so a saved "Right" is applied before anything paints — no flash.

**Alternatives considered**: re-parenting the browser into a different container — rejected
(138's constraint); a second `BrowserView` instance — rejected: two instances would duplicate
the tab state and the last-tab memory (spec 095).

## D3 — Margins, the seam and the rail follow the side

**Decision**: the browser's 1px seam margin (`0,0,1,0` today) mirrors to `1,0,0,0` on the
right, and the splitter's negative-margin grab strip (`-4,0,-2,0`) mirrors to `-2,0,-4,0`, so
the seam and the grab strip keep facing the main view on either side. The browser mirrors
inside too (`BrowserView.SetSide`, called from `BodyLayout.ApplySide`): the icon rail swaps
its grid column with the body — and the columns' `Auto,*` definitions swap with it — so the
rail hugs the window's edge on either side; the rail divider moves to the rail's body-facing
edge (`0,0,1,0` ↔ `1,0,0,0`, gone while folded) and the active tab's orange tick follows via
a `rail-right` class on the root grid. Still no re-parenting: the swap is attached-property
and column-definition writes, so every control keeps its instance state.

**Rationale**: the rail is the browser's identity — docked right, it belongs on the window's
right edge (as in Studio One), not facing the main area. Mirroring the margins is two
assignments in `BodyLayout`; the internal mirror is one method in `BrowserView` plus one theme
style. The body's contents (search, lists, text) are not mirrored — reading direction is
unchanged.

## D4 — Bottom-panel spans key off the browser's column

**Decision**: `PlaceBottomPanels` computes the main view's column from the current side:
Bottom placement spans all three columns (side-independent, as today); Center placement sits
under the main view's column — column 2 today, column 0 with the browser right. The browser's
own RowSpan logic (full height in Center) is unchanged because it lives in its own column.

**Rationale**: the spec's Center + browser-right edge case. Keying off a single derived
`mainColumn` avoids a second hard-coded index drifting.

## D5 — Every reader of "the browser column" goes through `BodyLayout`

**Decision**: `MainWindow.Assistant.cs`'s `FitAssistant` reads
`BodyGrid.ColumnDefinitions[0].ActualWidth` today — with the browser right that measures the
main view. `BodyLayout` exposes the browser column's actual width (e.g. `BrowserColumnWidth`)
and `FitAssistant` uses it. A grep for `ColumnDefinitions[0]` / `ColumnDefinitions[2]` in the
main-window code confirmed `FitAssistant` is the only external reader of the body's browser
column; `MainWindow.Detail.cs` only hooks the splitter's double-click (side-agnostic).

**Rationale**: the spec's edge case "anything that measures the browser's width". One accessor
keeps the invariant in one place.

## D6 — The Layout page: a Browser section before the Detail panel; the preview learns the side

**Decision**: `LayoutSection.Build` gains a "Browser" section — `ChoiceCards` over
the `BrowserSide` enum with the existing `preferences.left` / `preferences.right` titles, caption `preferences.layout.browser_caption`
— placed as the first choice section (the browser is the outermost window panel).
`LayoutSchematic.Blocks` takes the browser side: the browser block's x becomes
`bodyRight − BrowserW` when Right (main starts at 0; the Centre-placed Detail block and the
track headers follow `mainX`/`mainW` automatically; the Bottom Detail block and the side area
are unchanged). `LayoutPreview.Show` passes the side through; the highlight uses the existing
`LayoutBlock.Browser` enum member.

**Rationale**: consistency with the page's existing sections (138 put the window-layout
choices here); the preview must reflect what the window does (FR-007). Section order puts the
new choice next to the preview it belongs to; existing sections keep their relative order.

**Alternatives considered**: a toggle in the View menu (like the header side) — out of issue
scope, not added.

## D7 — The note-names half is verification, not code

**Decision**: #624's "note names on the note lines" already ships as
`Settings.PianoRollLabelAllNotes` → `PianoRollView.LabelAllNotes` (wired in
`MainWindow.axaml.cs` at init and on `Settings.Changed`), default off = only C rows labelled
in chromatic mode = the old behaviour (#407, merged 2026-10-31). No piano-roll code changes.
A small headless check in `LayoutChecks` verifies the wiring still holds (setting off →
`LabelAllNotes` false; on → true), covering FR-009 / SC-005.

**Rationale**: the product direction ("option in settings, default as before") is exactly
what #407 delivered; rebuilding it would violate one-logical-change and risk regressions in
the keys-column renderer.

## Localization mechanics (confirmed)

The smoke check `DesignTokenCheck.Localization` requires every `Loc.T` key used in
`src/managed` to exist in `Nota.Application/Localization/en.json` and every en.json key to be
used. Two new keys are added (`preferences.layout.browser`,
`preferences.layout.browser_caption`); `preferences.left` / `preferences.right` are reused.
There is no French file in-repo to update.