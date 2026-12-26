// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// One Pattern row's header (specs/123): colour, name, pitch, step count and the row's
// resolution chip. Holding it plays the row's note on the track; a double-click renames it;
// the right-click menu renames, re-pitches, detects the resolution or removes the row (a Drum
// Rack's pads make its rows, so there only rename and detect are offered).

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Presentation.Pattern;

namespace Nota.App.Pattern;

internal sealed class PatternRowHeader : Border
{
    private readonly PatternView _view;
    private readonly PatternRow _row;
    private readonly TextBlock _steps;
    private readonly TextBlock _resText;
    private readonly Border _chip;
    private readonly Grid _nameSlot;
    private readonly TextBlock _name;
    private StepResolution _res;

    public PatternRowHeader(PatternView view, PatternRow row, StepResolution res, int steps, IBrush hue, double height)
    {
        _view = view;
        _row = row;
        _res = res;
        Height = height;
        Background = Brushes.Transparent;
        BorderBrush = NotaPalette.Seam;
        BorderThickness = new Thickness(0, 0, 1, 0);
        Padding = new Thickness(10, 0, 8, 0);
        Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(this, row.HasCustomName && row.FromPad
            ? Loc.F("pattern.custom_name_pad", row.DefaultName)
            : Loc.F("pattern.row_tip", row.Name, PatternRows.NoteName(row.Pitch)));

        var swatch = new Border { Width = 4, Margin = new Thickness(0, 4), CornerRadius = NotaRadius.Fine, Background = hue };
        _name = PatternView.Text(row.Name, NotaType.Body, NotaPalette.TextPrimary);
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        var nameLine = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center, Children = { _name } };
        if (row.HasCustomName)   // a small mark: this name is the user's, not the pad's or the note's
            nameLine.Children.Add(new Border { Width = 4, Height = 4, CornerRadius = NotaRadius.Fine, Background = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center });
        _nameSlot = new Grid { Children = { nameLine }, ClipToBounds = true };

        // A row named after its note would say the pitch twice; the column stays, empty, so the
        // step counts and chips line up down the grid.
        string noteName = PatternRows.NoteName(row.Pitch);
        var pitch = PatternView.Text(row.Name == noteName ? "" : noteName, NotaType.Caption, NotaPalette.TextTertiary);
        pitch.Width = 28; pitch.TextAlignment = TextAlignment.Right;
        _steps = PatternView.Text(NotaNum.Str(steps, "0"), NotaType.Caption, NotaPalette.TextTertiary);
        _steps.Width = 20; _steps.TextAlignment = TextAlignment.Right;

