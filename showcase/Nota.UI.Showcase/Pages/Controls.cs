// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Nota.UI.Showcase.Pages;

/// <summary>Push buttons, icon buttons, chips and pills.</summary>
internal static class Buttons
{
    public static IEnumerable<Control> Build()
    {
        static Button Save(params string[] classes) => new Button { Content = "Save" }.Class(classes);
        static ToggleButton Icon(GlyphKind kind, bool on = false) => new ToggleButton { Content = new Glyph(kind, 16), IsChecked = on }.Class("tp-icon");
        static ToggleButton Drums(bool on = false, string style = "chip") => new ToggleButton { Content = "Drums", IsChecked = on }.Class(style);

        yield return new Example("Button", "Button", """
            <Button Classes="primary" Content="Export" />
            <Button Content="Cancel" />
            <Button Classes="ghost" Content="Learn more" />
            """,
            [new Button { Content = "Export" }.Class("primary"), new Button { Content = "Cancel" }, new Button { Content = "Learn more" }.Class("ghost")],
            [("Rest", Save().Still()), ("Hover", Save().In(":pointerover")), ("Pressed", Save().In(":pressed")), ("Focus", Save().In(":focus-visible")),
             ("Disabled", Save().Off()), ("Primary", Save("primary").Still())], open: true);

        yield return new Example("Icon button", "ToggleButton.tp-icon", """
            <ToggleButton Classes="tp-icon" IsChecked="True">
              <nota:Glyph Kind="Metronome" Size="16" />
            </ToggleButton>
            """,
            [Icon(GlyphKind.Metronome, true), Icon(GlyphKind.Follow), Icon(GlyphKind.Snap, true), Icon(GlyphKind.Automation)],
            [("Rest", Icon(GlyphKind.Loop).Still()), ("Hover", Icon(GlyphKind.Loop).In(":pointerover")), ("On", Icon(GlyphKind.Loop, true).Still()),
             ("Recording", Icon(GlyphKind.Record, true).Class("rec").Still()), ("Disabled", Icon(GlyphKind.Loop).Off())]);

        yield return new Example("Chip and pill", "ToggleButton.chip, .pill", """
            <ToggleButton Classes="chip" Content="Drums" IsChecked="True" />
            <ToggleButton Classes="pill" Content="Tap" />
            """,
            [Drums(true), new ToggleButton { Content = "Bass" }.Class("chip"), new ToggleButton { Content = "Vocals" }.Class("chip"), new ToggleButton { Content = "Tap" }.Class("pill")],
            [("Rest", Drums().Still()), ("On", Drums(true).Still()), ("Disabled", Drums().Off()), ("Pill", Drums(false, "pill").Still()), ("Pill on", Drums(true, "pill").Still())]);

        static TrackMixKey Key(TrackMixKind kind, bool on = false) => new() { Kind = kind, IsChecked = on };
        yield return new Example("Track buttons", "TrackMixKey", """
            <nota:TrackMixKey Kind="Mute" IsChecked="True" />
            <nota:TrackMixKey Kind="Solo" />
            <nota:TrackMixKey Kind="Arm" />
            """,
            [Key(TrackMixKind.Mute, true), Key(TrackMixKind.Solo), Key(TrackMixKind.Arm)],
            [("Mute on", Key(TrackMixKind.Mute, true).Still()), ("Solo on", Key(TrackMixKind.Solo, true).Still()), ("Armed", Key(TrackMixKind.Arm, true).Still()),
             ("Rest", Key(TrackMixKind.Mute).Still()), ("Silenced by a solo", new TrackMixKey { IsTinted = true }.Still()), ("Safe from solos", new TrackMixKey { Kind = TrackMixKind.Solo, IsSafe = true }.Still()),
             ("Track off", new TrackMixKey { IsChecked = true, IsDim = true }.Still())],
            "Mute, solo and arm. On is a solid state colour with ink that reads on it.");
    }
}

