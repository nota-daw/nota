// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation.Preferences;

namespace Nota.App.Features.Preferences;

/// <summary>The Custom popover of the accent row: spectrum and hue, before/after chip and hex, how each theme would
/// wear the colour, and a note. Closing it keeps the last accepted colour; Esc puts the accent back.</summary>
internal sealed class AccentPopover
{
    private readonly ISettingsService _settings;
    private readonly AccentChoice _before = NotaThemeService.Accent;
    private readonly AccentPreview _session;
    private readonly uint _start;
    private readonly ColourPicker _picker = new();
    private readonly Border _oldHalf, _newHalf = new() { Width = 18 };
    private readonly TextBox _hex = new() { Classes = { "field" }, FontSize = 12, FontFamily = NotaFonts.ValuesFamily, Height = 22, MinHeight = 22, Width = 216 - 38 - 6, MaxLength = 7 };
    private readonly TextBlock _note = new() { FontSize = 11, LineHeight = 15, Height = 30, Width = ColourPicker.W, TextWrapping = TextWrapping.Wrap, Foreground = NotaPalette.TextMuted };
    private readonly List<(Border Fill, Ellipse Dot)> _cells = [];
    private readonly Flyout _flyout;
    private string _shown;   // what the hex field holds; TextChanged can arrive late
    private bool _cancelled, _typing;
    private AccentChoice? _held;   // accepted when the drag began

