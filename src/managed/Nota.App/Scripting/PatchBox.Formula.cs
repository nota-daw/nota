// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A formula box in a device patch (specs/127 T129, mockup § 4): its inputs and outputs as two
// lists of names, and a few lines of DSP script in a groove under them, in the code face. The
// text is confirmed when it loses focus or on Ctrl+Enter (one undo step); an error in it is
// said in a line under the text, with its line and column, while the device keeps playing the
// last version that compiled (FR-029).

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App.Scripting;

internal sealed partial class PatchBox
{
    /// <summary>A formula box's inputs, outputs and text, confirmed.</summary>
    public event Action<IReadOnlyList<string>, IReadOnlyList<string>, string>? FormulaSet;

    private TextBlock? _formulaError;

    private Control FormulaRows()
    {
        var ins = Names(string.Join(", ", Block.Inputs), Loc.T("patch.formula.inputs"));
        var outs = Names(string.Join(", ", Block.Outputs), Loc.T("patch.formula.outputs"));
        var text = new TextBox
        {
            Text = Block.Formula, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontFamily = NotaFonts.CodeFamily,
            FontSize = NotaType.Caption, MinHeight = 66, Height = double.NaN, Padding = new Thickness(6, 4), Classes = { "field" },
        };
        ToolTip.SetTip(text, Loc.T("patch.formula.tip"));
        _formulaError = new TextBlock
        {
            FontSize = NotaType.Caption, Foreground = NotaPalette.Danger, TextWrapping = TextWrapping.Wrap, IsVisible = false,
            Margin = new Thickness(0, 3, 0, 0),
        };
        void Confirm()
        {
            var i = Split(ins.Text);
            var o = Split(outs.Text);
            string t = (text.Text ?? "").Replace("\r", "");
            if (i.SequenceEqual(Block.Inputs) && o.SequenceEqual(Block.Outputs) && t == Block.Formula) return;
            FormulaSet?.Invoke(i, o, t);
        }
        foreach (var box in new[] { ins, outs, text }) box.LostFocus += (_, _) => Confirm();
        text.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0) return;
            Confirm();
            e.Handled = true;
        };
        // Typing in the box never starts a move of the box.
        foreach (var c in new Control[] { ins, outs, text }) c.PointerPressed += (_, e) => e.Handled = true;
        var names = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*"), Margin = new Thickness(0, 0, 0, 4), Children = { ins, outs } };
        Grid.SetColumn(outs, 2);
        return new StackPanel { Margin = new Thickness(8, 4, 8, 0), Children = { names, text, _formulaError } };
    }

    private static TextBox Names(string value, string hint) => new()
    {
        Text = value, Watermark = hint, FontSize = NotaType.Caption, MinHeight = 18, Height = 18, Padding = new Thickness(6, 0),
        Classes = { "field" },
    };

    private static IReadOnlyList<string> Split(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private void ShowFormulaError(string? error)
    {
        if (_formulaError is null) return;
        _formulaError.IsVisible = error is not null;
        _formulaError.Text = error ?? "";
    }
}
