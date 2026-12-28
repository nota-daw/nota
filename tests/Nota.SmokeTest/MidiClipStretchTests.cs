// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;

namespace Nota.SmokeTest;

internal static class MidiClipStretchTests
{
    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        using var engine = new Nota.Engine.Engine();
        var track = engine.Tracks.AddInstrument();
        int clip = track.Clips.AddMidi(4, 4);
        int expression = engine.Midi.CreateNoteExpression([
            new((int)ExpressionDimension.Bend, 0, 0),
            new((int)ExpressionDimension.Bend, 0.5f, 0.75f),
            new((int)ExpressionDimension.Pressure, 0.25f, 0.5f),
            new((int)ExpressionDimension.LiltVibrato, 0.25f, -0.25f),
            new((int)ExpressionDimension.LiltSettings, 1f, 1234f),
        ]);
        var original = new MidiNote(64, 1, 2, 0.75f, ExpressionId: expression, IsMuted: true);
        track.Clips.SetNotes(clip, [original]);
        track.Clips.SetMidiController(clip, 1, [new(1.5, 0.75f, 0.125f)]);
        track.Clips.SetMidiEnvelope(clip, MidiEnvelopeKind.Velocity, [new(2, 0.5f)]);
        track.Clips.SetMidiEnvelope(clip, MidiEnvelopeKind.Volume, [new(3, 0.25f)]);

        bool Geometry(double start, double length) => track.Clips.TryGetSnapshot(clip, out var info)
            && info.StartBeat == start && info.LengthBeats == length;

        bool Timing(double scale)
        {
            if (track.Clips.GetNotes(clip) is not [var note]
                || track.Clips.GetMidiController(clip, 1) is not [var cc]
                || track.Clips.GetMidiEnvelope(clip, MidiEnvelopeKind.Velocity) is not [var velocity]
                || track.Clips.GetMidiEnvelope(clip, MidiEnvelopeKind.Volume) is not [var volume])
                return false;
            var expected = original with
            {
                StartBeat = original.StartBeat * scale,
                LengthBeats = original.LengthBeats * scale,
                ExpressionId = note.ExpressionId,
            };
            var points = engine.Midi.GetNoteExpression(note.ExpressionId);
            return note == expected
                && cc.Beat == 1.5 * scale && cc.Value == 0.75f && cc.Curve == 0.125f
                && velocity.Beat == 2 * scale && velocity.Value == 0.5f
                && volume.Beat == 3 * scale && volume.Value == 0.25f
                && points.Any(p => p.Dimension == (int)ExpressionDimension.Bend && p.Beat == 0.5 * scale && p.Value == 0.75f)
                && points.Any(p => p.Dimension == (int)ExpressionDimension.LiltSettings && p.Beat == 1 && p.Value == 1234f)
                && points.Any(p => p.Dimension == (int)ExpressionDimension.LiltVibrato && p.Beat == 0.25 * scale && p.Value == -0.25f)
                && points.Any(p => p.Dimension == (int)ExpressionDimension.Pressure && p.Beat == 0.25 * scale && p.Value == 0.5f);
        }

        yield return (track.Clips.TryStretchMidi(clip, 4, 8) && Geometry(4, 8) && Timing(2),
            "MIDI stretch doubles note, controller, envelope and expression timing about the start");
        yield return (track.Clips.TryStretchMidi(clip, 8, 4) && Geometry(8, 4) && Timing(1),
            "MIDI compression halves local timing while holding the end fixed");
        yield return (engine.History.Undo() && Geometry(4, 8) && Timing(2),
            "one undo restores all timing and bounds before compression");
        yield return (engine.History.Undo() && Geometry(4, 4) && Timing(1)
            && track.Clips.GetNotes(clip).Single().ExpressionId == expression,
            "one undo restores all timing, bounds and the original expression before stretching");
        yield return (engine.History.Redo() && Geometry(4, 8) && Timing(2),
            "one redo restores the complete MIDI stretch");
    }
}
