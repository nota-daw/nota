// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Section edits that carry the arrangement with them (specs/073, #192): moving a section
// reorders the song — its clips, automation and takes travel with it and the sections it
// passes close up — and duplicate / delete with content ripple the rest. Each is one undo
// step; overlapping sections refuse them.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class SectionRearrangeTests
{
    private const double Eps = 1e-6;

    private static MidiNote N(int p, double s, double l) => new(p, s, l, 0.8f);
    private static Nota.Engine.AutomationPoint P(double b, float v) => new(b, v);

    // A · B · C on [0,4) [4,8) [8,12) ("C" automatic). Track a: one clip over all three with a
    // note in each (60 / 62 / 64); track b: a clip per section (the same notes) and one after
    // the sections at 12; a volume ramp 0 → 1 over [0,12) on b, master volume 0.2 → 0.8.
    private sealed record Song(Nota.Engine.Engine E, Track A, Track B, int Lane);

    private static Song Build()
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var a = e.Tracks.AddInstrument();
        var b = e.Tracks.AddInstrument();
        int ca = a.Clips.AddMidi(0.0, 12.0);
        a.Clips.SetNotes(ca, new[] { N(60, 1, 1), N(62, 5, 1), N(64, 9, 1) });
        int[] pitches = { 60, 62, 64 };
        for (int i = 0; i < 3; i++)
        {
            int c = b.Clips.AddMidi(i * 4.0, 4.0);
            b.Clips.SetNotes(c, new[] { N(pitches[i], 1, 1) });
        }
        int tail = b.Clips.AddMidi(12.0, 2.0);
        b.Clips.SetNotes(tail, new[] { N(72, 0, 1) });
        int lane = b.Automation.Add(Nota.Engine.AutomationTarget.Volume, -1, -1);
        b.Automation.SetPoints(lane, new[] { P(0, 0.0f), P(12, 1.0f) });
        e.Mixer.SetMasterVolumeAutomation(new[] { P(0, 0.2f), P(12, 0.8f) });
        e.Transport.SetSections(new[] { new ArrangementSection(0, 4, "A"), new ArrangementSection(4, 4, "B"), new ArrangementSection(8, 4, "") });
        return new Song(e, a, b, lane);
    }

    // Every note on a track as (pitch, absolute beat), in time order.
    private static (int pitch, double at)[] Notes(Track track)
    {
        var all = new List<(int, double)>();
        for (int i = 0; track.Clips.TryGetSnapshot(i, out var ci); i++)
            foreach (var n in track.Clips.GetNotes(i))
                all.Add((n.Pitch, ci.StartBeat + n.StartBeat));
        return all.OrderBy(x => x.Item2).ToArray();
    }

    private static bool NotesAre(Track track, params (int pitch, double at)[] want)
    {
        var got = Notes(track);
        return got.Length == want.Length && got.Zip(want).All(p => p.First.pitch == p.Second.pitch && Math.Abs(p.First.at - p.Second.at) < Eps);
    }

    private static bool SectionsAre(Nota.Engine.Engine e, params (double start, string name)[] want)
    {
        var s = e.Transport.GetSections();
        return s.Count == want.Length && s.Zip(want).All(p => Math.Abs(p.First.StartBeat - p.Second.start) < Eps && p.First.Name == p.Second.name);
    }

    // The lane's value at `beat` as the engine plays it: each segment shaped by its start point's
    // curve (AutomationCurve.Shape, #591); at a step, the later point wins.
    private static float At(Nota.Engine.AutomationPoint[] pts, double beat)
    {
        if (pts.Length == 0) return 0;
        if (beat <= pts[0].Beat) return pts[0].Value;
        for (int i = 1; i < pts.Length; i++)
            if (beat < pts[i].Beat)
            {
                double t = (beat - pts[i - 1].Beat) / (pts[i].Beat - pts[i - 1].Beat);
                double shaped = Nota.Application.Editing.AutomationCurve.Shape(t, pts[i - 1].Curve);
                return (float)(pts[i - 1].Value + (pts[i].Value - pts[i - 1].Value) * shaped);
            }
        return pts[^1].Value;
    }

    private static float Ramp(double beat) => (float)Math.Clamp(beat / 12.0, 0.0, 1.0);
    private static float MasterRamp(double beat) => 0.2f + 0.6f * (float)Math.Clamp(beat / 12.0, 0.0, 1.0);

    // Each probe (new beat → the original beat it should now play) matches the original ramp.
    private static bool LaneFollows(Nota.Engine.AutomationPoint[] pts, Func<double, float> original, params (double now, double was)[] probes)
        => probes.All(p => Math.Abs(At(pts, p.now) - original(p.was)) < 1e-3);

    public static IEnumerable<(bool ok, string label)> Run()
    {
        // Move C before B: A · C · B; everything after the sections stays.
        {
            var s = Build();
            using var e = s.E;
            yield return (e.Transport.MoveSection(2, 1), "section move: C before B returns true");
            yield return (SectionsAre(e, (0, "A"), (4, ""), (8, "B")), "section move: order A · C · B, names and automatic mode kept");
            yield return (NotesAre(s.A, (60, 1), (64, 5), (62, 9)), "section move: a clip crossing the sections is cut and its parts follow them");
            yield return (NotesAre(s.B, (60, 1), (64, 5), (62, 9), (72, 12)), "section move: per-section clips follow, the clip after the sections stays");
            var pts = s.B.Automation.GetPoints(s.Lane);
            yield return (LaneFollows(pts, Ramp, (2, 2), (4.001, 8.001), (7.999, 11.999), (8.001, 4.001), (11.999, 7.999), (13, 13)),
                "section move: automation plays each section's own curve at its new place");
            yield return (LaneFollows(e.Mixer.GetMasterVolumeAutomation(), MasterRamp, (1, 1), (5, 9), (9, 5), (13, 13)),
                "section move: master volume automation follows");
            yield return (!e.Transport.MoveSection(1, 1) && !e.Transport.MoveSection(1, 2) && !e.Transport.MoveSection(5, 0) && !e.Transport.MoveSection(0, 9),
                "section move: no-op and out-of-range targets are refused");
            yield return (e.History.Undo() && SectionsAre(e, (0, "A"), (4, "B"), (8, ""))
                && NotesAre(s.A, (60, 1), (62, 5), (64, 9)) && NotesAre(s.B, (60, 1), (62, 5), (64, 9), (72, 12))
                && LaneFollows(s.B.Automation.GetPoints(s.Lane), Ramp, (1, 1), (5, 5), (9, 9)),
                "section move: one undo restores clips, automation and sections (a refused move added no step)");
            yield return (e.History.Redo() && SectionsAre(e, (0, "A"), (4, ""), (8, "B")) && NotesAre(s.A, (60, 1), (64, 5), (62, 9)),
                "section move: redo repeats it");
        }

        // A curved automation segment cut by a move keeps its shape on both sides (a 0 → 1 ramp
        // over [0,16) with curve −0.25 is AutomationCurve.Shape(b/16, −0.25)), and a cut clip keeps its deactivation and
        // its envelopes, re-based to each piece.
        {
            var s = Build();
            using var e = s.E;
            s.B.Automation.SetPoints(s.Lane, new[] { new Nota.Engine.AutomationPoint(0, 0f, -0.25f), new Nota.Engine.AutomationPoint(16, 1f) });
            float Sq(double b) => (float)Nota.Application.Editing.AutomationCurve.Shape(Math.Clamp(b, 0, 16) / 16.0, -0.25f);
            s.A.Clips.SetActive(0, false);
            s.A.Clips.SetMidiEnvelope(0, MidiEnvelopeKind.Volume, new[] { P(0, 0f), P(12, 1f) });
            string wav = Path.Combine(Path.GetTempPath(), "nota_smoke_sections_env.wav");
            WavWriter.WriteSine(wav, seconds: 6.0, freq: 220.0, sampleRate: 44100);   // 12 beats at 120
            e.RenderOffline(new float[64 * 2], 64, 48000);   // a sample rate, so the clip has its length in beats
            var audio = e.Tracks.AddAudio();
            int ac = audio.Clips.AddAudio(wav, 0.0);
            audio.Clips.SetVolumeEnvelope(ac, new[] { P(0, 0f), P(12, 1f) });
            bool moved = e.Transport.MoveSection(2, 1);   // C before B: cuts at 4, 8, 12
            yield return (moved && LaneFollows(s.B.Automation.GetPoints(s.Lane), Sq, (2, 2), (5, 9), (6, 10), (9, 5), (11, 7), (13, 13), (14, 14), (15.5, 15.5)),
                "section move: curved automation keeps its shape on both sides of every cut");
            var pieces = Enumerable.Range(0, 8).Select(i => s.A.Clips.TryGetSnapshot(i, out var ci) ? (ok: true, i, ci) : (ok: false, i, ci)).Where(x => x.ok).ToArray();
            var cPiece = pieces.FirstOrDefault(x => Math.Abs(x.ci.StartBeat - 4) < Eps);
            yield return (pieces.Length == 3 && pieces.All(x => !x.ci.IsActive)
                && Math.Abs(At(s.A.Clips.GetMidiEnvelope(cPiece.i, MidiEnvelopeKind.Volume), 2) - 10 / 12f) < 1e-3,
                "section move: cut MIDI pieces stay deactivated and keep their part of the clip envelope");
            int audioC = Enumerable.Range(0, 8).FirstOrDefault(i => audio.Clips.TryGetSnapshot(i, out var ci) && Math.Abs(ci.StartBeat - 4) < Eps, -1);
            yield return (audioC >= 0 && Math.Abs(At(audio.Clips.GetVolumeEnvelope(audioC), 2) - 10 / 12f) < 1e-3,
                "section move: a cut audio clip's envelope is re-based to each piece");
        }

        // Duplicate with content keeps a curved lane's shape around the copy too: the eased-in
        // ramp reads at beat 16 what it read at 12, the copy plays B's curve.
        {
            var s = Build();
            using var e = s.E;
            s.B.Automation.SetPoints(s.Lane, new[] { new Nota.Engine.AutomationPoint(0, 0f, -0.25f), new Nota.Engine.AutomationPoint(16, 1f) });
            float Sq(double b) => (float)Nota.Application.Editing.AutomationCurve.Shape(Math.Clamp(b, 0, 16) / 16.0, -0.25f);
            bool dup = e.Transport.DuplicateSectionWithContent(1);   // B [4,8): copy at 8, the rest +4
            yield return (dup && LaneFollows(s.B.Automation.GetPoints(s.Lane), Sq, (3, 3), (6, 6), (9, 5), (11.5, 7.5), (13, 9), (16, 12), (19, 15), (21, 17)),
                "section duplicate: curved automation keeps its shape before, in and after the copy");
        }

        // At a join the incoming section's setting holds from the join itself, read through the
        // engine's own evaluator: the playhead parked there, one block rendered, the track's volume.
        // C (the ramp's 8..12) moved to the front: beat 0 plays C's start, beat 4 A's, beat 8 B's.
        {
            var s = Build();
            using var e = s.E;
            e.RenderOffline(new float[64 * 2], 64, 48000);
            bool moved = e.Transport.MoveSection(2, 0);
            float VolumeAt(double beat)
            {
                e.Transport.Seek(beat);
                e.RenderOffline(new float[128 * 2], 128, sampleRate: null);
                return Enumerable.Range(0, e.Tracks.Count).Select(i => e.Tracks.TryGetSnapshot(i, out var ti) && ti.Id == s.B.Id ? ti.Volume : float.NaN).First(v => !float.IsNaN(v));
            }
            float v0 = VolumeAt(0), v4 = VolumeAt(4), v8 = VolumeAt(8);
            yield return (moved && Math.Abs(v0 - 8 / 12f) < 0.01f && Math.Abs(v4 - 0f) < 0.01f && Math.Abs(v8 - 4 / 12f) < 0.01f,
                $"section move: each section starts with its own automation value at the join (0: {v0:0.000}, 4: {v4:0.000}, 8: {v8:0.000})");
        }

        // A cut keeps the user's fade on the edges it doesn't cut: the piece with the clip's start
        // keeps its attack, the one with its end keeps its release.
        {
            var s = Build();
            using var e = s.E;
            e.RenderOffline(new float[64 * 2], 64, 48000);
            string wav = Path.Combine(Path.GetTempPath(), "nota_smoke_sections_fade.wav");
            WavWriter.WriteSine(wav, seconds: 6.0, freq: 220.0, sampleRate: 44100);   // 12 beats at 120
            var audio = e.Tracks.AddAudio();
            int ac = audio.Clips.AddAudio(wav, 0.0);
            audio.Clips.SetAdsr(ac, new ClipAdsrSettings(1, 0, 2, 1f));
            bool moved = e.Transport.MoveSection(2, 1);   // C before B: pieces [0,4) A, [4,8) C (the clip's end), [8,12) B
            int At(double start) => Enumerable.Range(0, 8).FirstOrDefault(i => audio.Clips.TryGetSnapshot(i, out var ci) && Math.Abs(ci.StartBeat - start) < Eps, -1);
            int head = At(0), tail = At(4);
            var h = head >= 0 ? audio.Clips.GetAdsr(head) : default;
            var t = tail >= 0 ? audio.Clips.GetAdsr(tail) : default;
            yield return (moved && Math.Abs(h.AttackBeats - 1) < Eps && Math.Abs(t.ReleaseBeats - 2) < Eps,
                $"section move: the clip's fade-in and fade-out stay on the pieces that keep its start and end (attack {h.AttackBeats}, release {t.ReleaseBeats})");
        }

        // An audio clip's length is a sample count, so one filling B "to the bar line" overhangs C
        // by under a sample (48 kHz source, 44.1 kHz device). No edit leaves that overhang as a
        // clip of its own (#626): delete drops the clip with B, duplicate copies it whole, a move
        // carries it whole.
        {
            string wav = Path.Combine(Path.GetTempPath(), "nota_smoke_sections_sliver.wav");
            WavWriter.WriteSine(wav, seconds: 2.0 + 1.5 / 48000, freq: 220.0, sampleRate: 48000);   // 96001 frames: 4 beats and a hair
            (double start, double len)[] Clips(Track t)
                => Enumerable.Range(0, 8).Select(i => t.Clips.TryGetSnapshot(i, out var ci) ? (ci.StartBeat, ci.LengthBeats) : (-1.0, -1.0))
                    .Where(x => x.Item1 >= 0).OrderBy(x => x.Item1).ToArray();
            string Show((double start, double len)[] cs) => string.Join(", ", cs.Select(c => $"{c.start:0.######}+{c.len:0.######}"));
            Track MakeSong(out Nota.Engine.Engine engine, out Song song)
            {
                song = Build();
                engine = song.E;
                engine.RenderOffline(new float[64 * 2], 64, 44100);
                var audio = engine.Tracks.AddAudio();
                audio.Clips.AddAudio(wav, 4.0);
                return audio;
            }
            {
                var audio = MakeSong(out var e, out _);
                using var _e = e;
                var before = Clips(audio);
                bool ok = before.Length == 1 && before[0].len > 4.0 && e.Transport.DeleteSectionWithContent(1);
                var cs = Clips(audio);
                yield return (ok && cs.Length == 0, $"section delete: a clip's sub-sample overhang does not survive as a sliver ({Show(cs)})");
            }
            {
                var audio = MakeSong(out var e, out _);
                using var _e = e;
                bool ok = e.Transport.DuplicateSectionWithContent(1);
                var cs = Clips(audio);
                yield return (ok && cs.Length == 2 && Math.Abs(cs[0].start - 4) < Eps && Math.Abs(cs[1].start - 8) < Eps && cs.All(c => c.len > 4.0),
                    $"section duplicate: the clip and its copy stay whole, no sliver after the copy ({Show(cs)})");
            }
            {
                var audio = MakeSong(out var e, out _);
                using var _e = e;
                bool ok = e.Transport.MoveSection(2, 1);   // C before B: B's clip moves to 8
                var cs = Clips(audio);
                yield return (ok && cs.Length == 1 && Math.Abs(cs[0].start - 8) < Eps && cs[0].len > 4.0,
                    $"section move: the clip travels whole, no sliver left with C ({Show(cs)})");
            }
        }

        // Move A after C: B · C · A.
        {
            var s = Build();
            using var e = s.E;
            yield return (e.Transport.MoveSection(0, 3) && SectionsAre(e, (0, "B"), (4, ""), (8, "A"))
                && NotesAre(s.A, (62, 1), (64, 5), (60, 9)) && NotesAre(s.B, (62, 1), (64, 5), (60, 9), (72, 12)),
                "section move: A after the last section gives B · C · A");
        }

        // Duplicate B with content: A · B · B · C, the rest later by 4.
        {
            var s = Build();
            using var e = s.E;
            yield return (e.Transport.DuplicateSectionWithContent(1) && SectionsAre(e, (0, "A"), (4, "B"), (8, "B"), (12, "")),
                "section duplicate: the copy follows B with its name, C moves later");
            yield return (NotesAre(s.A, (60, 1), (62, 5), (62, 9), (64, 13)) && NotesAre(s.B, (60, 1), (62, 5), (62, 9), (64, 13), (72, 16)),
                "section duplicate: B's content is copied, everything after it moves by its length");
            yield return (LaneFollows(s.B.Automation.GetPoints(s.Lane), Ramp, (5, 5), (9.5, 5.5), (13, 9), (17, 13)),
                "section duplicate: the automation curve is copied into the new section");
            yield return (e.History.Undo() && SectionsAre(e, (0, "A"), (4, "B"), (8, "")) && NotesAre(s.B, (60, 1), (62, 5), (64, 9), (72, 12)),
                "section duplicate: one undo restores it");
        }

        // Delete B with content: A · C, the rest earlier by 4.
        {
            var s = Build();
            using var e = s.E;
            yield return (e.Transport.DeleteSectionWithContent(1) && SectionsAre(e, (0, "A"), (4, "")),
                "section delete: B is gone, C moves up");
            yield return (NotesAre(s.A, (60, 1), (64, 5)) && NotesAre(s.B, (60, 1), (64, 5), (72, 8)),
                "section delete: B's content is removed (crossing clip cut), the rest moves earlier");
            yield return (LaneFollows(s.B.Automation.GetPoints(s.Lane), Ramp, (3, 3), (4.001, 8.001), (7, 11), (9, 13)),
                "section delete: automation closes the gap with each side's own values");
            yield return (e.History.Undo() && SectionsAre(e, (0, "A"), (4, "B"), (8, "")) && NotesAre(s.A, (60, 1), (62, 5), (64, 9)),
                "section delete: one undo restores it");
        }

        // Overlapping sections refuse with-content edits; others can still pass them intact.
        {
            var s = Build();
            using var e = s.E;
            e.Transport.SetSections(new[] { new ArrangementSection(0, 4, "A"), new ArrangementSection(3, 5, "B"), new ArrangementSection(8, 4, "C") });
            yield return (e.Transport.SectionOverlaps(0) && e.Transport.SectionOverlaps(1) && !e.Transport.SectionOverlaps(2), "section overlap: detected on both sides only");
            yield return (!e.Transport.MoveSection(1, 3) && !e.Transport.DuplicateSectionWithContent(1) && !e.Transport.DeleteSectionWithContent(0)
                && SectionsAre(e, (0, "A"), (3, "B"), (8, "C")) && NotesAre(s.A, (60, 1), (62, 5), (64, 9)),
                "section overlap: move / duplicate / delete with content are refused and change nothing");
            yield return (!e.Transport.MoveSection(2, 1), "section overlap: no drop inside an overlap");
            yield return (e.Transport.MoveSection(2, 0) && SectionsAre(e, (0, "C"), (4, "A"), (7, "B")) && NotesAre(s.A, (64, 1), (60, 5), (62, 9)),
                "section overlap: another section moves past the overlapping pair, which shifts intact");
        }

        // The playhead keeps its time; a take travels with its section.
        {
            string wav = Path.Combine(Path.GetTempPath(), "nota_smoke_sections_take.wav");
            WavWriter.WriteSine(wav, seconds: 1.0, freq: 330.0, sampleRate: 44100);
            var s = Build();
            using var e = s.E;
            var audio = e.Tracks.AddAudio();
            int take = audio.RestoreTake(wav, 1, 1, originBeat: 4.0, sourceOffsetFrames: 0, lengthFrames: 22050);
            e.RenderOffline(new float[64 * 2], 64, 48000);   // the first render sets the sample rate
            e.Transport.Seek(2.5);
            e.RenderOffline(new float[64 * 2], 64, sampleRate: null);   // the seek lands with the next block
            bool moved = e.Transport.MoveSection(1, 3);   // B after C: B now starts at 8
            e.RenderOffline(new float[64 * 2], 64, sampleRate: null);
            yield return (moved && Math.Abs(e.Transport.PositionBeats - 2.5) < Eps, "section move: the playhead does not move");
            yield return (take >= 0 && audio.TryGetTakeInfo(0, out var k) && Math.Abs(k.StartBeat - 8.0) < Eps,
                "section move: a take lane in the section travels with it");
        }

        // Take lanes in the ripple edits: duplicate copies a take that starts in the section
        // (later ones move on); delete drops one that starts in it (later ones move up).
        {
            string wav = Path.Combine(Path.GetTempPath(), "nota_smoke_sections_takes.wav");
            WavWriter.WriteSine(wav, seconds: 1.0, freq: 330.0, sampleRate: 44100);
            double[] Starts(Track t)
                => Enumerable.Range(0, t.TakeCount).Select(i => t.TryGetTakeInfo(i, out var k) ? k.StartBeat : -1).OrderBy(x => x).ToArray();
            {
                var s = Build();
                using var e = s.E;
                var audio = e.Tracks.AddAudio();
                audio.RestoreTake(wav, 1, 1, originBeat: 4.0, sourceOffsetFrames: 0, lengthFrames: 22050);
                audio.RestoreTake(wav, 2, 1, originBeat: 8.0, sourceOffsetFrames: 0, lengthFrames: 22050);
                var st = e.Transport.DuplicateSectionWithContent(1) ? Starts(audio) : Array.Empty<double>();
                yield return (st.Length == 3 && Math.Abs(st[0] - 4) < Eps && Math.Abs(st[1] - 8) < Eps && Math.Abs(st[2] - 12) < Eps,
                    $"section duplicate: a take in the section is copied under the copy, a later one moves on ({string.Join(", ", st)})");
            }
            {
                var s = Build();
                using var e = s.E;
                var audio = e.Tracks.AddAudio();
                audio.RestoreTake(wav, 1, 1, originBeat: 4.0, sourceOffsetFrames: 0, lengthFrames: 22050);
                audio.RestoreTake(wav, 2, 1, originBeat: 8.0, sourceOffsetFrames: 0, lengthFrames: 22050);
                var st = e.Transport.DeleteSectionWithContent(1) ? Starts(audio) : Array.Empty<double>();
                yield return (st.Length == 1 && Math.Abs(st[0] - 4) < Eps,
                    $"section delete: a take in the section goes with it, a later one moves up ({string.Join(", ", st)})");
                yield return (e.History.Undo() && audio.TakeCount == 2, "section delete: one undo brings the take back");
            }
        }

        // Save → reopen: the rearranged song is what the project file holds.
        {
            var s = Build();
            using var e = s.E;
            e.Transport.MoveSection(2, 1);
            string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-sections-" + Guid.NewGuid().ToString("N") + ".nota");
            var transport = new TransportState(120.0, 1.0, false, false);
            bool ok;
            try
            {
                ProjectService.Save(ProjectService.Capture(e.Project(), transport, new List<string>()), dir, e.Audio);
                using var back = new Nota.Engine.Engine();
                ProjectService.Apply(ProjectService.Load(dir), back.Project(), dir);
                var a = back.Tracks.At(0)!;
                var b = back.Tracks.At(1)!;
                int lane = b.Automation.Count > 0 ? 0 : -1;
                ok = SectionsAre(back, (0, "A"), (4, ""), (8, "B")) && NotesAre(a, (60, 1), (64, 5), (62, 9))
                     && NotesAre(b, (60, 1), (64, 5), (62, 9), (72, 12))
                     && lane == 0 && LaneFollows(b.Automation.GetPoints(lane), Ramp, (5, 9), (9, 5));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
            yield return (ok, "section move: the rearranged song survives save and reopen");
        }

        // MCP: the same edits, with the reason when refused.
        {
            var s = Build();
            using var e = s.E;
            var proj = new Nota.Mcp.Tools.ProjectTools(e.Tracks, e.Transport, e.History, new SyncDispatch(), new NoRefresh());
            var moved = proj.MoveSection(2, 1).GetAwaiter().GetResult();
            yield return (moved.Select(x => x.Name).SequenceEqual(new[] { "A", "Section 2", "B" }) && NotesAre(s.A, (60, 1), (64, 5), (62, 9)),
                "section MCP: move_section reorders with content and returns the new order");
            string? noop = null;
            try { proj.MoveSection(1, 1).GetAwaiter().GetResult(); } catch (Exception ex) { noop = ex.Message; }
            yield return (noop is not null && noop.Contains("already"), "section MCP: a move onto its own place is an error");
            var dup = proj.DuplicateSectionWithContent(0).GetAwaiter().GetResult();
            yield return (dup.Length == 4 && Math.Abs(dup[1].StartBeat - 4) < Eps && dup[1].Name == "A", "section MCP: duplicate_section_with_content");
            var del = proj.DeleteSectionWithContent(1).GetAwaiter().GetResult();
            yield return (del.Length == 3 && NotesAre(s.A, (60, 1), (64, 5), (62, 9)), "section MCP: delete_section_with_content");
            e.Transport.SetSections(new[] { new ArrangementSection(0, 4, "A"), new ArrangementSection(3, 5, "B") });
            string? overlap = null;
            try { proj.DeleteSectionWithContent(0).GetAwaiter().GetResult(); } catch (Exception ex) { overlap = ex.Message; }
            yield return (overlap is not null && overlap.Contains("overlaps"), "section MCP: an overlapping section is refused with the reason");
        }

        // Render: the moved sections sound where they land, and undo is exact (SC-002 / SC-003).
        foreach (var r in RenderChecks()) yield return r;
    }

    private static IEnumerable<(bool ok, string label)> RenderChecks()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);   // 4 beats = 2 s
        var t = e.Tracks.AddAudio();
        double[] freqs = { 220, 440, 880 };
        for (int i = 0; i < 3; i++)
        {
            string wav = Path.Combine(Path.GetTempPath(), $"nota_smoke_sections_{i}.wav");
            WavWriter.WriteSine(wav, seconds: 2.0, freq: freqs[i], sampleRate: 44100);
            t.Clips.AddAudio(wav, i * 4.0);
        }
        e.Transport.SetSections(new[] { new ArrangementSection(0, 4, ""), new ArrangementSection(4, 4, ""), new ArrangementSection(8, 4, "") });

        const int sr = 48000, per = sr * 2;   // frames per section
        float[] Render()
        {
            var all = new float[per * 3 * 2];
            var chunk = new float[1024 * 2];
            e.RenderOffline(new float[64 * 2], 64, sr);   // stopped: only sets the sample rate
            e.Transport.Seek(0);
            e.Transport.Play();
            for (int done = 0; done < per * 3; done += 1024)
            {
                int n = Math.Min(1024, per * 3 - done);
                e.RenderOffline(chunk, n, sampleRate: null);
                Array.Copy(chunk, 0, all, done * 2, n * 2);
            }
            e.Transport.Stop();
            return all;
        }
        // RMS of the difference between section `x` of one render and section `y` of another,
        // skipping a few ms at each edge (clip declicks).
        double Diff(float[] p, int x, float[] q, int y)
        {
            int skip = sr / 100;
            double sum = 0;
            int count = 0;
            for (int f = skip; f < per - skip; f++)
                for (int ch = 0; ch < 2; ch++)
                {
                    double d = p[(x * per + f) * 2 + ch] - q[(y * per + f) * 2 + ch];
                    sum += d * d;
                    count++;
                }
            return Math.Sqrt(sum / count);
        }

        var before = Render();
        bool moved = e.Transport.MoveSection(2, 1);   // A · C · B
        var after = Render();
        yield return (moved && Diff(after, 0, before, 0) < 1e-4 && Diff(after, 1, before, 2) < 1e-3 && Diff(after, 2, before, 1) < 1e-3,
            "section move render: each section sounds the same at its new place");
        e.History.Undo();
        var undone = Render();
        yield return (Diff(undone, 0, before, 0) < 1e-6 && Diff(undone, 1, before, 1) < 1e-6 && Diff(undone, 2, before, 2) < 1e-6,
            "section move render: undo renders exactly as before");
    }
}
