# Data model: Layout page in Preferences

## DetailPlacement (new, `Nota.Application`)

| Value | Number | Meaning |
|---|---|---|
| `Bottom` | 0 | Mixer + Detail across the body's full width, under browser and main view (default, today) |
| `Center` | 1 | Mixer + Detail under the main view only; the browser runs full height |

`Settings.DetailPanelPlacement : DetailPlacement = Bottom`. Read through
`DetailPlacements.Of(Settings)` → `Center` only when the stored value is exactly `Center`,
otherwise `Bottom`.

## Reused settings (unchanged)

- `Settings.ArrangementHeadersRight : bool` — track-header side (#72).
- `Settings.ClipPanelSide : ClipPanelSide { Left, Right }` — clip editor panel side (specs/125),
  held at run time by `ClipPanelPrefs`.

## LayoutViewModel (new, `Nota.Presentation.Preferences`)

| Member | Kind | Rule |
|---|---|---|
| `Placement` | observable | mirrors the normalised setting |
| `HeadersRight` | observable | mirrors `ArrangementHeadersRight` |
| `Highlight` | observable `LayoutBlock` | `Detail` by default; set by the page on hover / focus |
| `ChoosePlacement(DetailPlacement)` | method | writes + saves only when different; then refreshes |
| `ChooseHeadersRight(bool)` | method | same rule |
| `Attach()` / `Detach()` | methods | one `settings.Changed` subscription at most; reattach re-reads |

## LayoutSchematic (new, `Nota.Presentation.Preferences`)

`Blocks(DetailPlacement, bool headersRight) → IReadOnlyList<SchematicBlock>`;
`SchematicBlock(LayoutBlock Kind, double X, double Y, double W, double H)` in a 0–1 unit space.
`LayoutBlock { Browser, Main, Headers, Detail, Side }`.

Invariants (tested):
- Browser, Main, Detail and Side never overlap; Headers lies inside Main.
- Bottom: Detail.X == Browser.X, Detail.W spans browser + main; Browser.H == Main.H.
- Center: Detail.X == Main.X, Detail.W == Main.W; Browser.H spans Main + Detail.
- Headers sits inside Main on the left edge (headersRight false) or right edge (true).
- Side is the rightmost full-height column in both placements.
