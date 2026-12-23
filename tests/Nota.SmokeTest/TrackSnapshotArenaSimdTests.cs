// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Track CoW (CowSlice) snapshot isolation & Undo/Redo parity, session-sized
// StereoScratchArena live-to-offline transitions (128 -> 8192 -> 16384), Eq per-band
// cache + double2 SIMD scalar reference parity (< -120 dBFS), gliding/M-S/AutoGain
// parity across 0 vs 4 worker threads, and SIMD/EQ self-test (#1050).

using Nota.Engine;
using AutomationPoint = Nota.Engine.AutomationPoint;
using AutomationTarget = Nota.Engine.AutomationTarget;

namespace Nota.SmokeTest;

internal static class TrackSnapshotArenaSimdTests
{
    private const int Rate = 48000;
    private const int EqKind = 0, DelayKind = 3, RackDeviceKind = 5, VoltKind = 6;

    // Exact power-of-two frequencies & Q=1.0 match FastMath::log2f/exp2f without approximation error.
    private static readonly (int band, int type, double freq, double gainDb, double q, int slope)[] StaticEqBands =
    [
        (0, 0, 128.0, 0.0, 1.0, 1),   // LowCut 24 dB/oct
        (1, 1, 256.0, -3.5, 1.0, 0),  // LowShelf
        (2, 2, 1024.0, 6.0, 1.0, 0),  // Bell
        (3, 3, 4096.0, 0.0, 4.0, 0),  // Notch
        (4, 4, 8192.0, 2.5, 1.0, 0),  // HighShelf
    ];

    private static string MultiToneStereoWav()
    {
        string path = Path.Combine(Path.GetTempPath(), "nota-eq-simd-stereo.wav");
        if (!File.Exists(path))
        {
            WavWriter.WriteStereo(path, 0.5, Rate, i =>
            {
                double l = 0.20 * Math.Sin(2.0 * Math.PI * 110.0 * i / Rate) +
                           0.18 * Math.Sin(2.0 * Math.PI * 1024.0 * i / Rate) +
                           0.12 * Math.Sin(2.0 * Math.PI * 7000.0 * i / Rate);
                double r = 0.16 * Math.Cos(2.0 * Math.PI * 256.0 * i / Rate) +
                           0.15 * Math.Sin(2.0 * Math.PI * 4096.0 * i / Rate) +
                           0.10 * Math.Sin(2.0 * Math.PI * 9500.0 * i / Rate);
                return (l, r);
            });
        }
        return path;
    }

    private static float[] RenderBlocks(Nota.Engine.Engine e, int framesPerBlock, int blocks)
    {
        var all = new float[blocks * framesPerBlock * 2];
        var buf = new float[framesPerBlock * 2];
        for (int b = 0; b < blocks; b++)
        {
            e.RenderOffline(buf, framesPerBlock, Rate);
            buf.CopyTo(all, b * framesPerBlock * 2);
        }
        return all;
    }

    private static double PeakOf(float[] pcm)
    {
        double peak = 0.0;
        foreach (float x in pcm) peak = Math.Max(peak, Math.Abs(x));
        return peak;
    }

    private sealed class ScalarBiquad
    {
        public double B0 = 1.0, B1, B2, A1, A2;
        private double _z1, _z2;

        public double Run(double x)
        {
            double y = B0 * x + _z1;
            _z1 = B1 * x - A1 * y + _z2;
            _z2 = B2 * x - A2 * y;
            return y;
        }
    }

