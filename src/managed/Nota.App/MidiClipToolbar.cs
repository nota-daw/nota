// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The MIDI editor owns one row in either host. Borrow the actual dock controls so track
// state, custom shortcuts, context menus and click handlers have a single owner.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nota.Application.Editing.EditTools;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class MidiClipToolbar : Border
{
    private readonly Action<double> _fit;
    private Border? _dockTabs;
    private readonly StackPanel _views = Row();
    private readonly StackPanel _window = Row();
    private readonly StackPanel _track = new() { Spacing = 8 };
    private readonly StackPanel _overflow = new() { Spacing = 10 };
    private readonly Button _more = new() { Name = "MidiMore", Classes = { "ghost" }, Content = new Glyph(GlyphKind.More, 16) };
    private readonly Button _picker = new() { Name = "MidiClipPicker", Classes = { "ghost" }, Padding = new Thickness(4, 0) };
    private readonly TextBlock _name = new()
    {
        FontSize = NotaType.TrackName, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Border _color = new() { Width = 4, Height = 18, CornerRadius = NotaRadius.Fine };

    private static StackPanel Row() => new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };

    internal MidiClipToolbar(Control devices, Border modes, Control settings, Control panel, Action<Button> choose)
    {
        Height = 40;
        Background = NotaPalette.Panel;
        BorderBrush = NotaPalette.Seam;
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(8, 0);
        _picker.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7,
            Children = { _color, _name, new Glyph(GlyphKind.ChevronDown, 9) },
        };
        _picker.Click += (_, _) => choose(_picker);
        MidiToolbarHelp.Attach(_picker);
        MidiToolbarHelp.Attach(_more, Loc.T("clip_editor.more"));
        MidiToolbarHelp.Attach(panel);
        _more.Flyout = new Flyout { Content = new StackPanel { Spacing = 10, Children = { _overflow, _track } } };
        _views.Children.Add(devices);
        var palette = new ClipToolPalette(ToolEditor.Midi);
        var grid = new Grid { ColumnDefinitions = new("Auto,Auto,Auto,Auto,*,Auto,*,Auto,Auto,Auto"), ColumnSpacing = 6 };
        void Place(Control control, int column)
        {
            Grid.SetColumn(control, column);
            grid.Children.Add(control);
        }
        Place(_picker, 1);
        Place(_more, 8);
        Child = grid;

        // Fixed-width icon groups and capped text leave enough slack at each breakpoint.
        // Move whole groups to the popover, keeping the original controls and their state.
        void Fit(double width)
        {
            if (_dockTabs is { } tabs)
            {
                tabs.Measure(Size.Infinity);
                // The breakpoints below already reserve 100 units for three icons.
                width -= Math.Max(0, tabs.DesiredSize.Width - 100);
            }
            _name.MaxWidth = width < 640 ? 70 : 134;
            void Group(Control control, int column, double minimum)
            {
                bool inline = width >= minimum;
                if (ReferenceEquals(control.Parent, inline ? grid : _overflow)) return;
                _more.Flyout.Hide();
                (control.Parent as Panel)?.Children.Remove(control);
                control.VerticalAlignment = VerticalAlignment.Center;
                if (inline) Place(control, column);
                else _overflow.Children.Add(control);
            }
            Group(_views, 0, 350);
            Group(modes, 2, 570);
            Group(palette, 3, 855);
            Group(settings, 5, 1150);
            Group(panel, 7, 500);
            Group(_window, 9, 440);
            _more.IsVisible = _overflow.Children.Count > 0 || _track.Children.Count > 0;
        }
        _fit = Fit;
        Fit(double.PositiveInfinity);
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    internal void SetClip(string name, IBrush brush)
    {
        _name.Text = name;
        _color.Background = brush;
        ToolTip.SetTip(_picker, Loc.F("clip_editor.choose_clip", name));
    }

    internal static Action<bool> Connect(ContentControl body, Border header, Border tabs, ContentControl track,
        StackPanel actions, params Button[] buttons)
    {
        var original = (Grid)header.Child!;
        var segments = ((StackPanel)tabs.Child!).Children.OfType<ToggleButton>().ToArray();
        var captions = segments.Select(button => button.Content).ToArray();
        GlyphKind[] icons = [GlyphKind.Device, GlyphKind.Grid, GlyphKind.SectionClip];
        var borrowed = new Control[] { tabs, track, actions }.Concat(buttons).ToArray();
        foreach (var button in buttons.Concat(actions.Children.OfType<Button>())) MidiToolbarHelp.Attach(button);
        for (int i = 0; i < segments.Length; i++)
            MidiToolbarHelp.Attach(segments[i], captions[i]?.ToString());

        body.PropertyChanged += (_, e) =>
        {
            if (e.Property != ContentControl.ContentProperty) return;
            if (e.OldValue is ClipEditorView previous)
            {
                previous.Toolbar._dockTabs = null;
                previous.Toolbar._more.Flyout!.Hide();
                foreach (var item in borrowed)
                {
                    ((Panel)item.Parent!).Children.Remove(item);
                    original.Children.Add(item);
                }
            }
            header.IsVisible = body.Content is not ClipEditorView;
            if (body.Content is not ClipEditorView current) return;
            foreach (var item in borrowed) original.Children.Remove(item);
            var toolbar = current.Toolbar;
            toolbar._dockTabs = tabs;
            toolbar._views.Children.Add(tabs);
            toolbar._track.Children.Add(track);
            toolbar._track.Children.Add(actions);
            foreach (var button in buttons) toolbar._window.Children.Add(button);
            toolbar._more.IsVisible = true;
        };

        bool? showingText = null;
        return text =>
        {
            if (showingText == text) return;
            showingText = text;
            for (int i = 0; i < segments.Length; i++)
            {
                segments[i].Content = text ? captions[i] : new Glyph(icons[i], 16);
                if (text) segments[i].ClearValue(TemplatedControl.PaddingProperty);
                else segments[i].Padding = new Thickness(7, 0);
            }
            if (body.Content is ClipEditorView editor)
                editor.Toolbar._fit(editor.Toolbar.Bounds.Width);
        };
    }
}

internal static class MidiToolbarHelp
{
    // A mouse click leaves Space with transport. Keyboard navigation needs the native
    // button actions and tab traversal in both the dock and the floating editor.
    internal static bool OwnsKey(KeyEventArgs e)
        => e.Key is Key.Space or Key.Enter or Key.Tab && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift &&
           e.Source is Control control && control.Classes.Contains(":focus-visible") &&
           control.FindAncestorOfType<MidiClipToolbar>() is not null;

    internal static void Attach(Control control, string? tip = null, string? name = null)
    {
        control.Focusable = control.IsTabStop = true;
        if (tip is not null) ToolTip.SetTip(control, tip);
        void Update() => AutomationProperties.SetName(control, name ?? ToolTip.GetTip(control) as string ?? "");
        Update();
        control.PropertyChanged += (_, e) => { if (e.Property == ToolTip.TipProperty) Update(); };
        control.GotFocus += (_, e) =>
        {
            if (e.NavigationMethod == NavigationMethod.Tab) ToolTip.SetIsOpen(control, true);
        };
        control.LostFocus += (_, _) => ToolTip.SetIsOpen(control, false);
        control.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.Enter or Key.Space) ToolTip.SetIsOpen(control, false);
        };
    }
}
