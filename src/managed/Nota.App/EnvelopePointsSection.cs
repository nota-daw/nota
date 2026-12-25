// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Points section of the envelope's side panel (specs/146, #116, US6): where the selected
// points are, what they are worth, and the line between them. A typed position moves the first
// point and the rest with it, a typed value is taken by all, and a number after a plus shifts
// them ("+2", "+−2").

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class EnvelopePointsSection
{
    private const string None = "–";
    private const double DragBeats = 8;   // what a whole knob's way is in time

    private readonly Func<ClipEnvelopeEditor?> _editor;
    private readonly EnvelopeReadingField _position, _value, _curve;
    private readonly Grid _positionRow, _lineRow, _curveRow;
    private readonly Action<int> _setLine;
    private readonly TextBlock _count = ClipEditorKit.Meta("");
    private readonly StackPanel _body;

    public EnvelopePointsSection(Func<ClipEnvelopeEditor?> editor)
    {
        _editor = editor;
        _position = new(editor, Loc.T("clip_envelope.position"), DragPosition, TypePosition);
        _value = new(editor, Loc.T("clip_envelope.value"), DragValue, TypeValue);
        _curve = new(editor, Loc.T("clip_envelope.curve"), DragCurve, TypeCurve);
        ToolTip.SetTip(_position, Loc.T("clip_envelope.position_tip"));
        ToolTip.SetTip(_value, Loc.T("clip_envelope.value_tip"));
        var line = EnvelopePanel.Choice([Loc.T("clip_envelope.straight"), Loc.T("clip_envelope.curve"), Loc.T("clip_envelope.step")], -1, SetLine, out _setLine);
        _positionRow = EnvelopePanel.Row(Loc.T("clip_envelope.position"), _position);
        _lineRow = EnvelopePanel.Row(Loc.T("clip_envelope.line"), line);
        _curveRow = EnvelopePanel.Row(Loc.T("clip_envelope.curve"), _curve);
        _body = new StackPanel { Spacing = 8, Children = { _positionRow, EnvelopePanel.Row(Loc.T("clip_envelope.value"), _value), _lineRow, _curveRow } };
        // The position is written as the rulers write it.
        _body.AttachedToVisualTree += (_, _) => { RulerDisplay.Changed += Sync; Sync(); };
        _body.DetachedFromVisualTree += (_, _) => RulerDisplay.Changed -= Sync;
    }

    public ClipPanelSection Section(Func<bool> available)
        => new(ClipPanelSections.Points, Loc.T("clip_envelope.points"), GlyphKind.SectionPoints, _body)
        {
            Header = ClipEditorKit.SectionTitle(Loc.T("clip_envelope.points"), _count),
            Available = available, Passing = true, Secondary = [_lineRow, _curveRow],
        };

    public void Sync()
    {
        if (_editor() is not { Source: not null } editor) return;
        var items = editor.Cut();
        var span = items.Span();
        int picked = editor.SelectedCount, all = editor.Items.Length;
        _count.Text = picked > 0 ? Loc.F("clip_envelope.of_selected", picked, all) : Loc.Plural("clip_envelope.count", all);
        _body.IsEnabled = span is not null;
        _positionRow.IsEnabled = !editor.HasRange;   // the line outside a selected time stays
        _position.Reads(span is { } t ? Between(editor.Position(t.First), editor.Position(t.Last)) : None);
        _value.Reads(span is { } v ? Values(editor, v) : None);

        var segments = items.Segments();
        var lines = segments.Select(s => s.Line).Distinct().ToArray();
        var bends = segments.Where(s => s.Line != SegmentLine.Step).Select(s => Percent(s.Curve)).Distinct().ToArray();
        _setLine(lines.Length == 1 ? (int)lines[0] : -1);
        _lineRow.IsEnabled = segments.Count > 0;
        _curveRow.IsEnabled = bends.Length > 0;
        _curve.Reads(bends.Length switch { 0 => None, 1 => EnvelopeHandles.Signed(bends[0]), _ => Loc.T("clip_envelope.mixed") });
    }

    private static string Between(string from, string to) => from == to ? from : from + " – " + to;
    private static string Values(ClipEnvelopeEditor editor, EnvelopeSpan s) => Between(editor.Kind.Text(s.Low), editor.Kind.Text(s.High));
    private static double Percent(double part) => Math.Round(part, 2) + 0.0;

    // The first point lands on the grid, unless the drag is fine.
    private static EnvelopeChange DragPosition(ClipEnvelopeEditor editor, EnvelopeItem[] items, double by, bool fine)
    {
        double first = items.Span()!.Value.First, to = first + by * DragBeats;
        var move = items.Move((fine ? to : editor.Snap(to)) - first, 0, editor.Bounds);
        return new(move, editor.Position(move.Items.Span()!.Value.First));
    }

    private static EnvelopeChange DragValue(ClipEnvelopeEditor editor, EnvelopeItem[] items, double by, bool fine)
    {
        var bounds = editor.Bounds;
        var move = items.Move(0, by * (bounds.Max - bounds.Min), bounds);
        return new(move, Values(editor, move.Items.Span()!.Value));
    }

    private static EnvelopeChange DragCurve(ClipEnvelopeEditor editor, EnvelopeItem[] items, double by, bool fine)
    {
        double shift = Percent(by * 2);
        return new(new(items.Bend(curve => curve + shift), false), Loc.F("clip_envelope.curve_says", EnvelopeHandles.Signed(shift)));
    }

    private static void TypePosition(ClipEnvelopeEditor editor, string typed)
    {
        if (editor.HasRange) return;
        double? to = Shift(ref typed) is { } sign ? sign * editor.Ruler().ReadLength(typed)
            : editor.Ruler().Read(typed) - editor.Selection?.First;
        if (to is { } by) editor.Change(items => items.Move(by, 0, editor.Bounds).Items);
    }

    private static void TypeValue(ClipEnvelopeEditor editor, string typed)
    {
        var sign = Shift(ref typed);
        if (Number(typed) is not { } amount) return;
        bool decibels = editor.Kind.InDecibels;
        if (sign is not { } way) editor.Change(items => items.SetValue(decibels ? Math.Pow(10, amount / 20) : amount / 100, editor.Bounds));
        else if (double.IsFinite(amount))
            editor.Change(items => (decibels ? items.Gain(way * amount, editor.Bounds) : items.Move(0, way * amount / 100, editor.Bounds)).Items);
    }

    // Always the bend itself: a bend to the other side is written with a plus.
    private static void TypeCurve(ClipEnvelopeEditor editor, string typed)
    {
        if (Number(typed) is { } percent) editor.Change(items => items.Bend(_ => percent / 100));
    }

    // Takes the plus off a shift, and a minus after it. Null when it is no shift.
    private static int? Shift(ref string typed)
    {
        typed = typed.Trim();
        if (!typed.StartsWith('+')) return null;
        typed = typed[1..].TrimStart();
        if (!typed.StartsWith('−') && !typed.StartsWith('-')) return 1;
        typed = typed[1..].TrimStart();
        return -1;
    }

    // Two values, left as they were shown, are not one to set.
    private static double? Number(string typed) => typed.Contains(" – ") ? null : ValueText.Read(typed, out _, out _);

    private void SetLine(int line)
    {
        _editor()?.Change(items => items.SetLine((SegmentLine)line));
        Sync();
    }
}
