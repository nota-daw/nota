// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Nota.UI.Showcase.Pages;

/// <summary>The front page: the themes and a way into each control family.</summary>
internal static class Overview
{
    public static IEnumerable<Control> Build() =>
    [
        Common.Heading("Themes"), Common.ThemeCards(),
        Common.Heading("Controls"),
        Kit.Cards(Page.All.Where(p => p.IsFamily).Select(Card).ToArray()),
    ];

    private static Control Card(Page page)
    {
        var preview = new Border { Height = 58, Child = Preview(page).Still(), IsHitTestVisible = false };
        var name = Kit.Text(page.Name, "TextPrimary", 12, FontWeight.SemiBold);
        name.TextWrapping = TextWrapping.Wrap;
        var card = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Height = double.NaN, MinHeight = 130, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(9, 12), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = Kit.Column(10, preview, Kit.Column(2, name, Kit.Text($"{page.Count} controls", "TextTertiary", 10))),
        };
        card.Click += (_, _) => card.FindAncestorOfType<MainView>()?.Open(page);
        return card;
    }

    private static Control Preview(Page page)
    {
        Control shown = page.Name switch
        {
            "Buttons" => Kit.Row(8, new ToggleButton { Content = new Glyph(GlyphKind.Loop, 16), IsChecked = true }.Class("tp-icon"), new ToggleButton { Content = "Drums", IsChecked = true }.Class("chip")),
            "Switches and segments" => Kit.Row(12, new ToggleSwitch { IsOn = true, IsShell = true }, Common.Segments(["Pre", "Post"], 0)),
            "Fields" => new TextBox { Text = "Lead vocal", Width = 120 }.Class("field"),
            "Menus and dialogs" => new ToolTip { Content = "Tooltip" }.In(":open"),
            "Knobs" => Kit.Row(12, new Knob { Accent = true, Value = 0.62 }, new Knob { Accent = true, Value = 0.35 }),
            "Sliders and faders" => new SliderTrack { Shell = true, Width = 120, Value = 0.7, Label = "Volume", StringFormat = Value.Percent },
            "Meters" => new MeterBar { Horizontal = true, Width = 120, Left = 0.7, Right = 0.45 },
            "Tabs and lists" => new TabControl { Items = { new TabItem { Header = "Devices" }, new TabItem { Header = "Clip" } } },
            "Graphs" => new WaveformGraph { Width = 120, Height = 58 },
            _ => throw new ArgumentException($"{page.Name} has no preview", nameof(page)),
        };
        shown.HorizontalAlignment = HorizontalAlignment.Center;
        shown.VerticalAlignment = VerticalAlignment.Center;
        return shown;
    }
}

/// <summary>Every colour key, by what it is for.</summary>
internal static class Colours
{
    internal static readonly (string Group, string Keys)[] Groups =
    [
        ("Surfaces", "SurfaceAbyss BgApp BgSunken SurfaceDeep Panel SurfaceCard SurfaceInset SurfaceRaised SurfaceHover LaneB"),
        ("Device depth", "DeviceSection DeviceHeader Groove KnobCap Well WellTrack KnobTrack Bevel"),
        ("Lines", "Seam Rule GridBeat GridBar"),
        ("Ink", "TextHeading TextPrimary TextStrong TextSecondary TextMuted TextTertiary TextDisabled TextOnAccent"),
        ("Orange", "Accent AccentBright AccentSoft AccentDeep AccentEdge"),
        ("States", "Mute Solo Record Success Warning Danger"),
        ("Meters", "MeterSafe MeterHot MeterOver"),
        ("Track colours", "Track1 Track2 Track3 Track4 Track5 Track6 Track7 Track8 Track9"),
        ("Graphs", "VizInk VizGrid ChromaTeal ChromaRose ChromaSteel"),
    ];

    public static IEnumerable<Control> Build()
    {
        yield return Common.ThemeCards();
        foreach (var (group, keys) in Groups)
        {
            yield return Common.Heading(group);
            yield return Kit.Wrap(8, keys.Split(' ').Select(k => Swatch("Brush." + k)).ToArray());
        }
    }

