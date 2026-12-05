// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// One tool call in the Assistant's chat (specs/124 contracts/ui.md § Tool step). Collapsed it is
// one quiet line — what the tool does to the project (eye: reads, pencil: changes, bin: removes),
// its name and how it went (✓ and the time, ✕ and why, or running). Clicked, it opens to the
// call's arguments and result as formatted JSON, which can be copied.

using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Assistant;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class ToolStepView : StackPanel
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly ToolStep _step;
    private readonly Glyph _caret = new(GlyphKind.CaretRight) { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center };
    private Control? _details;

    public ToolStepView(ToolStep step)
    {
        _step = step;
        Spacing = 4;
        bool running = step.ResultJson is null && step.Error is null;
        bool failed = step.Error is not null;
        var brush = failed ? NotaPalette.Warning : NotaPalette.TextTertiary;

        var status = new TextBlock
        {
            Text = running ? Loc.T("assistant.tools.running") : failed ? Problem(step) : Loc.F("assistant.model.step_ms", step.DurationMs),
            FontFamily = NotaFonts.UiFamily,
            FontSize = 11,
            Foreground = brush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var line = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                _caret,
                new Glyph(SafetyGlyph(step.Safety)) { Width = 12, Height = 12, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = step.Tool, FontFamily = NotaFonts.ValuesFamily, FontSize = 11, Foreground = NotaPalette.TextSecondary, VerticalAlignment = VerticalAlignment.Center },
                running ? new TextBlock() : new Glyph(failed ? GlyphKind.Cross : GlyphKind.Check) { Width = 9, Height = 9, Foreground = brush, VerticalAlignment = VerticalAlignment.Center },
                status,
            },
        };
        _caret.Foreground = NotaPalette.TextTertiary;
        var header = new Button
        {
            Classes = { "ghost" },
            Padding = new Thickness(2, 1),
            Height = double.NaN,
            HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Content = line,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        ToolTip.SetTip(header, SafetyTip(step.Safety));
        Avalonia.Automation.AutomationProperties.SetName(header, step.Tool + " — " + status.Text);
        header.Click += (_, _) => Toggle();
        Children.Add(header);
    }

    private void Toggle()
    {
        if (_details is null)
        {
            _details = Details();
            Children.Add(_details);
        }
        else _details.IsVisible = !_details.IsVisible;
        _caret.Kind = _details.IsVisible ? GlyphKind.CaretDown : GlyphKind.CaretRight;
    }

    private Control Details()
    {
        string md = "**" + Loc.T("assistant.tools.arguments") + "**\n\n```json\n" + Pretty(_step.ArgumentsJson) + "\n```\n\n";
        if (_step.Error is { } error) md += "**" + Loc.T("assistant.tools.error") + "**\n\n```\n" + error + "\n```";
        else if (_step.ResultJson is { } result) md += "**" + Loc.T("assistant.tools.result") + "**\n\n```json\n" + Pretty(result) + "\n```";
        var view = new MarkdownView { Markdown = md };
        var copy = new Button
        {
            Classes = { "ghost" },
            Height = 22,
            Padding = new Thickness(6, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Foreground = NotaPalette.TextTertiary,
            Content = new Glyph(GlyphKind.Copy),
        };
        ToolTip.SetTip(copy, Loc.T("assistant.copy"));
        Avalonia.Automation.AutomationProperties.SetName(copy, Loc.T("assistant.copy"));
        copy.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb) await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(cb, md);
        };
        return new Border
        {
            Margin = new Thickness(18, 0, 0, 0),
            Padding = new Thickness(8, 6),
            CornerRadius = NotaRadius.Group,
            Background = NotaPalette.SurfaceInset,
            // A long result (a project's overview) scrolls inside the step, not the chat.
            Child = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new ScrollViewer { Content = view, MaxHeight = 260, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
                    copy,
                },
            },
        };
    }

    // Why it failed, in the user's words where Nota knows them; a tool's own message otherwise.
    private static string Problem(ToolStep s) => s.Confirmation switch
    {
        Confirmation.Denied => Loc.T("assistant.tools.denied"),
        Confirmation.Cancelled => Loc.T("assistant.tools.stopped"),
        _ => s.Error!.Length > 80 ? s.Error[..80] + "…" : s.Error!,
    };

    private static GlyphKind SafetyGlyph(Safety s) => s switch
    {
        Safety.Read => GlyphKind.Eye,
        Safety.Change => GlyphKind.Edit,
        _ => GlyphKind.Trash,
    };

    private static string SafetyTip(Safety s) => s switch
    {
        Safety.Read => Loc.T("assistant.tools.safety_read"),
        Safety.Change => Loc.T("assistant.tools.safety_change"),
        _ => Loc.T("assistant.tools.safety_destroy"),
    };

    private static string Pretty(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "{}";
        try { return JsonSerializer.Serialize(JsonDocument.Parse(json).RootElement, Indented); }
        catch (JsonException) { return json; }
    }
}
