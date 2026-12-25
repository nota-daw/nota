// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Range copy / cut (.specify/bugs/arrangement-range-clipboard, issue #281): a time range's
// slice of every selected track goes to the block clipboard, cut at the range edges and
// positioned from the range start; copy leaves the project alone, cut is one undo step; a
// range block pastes overwriting what it lands on, and a cross-track paste shifts it so the
// range's top row (even an empty one) lands on the target. Also runnable alone:
// `dotnet run --project tests/Nota.SmokeTest -- --range-clipboard`.

using Nota.Engine;
using AutomationPoint = Nota.Engine.AutomationPoint;
using AutomationTarget = Nota.Engine.AutomationTarget;

namespace Nota.SmokeTest;

internal static class RangeClipboardTests
{
    private const double Eps = 1e-6;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        // MIDI: copy [2,6) out of a [0,8) clip with notes at 1, 3 and 5.
        {
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var a = e.Tracks.AddInstrument();
            int c = a.Clips.AddMidi(0.0, 8.0);
            a.Clips.SetNotes(c, new[] { new MidiNote(60, 1.0, 0.5, 0.8f), new MidiNote(62, 3.0, 0.5, 0.8f), new MidiNote(64, 5.0, 0.5, 0.8f) });

            yield return (e.Tracks.CopyRange(new[] { a.Id }, 2.0, 6.0), "range: copy [2,6) of a MIDI clip");
            yield return (e.Tracks.ClipboardBlockCount == 1, $"range: the block clipboard holds the slice ({e.Tracks.ClipboardBlockCount})");
            yield return (a.Clips.TryGetSnapshot(0, out var src) && Near(src.StartBeat, 0) && Near(src.LengthBeats, 8)
                          && !a.Clips.TryGetSnapshot(1, out _) && a.Clips.GetNotes(0).Length == 3,
                "range: copy leaves the source clip whole");

            yield return (e.Tracks.PasteClipBlock(16.0, -1) == 1, "range: paste at beat 16 on the source track");
            int pasted = LastIndexOn(e, a.Id);
            yield return (a.Clips.TryGetSnapshot(pasted, out var p) && Near(p.StartBeat, 16) && Near(p.LengthBeats, 4),
                $"range: the pasted slice is [16,20) (start {p.StartBeat}, len {p.LengthBeats})");
            var notes = a.Clips.GetNotes(pasted).OrderBy(n => n.StartBeat).ToArray();
            yield return (notes.Length == 2 && notes[0].Pitch == 62 && notes[1].Pitch == 64
                          && Near(notes[1].StartBeat - notes[0].StartBeat, 2.0),
                $"range: the slice keeps only the notes inside the range ({notes.Length})");
        }

        // A clip starting inside the range keeps its offset from the range start.
        {
            using var e = new Nota.Engine.Engine();
            var a = e.Tracks.AddInstrument();
            a.Clips.AddMidi(4.0, 4.0);
            e.Tracks.CopyRange(new[] { a.Id }, 2.0, 6.0);
            e.Tracks.PasteClipBlock(16.0, -1);
            int pasted = LastIndexOn(e, a.Id);
            yield return (a.Clips.TryGetSnapshot(pasted, out var p) && Near(p.StartBeat, 18) && Near(p.LengthBeats, 2),
                $"range: a leading gap is kept — the slice lands at 18 (got {p.StartBeat}, len {p.LengthBeats})");
        }

        // A range paste overwrites what it lands on instead of shifting past it.
        {
            using var e = new Nota.Engine.Engine();
            var a = e.Tracks.AddInstrument();
            var b = e.Tracks.AddInstrument();
            a.Clips.AddMidi(0.0, 4.0);
            b.Clips.AddMidi(0.0, 8.0);
            e.Tracks.CopyRange(new[] { a.Id }, 0.0, 4.0);
            yield return (e.Tracks.PasteClipBlock(2.0, b.Id) == 1, "range: paste onto track b at beat 2");
            var spans = Spans(b);
            yield return (spans.Any(s => Near(s.start, 2) && Near(s.len, 4)) && spans.Any(s => Near(s.start, 0) && Near(s.len, 2))
                          && spans.Any(s => Near(s.start, 6) && Near(s.len, 2)) && spans.Count == 3,
                $"range: the paste carves [2,6) out of b's clip instead of shifting ({string.Join(" ", spans)})");
        }

        // Clip copy after a range copy pastes the old way again (shifts past a taken spot).
        {
            using var e = new Nota.Engine.Engine();
            var a = e.Tracks.AddInstrument();
            int c = a.Clips.AddMidi(0.0, 4.0);
            e.Tracks.CopyRange(new[] { a.Id }, 0.0, 2.0);
            e.Tracks.CopyClipBlock([new ClipRef(a.Id, c)]);
            e.Tracks.PasteClipBlock(2.0, -1);
            int pasted = LastIndexOn(e, a.Id);
            yield return (a.Clips.TryGetSnapshot(pasted, out var p) && Near(p.StartBeat, 4),
                $"range: a clip block still shifts past the source (lands at {p.StartBeat})");
        }

