// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using Nota.Application;
using Nota.Engine;

namespace Nota.App;

/// <summary>Copies engine snapshots into the editable values used by the piano roll and step grid.</summary>
internal static class MidiEditorData
{
    internal static NotaNote[] ToEditorNotes(MidiNote[] notes) =>
        Array.ConvertAll(notes, static note => new NotaNote(note.Pitch, note.StartBeat, note.LengthBeats, note.Velocity)
        {
            ExprId = note.ExpressionId,
            ArticulationId = note.ArticulationId,
            Muted = note.IsMuted ? 1 : 0,
        });

    internal static MidiNote[] ToEngineNotes(IReadOnlyList<NotaNote> notes)
    {
        if (notes.Count == 0) return [];
        var result = new MidiNote[notes.Count];
        for (int i = 0; i < result.Length; i++)
        {
            var note = notes[i];
            result[i] = new MidiNote(note.Pitch, note.StartBeat, note.LengthBeats, note.Velocity,
                note.ExprId, note.ArticulationId, note.Muted != 0);
        }
        return result;
    }

    internal static Nota.Application.AutomationPoint[] ToEditorPoints(Nota.Engine.AutomationPoint[] points) =>
        Array.ConvertAll(points, static p => new Nota.Application.AutomationPoint(p.Beat, p.Value, p.Curve));

    internal static Nota.Engine.AutomationPoint[] ToEnginePoints(Nota.Application.AutomationPoint[] points) =>
        Array.ConvertAll(points, static p => new Nota.Engine.AutomationPoint(p.Beat, p.Value, p.Curve));

    internal static NotaExprPoint[] ToEditorExpression(ExpressionPoint[] points) =>
        Array.ConvertAll(points, static p => new NotaExprPoint((NoteExpressionDim)p.Dimension, p.Beat, p.Value));

    internal static ExpressionPoint[] ToEngineExpression(NotaExprPoint[] points) =>
        Array.ConvertAll(points, static p => new ExpressionPoint((int)p.Dim, p.Beat, p.Value));
}