/// <summary>Switches, segment groups and check boxes.</summary>
internal static class Switches
{
    public static IEnumerable<Control> Build()
    {
        static ToggleSwitch Shell(bool on) => new() { IsOn = on, IsShell = true };
        static Control Labelled(ToggleSwitch s, string label)
        {
            Avalonia.Automation.AutomationProperties.SetName(s, label);
            s.TakeKeyboard();
            return Kit.Row(6, s, Kit.Text(label, "TextSecondary", 10));
        }
        yield return new Example("Switch", "ToggleSwitch", """
            <nota:ToggleSwitch IsShell="True" IsOn="True" />
            <nota:ToggleSwitch IsOn="True" />
            <nota:ToggleSwitch IsShell="True" IsLarge="True" />
            """,
            [Labelled(Shell(true), "Follow playhead"), Labelled(Shell(false), "Count in"), Kit.Device(Labelled(new ToggleSwitch { IsOn = true }, "Sync"))],
            [("Off", Shell(false).Still()), ("On", Shell(true).Still()), ("On, in a device", new ToggleSwitch { IsOn = true }.Still()),
             ("Large", new ToggleSwitch { IsOn = true, IsShell = true, IsLarge = true }.Still()), ("Disabled", Shell(false).Off()), ("Disabled, on", Shell(true).Off())], open: true);

        yield return new Example("Switch, drawn only", "SwitchTrack", """<nota:SwitchTrack IsOn="True" IsShell="True" />""",
            [new SwitchTrack { IsOn = true, IsShell = true }, new SwitchTrack { IsShell = true }],
            [("Off", new SwitchTrack { IsShell = true }), ("On", new SwitchTrack { IsOn = true, IsShell = true }), ("On, in a device", new SwitchTrack { IsOn = true }),
             ("Dim", new SwitchTrack { IsOn = true, IsDim = true })],
            "For a row that is itself the button: it shows the state and takes no clicks.");

        yield return new Example("Segments", "Border.segmented, ToggleButton.seg", """
            <Border Classes="segmented">
              <StackPanel Orientation="Horizontal">
                <ToggleButton Classes="seg" Content="Notes" IsChecked="True" />
                <ToggleButton Classes="seg" Content="Clip" />
              </StackPanel>
            </Border>
            """,
            [Common.Segments(["Notes", "Envelopes", "Clip"], 0)],
            [("Rest", Common.Segments(["Pre", "Post"], 0).Still()), ("One cell disabled", Common.Segments(["Pre", "Post", "Off"], 0, 2).Still()), ("Disabled", Common.Segments(["Pre", "Post"], 0).Off())],
            "Exactly one option is picked.");

        static Segments Strip(int picked) => new() { ItemsSource = ["LP", "BP", "HP", "Notch"], SelectedIndex = picked };
        var dim = Strip(1);
        dim.IsDim = true;
        yield return new Example("Segments in a device", "Segments", """<nota:Segments ItemsSource="{Binding Modes}" SelectedIndex="{Binding Mode}" />""",
            [Kit.Device(Strip(1))], [("Rest", Strip(0).Still()), ("Inactive", dim.Still())], "Two to four choices. More than four belong in a dropdown.");

        static CheckBox Check(bool? on, string? label = null) => new() { IsChecked = on, Content = label };
        yield return new Example("Check box", "CheckBox, CheckBox.table-check", """
            <CheckBox Content="Normalize" IsChecked="True" />
            <CheckBox Classes="table-check" IsChecked="True" />
            """,
            [Check(true, "Normalize"), Check(false, "Dither"), Check(true).Class("table-check"), Check(false).Class("table-check")],
            [("Off", Check(false).Still()), ("On", Check(true).Still()), ("Focus", Check(true).In(":focus-visible")), ("Disabled", Check(false).Off()),
             ("In a table", Check(true).Class("table-check").Still())]);
    }
}

/// <summary>Text, dropdown, search and number fields.</summary>
internal static class Fields
{
    public static IEnumerable<Control> Build()
    {
        static TextBox Field(string? text = "Lead vocal") => new TextBox { Text = text, PlaceholderText = "Track name", Width = 170 }.Class("field");
        yield return new Example("Text field", "TextBox.field", """<TextBox Classes="field" PlaceholderText="Track name" Width="170" />""",
            [Field(), Field(null)],
            [("Rest", Field().Still()), ("Placeholder", Field(null).Still()), ("Focus", Field().In(":focus")), ("Disabled", Field().Off())], open: true);

        static ComboBox Input() => new() { ItemsSource = new[] { "Input 1", "Input 2", "Inputs 1–2", "No input" }, SelectedIndex = 0, MinWidth = 110 };
        yield return new Example("Dropdown", "ComboBox", """
            <ComboBox SelectedIndex="0">
              <ComboBoxItem>Input 1</ComboBoxItem>
              <ComboBoxItem>Input 2</ComboBoxItem>
            </ComboBox>
            """,
            [Input()],
            [("Rest", Input().Still()), ("Hover", Input().In(":pointerover")), ("Focus", Input().In(":focus-visible")), ("Disabled", Input().Off())]);

        yield return new Example("Search", "SearchField", """<nota:SearchField Placeholder="Search sounds" Width="236" />""",
            [new SearchField { Placeholder = "Search sounds", Width = 236 }],
            [("Empty", new SearchField { Placeholder = "Search sounds", Width = 180 }.Still()), ("Filled", new SearchField { Text = "Warm", Width = 180 }.Still())]);

        static NumericUpDown Tempo() => new NumericUpDown { Value = 124, Minimum = 20, Maximum = 999, Increment = 1, Width = 110 }.Class("field");
        yield return new Example("Number with arrows", "NumericUpDown.field", """<NumericUpDown Classes="field" Minimum="20" Maximum="999" Value="124" Width="110" />""",
            [Tempo()], [("Rest", Tempo().Still()), ("Disabled", Tempo().Off())]);

        yield return new Example("Number", "DragNumber", """
            <nota:DragNumber Label="Tempo" Minimum="20" Maximum="999" Value="124" Default="120" Step="0.5" StringFormat="0.00 BPM" />
            """,
            [new DragNumber { Label = "Tempo", Minimum = 20, Maximum = 999, Value = 124, Default = 120, Step = 0.5, StringFormat = "0.00 BPM", FontSize = 13 },
             new DragNumber { Label = "Gain", Minimum = -60, Maximum = 6, Value = -6, Default = 0, Step = 0.1, StringFormat = "0.0 dB", FloorText = "−∞ dB", FontSize = 13 }],
            note: "Drag to change. Double-click the number to type.");

        var picker = new ColourPicker { Colour = Avalonia.Media.Color.Parse("#6A9FD8") };
        var code = new SelectableTextBlock { FontSize = 11 }.Res(TextBlock.ForegroundProperty, "Brush.TextPrimary");
        void Name() => code.Text = $"#{picker.Colour.R:X2}{picker.Colour.G:X2}{picker.Colour.B:X2}";
        picker.PropertyChanged += (_, e) => { if (e.Property == ColourPicker.ColourProperty) Name(); };
        Name();
        yield return new Example("Colour picker", "ColourPicker", """<nota:ColourPicker Colour="{Binding TrackColour}" />""",
            [picker, code], note: "Saturation and brightness on the area, the hue on the strip. Esc takes a drag back.");
    }
}

