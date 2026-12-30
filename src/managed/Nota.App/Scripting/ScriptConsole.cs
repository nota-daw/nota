// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Scripts panel's console: what runs and listeners write, newest last.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Application.Scripts;

namespace Nota.App.Scripting;

internal sealed class ScriptConsole : DockPanel
{
    private const int MaxConsoleRows = 200;

    private readonly StackPanel _rows = new() { Spacing = 2, Margin = new Thickness(10, 4, 10, 6) };
    private readonly ScrollViewer _scroll;

    public ScriptConsole()
    {
        Height = 96;
        Background = NotaPalette.SurfaceDeep;
        var head = new DockPanel { Margin = new Thickness(10, 4, 6, 0) };
        var clear = new Button { Classes = { "ghost" }, Content = Loc.T("scripts.console.clear"), Padding = new Thickness(6, 0), Height = 20 };
        clear.Click += (_, _) => _rows.Children.Clear();
        SetDock(clear, Dock.Right);
        head.Children.Add(clear);
        head.Children.Add(new TextBlock { Text = Loc.T("scripts.console"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextSecondary, VerticalAlignment = VerticalAlignment.Center });
        _scroll = new ScrollViewer { Content = _rows };
        SetDock(head, Dock.Top);
        Children.Add(head);
        Children.Add(_scroll);
    }

    public void Add(ConsoleLine line)
    {
        var ink = line.Kind switch
        {
            ConsoleKind.Error => NotaPalette.Danger,
            ConsoleKind.Warn => NotaPalette.Warning,
            ConsoleKind.Summary => NotaPalette.TextPrimary,
            _ => NotaPalette.TextSecondary,
        };
        var row = new DockPanel();
        var time = new TextBlock { Text = line.At.ToLocalTime().ToString("HH:mm:ss", NotaNum.Culture), Foreground = NotaPalette.TextTertiary, FontSize = NotaType.Caption, Width = 56 };
        SetDock(time, Dock.Left);
        row.Children.Add(time);
        row.Children.Add(new SelectableTextBlock
        {
            Text = line.Text, Foreground = ink, FontSize = NotaType.Caption, TextWrapping = TextWrapping.Wrap,
            FontWeight = line.Kind == ConsoleKind.Summary ? FontWeight.SemiBold : FontWeight.Normal,
        });
        _rows.Children.Add(row);
        while (_rows.Children.Count > MaxConsoleRows) _rows.Children.RemoveAt(0);
        _scroll.ScrollToEnd();
    }
}
