// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Nota.Application;
using Nota.Application.Articulations;
using Nota.Application.Localization;

namespace Nota.App;

internal static class ArticulationEditorLayout
{
    internal static Control Labelled(string label, Control field) => new StackPanel
    {
        Spacing = 4,
        Children = { new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextTertiary }, field },
    };

    internal static TextBox Field(string text = "") => new()
    {
        Classes = { "field" }, Text = text, FontSize = 13, Height = 32, MinHeight = 0, VerticalContentAlignment = VerticalAlignment.Center,
    };

    internal static TextBlock Hint(string text) => new()
    {
        Text = text, FontSize = 11, LineHeight = 16, Foreground = NotaPalette.TextTertiary, TextWrapping = TextWrapping.Wrap,
    };

    internal static Button TextButton(string text, string tip, Action click)
    {
        var b = new Button { Height = 30, Padding = new Thickness(10, 0), FontSize = 12, Content = text };
        Help(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    internal static Button IconButton(GlyphKind kind, string tip, Action click)
    {
        var b = new Button
        {
            Width = NotaSize.Shell, Height = NotaSize.Shell, Padding = new Thickness(0), Content = new Glyph(kind, 12),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        };
        Help(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    internal static void Help(Control control, string text)
    {
        ToolTip.SetTip(control, new TextBlock { Text = text, MaxWidth = 290, TextWrapping = TextWrapping.Wrap, FontSize = 12 });
        ToolTip.SetShowDelay(control, 350);
        control.GotFocus += (_, e) =>
        {
            if (e.NavigationMethod == NavigationMethod.Tab) ToolTip.SetIsOpen(control, true);
        };
        control.LostFocus += (_, _) => ToolTip.SetIsOpen(control, false);
        control.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && ToolTip.GetIsOpen(control))
            {
                ToolTip.SetIsOpen(control, false);
                e.Handled = true;
            }
        };
    }

    internal static Border Card(Control body, double horizontal = 16, double vertical = 12) => new()
    {
        CornerRadius = NotaRadius.Card, Background = NotaPalette.Panel,
        Padding = new Thickness(horizontal, vertical), Child = body,
    };

    internal static Grid Columns(string widths, double gap, params Control[] items)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(widths), ColumnSpacing = gap };
        for (int i = 0; i < items.Length; i++)
        {
            Grid.SetColumn(items[i], i);
            grid.Children.Add(items[i]);
        }
        return grid;
    }

    internal static TextBlock Heading(string text) => new()
    {
        Text = text, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextHeading,
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    internal static Border Navigator(string title, ListBox list, Control tools, string tip, Control? empty = null, Control? hint = null)
    {
        list.Background = Brushes.Transparent;
        list.BorderThickness = new Thickness(0);
        list.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(TemplatedControl.CornerRadiusProperty, NotaRadius.Group),
                new Setter(Control.MinHeightProperty, 49d),
                new Setter(TemplatedControl.PaddingProperty, new Thickness(9, 1)),
                new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch),
            }
        });
        list.Styles.Add(new Style(x => x.OfType<ListBoxItem>().Class(":selected"))
        {
            Setters =
            {
                new Setter(TemplatedControl.BorderBrushProperty, NotaPalette.TextSecondary),
                new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(2, 0, 0, 0)),
            }
        });
        var label = Heading(title);
        Help(label, tip);
        var body = new Panel { Children = { list } };
        if (empty is not null) body.Children.Add(empty);
        var bottom = new StackPanel { Spacing = 9, Children = { tools } };
        if (hint is not null) bottom.Children.Add(hint);
        var grid = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 10, Children = { label, body, bottom } };
        Grid.SetRow(body, 1);
        Grid.SetRow(bottom, 2);
        var card = Card(grid, 10);
        card.Background = NotaPalette.SurfaceInset;
        return card;
    }

    internal static Grid Editor(Grid metadata, Button create, Button import, Button export,
        Border maps, Border arts, ScrollViewer editor, TextBlock status, Button assign, Button revert, Button save)
    {
        var toggle = new ToggleButton
        {
            Name = "MapLibrary", Content = Loc.T("articulations.manager.library"), Height = 30,
            Padding = new Thickness(12, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 12,
        };
        Help(toggle, Loc.T("articulations.manager.library_tip"));
        var commands = Columns("Auto,Auto,Auto", 8, import, export, create);
        commands.VerticalAlignment = VerticalAlignment.Center;
        var header = Card(Columns("Auto,*,Auto", 16, toggle, metadata, commands), 12, 8);
        var nav = Columns("Auto,Auto,*", 0, maps, arts, editor);
        bool? manual = null;
        bool wide = true;
        void ArrangeNavigation()
        {
            bool library = manual ?? wide;
            maps.IsVisible = library;
            arts.IsVisible = wide || !library;
            maps.Width = wide ? 218 : 204;
            arts.Width = wide ? 242 : 204;
            maps.Margin = new Thickness(0, 0, library ? 8 : 0, 0);
            arts.Margin = new Thickness(0, 0, arts.IsVisible ? 8 : 0, 0);
            toggle.IsChecked = library;
            toggle.Background = library ? NotaPalette.SurfaceHover : NotaPalette.Well;
            toggle.Foreground = NotaPalette.TextPrimary;
        }
        toggle.Click += (_, _) => { manual = toggle.IsChecked == true; ArrangeNavigation(); };
        nav.SizeChanged += (_, e) =>
        {
            bool next = e.NewSize.Width >= 1080;
            if (wide == next) return;
            wide = next;
            ArrangeNavigation();
        };
        ArrangeNavigation();
        var footer = Card(Columns("*,Auto,Auto,Auto", 10, status, assign, revert, save), 14, 10);
        footer.Background = NotaPalette.SurfaceInset;
        var root = new Grid { Margin = new Thickness(8), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8 };
        // Keep selection neutral in this window so articulation colours remain distinct.
        root.Resources["Brush.AccentSoft"] = NotaPalette.SurfaceHover;
        root.Resources["Brush.AccentBright"] = NotaPalette.TextHeading;
        root.Resources["Brush.Accent"] = NotaPalette.TextSecondary;
        root.Resources["Brush.TextOnAccent"] = NotaPalette.BgSunken;
        Grid.SetRow(nav, 1);
        Grid.SetRow(footer, 2);
        root.Children.Add(header);
        root.Children.Add(nav);
        root.Children.Add(footer);
        return root;
    }

    internal static Button Picker(string label, Action<Button> pick)
    {
        var b = new Button
        {
            Height = 32, MinWidth = 0, Padding = new Thickness(8, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = Columns("*,Auto", 3,
                new TextBlock { Text = label, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis },
                new Glyph(GlyphKind.ChevronDown, 10)),
        };
        b.Click += (_, _) => pick(b);
        return b;
    }

    internal static Control ActionCells(Control order, Control kind, Control channel, Control data1, Control data2, Control tools)
        => Columns("36,1.35*,1.2*,*,*,84", 6, order, kind, channel, data1, data2, tools);

    internal static Border ActionCard(StackPanel actions, Button add)
    {
        var title = Heading(Loc.T("articulations.manager.actions"));
        var sequence = Hint(Loc.T("articulations.manager.sequence"));
        sequence.VerticalAlignment = VerticalAlignment.Center;
        var header = Columns("Auto,*,Auto", 16, title, sequence, add);
        return Card(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                header,
                ActionCells(Hint(Loc.T("articulations.manager.order")), Hint(Loc.T("articulations.manager.message")),
                    Hint(Loc.T("articulations.manager.channel")), Hint(Loc.T("articulations.manager.data1")),
                    Hint(Loc.T("articulations.manager.data2")), new Panel()),
                actions,
            },
        });
    }

    internal static Border Properties(Articulation art, TextBox name, TextBox shortName, Control group,
        Control trigger, Control enabled, Control defaultChoice, Control colours, Control offset, Control lead, Control effective)
    {
        var heading = Heading(name.Text ?? "");
        heading.FontSize = 18;
        name.TextChanged += (_, _) => heading.Text = name.Text;
        var dot = new Border
        {
            Width = 14, Height = 14, CornerRadius = NotaRadius.Field, Background = ArticulationImportPreview.Swatch(art),
        };
        var title = Columns("Auto,*,Auto,Auto", 12, dot, heading, enabled, defaultChoice);
        var identity = Columns("1.7*,*", 10, Labelled(Loc.T("articulations.manager.name"), name),
            Labelled(Loc.T("articulations.manager.short_name"), shortName));
        var mode = Columns("*,1.15*", 10, Labelled(Loc.T("articulations.manager.group"), group),
            Labelled(Loc.T("articulations.manager.trigger"), trigger));
        var timing = Columns("*,1.15*", 10, Labelled(Loc.T("articulations.manager.note_offset"), offset),
            Labelled(Loc.T("articulations.manager.lead"), lead));
        var time = new StackPanel { Spacing = 6, Children = { timing, effective } };
        var palette = Labelled(Loc.T("articulations.manager.colour"), colours);
        var fields = new Grid { ColumnDefinitions = new("*,1.1*"), RowDefinitions = new("Auto,Auto"),
            RowSpacing = 12, ColumnSpacing = 16, Children = { identity, mode, palette, time } };
        Grid.SetColumn(mode, 1);
        Grid.SetRow(palette, 1);
        Grid.SetColumn(time, 1);
        Grid.SetRow(time, 1);
        // Stack pairs at narrow widths, keeping the same controls and keyboard focus.
        bool stacked = false;
        fields.SizeChanged += (_, e) =>
        {
            bool compact = e.NewSize.Width < 642;
            if (compact == stacked) return;
            stacked = compact;
            fields.ColumnDefinitions = new ColumnDefinitions(compact ? "*" : "*,1.1*");
            fields.RowDefinitions = new RowDefinitions(compact ? "Auto,Auto,Auto,Auto" : "Auto,Auto");
            for (int i = 0; i < fields.Children.Count; i++)
            {
                Grid.SetColumn(fields.Children[i], compact ? 0 : i % 2);
                Grid.SetRow(fields.Children[i], compact ? i : i / 2);
            }
        };
        return Card(new StackPanel { Spacing = 10, Children = { title, fields } });
    }

    // Keep the two sets of keys distinct in light themes too.
    private static readonly SolidColorBrush NaturalKey = NotaPalette.Derived(() =>
        NotaPalette.Kind == NotaThemeKind.Light ? NotaPalette.MiniKeyWhite.Color : NotaPalette.TextSecondary.Color);

    // A visual reference only. No MIDI is sent when editing a map.
    internal static Border Keyboard(MidiAction key, Articulation art)
    {
        var colour = ArticulationImportPreview.Swatch(art);
        var selectedInk = art.ColorArgb is uint argb
            ? new SolidColorBrush(NotaPalette.ReadableInkOn(Color.FromUInt32(argb)))
            : NotaPalette.InkOn((SolidColorBrush)colour);
        int pitch = key.Data1;
        int start = Math.Clamp(pitch / 12 - 1, 0, 6) * 12;
        // The last five-octave range ends at MIDI 127 (G9).
        int whites = start == 72 ? 33 : 35;
        var keys = new Grid
        {
            Height = 85, ColumnDefinitions = new ColumnDefinitions(string.Join(",", Enumerable.Repeat("*", whites))),
        };
        int column = 0;
        for (int n = start; n < Math.Min(128, start + 60); n++)
        {
            bool black = n % 12 is 1 or 3 or 6 or 8 or 10;
            var tile = new Border
            {
                Background = n == pitch ? colour : black ? NotaPalette.MiniKeyBlack : NaturalKey,
                Margin = new Thickness(0, 0, 1, 0), CornerRadius = NotaRadius.Fine,
            };
            if (black)
            {
                tile.VerticalAlignment = VerticalAlignment.Top;
                tile.Height = 51;
                var slot = Columns("7*,6*,7*", 0, new Panel(), tile, new Panel());
                Grid.SetColumn(slot, column - 1);
                Grid.SetColumnSpan(slot, 2);
                slot.ZIndex = 1;
                keys.Children.Add(slot);
            }
            else
            {
                Grid.SetColumn(tile, column++);
                if (n % 12 == 0)
                    tile.Child = new TextBlock
                    {
                        Text = SamplerModel.NoteName(n), FontSize = 10,
                        Foreground = n == pitch ? selectedInk : NotaPalette.InkOn(NaturalKey),
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, 0, 4),
                    };
                keys.Children.Add(tile);
            }
        }
        var pitchText = Hint(Loc.F("articulations.manager.pitch", SamplerModel.NoteName(pitch), pitch));
        var velocity = Hint(Loc.F("articulations.manager.velocity", key.Data2));
        var title = Columns("Auto,*,Auto", 14, Heading(Loc.T("articulations.manager.kind_keyswitch")), pitchText, velocity);
        var card = Card(new StackPanel { Spacing = 12, Children = { title, keys } });
        Help(card, Loc.T("articulations.manager.preview_tip"));
        return card;
    }
}
