// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The clip editor's Loop switch (specs/125, US10): an arrangement MIDI clip's loop is set and
// cleared in one undo step each; clearing keeps the clip's length.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MidiClipLoopTests
{
    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        using var engine = new NotaEngine();
        int track = engine.AddInstrumentTrack();
        int clip = engine.AddMidiClip(track, 4, 4);
        engine.SetClipNotes(track, clip, [new NotaNote(60, 0, 1, 0.8f)]);

        double Length() => engine.TryGetClipInfo(track, clip, out var info) ? info.LengthBeats : -1;

        yield return (engine.SetArrangementClipLoop(track, clip, 0, 1, 0, 8, checkpoint: true)
                      && engine.GetArrangementClipLoop(track, clip) is { Begin: 0, End: 1 } && Length() == 8,
            "loop: turning a clip's loop on repeats one beat over eight");
        yield return (engine.ClearArrangementClipLoop(track, clip, checkpoint: true)
                      && engine.GetArrangementClipLoop(track, clip) is null && Length() == 8
                      && engine.GetClipNotes(track, clip).Length == 1,
            "loop: turning it off keeps the clip's length and notes");
        yield return (engine.ClearArrangementClipLoop(track, clip, checkpoint: true),
            "loop: turning off a clip that does not loop changes nothing");
        yield return (engine.Undo() && engine.GetArrangementClipLoop(track, clip) is { End: 1 } && Length() == 8,
            "loop: one undo brings the loop back");
        yield return (!engine.ClearArrangementClipLoop(track, clip + 5, checkpoint: true),
            "loop: a clip that does not exist is refused");
    }
}
