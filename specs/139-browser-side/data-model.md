# Data model: Browser panel side (#624)

## Setting

`Settings.BrowserSide` — `Nota.Application/Settings.cs`, next to `ToolbarSide`:

| Field | Type | Default | Stored as | Rules |
|---|---|---|---|---|
| `BrowserSide` | `enum BrowserSide { Left = 0, Right = 1 }` | `Left` | number (System.Text.Json) | Missing (older settings file) or out-of-range reads as `Left` via `BrowserSides.Of` |

```csharp
public enum BrowserSide { Left, Right }

public static class BrowserSides
{
    /// <summary>The side in effect: Right only when stored exactly so, else Left.</summary>
    public static BrowserSide Of(Settings s) =>
        s.BrowserSide == BrowserSide.Right ? BrowserSide.Right : BrowserSide.Left;
}
```

Validation: none beyond the resolution rule — the value is only ever written by the Layout
page's two cards (or a settings file), so it is always one of the two enum members in practice.

## View model

`LayoutViewModel` (Nota.Presentation/Preferences) gains, mirroring `HeadersRight`:

| Member | Type | Behaviour |
|---|---|---|
| `BrowserSide` | `BrowserSide` | property, raises `PropertyChanged`; refresh re-reads `BrowserSides.Of(settings.Current)` |
| `ChooseBrowserSide(BrowserSide)` | method | writes `settings.Current.BrowserSide` + `Save()` only when it differs from the stored value; then refresh |

No new highlight block: the preview already has `LayoutBlock.Browser`.

## Preview geometry

`LayoutSchematic.Blocks(DetailPlacement placement, bool headersRight, BrowserSide browserSide)`
— one added parameter; the 0–1 unit frame keeps `Gap` between neighbours:

- `bodyRight = (1 − SideW) − Gap` (unchanged); side area unchanged.
- Browser block: `Left` → `(0, 0, BrowserW, center ? 1 : topH)` (today);
  `Right` → `(bodyRight − BrowserW, 0, BrowserW, center ? 1 : topH)`.
- Main block: `Left` → x = `BrowserW + Gap`; `Right` → x = 0, width = browser's x − Gap.
- Headers: stay inside the main block (`mainX` or `main.Right − headersW`) — unchanged code.
- Detail `Center`: under the main block (`mainX`, `mainW`) — unchanged code, correct on both
  sides automatically. Detail `Bottom`: across the body — unchanged.

## Window plumbing (Behaviour, not stored data)

Derived per render of the setting, owned by `BodyLayout`:

| Derived | Definition |
|---|---|
| `browserColumn` | `Right` → 2, else 0 |
| `mainColumn` | `Right` → 0, else 2 |
| browser column geometry | width = remembered `_browserWidth` (0 when hidden/maximised, Auto when folded), MinWidth 160 (0 when gone/folded), MaxWidth 480 |
| main column geometry | Width `*`, MinWidth 0, MaxWidth ∞ |
| browser margin | `Left` → `0,0,1,0`; `Right` → `1,0,0,0` |
| splitter margin | `Left` → `-4,0,-2,0`; `Right` → `-2,0,-4,0` |
| bottom panels (Center) | main column, span 1 (Bottom: span 3 — side-independent) |

State that must survive a side switch (all inside the untouched controls): fold state, last
tab, `BrowserTabMemory`, dragged width (`_browserWidth`), Detail height memory, pop-out.

## Verified-only entity (FR-009)

`Settings.PianoRollLabelAllNotes` (bool, default false) → `PianoRollView.LabelAllNotes`
(static, wired at init + on `Settings.Changed`). No model change; the headless check asserts
the wiring in both directions.