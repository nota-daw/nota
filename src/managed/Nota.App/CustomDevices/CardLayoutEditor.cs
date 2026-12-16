// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Card layout mode in the Patch view (specs/127 T131): the sections of the device's card, each
// with a title, and for every parameter the section its knob sits in. It writes the patch's
// `card` — the same structure a script declares in card: { sections: [ … ] } — and every change
// is one undo step of the patch. A parameter in no section still shows, after the sections.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Scripting.Devices;
using Nota.Scripting.Patches;

namespace Nota.App.CustomDevices;

internal sealed class CardLayoutEditor : Border
{
    private readonly Func<PatchDocument> _doc;
    private readonly Action<Action<PatchDocument>> _edit;
    private readonly StackPanel _sections = new() { Spacing = 4 };
    private readonly StackPanel _params = new() { Spacing = 4 };

    public CardLayoutEditor(Func<PatchDocument> doc, Action<Action<PatchDocument>> edit)
    {
        _doc = doc;
        _edit = edit;
        Background = NotaPalette.SurfaceDeep;
        Padding = new Thickness(16, 12);
        var add = new Button { Content = Loc.T("patch.card.add_section"), Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Left };
        add.Click += (_, _) => Write(Sections().Append(new CustomCardSection(Loc.F("patch.card.section_n", Sections().Count + 1), [])).ToList());
        var left = new StackPanel
        {
            Width = 280, Spacing = 6,
            Children = { Heading(Loc.T("patch.card.sections")), _sections, add },
        };
        var right = new StackPanel
        {
            Width = 340, Spacing = 6, Margin = new Thickness(24, 0, 0, 0),
            Children = { Heading(Loc.T("patch.card.knobs")), _params },
        };
        var hint = new TextBlock
        {
            Text = Loc.T("patch.card.hint"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12), MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left,
        };
        Child = new ScrollViewer
        {
            Content = new StackPanel { Children = { hint, new StackPanel { Orientation = Orientation.Horizontal, Children = { left, right } } } },
        };
    }

    private static TextBlock Heading(string text) =>
        new() { Text = text, FontSize = NotaType.Body, FontWeight = FontWeight.SemiBold };

    private List<CustomCardSection> Sections() => CustomCardLayout.Read(_doc().ToJson())?.ToList() ?? [];

    private void Write(IReadOnlyList<CustomCardSection> sections) =>
        _edit(d => d.Card = sections.Count == 0 ? null : CustomCardLayout.Card(sections, d.Card));

    /// <summary>Show the patch's card again (after any change or undo).</summary>
    public void Refresh()
    {
        var sections = Sections();
        _sections.Children.Clear();
        for (int i = 0; i < sections.Count; i++) _sections.Children.Add(SectionRow(sections, i));
        if (sections.Count == 0)
            _sections.Children.Add(new TextBlock { Text = Loc.T("patch.card.none"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary });
        _params.Children.Clear();
        foreach (var p in _doc().Params) _params.Children.Add(ParamRow(sections, p.Id));
        if (_doc().Params.Count == 0)
            _params.Children.Add(new TextBlock { Text = Loc.T("patch.card.no_params"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary });
    }

    private Control SectionRow(List<CustomCardSection> sections, int index)
    {
        var title = new TextBox { Text = sections[index].Title, FontSize = NotaType.Caption, Height = 22, Classes = { "field" } };
        title.LostFocus += (_, _) =>
        {
            string t = (title.Text ?? "").Trim();
            if (t == sections[index].Title) return;
            Write(sections.Select((s, i) => i == index ? s with { Title = t } : s).ToList());
        };
        var remove = new Button { Content = new Glyph { Kind = GlyphKind.Close, Width = 12, Height = 12 }, Classes = { "ghost" }, Padding = new Thickness(4) };
        ToolTip.SetTip(remove, Loc.T("patch.card.remove_section"));
        remove.Click += (_, _) => Write(sections.Where((_, i) => i != index).ToList());
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 4, Children = { title, remove } };
        Grid.SetColumn(remove, 1);
        return g;
    }

    // A parameter's knob: which section holds it, or none (it then follows the sections).
    private Control ParamRow(List<CustomCardSection> sections, string param)
    {
        var names = new List<string> { Loc.T("patch.card.no_section") };
        names.AddRange(sections.Select((s, i) => s.Title.Length > 0 ? s.Title : Loc.F("patch.card.section_n", i + 1)));
        int at = sections.FindIndex(s => s.Params.Contains(param));
        var pick = new ComboBox { ItemsSource = names, SelectedIndex = at + 1, FontSize = NotaType.Caption, MinWidth = 180 };
        pick.SelectionChanged += (_, _) =>
        {
            int to = pick.SelectedIndex - 1;
            if (to == at || pick.SelectedIndex < 0) return;
            Write(sections.Select((s, i) => s with
            {
                Params = i == to ? s.Params.Where(p => p != param).Append(param).ToList() : s.Params.Where(p => p != param).ToList(),
            }).ToList());
        };
        var label = new TextBlock { Text = param, FontSize = NotaType.Body, VerticalAlignment = VerticalAlignment.Center };
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { label, pick } };
        Grid.SetColumn(pick, 1);
        return g;
    }
}