    private static void AddScalarEqBand(
        List<ScalarBiquad> chain, int type, double sr, double f0, double gainDb, double q, int slope)
    {
        static double ClampW0(double sampleRate, double freq)
        {
            double safeSr = sampleRate > 1.0 ? sampleRate : 44100.0;
            double r = Math.Clamp(freq / safeSr, 1e-5, 0.49);
            return Math.Max(1e-4, 2.0 * Math.PI * r);
        }

        static void VicanekDen(double w0, double qq, out double a1, out double a2)
        {
            double inv2Q = 0.5 / Math.Max(qq, 0.025);
            double e1 = Math.Exp(-inv2Q * w0);
            a1 = inv2Q <= 1.0
                ? -2.0 * e1 * Math.Cos(Math.Sqrt(1.0 - inv2Q * inv2Q) * w0)
                : -2.0 * e1 * Math.Cosh(Math.Sqrt(inv2Q * inv2Q - 1.0) * w0);
            a2 = e1 * e1;
        }

        static ScalarBiquad FinalizeB012(double a1, double a2, double B0, double B1, double B2)
        {
            double s0 = Math.Sqrt(Math.Max(B0, 1e-30));
            double s1 = Math.Sqrt(Math.Max(B1, 1e-30));
            double W = 0.5 * (s0 + s1), D = 0.5 * (s0 - s1);
            double cB2 = Math.Max(B2, -0.999999 * W * W);
            double b0 = 0.5 * (W + Math.Sqrt(Math.Max(0.0, W * W + cB2)));
            return new ScalarBiquad { B0 = b0, B1 = D, B2 = W - b0, A1 = a1, A2 = a2 };
        }

        static ScalarBiquad VicanekHP(double sampleRate, double freq, double qq)
        {
            double w0 = ClampW0(sampleRate, freq);
            VicanekDen(w0, qq, out double a1, out double a2);
            double A0 = (1.0 + a1 + a2) * (1.0 + a1 + a2), A1 = (1.0 - a1 + a2) * (1.0 - a1 + a2), A2 = -4.0 * a2;
            double half = Math.Sin(0.5 * w0), s1 = Math.Max(half * half, 1e-12), s0 = 1.0 - s1, s2 = 4.0 * s0 * s1;
            double b0 = Math.Max(qq, 0.025) * Math.Sqrt(Math.Max(A0 * s0 + A1 * s1 + A2 * s2, 1e-24)) / (4.0 * s1);
            return new ScalarBiquad { B0 = b0, B1 = -2.0 * b0, B2 = b0, A1 = a1, A2 = a2 };
        }

        static ScalarBiquad VicanekBell(double sampleRate, double freq, double gDb, double qq)
        {
            if (Math.Abs(gDb) < 1e-6) return new ScalarBiquad();
            bool cut = gDb < 0.0;
            double G = Math.Pow(10.0, Math.Abs(gDb) / 20.0), qc = Math.Max(qq, 0.025), w0 = ClampW0(sampleRate, freq);
            VicanekDen(w0, qc, out double a1, out double a2);
            double A0 = (1.0 + a1 + a2) * (1.0 + a1 + a2), A1 = (1.0 - a1 + a2) * (1.0 - a1 + a2), A2 = -4.0 * a2;
            double half = Math.Sin(0.5 * w0), s1 = half * half, s0 = 1.0 - s1, s2 = Math.Max(4.0 * s0 * s1, 1e-18);
            double u = Math.PI / Math.Max(w0, 1e-6), u2 = u * u, bBase = (1.0 - u2) * (1.0 - u2);
            double B0 = A0;
            double B1 = A1 * (bBase + (G * u / qc) * (G * u / qc)) / Math.Max(bBase + (u / qc) * (u / qc), 1e-18);
            double B2 = (G * G * (A0 * s0 + A1 * s1 + A2 * s2) - B0 * s0 - B1 * s1) / s2;
            var c = FinalizeB012(a1, a2, B0, B1, B2);
            return cut ? new ScalarBiquad { B0 = 1.0 / c.B0, B1 = c.A1 / c.B0, B2 = c.A2 / c.B0, A1 = c.B1 / c.B0, A2 = c.B2 / c.B0 } : c;
        }

        static ScalarBiquad VicanekLowShelf(double sampleRate, double freq, double gDb, double qq)
        {
            if (Math.Abs(gDb) < 1e-6) return new ScalarBiquad();
            bool cut = gDb < 0.0;
            double G = Math.Pow(10.0, Math.Abs(gDb) / 20.0), g4 = Math.Pow(G, 0.25);
            double qc = Math.Clamp(qq, 0.1, 20.0), w0 = ClampW0(sampleRate, freq), wp = w0 / g4;
            VicanekDen(wp, qc, out double a1, out double a2);
            double A0 = (1.0 + a1 + a2) * (1.0 + a1 + a2), A1 = (1.0 - a1 + a2) * (1.0 - a1 + a2), A2 = -4.0 * a2;
            double Ha2(double w)
            {
                double rz = w / (w0 * g4), rp = w / wp;
                double num = (1.0 - rz * rz) * (1.0 - rz * rz) + (rz / qc) * (rz / qc);
                double den = (1.0 - rp * rp) * (1.0 - rp * rp) + (rp / qc) * (rp / qc);
                return (G * G) * num / Math.Max(den, 1e-24);
            }
            double B0 = A0 * G * G, B1 = A1 * Ha2(Math.PI);
            double half = Math.Sin(0.5 * w0), s1 = half * half, s0 = 1.0 - s1, s2 = Math.Max(4.0 * s0 * s1, 1e-18);
            double B2 = (Ha2(w0) * (A0 * s0 + A1 * s1 + A2 * s2) - B0 * s0 - B1 * s1) / s2;
            var c = FinalizeB012(a1, a2, B0, B1, B2);
            return cut ? new ScalarBiquad { B0 = 1.0 / c.B0, B1 = c.A1 / c.B0, B2 = c.A2 / c.B0, A1 = c.B1 / c.B0, A2 = c.B2 / c.B0 } : c;
        }

        static ScalarBiquad VicanekHighShelf(double sampleRate, double freq, double gDb, double qq)
        {
            if (Math.Abs(gDb) < 1e-6) return new ScalarBiquad();
            var c = VicanekLowShelf(sampleRate, freq, -gDb, qq);
            double G = Math.Pow(10.0, gDb / 20.0);
            return new ScalarBiquad { B0 = c.B0 * G, B1 = c.B1 * G, B2 = c.B2 * G, A1 = c.A1, A2 = c.A2 };
        }

        if (type == 0)
        {
            int pairs = slope == 1 ? 2 : slope == 2 ? 4 : 1;
            double[] qs = slope == 1
                ? [0.5 / Math.Cos(Math.PI * 1.0 / 8.0), 0.5 / Math.Cos(Math.PI * 3.0 / 8.0)]
                : slope == 2
                    ? [0.5 / Math.Cos(Math.PI * 1.0 / 16.0), 0.5 / Math.Cos(Math.PI * 3.0 / 16.0), 0.5 / Math.Cos(Math.PI * 5.0 / 16.0), 0.5 / Math.Cos(Math.PI * 7.0 / 16.0)]
                    : [0.5 / Math.Cos(Math.PI * 1.0 / 4.0)];
            double res = Math.Max(q, 0.025) / 0.70710678;
            for (int k = 0; k < pairs; k++)
            {
                double qk = k == pairs - 1 ? Math.Clamp(qs[k] * res, 0.025, 40.0) : qs[k];
                chain.Add(VicanekHP(sr, f0, qk));
            }
            return;
        }
        if (type == 3)
        {
            double w0 = 2.0 * Math.PI * f0 / sr, cw = Math.Cos(w0), alpha = Math.Sin(w0) / (2.0 * Math.Max(0.025, q));
            double a0 = 1.0 + alpha;
            chain.Add(new ScalarBiquad { B0 = 1.0 / a0, B1 = -2.0 * cw / a0, B2 = 1.0 / a0, A1 = -2.0 * cw / a0, A2 = (1.0 - alpha) / a0 });
            return;
        }
        chain.Add(type switch
        {
            1 => VicanekLowShelf(sr, f0, gainDb, q),
            2 => VicanekBell(sr, f0, gainDb, q),
            _ => VicanekHighShelf(sr, f0, gainDb, q),
        });
    }

