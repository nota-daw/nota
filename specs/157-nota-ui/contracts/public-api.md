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
| `MeterFader` | Fixed, a gain from 0 to 1.5 | `Left`, `Right` are its meter; a click clears its peak marks and is not a change |

Meters, pickers, menus and graphs:

| Type | Form |
|---|---|
| `MeterBar` | `Left`, `Right` as gains, 1 at 0 dBFS; `Horizontal`, `Mono`; `Push` sets both at once; `Reset` |
| `GrMeter` | `Reduction` and `Maximum` in dB |
| `ColourPicker` | `Colour`, with `ChangeStarted` and `ChangeCompleted` |
| `RuleSection` | One `Child`, pressed into a device card |
| `MenuParts` | Makes menu items: command, danger, header, caption, value, switch, segments, colour grid; `AddGroups` puts the rules between groups |
| `NotaGraph` | The graph window and its parts, called from a control's `Render` |
| `FilterGraphBase` | Override `ResponseDb` and `CutoffHz`; `Spectrum` takes a `FilterSpectrum` over an `ISpectrumSource` |
| `LogAxis` | A frequency axis: `At(hz)` and `Hz(at)` |

`Default` is `NaN` until it is set; without one a control has nothing to go back to. `Readout` names a
`TextBlock` that shows the value. The mockup's value bar is `SliderTrack`; `Shell="True"` is the slider for
use outside a device card.
