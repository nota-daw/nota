// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Scripts editor (specs/127 T025, research R9/R10): AvaloniaEdit in Geist Mono with line
// numbers. Syntax in the editor mockup's colours (mockups/device-editor.html): keywords rose
// at 600, numbers orange, strings teal, calls on `nota.` steel at 600, comments ink 3; the rest
// ink 1. The chromas name kinds of text, never a state. A line the last run or the
// declaration blamed is marked on a Danger wash. A draft is shown as a diff (T042): read-only,
// added lines on a Success wash, removed lines on a Danger wash.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nota.Application.Scripts;

namespace Nota.App.Scripting;

internal sealed partial class CodeEditor : TextEditor
{
    private readonly JsColorizer _colorizer = new();
    private readonly ErrorLineRenderer _error;
    private readonly DiffRenderer _diff;

    protected override Type StyleKeyOverride => typeof(TextEditor);

    public CodeEditor()
    {
        FontFamily = NotaFonts.CodeFamily;
        FontSize = 12;
        ShowLineNumbers = true;
        WordWrap = false;
        Background = NotaPalette.SurfaceInset;
        Foreground = NotaPalette.TextPrimary;
        LineNumbersForeground = NotaPalette.TextTertiary;
        Padding = new Thickness(6, 4, 0, 4);
        Options.ConvertTabsToSpaces = true;
        Options.IndentationSize = 2;
        Options.EnableHyperlinks = false;
        Options.EnableEmailHyperlinks = false;
        Options.HighlightCurrentLine = false;
        TextArea.SelectionBrush = NotaPalette.Wash(NotaPalette.TextPrimary, 0x30);
        TextArea.SelectionForeground = null;
        TextArea.TextView.LineTransformers.Add(_colorizer);
        _error = new ErrorLineRenderer(this);
        TextArea.TextView.BackgroundRenderers.Add(_error);
        _diff = new DiffRenderer();
        TextArea.TextView.BackgroundRenderers.Add(_diff);
        InitCompletion();
    }

    /// <summary>The 1-based line to mark, or null.</summary>
    public int? ErrorLine
    {
        get => _error.Line;
        set { _error.Line = value; TextArea.TextView.InvalidateLayer(KnownLayer.Background); }
    }

    public void Load(string text, bool readOnly)
    {
        _diff.Kinds = null;
        Document = new TextDocument(text);
        IsReadOnly = readOnly;
        ErrorLine = null;
    }

    /// <summary>Show a diff, read-only: every line of both texts in order, marked.</summary>
    public void LoadDiff(IReadOnlyList<DiffLine> lines)
    {
        var kinds = new DiffKind[lines.Count];
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            kinds[i] = lines[i].Kind;
            if (i > 0) text.Append('\n');
            text.Append(lines[i].Text);
        }
        _diff.Kinds = kinds;
        Document = new TextDocument(text.ToString());
        IsReadOnly = true;
        ErrorLine = null;
    }

    // ---- syntax by weight and ink ---------------------------------------------------------------

    private sealed partial class JsColorizer : DocumentColorizingTransformer
    {
        [GeneratedRegex(@"//.*$|/\*.*?\*/|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'|`(?:\\.|[^`\\])*`|\bnota\.[A-Za-z_][A-Za-z0-9_]*|(?<![A-Za-z0-9_$.])(?:0[xX][0-9a-fA-F]+|\d+\.?\d*(?:[eE][+-]?\d+)?|\.\d+(?:[eE][+-]?\d+)?)\b|\b(?:const|let|var|function|return|if|else|for|while|do|of|in|new|throw|try|catch|finally|break|continue|switch|case|default|export|true|false|null|undefined|typeof|this)\b")]
        private static partial Regex Token();

        protected override void ColorizeLine(DocumentLine line)
        {
            string text = CurrentContext.Document.GetText(line);
            foreach (Match m in Token().Matches(text))
            {
                int start = line.Offset + m.Index, end = start + m.Length;
                char c = m.Value[0];
                if (m.Value.StartsWith("//", StringComparison.Ordinal) || m.Value.StartsWith("/*", StringComparison.Ordinal))
                    ChangeLinePart(start, end, e => e.TextRunProperties.SetForegroundBrush(NotaPalette.TextTertiary));
                else if (c is '"' or '\'' or '`')
                    ChangeLinePart(start, end, e => e.TextRunProperties.SetForegroundBrush(NotaPalette.Teal));
                else if (char.IsDigit(c) || c == '.')
                    ChangeLinePart(start, end, e => e.TextRunProperties.SetForegroundBrush(NotaPalette.AccentBright));
                else
                {
                    var ink = m.Value.StartsWith("nota.", StringComparison.Ordinal) ? NotaPalette.Steel : NotaPalette.Rose;
                    ChangeLinePart(start, end, e =>
                    {
                        var face = e.TextRunProperties.Typeface;
                        e.TextRunProperties.SetTypeface(new Typeface(face.FontFamily, face.Style, FontWeight.SemiBold));
                        e.TextRunProperties.SetForegroundBrush(ink);
                    });
                }
            }
        }
    }

    private sealed class DiffRenderer : IBackgroundRenderer
    {
        public DiffKind[]? Kinds { get; set; }
        public KnownLayer Layer => KnownLayer.Background;

        public void Draw(TextView view, DrawingContext ctx)
        {
            if (Kinds is not { } kinds || !view.VisualLinesValid) return;
            foreach (var vl in view.VisualLines)
            {
                int i = vl.FirstDocumentLine.LineNumber - 1;
                if (i < 0 || i >= kinds.Length || kinds[i] == DiffKind.Same) continue;
                var wash = NotaPalette.Wash(kinds[i] == DiffKind.Added ? NotaPalette.Success : NotaPalette.Danger, 0x30);
                foreach (var r in BackgroundGeometryBuilder.GetRectsFromVisualSegment(view, vl, 0, 1000))
                    ctx.FillRectangle(wash, new Rect(0, r.Top, view.Bounds.Width, r.Height));
            }
        }
    }

    private sealed class ErrorLineRenderer(CodeEditor owner) : IBackgroundRenderer
    {
        public int? Line { get; set; }
        public KnownLayer Layer => KnownLayer.Background;

        public void Draw(TextView view, DrawingContext ctx)
        {
            if (Line is not { } n || n < 1 || n > owner.Document.LineCount) return;
            var line = owner.Document.GetLineByNumber(n);
            foreach (var r in BackgroundGeometryBuilder.GetRectsFromVisualSegment(view, view.GetOrConstructVisualLine(line), 0, 1000))
                ctx.FillRectangle(NotaPalette.Wash(NotaPalette.Danger, 0x38), new Rect(0, r.Top, view.Bounds.Width, r.Height));
        }
    }
}