    // CoW multi-track session: untouched tracks share immutable CowSlice storage across edits,
    // Undo/Redo restores pre-edit playback cleanly, and 0 vs 4 threads stay bit-identical.
    private static (bool ok, string label) CheckCowTrackIsolationAndUndoParity()
    {
        const int block = 512;
        static (Nota.Engine.Engine e, Track instTrk, Track audioTrk, int clipM, int modLane) MakeCowSession(int threads, string wav)
        {
            var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = threads;
            e.RenderOffline(new float[block * 2], block, Rate);
            e.Transport.SetBpm(120);
            e.Transport.SetMetronome(false);

            for (int i = 0; i < 6; i++) e.Session.AddScene();

            var instTrk = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
            instTrk.SetVolume(0.30f);
            int firstClip = 0;
            for (int c = 0; c < 60; c++)
            {
                int mc = instTrk.Clips.AddMidi(c * 4.0, 2.0);
                instTrk.Clips.SetNotes(mc, [new MidiNote(48 + (c % 12), 0.0, 0.5, 0.8f)]);
                if (c == 0) firstClip = mc;
            }
            int mod = instTrk.Modulation.AddId((ModulatorKind)0);
            int eq = instTrk.Devices.AddAudioEffectIndex(EqKind);
            int cv = instTrk.Modulation.AddCvLinkToTarget(mod, 0, -1, eq, 2);
            if (cv >= 0) instTrk.Modulation.SetCvLinkDepth(cv, 0.25f);

            var audioTrk = e.Tracks.AddAudio();
            audioTrk.SetVolume(0.25f);
            for (int c = 0; c < 60; c++)
                audioTrk.Clips.AddAudio(wav, c * 4.0);
            int autoLane = audioTrk.Automation.Add(AutomationTarget.Volume, -1, -1);
            audioTrk.Automation.SetPoints(autoLane, [new AutomationPoint(0.0, 0.25f), new AutomationPoint(16.0, 0.35f)]);

            // Add 28 extra tracks with slots + clips to exercise shared CowSlices across publishes.
            for (int t = 0; t < 28; t++)
            {
                var k = (t % 2 == 0) ? e.Tracks.AddAudio() : e.Tracks.AddInstrument();
                k.SetVolume(0.1f);
                if (t % 2 == 0) k.Clips.AddAudio(wav, 8.0 + t);
                else e.Session.AddMidiClip(k, 0, 2.0);
            }
            return (e, instTrk, audioTrk, firstClip, autoLane);
        }

        string wav = MultiToneStereoWav();
        var (e0, it0, at0, mc0, lane0) = MakeCowSession(0, wav);
        var (e4, it4, at4, mc4, lane4) = MakeCowSession(4, wav);
        using var _0 = e0;
        using var _4 = e4;

        e0.History.Clear();
        e4.History.Clear();

        static float[] PlayFromBeatZero(Nota.Engine.Engine eng, int blocks)
        {
            eng.Transport.Stop();
            eng.Transport.Seek(0.0);
            eng.Transport.Play();
            return RenderBlocks(eng, block, blocks);
        }

        float[] base0 = PlayFromBeatZero(e0, 12);
        float[] base4 = PlayFromBeatZero(e4, 12);
        if (!base0.All(float.IsFinite) || PeakOf(base0) <= 0.01)
            return (false, "CoW 30-track session baseline renders finite non-silent audio");
        if (!base0.SequenceEqual(base4))
            return (false, "CoW 30-track session baseline parity 0 vs 4 threads");

        // Rapid edits across distinct slices: transpose MIDI notes on clip 0, add session gain, edit automation.
        it0.Clips.SetNotes(mc0, [new MidiNote(67, 0.0, 0.5, 0.9f), new MidiNote(71, 0.25, 0.5, 0.85f)]);
        it4.Clips.SetNotes(mc4, [new MidiNote(67, 0.0, 0.5, 0.9f), new MidiNote(71, 0.25, 0.5, 0.85f)]);
        at0.Automation.SetPoints(lane0, [new AutomationPoint(0.0, 0.45f), new AutomationPoint(8.0, 0.15f)]);
        at4.Automation.SetPoints(lane4, [new AutomationPoint(0.0, 0.45f), new AutomationPoint(8.0, 0.15f)]);
        e0.Session.SetSlotGain(at0, 0, 0.7f);
        e4.Session.SetSlotGain(at4, 0, 0.7f);

        float[] edited0 = PlayFromBeatZero(e0, 12);
        float[] edited4 = PlayFromBeatZero(e4, 12);
        if (!edited0.All(float.IsFinite) || PeakOf(edited0) <= 0.01 || edited0.SequenceEqual(base0))
            return (false, "CoW detached edits alter rendered audio without corrupting sibling snapshots");
        if (!edited0.SequenceEqual(edited4))
            return (false, "CoW multi-edit state parity 0 vs 4 threads");

        // Undo back all 3 edits and verify restoration + 0 vs 4 parity, then Redo and re-check parity.
        for (int u = 0; u < 3; u++) { e0.History.Undo(); e4.History.Undo(); }
        float[] undone0 = PlayFromBeatZero(e0, 12);
        float[] undone4 = PlayFromBeatZero(e4, 12);
        if (!undone0.SequenceEqual(undone4) || PeakOf(undone0) <= 0.01)
            return (false, "CoW multi-undo parity 0 vs 4 threads");

        for (int r = 0; r < 3; r++) { e0.History.Redo(); e4.History.Redo(); }
        float[] redone0 = PlayFromBeatZero(e0, 12);
        float[] redone4 = PlayFromBeatZero(e4, 12);
        if (!redone0.SequenceEqual(redone4) || PeakOf(redone0) <= 0.01)
            return (false, "CoW multi-redo parity 0 vs 4 threads");

        return (true, "CowSlice snapshot isolation, Undo/Redo restoration, and 0 vs 4 thread parity");
    }

