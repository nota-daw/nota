// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Modular Scope view (specs/047): the engine records a Scope's input with each block's
// time step, reads back the newest entries, and keeps the view settings (window, sync, zoom,
// trigger, height) as modulator fields that clamp, save and default on older projects.
// The engine lays the history into the window: a 2 s window of a 1 Hz LFO shows two cycles,
// the rising-edge trigger holds a periodic trace still, and a short history right-aligns.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --scope`.

using System.Diagnostics;
using System.Text.RegularExpressions;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class ScopeViewTests
{
    private const int Block = 256;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in History()) yield return r;
        foreach (var r in Settings()) yield return r;
        foreach (var r in Trace()) yield return r;
    }

    private static int Rising(ReadOnlySpan<double> xs, ReadOnlySpan<float> ys, int n)
    {
        int c = 0;
        for (int i = 1; i < n; i++) if (ys[i - 1] < 0 && ys[i] >= 0 && xs[i] > 0 && xs[i] <= 1) c++;
        return c;
    }

    private static IEnumerable<(bool, string)> History()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        int lfo = t.Modulation.AddId(ModulatorKind.Lfo);
        t.Modulation.SetFieldById(lfo, 1, 0f);    // free running
        t.Modulation.SetFieldById(lfo, 2, 1f);    // 1 Hz
        int sc = t.Modulation.AddId(ModulatorKind.Scope);
        t.Modulation.SetFieldById(sc, 10, lfo);   // input = the LFO
        int capacity = ModulatorCollection.ScopeHistoryCapacity;
        var v = new float[capacity]; var dt = new float[capacity];
        yield return (t.Modulation.ReadScopeTimed(sc, v, dt) == 0, "scope: a new Scope has no history yet");

        var buf = new float[Block * 2];
        e.Transport.Seek(0); e.Transport.Play();
        const int blocks = 600;   // ~3 s
        for (int b = 0; b < blocks; b++) e.RenderOffline(buf, Block, null);
        e.Transport.Stop();
        int n = t.Modulation.ReadScopeTimed(sc, v, dt);
        double sr = n > 0 && dt[0] > 0 ? Math.Round(Block / dt[0]) : 0;   // the render rate
        double sum = 0; float lo = 1, hi = -1; bool steps = true;
        for (int i = 0; i < n; i++)
        {
            sum += dt[i]; lo = Math.Min(lo, v[i]); hi = Math.Max(hi, v[i]);
            if (Math.Abs(dt[i] - Block / sr) > 1e-6) steps = false;
        }
        yield return (n == blocks && steps && (sr == 44100 || sr == 48000) && Math.Abs(sum - blocks * Block / sr) < 1e-3,
            $"scope: one entry per block with its time step ({n} entries for {blocks} blocks, {sum:F3} s at {sr:0} Hz, steps {(steps ? "= block" : "off")})");
        yield return (lo < -0.98f && hi > 0.98f, $"scope: the history is the LFO's swing ({lo:F2} … {hi:F2})");

        var v10 = new float[10]; var dt10 = new float[10];
        int m = t.Modulation.ReadScopeTimed(sc, v10, dt10);
        yield return (m == 10 && v10.AsSpan().SequenceEqual(v.AsSpan(n - 10, 10)),
            "scope: a short read returns the newest entries, oldest → newest");

        var liveX = new double[capacity]; var liveY = new float[capacity];
        var heldX = new double[capacity]; var heldY = new float[capacity];
        var mods = t.Modulation;
        var liveFrame = mods.ReadScopeTrace(sc, liveX, liveY);
        var heldFrame = mods.ReadScopeTrace(sc, heldX, heldY, v.AsSpan(0, n), dt.AsSpan(0, n));
        yield return (liveFrame == heldFrame && liveFrame.Count > 2
            && liveX.AsSpan(0, liveFrame.Count).SequenceEqual(heldX.AsSpan(0, heldFrame.Count))
            && liveY.AsSpan(0, liveFrame.Count).SequenceEqual(heldY.AsSpan(0, heldFrame.Count)),
            "scope: live and held readers produce the same trace from the same history");
        e.Transport.Seek(6);
        for (int b = 0; b < 20; b++) e.RenderOffline(buf, Block, null);
        var frozenFrame = mods.ReadScopeTrace(sc, liveX, liveY, v.AsSpan(0, n), dt.AsSpan(0, n));
        yield return (frozenFrame == heldFrame
            && liveY.AsSpan(0, frozenFrame.Count).SequenceEqual(heldY.AsSpan(0, heldFrame.Count)),
            "scope: a held trace retains its samples after the engine records more history");
        var emptyHold = mods.ReadScopeTrace(sc, liveX, liveY, [], []);
        yield return (emptyHold.Count == 0 && mods.ReadScopeTrace(sc, liveX, liveY).Count > 0
            && mods.ReadScopeTrace(lfo, liveX, liveY).Count == 0,
            "scope: an empty frozen capture stays empty and an LFO has no Scope trace");

        // Past the ring's length the reader still gets the newest values, within the safe margin.
        for (int b = 0; b < capacity; b++) e.RenderOffline(buf, Block, null);
        int full = t.Modulation.ReadScopeTimed(sc, v, dt);
        float live = t.Modulation.GetValueById(lfo);
        yield return (full > capacity - 300 && full < capacity,
            $"scope: a full ring reads {full} of {capacity} (a margin the audio thread may be writing)");
        yield return (Math.Abs(v[full - 1] - t.Modulation.GetValueById(sc)) < 0.2f || Math.Abs(v[full - 1] - live) < 0.2f,
            "scope: the last entry is the current value");

        var dummy = new float[16];
        yield return (t.Modulation.ReadScopeTimed(lfo, dummy, dummy) == 0 && t.Modulation.ReadScopeTimed(999, dummy, dummy) == 0,
            "scope: an LFO or a missing id has no history");
        yield return (t.Modulation.ReadScope(sc, dummy) == 16, "scope: the untimed read still works (newest values)");

        // The history survives a republish of the track (another node added).
        int before = t.Modulation.ReadScopeTimed(sc, v, dt);
        t.Modulation.AddId(ModulatorKind.Lfo);
        yield return (t.Modulation.ReadScopeTimed(sc, v, dt) == before, "scope: adding another node keeps the trace");
    }

    private static IEnumerable<(bool, string)> Settings()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        int sc = t.Modulation.AddId(ModulatorKind.Scope);
        float F(int f) => t.Modulation.ReadFieldById(sc, f);
        yield return (F(13) == 1000f && F(14) == 0f && F(15) == 4f && F(16) == 1f && F(17) == 0f && F(18) == 76f,
            "scope: defaults are a 1 s window, free, 4 beats, 1×, no trigger, 76 px");
        t.Modulation.SetFieldById(sc, 13, 20000f); bool msHi = F(13) == 8000f;
        t.Modulation.SetFieldById(sc, 13, 1f); bool msLo = F(13) == 50f;
        t.Modulation.SetFieldById(sc, 16, 3f); bool z4 = F(16) == 4f;
        t.Modulation.SetFieldById(sc, 16, 100f); bool z8 = F(16) == 8f;
        t.Modulation.SetFieldById(sc, 18, 500f); bool hHi = F(18) == 320f;
        t.Modulation.SetFieldById(sc, 15, 64f); bool bHi = F(15) == 32f;
        yield return (msHi && msLo && z4 && z8 && hHi && bHi, "scope: the window, zoom, beats and height clamp (8 s / 50 ms, 4× / 8×, 32 beats, 320 px)");

        t.Modulation.SetFieldById(sc, 13, 2500f); t.Modulation.SetFieldById(sc, 14, 1f); t.Modulation.SetFieldById(sc, 15, 2f);
        t.Modulation.SetFieldById(sc, 16, 2f); t.Modulation.SetFieldById(sc, 17, 1f); t.Modulation.SetFieldById(sc, 18, 180f);
        var w = new List<string>();
        var doc = ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), w);
        string dir = Path.Combine(Path.GetTempPath(), "nota-scope-" + Guid.NewGuid().ToString("N"));
        try
        {
            ProjectService.Save(doc, dir, e.Audio);
            using (var e2 = new Nota.Engine.Engine())
            {
                ProjectService.Apply(ProjectService.Load(dir), e2.Project(), dir);
                var t2 = e2.Tracks.At(0)!;
                int id = t2.Modulation.GetIdAt(0);
                float G(int f) => t2.Modulation.ReadFieldById(id, f);
                yield return (G(13) == 2500f && G(14) == 1f && G(15) == 2f && G(16) == 2f && G(17) == 1f && G(18) == 180f,
                    "scope: the settings survive save and reopen");
            }
            // An older project has no Scope fields: it opens with the defaults.
            string manifest = Path.Combine(dir, ProjectService.ManifestName);
            string json = File.ReadAllText(manifest);
            string stripped = Regex.Replace(json, ",\\s*\"Scope(WindowMs|Sync|WindowBeats|Zoom|Trigger|Height)\"\\s*:\\s*[^,}\\]\\s]+", "", RegexOptions.IgnoreCase);
            File.WriteAllText(manifest, stripped);
            using (var e3 = new Nota.Engine.Engine())
            {
                ProjectService.Apply(ProjectService.Load(dir), e3.Project(), dir);
                var t3 = e3.Tracks.At(0)!;
                int id = t3.Modulation.GetIdAt(0);
                float G(int f) => t3.Modulation.ReadFieldById(id, f);
                yield return (stripped != json && t3.Modulation.GetKindById(id) == ModulatorKind.Scope
                              && G(13) == 1000f && G(14) == 0f && G(16) == 1f && G(17) == 0f && G(18) == 76f,
                    "scope: an older project opens with the default settings");
            }
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    private static IEnumerable<(bool, string)> Trace()
    {
        using var e = new Nota.Engine.Engine();
        var mods = e.Tracks.AddAudio().Modulation;
        int scope = mods.AddId(ModulatorKind.Scope);
        int length = ModulatorCollection.ScopeHistoryCapacity;
        const float step = 0.00267f;   // ~128 frames at 48 kHz
        var v = new float[length]; var dt = new float[length];
        var xs = new double[length]; var ys = new float[length];
        void Fill(int shift)
        {
            for (int i = 0; i < length; i++) { dt[i] = step; v[i] = (float)Math.Sin(2 * Math.PI * (i + shift) * step + 0.3); }
        }

        Fill(0);
        e.Transport.SetBpm(120);
        mods.SetFieldById(scope, ScopeTrace.FieldSync, 1);
        var synced = mods.ReadScopeTrace(scope, xs, ys, v, dt);
        int n = synced.Count;
        int cycles = Rising(xs, ys, n);
        yield return (!synced.Triggered && cycles == 2 && xs[0] <= 0 && Math.Abs(xs[n - 1] - 1) < 1e-9,
            $"trace: a 2 s window of a 1 Hz LFO shows two cycles, newest at the right ({cycles} rising crossings)");
        e.Transport.SetBpm(60);
        e.RenderOffline(new float[Block * 2], Block, 48_000);
        var slower = mods.ReadScopeTrace(scope, xs, ys, v, dt);
        mods.SetFieldById(scope, ScopeTrace.FieldSync, 0);
        mods.SetFieldById(scope, ScopeTrace.FieldWindowMs, 250);
        mods.SetFieldById(scope, ScopeTrace.FieldZoom, 4);
        var free = mods.ReadScopeTrace(scope, xs, ys, v, dt);
        yield return (synced.WindowSeconds == 2 && slower.WindowSeconds == 4 && slower.Count > synced.Count
            && free.WindowSeconds == 0.25 && free.Count < synced.Count && free.Zoom == 4,
            "trace: a held history follows transport tempo in Sync and the requested window and zoom in Free");

        // Trigger: across frames (the history moving on by 1..40 blocks) the trace starts at the
        // rising crossing each time, within a fraction of a block.
        mods.SetFieldById(scope, ScopeTrace.FieldWindowMs, 1500);
        mods.SetFieldById(scope, ScopeTrace.FieldTrigger, 1);
        double worst = 0; bool allTrig = true;
        for (int s = 1; s <= 40; s++)
        {
            Fill(s * 7);
            var frame = mods.ReadScopeTrace(scope, xs, ys, v, dt);
            allTrig &= frame.Triggered && frame.Count >= 2;
            // Where the drawn line crosses 0 between its first two points.
            double x0 = xs[0] + (xs[1] - xs[0]) * (-ys[0] / (double)(ys[1] - ys[0]));
            worst = Math.Max(worst, Math.Abs(x0) * 1.5);
        }
        yield return (allTrig && worst < step * 0.05, $"trace: the trigger holds a periodic shape still (start within {worst * 1000:F3} ms of the crossing)");

        var flat = Enumerable.Repeat(0.5f, 500).ToArray(); var fdt = Enumerable.Repeat(step, 500).ToArray();
        mods.SetFieldById(scope, ScopeTrace.FieldWindowMs, 500);
        var flatFrame = mods.ReadScopeTrace(scope, xs, ys, flat, fdt);
        yield return (!flatFrame.Triggered && flatFrame.Count > 2 && Math.Abs(xs[flatFrame.Count - 1] - 1) < 1e-9,
            "trace: with no crossing the trigger runs free");

        mods.SetFieldById(scope, ScopeTrace.FieldWindowMs, 8000);
        n = mods.ReadScopeTrace(scope, xs, ys, flat.AsSpan(0, 100), fdt).Count;
        yield return (n == 100 && xs[0] > 0.9 && Math.Abs(xs[n - 1] - 1) < 1e-9, "trace: a short history draws right-aligned");
        yield return (mods.ReadScopeTrace(scope, xs.AsSpan(0, 2), ys, flat, fdt).Count == 2
            && mods.ReadScopeTrace(scope, xs, Span<float>.Empty, flat, fdt).Count == 0,
            "trace: the engine limits writes to the smaller destination");

        Fill(0);
        var sw = Stopwatch.StartNew();
        for (int k = 0; k < 200; k++) mods.ReadScopeTrace(scope, xs, ys, v, dt);
        double ms = sw.Elapsed.TotalMilliseconds / 200;
        yield return (ms < 1.0, $"trace: laying out a full 8 s history takes {ms:F3} ms");

        yield return (ScopeTrace.BeatsLabel(0.25) == "1/16" && ScopeTrace.BeatsLabel(1) == "1/4" && ScopeTrace.BeatsLabel(4) == "1 bar"
                      && ScopeTrace.BeatsLabel(32) == "8 bars" && ScopeTrace.MsLabel(1500) == "1.5\u2009s" && ScopeTrace.MsLabel(50) == "50\u2009ms",
            "trace: window labels (1/16 … 8 bars, 50 ms … 1.5 s)");
    }
}
