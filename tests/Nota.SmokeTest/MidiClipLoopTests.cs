// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The clip editor's Loop switch (specs/125, US10): an arrangement MIDI clip's loop is set and
// cleared in one undo step each; clearing keeps the clip's length.

using Nota.Engine;

namespace Nota.SmokeTest;

internal static class MidiClipLoopTests
{
    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        using var engine = new Nota.Engine.Engine();
        var track = engine.Tracks.AddInstrument();
        int clip = track.Clips.AddMidi(4, 4);
        track.Clips.SetNotes(clip, [new MidiNote(60, 0, 1, 0.8f)]);

        double Length() => track.Clips.TryGetSnapshot(clip, out var info) ? info.LengthBeats : -1;

        yield return (track.Clips.SetArrangementLoop(clip, 0, 1, 0, 8, checkpoint: true)
                      && track.Clips.GetArrangementLoop(clip) is { Begin: 0, End: 1 } && Length() == 8,
            "loop: turning a clip's loop on repeats one beat over eight");
        yield return (track.Clips.ClearArrangementLoop(clip, checkpoint: true)
                      && track.Clips.GetArrangementLoop(clip) is null && Length() == 8
                      && track.Clips.GetNotes(clip).Length == 1,
            "loop: turning it off keeps the clip's length and notes");
        yield return (track.Clips.ClearArrangementLoop(clip, checkpoint: true),
            "loop: turning off a clip that does not loop changes nothing");
        yield return (engine.History.Undo() && track.Clips.GetArrangementLoop(clip) is { End: 1 } && Length() == 8,
            "loop: one undo brings the loop back");
        yield return (!track.Clips.ClearArrangementLoop(clip + 5, checkpoint: true),
            "loop: a clip that does not exist is refused");
    }
}
