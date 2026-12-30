# Nota.UI

The controls, icons and colour themes of the [Nota](https://github.com/nota-daw/nota) music workstation, for any Avalonia app: knobs, sliders, faders, number boxes, meters, menus, graphs, and four themes that switch while the app runs.

Needs **.NET 10** and **Avalonia 12**.

## Start

1. Add the packages:

   ```sh
   dotnet add package Nota.UI
   dotnet add package Avalonia.Themes.Fluent
   ```

2. Add the theme after Fluent in `App.axaml`:

   ```xml
   <Application xmlns="https://github.com/avaloniaui"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:nota="using:Nota.UI"
                x:Class="MyApp.App">
     <Application.Styles>
       <FluentTheme />
       <nota:NotaTheme Theme="studio-dark" />
     </Application.Styles>
   </Application>
   ```

3. Use the library's fonts in `Program.cs`. `WithNotaFonts` is in the `Nota.UI` namespace:

   ```csharp
   AppBuilder.Configure<App>().UsePlatformDetect().WithNotaFonts()
   ```

4. Give a window the theme's background and put a knob in it:

   ```xml
   <Window xmlns="https://github.com/avaloniaui"
           xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
           xmlns:nota="using:Nota.UI"
           x:Class="MyApp.MainWindow"
           Background="{DynamicResource Brush.BgApp}">
     <nota:Knob Label="Cutoff" Minimum="20" Maximum="20000" Default="1000" Value="1000"
                HorizontalAlignment="Center" VerticalAlignment="Center" />
   </Window>
   ```

Drag the knob up or down. Hold Shift for fine steps, double-click to reset.

## Themes

The built-in themes are `studio-dark`, `studio-light`, `ember-graphite` and `ember-paper`. All of these can change while the app runs:

| Property or method | What it does |
|---|---|
| `NotaTheme.Theme` | Wears a theme by its id |
| `NotaTheme.Accent` | Sets your own accent colour |
| `NotaTheme.TextSize` | Makes text smaller (−1) or larger (up to 2) |
| `NotaTheme.TryLoad` | Checks a theme file and wears it, or names its mistakes |

## Every control

The Nota.UI Showcase app shows each control in its states with the code for it: [`showcase/`](https://github.com/nota-daw/nota/tree/main/showcase).

## Licence

AGPL-3.0-only. The Geist fonts are under the SIL Open Font License 1.1. Both texts are in the package's `licenses` folder.