        _resText = PatternView.Text(res.Id, NotaType.Caption, NotaPalette.TextSecondary);
        _chip = new Border
        {
            Height = Math.Min(18, height - 2), MinWidth = 48, CornerRadius = NotaRadius.Cell, Padding = new Thickness(6, 0), Background = NotaPalette.Well,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new DockPanel
            {
                LastChildFill = false,
                Children = { _resText, new Glyph(GlyphKind.CaretDown, 8) { Foreground = NotaPalette.TextTertiary, [DockPanel.DockProperty] = Dock.Right, Margin = new Thickness(4, 0, 0, 0) } },
            },
        };
        _chip.PointerEntered += (_, _) => _chip.Background = NotaPalette.SurfaceRaised;
        _chip.PointerExited += (_, _) => _chip.Background = NotaPalette.Well;
        _chip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(_chip).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            OpenResolutionMenu();
        };

        // Clear this row's notes: always laid out, its ink shows only while the row is hovered.
        var clearGlyph = new Glyph(GlyphKind.Cross, 10) { Foreground = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var clear = new Border
        {
            Width = 16, Height = Math.Min(16, height - 2), CornerRadius = NotaRadius.Switch, Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center, Child = clearGlyph,
        };
        ToolTip.SetTip(clear, Loc.T("pattern.clear_row_tip"));
        clear.PointerEntered += (_, _) => { clear.Background = NotaPalette.Well; clearGlyph.Foreground = NotaPalette.TextPrimary; };
        clear.PointerExited += (_, _) => { clear.Background = Brushes.Transparent; clearGlyph.Foreground = NotaPalette.TextTertiary; };
        clear.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(clear).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            _view.ClearRow(Pitch);
        };

        // Mute and solo, drawn as on a track header: the Well at rest, the amber / blue fill when on.
        double key = Math.Min(18, height - 2);
        (_mute, _muteText) = MuteSoloKey("M", key, Loc.T("pattern.mute_tip"), () => _view.ToggleMute(Pitch));
        (_solo, _soloText) = MuteSoloKey("S", key, Loc.T("pattern.solo_tip"), () => _view.ToggleSolo(Pitch));
        var keys = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Children = { _mute, _solo } };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto,Auto,Auto"), ColumnSpacing = 7 };
        Grid.SetColumn(_nameSlot, 1); Grid.SetColumn(clear, 2); Grid.SetColumn(keys, 3); Grid.SetColumn(pitch, 4); Grid.SetColumn(_steps, 5); Grid.SetColumn(_chip, 6);
        grid.Children.Add(swatch); grid.Children.Add(_nameSlot); grid.Children.Add(clear); grid.Children.Add(keys); grid.Children.Add(pitch); grid.Children.Add(_steps); grid.Children.Add(_chip);
        Child = grid;

        PointerEntered += (_, _) => { Background = NotaPalette.SurfaceHover; clearGlyph.Foreground = NotaPalette.TextTertiary; };
        PointerExited += (_, _) => { Background = Brushes.Transparent; clearGlyph.Foreground = Brushes.Transparent; };
        PointerPressed += OnPressed;
        PointerReleased += (_, e) => { _view.ReleaseHeld(); e.Pointer.Capture(null); };
        PointerCaptureLost += (_, _) => _view.ReleaseHeld();
    }

    internal int Pitch => _row.Pitch;

    private readonly Border _mute, _solo;
    private readonly TextBlock _muteText, _soloText;
    private bool _hasNotes;

    private static (Border, TextBlock) MuteSoloKey(string letter, double size, string tip, Action toggle)
    {
        var tb = new TextBlock
        {
            Text = letter, FontSize = NotaType.KeyLetter, FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var b = new Border
        {
            Width = size, Height = size, CornerRadius = NotaRadius.Cell, Child = tb,
            Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(b, tip);
        b.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            toggle();
        };
        return (b, tb);
    }

    /// <summary>The row's mute and solo as its notes say; an empty row has nothing to mute.</summary>
    public void SetMuteSolo(bool hasNotes, bool muted, bool soloed)
    {
        _hasNotes = hasNotes;
        Paint(_mute, _muteText, muted, NotaPalette.Mute);
        Paint(_solo, _soloText, soloed, NotaPalette.Solo);
    }

    private void Paint(Border key, TextBlock text, bool on, SolidColorBrush fill)
    {
        key.IsHitTestVisible = _hasNotes;
        key.Background = on ? fill : NotaPalette.Well;
        text.Foreground = on ? NotaPalette.InkOn(fill) : _hasNotes ? NotaPalette.TextSecondary : NotaPalette.TextDisabled;
    }

    public void SetResolution(StepResolution res, int steps)
    {
        _res = res;
        _resText.Text = res.Id;
        _steps.Text = NotaNum.Str(steps, "0");
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        var pt = e.GetCurrentPoint(this);
        if (pt.Properties.IsRightButtonPressed) { e.Handled = true; OpenRowMenu(); return; }
        if (!pt.Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (e.ClickCount >= 2) { _view.ReleaseHeld(); BeginRename(); return; }
        _view.Audition(Pitch);
        e.Pointer.Capture(this);
    }

    private void OpenResolutionMenu()
        => _view.ResolutionMenu(_chip, _res, r => _view.SetRowResolution(Pitch, r),
                                detect: () => _view.DetectRow(Pitch), applyAll: () => _view.SetAllResolutions(_res));

    private void OpenRowMenu()
    {
        var flyout = new MenuFlyout();
        var rename = MenuKit.Item(Loc.T("pattern.rename"), GlyphKind.Edit, BeginRename);
        var detect = MenuKit.Item(Loc.T("pattern.detect_resolution"), null, () => _view.DetectRow(Pitch));
        var clear = MenuKit.Item(Loc.T("pattern.clear_row"), GlyphKind.Cross, () => _view.ClearRow(Pitch));
        if (_row.FromPad)
        {
            MenuKit.AddGroups(flyout.Items, new Control[] { rename, detect }, new Control[] { clear });
        }
        else
        {
            var pitch = MenuKit.ValueItem(Loc.T("pattern.pitch"), GlyphKind.Note, PatternRows.NoteName(_row.Pitch));
            void Step(string label, int delta)
            {
                int to = _row.Pitch + delta;
                pitch.Items.Add(MenuKit.Item(label, null, () => _view.RepitchRow(Pitch, to), enabled: to is >= 0 and <= 127));
            }
            Step(Loc.T("pattern.semitone_up"), 1);
            Step(Loc.T("pattern.semitone_down"), -1);
            Step(Loc.T("pattern.octave_up"), 12);
            Step(Loc.T("pattern.octave_down"), -12);
            var remove = MenuKit.Danger(Loc.T("pattern.remove_row"), GlyphKind.Trash, () => _view.RemoveRow(Pitch));
            MenuKit.AddGroups(flyout.Items, new Control[] { rename, pitch, detect }, new Control[] { clear, remove });
        }
        flyout.ShowAt(this, showAtPointer: true);
    }

    private TextBox? _rename;

    /// <summary>Ends a rename and returns the name typed so far; null when there is none, or it is
    /// still the row's.</summary>
    internal string? TakeName()
    {
        var typed = _rename?.Text ?? "";
        bool changed = _rename is not null && typed != _row.Name;
        _rename = null;
        return changed ? typed : null;
    }

    // Rename in place: Enter or losing focus keeps it, Esc puts the old name back; an empty name
    // returns to the pad's or the note's.
    private void BeginRename()
    {
        if (_rename is not null) return;
        var box = _rename = new TextBox
        {
            Classes = { "field" }, Text = _row.Name, FontSize = NotaType.Body, MinHeight = 0, Height = Math.Min(22, Height - 4),
            Padding = new Thickness(4, 0), VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        void Finish(bool keep)
        {
            if (_rename is null) return;
            if (TakeName() is { } name && keep) { _view.RenameRow(_row, name); return; }   // rebuilds the grid
            _nameSlot.Children.Remove(box);
            _nameSlot.Children[0].IsVisible = true;
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Finish(true); }
            else if (e.Key == Key.Escape) { e.Handled = true; Finish(false); }
        };
        box.LostFocus += (_, _) => Finish(true);
        _nameSlot.Children[0].IsVisible = false;
        _nameSlot.Children.Add(box);
        box.AttachedToVisualTree += (_, _) => { box.Focus(); box.SelectAll(); };
    }
}