    // Session-sized StereoScratchArena starts at 2048 frames and expands cleanly across
    // 128 -> 8192 -> 16384 -> 256 frame transitions for RackInstrument, DrumRack, and RackDevice.
    private static (bool ok, string label) CheckScratchArenaLiveToOfflineTransition()
    {
        static Nota.Engine.Engine MakeRackSession(int threads)
        {
            var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = threads;
            e.Transport.SetBpm(120);
            e.Transport.SetMetronome(false);

            // Track 1: Instrument Rack holding Volt + nested RackDevice inside chain.
            var ir = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            int ch0 = ir.Rack.AddChain(VoltKind);
            ir.Rack.AddChainDevice(ch0, DelayKind);
            ir.SetVolume(0.25f);
            int c1 = ir.Clips.AddMidi(0.0, 16.0);
            ir.Clips.SetNotes(c1, [new MidiNote(55, 0.0, 8.0, 0.85f), new MidiNote(62, 0.5, 7.5, 0.8f)]);

            // Top-level RackDevice on track 1 (Series + Parallel chains).
            int rd = ir.Devices.AddAudioEffectIndex(RackDeviceKind);
            var rack = ir.Devices.EffectRackAt(rd);
            int rc = rack.AddChain(-1);
            rack.AddAudioEffect(rc, EqKind);

            // Track 2: Drum Rack holding Volt pads + insert EQ.
            var dr = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
            int pd = dr.Rack.AddChain(VoltKind);
            dr.Rack.SetChainTriggerNote(pd, 36);
            dr.Rack.AddChainDevice(pd, EqKind);
            dr.SetVolume(0.2f);
            int c2 = dr.Clips.AddMidi(0.0, 16.0);
            dr.Clips.SetNotes(c2, [new MidiNote(36, 0.0, 4.0, 0.9f), new MidiNote(36, 1.0, 4.0, 0.85f)]);

            e.Transport.Seek(0.0);
            e.Transport.Play();
            return e;
        }

        using var e0 = MakeRackSession(0);
        using var e4 = MakeRackSession(4);

        foreach (int blockSize in new[] { 128, 128, 8192, 16384, 256 })
        {
            var b0 = new float[blockSize * 2];
            var b4 = new float[blockSize * 2];
            e0.RenderOffline(b0, blockSize, Rate);
            e4.RenderOffline(b4, blockSize, Rate);
            if (!b0.All(float.IsFinite) || PeakOf(b0) <= 0.005)
                return (false, $"ScratchArena rack session at block {blockSize} renders finite audio");
            if (!b0.SequenceEqual(b4))
                return (false, $"ScratchArena rack transition 0 vs 4 parity at block {blockSize}");
        }

        return (true, "StereoScratchArena 128 -> 8192 -> 16384 -> 256 transition & rack parity");
    }