/// <summary>Menus, dialogs and tooltips.</summary>
internal static class Menus
{
    public static IEnumerable<Control> Build()
    {
        static MenuItem Item(string header, GlyphKind? icon = null, string? keys = null) => new()
        {
            Header = header, Icon = icon is { } kind ? new Glyph(kind, 14) : null, InputGesture = keys is null ? null : Avalonia.Input.KeyGesture.Parse(keys),
        };
        static object[] Items()
        {
            var height = Item("Height");
            MenuTrailing.SetContent(height, "Standard");
            return [Item("Copy", GlyphKind.Copy, "Ctrl+C"), Item("Duplicate", GlyphKind.Duplicate, "Ctrl+D"), Item("Paste", GlyphKind.Paste, "Ctrl+V").Off(), new Separator(),
                new MenuItem { Header = "Snap to grid", ToggleType = MenuItemToggleType.CheckBox, IsChecked = true }, height, new Separator(),
                Item("Delete", GlyphKind.Trash, "Delete").Class("danger")];
        }
        var menu = new ContextMenu();
        foreach (var item in Items()) menu.Items.Add(item);
        var open = new Button { Content = "Open menu", ContextMenu = menu };
        open.Click += (_, _) => menu.Open(open);
        yield return new Example("Menu", "ContextMenu, MenuItem", """
            <ContextMenu>
              <MenuItem Header="Copy" InputGesture="Ctrl+C" />
              <MenuItem Header="Height" nota:MenuTrailing.Content="Standard" />
              <Separator />
              <MenuItem Classes="danger" Header="Delete" />
            </ContextMenu>
            """,
            [open],
            [("Rest", Shown(Item("Copy", GlyphKind.Copy, "Ctrl+C"))), ("Hover", Shown(Item("Copy", GlyphKind.Copy, "Ctrl+C").In(":selected"))),
             ("Disabled", Shown(Item("Paste", GlyphKind.Paste, "Ctrl+V").Off())), ("Danger", Shown(Item("Delete", GlyphKind.Trash, "Delete").Class("danger")))],
            "Click the button, or right-click it.", open: true);

        var rows = new TrackMenu();
        var track = new Button { Content = "Open track menu" };
        track.Click += (_, _) => rows.Build().Open(track);
        yield return new Example("Rows in a menu", "MenuParts", Example.Source(nameof(TrackMenu)), [track],
            [("Header", Shown(MenuParts.Header("Lead vocal", new SolidColorBrush(Color.Parse("#6A9FD8")), "Audio · 3"))),
             ("Segments", Shown(MenuParts.Segments("Height", [("S", 0), ("L", 1)], 0, (_, _) => { }))),
             ("Value", Shown(MenuParts.ValueItem("Output", null, "Main"))),
             ("Switch", Shown(MenuParts.SwitchItem("Freeze", GlyphKind.Freeze, true, () => { })))],
            "What a menu acts on, a palette, a choice and a switch. The arrow keys reach them too.", inCSharp: true);

        yield return new Example("Dialog", "Border, Button", """
            <StackPanel Orientation="Horizontal" Spacing="8">
              <Button Content="Cancel" />
              <Button Classes="primary" Content="Delete" />
            </StackPanel>
            """, [Dialog()], note: "The safe answer comes first and the action has a verb.");

        var tip = new Button { Content = "Point at me" };
        ToolTip.SetTip(tip, "Turn the metronome on");
        yield return new Example("Tooltip", "ToolTip", """<Button Content="Metronome" ToolTip.Tip="Turn the metronome on" />""",
            [tip], [("Shown", new ToolTip { Content = "Turn the metronome on" }.In(":open"))]);
    }

