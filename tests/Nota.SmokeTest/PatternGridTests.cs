// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Pattern step sequencer (specs/123, #665): each row's own straight / triplet grid over the
// whole clip, resolution detection, rows for any track (Drum Rack pads, saved rows, seeded
// from the clip, the GM starter set), the note edits, and the pattern-rows.json sidecar.
// The grid is the clip, so the load-bearing checks are that edits touch only what they should.

using Nota.Engine;
using Nota.Application;
using Nota.Presentation;
using Nota.Presentation.Pattern;

namespace Nota.SmokeTest;

internal static class PatternGridTests
{
    private const double Bar = 4;

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in StepMath()) yield return r;
        foreach (var r in Detection()) yield return r;
        foreach (var r in MuteSolo()) yield return r;
        foreach (var r in Edits()) yield return r;
        foreach (var r in Velocity()) yield return r;
        foreach (var r in Painting()) yield return r;
        foreach (var r in Rows()) yield return r;
        foreach (var r in Store()) yield return r;
        foreach (var r in Sidecar()) yield return r;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;

    // SC-002: the issue's bar — 1/16, 1/8, 1/8T, 1/4 → 16, 8, 12, 4 — and the rest of the set.
    private static IEnumerable<(bool, string)> StepMath()
    {
        var expect = new (StepResolution R, int N)[]
        {
            (StepResolution.Quarter, 4), (StepResolution.Eighth, 8), (StepResolution.Sixteenth, 16), (StepResolution.ThirtySecond, 32),
            (StepResolution.QuarterT, 6), (StepResolution.EighthT, 12), (StepResolution.SixteenthT, 24), (StepResolution.ThirtySecondT, 48),
        };
        foreach (var (r, n) in expect)
            yield return (r.StepCount(Bar) == n, $"pattern: {r.Id} has {n} steps in a 4/4 bar");

        var t8 = StepResolution.EighthT;
        yield return (Near(t8.BeatOf(1), 1.0 / 3), "pattern: step 2 of 1/8T starts at beat 1/3");
        yield return (t8.StepCount(3) == 9 && StepResolution.QuarterT.StepCount(3) == 5,
                      "pattern: a 3-beat clip at 1/4T ends on a partial step");
        yield return (Near(StepResolution.QuarterT.NoteLength(4, 3), 3 - 4 * 2.0 / 3),
                      "pattern: a note on the partial last step is cut at the clip end");
        yield return (StepResolution.Parse("1/16T") == StepResolution.SixteenthT && StepResolution.Parse("1/5") is null,
                      "pattern: resolution ids round-trip");
    }

    // SC-003 + R2/R3.
    private static IEnumerable<(bool, string)> Detection()
    {
        static StepResolution? D(params double[] b) => ResolutionDetector.Detect(b);
        yield return (D(0, 1, 2, 3) == StepResolution.Quarter, "pattern: four on the floor detects 1/4");
        yield return (D(1, 3) == StepResolution.Quarter, "pattern: a backbeat snare detects 1/4");
        yield return (D(0, 0.5, 1.5) == StepResolution.Eighth, "pattern: eighths detect 1/8");
        yield return (D(0, 1.0 / 3, 2.0 / 3, 1) == StepResolution.EighthT, "pattern: eighth triplets detect 1/8T");
        yield return (D(0, 2.0 / 3) == StepResolution.QuarterT, "pattern: quarter triplets detect 1/4T");
        yield return (D(0, 0.25, 0.75) == StepResolution.Sixteenth, "pattern: sixteenths detect 1/16");
        yield return (D(0.01, 0.5, 0.99) == StepResolution.Eighth, "pattern: ±1/100 beat of humanising still detects 1/8");
        yield return (D(0.1, 0.37) == StepResolution.Default, "pattern: a groove that fits nothing falls back to 1/16");
        yield return (D() is null, "pattern: an empty row detects nothing");

        var straight = new[] { 0.0, 0.5, 1.0 };
        yield return (ResolutionDetector.Choose(StepResolution.Sixteenth, straight, null) == StepResolution.Sixteenth,
                      "pattern: a remembered resolution the notes sit on is kept");
        yield return (ResolutionDetector.Choose(StepResolution.Quarter, straight, null) == StepResolution.Eighth,
                      "pattern: a remembered resolution the notes don't fit is replaced by detection");
        yield return (ResolutionDetector.Choose(null, Array.Empty<double>(), StepResolution.EighthT) == StepResolution.EighthT,
                      "pattern: an empty row with nothing remembered takes the last pick");
        yield return (ResolutionDetector.Choose(null, Array.Empty<double>(), null) == StepResolution.Default,
                      "pattern: an empty row with no history is 1/16");
    }

    private static List<MidiNote> Clip() => new()
    {
        new MidiNote(36, 0, 0.25, 0.8f),
        new MidiNote(36, 1, 0.25, 0.8f),
        new MidiNote(38, 1, 0.25, 0.9f),
        new MidiNote(42, 0.25 + 0.1, 0.1, 0.5f),   // off-grid at 1/16
        new MidiNote(60, 2, 1, 0.7f),              // a pitch with no row
    };

    // SC-006: edits touch only their row; resolution views change nothing.
    private static IEnumerable<(bool, string)> Edits()
    {
        var notes = Clip();
        var before = notes.ToArray();
        _ = PatternNoteEdits.Cells(notes, 36, StepResolution.EighthT, Bar);
        _ = PatternNoteEdits.Cells(notes, 42, StepResolution.Quarter, Bar);
        yield return (notes.SequenceEqual(before), "pattern: reading a row at any resolution changes no note");

        var cells = PatternNoteEdits.Cells(notes, 36, StepResolution.Sixteenth, Bar);
        yield return (cells.Length == 16 && cells[0].On && cells[4].On && !cells[1].On, "pattern: kick hits light steps 1 and 5 at 1/16");
        var hat = PatternNoteEdits.Cells(notes, 42, StepResolution.Sixteenth, Bar);
        yield return (hat[1].On && hat[1].OffGrid, "pattern: a note between steps shows off-grid in the step it falls in");

        PatternNoteEdits.Toggle(notes, 36, StepResolution.Sixteenth, 2, Bar);
        yield return (notes.Count == 6 && notes[^1].Pitch == 36 && Near(notes[^1].StartBeat, 0.5) && Near(notes[^1].LengthBeats, 0.25),
                      "pattern: toggling an empty step adds a one-step note at the default velocity");
        PatternNoteEdits.Toggle(notes, 36, StepResolution.Sixteenth, 2, Bar);
        yield return (notes.Count == 5, "pattern: toggling it again removes it");

        // Clicking a step holding only an off-grid note adds the on-grid hit; clicking again clears both.
        PatternNoteEdits.Toggle(notes, 42, StepResolution.Sixteenth, 1, Bar);
        yield return (notes.Count(n => n.Pitch == 42) == 2, "pattern: a step with only an off-grid note turns on with an on-grid hit");
        PatternNoteEdits.Toggle(notes, 42, StepResolution.Sixteenth, 1, Bar);
        yield return (notes.Count(n => n.Pitch == 42) == 0, "pattern: turning it off clears every note in the step");

        notes = Clip();
        int cleared = PatternNoteEdits.Clear(notes, new[] { 36, 38, 42 });
        yield return (cleared == 4 && notes.Count == 1 && notes[0].Pitch == 60, "pattern: Clear keeps notes on pitches without a row");

        notes = Clip();
        int moved = PatternNoteEdits.Repitch(notes, 36, 35);
        yield return (moved == 2 && notes.Count(n => n.Pitch == 35) == 2 && notes.Count(n => n.Pitch == 38) == 1,
                      "pattern: re-pitching a row moves only its notes");
        var unm = PatternNoteEdits.Unmapped(notes, new[] { 36, 38, 42 });
        yield return (unm.Count == 3 && unm.Pitches.SequenceEqual(new[] { 35, 60 }),
                      "pattern: notes left on a pitch with no row are counted for Add rows");
        int removed = PatternNoteEdits.RemovePitch(notes, 38);
        yield return (removed == 1 && notes.All(n => n.Pitch != 38), "pattern: removing a row deletes only its notes");

        // MPE / articulation ride along with an edited note.
        notes = new List<MidiNote> { new MidiNote(36, 0, 0.25, 0.5f) { ExpressionId = 7, ArticulationId = 3 } };
        PatternNoteEdits.SetVelocity(notes, 36, StepResolution.Sixteenth, 0, Bar, 0.9f);
        PatternNoteEdits.Repitch(notes, 36, 37);
        yield return (notes[0].ExpressionId == 7 && notes[0].ArticulationId == 3 && notes[0].Pitch == 37,
                      "pattern: an edited note keeps its expression and articulation");
    }

    private static IEnumerable<(bool, string)> MuteSolo()
    {
        var notes = Clip();   // 36, 38, 42 and 60
        yield return (!PatternNoteEdits.RowMuted(notes, 36) && !PatternNoteEdits.RowMuted(notes, 50),
                      "pattern: a row starts unmuted, and an empty row is never muted");
        PatternNoteEdits.SetMuted(notes, p => p == 36, true);
        var cells = PatternNoteEdits.Cells(notes, 36, StepResolution.Sixteenth, Bar);
        yield return (PatternNoteEdits.RowMuted(notes, 36) && !PatternNoteEdits.RowMuted(notes, 38) && cells.Where(c => c.On).All(c => c.Muted),
                      "pattern: mute sets the flag on every note of the row only, and its steps show muted");
        PatternNoteEdits.SetMuted(notes, p => p == 36, false);
        PatternNoteEdits.Solo(notes, 38);
        yield return (PatternNoteEdits.RowSoloed(notes, 38) && !PatternNoteEdits.RowSoloed(notes, 36)
                      && notes.All(n => (n.Pitch == 38) == !n.IsMuted),
                      "pattern: solo keeps the row playing and mutes every other note of the clip");
        yield return (PatternNoteEdits.SoloedPitch(notes) == 38 && PatternNoteEdits.SoloedPitch(Clip()) is null,
                      "pattern: the soloed pitch is the only one still playing, none when nothing is muted");
        var partly = new List<MidiNote> { new(36, 0, 0.25, 0.8f) { IsMuted = true }, new(36, 1, 0.25, 0.8f) };
        yield return (PatternNoteEdits.SoloedPitch(partly) is null, "pattern: a partly muted row alone in the clip is not a solo");
        var one = new List<MidiNote> { new(36, 0, 0.25, 0.8f) };
        yield return (!PatternNoteEdits.RowSoloed(one, 36), "pattern: a row that is the clip's only sound does not read as soloed");
    }

    private static IEnumerable<(bool, string)> Velocity()
    {
        var notes = new List<MidiNote>();
        PatternNoteEdits.SetVelocity(notes, 36, StepResolution.Eighth, 3, Bar, 0.4f);
        yield return (notes.Count == 1 && Near(notes[0].StartBeat, 1.5) && Near(notes[0].Velocity, 0.4f),
                      "pattern: Shift-press on an empty step places a note at the pointer's velocity");
        PatternNoteEdits.SetVelocity(notes, 36, StepResolution.Eighth, 3, Bar, 0.95f);
        yield return (notes.Count == 1 && Near(notes[0].Velocity, 0.95f) && Near(notes[0].StartBeat, 1.5),
                      "pattern: Shift-drag on a lit step changes only its velocity");
        PatternNoteEdits.SetVelocity(notes, 36, StepResolution.Eighth, 4, Bar, 0.5f, addWhenEmpty: false);
        yield return (notes.Count == 1, "pattern: the velocity brush skips empty steps");
        PatternNoteEdits.SetVelocity(notes, 36, StepResolution.Eighth, 3, Bar, 0f);
        yield return (notes[0].Velocity >= PatternNoteEdits.MinVelocity, "pattern: velocity never reaches zero");

        PatternNoteEdits.Accent(notes, 36, StepResolution.Eighth, 3, Bar);
        bool up = Near(notes[0].Velocity, PatternNoteEdits.AccentVelocity);
        PatternNoteEdits.Accent(notes, 36, StepResolution.Eighth, 3, Bar);
        yield return (up && Near(notes[0].Velocity, PatternNoteEdits.DefaultVelocity), "pattern: Shift-click still toggles the accent");
    }

    // SC-005 at the logic level: a stroke over a range, across two resolutions, idempotent.
    private static IEnumerable<(bool, string)> Painting()
    {
        var notes = new List<MidiNote>();
        for (int s = 0; s < 8; s++) PatternNoteEdits.Paint(notes, 42, StepResolution.Sixteenth, s, Bar, on: true);
        for (int s = 0; s < 4; s++) PatternNoteEdits.Paint(notes, 46, StepResolution.EighthT, s, Bar, on: true);
        yield return (notes.Count(n => n.Pitch == 42) == 8 && notes.Count(n => n.Pitch == 46) == 4,
                      "pattern: a stroke lights every step it crosses, each row at its own resolution");
        bool changed = PatternNoteEdits.Paint(notes, 42, StepResolution.Sixteenth, 3, Bar, on: true);
        yield return (!changed && notes.Count == 12, "pattern: painting a lit step on again changes nothing");
        for (int s = 0; s < 8; s++) PatternNoteEdits.Paint(notes, 42, StepResolution.Sixteenth, s, Bar, on: false);
        yield return (notes.All(n => n.Pitch == 46), "pattern: an erase stroke clears only its row");
        yield return (!PatternNoteEdits.Paint(notes, 42, StepResolution.Sixteenth, 99, Bar, on: true),
                      "pattern: a step past the clip end is ignored");
    }

    private static IEnumerable<(bool, string)> Rows()
    {
        var seeded = PatternRows.Seed(Clip());   // notes on 36, 38, 42 and 60
        yield return (seeded.Select(r => r.Pitch).SequenceEqual(Enumerable.Range(36, 36)) && seeded.All(r => r.Name is null),
                      "pattern: a non-rack track's first rows are every semitone of the octaves its notes span , low on top");
        var empty = PatternRows.Seed(new List<MidiNote>());
        yield return (empty.Select(r => r.Pitch).SequenceEqual(Enumerable.Range(36, 12)) && empty.All(r => r.Name is null),
                      "pattern: an empty clip starts on C2–B2, rows named by their notes");

        var cMajor = new PatternScale(0, 0);
        yield return (Enumerable.Range(36, 12).Count(cMajor.Contains) == 7 && cMajor.Contains(36) && !cMajor.Contains(37)
                      && new PatternScale(9, 1).Contains(45) && !new PatternScale(9, 1).Contains(46),
                      "pattern: a scale keeps its seven notes of an octave (C major, A minor)");
        var scaled = new PatternRowStore();
        scaled.For(3).Rows = new List<StoredRow> { new(36, null), new(37, null) };
        scaled.SetScale(3, cMajor);
        yield return (scaled.NextFreePitch(3) == 38, "pattern: with a scale on, Add row picks the next note of the scale");
        yield return (PatternRows.NoteName(36) == "C2" && PatternRows.NoteName(60) == "C4" && PatternRows.NoteName(42) == "F#2",
                      "pattern: note names follow the piano roll (C4 = 60)");

        var pads = new List<DrumPad> { new(0, 36, "Kick"), new(1, 38, "Snare"), new(2, 38, "Snare 2") };
        var rack = PatternRows.FromPads(pads, new Dictionary<int, string> { [38] = "Backbeat" });
        yield return (rack.Count == 2 && rack[0].Name == "Kick" && rack[1].Name == "Backbeat" && rack[1].DefaultName == "Snare / Snare 2"
                      && rack.All(r => r.FromPad),
                      "pattern: Drum Rack rows are its pads, shared notes joined, a custom name shown over the pad's");

        yield return (PatternRows.CleanName("  ") is null && PatternRows.CleanName(new string('x', 60))!.Length == PatternRows.MaxNameLength,
                      "pattern: a blank name clears it and a long one is capped at 48");
    }

    private static IEnumerable<(bool, string)> Store()
    {
        // The unsaved-changes check: seeding rows on opening is no change, a user edit is.
        var fp = new PatternRowStore();
        string empty = fp.Fingerprint();
        var seeded = fp.For(5);
        seeded.Rows = new List<StoredRow> { new(36, null), new(38, null) };
        seeded.RowsSeeded = true;
        yield return (fp.Fingerprint() == empty, "pattern: opening the grid (seeded rows) leaves the project clean");
        fp.Rename(5, 36, "Kick", padRow: false);
        string renamed = fp.Fingerprint();
        yield return (renamed != empty && !seeded.RowsSeeded, "pattern: renaming a row marks the project changed");
        fp.SetResolution(5, 38, StepResolution.Eighth);
        yield return (fp.Fingerprint() != renamed, "pattern: a row's step size marks the project changed");
        string sized = fp.Fingerprint();
        fp.SetScale(5, new PatternScale(0, 0));
        yield return (fp.Fingerprint() != sized, "pattern: setting a scale marks the project changed");
        fp.Rename(7, 40, "Clap", padRow: true);
        yield return (fp.Fingerprint().Contains("n40=Clap"), "pattern: a Drum Rack row's name marks the project changed");

        var st = new PatternRowStore();
        st.For(1).Rows = new List<StoredRow> { new(36, "Kick"), new(38, null) };
        yield return (!st.AddRow(1, 38), "pattern: adding a row on a pitch that already has one is refused");
        yield return (st.AddRow(1, 42, " Hat ") && st.For(1).Rows![^1] == new StoredRow(42, "Hat"), "pattern: a row is added with a trimmed name");
        yield return (st.NextFreePitch(1) == 43, "pattern: Add row picks the next free pitch above the last row");

        st.SetResolution(1, 36, StepResolution.Eighth);
        yield return (!st.Repitch(1, 36, 38), "pattern: re-pitching onto another row is refused");
        yield return (st.Repitch(1, 36, 35) && st.Remembered(1, 35) == StepResolution.Eighth && st.Remembered(1, 36) is null
                      && st.For(1).Rows![0] == new StoredRow(35, "Kick"),
                      "pattern: a re-pitched row keeps its name and resolution");
        st.Rename(1, 35, "", padRow: false);
        yield return (st.For(1).Rows![0].Name is null, "pattern: an empty rename restores the default name");
        st.Rename(2, 38, "Backbeat", padRow: true);
        yield return (st.For(2).Names[38] == "Backbeat" && st.For(2).Rows is null, "pattern: a Drum Rack row name is kept apart from its pad");
        st.RemoveRow(1, 35);
        yield return (st.For(1).Rows!.All(r => r.Pitch != 35) && st.Remembered(1, 35) is null, "pattern: a removed row forgets its resolution");
        yield return (st.LastPicked == StepResolution.Eighth, "pattern: the last pick is remembered for new rows");
    }

    private static IEnumerable<(bool, string)> Sidecar()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-pattern-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var ids = new[] { 11, 12, 13 };   // index → id in the "loaded" project
            int IndexOf(int id) => Array.IndexOf(ids, id);
            int IdAt(int i) => i >= 0 && i < ids.Length ? ids[i] : -1;

            var a = new PatternRowStore();
            a.Save(dir, IndexOf);
            yield return (!File.Exists(Path.Combine(dir, PatternRowStore.SidecarName)), "pattern sidecar: absent when nothing is remembered");

            a.For(12).Rows = new List<StoredRow> { new(36, "Kick"), new(42, null) };
            a.SetResolution(12, 42, StepResolution.EighthT);
            a.Rename(13, 38, "Backbeat", padRow: true);
            a.SetScale(12, new PatternScale(9, 1));   // A natural minor
            a.For(99).Rows = new List<StoredRow> { new(1, null) };   // a track that is gone
            a.Save(dir, IndexOf);

            var b = new PatternRowStore();
            b.Load(dir, IdAt);
            yield return (b.For(12).Rows!.SequenceEqual(new[] { new StoredRow(36, "Kick"), new StoredRow(42, null) })
                          && b.Remembered(12, 42) == StepResolution.EighthT && b.For(13).Names[38] == "Backbeat"
                          && b.LastPicked == StepResolution.EighthT && !b.Has(99) && b.For(12).Scale == new PatternScale(9, 1),
                          "pattern sidecar: rows, names, resolutions and the scale survive save and reopen");

            var c = new PatternRowStore();
            c.Load(dir, i => i == 1 ? 21 : -1);   // a project with fewer tracks
            yield return (c.Has(21) && !c.Has(12) && !c.Has(13), "pattern sidecar: an index with no track is skipped");

            var path = Path.Combine(dir, PatternRowStore.SidecarName);
            File.WriteAllText(path, "{ not json");
            var d = new PatternRowStore();
            d.Load(dir, IdAt);
            yield return (!d.Has(12) && d.LastPicked is null, "pattern sidecar: a corrupt file means nothing remembered");

            File.WriteAllText(path, "{\"version\":2,\"tracks\":[{\"index\":0,\"rows\":[{\"pitch\":36}]}]}");
            var e = new PatternRowStore();
            e.Load(dir, IdAt);
            yield return (!e.Has(11), "pattern sidecar: a newer version is ignored");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