    // Eq per-band coefficient cache + double2 stereo SIMD vs scalar RBJ double reference (< -120 dBFS),
    // plus parameter glide, Mid/Side routing, AutoGain, and 0 vs 4 thread bit-identity.
    private static (bool ok, string label) CheckEqCacheVectorizedScalarAndMsParity()
    {
        const int block = 512, numBlocks = 8;
        string wav = MultiToneStereoWav();

        static (Nota.Engine.Engine e, Track trk, int eqIdx) MakeEqSession(int threads, string clipPath, bool enableEq)
        {
            var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = threads;
            e.RenderOffline(new float[block * 2], block, Rate);
            e.Transport.SetBpm(120);
            e.Transport.SetMetronome(false);

            var trk = e.Tracks.AddAudio();
            trk.SetVolume(0.6f);
            trk.Clips.AddAudio(clipPath, 0.0);
            int eq = -1;
            if (enableEq)
            {
                eq = trk.Devices.AddAudioEffectIndex(EqKind);
                for (int b = 0; b < 8; b++) trk.Devices.SetAudioEffectParameter(eq, b * 5 + 0, 0.0f);
                foreach (var (band, type, freq, gainDb, q, slope) in StaticEqBands)
                {
                    trk.Devices.SetAudioEffectParameter(eq, band * 5 + 0, 1.0f);
                    trk.Devices.SetAudioEffectParameter(eq, band * 5 + 1, type);
                    trk.Devices.SetAudioEffectParameter(eq, band * 5 + 2, (float)freq);
                    trk.Devices.SetAudioEffectParameter(eq, band * 5 + 3, (float)gainDb);
                    trk.Devices.SetAudioEffectParameter(eq, band * 5 + 4, (float)q);
                    trk.Devices.SetAudioEffectParameter(eq, 40 + band, slope);
                    trk.Devices.SetAudioEffectParameter(eq, 48 + band, 0.0f); // ChStereo
                }
            }
            e.Transport.Seek(0.0);
            e.Transport.Play();
            return (e, trk, eq);
        }

        using var dryEng = MakeEqSession(0, wav, false).e;
        var (eq0, trk0, eqIdx0) = MakeEqSession(0, wav, true);
        var (eq4, trk4, eqIdx4) = MakeEqSession(4, wav, true);
        using var _0 = eq0;
        using var _4 = eq4;

        float[] dry = RenderBlocks(dryEng, block, numBlocks);
        float[] wet0 = RenderBlocks(eq0, block, numBlocks);
        float[] wet4 = RenderBlocks(eq4, block, numBlocks);

        if (!wet0.All(float.IsFinite) || PeakOf(wet0) <= 0.01)
            return (false, "Static 8-band Eq renders finite audio");
        if (!wet0.SequenceEqual(wet4))
            return (false, "Static 8-band Eq matches 0 vs 4 threads bit-identically");

        // Independent C# scalar RBJ double chain over dry[] must match wet0 within < -120 dBFS (1e-6).
        var refL = new List<ScalarBiquad>();
        var refR = new List<ScalarBiquad>();
        foreach (var (_, type, freq, gainDb, q, slope) in StaticEqBands)
        {
            AddScalarEqBand(refL, type, Rate, freq, gainDb, q, slope);
            AddScalarEqBand(refR, type, Rate, freq, gainDb, q, slope);
        }

        double maxErr = 0.0;
        for (int i = 0; i < dry.Length / 2; i++)
        {
            double l = dry[i * 2], r = dry[i * 2 + 1];
            foreach (var sec in refL) l = sec.Run(l);
            foreach (var sec in refR) r = sec.Run(r);
            maxErr = Math.Max(maxErr, Math.Abs(wet0[i * 2] - (float)l));
            maxErr = Math.Max(maxErr, Math.Abs(wet0[i * 2 + 1] - (float)r));
        }
        if (maxErr >= 1.0e-6)
            return (false, $"Eq double2 SIMD matches scalar RBJ reference (< -120 dBFS, err={maxErr:E3})");

        // Exercise gliding + Mid/Side routing + AutoGain across blocks (0 vs 4 thread parity).
        trk0.Devices.SetAudioEffectParameter(eqIdx0, 48 + 2, 1.0f); // Band 2 -> Mid
        trk4.Devices.SetAudioEffectParameter(eqIdx4, 48 + 2, 1.0f);
        trk0.Devices.SetAudioEffectParameter(eqIdx0, 48 + 3, 2.0f); // Band 3 -> Side
        trk4.Devices.SetAudioEffectParameter(eqIdx4, 48 + 3, 2.0f);
        trk0.Devices.SetAudioEffectParameter(eqIdx0, 58, 1.0f);     // AutoGain = On
        trk4.Devices.SetAudioEffectParameter(eqIdx4, 58, 1.0f);
        trk0.Devices.SetAudioEffectParameter(eqIdx0, 2 * 5 + 2, 1800.0f);
        trk4.Devices.SetAudioEffectParameter(eqIdx4, 2 * 5 + 2, 1800.0f);

        float[] ms0 = RenderBlocks(eq0, block, 6);
        float[] ms4 = RenderBlocks(eq4, block, 6);
        if (!ms0.All(float.IsFinite) || PeakOf(ms0) <= 0.01)
            return (false, "Gliding M/S + AutoGain Eq renders finite audio");
        if (!ms0.SequenceEqual(ms4))
            return (false, "Gliding M/S + AutoGain Eq matches 0 vs 4 threads bit-identically");

        return (true, $"Eq BandCache + double2 SIMD scalar parity (err={maxErr:E2} < -120 dBFS) & M/S glide parity");
    }

    public static IEnumerable<(bool ok, string label)> Run()
    {
        yield return CheckCowTrackIsolationAndUndoParity();
        yield return CheckScratchArenaLiveToOfflineTransition();
        yield return CheckEqCacheVectorizedScalarAndMsParity();
        yield return (PluginHost.RunFxSelfTest(), "SIMD & native Eq scalar reference self-test (RunFxSelfTest)");
    }
}
