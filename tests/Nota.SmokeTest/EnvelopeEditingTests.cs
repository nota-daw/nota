// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Clip envelopes heard while they are dragged (specs/145, #117) and bent ADSR stages (#319),
// against the engine. Also runnable alone:
// `dotnet run --project tests/Nota.SmokeTest -- --envelope-editing`.

using System.Text.Json;
using System.Text.Json.Nodes;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class EnvelopeEditingTests
{
    private const int Sr = 44100, Block = 4410;   // 0.1 s

    public static IEnumerable<(bool ok, string label)> Run()
    {
        string wav = Path.Combine(Path.GetTempPath(), "nota_smoke_envelope_editing.wav");
        WavWriter.WriteSine(wav, seconds: 4.0, freq: 441, sampleRate: Sr);
        foreach (var r in Gesture(wav)) yield return r;
        foreach (var r in LiveAudio(wav)) yield return r;
        foreach (var r in LiveMidi()) yield return r;
        foreach (var r in ResetSound(wav)) yield return r;
        foreach (var r in DrawnAsHeard(wav)) yield return r;
        foreach (var r in EnvelopeProject(wav)) yield return r;
        foreach (var r in CurveShape(wav)) yield return r;
        foreach (var r in CurveEdits(wav)) yield return r;
        foreach (var r in CurveProject(wav)) yield return r;
    }

    private static LiveEnvelopeEdit Hold(Nota.Engine.Engine e, Track t, int clip) => new(e.History,
        () => t.IsAvailable && t.Clips.TryGetSnapshot(clip, out var s) ? (s, t.Clips.GetVolumeEnvelope(clip)) : null,
        points => t.Clips.SetVolumeEnvelope(clip, points));

    // ---- one step, or none ----
    private static IEnumerable<(bool, string)> Gesture(string wav)
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddAudio();
        int c = t.Clips.AddAudio(wav, 0);
        AutomationPoint[] start = [new(0, 1f), new(4, 0.5f)];
        AutomationPoint[] At(float v) => [new(0, 1f), new(4, v)];
        t.Clips.SetVolumeEnvelope(c, start);
        float Last() => t.Clips.GetVolumeEnvelope(c)[^1].Value;
        e.History.Clear();

        var edit = Hold(e, t, c);
        for (int i = 1; i <= 20; i++) edit.Update(At(0.5f + i * 0.02f));
        bool live = Math.Abs(Last() - 0.9f) < 1e-5;
        edit.Commit(At(0.9f));
        yield return (live && e.History.Undo() && Last() == 0.5f && !e.History.CanUndo, "a drag of 20 moves is heard as it goes and is one undo step");

        edit = Hold(e, t, c);
        edit.Update(At(0.7f));
        edit.Cancel();
        yield return (Last() == 0.5f && !e.History.CanUndo && e.History.CanRedo, "a cancelled drag leaves no undo step and keeps the redo");

        edit = Hold(e, t, c);
        edit.Update(At(0.7f));
        edit.Commit(start);
        yield return (Last() == 0.5f && !e.History.CanUndo && e.History.CanRedo, "a drag back to where it began leaves no undo step");

        edit = Hold(e, t, c);
        edit.Update(At(0.7f));
        t.Clips.SetVolumeEnvelope(c, At(0.1f));   // someone else
        bool stopped = !edit.Update(At(0.8f));
        edit.Commit(At(0.8f));
        yield return (stopped && Math.Abs(Last() - 0.1f) < 1e-6, "a change from elsewhere ends the drag, and is kept");
        t.Clips.SetVolumeEnvelope(c, start);
        e.History.Undo();
        yield return (Math.Abs(Last() - 0.1f) < 1e-6, "the undo group is closed after that");
        foreach (var r in Replaced(wav)) yield return r;
    }

    // A slot's clip replaced by one that reads the same, before and during the first write.
    private static IEnumerable<(bool, string)> Replaced(string wav)
    {
        AutomationPoint[] At(float v) => [new(0, 1f), new(4, v)];
        foreach (bool writing in new[] { false, true })
        {
            using var e = new Nota.Engine.Engine();
            var t = e.Tracks.AddAudio();
            int source = t.Clips.AddAudio(wav, 0);
            t.Clips.SetVolumeEnvelope(source, At(writing ? 0.7f : 0.5f));
            bool ready = e.Session.CopyAudioFromArrangement(t, source, 0) && e.Session.CopyAudioFromArrangement(t, source, 1);
            int slot = Session.AudioClipIndex(0);
            t.Clips.SetVolumeEnvelope(slot, At(0.5f));
            e.Session.SetClipName(t, 1, "Other");
            e.History.Clear();

            var edit = Hold(e, t, slot);
            if (writing) edit.Update(At(0.7f));
            ready &= t.Clips.TryGetSnapshot(slot, out var before) && e.Session.CopySlot(t, 1, t, 0)
                     && t.Clips.TryGetSnapshot(slot, out var after) && after == before;
            bool stopped = !edit.Update(At(0.9f));
            edit.Cancel();
            float last = t.Clips.GetVolumeEnvelope(slot)[^1].Value;
            yield return (ready && stopped && last == (writing ? 0.7f : 0.5f) && e.Session.GetClipName(t, 0) == "Other",
                $"a drag leaves a clip that took the held one's place alone ({(writing ? "during" : "before")} the first write: {ready}, {stopped}, {last})");
        }
    }

    // ---- heard while it lasts ----
    private static float[] Render(Nota.Engine.Engine e, int frames)
    {
        var buf = new float[frames * 2];
        e.RenderOffline(buf, frames, sampleRate: Sr);
        return buf;
    }

    private static double Rms(float[] b, int channel)
    {
        double sum = 0;
        for (int i = channel; i < b.Length; i += 2) sum += b[i] * (double)b[i];
        return Math.Sqrt(sum / (b.Length / 2));
    }

    private static double Jump(float[] b)
    {
        double most = 0;
        for (int i = 2; i < b.Length; i += 2) most = Math.Max(most, Math.Abs(b[i] - b[i - 2]));
        return most;
    }

    private static IEnumerable<(bool, string)> LiveAudio(string wav)
    {
        foreach (bool pan in new[] { false, true })
        {
            using var e = new Nota.Engine.Engine();
            e.Audio.Stop();
            var t = e.Tracks.AddAudio();
            int c = t.Clips.AddAudio(wav, 0);
            void Set(float v)
            {
                if (pan) t.Clips.SetPanEnvelope(c, [new(0, v)]); else t.Clips.SetVolumeEnvelope(c, [new(0, v)]);
            }
            Set(pan ? 0f : 1f);
            e.Transport.Seek(0); e.Transport.Play();
            var before = Render(e, Block);
            double steady = Jump(before), most = 0;
            e.History.BeginGroup();
            for (int i = 1; i <= 20; i++)
            {
                Set(pan ? i * 0.05f : 1f - i * 0.045f);
                most = Math.Max(most, Jump(Render(e, Block / 20)));
            }
            var after = Render(e, Block);
            e.History.EndGroup();
            double was = Rms(before, 0), now = Rms(after, 0);
            yield return (was > 0.05 && now < was * 0.2, $"a clip's {(pan ? "pan" : "volume")} follows a held point during playback ({was:F3} → {now:F3})");
            // Each move is 5 % of full scale; anything beyond that and the tone itself is a click.
            yield return (most <= steady + 0.06, $"  without a click ({most:F4}, the tone alone {steady:F4})");
            yield return (e.Transport.IsPlaying, "  and playback goes on");
        }
    }

    private static IEnumerable<(bool, string)> LiveMidi()
    {
        foreach (var kind in new[] { MidiEnvelopeKind.Volume, MidiEnvelopeKind.Velocity })
        {
            using var e = new Nota.Engine.Engine();
            e.Audio.Stop();
            var t = e.Tracks.AddInstrument();
            int c = t.Clips.AddMidi(0, 16);
            t.Clips.SetNotes(c, Enumerable.Range(0, 32).Select(i => new MidiNote(60, i * 0.5, 0.45, 0.9f)).ToArray());
            t.Clips.SetMidiEnvelope(c, kind, [new(0, 1f)]);
            e.Transport.Seek(0); e.Transport.Play();
            Render(e, Block * 5);
            double was = Rms(Render(e, Block * 5), 0);
            t.Clips.SetMidiEnvelope(c, kind, [new(0, 0.1f)]);
            Render(e, Block * 5);
            double now = Rms(Render(e, Block * 5), 0);
            yield return (was > 0.005 && now < was * 0.6, $"a MIDI clip's {kind} envelope follows a change during playback ({was:F4} → {now:F4})");
        }
    }

    // ---- a reset envelope, and a saved one (specs/146, #116) ----
    private static IEnumerable<(bool, string)> ResetSound(string wav)
    {
        foreach (bool pan in new[] { false, true })
        {
            float[] Play(int edits)   // 0 = never edited, 1 = edited, 2 = edited and reset
            {
                using var e = new Nota.Engine.Engine();
                e.Audio.Stop();
                var t = e.Tracks.AddAudio();
                int c = t.Clips.AddAudio(wav, 0);
                void Set(AutomationPoint[] p) { if (pan) t.Clips.SetPanEnvelope(c, p); else t.Clips.SetVolumeEnvelope(c, p); }
                if (edits > 0) Set([new(0, 0.3f), new(2, 0.9f, 0.5f)]);
                if (edits > 1) Set([]);
                e.Transport.Seek(0); e.Transport.Play();
                return Render(e, Block * 4);
            }
            var never = Play(0);
            yield return (Rms(never, 0) > 0.05 && !Play(1).SequenceEqual(never) && Play(2).SequenceEqual(never),
                $"a reset {(pan ? "pan" : "volume")} envelope sounds exactly like one never edited");
        }
    }

    // The level the wave is drawn at is the level that plays (specs/148).
    private static IEnumerable<(bool, string)> DrawnAsHeard(string wav)
    {
        const double Loop = 4, Offset = 1, Beats = 12;
        AutomationPoint[] volume = [new(0, 0.2f), new(1.5, 1, 0.5f), new(3, 0.4f), new(5, 0.8f)];
        foreach (bool looped in new[] { false, true })
        {
            float[] Play(bool shaped, out double length)
            {
                using var e = new Nota.Engine.Engine();
                e.Audio.Stop();
                e.Transport.SetBpm(120);
                var t = e.Tracks.AddAudio();
                int c = t.Clips.AddAudio(wav, 0);
                if (looped) t.Clips.SetArrangementLoop(c, 0, Loop, Offset, Beats, checkpoint: false);
                if (shaped) { t.Clips.SetVolumeEnvelope(c, volume); t.Clips.SetAdsr(c, Bent); }
                t.Clips.TryGetSnapshot(c, out var clip);
                length = clip.LengthBeats;
                e.Transport.Seek(0); e.Transport.Play();
                return Render(e, (int)(length / 2 * Sr));
            }
            var plain = Play(false, out double beats);
            var heard = Play(true, out _);
            var drawn = new ClipLoudness(Bent.Fit(beats), beats, volume);
            const int Window = 1000;   // ten periods of the tone
            double worst = 0;
            int seen = 0;
            for (int at = Window; at + 2 * Window < plain.Length / 2; at += Window)
            {
                double beat = (at + Window / 2.0) / Sr * 2, material = looped ? (beat + Offset) % Loop : beat;
                if (looped && (material < 0.1 || material > Loop - 0.1)) continue;   // across the seam of two passes
                double was = Rms(plain[(at * 2)..((at + Window) * 2)], 0);
                worst = Math.Max(worst, Math.Abs(Rms(heard[(at * 2)..((at + Window) * 2)], 0) / was - drawn.At(beat, material)));
                seen++;
            }
            yield return (seen > 50 && worst < 0.02, $"{(looped ? "a looped" : "an audio")} clip's wave is drawn at the level that plays ({seen} places, at most {worst:F4} off)");
        }
    }

    private static IEnumerable<(bool, string)> EnvelopeProject(string wav)
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota_smoke_envelope_points");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        EnvelopeItem[] items = [new(new(0.5, 0.5f), true), new(new(1, 0.7f, 0.4f), true), new(new(3, 0.6f))];
        var moved = items.Move(0.25, 0.1, new(8, 0, 1)).Items.Points();
        using (var src = new Nota.Engine.Engine())
        {
            var t = src.Tracks.AddAudio();
            int c = t.Clips.AddAudio(wav, 0);
            t.Clips.SetVolumeEnvelope(c, moved);
            t.Clips.SetPanEnvelope(c, [new(1, 0.5f)]);
            t.Clips.SetPanEnvelope(c, []);
            ProjectService.Save(ProjectService.Capture(src.Project(), new TransportState(120, 1, false, false), []), dir, src.Audio);
        }
        using var e = new Nota.Engine.Engine();
        ProjectService.Apply(ProjectService.Load(dir), e.Project(), dir);
        e.Tracks.TryGetSnapshot(0, out var info);
        var clips = e.Tracks.FindById(info.Id)!.Clips;
        yield return (clips.GetVolumeEnvelope(0).SequenceEqual(moved) && clips.GetPanEnvelope(0).Length == 0, "a project keeps moved points, and a reset envelope stays empty");
        Directory.Delete(dir, true);
    }

    // ---- curves ----
    private static readonly ClipAdsrSettings Bent = new(2, 1.5, 2.5, 0.4f, 0.6f, -0.5f, 0.7f);

    private static IEnumerable<(bool, string)> CurveShape(string wav)
    {
        foreach (bool warp in new[] { false, true })
        {
            using var e = new Nota.Engine.Engine();
            e.Audio.Stop();
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddAudio();
            int c = t.Clips.AddAudio(wav, 0);
            if (warp) { t.Clips.SetWarp(c, true, WarpMode.Complex); e.Tracks.WarpBuildStep(int.MaxValue); }
            t.Clips.TryGetSnapshot(c, out var info);
            int frames = (int)(info.LengthBeats * Sr / 2.0);
            float[] Play(ClipAdsrSettings a)
            {
                t.Clips.SetAdsr(c, a);
                e.Transport.Seek(0); e.Transport.Play();
                var b = Render(e, frames);
                e.Transport.Stop();
                return b;
            }
            var flat = Play(ClipAdsrSettings.Identity);
            var bent = Play(Bent);
            double worst = 0;
            string where = "";
            for (double beat = 0.25; beat < info.LengthBeats - 0.25; beat += 0.1)
            {
                int at = (int)(beat * Sr / 2), half = Sr / 441 / 2;
                double Level(float[] b) => Rms(b[((at - half) * 2)..((at + half) * 2)], 0);
                double played = Level(bent) / Math.Max(1e-6, Level(flat)), drawn = Bent.GainAt(beat, info.LengthBeats);
                double off = Math.Abs(20 * Math.Log10(Math.Max(1e-9, played) / Math.Max(1e-9, drawn)));
                if (drawn < 1e-3 || off <= worst) continue;
                (worst, where) = (off, $"beat {beat:F2} of {info.LengthBeats:F2}: {played:F3}, drawn {drawn:F3}");
            }
            yield return (worst < 0.1, $"bent stages play as they are drawn on {(warp ? "a warped" : "an unwarped")} clip (off by {worst:F3} dB, {where})");
        }
    }

    private static IEnumerable<(bool, string)> CurveEdits(string wav)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var t = e.Tracks.AddAudio();
        int c = t.Clips.AddAudio(wav, 0);
        t.Clips.SetAdsr(c, Bent);
        yield return (t.Clips.GetAdsr(c) == Bent, "the three curves round-trip");
        t.Clips.SetAdsr(c, Bent with { AttackBeats = 0, DecayCurve = 5, ReleaseCurve = float.NaN });
        var clean = t.Clips.GetAdsr(c);
        yield return (clean is { AttackCurve: 0, DecayCurve: 1, ReleaseCurve: 0 }, $"a curve is clamped, and a stage without length has none ({clean})");
        e.History.Undo();
        yield return (t.Clips.GetAdsr(c) == Bent, "undo brings the curves back");

        int right = t.Clips.Split(c, 4);
        var (l, r) = (t.Clips.GetAdsr(c), t.Clips.GetAdsr(right));
        yield return (l.AttackCurve == Bent.AttackCurve && l.DecayCurve == Bent.DecayCurve && l.ReleaseCurve == 0
                      && r is { AttackCurve: 0, DecayCurve: 0 } && r.ReleaseCurve == Bent.ReleaseCurve,
            "a split leaves each piece the curves of the stages it keeps, and straight cut fades");
        e.History.Undo();
        int copy = t.Clips.Duplicate(c);
        yield return (copy >= 0 && t.Clips.GetAdsr(copy) == Bent, "a duplicate carries the curves");
    }

    private static IEnumerable<(bool, string)> CurveProject(string wav)
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota_smoke_envelope_editing");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        using (var src = new Nota.Engine.Engine())
        {
            var t = src.Tracks.AddAudio();
            t.Clips.SetAdsr(t.Clips.AddAudio(wav, 0), Bent);
            t.Clips.SetAdsr(t.Clips.AddAudio(wav, 16), Bent with { AttackCurve = 0, DecayCurve = 0, ReleaseCurve = 0 });
            ProjectService.Save(ProjectService.Capture(src.Project(), new TransportState(120, 1, false, false), []), dir, src.Audio);
        }
        ClipAdsrSettings[] Open()
        {
            using var e = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(dir), e.Project(), dir);
            e.Tracks.TryGetSnapshot(0, out var info);
            var clips = e.Tracks.FindById(info.Id)!.Clips;
            return [clips.GetAdsr(0), clips.GetAdsr(1)];
        }
        var opened = Open();
        yield return (opened[0] == Bent && opened[1].ReleaseCurve == 0, "a project keeps the curves");

        string file = Directory.GetFiles(dir, "project.json").Single();
        var json = JsonNode.Parse(File.ReadAllText(file))!;
        int written = 0;
        void Strip(JsonNode? n)
        {
            if (n is JsonArray list) foreach (var item in list) Strip(item);
            if (n is not JsonObject o) return;
            foreach (string key in o.Select(p => p.Key).ToList())
                if (key.EndsWith("Curve", StringComparison.OrdinalIgnoreCase) && o.ContainsKey("sustain")) { written++; o.Remove(key); }
                else Strip(o[key]);
        }
        Strip(json);
        foreach (string key in json.AsObject().Select(p => p.Key).Where(k => k.Equals("formatVersion", StringComparison.OrdinalIgnoreCase)).ToList()) json[key] = 38;
        File.WriteAllText(file, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        opened = Open();
        yield return (written == 3 && opened[0] == Bent with { AttackCurve = 0, DecayCurve = 0, ReleaseCurve = 0 },
            $"only bent stages are written ({written}), and a project from before them opens straight");
        Directory.Delete(dir, true);
    }
}
