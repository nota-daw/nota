// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Cut, copy, paste and duplicate in a clip envelope (specs/146, #116), and what the status line
// says about them. The envelopes share one copy of their own (EnvelopeClipboard): clips, notes
// and automation keep theirs.

using System;
using System.Linq;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

internal static class EnvelopeCopies
{
    public static bool CanPaste => EnvelopeClipboard.Current is not null;

    public static void Copy(ClipEnvelopeEditor editor) => editor.Command(() =>
    {
        if (Take(editor) is not { } copy) return;
        EnvelopeClipboard.Current = copy;
        editor.Note(Loc.Plural("clip_envelope.copied", copy.Points.Count));
    });

    /// <summary>Copies, then deletes the points; a selected time goes back to its default.</summary>
    public static void Cut(ClipEnvelopeEditor editor) => editor.Command(() =>
    {
        if (Take(editor) is not { } copy) return;
        EnvelopeClipboard.Current = copy;
        if (editor.HasRange) editor.ResetRange();
        else editor.DeleteSelected();
        editor.Note(Loc.Plural("clip_envelope.cut", copy.Points.Count));
    });

    /// <summary>Pastes at the selected time, else at <paramref name="at"/>, the playhead or the clip's start.</summary>
    /// <param name="between">Keeps the points that are there.</param>
    public static void Paste(ClipEnvelopeEditor editor, bool between = false, double? at = null) => editor.Command(() =>
    {
        if (EnvelopeClipboard.Current is { } copy) Put(editor, copy, editor.Range?.Start ?? at ?? editor.Playhead() ?? 0, between);
    });

    /// <summary>Repeats the points one grid step after them, a selected time right after itself.</summary>
    public static void Duplicate(ClipEnvelopeEditor editor) => editor.Command(() =>
    {
        if (Take(editor) is not { } copy || editor.Selection is not { } s) return;
        double at = editor.Range?.End ?? s.Last + editor.GridStep();
        if (at < editor.Bounds.ClipBeats - 1e-6) Put(editor, copy, at, between: false);
        else editor.Note(Loc.T("clip_envelope.no_room"));
    });

    private static CopiedEnvelope? Take(ClipEnvelopeEditor editor)
        => CopiedEnvelope.Of(editor.Cut(), editor.Range, editor.Bounds, editor.Kind.Name);

    private static void Put(ClipEnvelopeEditor editor, CopiedEnvelope copy, double at, bool between)
    {
        var paste = editor.Items.Paste(copy, at, between, editor.Kind.Default, editor.Bounds);
        editor.Put(paste.Items, paste.Range);
        string?[] says =
        [
            Loc.Plural("clip_envelope.pasted", paste.Pasted),
            paste.Replaced > 0 ? Loc.F("clip_envelope.replaced", paste.Replaced) : null,
            paste.LeftOut > 0 ? Loc.F("clip_envelope.left_out", paste.LeftOut) : null,
            copy.Kind != editor.Kind.Name ? Loc.F("clip_envelope.converted", copy.Kind) : null,
        ];
        editor.Note(string.Join(" · ", says.Where(s => s is not null)));
    }
}
