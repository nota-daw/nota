// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Shapes in the clip side panel (specs/146, US7, #116): picks a ready shape, how often it repeats
// and between which values, and puts it into the selected time, the selection or the whole clip.
// While the section is picked the result is drawn over the envelope; only Insert changes it.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class EnvelopeShapesSection
{
    private const double LabelW = 64;

    private readonly Func<ClipEnvelopeEditor?> _editor;
    private readonly EnvelopeOptionField _repeats, _low, _high;
    private readonly ToggleButton[] _shapes;
    private readonly TextBlock _where = ClipEditorKit.Meta("");
    private readonly Grid _heights, _mode;
    private readonly StackPanel _body;
    private EnvelopeShapeOptions _options = new(EnvelopeShape.Sine, 2, 0.2, 0.9, false);

    public EnvelopeShapesSection(Func<ClipEnvelopeEditor?> editor)
    {
        _editor = editor;
        _shapes =
        [
            Shape(EnvelopeShape.Ramp, GlyphKind.ShapeRamp, Loc.T("clip_envelope.ramp")),
            Shape(EnvelopeShape.Sine, GlyphKind.ShapeSine, Loc.T("clip_envelope.sine")),
            Shape(EnvelopeShape.Triangle, GlyphKind.ShapeTriangle, Loc.T("clip_envelope.triangle")),
            Shape(EnvelopeShape.Square, GlyphKind.ShapeSquare, Loc.T("clip_envelope.square")),
            Shape(EnvelopeShape.Adsr, GlyphKind.ShapeAdsr, AdsrEntry.Name),
        ];
        const double most = EnvelopeShapes.MaxRepeats - 1;
        _repeats = new(editor, Loc.T("clip_envelope.repeats"), () => (_options.Repeats - 1) / most, n => Times(n).ToString(NotaNum.Culture),
            n => Set(_options with { Repeats = Times(n) }));
        _low = new(editor, Loc.T("clip_envelope.low"), () => _options.Low, Height, n => Set(_options with { Low = Math.Min(n, _options.High) }));
        _high = new(editor, Loc.T("clip_envelope.high"), () => _options.High, Height, n => Set(_options with { High = Math.Max(n, _options.Low) }));
        _heights = EnvelopePanel.Row(Loc.T("clip_envelope.low_high"), ClipEditorKit.Pair(_low, _high), LabelW);
        var mode = EnvelopePanel.Choice([Loc.T("clip_envelope.replace"), Loc.T("clip_envelope.combine")], 0, i => Set(_options with { Combine = i == 1 }), out _);
        ToolTip.SetTip(mode, Loc.T("clip_envelope.combine_tip"));
        _mode = EnvelopePanel.Row(Loc.T("clip_envelope.points_there"), mode, LabelW);
        var insert = EnvelopePanel.Primary(Loc.T("clip_envelope.insert"), Insert);
        var shapes = new UniformGrid { Rows = 1, ColumnSpacing = 3 };
        shapes.Children.AddRange(_shapes);
        _body = new StackPanel { Spacing = 8, Children = { shapes, EnvelopePanel.Row(Loc.T("clip_envelope.repeats"), _repeats, LabelW), _heights, _mode, insert } };

        static int Times(double n) => 1 + (int)Math.Round(n * most);
    }

    public ClipPanelSection Section(Func<bool> available)
        => new(ClipPanelSections.Shapes, Loc.T("clip_envelope.shapes"), GlyphKind.SectionShapes, _body)
        {
            Header = ClipEditorKit.SectionTitle(Loc.T("clip_envelope.shapes"), _where),
            Available = available, Passing = true, Secondary = [_mode, _heights],
        };

    /// <summary>Follows the selection and the envelope on screen.</summary>
    public void Sync()
    {
        if (_editor() is not { Source: not null } editor) return;
        _where.Text = editor.HasRange ? Loc.T("clip_envelope.into_range") : Selected(editor) is not null ? Loc.T("clip_envelope.into_selection") : Loc.T("clip_envelope.into_clip");
        _repeats.Reads(_options.Repeats.ToString(NotaNum.Culture));
        _low.Reads(Height(_options.Low));
        _high.Reads(Height(_options.High));
        for (int i = 0; i < _shapes.Length; i++) _shapes[i].IsChecked = i == (int)_options.Shape;
    }

    /// <summary>The section was picked, or left.</summary>
    public void Preview(bool on)
    {
        if (_editor() is not { Source: not null } editor) return;
        if (on) { editor.ShowPreview(() => Result(editor)); editor.TakeKeys(); }
        else editor.DropPreview();
        Sync();
    }

    private ToggleButton Shape(EnvelopeShape shape, GlyphKind glyph, string name)
    {
        var button = new ToggleButton
        {
            Classes = { "chip", "flat" }, Height = 36, Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = new StackPanel
            {
                Children = { new Glyph(glyph, 18) { HorizontalAlignment = HorizontalAlignment.Center }, new TextBlock { Text = name, FontSize = 9.5, HorizontalAlignment = HorizontalAlignment.Center } },
            },
        };
        button.Click += (_, _) => { Set(_options with { Shape = shape }); _editor()?.TakeKeys(); };
        return button;
    }

    private void Set(EnvelopeShapeOptions options)
    {
        _options = options;
        if (_editor() is { Source: not null } editor) editor.ShowPreview(() => Result(editor));
        Sync();
    }

    private string Height(double height)
        => _editor() is { Source: not null } on ? on.Kind.Text(on.Kind.Min + height * (on.Kind.Max - on.Kind.Min)) : "";

    // Two selected points or more, on different times, are a place for a shape.
    private static EnvelopeRange? Selected(ClipEnvelopeEditor editor)
        => editor.SelectedCount > 1 && editor.Selection is { } s ? EnvelopeRange.Between(s.First, s.Last, editor.Bounds) : null;

    private EnvelopeItem[] Result(ClipEnvelopeEditor editor)
        => editor.Items.Insert(_options, editor.Range ?? Selected(editor) ?? new(0, editor.Bounds.ClipBeats), editor.Kind.Default, editor.Bounds);

    private void Insert()
    {
        if (_editor() is not { Source: not null } editor) return;
        editor.Command(() =>
        {
            var items = Result(editor);
            // The place stays selected for the next edit; a whole clip needs no selection.
            if (!editor.HasRange && Selected(editor) is null) items = items.Select(i => i with { Selected = false }).ToArray();
            editor.Put(items, editor.Range);
        });
        editor.TakeKeys();
        Sync();
    }
}
