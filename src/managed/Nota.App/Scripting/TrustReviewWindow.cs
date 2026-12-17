// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The trust review (specs/127 T048, mockup.html § 1): each script from outside this Nota that
// a project carries, with its text, or its diff against the last version allowed here. Allow
// one, Allow all or Keep off; nothing runs until it is allowed. The dialog returns the items
// the user allowed.

using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Scripting;
using Nota.Scripting.Model;

namespace Nota.App.Scripting;

internal sealed class TrustReviewWindow : NotaWindow
{
    private readonly ScriptingService _svc;
    private readonly List<ScriptItem> _items;
    private readonly HashSet<ScriptItem> _allowed = [];
    private readonly StackPanel _list = new() { Spacing = 1 };
    private readonly CodeEditor _editor = new();
    private readonly TextBlock _what = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, TextWrapping = TextWrapping.Wrap };
    private ScriptItem? _current;

    public TrustReviewWindow(ScriptingService svc, IReadOnlyList<ScriptItem> items)
    {
        _svc = svc;
        _items = items.ToList();
        Title = Loc.T("scripts.review.title");
        Width = 820;
        Height = 560;
        MinWidth = 560;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = NotaPalette.Panel;

        var listScroll = new ScrollViewer { Content = _list, Width = 240 };
        var listPane = new Border { BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 0, 1, 0), Child = listScroll };

        var right = new DockPanel { Margin = new Thickness(12, 10, 12, 0) };
        DockPanel.SetDock(_what, Dock.Top);
        _what.Margin = new Thickness(0, 0, 0, 8);
        right.Children.Add(_what);
        right.Children.Add(new Border { CornerRadius = NotaRadius.Field, ClipToBounds = true, Child = _editor });

        var keepOff = new Button { Content = Loc.T("scripts.trust.keep_off"), Classes = { "ghost" } };
        keepOff.Click += (_, _) => Close(_allowed.ToList());
        var allowOne = new Button { Content = Loc.T("scripts.trust.allow") };
        allowOne.Click += (_, _) => { if (_current is { } c) { _allowed.Add(c); NextOrClose(); } };
        var allowAll = new Button { Content = Loc.T("scripts.trust.allow_all"), Classes = { "primary" } };
        allowAll.Click += (_, _) => { foreach (var i in _items) _allowed.Add(i); Close(_allowed.ToList()); };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12, 10), Children = { keepOff, allowOne, allowAll },
        };
        var foot = new Border { BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0), Child = buttons };

        var intro = new TextBlock
        {
            Text = Loc.Plural("scripts.trust.project", _items.Count), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(12, 10), Foreground = NotaPalette.TextSecondary,
        };
        var head = new Border { BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1), Child = intro };

        var body = new DockPanel();
        DockPanel.SetDock(head, Dock.Top); body.Children.Add(head);
        DockPanel.SetDock(foot, Dock.Bottom); body.Children.Add(foot);
        DockPanel.SetDock(listPane, Dock.Left); body.Children.Add(listPane);
        body.Children.Add(right);
        SetBody(body);

        if (_items.Count > 0) Show(_items[0]);
    }

    private void NextOrClose()
    {
        var next = _items.FirstOrDefault(i => !_allowed.Contains(i));
        if (next is null) Close(_allowed.ToList());
        else Show(next);
    }

    private void Show(ScriptItem item)
    {
        _current = item;
        string? before = _svc.Trust.LastAllowed(item.Id);
        if (before is null)
        {
            _editor.Load(item.Source, readOnly: true);
            _what.Text = Loc.T("scripts.review.new");
        }
        else
        {
            var (added, removed) = LineDiff.Count(before, item.Source);
            _editor.LoadDiff(LineDiff.Compute(before, item.Source));
            _what.Text = Loc.F("scripts.review.changed", added, removed);
        }
        Rebuild();
    }

    private void Rebuild()
    {
        _list.Children.Clear();
        foreach (var item in _items)
        {
            bool cur = ReferenceEquals(item, _current);
            var name = new TextBlock { Text = item.Name, FontSize = NotaType.Body, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = NotaPalette.TextPrimary };
            var sub = new TextBlock
            {
                FontSize = NotaType.Caption, Foreground = _allowed.Contains(item) ? NotaPalette.AccentBright : NotaPalette.TextTertiary,
                Text = (item.Tool is null ? Loc.T("scripts.inspector.script") : Loc.T("scripts.inspector.tool"))
                       + " · " + (_allowed.Contains(item) ? Loc.T("scripts.review.allowed") : Loc.T("scripts.review.off")),
            };
            var row = new Button
            {
                Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 6), CornerRadius = NotaRadius.Docked,
                Background = cur ? NotaPalette.AccentSoft : null,
                Content = new StackPanel { Spacing = 2, Children = { name, sub } },
            };
            row.Click += (_, _) => Show(item);
            _list.Children.Add(row);
        }
    }
}
