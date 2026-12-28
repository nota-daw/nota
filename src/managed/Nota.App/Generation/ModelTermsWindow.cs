// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using static Nota.App.Generation.GenerateUi;

namespace Nota.App.Generation;

/// <summary>A model's terms from Settings: what they come to and the full text. Closes with true
/// when they were accepted; without <c>accept</c> it only shows them.</summary>
internal sealed class ModelTermsWindow : NotaWindow
{
    public ModelTermsWindow(string name, string terms, string? accept)
    {
        Title = Loc.F("generate.terms.title", name);
        Width = 560;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = NotaPalette.Panel;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var close = new Button { Classes = { "ghost" }, Content = accept is null ? Loc.T("common.close") : Loc.T("common.cancel") };
        close.Click += (_, _) => Close(false);
        buttons.Children.Add(close);
        if (accept is not null)
        {
            var yes = new Button { Classes = { "primary" }, Content = accept };
            yes.Click += (_, _) => Close(true);
            buttons.Children.Add(yes);
        }
        SetBody(new Border { Padding = new Thickness(20), Child = Stack(12, Points(), FullText(terms, 320), buttons) });
    }

    /// <summary>The four things to know before the download (FR-031).</summary>
    public static StackPanel Points() => Stack(4, new[]
        {
            Loc.T("generate.terms.commercial"), Loc.T("generate.terms.revenue"), Loc.T("generate.terms.training"), Loc.T("generate.terms.singers"),
        }.Select(Control (t) =>
        {
            var line = new DockPanel();
            line.AddDock(Text("\u2022", NotaPalette.TextTertiary), Dock.Left).Margin = new Thickness(0, 0, 8, 0);
            line.Children.Add(Text(t, NotaPalette.TextSecondary));
            return line;
        }));

    public static Border FullText(string terms, double height) => new()
    {
        Background = NotaPalette.SurfaceDeep, CornerRadius = NotaRadius.Field, Height = height,
        Child = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(10),
            Content = new SelectableTextBlock { Text = terms, FontSize = NotaType.Body, Foreground = NotaPalette.TextSecondary, TextWrapping = TextWrapping.Wrap },
        },
    };
}