        // Cut: carves the range out in one undo step, and the slice pastes back.
        {
            using var e = new Nota.Engine.Engine();
            var a = e.Tracks.AddInstrument();
            a.Clips.AddMidi(0.0, 8.0);
            yield return (e.Tracks.CutRange(new[] { a.Id }, 2.0, 6.0), "range: cut [2,6)");
            var spans = Spans(a);
            yield return (spans.Count == 2 && spans.Any(s => Near(s.start, 0) && Near(s.len, 2)) && spans.Any(s => Near(s.start, 6) && Near(s.len, 2)),
                $"range: cut leaves [0,2) and [6,8) ({string.Join(" ", spans)})");
            yield return (e.History.Undo() && Spans(a).Count == 1, "range: one undo restores the whole clip");
            yield return (e.Tracks.PasteClipBlock(20.0, -1) == 1 && Spans(a).Any(s => Near(s.start, 20) && Near(s.len, 4)),
                "range: the cut slice pastes at beat 20");
        }

        // Cut takes the automation under the slice with it: it leaves the source, and the
        // paste brings it back once (not on top of a copy left behind).
        {
            using var e = new Nota.Engine.Engine();
            var a = e.Tracks.AddInstrument();
            a.Clips.AddMidi(0.0, 8.0);
            int lane = a.Automation.Add(AutomationTarget.Volume, -1, -1);
            a.Automation.SetPoints(lane, new[] { new AutomationPoint(1.0, 0.2f), new AutomationPoint(3.0, 0.4f),
                                                   new AutomationPoint(5.0, 0.6f), new AutomationPoint(7.0, 0.8f) });
            e.Tracks.CutRange(new[] { a.Id }, 2.0, 6.0);
            var left = a.Automation.GetPoints(lane).Select(p => p.Beat).ToArray();
            yield return (left.Length == 2 && Near(left[0], 1) && Near(left[1], 7),
                $"range: cut removes the automation inside [2,6) ({string.Join(" ", left)})");
            e.Tracks.PasteClipBlock(20.0, -1);
            var pasted = a.Automation.GetPoints(lane).Select(p => p.Beat).Where(b => b >= 20 - Eps).ToArray();
            yield return (pasted.Length == 2 && Near(pasted[0], 21) && Near(pasted[1], 23),
                $"range: the cut automation pastes with the slice ({string.Join(" ", pasted)})");
            yield return (e.History.Undo() && e.History.Undo() && a.Automation.GetPoints(lane).Length == 4,
                "range: undoing paste and cut restores the automation");
        }

        // Cross-track paste anchors on the range's top row, even when that row is empty.
        {
            using var e = new Nota.Engine.Engine();
            var a = e.Tracks.AddInstrument(); var b = e.Tracks.AddInstrument();
            var c = e.Tracks.AddInstrument(); var d = e.Tracks.AddInstrument();
            b.Clips.AddMidi(0.0, 4.0);
            e.Tracks.CopyRange(new[] { a.Id, b.Id }, 0.0, 4.0);
            yield return (e.Tracks.PasteClipBlock(8.0, c.Id) == 1, "range: paste a two-row range onto track c");
            yield return (Spans(d).Any(s => Near(s.start, 8)) && Spans(c).Count == 0,
                "range: the row-b slice lands on d — the empty top row maps to c");
        }

        // Audio: the slice keeps its place in the sample.
        {
            string wav = Path.Combine(Path.GetTempPath(), $"nota-range-clip-{Guid.NewGuid():N}.wav");
            WavWriter.WriteSine(wav, 4.0, 440, 48000);
            try
            {
                using var e = new Nota.Engine.Engine();
                e.Transport.SetBpm(120);   // 4 s = 8 beats
                var t = e.Tracks.AddAudio();
                t.Clips.AddAudio(wav, 0.0);
                yield return (e.Tracks.CopyRange(new[] { t.Id }, 2.0, 6.0), "range: copy [2,6) of an audio clip");
                yield return (e.Tracks.PasteClipBlock(16.0, -1) == 1, "range: paste the audio slice at 16");
                int pasted = LastIndexOn(e, t.Id);
                yield return (t.Clips.TryGetSnapshot(pasted, out var p) && Near(p.StartBeat, 16) && Math.Abs(p.LengthBeats - 4) < 1e-3,
                    $"range: the audio slice is [16,20) (start {p.StartBeat}, len {p.LengthBeats})");
                yield return (t.Clips.TryGetAudioClipInfo(pasted, out var ai) && ai.SourceOffsetFrames > 0,
                    $"range: the audio slice starts 1 s into the sample (offset {ai.SourceOffsetFrames} frames)");
            }
            finally { File.Delete(wav); }
        }

        // Nothing covered → nothing copied, the old clipboard survives.
        {
            using var e = new Nota.Engine.Engine();
            var a = e.Tracks.AddInstrument();
            int c = a.Clips.AddMidi(0.0, 2.0);
            e.Tracks.CopyClipBlock([new ClipRef(a.Id, c)]);
            yield return (!e.Tracks.CopyRange(new[] { a.Id }, 4.0, 8.0) && e.Tracks.ClipboardBlockCount == 1,
                "range: an empty range copies nothing and keeps the clipboard");
        }
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < Eps;

    private static List<(double start, double len)> Spans(Track track)
    {
        var list = new List<(double, double)>();
        for (int i = 0; track.Clips.TryGetSnapshot(i, out var ci); i++) list.Add((ci.StartBeat, ci.LengthBeats));
        return list;
    }

    private static int LastIndexOn(Nota.Engine.Engine e, int trackId)
    {
        var placed = e.Tracks.GetLastPlacedClips();
        foreach (var clip in placed) if (clip.TrackId == trackId) return clip.Index;
        return -1;
    }
}
