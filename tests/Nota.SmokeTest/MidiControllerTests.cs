// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// MIDI controllers in clips (specs/020): the sustain pedal, pitch wheel, channel pressure and
// any CC recorded with the notes, played back (with chase and an end-of-clip release), carried
// through clip edits, saved with the project. The instrument side is observed through the
// engine's last-delivered controller value, plus an audible check on Nota Keys' pedal.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using AutomationPoint = Nota.Engine.AutomationPoint;
using AutomationTarget = Nota.Engine.AutomationTarget;
using LoopRecordingMode = Nota.Engine.LoopRecordingMode;

namespace Nota.SmokeTest;

internal static class MidiControllerTests
{
    private const int Block = 512;

    private static float[] Render(Nota.Engine.Engine e, int blocks)
    {
        var all = new float[blocks * Block];
        var b = new float[Block * 2];
        for (int k = 0; k < blocks; k++)
        {
            e.RenderOffline(b, Block, 48000);
            for (int i = 0; i < Block; i++) all[k * Block + i] = (b[i * 2] + b[i * 2 + 1]) * 0.5f;
        }
        return all;
    }

    private const double Sr = 48000.0;
    private const double Spb = Sr * 60.0 / 120.0;   // frames per beat at 120 BPM
    private const int Chunk = 256;
    private const int Sustain = MidiController.Sustain, Mod = MidiController.ModWheel, Wheel = MidiController.PitchWheel;

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in SelfTest()) yield return r;
        foreach (var r in RoundTrip()) yield return r;
        foreach (var r in Recording()) yield return r;
        foreach (var r in Playback()) yield return r;
        foreach (var r in Chase()) yield return r;
        foreach (var r in EndRelease()) yield return r;
        foreach (var r in SplitCarry()) yield return r;
        foreach (var r in DuplicateTimeRamp()) yield return r;
        foreach (var r in OverdubFold()) yield return r;
        foreach (var r in PedalOnlyReplace()) yield return r;
        foreach (var r in Persistence()) yield return r;
        foreach (var r in LongTake()) yield return r;
        foreach (var r in SessionSlot()) yield return r;
        foreach (var r in Routed()) yield return r;
        foreach (var r in CountInPickup()) yield return r;
        foreach (var r in OldProject()) yield return r;
        foreach (var r in Automation()) yield return r;
        foreach (var r in AutomationRecord()) yield return r;
        foreach (var r in AutomationRecordPerInput()) yield return r;
        foreach (var r in AutomationRouted()) yield return r;
    }

    // Render `beats` of the engine's own clock (whatever it is doing: playing, counting in).
    private static void Beats(Nota.Engine.Engine e, double beats)
    {
        var b = new float[Chunk * 2];
        for (long f = 0, n = (long)Math.Round(beats * Spb); f < n; f += Chunk) e.RenderOffline(b, Chunk, Sr);
    }

    // An instrument track at 120 BPM, timed on an absolute clock from the last Play / Record.
    private sealed class Rig : IDisposable
    {
        public readonly Nota.Engine.Engine E = new();
        public readonly Track Track;
        private long _frames;

        public Rig(int kind = 0, bool? loopReplace = null)
        {
            E.Transport.SetBpm(120);
            E.Transport.SetMetronome(false);
            E.Transport.SetCountIn(0);
            Track = E.Tracks.AddInstrument();
            Track.Devices.SetInstrument(kind);
            if (loopReplace is { } rep) { E.Transport.SetLoop(true, 0.0, 4.0); E.Transport.SetLoopRecordingMode(rep ? LoopRecordingMode.Replace : LoopRecordingMode.Overdub); }
            E.Transport.Stop();
            E.Transport.Seek(0.0);
            E.RenderOffline(new float[Chunk * 2], Chunk, Sr);
        }

        public void Record() { Track.SetArmed(true); E.Recorder.Start(); _frames = 0; }
        public void Play(double from = 0.0) { E.Transport.Seek(from); E.Transport.Play(); _frames = (long)Math.Round(from * Spb); }
        public void Stop() { E.Poll(); E.Recorder.Stop(); E.Poll(); }

        // Render up to an absolute beat.
        public void To(double beat)
        {
            var b = new float[Chunk * 2];
            long target = (long)Math.Round(beat * Spb);
            while (_frames < target) { E.RenderOffline(b, Chunk, Sr); _frames += Chunk; }
        }

        public void Ctl(int ctl, float v, double at) { To(at); E.Midi.SendController(Track, ctl, v); }
        public void Note(int pitch, double at, double len = 0.25) { To(at); E.Midi.NoteOn(Track, pitch, 0.8f); To(at + len); E.Midi.NoteOff(Track, pitch); }
        public float Got(int ctl) => E.Midi.GetDeliveredController(Track.Id, ctl);

        // The take: (clip start, clip index) of the first MIDI clip on the track.
        public (double Start, int Index) Take()
        {
            E.Poll();
            return Track.Clips.TryGetSnapshot(0, out var ci) ? (ci.StartBeat, 0) : (0, -1);
        }
        // The value of `ctl` at an absolute beat in the take, read back through the ABI.
        public float At(int ctl, double beat)
        {
            var (start, c) = Take();
            return c < 0 ? float.NaN : ValueAt(Track.Clips.GetMidiController(c, ctl), ctl, beat - start);
        }

        public void Dispose() => E.Dispose();
    }

    // Mirrors the engine's curve read (switch: last point at or before; else linear, no shaping).
    private static float ValueAt(AutomationPoint[] p, int ctl, double beat)
    {
        if (p.Length == 0) return 0f;
        if (beat <= p[0].Beat) return p[0].Value;
        if (beat >= p[^1].Beat) return p[^1].Value;
        int i = 1; while (p[i].Beat < beat) i++;
        if (MidiController.IsSwitch(ctl)) return p[i - 1].Value;
        double t = (beat - p[i - 1].Beat) / (p[i].Beat - p[i - 1].Beat);
        return (float)(p[i - 1].Value + (p[i].Value - p[i - 1].Value) * t);
    }

    private static bool Near(float a, float b, float tol = 0.02f) => Math.Abs(a - b) <= tol;

    private static IEnumerable<(bool, string)> DuplicateTimeRamp()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        int clip = t.Clips.AddMidi(0, 12);
        t.Clips.SetMidiController(clip, 11, [new AutomationPoint(0, 0), new AutomationPoint(8, 1)]);
        e.Tracks.InsertTime(6, 4, duplicate: true);
        float Read(double beat)
        {
            if (!e.Tracks.TryGetSnapshot(0, out var info)) return float.NaN;
            for (int i = 0; i < info.ClipCount; i++)
                if (t.Clips.TryGetSnapshot(i, out var c) && beat >= c.StartBeat && beat < c.StartBeat + c.LengthBeats)
                    return ValueAt(t.Clips.GetMidiController(i, 11), 11, beat - c.StartBeat);
            return float.NaN;
        }
        float a = Read(3), b = Read(8), c = Read(11);
        yield return (Near(a, 0.375f, 0.001f) && Near(b, 0.5f, 0.001f) && Near(c, 0.875f, 0.001f),
            $"#1072 Duplicate Time preserves CC ramp ({a:F3}, {b:F3}, {c:F3})");
        bool roundTrip = e.History.Undo() && e.History.Redo();
        yield return (roundTrip && Near(Read(3), a, 0.001f) && Near(Read(8), b, 0.001f) && Near(Read(11), c, 0.001f),
            "#1072 Duplicate Time undo/redo preserves the CC ramp");
    }
    private static string Pts(AutomationPoint[] p) => string.Join(" ", p.Select(x => $"{x.Beat:F2}:{x.Value:F2}"));

    private static IEnumerable<(bool, string)> SelfTest()
    {
        using var e = new Nota.Engine.Engine();
        int st = e.Midi.RunControllerSelfTest();
        yield return (st == 0, $"controller curves: value at a beat, slices, playback wire, recording fold (self-test {st})");
    }

    // Set / get / list / remove, reserved controllers refused, undo restores.
    private static IEnumerable<(bool, string)> RoundTrip()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        int c = t.Clips.AddMidi(0, 4);
        t.Clips.SetMidiController(c, Sustain, [new AutomationPoint(3, 0f), new AutomationPoint(1, 1f)]);
        t.Clips.SetMidiController(c, Mod, [new AutomationPoint(0, 0f), new AutomationPoint(2, 0.5f), new AutomationPoint(2, 1f)]);
        var list = t.Clips.GetMidiControllers(c);
        var sus = t.Clips.GetMidiController(c, Sustain);
        var mod = t.Clips.GetMidiController(c, Mod);
        yield return (list.SequenceEqual([Mod, Sustain]) && sus.Length == 2 && sus[0].Beat == 1 && sus[0].Value == 1f
                      && mod.Length == 2 && mod[1].Value == 1f,
            $"clip controllers round-trip: sorted by beat, the last point per beat kept, listed ascending ({Pts(sus)} | {Pts(mod)})");

        bool refused = true;
        foreach (int r in new[] { 6, 38, 98, 121, 130 })
            try { t.Clips.SetMidiController(c, r, [new AutomationPoint(0, 1f)]); refused = false; } catch { }
        yield return (refused && t.Clips.GetMidiControllers(c).Length == 2, "data entry, NRPN, channel mode and unknown controllers are refused");

        t.Clips.SetMidiController(c, Mod, []);
        bool removed = t.Clips.GetMidiControllers(c).SequenceEqual([Sustain]);
        e.History.Undo();
        yield return (removed && t.Clips.GetMidiController(c, Mod).Length == 2, "an empty set removes the curve; undo brings it back");
    }

    // Recording: the pedal, a wheel ramp and the mod wheel land in the take, thinned.
    private static IEnumerable<(bool, string)> Recording()
    {
        using (var r = new Rig())
        {
            r.Record();
            r.Ctl(Sustain, 1f, 0.5);
            r.Note(60, 0.6, 0.3);
            for (int k = 0; k <= 40; k++)   // the wheel −1 → +1 over beats 1–3; the mod wheel up at 1.5, the pedal up at 2
            {
                r.Ctl(Wheel, -1f + k / 20f, 1.0 + k * 0.05);
                if (k == 10) r.E.Midi.SendController(r.Track, Mod, 0.6f);
                if (k == 20) r.E.Midi.SendController(r.Track, Sustain, 0f);
            }
            r.To(4.0);
            r.Stop();
            var (start, c) = r.Take();
            var sus = c >= 0 ? r.Track.Clips.GetMidiController(c, Sustain) : [];
            var wh = c >= 0 ? r.Track.Clips.GetMidiController(c, Wheel) : [];
            yield return (sus.Length == 2 && Near(r.At(Sustain, 1.0), 1f) && Near(r.At(Sustain, 3.0), 0f)
                          && Math.Abs(start + sus[0].Beat - 0.5) < 0.02 && Math.Abs(start + sus[1].Beat - 2.0) < 0.02,
                $"the sustain pedal is recorded where it was pressed and released ({Pts(sus)}, clip at {start:F2})");
            yield return (Near(r.At(Wheel, 1.0), -1f, 0.05f) && Near(r.At(Wheel, 2.0), 0f, 0.06f) && Near(r.At(Wheel, 3.2), 1f, 0.05f) && wh.Length <= 20,
                $"a pitch-wheel ramp is recorded and thinned to its shape (41 moves → {wh.Length} points, {r.At(Wheel, 1.0):F2}/{r.At(Wheel, 2.0):F2}/{r.At(Wheel, 3.2):F2}: {Pts(wh)})");
            yield return (float.IsNaN(r.At(Mod, 1.2)) is false && r.Track.Clips.GetMidiController(c, Mod).Length == 1 && Near(r.At(Mod, 2.0), 0.6f)
                          && Math.Abs(start + r.Track.Clips.GetMidiController(c, Mod)[0].Beat - 1.5) < 0.02,
                $"the mod wheel is recorded where it moved ({Pts(r.Track.Clips.GetMidiController(c, Mod))})");
        }

        // A pedal already down when Record is pressed is in the take from its start.
        using (var r = new Rig())
        {
            r.E.Midi.SendController(r.Track, Sustain, 1f);
            r.E.RenderOffline(new float[Chunk * 2], Chunk, Sr);
            r.Record();
            r.Note(60, 0.5);
            r.Ctl(Sustain, 0f, 1.5);
            r.To(2.0);
            r.Stop();
            yield return (Near(r.At(Sustain, 0.6), 1f) && Near(r.At(Sustain, 1.8), 0f),
                $"a pedal held when recording starts is recorded from the take's start ({r.At(Sustain, 0.6):F2}/{r.At(Sustain, 1.8):F2})");
        }

            // Disarming the track ends the take: the mod wheel's moving last stretch is still in it.
        using (var r = new Rig())
        {
            r.Record();
            r.Note(60, 0.2);
            for (int k = 0; k <= 20; k++) r.Ctl(Mod, k / 20f, 1.0 + k * 0.1);   // 0 → 1 over beats 1–3
            r.To(3.2);
            r.Track.SetArmed(false);
            r.E.Poll();
            var mod = r.Track.Clips.GetMidiController(0, Mod);
            yield return (mod.Length >= 2 && Near(mod[^1].Value, 1f, 0.03f),
                $"disarming the record track keeps the controllers up to its last move ({Pts(mod)})");
        }

        // Polyphonic aftertouch (an ordinary keyboard) lands in the note's own pressure.
        using (var r = new Rig())
        {
            r.Record();
            r.To(0.5);
            r.E.Midi.NoteOn(r.Track, 57, 0.8f);
            for (int k = 1; k <= 10; k++) { r.To(0.5 + k * 0.05); r.E.Midi.SendExpression(r.Track, 57, ExpressionDimension.Pressure, 0.9f); }
            r.To(1.5);
            r.E.Midi.NoteOff(r.Track, 57);
            r.To(2.0);
            r.Stop();
            var n = r.Track.Clips.GetNotes(0).FirstOrDefault(x => x.Pitch == 57);
            var curve = n.ExpressionId > 0 ? r.E.Midi.GetNoteExpression(n.ExpressionId) : [];
            yield return (curve.Any(p => p.Dimension == (int)ExpressionDimension.Pressure && Math.Abs(p.Value - 0.9f) < 0.01f),
                "polyphonic aftertouch is recorded as the note's pressure");
        }
    }

    // A clip's curves reach the instrument: a step for the pedal, a ramp for the mod wheel.
    private static Rig ClipRig()
    {
        var r = new Rig();
        int c = r.Track.Clips.AddMidi(0, 8);
        r.Track.Clips.SetNotes(c, [new MidiNote(60, 0, 8, 0.8f)]);
        r.Track.Clips.SetMidiController(c, Sustain, [new AutomationPoint(1, 1f), new AutomationPoint(3, 0f)]);
        r.Track.Clips.SetMidiController(c, Mod, [new AutomationPoint(0, 0f), new AutomationPoint(2, 1f)]);
        return r;
    }

    private static IEnumerable<(bool, string)> Playback()
    {
        using var r = ClipRig();
        r.Play();
        r.To(0.5);
        float s0 = r.Got(Sustain), m0 = r.Got(Mod);
        r.To(1.5);
        float s1 = r.Got(Sustain), m1 = r.Got(Mod);
        r.To(3.5);
        float s2 = r.Got(Sustain), m2 = r.Got(Mod);
        yield return (Near(s0, 1f) is false && Near(s1, 1f) && Near(s2, 0f),
            $"clip playback presses and releases the pedal at its beats ({s0:F2} → {s1:F2} → {s2:F2})");
        yield return (Near(m0, 0.25f, 0.04f) && Near(m1, 0.75f, 0.04f) && Near(m2, 1f),
            $"clip playback moves the mod wheel along its curve ({m0:F2} → {m1:F2} → {m2:F2})");
    }

    private static IEnumerable<(bool, string)> Chase()
    {
        using var r = ClipRig();
        r.Play(2.5);
        r.To(2.5 + 0.02);
        yield return (Near(r.Got(Sustain), 1f) && Near(r.Got(Mod), 1f),
            $"starting playback mid-clip first sets each controller to its value there (pedal {r.Got(Sustain):F2}, mod {r.Got(Mod):F2})");
    }

    private static IEnumerable<(bool, string)> EndRelease()
    {
        using (var r = new Rig())
        {
            int c = r.Track.Clips.AddMidi(0, 2);
            r.Track.Clips.SetNotes(c, [new MidiNote(60, 0, 2, 0.8f)]);
            r.Track.Clips.SetMidiController(c, Sustain, [new AutomationPoint(0, 1f)]);
            r.Track.Clips.SetMidiController(c, Wheel, [new AutomationPoint(0, 0.5f)]);
            r.Play();
            r.To(1.0);
            float inside = r.Got(Sustain), wIn = r.Got(Wheel);
            r.To(2.5);
            yield return (Near(inside, 1f) && Near(wIn, 0.5f) && Near(r.Got(Sustain), 0f) && Near(r.Got(Wheel), 0f),
                $"at a clip's end its pedal is released and the wheel centred ({inside:F2}/{wIn:F2} → {r.Got(Sustain):F2}/{r.Got(Wheel):F2})");
        }
        using (var r = ClipRig())
        {
            r.Play();
            r.To(2.0);
            float held = r.Got(Sustain);
            r.E.Transport.Stop();
            r.E.RenderOffline(new float[Chunk * 2], Chunk, Sr);
            r.E.RenderOffline(new float[Chunk * 2], Chunk, Sr);
            yield return (Near(held, 1f) && Near(r.Got(Sustain), 0f),
                $"stopping the transport releases a pedal the clip held ({held:F2} → {r.Got(Sustain):F2})");
        }
    }

    // Splitting a clip keeps each half sounding the same: the right half starts with the pedal down.
    private static IEnumerable<(bool, string)> SplitCarry()
    {
        using var r = ClipRig();
        int right = r.Track.Clips.Split(0, 2.0);
        var left = r.Track.Clips.GetMidiController(0, Sustain);
        var rgt = right >= 0 ? r.Track.Clips.GetMidiController(right, Sustain) : [];
        var rmod = right >= 0 ? r.Track.Clips.GetMidiController(right, Mod) : [];
        yield return (right >= 0 && Near(ValueAt(left, Sustain, 1.5), 1f) && Near(ValueAt(rgt, Sustain, 0.0), 1f)
                      && Near(ValueAt(rgt, Sustain, 1.5), 0f) && Near(ValueAt(rmod, Mod, 0.0), 1f),
            $"a split carries the controllers: each half keeps its part ({Pts(left)} | {Pts(rgt)} | mod {Pts(rmod)})");
    }

    // Overdub: a later pass replaces the mod wheel only where it moved it.
    private static IEnumerable<(bool, string)> OverdubFold()
    {
        using var r = new Rig(loopReplace: false);
        r.Record();
        r.Note(60, 0.1);
        r.Ctl(Mod, 0.3f, 0.2);
        r.Ctl(Mod, 0.3f, 3.6);
        r.Ctl(Mod, 0.9f, 4.0 + 2.0);     // pass 1: from beat 2 of the loop on
        r.Ctl(Mod, 0.9f, 4.0 + 3.0);
        r.To(8.2);
        r.Stop();
        var (_, c) = r.Take();
        var mod = c >= 0 ? r.Track.Clips.GetMidiController(c, Mod) : [];
        yield return (Near(r.At(Mod, 1.0), 0.3f) && Near(r.At(Mod, 3.0), 0.9f) && r.Track.Clips.GetNotes(0).Length == 1,
            $"loop overdub: a pass replaces a controller only over the range it moved it ({Pts(mod)})");
    }

    // Replace: a pass with only the pedal re-records the pedal there and keeps the notes.
    private static IEnumerable<(bool, string)> PedalOnlyReplace()
    {
        using var r = new Rig(loopReplace: true);
        r.Record();
        foreach (var at in new[] { 0.1, 1.1, 2.1, 3.1 }) r.Note(60, at);
        r.Ctl(Sustain, 1f, 0.5);
        r.Ctl(Sustain, 0f, 3.5);
        r.Ctl(Sustain, 1f, 4.0 + 2.0);   // pass 1: no notes, a shorter pedal
        r.Ctl(Sustain, 0f, 4.0 + 3.0);
        r.To(8.2);
        r.Stop();
        int notes = r.Track.Clips.GetNotes(0).Length;
        yield return (notes == 4 && Near(r.At(Sustain, 1.0), 1f) && Near(r.At(Sustain, 2.5), 1f) && Near(r.At(Sustain, 3.2), 0f),
            $"loop replace: a pedal-only pass keeps the notes and re-records the pedal where it was pressed (notes {notes}, " +
            $"{r.At(Sustain, 1.0):F0}/{r.At(Sustain, 2.5):F0}/{r.At(Sustain, 3.2):F0})");
    }

    // SC-005: two minutes of continuous wheel and mod-wheel movement over a played part stay a
    // compact take (the project grows by well under 100 KB) and cost the render no more than a
    // little over the same take without them. The UI's ~30 Hz poll folds the take as it grows.
    private static IEnumerable<(bool, string)> LongTake()
    {
        (double meanUs, double maxUs, long projBytes, int points) Take(bool moveControllers)
        {
            using var r = new Rig();
            r.Record();
            var b = new float[Chunk * 2];
            var sw = new System.Diagnostics.Stopwatch();
            double total = 0, worst = 0; long blocks = 0;
            const double Beats = 240.0;   // 2 minutes at 120 BPM
            long frames = 0, end = (long)(Beats * Spb);
            int k = 0;
            while (frames < end)
            {
                double beat = frames / Spb;
                if (k % 24 == 0) { int p = 48 + (k / 24) % 24; r.E.Midi.NoteOn(r.Track, p, 0.8f); }
                if (k % 24 == 12) { int p = 48 + (k / 24) % 24; r.E.Midi.NoteOff(r.Track, p); }
                if (moveControllers)
                {
                    r.E.Midi.SendController(r.Track, Wheel, (float)Math.Sin(beat * 1.3));
                    r.E.Midi.SendController(r.Track, Mod, (float)(0.5 + 0.5 * Math.Sin(beat * 0.37)));
                }
                sw.Restart();
                r.E.RenderOffline(b, Chunk, Sr);
                double us = sw.Elapsed.TotalMilliseconds * 1000.0;
                total += us; worst = Math.Max(worst, us); blocks++;
                frames += Chunk; k++;
                if (k % 6 == 0) r.E.Poll();   // ~30 Hz, as the UI polls
            }
            r.Stop();
            int pts = 0;
            foreach (int ctl in r.Track.Clips.GetMidiControllers(0)) pts += r.Track.Clips.GetMidiController(0, ctl).Length;
            string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-ctl-long-" + Guid.NewGuid().ToString("N") + ".nota");
            try
            {
                ProjectService.Save(ProjectService.Capture(r.E.Project(), new TransportState(120.0, 1.0, false, false), new List<string>()), dir, r.E.Audio);
                long bytes = new FileInfo(Path.Combine(dir, ProjectService.ManifestName)).Length;
                return (total / blocks, worst, bytes, pts);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        var plain = Take(false);
        var moved = Take(true);
        long grow = moved.projBytes - plain.projBytes;
        yield return (grow < 100 * 1024 && moved.points > 10,
            $"a 2-minute take with the wheels moving all through stays compact ({moved.points} points, project +{grow / 1024.0:F1} KB)");
        double blockUs = Chunk / Sr * 1e6;
        yield return TimingBudget.Check(true, moved.meanUs < plain.meanUs * 1.25 + 5 && moved.maxUs < blockUs,
            $"…and costs the render about the same (mean {plain.meanUs:F1} → {moved.meanUs:F1} µs, worst {moved.maxUs:F0} µs of a {blockUs:F0} µs block)");
    }

    // A Session slot take: the controllers land loop-local — the moving mod wheel's last stretch
    // included (T062: a slot take ends without a record stop) — and the slot plays them back on
    // every pass.
    private static IEnumerable<(bool, string)> SessionSlot()
    {
        using var r = new Rig();
        var e = r.E;
        e.Session.SetLaunchQuantization(0.0);
        r.Track.SetArmed(true);
        e.Transport.Seek(0);
        Beats(e, 0.01);
        e.Recorder.RecordSlot(r.Track, 0);
        Beats(e, 0.25);
        // Ordinary live input, as a slot take records it (track-addressed input plays only its track).
        e.Midi.SendController(Sustain, 1f);
        for (int k = 0; k <= 30; k++) { e.Midi.SendController(Mod, k / 30f); Beats(e, 0.1); }   // 0 → 1 over 3 beats
        e.Midi.SendController(Sustain, 0f);
        Beats(e, 0.5);
        e.Poll();
        e.Recorder.StopSessionRecording();
        e.Poll();
        var sus = e.Session.GetController(r.Track, 0, Sustain);
        var mod = e.Session.GetController(r.Track, 0, Mod);
        double len = e.Session.GetSlotLength(r.Track, 0);
        yield return (sus.Length == 2 && sus[0].Beat >= 0 && sus[^1].Beat < len && Near(ValueAt(sus, Sustain, 1.0), 1f) && Near(ValueAt(sus, Sustain, 3.8), 0f),
            $"a Session slot take records the pedal loop-local ({Pts(sus)}, slot {len:F0} beats)");
        yield return (mod.Length >= 2 && Near(mod[^1].Value, 1f, 0.04f) && mod[^1].Beat > 2.9,
            $"…and the moving mod wheel to its last move, when the slot take ends ({Pts(mod)})");

        // Play the slot: the pedal is down at beat 1 of each pass, up by 3.8.
        e.Session.StopAll();
        Beats(e, 0.1);
        e.Session.LaunchSlot(r.Track, 0);
        Beats(e, 1.0);
        float p1 = r.Got(Sustain);
        Beats(e, 2.8);
        float p1up = r.Got(Sustain);
        Beats(e, 0.2 + 1.0);              // into the second pass, beat 1
        float p2 = r.Got(Sustain);
        yield return (Near(p1, 1f) && Near(p1up, 0f) && Near(p2, 1f),
            $"the slot plays its pedal back on every pass ({p1:F0} → {p1up:F0} → {p2:F0})");
        e.Session.StopAll();
    }

    // Recording a track fed through "MIDI In" prints the source clip's controllers into the take.
    private static IEnumerable<(bool, string)> Routed()
    {
        using var r = new Rig();
        var e = r.E;
        var src = e.Tracks.AddInstrument();
        src.Devices.SetInstrument(0);
        int c = src.Clips.AddMidi(0, 4);
        src.Clips.SetNotes(c, [new MidiNote(60, 0, 4, 0.8f)]);
        src.Clips.SetMidiController(c, Mod, [new AutomationPoint(0, 0f), new AutomationPoint(2, 1f)]);
        r.Track.SetMidiSource(src.Id);
        r.Record();
        r.To(3.0);
        r.Stop();
        yield return (Near(r.At(Mod, 1.0), 0.5f, 0.05f) && Near(r.At(Mod, 2.5), 1f, 0.03f),
            $"recording a routed track prints its source's controllers into the take ({r.At(Mod, 1.0):F2} / {r.At(Mod, 2.5):F2})");
    }

    // A pedal pressed on the count-in lands before the record start, and the take's clip opens there.
    private static IEnumerable<(bool, string)> CountInPickup()
    {
        using var r = new Rig();
        var e = r.E;
        e.Transport.Seek(16.0);
        Beats(e, 0.01);
        e.Transport.SetCountIn(1);
        r.Track.SetArmed(true);
        e.Recorder.Start();             // 1 bar of count-in, then the take from beat 16
        Beats(e, 3.25);
        e.Midi.SendController(r.Track, Sustain, 1f);
        Beats(e, 1.0);
        e.Midi.NoteOn(r.Track, 60, 0.8f);
        Beats(e, 0.5);
        e.Midi.NoteOff(r.Track, 60);
        e.Midi.SendController(r.Track, Sustain, 0f);
        Beats(e, 0.5);
        e.Poll();
        e.Recorder.Stop();
        e.Poll();
        r.Track.Clips.TryGetSnapshot(0, out var ci);
        var sus = r.Track.Clips.GetMidiController(0, Sustain);
        double at = sus.Length > 0 ? ci.StartBeat + sus[0].Beat : -1;
        yield return (sus.Length == 2 && Math.Abs(at - 15.25) < 0.03 && Math.Abs(ci.StartBeat - 15.25) < 0.03,
            $"a pedal pressed on the count-in is recorded there and the clip starts with it (pedal {at:F2}, clip {ci.StartBeat:F2})");
        e.Transport.Stop();
    }

    // A project saved before controllers existed (format v21) loads as it was: nothing added.
    private static IEnumerable<(bool, string)> OldProject()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-ctl-v21-" + Guid.NewGuid().ToString("N") + ".nota");
        try
        {
            using (var src = new Nota.Engine.Engine())
            {
                var t = src.Tracks.AddInstrument();
                int c = t.Clips.AddMidi(0, 4);
                t.Clips.SetNotes(c, [new MidiNote(60, 0, 1, 0.8f)]);
                ProjectService.Save(ProjectService.Capture(src.Project(), new TransportState(120.0, 1.0, false, false), new List<string>()), dir, src.Audio);
            }
            string manifest = Path.Combine(dir, ProjectService.ManifestName);
            var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(manifest))!.AsObject();
            root["formatVersion"] = 21;
            File.WriteAllText(manifest, root.ToJsonString());
            using var dst = new Nota.Engine.Engine();
            var warn = ProjectService.Apply(ProjectService.Load(dir), dst.Project(), dir);
            var dt = dst.Tracks.TryGetSnapshot(0, out var ti) ? dst.Tracks.FindById(ti.Id) : null;
            yield return (dt is not null && warn.Count == 0 && dt.Clips.GetNotes(0).Length == 1 && dt.Clips.GetMidiControllers(0).Length == 0,
                $"a format-v21 project loads unchanged, with no controllers (warnings {warn.Count})");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // Saved with the project; a project without them loads with none.
    private static IEnumerable<(bool, string)> Persistence()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-ctl-" + Guid.NewGuid().ToString("N") + ".nota");
        var transport = new TransportState(120.0, 1.0, false, false);
        try
        {
            using var src = new Nota.Engine.Engine();
            var t = src.Tracks.AddInstrument();
            int c = t.Clips.AddMidi(0, 4);
            t.Clips.SetMidiController(c, Sustain, [new AutomationPoint(1, 1f), new AutomationPoint(3, 0f)]);
            t.Clips.SetMidiController(c, Wheel, [new AutomationPoint(0, -0.5f), new AutomationPoint(2, 0.5f, 0.3f)]);
            _ = t.Clips.AddMidi(8, 4);
            ProjectService.Save(ProjectService.Capture(src.Project(), transport, new List<string>()), dir, src.Audio);

            using var dst = new Nota.Engine.Engine();
            var warn = ProjectService.Apply(ProjectService.Load(dir), dst.Project(), dir);
            var dt = dst.Tracks.TryGetSnapshot(0, out var ti) ? dst.Tracks.FindById(ti.Id) : null;
            var wh = dt is not null ? dt.Clips.GetMidiController(0, Wheel) : [];
            yield return (dt is not null && dt.Clips.GetMidiControllers(0).SequenceEqual([Sustain, Wheel])
                          && dt.Clips.GetMidiController(0, Sustain).Length == 2 && wh.Length == 2 && wh[0].Value == -0.5f && wh[1].Curve == 0.3f
                          && dt.Clips.GetMidiControllers(1).Length == 0,
                $"clip controllers are saved with the project and load back; a clip without them stays without ({Pts(wh)}, warnings {warn.Count})");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
    // CC automation (US3, FR-014/015/017): a track lane on a controller drives the instrument across
    // clips, overrides the clips' own data where it has points, is refused off instrument tracks and
    // for reserved controllers, and is saved with the project.
    private static IEnumerable<(bool, string)> Automation()
    {
        const AutomationTarget Ctl = AutomationTarget.MidiController;
        using (var r = new Rig())
        {
            int c0 = r.Track.Clips.AddMidi(0, 2), c1 = r.Track.Clips.AddMidi(2, 2);
            r.Track.Clips.SetNotes(c0, [new MidiNote(60, 0, 2, 0.8f)]);
            r.Track.Clips.SetNotes(c1, [new MidiNote(62, 0, 2, 0.8f)]);
            r.Track.Clips.SetMidiController(c0, Mod, [new AutomationPoint(0, 0.2f)]);   // the clip's own CC1
            int lane = r.Track.Automation.Add(Ctl, -1, Mod);
            int again = r.Track.Automation.Add(Ctl, -1, Mod);
            r.Track.Automation.SetPoints(lane, [new AutomationPoint(0, 0f), new AutomationPoint(4, 1f)]);
            var info = lane >= 0 && r.Track.Automation.TryGetInfo(lane, out var li) ? li : default;
            yield return (lane >= 0 && again == lane && info.Target == Ctl && info.DeviceIndex == -1 && info.ParameterIndex == Mod,
                $"a MIDI controller lane on an instrument track: one per controller, param index = the controller (lane {lane}/{again})");

            r.Play();
            r.To(1.0);
            float a = r.Got(Mod);
            r.To(3.0);
            float b = r.Got(Mod);
            yield return (Near(a, 0.25f, 0.03f) && Near(b, 0.75f, 0.03f),
                $"the lane drives the instrument's mod wheel across both clips; the clip's own 0.20 is not played ({a:F2} → {b:F2})");
            r.E.Transport.Stop();
            r.To(3.2);

            // A steady lane reaches an instrument swapped in while playing (PR #1235 review).
            r.Track.Automation.SetPoints(lane, [new AutomationPoint(0, 0.6f)]);
            r.Play();
            r.To(1.0);
            r.Track.Devices.SetInstrument(1);
            r.To(1.5);
            float swapped = r.Got(Mod);
            r.E.Transport.Stop();
            r.Track.Devices.SetInstrument(0);
            r.To(1.7);
            yield return (Near(swapped, 0.6f, 0.01f),
                $"an instrument swapped in while playing gets the lane's held value ({swapped:F2})");

            // A newer value from a routed source isn't overwritten by the steady local lane (PR #1235 review).
            var src = r.E.Tracks.AddInstrument();
            src.Devices.SetInstrument(0);
            int sc = src.Clips.AddMidi(0, 4);
            src.Clips.SetNotes(sc, [new MidiNote(60, 0, 4, 0.8f)]);
            src.Clips.SetMidiController(sc, Mod, [new AutomationPoint(0, 0f), new AutomationPoint(1, 0.9f)]);
            r.Track.SetMidiSource(src.Id);
            r.Play();
            r.To(1.5);
            float routed = r.Got(Mod);
            r.To(2.0);
            float held = r.Got(Mod);
            r.E.Transport.Stop();
            r.Track.SetMidiSource(-1);
            r.To(2.2);
            yield return (Near(routed, 0.9f, 0.01f) && Near(held, 0.9f, 0.01f),
                $"a steady lane doesn't overwrite a newer controller value from a routed source ({routed:F2}, {held:F2})");

            r.Track.Automation.SetPoints(lane, []);
            r.Play();
            r.To(1.0);
            float clipOnly = r.Got(Mod);
            yield return (Near(clipOnly, 0.2f, 0.01f),
                $"a lane without points leaves the clip's controller data playing ({clipOnly:F2})");
        }
        using (var e = new Nota.Engine.Engine())
        {
            var audio = e.Tracks.AddAudio(); var inst = e.Tracks.AddInstrument();
            int onAudio = audio.Automation.Add(Ctl, -1, Mod);
            int onMaster = e.MasterTrack.Automation.Add(Ctl, -1, Mod);
            int reserved = inst.Automation.Add(Ctl, -1, 121), nrpn = inst.Automation.Add(Ctl, -1, 99);
            int wheel = inst.Automation.Add(Ctl, -1, Wheel);
            yield return (onAudio < 0 && onMaster < 0 && reserved < 0 && nrpn < 0 && wheel >= 0,
                $"a controller lane is refused on an audio track, the master and for reserved controllers; the wheel is fine ({onAudio} {onMaster} {reserved} {nrpn} {wheel})");
        }
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-ctl-auto-" + Guid.NewGuid().ToString("N") + ".nota");
        try
        {
            using var src = new Nota.Engine.Engine();
            var t = src.Tracks.AddInstrument();
            int l = t.Automation.Add(Ctl, -1, 74);
            t.Automation.SetPoints(l, [new AutomationPoint(1, 0.1f), new AutomationPoint(5, 0.9f, 0.4f)]);
            ProjectService.Save(ProjectService.Capture(src.Project(), new TransportState(120.0, 1.0, false, false), new List<string>()), dir, src.Audio);
            using var dst = new Nota.Engine.Engine();
            var warn = ProjectService.Apply(ProjectService.Load(dir), dst.Project(), dir);
            var dt = dst.Tracks.TryGetSnapshot(0, out var ti) ? dst.Tracks.FindById(ti.Id) : null;
            var li = dt is not null && dt.Automation.Count == 1 && dt.Automation.TryGetInfo(0, out var info2) ? info2 : default;
            var pts = dt is not null && li.PointCount == 2 ? dt.Automation.GetPoints(0) : [];
            yield return (li.Target == Ctl && li.ParameterIndex == 74 && pts.Length == 2 && pts[1].Value == 0.9f && pts[1].Curve == 0.4f && warn.Count == 0,
                $"a controller lane is saved with the project and loads back ({li.Target} {li.ParameterIndex}, {Pts(pts)}, warnings {warn.Count})");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    // Recording a controller lane (FR-016): with automation record on, the hardware's moves write the
    // armed track's lane (latched until stop), and the take leaves that controller out of the clip.
    private static IEnumerable<(bool, string)> AutomationRecord()
    {
        using var r = new Rig();
        int lane = r.Track.Automation.Add(AutomationTarget.MidiController, -1, Mod);
        r.E.Automation.IsRecording = true;
        r.Record();
        r.Ctl(Mod, 0.3f, 0.5);
        r.Note(60, 0.6, 0.3);
        r.E.Poll();
        r.Ctl(Sustain, 1f, 1.0);
        r.To(1.25); r.E.Poll();
        r.Ctl(Mod, 0.8f, 1.5);
        r.To(1.75); r.E.Poll();
        r.Ctl(Sustain, 0f, 2.0);
        r.To(2.5); r.E.Poll();
        r.Stop();
        r.E.Automation.IsRecording = false;

        var pts = lane >= 0 ? r.Track.Automation.GetPoints(lane) : [];
        bool low = pts.Any(p => Near(p.Value, 0.3f, 0.01f)), high = pts.Any(p => Near(p.Value, 0.8f, 0.01f));
        bool ordered = pts.Length >= 2 && pts.First(p => Near(p.Value, 0.8f, 0.01f)).Beat > pts.First(p => Near(p.Value, 0.3f, 0.01f)).Beat;
        yield return (low && high && ordered, $"moving the mod wheel while recording writes the track's mod wheel lane ({Pts(pts)})");

        var (_, c) = r.Take();
        var inClip = c >= 0 ? r.Track.Clips.GetMidiControllers(c) : [];
        yield return (c >= 0 && !inClip.Contains(Mod) && inClip.Contains(Sustain),
            $"the take keeps the pedal but not the mod wheel, which the lane holds (clip controllers: {string.Join(",", inClip)})");
    }

    // A wheel moved on one keyboard writes the lane only of the armed track that listens to it, and
    // with the value that keyboard sent (PR #1235 review).
    private static IEnumerable<(bool, string)> AutomationRecordPerInput()
    {
        using var r = new Rig();
        var q = r.E.Tracks.AddInstrument();
        q.Devices.SetInstrument(0);
        q.SetMidiInputSource(1, 0); // q: source 1 only; r.Track: every input
        int lp = r.Track.Automation.Add(AutomationTarget.MidiController, -1, Mod);
        int lq = q.Automation.Add(AutomationTarget.MidiController, -1, Mod);
        q.SetArmed(true);
        r.E.Automation.IsRecording = true;
        r.Record();
        r.To(0.5);
        r.E.Midi.PushTestMessage(0, 0xB0, 0, Mod, 90); // source 0, channel 1
        r.To(1.0); r.E.Poll();
        r.To(2.0); r.E.Poll();
        r.Stop();
        r.E.Automation.IsRecording = false;
        var pp = lp >= 0 ? r.Track.Automation.GetPoints(lp) : [];
        var pq = lq >= 0 ? q.Automation.GetPoints(lq) : [];
        bool pWrote = pp.Any(x => Near(x.Value, 90f / 127f, 0.01f));
        yield return (pWrote && pq.Length == 0,
            $"a wheel on one keyboard writes only the lane of the track that listens to it (p {Pts(pp)}; q {Pts(pq)})");
    }

    // A track that plays another instrument track's MIDI hears that track's controller lane, as it
    // would the clip's controllers the lane replaces (PR #1235 review).
    private static IEnumerable<(bool, string)> AutomationRouted()
    {
        using var r = new Rig();
        var e = r.E;
        var src = e.Tracks.AddInstrument();
        src.Devices.SetInstrument(0);
        int c = src.Clips.AddMidi(0, 4);
        src.Clips.SetNotes(c, [new MidiNote(60, 0, 4, 0.8f)]);
        src.Clips.SetMidiController(c, Mod, [new AutomationPoint(0, 0.9f)]); // replaced by the lane
        int lane = src.Automation.Add(AutomationTarget.MidiController, -1, Mod);
        src.Automation.SetPoints(lane, [new AutomationPoint(0, 0f), new AutomationPoint(4, 1f)]);
        r.Track.SetMidiSource(src.Id);
        r.Play();
        r.To(1.0);
        float a = r.Got(Mod), own = e.Midi.GetDeliveredController(src.Id, Mod);
        r.To(3.0);
        float b = r.Got(Mod);
        e.Transport.Stop();
        yield return (Near(a, 0.25f, 0.03f) && Near(b, 0.75f, 0.03f) && Near(own, 0.25f, 0.03f),
            $"an instrument fed by a track's MIDI follows that track's controller lane, not its clip ({a:F2} → {b:F2}; source {own:F2})");
    }
}
