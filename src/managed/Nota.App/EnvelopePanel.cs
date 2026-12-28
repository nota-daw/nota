// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The clip side panel's part for an envelope (specs/146, #116): Points, which reads and sets the
// selected points (EnvelopePointsSection), Transform, which stretches, tilts and scales
// them around a chosen anchor, Shapes, which puts in a ready one (EnvelopeShapesSection), and
// Clean up, which evens it out and thins it (EnvelopeCleanUpSection).

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class EnvelopePanel
{
    private const double LabelW = 50;

    private readonly Func<ClipEnvelopeEditor?> _editor;
    private readonly EnvelopeTransformOptions _options = new();
    private readonly StackPanel _transform, _scaling = new() { Spacing = 8 };
    private readonly Grid _mirrors, _time;
    private readonly EnvelopeAmountField[] _amounts;
    private readonly EnvelopePointsSection _points;
    private readonly EnvelopeShapesSection _shapes;
    private readonly EnvelopeCleanUpSection _cleanUp;
    private EnvelopeKind? _kind;

    /// <param name="editor">The envelope on screen, if any.</param>
    public EnvelopePanel(Func<ClipEnvelopeEditor?> editor)
    {
        _editor = editor;
        _points = new(editor);
        _shapes = new(editor);
        _cleanUp = new(editor);
        var time = new EnvelopeAmountField(editor, EnvelopeAmount.Time, Loc.T("clip_envelope.time"), 1, 0.05, 10, NotaNum.Pct);
        var tilt = new EnvelopeAmountField(editor, EnvelopeAmount.Tilt, Loc.T("clip_envelope.tilt"), 0, -1, 1, EnvelopeHandles.Signed);
        var values = new EnvelopeAmountField(editor, EnvelopeAmount.Values, Loc.T("clip_envelope.values"), 1, 0, 10, NotaNum.Pct);
        _amounts = [time, tilt, values];
        var anchor = Choice([Loc.T("clip_envelope.first"), Loc.T("clip_envelope.centre"), Loc.T("clip_envelope.last"), Loc.T("clip_envelope.set")],
            (int)_options.Time, i => PickAnchor((TimeAnchor)i));
        ToolTip.SetTip(anchor, Loc.T("clip_envelope.anchor_tip"));
        _mirrors = ClipEditorKit.Pair(
            ClipEditorKit.Button(Loc.T("clip_envelope.reverse_time"), () => _editor()?.ReverseTime()),
            ClipEditorKit.Button(Loc.T("clip_envelope.flip_values"), () => _editor()?.FlipValues()));
        _time = Row(Loc.T("clip_envelope.time"), time);
        _transform = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Row(Loc.T("clip_envelope.anchor"), anchor), _time, Row(Loc.T("clip_envelope.tilt"), tilt),
                Row(Loc.T("clip_envelope.values"), values), _scaling, _mirrors,
            },
        };
    }

    /// <summary>The sections shown while <paramref name="available"/>: in Envelope mode.</summary>
    public IEnumerable<ClipPanelSection> Sections(Func<bool> available) => [_points.Section(available), Transform(available), _shapes.Section(available), _cleanUp.Section(available)];

    /// <summary>Follows which section is picked: Shapes and Clean up preview while they are.</summary>
    public void Follow(ClipSidePanel panel, ClipPanelKind kind)
    {
        void Picked()
        {
            string? picked = panel.IsVisible ? panel.Picked.Id : null;
            _shapes.Preview(picked == ClipPanelSections.Shapes);
            if (picked == ClipPanelSections.CleanUp) _cleanUp.Preview();
        }
        panel.SectionPicked += Picked;
        panel.PropertyChanged += (_, e) => { if (e.Property == Visual.IsVisibleProperty) Picked(); };
        _open = section =>
        {
            ClipPanelPrefs.SetShown(kind, true);
            panel.Pick(section);
        };
    }
    private Action<string>? _open;

    private ClipPanelSection Transform(Func<bool> available)
        => new(ClipPanelSections.Transform, Loc.T("clip_envelope.transform"), GlyphKind.SectionTransform, _transform)
        { Available = available, Passing = true, Secondary = [_mirrors, _scaling] };

    /// <summary>Follows the selection and the envelope on screen.</summary>
    public void Sync()
    {
        if (_editor() is not { Source: { } source } editor) return;
        editor.Options = _options;
        editor.OpenSection = _open;
        _points.Sync();
        _shapes.Sync();
        _cleanUp.Sync();
        _transform.IsEnabled = editor.CanTransform;
        _time.IsEnabled = !editor.HasRange;   // the line outside a selected time stays
        if (!ReferenceEquals(_kind, source.Kind)) ShowScaling(_kind = source.Kind);
        if (!editor.IsDragging) foreach (var amount in _amounts) amount.Rest();
    }

    // What values scale around, and dB or linear for a volume.
    private void ShowScaling(EnvelopeKind kind)
    {
        bool centred = kind.Min < 0;
        if (!centred && _options.Values == ValueAnchor.Zero) _options.Values = ValueAnchor.Middle;
        string[] names = [Loc.T("clip_envelope.low"), centred ? Loc.T("clip_envelope.mid") : Loc.T("clip_envelope.middle"), Loc.T("clip_envelope.high")];
        if (centred) names = [.. names, Loc.T("clip_envelope.centre")];
        _scaling.Children.Clear();
        _scaling.Children.Add(Row(Loc.T("clip_envelope.around"), Choice(names, (int)_options.Values, i => _options.Values = (ValueAnchor)i)));
        if (kind.InDecibels)
            _scaling.Children.Add(Row(Loc.T("clip_envelope.scale_in"),
                Choice([Loc.T("clip_envelope.db"), Loc.T("clip_envelope.linear")], _options.Decibels ? 0 : 1, i => _options.Decibels = i == 0)));
    }

    private void PickAnchor(TimeAnchor anchor)
    {
        if (_editor() is not { } editor) return;
        if (anchor == TimeAnchor.Set && editor.Selection is { } s) _options.Set = s.Beat(_options.Time, _options.Set);   // from where it was
        _options.Time = anchor;
        editor.Repaint();
    }

    private static Border Choice(string[] names, int picked, Action<int> pick) => Choice(names, picked, pick, out _);

    internal static Border Choice(string[] names, int picked, Action<int> pick, out Action<int> show)
    {
        var choice = ClipEditorKit.Segments(names, picked, pick, out show, fill: true);
        foreach (var b in ((Panel)choice.Child!).Children.OfType<ToggleButton>()) b.Padding = new Thickness(0);
        return choice;
    }

    /// <summary>The button that puts a preview in.</summary>
    internal static Button Primary(string text, Action run)
    {
        var button = ClipEditorKit.Button(text, run);
        (button.FontWeight, button.HorizontalContentAlignment) = (FontWeight.SemiBold, HorizontalAlignment.Center);
        button.Classes.Add("primary");
        return button;
    }

    internal static Grid Row(string label, Control field, double labelW = LabelW)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
        row.Children.Add(ClipEditorKit.RowLabel(label, labelW));
        Grid.SetColumn(field, 1);
        row.Children.Add(field);
        return row;
    }
}
