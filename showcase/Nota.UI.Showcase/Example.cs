// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.UI.Showcase;

/// <summary>One control on a page: it works, its states stand side by side with their names, and its
/// code can be shown and selected.</summary>
public sealed class Example : Border
{
    /// <summary>What it is called on the page.</summary>
    public string Title { get; }

    /// <summary>The code that makes the control. The tests load every one in XAML.</summary>
    public string Code { get => _code.Text!; internal set => _code.Text = value; }
    private readonly SelectableTextBlock _code;

    /// <summary>The code is a class of this app, not XAML.</summary>
    public bool InCSharp { get; }

    /// <summary>The code of a class in the Pages folder, as the app itself is built from it.</summary>
    internal static string Source(string name)
    {
        using var reader = new StreamReader(typeof(Example).Assembly.GetManifestResourceStream(name + ".cs")!);
        var text = reader.ReadToEnd().ReplaceLineEndings("\n");
        return text[text.IndexOf("internal sealed class", StringComparison.Ordinal)..].TrimEnd();
    }

    internal Example(string title, string control, string code, Control[] stage, (string Name, Control Control)[]? states = null,
        string? note = null, bool open = false, Control[]? options = null, bool inCSharp = false)
    {
        (Title, InCSharp) = (title, inCSharp);
        _code = new SelectableTextBlock { Text = code, FontFamily = NotaFonts.CodeFamily, FontSize = 11, LineHeight = 17, Margin = new Thickness(12, 10) }
            .Res(TextBlock.ForegroundProperty, "Brush.TextSecondary");
        ClipToBounds = true;
        BorderThickness = new Thickness(1);
        this.Res(BackgroundProperty, "Brush.Panel").Res(BorderBrushProperty, "Brush.Seam").Res(CornerRadiusProperty, "Radius.Group");

        var body = new StackPanel();
        var codeBlock = Rule(new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = _code,
        }).Res(BackgroundProperty, "Brush.SurfaceInset");
        codeBlock.IsVisible = open;

        var show = new Avalonia.Controls.Primitives.ToggleButton { Content = new Glyph(GlyphKind.Action, 16), IsChecked = open }.Class("tp-icon");
        ToolTip.SetTip(show, "Show code");
        Avalonia.Automation.AutomationProperties.SetName(show, "Show code: " + title);
        show.IsCheckedChanged += (_, _) => codeBlock.IsVisible = show.IsChecked == true;
        var heading = new DockPanel { Margin = new Thickness(12, 4, 6, 4), HorizontalSpacing = 8 };
        DockPanel.SetDock(show, Dock.Right);
        heading.Children.Add(show);
        heading.Children.Add(Kit.Text(title, "TextPrimary", 12, FontWeight.SemiBold));
        var name = Kit.Text(control, "TextTertiary");
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        heading.Children.Add(name);
        body.Children.Add(heading);

        var live = Kit.Wrap(16, stage);
        live.Margin = new Thickness(12, 16);
        var top = new StackPanel { Children = { live } };
        if (note is not null)
        {
            var text = Kit.Text(note, "TextSecondary");
            text.Margin = new Thickness(12, 10, 12, 0);
            text.TextWrapping = TextWrapping.Wrap;
            top.Children.Insert(0, text);
        }
        body.Children.Add(Rule(top));
        if (options is not null)
        {
            var choices = Kit.Wrap(16, options);
            choices.Margin = new Thickness(12, 8);
            body.Children.Add(Rule(choices));
        }

        if (states is { Length: > 0 })
        {
            var row = Kit.Wrap(24, states.Select(s =>
            {
                s.Control.HorizontalAlignment = HorizontalAlignment.Left;
                var figure = new DockPanel { LastChildFill = true };
                var caption = Kit.Text(s.Name, "TextTertiary", 9.5);
                caption.Margin = new Thickness(0, 8, 0, 0);
                DockPanel.SetDock(caption, Dock.Bottom);
                figure.Children.Add(caption);
                figure.Children.Add(s.Control);
                return (Control)figure;
            }).ToArray());
            row.Margin = new Thickness(12);
            body.Children.Add(Rule(row));
        }
        body.Children.Add(codeBlock);
        Child = body;
    }

    private static Border Rule(Control child) =>
        new Border { Child = child, BorderThickness = new Thickness(0, 1, 0, 0) }.Res(BorderBrushProperty, "Brush.Rule");
}