    private static Control Swatch(string key)
    {
        var box = new Border { Width = 34, Height = 34, BorderThickness = new Thickness(1) }
            .Res(Border.BackgroundProperty, key).Res(Border.BorderBrushProperty, "Brush.Rule").Res(Border.CornerRadiusProperty, "Radius.Cell");
        var hex = Kit.Text("", "TextTertiary", 10);
        void Read()
        {
            if (box.Background is not ISolidColorBrush { Color: var c }) return;
            hex.Text = c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";
        }
        var button = new Button
        {
            Width = 168, Height = 46, Padding = new Thickness(6), HorizontalContentAlignment = HorizontalAlignment.Left,
            Content = Kit.Row(9, box, Kit.Column(1, Kit.Text(key["Brush.".Length..], "TextPrimary", 11, FontWeight.Medium), hex)),
        }.Class("ghost");
        button.Click += (_, _) => _ = button.FindAncestorOfType<MainView>()?.Copy(key);
        Common.WhileWorn(button, Read);
        return button;
    }
}

/// <summary>The type scale, shown with the theme's own text classes.</summary>
internal static class TypeScale
{
    private static readonly (string Role, string Class, string Sample)[] Scale =
    [
        ("Readout", "Readout", "124.00"), ("Title", "Title", "Export audio"), ("Heading", "Heading", "Audio device"),
        ("Name", "Name", "Lead vocal"), ("Value", "Value", "−6.0 dB"), ("Caption", "Caption", "Quantize"),
        ("Section label", "SectionLabel", "Tempo and time"), ("Device name", "DeviceName", "Analog poly"),
        ("Device section", "DeviceSection", "Filter"), ("Row label", "RowLabel", "Attack"), ("Knob label", "KnobLabel", "Cutoff"),
        ("Axis", "Axis", "20k Hz"),
    ];

    public static IEnumerable<Control> Build()
    {
        yield return Kit.Table("120,120,90,*", ["Role", "Class", "Size and weight", "Sample"], Scale.Select(s =>
        {
            var sample = new TextBlock { Text = s.Sample, VerticalAlignment = VerticalAlignment.Center }.Class(s.Class);
            var size = Kit.Text("", "TextSecondary");
            void Read() => size.Text = FormattableString.Invariant($"{sample.FontSize:0.#} / {(int)sample.FontWeight}");
            sample.AttachedToVisualTree += (_, _) => Read();
            sample.PropertyChanged += (_, e) => { if (e.Property == TextBlock.FontSizeProperty || e.Property == TextBlock.FontWeightProperty) Read(); };
            return new Control[] { Kit.Text(s.Role, "TextSecondary"), Kit.Text(s.Class, "TextTertiary"), size, sample };
        }));
        yield return Common.Heading("Weights");
        yield return Kit.Table("120,*", ["Weight", "Sample"], new[] { ("Regular", FontWeight.Regular), ("Medium", FontWeight.Medium), ("SemiBold", FontWeight.SemiBold), ("Bold", FontWeight.Bold) }
            .Select(w => new Control[] { Kit.Text(w.Item1, "TextSecondary"), Kit.Text("Record, arrange, mix 0123456789", "TextPrimary", 16, w.Item2) }));
    }
}

/// <summary>Each ink on the surfaces it is used on.</summary>
internal static class TextStates
{
    private static readonly (string State, string Key)[] Inks =
    [
        ("Heading", "TextHeading"), ("Primary", "TextPrimary"), ("Secondary", "TextSecondary"), ("Label, placeholder", "TextTertiary"),
        ("Disabled", "TextDisabled"), ("Danger", "DangerBright"), ("Picked", "AccentBright"),
    ];

    public static IEnumerable<Control> Build()
    {
        static Control On(string ground, string ink)
        {
            var text = Kit.Text("Lead vocal", ink);
            return new Border { Child = text, Padding = new Thickness(10, 8) }.Res(Border.BackgroundProperty, "Brush." + ground);
        }
        yield return Kit.Table("130,120,*,*,*", ["State", "Key", "On panel", "On raised", "On sunken"],
            Inks.Select(i => new Control[] { Kit.Text(i.State, "TextSecondary"), Kit.Text(i.Key, "TextTertiary"), On("Panel", i.Key), On("SurfaceRaised", i.Key), On("BgSunken", i.Key) }));
        yield return Common.Heading("In place");
        var trimmed = Kit.Text("Long track name that trims", "TextPrimary");
        trimmed.Width = 86;
        trimmed.TextTrimming = TextTrimming.CharacterEllipsis;
        yield return Kit.Panel(Kit.Wrap(24, Kit.Row(4, Kit.Text("124.00", "TextPrimary", 10.5), Kit.Text("BPM", "TextTertiary", 10.5)),
            trimmed, Kit.Text("No clips yet", "TextTertiary")), 14);
    }
}

