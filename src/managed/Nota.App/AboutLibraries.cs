// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class AboutLibraries : StackPanel
{
    public AboutLibraries()
    {
        Margin = new Thickness(0, 10, 0, 0);
        Spacing = 10;
        var scroll = new ScrollViewer
        {
            MaxHeight = 227, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = Entries(),
        };
        Children.Add(new Border
        {
            Background = NotaPalette.SurfaceInset, BorderBrush = NotaPalette.Seam,
            BorderThickness = new Thickness(1), CornerRadius = NotaRadius.Group, ClipToBounds = true,
            Child = new StackPanel
            {
                Children = { Row(Loc.T("about.library"), Loc.T("about.license"), header: true), scroll },
            },
        });
        Children.Add(new TextBlock
        {
            Text = Loc.T("about.attribution"), FontSize = NotaType.Body,
            Foreground = NotaPalette.TextMuted, TextWrapping = TextWrapping.Wrap,
        });
    }

    // The register owns grouping and licence choices. Read the displayed text
    // of links and emphasis, leaving version, purpose and status in the document.
    private static StackPanel Entries()
    {
        using var stream = typeof(AboutLibraries).Assembly.GetManifestResourceStream("Nota.ThirdParty.md")!;
        using var reader = new StreamReader(stream);
        var document = Markdown.Parse(reader.ReadToEnd(), new MarkdownPipelineBuilder().UsePipeTables().Build());
        var rows = new StackPanel();
        bool inRegister = false;
        foreach (var block in document)
        {
            if (block is HeadingBlock { Level: 2, Inline: { } title })
                inRegister = TextOf(title) == "Register";
            if (!inRegister) continue;
            if (block is HeadingBlock { Level: 3, Inline: { } heading })
            {
                rows.Children.Add(new TextBlock
                {
                    Text = RegisterLabel(TextOf(heading)), FontSize = NotaType.Heading, FontWeight = FontWeight.SemiBold,
                    Foreground = NotaPalette.TextMuted, Margin = new Thickness(12, 7, 12, 4),
                });
            }
            if (block is not Table table) continue;
            foreach (var row in table.OfType<TableRow>())
            {
                if (row.IsHeader || row.Count < 4) continue;
                rows.Children.Add(Row(TextOf(row[0]), RegisterLabel(TextOf(row[3]))));
            }
        }
        return rows;
    }

    private static string TextOf(MarkdownObject block) =>
        string.Concat(block.Descendants<LiteralInline>().Select(text => text.Content.ToString())).Trim();

    private static string RegisterLabel(string value)
    {
        switch (value)
        {
            case "Desktop": return Loc.T("about.desktop");
            case "Audio engine": return Loc.T("about.audio_engine");
            case "Nota Remote": return Loc.T("about.remote");
            case "Optional models": return Loc.T("about.optional_models");
            case "Build and test": return Loc.T("about.build_and_test");
            case "Not specified": return Loc.T("about.unspecified");
            case "public domain": return Loc.T("about.public_domain");
            default: return value;
        }
    }

    private static Border Row(string library, string license, bool header = false)
    {
        TextBlock Cell(string value, IBrush ink) => new()
        {
            Text = value, Foreground = ink, TextWrapping = TextWrapping.Wrap,
            FontSize = header ? NotaType.Heading : 14, FontWeight = header ? FontWeight.SemiBold : FontWeight.Normal,
            VerticalAlignment = VerticalAlignment.Center, LineHeight = 18,
        };

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,158"), ColumnSpacing = 10 };
        var right = Cell(license, header ? NotaPalette.TextPrimary : NotaPalette.TextSecondary);
        Grid.SetColumn(right, 1);
        columns.Children.Add(Cell(library, NotaPalette.TextPrimary));
        columns.Children.Add(right);
        var row = new Border
        {
            Child = columns, Padding = new Thickness(12, 5),
            Background = header ? NotaPalette.SurfaceRaised : Brushes.Transparent,
            BorderBrush = header ? NotaPalette.Seam : NotaPalette.WellGrid,
            BorderThickness = new Thickness(0, 0, 0, 1),
        };
        if (!header)
        {
            row.PointerEntered += (_, _) => row.Background = NotaPalette.SurfaceHover;
            row.PointerExited += (_, _) => row.Background = Brushes.Transparent;
        }
        return row;
    }
}
