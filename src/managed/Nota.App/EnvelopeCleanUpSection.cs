// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Clean up in the clip side panel (specs/146, US8, #116): evens out and thins an envelope with too
// many points. While an amount is set the result is drawn over the envelope and the header counts
// the points before and after; only Apply changes it.

using System;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class EnvelopeCleanUpSection
{
    private const double LabelW = 56;

    private readonly Func<ClipEnvelopeEditor?> _editor;
    private readonly EnvelopeOptionField _smooth, _simplify;
    private readonly TextBlock _where = ClipEditorKit.Meta("");
    private readonly Border _leave;
    private readonly Button _apply;
    private readonly StackPanel _body;
    private EnvelopeCleanUpOptions _options = new(0, 0, LeaveSelected: true);
    // The last result and what it was made from: it is drawn and counted often.
    private (EnvelopeItem[] Items, EnvelopeCleanUpOptions Options, bool Range, EnvelopeItem[] Result)? _made;

    public EnvelopeCleanUpSection(Func<ClipEnvelopeEditor?> editor)
    {
        _editor = editor;
        _smooth = new(editor, Loc.T("clip_envelope.smooth"), () => _options.Smooth, NotaNum.Pct, n => Set(_options with { Smooth = Math.Round(n, 2) }));
        _simplify = new(editor, Loc.T("clip_envelope.simplify"), () => _options.Simplify, NotaNum.Pct, n => Set(_options with { Simplify = Math.Round(n, 2) }));
        _leave = ClipEditorKit.SwitchRow(Loc.T("clip_envelope.leave_selected"), () => _options.LeaveSelected, () => Set(_options with { LeaveSelected = !_options.LeaveSelected }), out _);
        _apply = EnvelopePanel.Primary(Loc.T("clip_envelope.apply"), Apply);
        _body = new StackPanel
        {
            Spacing = 8,
            Children = { EnvelopePanel.Row(Loc.T("clip_envelope.smooth"), _smooth, LabelW), EnvelopePanel.Row(Loc.T("clip_envelope.simplify"), _simplify, LabelW), _leave, _apply },
        };
    }

    public ClipPanelSection Section(Func<bool> available)
        => new(ClipPanelSections.CleanUp, Loc.T("clip_envelope.clean_up"), GlyphKind.SectionCleanUp, _body)
        {
            Header = ClipEditorKit.SectionTitle(Loc.T("clip_envelope.clean_up"), _where),
            Available = available, Passing = true, Secondary = [_leave],
        };

    /// <summary>Follows the selection and the envelope on screen.</summary>
    public void Sync()
    {
        if (_editor() is not { Source: not null } editor) return;
        _body.IsEnabled = editor.Items.Length > 2;
        _apply.IsEnabled = !_options.IsOff;
        _smooth.Reads(NotaNum.Pct(_options.Smooth));
        _simplify.Reads(NotaNum.Pct(_options.Simplify));
        _where.Text = _options.IsOff || !_body.IsEnabled ? Where(editor) : Loc.F("clip_envelope.from_to", editor.Items.Length, Result(editor).Length);
    }

    /// <summary>The section was picked. An amount set before shows again.</summary>
    public void Preview()
    {
        if (_editor() is not { Source: not null } editor) return;
        if (_options.IsOff || editor.Items.Length < 3) editor.DropPreview();
        else editor.ShowPreview(() => Result(editor));
        editor.TakeKeys();
        Sync();
    }

    private string Where(ClipEnvelopeEditor editor)
        => _options.LeaveSelected || !editor.HasSelection ? Loc.T("clip_envelope.the_envelope")
            : editor.HasRange ? Loc.T("clip_envelope.the_range") : Loc.T("clip_envelope.the_selection");

    private void Set(EnvelopeCleanUpOptions options)
    {
        _options = options;
        if (_editor() is not { Source: not null } editor) return;
        if (_options.IsOff) editor.DropPreview();
        else editor.ShowPreview(() => Result(editor));
        Sync();
    }

    private EnvelopeItem[] Result(ClipEnvelopeEditor editor)
    {
        if (_made is { } made && ReferenceEquals(made.Items, editor.Items) && made.Options == _options && made.Range == editor.HasRange) return made.Result;
        var result = editor.Items.CleanUp(_options, editor.Bounds, editor.HasRange);
        _made = (editor.Items, _options, editor.HasRange, result);
        return result;
    }

    private void Apply()
    {
        if (_editor() is not { Source: not null } editor || _options.IsOff) return;
        editor.Command(() => editor.Put(Result(editor), editor.Range));
        Set(_options with { Smooth = 0, Simplify = 0 });
        editor.TakeKeys();
    }
}
