# Public form of Nota.UI

An app adds the theme after Fluent and starts with the library's fonts:

```xml
<Application.Styles>
  <FluentTheme />
  <nota:NotaTheme Theme="studio-dark" />
</Application.Styles>
```

| Member | Meaning |
|---|---|
| `NotaTheme.Theme` | Id of a built-in theme or of one loaded from a file; can change while running |
| `NotaTheme.Accent` | The app's own accent colour, or none |
| `NotaTheme.TextSize` | Step from −1 to 2 |
| `NotaTheme.TryLoad(json, out problems)` | Checks a theme file and wears it; on a mistake nothing changes and the mistakes are named |
| `NotaThemes.BuiltIn` | The four themes |
| `UiText.Lookup` | The app's translations |

Rules for every public control:

1. Value, range, default and label are Avalonia properties, so they bind.
2. `ChangeStarted` and `ChangeCompleted` bracket a drag; a click raises both.
3. It has a parameterless constructor and works from XAML.
4. Every public member has a summary comment. The build fails without one.

The value controls:

| Control | Range | Notes |
|---|---|---|
| `Knob`, `SliderTrack`, `ValueBar`, `VFader`, `MiniFader`, `PerformWheel` | `Minimum`, `Maximum` | `Label` also names the control for a screen reader and lets a value be typed |
| `PanKnob`, `PanBar` | Fixed, −1 to 1 | |
| `RangeSliderTrack` | `Minimum`, `Maximum` | `Low` and `High` in place of `Value`; `DefaultLow`, `DefaultHigh` |
| `DragNumber` | `Minimum`, `Maximum` | `Step` rounds; the unit is part of `StringFormat` |
| `TrackMixKey` | On or off | `Kind`, `IsChecked` |
| `Segments` | One of `ItemsSource` | `SelectedIndex`, −1 for none |

`Default` is `NaN` until it is set; without one a control has nothing to go back to. `Readout` names a
`TextBlock` that shows the value. The mockup's value bar is `SliderTrack`; `Shell="True"` is the slider for
use outside a device card.
