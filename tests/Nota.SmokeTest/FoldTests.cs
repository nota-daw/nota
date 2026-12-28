// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Piano roll Fold (specs/045, #344 #345): the row map the piano roll lays out with. Unfolded
// it is the full 128-note MIDI layout (0..127); folded it keeps the scale's pitches or a Drum Rack's
// pads plus every pitch a note sits on, and moves step between visible rows. The Fold switch
// is saved per track.

using System.Diagnostics;
using Nota.Application;
using Nota.Application.Midi;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class FoldTests
{
    private const int Min = 0, Max = 127;    // the piano roll's C-1..G9 full MIDI range
    private const int A = 9;                 // root A

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in Timing()) yield return r;
        foreach (var r in PadFold()) yield return r;
        foreach (var r in Remembered()) yield return r;
    }

    private static PianoRowMap AMinor(params int[] used)
        => PianoRowMap.Folded(Min, Max, null, MidiScales.MaskAt(1), A, used);   // Natural Minor

    // The row rules themselves are in NoteEditTests.
    private static IEnumerable<(bool, string)> Timing()
    {
        // SC-005: a 2,000-note fold builds well inside a frame.
        var rnd = new Random(45);
        var notes = Enumerable.Range(0, 2000).Select(_ => rnd.Next(Min, Max + 1)).ToArray();
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++) AMinor(notes);
        double ms = sw.Elapsed.TotalMilliseconds / 10;
        yield return (ms < 16, $"folding 2,000 notes takes {ms:F2} ms (under one 16 ms frame)");
    }

    private static IEnumerable<(bool, string)> PadFold()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
        (string name, int note)[] kit = { ("Kick", 36), ("Snare", 38), ("Hat closed", 42), ("Kick 2", 36) };
        foreach (var (name, note) in kit)
        {
            int c = t.Rack.AddChain(0);
            t.Rack.SetChainTriggerNote(c, note);
            t.Rack.SetChainName(c, name);
        }
        var pads = DrumPads.ByNote(DrumPads.Scan(t.Rack));
        yield return (pads.Count == 3 && pads[36] == "Kick / Kick 2" && pads[42] == "Hat closed", "pads on one note share a row named after both");
        var m = PianoRowMap.Folded(Min, Max, pads, null, 0, new[] { 37 });
        yield return (m.Count == 4 && m.Label(m.RowOf(38)) == "Snare" && m.PitchAt(0) == 42, "a kit folds to one named row per pad, lowest at the bottom");
        int empty = m.RowOf(37);
        yield return (empty >= 0 && m.Mark(empty) == PianoRowMark.NoPad && m.Label(empty) is null, "a note with no pad keeps an unnamed row");
        t.Rack.SetChainName(1, "Clap");
        var renamed = PianoRowMap.Folded(Min, Max, DrumPads.ByNote(DrumPads.Scan(t.Rack)), null, 0, Array.Empty<int>());
        yield return (renamed.Label(renamed.RowOf(38)) == "Clap", "renaming a pad renames its row");
    }

    private static IEnumerable<(bool, string)> Remembered()
    {
        using var src = new Nota.Engine.Engine();
        var drums = src.Tracks.AddInstrument();
        var keys = src.Tracks.AddInstrument();
        yield return (!drums.IsPianoFolded, "a new track opens unfolded");
        drums.IsPianoFolded = true;
        yield return (drums.IsPianoFolded && !keys.IsPianoFolded, "Fold is per track");
        var dup = src.Tracks.Duplicate(drums);
        yield return (dup is not null && dup.IsPianoFolded, "a duplicated track keeps its Fold");

        var doc = ProjectService.Capture(src.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-fold-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using (var dst = new Nota.Engine.Engine())
            {
                ProjectService.Apply(doc, dst.Project(), dir);
                var tracks = Tracks(dst);
                yield return (tracks.Count == 3 && tracks[0].IsPianoFolded && tracks[1].IsPianoFolded && !tracks[2].IsPianoFolded,   // drums, its duplicate, keys
                    "Fold survives save and load, on the track it was set on");
            }
            foreach (var tr in doc.Tracks) tr.PianoFold = null;   // as written before 0.58
            using (var old = new Nota.Engine.Engine())
            {
                ProjectService.Apply(doc, old.Project(), dir);
                yield return (Tracks(old).All(tr => !tr.IsPianoFolded), "an older project opens unfolded");
            }
        }
        finally { Directory.Delete(dir, true); }

        // A view change, not an edit: undo after folding takes back the last edit instead.
        using var u = new Nota.Engine.Engine();
        var a = u.Tracks.AddInstrument();
        u.Tracks.AddInstrument();
        a.IsPianoFolded = true;
        u.History.Undo();
        yield return (u.Tracks.Count == 1, $"Fold adds no undo step: undo removed the last track ({u.Tracks.Count} left)");
    }

    private static List<Track> Tracks(Nota.Engine.Engine e)
    {
        var list = new List<Track>();
        for (int i = 0; i < e.Tracks.Count; i++)
            if (e.Tracks.TryGetSnapshot(i, out var t) && t.Kind == TrackKind.Instrument && e.Tracks.At(i) is { } tr) list.Add(tr);
        return list;
    }
}
