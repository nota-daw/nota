# Research: Layout page in Preferences

## D1 — How Center rearranges the window

**Decision**: fold `BrowserGrid` into `BodyGrid`. `BodyGrid` gets columns
`[browser 344 (160–480)] [splitter Auto] [*]`; its rows stay the dynamic list built by
`LayoutBottomPanels` (`main`, mixer splitter + mixer?, detail splitter + detail).

| Element | Bottom | Center |
|---|---|---|
| Browser, BrowserSplitter | row 0, RowSpan 1 | row 0, RowSpan = all rows |
| MainContent | row 0, column 2 | row 0, column 2 |
| MixerSplitter, MixerPanel, DetailSplitter, DetailEdge, DetailPanel | column 0, ColumnSpan 3 | column 2, ColumnSpan 1 |

**Rationale**: only attached properties change, so no control is re-hosted: the Detail body,
clip editors, Mixer and browser keep their state, scroll and pending layout. Row heights,
`FitBottomPanels`, the Detail edge drag and the height memory work on the same rows as today.

**Alternatives considered**: re-parenting the browser into `WorkGrid` (loses browser tree state,
splits its width logic across two grids); re-parenting Mixer + Detail under `MainContent`
(re-hosting the Detail body drops layout entries, see `MainWindow.DetailWindow.cs`); a second
nested grid per placement (duplicate splitter wiring).

## D2 — Maximised Detail panel

**Decision**: while maximised, the Detail rows span all three columns whatever the placement,
the browser, its splitter and `MainContent` are hidden, and the browser column is set to width 0
(MinWidth 0); un-maximising restores the column from the browser's own state (folded → Auto,
else the remembered width). Today `BrowserGrid.IsVisible = !on` did the same in one line.

**Rationale**: identical behaviour to today in both placements.

## D3 — Browser column ownership

**Decision**: one helper, `ApplyBrowserColumn()`, sets column 0 from three inputs — folded to
the rail, Detail maximised, remembered width — and is called from the fold handler, the reset
double-click and `SetDetailMaximized`. `FitAssistant` reads `BodyGrid.ColumnDefinitions[0]`.

## D4 — The setting

**Decision**: `enum DetailPlacement { Bottom = 0, Center = 1 }` in `Nota.Application`,
`Settings.DetailPanelPlacement` default `Bottom`. Readers normalise: any value other than
`Center` is `Bottom` (an unknown number from a later version falls back, FR / edge case).

**Rationale**: settings enums are stored as numbers (`ClipPanelSide`); an old file has no key and
reads the default. A bool was rejected so a later Right placement does not need a migration.

## D5 — View model shape

**Decision**: `LayoutViewModel(ISettingsService)` in `Nota.Presentation/Preferences`, modelled
on `AppearanceViewModel`: `Placement`, `HeadersRight`, `Highlight` (Detail / Headers);
`ChoosePlacement`, `ChooseHeadersRight` write only a changed value then refresh;
`Attach`/`Detach` follow `settings.Changed` (the View menu's header toggle). `HeadersRight` and
`ChooseHeadersRight` leave `AppearanceViewModel`.

The clip editor panel side stays owned by `ClipPanelPrefs` (Nota.App static that the main window
saves); `LayoutSection` wires its cards to `ClipPanelPrefs.SetSide` and `SideChanged`, exactly as
`PreferencesWindow.Editing.cs` does today.

## D6 — Preview drawing

**Decision**: `LayoutSchematic.Blocks(placement, headersRight)` returns named rectangles in a unit
space (browser, main view, header strip, Mixer omitted, Detail panel, side area); `LayoutPreview`
(an Avalonia `Control`) scales them into its bounds and draws them with theme brushes —
surface fill, 1px seam stroke, the highlighted block in the soft accent tint with an accent
stroke. Redraw on `Placement`/`HeadersRight`/`Highlight` change and on theme change.

**Rationale**: geometry is unit-testable without a UI; the control is a dumb painter. The side
area is drawn as a fixed right column so the "Detail never goes under it" rule is visible.

## D7 — Cards

**Decision**: `ChoiceCards.Build<T>(items (value, title, description), current, choose)` — a
`UniformGrid`-like row of `RadioButton`s (one group) with a two-line template (title in
foreground, description muted), style class `choice-card`: shell surface, 1px seam border; checked
= soft accent tint fill + accent border; focus ring as the app's other toggles. Radio semantics
give arrow-key movement and the checked state to assistive tech; `AutomationProperties.Name` =
title. Pointer-over or focus within a section sets `LayoutViewModel.Highlight`.
