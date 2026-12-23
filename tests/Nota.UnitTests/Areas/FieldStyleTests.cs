// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Every text and number field in the app names its Nota style (DESIGN.md § Fields). Without one
// Avalonia draws the stock Fluent field: a frame, spinner buttons and an underline on focus.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Nota.UnitTests.Areas;

public sealed partial class FieldStyleTests
{
    // `new TextBox`, and the target-typed forms: `TextBox F(…) => new()`, `TextBox box = new()`.
    [GeneratedRegex(@"\bnew\s+(?:[\w.]+\.)?(?:TextBox|NumericUpDown)\b(?:\s*\(\s*\))?|\b(?:TextBox|NumericUpDown)\??\s+\w+\s*(?:\([^)]*\)\s*=>|=)\s*new\s*\(\s*\)")]
    private static partial Regex Created();

    [GeneratedRegex(@"\bClasses\s*=\s*\{[^}]*""(?:field|search|value)""")]
    private static partial Regex Styled();

    [GeneratedRegex(@"<(?:TextBox|NumericUpDown)\b(?![^>]*\bClasses=""[^""]*\b(?:field|search|value)\b)[^>]*>")]
    private static partial Regex UnstyledMarkup();

    [Fact]
    public void EveryFieldInTheAppUsesANotaStyle()
    {
        string app = AppFolder();
        var plain = new List<string>();
        int seen = 0;
        foreach (string file in Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(app, file).Replace('\\', '/');
            if (relative.StartsWith("obj/") || relative.StartsWith("bin/")) continue;
            if (file.EndsWith(".cs"))
            {
                string code = File.ReadAllText(file);
                seen += Created().Count(code);
                plain.AddRange(Unstyled(code).Select(line => $"{relative}:{line}"));
            }
            else if (file.EndsWith(".axaml"))
            {
                string markup = File.ReadAllText(file);
                plain.AddRange(UnstyledMarkup().Matches(markup).Select(m => $"{relative}:{Line(markup, m.Index)}"));
            }
        }
        Assert.True(seen > 40, $"only {seen} fields found: the scan no longer reads the app's sources");
        Assert.True(plain.Count == 0,
            "These fields have the stock look. Add Classes = { \"field\" } (or \"search\", \"value\") to the initializer, DESIGN.md § Fields:\n"
            + string.Join("\n", plain));
    }

    [Theory]
    [InlineData("var a = new TextBox { Text = x };", 1)]
    [InlineData("var a = new TextBox();", 1)]
    [InlineData("NumericUpDown F(int v) => new() { Value = v };", 1)]
    [InlineData("TextBox a = new() { Width = 9 };", 1)]
    [InlineData("var a = new TextBox { Classes = { \"bare\" } };", 1)]
    [InlineData("var a = new TextBox { Text = F(new() { X = 1 }), Classes = { \"field\" } };", 0)]
    [InlineData("var a = new NumericUpDown\n{\n    Width = 5, Classes = { \"value\", \"plain\" },\n};", 0)]
    [InlineData("var a = new TextBox { Width = 5 }; var b = new Border { Classes = { \"field\" } };", 1)]
    [InlineData("var a = new TextBoxMenu();", 0)]
    public void FindsFieldsWithoutAStyle(string code, int expected) => Assert.Equal(expected, Unstyled(code).Count());

    [Theory]
    [InlineData("<TextBox Text=\"a\"/>", 1)]
    [InlineData("<NumericUpDown Classes=\"field\"/>", 0)]
    public void FindsMarkupWithoutAStyle(string markup, int expected) => Assert.Equal(expected, UnstyledMarkup().Count(markup));

    private static IEnumerable<int> Unstyled(string code)
    {
        foreach (Match m in Created().Matches(code))
            if (!Styled().IsMatch(Initializer(code, m.Index + m.Length))) yield return Line(code, m.Index);
    }

    // The object initializer that starts at `from`, braces included; empty when there is none.
    private static string Initializer(string code, int from)
    {
        int start = from;
        while (start < code.Length && char.IsWhiteSpace(code[start])) ++start;
        if (start >= code.Length || code[start] != '{') return "";
        int depth = 0;
        for (int i = start; i < code.Length; ++i)
        {
            if (code[i] == '{') ++depth;
            else if (code[i] == '}' && --depth == 0) return code[start..(i + 1)];
        }
        return code[start..];
    }

    private static int Line(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

    private static string AppFolder([CallerFilePath] string here = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "src", "managed", "Nota.App"));
}