    private static Control Shown(MenuItem item) => new Border { Child = item.Still(), Width = 200, Padding = new Thickness(4) }
        .Res(Border.BackgroundProperty, "Brush.SurfaceRaised").Res(Border.CornerRadiusProperty, "Radius.Group");

    private static Control Dialog()
    {
        var question = Kit.Text("Delete “Lead vocal” and its 4 clips? You can undo this.", "TextSecondary");
        question.TextWrapping = TextWrapping.Wrap;
        question.Margin = new Thickness(14, 12);
        var title = Kit.Text("Delete track", "TextHeading", 12, FontWeight.SemiBold);
        title.Margin = new Thickness(14, 10);
        var answers = Kit.Row(8, new Button { Content = "Cancel" }, new Button { Content = "Delete" }.Class("primary"));
        answers.HorizontalAlignment = HorizontalAlignment.Right;
        answers.Margin = new Thickness(14, 0, 14, 12);
        return new Border
        {
            Width = 320, Margin = new Thickness(8),
            Child = new StackPanel { Children = { title, new Border { Height = 1 }.Res(Border.BackgroundProperty, "Brush.Rule"), question, answers } },
        }.Res(Border.BackgroundProperty, "Brush.SurfaceRaised").Res(Border.CornerRadiusProperty, "Radius.Card").Res(Border.BoxShadowProperty, "Shadow.Modal");
    }
}

/// <summary>Tabs, lists and the scroll bar.</summary>
internal static class Lists
{
    public static IEnumerable<Control> Build()
    {
        yield return new Example("Tabs", "TabControl", """
            <TabControl>
              <TabItem Header="Devices" />
              <TabItem Header="Pattern" />
              <TabItem Header="Clip" />
            </TabControl>
            """,
            [new TabControl { Width = 300, Items = { Tab("Devices"), Tab("Pattern"), Tab("Clip") } }], open: true);

        var list = new ListBox { Width = 280 }.Class("browser");
        foreach (var (name, tag) in new[] { ("Warm keys", "Pad"), ("Glass bell", "Keys"), ("Deep sub", "Bass") }) list.Items.Add(Sound(name, tag));
        list.SelectedIndex = 0;
        yield return new Example("List", "ListBox.browser", """
            <ListBox Classes="browser" Width="280">
              <ListBoxItem>
                <Panel Height="30">
                  <Border Classes="RowEdge" Height="14" HorizontalAlignment="Left" />
                  <TextBlock Classes="RowName" Text="Warm keys" Margin="8,0" VerticalAlignment="Center" />
                </Panel>
              </ListBoxItem>
            </ListBox>
            """,
            [Well(list, 280, double.NaN), Well(Centred("No presets yet"), 280, 98)]);

        static ThinScrollBar Bar() => new() { Width = 200, Maximum = 100, ViewportSize = 35, Value = 20 };
        yield return new Example("Scroll bar", "ThinScrollBar", """<nota:ThinScrollBar Width="200" Maximum="100" ViewportSize="35" Value="20" />""",
            [Bar()], [("Rest", Bar().Still()), ("Everything fits", new ThinScrollBar { Width = 200, Maximum = 0, ViewportSize = 100 }.Still())]);
    }

    private static TabItem Tab(string header) => new() { Header = header, Content = new Border { Height = 48, Child = Centred(header) } };

    private static TextBlock Centred(string text)
    {
        var block = Kit.Text(text, "TextTertiary");
        block.HorizontalAlignment = HorizontalAlignment.Center;
        return block;
    }

    private static ListBoxItem Sound(string name, string tag)
    {
        var label = new TextBlock { Text = tag, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }.Class("RowTag");
        var row = new Panel { Height = 30, Children = { new Border { Height = 14, HorizontalAlignment = HorizontalAlignment.Left }.Class("RowEdge"), new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) }.Class("RowName"), label } };
        return new ListBoxItem { Content = row };
    }

    private static Border Well(Control child, double width, double height) => new Border { Child = child, Width = width, Height = height, ClipToBounds = true, VerticalAlignment = VerticalAlignment.Top }
        .Res(Border.BackgroundProperty, "Brush.SurfaceInset").Res(Border.CornerRadiusProperty, "Radius.Field");
}
