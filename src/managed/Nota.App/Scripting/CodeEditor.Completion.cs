// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Completion in the code editor (specs/127 T101): after two letters of a word, the names the
// owner offers that start with them (a custom device's DSP library, its parameters, its entry
// points), in a list under the caret. Tab or Return takes one; Escape or typing on closes it.
// Ctrl+Space opens it at any point.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

namespace Nota.App.Scripting;

/// <summary>One name the editor can complete: what is inserted, and one line about it.</summary>
internal sealed record CompletionItem(string Text, string Detail);

internal sealed partial class CodeEditor
{
    private CompletionWindow? _completion;

    /// <summary>The names to offer for the current text; null: no completion.</summary>
    public Func<string, IReadOnlyList<CompletionItem>>? Completions { get; set; }

    private void InitCompletion()
    {
        TextArea.TextEntered += (_, e) =>
        {
            if (_completion is null && e.Text is { Length: 1 } t && IsWord(t[0]) && Prefix().Length >= 2) OpenCompletion();
        };
        TextArea.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Space && (e.KeyModifiers & KeyModifiers.Control) != 0)
            {
                OpenCompletion();
                e.Handled = true;
            }
        };
    }

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';

    private string Prefix()
    {
        int end = CaretOffset, start = end;
        while (start > 0 && IsWord(Document.GetCharAt(start - 1))) start--;
        return Document.GetText(start, end - start);
    }

    private void OpenCompletion()
    {
        if (IsReadOnly || Completions is null) return;
        string prefix = Prefix();
        var items = Completions(Text)
            .Where(c => c.Text.StartsWith(prefix, StringComparison.Ordinal) && c.Text != prefix)
            .DistinctBy(c => c.Text)
            .OrderBy(c => c.Text, StringComparer.Ordinal)
            .ToList();
        if (items.Count == 0) return;
        var w = new CompletionWindow(TextArea) { StartOffset = CaretOffset - prefix.Length, CloseWhenCaretAtBeginning = true };
        foreach (var c in items) w.CompletionList.CompletionData.Add(new Data(c));
        w.Closed += (_, _) => _completion = null;
        _completion = w;
        w.Show();
    }

    private sealed class Data(CompletionItem item) : ICompletionData
    {
        public IImage? Image => null;
        public string Text => item.Text;
        public object Content => item.Text;
        public object Description => item.Detail;
        public double Priority => 0;

        public void Complete(TextArea textArea, ISegment segment, EventArgs e) =>
            textArea.Document.Replace(segment, item.Text);
    }
}
