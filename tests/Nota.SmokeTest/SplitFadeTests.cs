// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Splitting an audio clip writes a short, visible fade at the cut (issue #286): release on
// the left piece, attack on the right. The user drags those handles to change the length.
// Clips on one track cannot overlap, so this is not a constant-power overlap. Also runnable
// alone: `dotnet run --project tests/Nota.SmokeTest -- --split-fades`.

using Nota.Application;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class SplitFadeTests
{
    private const int Sr = 44100, Block = 512;
    private const double FadeSeconds = 0.004;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        string wav = Path.Combine(Path.GetTempPath(), "nota_smoke_split_fade.wav");
        WavWriter.WriteSine(wav, seconds: 2.0, freq: 440, sampleRate: Sr);
        double expect = FadeSeconds * 120.0 / 60.0;

        using (var e = new Nota.Engine.Engine())
        {
            yield return (e.Tracks.SplitFades, "split fades default on");
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddAudio();
            int c = t.Clips.AddAudio(wav, 0.0);
            t.Clips.TryGetSnapshot(c, out var info);
            double mid = info.StartBeat + info.LengthBeats * 0.5;
            int right = t.Clips.Split(c, mid);
            var left = t.Clips.GetAdsr(c);
            var rght = t.Clips.GetAdsr(right);
            yield return (right == c + 1 && Near(left.ReleaseBeats, expect) && Near(rght.AttackBeats, expect)
                          && left.AttackBeats == 0 && rght.ReleaseBeats == 0,
                $"split writes a {FadeSeconds * 1000:0} ms fade ({left.ReleaseBeats:F4} / {rght.AttackBeats:F4} beats, want {expect:F4})");

            yield return (e.History.Undo() && e.Tracks.TryGetSnapshot(0, out var back) && back.ClipCount == 1
                          && t.Clips.GetAdsr(c) == ClipAdsrSettings.Identity,
                "one undo restores the unsplit clip");
        }

        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddAudio();
            int c = t.Clips.AddAudio(wav, 0.0);
            t.Clips.SetAdsr(c, new ClipAdsrSettings(0.5, 0.25, 0.4, 1f));
            t.Clips.TryGetSnapshot(c, out var info);
            int right = t.Clips.Split(c, info.LengthBeats * 0.5);
            var left = t.Clips.GetAdsr(c);
            var rght = t.Clips.GetAdsr(right);
            yield return (right > c && Near(left.AttackBeats, 0.5) && Near(left.DecayBeats, 0.25) && Near(left.ReleaseBeats, expect)
                          && Near(rght.AttackBeats, expect) && rght.DecayBeats == 0 && Near(rght.ReleaseBeats, 0.4),
                "a split keeps the attack on the left and the release on the right, and fades the cut");
        }

        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120);
            e.Tracks.SplitFades = false;
            var t = e.Tracks.AddAudio();
            int c = t.Clips.AddAudio(wav, 0.0);
            t.Clips.TryGetSnapshot(c, out var info);
            int right = t.Clips.Split(c, info.LengthBeats * 0.5);
            var left = t.Clips.GetAdsr(c);
            var rght = t.Clips.GetAdsr(right);
            yield return (right > c && left == ClipAdsrSettings.Identity && rght == ClipAdsrSettings.Identity, "the preference off leaves a hard cut");

            yield return (e.Tracks.FadeSplits(new[] { t.Id }, new[] { c }), "Fade at splits still fades a join when the preference is off");
            left = t.Clips.GetAdsr(c);
            rght = t.Clips.GetAdsr(right);
            yield return (Near(left.ReleaseBeats, expect) && Near(rght.AttackBeats, expect),
                "the command fades both sides of the join");

            var longer = left with { ReleaseBeats = 0.5, Sustain = 1f };
            t.Clips.SetAdsr(c, longer);
            var shortIn = rght with { AttackBeats = expect * 0.25, Sustain = 1f };
            t.Clips.SetAdsr(right, shortIn);
            yield return (e.Tracks.FadeSplits(new[] { t.Id }, new[] { right }), "a shorter fade is raised");
            yield return (Near(t.Clips.GetAdsr(c).ReleaseBeats, 0.5) && Near(t.Clips.GetAdsr(right).AttackBeats, expect),
                "a longer fade is not shortened");
            yield return (!e.Tracks.FadeSplits(new[] { t.Id, t.Id }, new[] { c, right }), "nothing to change returns false, so there is no extra undo");
            yield return (e.History.Undo() && Near(t.Clips.GetAdsr(right).AttackBeats, expect * 0.25),
                "one undo puts the raised fade back");
        }

        string longWav = Path.Combine(Path.GetTempPath(), "nota_smoke_split_fade_long.wav");
        WavWriter.WriteSine(longWav, seconds: 3.0, freq: 440, sampleRate: Sr);
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddAudio();
            t.Clips.AddAudio(longWav, 0.0);
            yield return (e.Tracks.SplitClipsInRange(new[] { t.Id }, 2.0, 4.0), "range split");
            e.Tracks.TryGetSnapshot(0, out var ti);
            var a = t.Clips.GetAdsr(0);
            var b = t.Clips.GetAdsr(1);
            var c = t.Clips.GetAdsr(2);
            yield return (ti.ClipCount == 3 && a.AttackBeats == 0 && Near(a.ReleaseBeats, expect)
                          && Near(b.AttackBeats, expect) && Near(b.ReleaseBeats, expect)
                          && Near(c.AttackBeats, expect) && c.ReleaseBeats == 0,
                "a range split fades each new cut and leaves the original ends alone");
        }

        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddAudio();
            int c = t.Clips.AddAudio(wav, 0.0);
            t.Clips.TryGetSnapshot(c, out var info);
            int other = t.Clips.AddAudio(wav, info.LengthBeats + 1.0);
            yield return (other >= 0 && !e.Tracks.FadeSplits(new[] { t.Id }, new[] { c }), "a gap is not a join");

            var mt = e.Tracks.AddInstrument();
            int mc = mt.Clips.AddMidi(0.0, 4.0);
            int mr = mt.Clips.Split(mc, 2.0);
            yield return (mr == mc + 1 && !e.Tracks.FadeSplits(new[] { mt.Id, mt.Id }, new[] { mc, mr }), "MIDI splits are left alone");
        }

        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddAudio();
            int c = t.Clips.AddAudio(wav, 0.0);
            t.Clips.SetWarp(c, true, 0);
            t.Clips.SetWarpLength(c, 4.0);
            var whole = Render(e, 4);
            const double at = 1.37;
            int right = t.Clips.Split(c, at);
            var split = Render(e, 4);
            int cut = (int)(at * Sr * 60.0 / 120.0);
            int guard = (int)(FadeSeconds * Sr) + 40;
            double body = 0;
            for (int i = 0; i < Math.Min(whole.Length, split.Length); i++)
            {
                int frame = i / 2;
                if (Math.Abs(frame - cut) <= guard) continue;
                body = Math.Max(body, Math.Abs(whole[i] - split[i]));
            }
            double hard = Rms(whole, cut - 80, cut + 80);
            double soft = Rms(split, cut - 80, cut + 80);
            yield return (right > c && body < 1e-4 && soft < hard * 0.75 && hard > 0.05,
                $"warped split dips only at the cut (body {body:E1}, seam {soft:F3} vs {hard:F3})");
        }

        // A right piece whose decay was cleared used to ramp the new attack to 1 and then
        // drop to the sustain level. The attack now ends on that level, so the rendered
        // join has no step. The unwarped ~3 ms edge fade is skipped; the check starts after it.
        string dc = Path.Combine(Path.GetTempPath(), "nota_smoke_split_fade_dc.wav");
        WavWriter.WriteStereo(dc, 2.0, Sr, _ => (0.8, 0.8));
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddAudio();
            int c = t.Clips.AddAudio(dc, 0.0);
            t.Clips.SetAdsr(c, ClipAdsrSettings.Identity with { Sustain = 0.5f });
            t.Clips.TryGetSnapshot(c, out var info);
            double mid = info.StartBeat + info.LengthBeats * 0.5;
            var whole = Render(e, info.LengthBeats);
            int right = t.Clips.Split(c, mid);
            var split = Render(e, info.LengthBeats);
            int cut = (int)Math.Round(mid * Sr * 60.0 / 120.0);
            int bodyAt = Math.Min(whole.Length / 2 - 1, cut + (int)(0.05 * Sr));
            double level = Math.Abs(whole[bodyAt * 2]);
            int edge = (int)(0.003 * Sr) + 8;
            int atk = (int)Math.Ceiling(FadeSeconds * Sr);
            double peak = 0, step = 0;
            int n = 0;
            for (int f = cut + edge; f < cut + atk + 16 && (f + 1) * 2 < split.Length; f++)
            {
                float v = split[f * 2];
                peak = Math.Max(peak, Math.Abs(v));
                step = Math.Max(step, Math.Abs(v - split[(f - 1) * 2]));
                n++;
            }
            int settled = Math.Min(split.Length / 2 - 1, cut + atk + (int)(0.002 * Sr));
            double after = Math.Abs(split[settled * 2]);
            var shape = new ClipAdsrSettings { AttackBeats = expect, Sustain = 0.5f };
            var decayed = new ClipAdsrSettings { AttackBeats = 0.5, DecayBeats = 0.5, Sustain = 0.5f };
            bool curve = Math.Abs(shape.GainAt(shape.AttackBeats, 2) - 0.5) < 1e-6
                         && shape.GainAt(shape.AttackBeats * 0.5, 2) < 0.3
                         && Math.Abs(decayed.GainAt(0.5, 4) - 1) < 1e-6;
            yield return (right > c && curve && n > 0 && level > 0.05
                          && peak < level * 1.2 && step < level * 0.2
                          && after > level * 0.85 && after < level * 1.15,
                $"a sustain below 1 rises to that level, with no step (peak {peak:F3}, step {step:F3}, level {level:F3})");
        }

        string piece = Path.Combine(Path.GetTempPath(), "nota_smoke_split_fade_piece.wav");
        WavWriter.WriteSine(piece, seconds: 1.0, freq: 440, sampleRate: Sr);
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddAudio();
            int left = t.Clips.AddAudio(piece, 0.0);
            t.Clips.TryGetSnapshot(left, out var li);
            int right = t.Clips.AddAudio(piece, li.StartBeat + li.LengthBeats);
            t.Clips.TryGetSnapshot(right, out var ri);
            double release = Math.Min(0.4, ri.LengthBeats * 0.2);
            double decay = Math.Max(0, ri.LengthBeats - release);
            t.Clips.SetAdsr(right, new ClipAdsrSettings(0, decay, release, 1f));
            bool faded = e.Tracks.FadeSplits(new[] { t.Id }, new[] { right });
            var adsr = t.Clips.GetAdsr(right);
            yield return (faded && adsr.AttackBeats == 0 && Near(adsr.DecayBeats, decay) && Near(adsr.ReleaseBeats, release)
                          && adsr.AttackBeats + adsr.DecayBeats + adsr.ReleaseBeats <= ri.LengthBeats + 1e-9,
                "a fade-in stops where the decay and release already fill the piece");
        }
    }

    private static bool Near(double got, double want) => Math.Abs(got - want) < 1e-6;

    private static float[] Render(Nota.Engine.Engine e, double beats)
    {
        int frames = (int)(beats * Sr * 60 / 120.0);
        var all = new float[frames * 2];
        var buf = new float[Block * 2];
        e.Transport.Seek(0); e.Transport.Play();
        for (int off = 0; off < frames; off += Block)
        {
            int n = Math.Min(Block, frames - off);
            e.RenderOffline(buf, n, Sr);
            Array.Copy(buf, 0, all, off * 2, n * 2);
        }
        e.Transport.Stop();
        return all;
    }

    private static double Rms(float[] interleaved, int f0, int f1)
    {
        double s = 0;
        int n = 0;
        f0 = Math.Max(0, f0);
        f1 = Math.Min(interleaved.Length / 2, f1);
        for (int f = f0; f < f1; f++)
        {
            float v = interleaved[f * 2];
            s += v * v;
            n++;
        }
        return n == 0 ? 0 : Math.Sqrt(s / n);
    }
}
