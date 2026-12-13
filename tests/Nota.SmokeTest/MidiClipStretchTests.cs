// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MidiClipStretchTests
{
    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        using var engine = new NotaEngine();
        int track = engine.AddInstrumentTrack();
        int clip = engine.AddMidiClip(track, 4, 4);
        int expression = engine.CreateNoteExpression([
            new(NoteExpressionDim.Bend, 0, 0),
            new(NoteExpressionDim.Bend, 0.5f, 0.75f),
            new(NoteExpressionDim.Pressure, 0.25f, 0.5f),
            new(NoteExpressionDim.LiltVibrato, 0.25f, -0.25f),
            new(NoteExpressionDim.LiltSettings, 1f, 1234f),
        ]);
        var original = new NotaNote(64, 1, 2, 0.75f) { ExprId = expression, Muted = 1 };
        engine.SetClipNotes(track, clip, [original]);
        engine.SetMidiClipController(track, clip, 1, [new(1.5, 0.75f, 0.125f)]);
        engine.SetMidiClipEnvelope(track, clip, MidiClipEnvelope.Velocity, [new(2, 0.5f)]);
        engine.SetMidiClipEnvelope(track, clip, MidiClipEnvelope.Volume, [new(3, 0.25f)]);

        bool Geometry(double start, double length) => engine.TryGetClipInfo(track, clip, out var info)
            && info.StartBeat == start && info.LengthBeats == length;

        bool Timing(double scale)
        {
            if (engine.GetClipNotes(track, clip) is not [var note]
                || engine.GetMidiClipController(track, clip, 1) is not [var cc]
                || engine.GetMidiClipEnvelope(track, clip, MidiClipEnvelope.Velocity) is not [var velocity]
                || engine.GetMidiClipEnvelope(track, clip, MidiClipEnvelope.Volume) is not [var volume])
                return false;
            var expected = original;
            expected.StartBeat *= scale;
            expected.LengthBeats *= scale;
            expected.ExprId = note.ExprId;
            var points = engine.GetNoteExpression(note.ExprId);
            return NotaNote.Same(note, expected)
                && cc.Beat == 1.5 * scale && cc.Value == 0.75f && cc.Curve == 0.125f
                && velocity.Beat == 2 * scale && velocity.Value == 0.5f
                && volume.Beat == 3 * scale && volume.Value == 0.25f
                && points.Any(p => p.Dim == NoteExpressionDim.Bend && p.Beat == 0.5 * scale && p.Value == 0.75f)
                && points.Any(p => p.Dim == NoteExpressionDim.LiltSettings && p.Beat == 1 && p.Value == 1234f)
                && points.Any(p => p.Dim == NoteExpressionDim.LiltVibrato && p.Beat == 0.25 * scale && p.Value == -0.25f)
                && points.Any(p => p.Dim == NoteExpressionDim.Pressure && p.Beat == 0.25 * scale && p.Value == 0.5f);
        }

        yield return (engine.StretchMidiClip(track, clip, 4, 8) && Geometry(4, 8) && Timing(2),
            "MIDI stretch doubles note, controller, envelope and expression timing about the start");
        yield return (engine.StretchMidiClip(track, clip, 8, 4) && Geometry(8, 4) && Timing(1),
            "MIDI compression halves local timing while holding the end fixed");
        yield return (engine.Undo() && Geometry(4, 8) && Timing(2),
            "one undo restores all timing and bounds before compression");
        yield return (engine.Undo() && Geometry(4, 4) && Timing(1)
            && engine.GetClipNotes(track, clip).Single().ExprId == expression,
            "one undo restores all timing, bounds and the original expression before stretching");
        yield return (engine.Redo() && Geometry(4, 8) && Timing(2),
            "one redo restores the complete MIDI stretch");
    }
}