/// <summary>Corners, depth and spacing.</summary>
internal static class Shapes
{
    public static IEnumerable<Control> Build()
    {
        yield return Common.Heading("Corners");
        yield return Row(["Radius.Card", "Radius.Group", "Radius.Field", "Radius.Cell", "Radius.ValueBar", "Radius.Switch", "Radius.Fine", "Radius.Docked"],
            key => new Border { Width = 64, Height = 44 }.Res(Border.BackgroundProperty, "Brush.SurfaceHover").Res(Border.CornerRadiusProperty, key));
        yield return Common.Heading("Depth");
        yield return Row(["Shadow.Card", "Shadow.Section", "Shadow.Groove", "Shadow.Lifted", "Shadow.Popover"],
            key => new Border { Width = 96, Height = 60 }.Res(Border.CornerRadiusProperty, "Radius.Group").Res(Border.BoxShadowProperty, key)
                .Res(Border.BackgroundProperty, key switch { "Shadow.Section" => "Brush.DeviceSection", "Shadow.Groove" => "Brush.Groove", "Shadow.Lifted" => "Brush.SurfaceHover", _ => "Brush.SurfaceRaised" }));
        yield return new Example("Section of a device card", "RuleSection", """
            <nota:RuleSection Padding="12,10">
              <TextBlock Text="Envelope" />
            </nota:RuleSection>
            """,
            [new RuleSection { Padding = new Thickness(12, 10), Child = Kit.Text("Envelope") },
             new RuleSection { Padding = new Thickness(12, 10), Filled = false, Child = Kit.Text("Without a fill") }]);
        yield return Common.Heading("Spacing");
        yield return Row(["Space.DeviceHair", "Space.DeviceGap", "Space.DeviceInset", "Space.Tile", "Space.Inset"],
            key => new Border { Height = 24, HorizontalAlignment = HorizontalAlignment.Left }.Res(Border.BackgroundProperty, "Brush.TextTertiary").Res(Layoutable.WidthProperty, key));
    }

    private static Control Row(string[] keys, Func<string, Control> shape) =>
        Kit.Panel(Kit.Wrap(24, keys.Select(k => (Control)Kit.Column(8, shape(k), Kit.Text(k, "TextTertiary", 9.5))).ToArray()), 14);
}

/// <summary>The whole icon set.</summary>
internal static class Icons
{
    public static IEnumerable<Control> Build()
    {
        yield return new Example("Icon", "Glyph", """<nota:Glyph Kind="Metronome" Size="16" />""",
            [new Glyph(GlyphKind.Metronome, 16), new Glyph(GlyphKind.Metronome, 24)],
            [("Rest", new Glyph(GlyphKind.Loop, 16).Res(Glyph.ForegroundProperty, "Brush.TextSecondary")),
             ("On", new Glyph(GlyphKind.Loop, 16).Res(Glyph.ForegroundProperty, "Brush.AccentBright")),
             ("Disabled", new Glyph(GlyphKind.Loop, 16).Res(Glyph.ForegroundProperty, "Brush.TextDisabled"))], open: true);
        yield return Kit.Wrap(4, Enum.GetValues<GlyphKind>().OrderBy(k => k.ToString(), StringComparer.Ordinal).Select(Icon).ToArray());
    }

    private static Control Icon(GlyphKind kind)
    {
        var name = Kit.Text(kind.ToString(), "TextTertiary", 9.5);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        var button = new Button
        {
            Width = 92, Height = 58, Padding = new Thickness(4), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = Kit.Column(6, new Glyph(kind, 20) { HorizontalAlignment = HorizontalAlignment.Center }.Res(Glyph.ForegroundProperty, "Brush.TextSecondary"), name),
        }.Class("ghost");
        ToolTip.SetTip(button, kind.ToString());
        button.Click += (_, _) => _ = button.FindAncestorOfType<MainView>()?.Copy($"GlyphKind.{kind}");
        return button;
    }
}