    public AccentPopover(ISettingsService settings)
    {
        _settings = settings;
        _session = new AccentPreview(_before, NotaThemeService.SetAccent);
        var worn = NotaAccent.AccentIn(NotaPalette.Theme ?? NotaThemes.Default, _before);
        // The last custom colour is offered again (US2-5); the worn accent only when there is none.
        _start = _before.Custom ?? AccentSettings.RememberedCustom(settings.Current) ?? NotaAccent.ToRgb(worn);
        _shown = Accent.Hex(_start);
        _oldHalf = new Border { Width = 18, Background = new ImmutableSolidColorBrush(worn) };
        ToolTip.SetTip(_oldHalf, Loc.T("preferences.accent_before"));
        var chip = new Border
        {
            Height = 22, CornerRadius = NotaRadius.Field, BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(1), ClipToBounds = true,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _oldHalf, _newHalf } },
        };
        Body = new StackPanel
        {
            Spacing = 8, Width = ColourPicker.W,
            Children =
            {
                _picker, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { chip, _hex } },
                new TextBlock { Text = Loc.T("preferences.accent_in_themes"), Classes = { "CellLabel" } },
                ThemeStrip(), _note,
            },
        };
        _flyout = new Flyout { Content = Body, Placement = PlacementMode.BottomEdgeAlignedLeft };
        _picker.Set(_start);
        _hex.Text = _shown;
        ShowStart();
        Listen();
    }

    public Control Body { get; }
    public bool IsOpen => _flyout.IsOpen;

    public void Open(Control anchor)
    {
        _flyout.ShowAt(anchor);
        Dispatcher.UIThread.Post(() => { _hex.SelectAll(); _hex.Focus(); }, DispatcherPriority.Input);
    }

    public void Close() => _flyout.Hide();

    private void Listen()
    {
        _picker.ColourChanged += Try;
        // The colour an undone drag began on may be one that nothing had applied, such as the remembered one.
        _picker.DragStarted += () => _held = _session.Current;
        _picker.DragTakenBack += () =>
        {
            _session.Return(_held);
            if (_held is null && _shown == Accent.Hex(_start)) ShowStart();
        };
        _hex.TextChanged += (_, _) =>
        {
            if (_typing || !Accent.TryParseHex(_hex.Text, out var rgb) || (_hex.Text ?? "").Trim().TrimStart('#').Length is not (3 or 6)
                || Accent.Hex(rgb) == _shown) return;
            _picker.Set(rgb);
            Typed(rgb);
        };
        // Return keeps the colour in the field — also the remembered one the picker opened on,
        // which nothing has applied yet. A refused colour is not worn; closing keeps the last
        // colour that was accepted, or puts back the accent from before.
        _hex.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            if (Accent.TryParseHex(_hex.Text, out var rgb) && _session.Accepted != rgb) Typed(rgb);
            Close();
            e.Handled = true;
        };
        // Esc: back to what was worn before, and close. Caught on the way down so the
        // flyout's own Esc handling cannot close it first.
        Body.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            _cancelled = true;
            Close();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        _flyout.Closed += (_, _) => _session.Close(_cancelled, choice =>
        {
            AccentSettings.Store(_settings.Current, choice);
            _settings.Save();
        });
    }

    private UniformGrid ThemeStrip()
    {
        var themes = NotaThemes.BuiltIn;
        var strip = new UniformGrid { Columns = themes.Count, Width = ColourPicker.W };
        foreach (var t in themes)
        {
            var fill = new Border { Height = 14, CornerRadius = NotaRadius.Field, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(1) };
            var dot = new Ellipse { Width = 4, Height = 4, Fill = NotaPalette.TextPrimary, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 2, 0), IsVisible = false };
            var cell = new StackPanel
            {
                Spacing = 3, Margin = new Thickness(2, 0),
                Children =
                {
                    new Grid { Children = { fill, dot } },
                    new TextBlock { Text = t.Name.Split(' ').Last(), FontSize = 9, Foreground = NotaPalette.TextMuted, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                },
            };
            ToolTip.SetTip(cell, t.Name);
            _cells.Add((fill, dot));
            strip.Children.Add(cell);
        }
        return strip;
    }

    // The field holds this text already.
    private void Typed(uint rgb)
    {
        _typing = true;
        Try(rgb);
        _typing = false;
    }

    private void Try(uint rgb)
    {
        var choice = new AccentChoice(Accent.Custom, rgb);
        _newHalf.Background = new ImmutableSolidColorBrush(NotaAccent.FromRgb(rgb));
        _shown = Accent.Hex(rgb);
        if (!_typing) _hex.Text = _shown;
        var results = ShowIn(choice);
        var refused = results.Where(r => r.Result.Refusal is not null).ToList();
        _note.Foreground = refused.Count > 0 ? NotaPalette.Danger : NotaPalette.TextMuted;
        _note.Text = refused.Count > 0 ? Refusal(refused) : Adjusted(results);
        if (refused.Count == 0) _session.Accept(choice);
    }

    // How the current colour sits in each theme, without wearing anything new.
    private void ShowStart()
    {
        _newHalf.Background = _oldHalf.Background;
        var results = ShowIn(new AccentChoice(Accent.Custom, _start));
        _note.Foreground = NotaPalette.TextMuted;
        _note.Text = _before.Preset == Accent.Custom ? Adjusted(results) : Loc.T("preferences.accent_note_pick");
    }

    private List<(NotaColourTheme Theme, AccentResult Result)> ShowIn(AccentChoice choice)
    {
        var results = NotaAccent.Preview(choice).ToList();
        foreach (var ((fill, dot), (_, r)) in _cells.Zip(results))
        {
            fill.Background = r.Tokens is { } tk ? new ImmutableSolidColorBrush(NotaAccent.FromRgb(tk["Accent"])) : NotaPalette.BgSunken;
            dot.IsVisible = r.Adjusted;
        }
        return results;
    }

    // The state colour a refused custom colour sits on, as the note names it.
    private static string ClashName(string? token) =>
        token is "Record" ? Loc.T("preferences.accent_clash_record")
        : token is "Mute" ? Loc.T("preferences.accent_clash_mute")
        : token is "Solo" ? Loc.T("preferences.accent_clash_solo")
        : Loc.T("preferences.accent_clash_meter");

    private static string Adjusted(List<(NotaColourTheme Theme, AccentResult Result)> results)
    {
        var themes = results.Where(r => r.Result.Adjusted).Select(r => r.Theme.Name).ToList();
        return themes.Count == 0 ? Loc.T("preferences.accent_note_as_is")
            : themes.Count == results.Count ? Loc.T("preferences.accent_note_adjusted_all")
            : Loc.F("preferences.accent_note_adjusted", string.Join(", ", themes));
    }

    private static string Refusal(List<(NotaColourTheme Theme, AccentResult Result)> refused)
    {
        var first = refused[0].Result.Refusal!;
        var where = string.Join(", ", refused.Select(r => r.Theme.Name));
        return first.Reason switch
        {
            AccentRefusalReason.Grey => Loc.T("preferences.accent_note_grey"),
            AccentRefusalReason.Clash => Loc.F("preferences.accent_note_clash", ClashName(first.ClashWith), where),
            _ => Loc.F("preferences.accent_note_unreadable", where),
        };
    }
}
