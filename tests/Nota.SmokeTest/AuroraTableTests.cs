// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Aurora custom wavetables (specs/053): how a file becomes a table, the undo and source
// rules, the state blob and its trailer, copies and duplicates, the sound (an imported copy
// of a built-in frame sounds like it; a bright table played high does not fold back), the
// project v29 round trip (bit-identical render, one file per table, missing tables, v27
// documents), presets, and the live-follow telemetry. An Aurora without a table keeps its
// old state blob byte for byte and the factory sounds pass the null gate.
// Also runnable alone: `--aurora-tables`.

using Nota.Engine;
using System.Text.Json.Nodes;
using Nota.Application;
using Nota.Application.Samples;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class AuroraTableTests
{
    private const int Sr = 48000, Frame = 2048, Params = 162;   // 156 + the six envelope-shape params appended by #531

    public static IEnumerable<(bool ok, string label)> Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-aurora-" + Guid.NewGuid().ToString("N"));
        Dictionary<string, string> fx;
        try { fx = AuroraFixtures.Write(Path.Combine(dir, "fixtures")); }
        catch (Exception ex) { fx = new(); Console.WriteLine($"  (fixtures failed: {ex.Message})"); }
        yield return (fx.Count >= 10, $"aurora tables: fixtures written ({fx.Count})");
        if (fx.Count < 10) yield break;
        try
        {
            foreach (var r in Regression()) yield return r;
            foreach (var r in Conditioning(fx)) yield return r;
            foreach (var r in UndoAndSource(fx)) yield return r;
            foreach (var r in State(fx)) yield return r;
            foreach (var r in Sound()) yield return r;
            foreach (var r in Project(fx, dir)) yield return r;
            foreach (var r in Presets(fx)) yield return r;
            foreach (var r in Scope(fx)) yield return r;
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        }
    }

    // ---- T017: nothing changes for an Aurora without a table ----
    private static IEnumerable<(bool, string)> Regression()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        var blob = t.Devices.GetPluginState(-1);
        yield return (blob.Length == Params * 4, $"aurora tables: a fresh Aurora's state is the {Params}-float layout ({blob.Length} bytes)");
        yield return (t.Aurora.GetState(false).AsSpan().SequenceEqual(blob) && t.Aurora.GetState(true).AsSpan().SequenceEqual(blob),
            "aurora tables: with no table the blob is the same with or without tables");
        bool paramsOnly = true;
        for (int i = 0; i < Params && paramsOnly; i++)
            paramsOnly = BitConverter.ToSingle(blob, i * 4) == t.Devices.GetPluginParameter(-1, i);
        yield return (paramsOnly, "aurora tables: the blob is exactly the parameters, in order");

        var h = Build(Saw64(), 1, "saw");
        t.Aurora.SetTable(0, h); h.Dispose();
        t.Aurora.ClearTable(0);
        yield return (t.Devices.GetPluginState(-1).AsSpan().SequenceEqual(blob),
            "aurora tables: import then remove leaves the blob byte-identical to before");

        // The built-in path is untouched: a table that is loaded but not played changes nothing.
        var a = RenderChord(setup: null);
        var b = RenderChord(setup: tr =>
        {
            var th = Build(AuroraFixtures.Morph(64), 64, "morph");
            tr.Aurora.SetTable(0, th, undoable: false); th.Dispose();
            tr.Aurora.SetSource(0, false);
        });
        double res = ResidualDb(a, b);
        yield return (a.Length > 0 && res < -120, $"aurora tables: a held-but-unplayed table renders bit-identically to none (residual {res:0} dBFS)");
    }

    // ---- T025: files to tables ----
    private static IEnumerable<(bool, string)> Conditioning(Dictionary<string, string> fx)
    {
        (AuroraWavetableResult code, AuroraWavetableInfo info, float[] frames) B(string name)
        {
            var result = AuroraWavetable.Build(fx[name], out var table);
            using (table)
                return table is null ? (result, default, []) : (result, table.GetInfo(), table.ReadFrames());
        }

        var c = B("cycle-2048.wav");
        yield return (c.code == 0 && c.info is { Frames: 1, Origin: 1 }, $"aurora tables: a 2048-sample file is one cycle ({c.code}, {c.info.Frames} frames, origin {c.info.Origin})");
        var s6 = B("cycle-600.wav");
        yield return (s6.code == 0 && s6.info is { Frames: 1, Origin: 1 } && s6.frames.Length == Frame,
            $"aurora tables: a 600-sample cycle is resampled to one 2048 frame ({s6.info.Frames})");
        var t64 = B("table-64x2048.wav");
        yield return (t64.code == 0 && t64.info is { Frames: 64, Origin: 0, TruncatedFrames: false },
            $"aurora tables: a clm wavetable keeps its 64 frames ({t64.info.Frames}, origin {t64.info.Origin})");
        var t300 = B("table-300x2048.wav");
        yield return (t300.code == 0 && t300.info is { Frames: 256, TruncatedFrames: true },
            $"aurora tables: 300 frames are cut to 256 and say so ({t300.info.Frames}, truncated {t300.info.TruncatedFrames})");
        var t256 = B("table-256x2048.wav");
        yield return (t256.code == 0 && t256.info is { Frames: 256, Origin: 0, TruncatedFrames: false },
            $"aurora tables: 256 × 2048 samples with no clm chunk is a wavetable ({t256.info.Frames}, origin {t256.info.Origin})");
        var r40 = B("rec-40s-2048x.wav");
        yield return (r40.code == 0 && r40.info is { Frames: 16, Origin: 2, TruncatedLength: false },
            $"aurora tables: a 40 s recording on a multiple of 2048 is a recording, not 256 raw frames ({r40.info.Frames}, origin {r40.info.Origin})");
        var lng = B("long-90s.wav");
        yield return (lng.code == 0 && lng.info is { Frames: 16, Origin: 2, TruncatedLength: true },
            $"aurora tables: a 90 s recording gives 16 frames from its first 60 s ({lng.info.Frames}, origin {lng.info.Origin}, cut {lng.info.TruncatedLength})");
        var vow = B("vowel-2s.flac");
        yield return (vow.code == 0 && vow.info is { Frames: 16, Origin: 2, TruncatedLength: false },
            $"aurora tables: a stereo FLAC recording gives 16 frames ({vow.code}, {vow.info.Frames})");
        yield return (B("silence.wav").code == AuroraWavetableResult.Silent, "aurora tables: silence is refused as silent");
        yield return (B("broken.wav").code == AuroraWavetableResult.DecodeFailed, "aurora tables: a broken WAV is refused as unreadable");
        yield return (B("x.aiff").code == AuroraWavetableResult.UnsupportedFormat, "aurora tables: AIFF is refused as an unsupported format");
        yield return (AuroraWavetable.Build(Path.Combine(Path.GetDirectoryName(fx["x.aiff"])!, "nope.wav"), out _) == AuroraWavetableResult.DecodeFailed,
            "aurora tables: a file that is not there is refused as unreadable");

        foreach (var (name, r) in new[] { ("cycle", c), ("64-frame", t64), ("recording", lng), ("flac", vow) })
        {
            double worstMean = 0, peak = 0;
            int n = r.frames.Length / Frame;
            for (int f = 0; f < n; f++)
            {
                double m = 0;
                for (int i = 0; i < Frame; i++) { m += r.frames[f * Frame + i]; peak = Math.Max(peak, Math.Abs(r.frames[f * Frame + i])); }
                worstMean = Math.Max(worstMean, Math.Abs(m / Frame));
            }
            yield return (n > 0 && worstMean < 1e-6 && Math.Abs(peak - 1.0) < 1e-6,
                $"aurora tables: {name} frames have no DC and the table peaks at 1.0 (mean {worstMean:0.0e0}, peak {peak:0.000000})");
        }

        // A recording's loop seam is no bigger a step than the frame's own motion.
        var sw = B("sweep-3s.wav");
        bool seamOk = sw.code == 0;
        double worstRatio = 0;
        for (int f = 0; seamOk && f < sw.info.Frames; f++)
        {
            var steps = new double[Frame - 1];
            for (int i = 0; i < Frame - 1; i++) steps[i] = Math.Abs(sw.frames[f * Frame + i + 1] - sw.frames[f * Frame + i]);
            Array.Sort(steps);
            double median = steps[steps.Length / 2], max = steps[^1];
            double seam = Math.Abs(sw.frames[f * Frame] - sw.frames[f * Frame + Frame - 1]);
            worstRatio = Math.Max(worstRatio, seam / Math.Max(median, 1e-9));
            seamOk = seam <= Math.Max(2 * median, max);
        }
        yield return (seamOk, $"aurora tables: each recording frame loops without a jump (worst seam {worstRatio:0.0}× the median step)");
    }

    // ---- T026: undo, and the source switch ----
    private static IEnumerable<(bool, string)> UndoAndSource(Dictionary<string, string> fx)
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        Render(e, 512);
        var h = BuildFile(fx["table-64x2048.wav"]);
        bool set = t.Aurora.SetTable(0, h); h.Dispose();
        t.Aurora.TryGetTableInfo(0, out var i1);
        yield return (set && i1 is { Frames: 64, UseCustom: true } && i1.Name == "table-64x2048.wav",
            $"aurora tables: an import holds the table and plays it ({i1.Frames}, \"{i1.Name}\")");
        e.History.Undo();
        t.Aurora.TryGetTableInfo(0, out var i2);
        yield return (i2.Frames == 0 && !i2.UseCustom, "aurora tables: undo takes the import back");
        e.History.Redo();
        t.Aurora.TryGetTableInfo(0, out var i3);
        yield return (i3.Frames == 64 && i3.Serial == i1.Serial && i3.UseCustom, "aurora tables: redo brings the same table back");

        t.Aurora.ClearTable(0);
        t.Aurora.TryGetTableInfo(0, out var i4);
        e.History.Undo();
        t.Aurora.TryGetTableInfo(0, out var i5);
        yield return (i4.Frames == 0 && i5.Frames == 64 && i5.Serial == i1.Serial, "aurora tables: remove is one undo step");

        // The source switch is in place: voices keep sounding and it adds no undo step.
        e.Midi.NoteOn(t, 60, 0.8f);
        Render(e, 2048);
        int before = t.ActiveVoiceCount;
        t.Aurora.SetSource(0, false);
        Render(e, 512);
        t.Aurora.TryGetTableInfo(0, out var i6);
        int after = t.ActiveVoiceCount;
        yield return (!i6.UseCustom && i6.Frames == 64 && before > 0 && after == before,
            $"aurora tables: switching to the built-in keeps the table and the held voice ({before} → {after})");
        t.Aurora.SetSource(0, true);
        e.History.Undo();   // takes back the import itself: the switches added nothing to undo
        t.Aurora.TryGetTableInfo(0, out var i7);
        yield return (i7.Frames == 0, "aurora tables: the source switch adds no undo step");
        e.Midi.NoteOff(t, 60);

        // Picking a built-in bank while the imported table plays: the bank and the switch
        // off the import are one undo step, and redo makes both again (the card's path).
        using var g = new Nota.Engine.Engine();
        var u = g.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        int tp = -1;
        for (int i = 0; i < u.Devices.GetPluginParameterCount(-1); i++) if (u.Devices.GetPluginParameterId(-1, i) == "table") tp = i;
        float bank0 = u.Devices.GetPluginParameter(-1, tp);
        var h2 = BuildFile(fx["table-64x2048.wav"]);
        u.Aurora.SetTable(0, h2); h2.Dispose();
        AuroraTableImporter.PickBank(u.Devices.EditInstrument(), 0, tp, "table", 1f);
        u.Aurora.TryGetTableInfo(0, out var p1);
        float bank1 = u.Devices.GetPluginParameter(-1, tp);
        yield return (!p1.UseCustom && p1.Frames == 64 && bank1 == 1f,
            $"aurora tables: picking a bank leaves the imported table (custom {p1.UseCustom}, bank {bank1})");
        g.History.Undo();
        u.Aurora.TryGetTableInfo(0, out var p2);
        float bank2 = u.Devices.GetPluginParameter(-1, tp);
        yield return (p2.UseCustom && p2.Frames == 64 && bank2 == bank0,
            $"aurora tables: undo brings back the old bank and the imported table together (custom {p2.UseCustom}, bank {bank2})");
        g.History.Redo();
        u.Aurora.TryGetTableInfo(0, out var p3);
        float bank3 = u.Devices.GetPluginParameter(-1, tp);
        yield return (!p3.UseCustom && p3.Frames == 64 && bank3 == 1f,
            $"aurora tables: redo picks the bank and leaves the import again (custom {p3.UseCustom}, bank {bank3})");
        g.History.Undo(); g.History.Undo();
        u.Aurora.TryGetTableInfo(0, out var p4);
        yield return (p4.Frames == 0 && u.Devices.GetPluginParameter(-1, tp) == bank0, "aurora tables: one more undo takes the import back");
        // The imported name in the drop-down is an undo step of its own.
        g.History.Redo(); g.History.Redo();
        u.Aurora.SetSource(0, true, undoable: true);
        u.Aurora.TryGetTableInfo(0, out var p5);
        g.History.Undo();
        u.Aurora.TryGetTableInfo(0, out var p6);
        yield return (p5.UseCustom && !p6.UseCustom && u.Devices.GetPluginParameter(-1, tp) == 1f,
            $"aurora tables: going back to the imported table is one undo step ({p5.UseCustom} → {p6.UseCustom})");
    }

    // ---- T027: the state blob, copies and duplicates ----
    private static IEnumerable<(bool, string)> State(Dictionary<string, string> fx)
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        var h = BuildFile(fx["table-64x2048.wav"]);
        t.Aurora.SetTable(0, h); t.Aurora.SetTable(1, h); h.Dispose();
        t.Aurora.SetSource(1, false);
        t.Aurora.TryGetTableInfo(0, out var src0);
        var frames0 = t.Aurora.ReadTable(0);
        var full = t.Aurora.GetState(true);
        var lean = t.Aurora.GetState(false);
        yield return (full.Length > Params * 4 + 64 * Frame * 4 && full.Length < Params * 4 + 2 * 64 * Frame * 4,
            $"aurora tables: one table in both slots is stored once ({full.Length} bytes)");
        yield return (lean.Length > Params * 4 && lean.Length < Params * 4 + 64,
            $"aurora tables: the project blob leaves the frames out ({lean.Length} bytes)");

        var t2 = e.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        t2.Devices.SetPluginState(-1, full);
        t2.Aurora.TryGetTableInfo(0, out var d0);
        t2.Aurora.TryGetTableInfo(1, out var d1);
        yield return (d0.Hash == src0.Hash && d0.Frames == 64 && d0.UseCustom && d1.Hash == src0.Hash && !d1.UseCustom
                      && t2.Aurora.ReadTable(0).AsSpan().SequenceEqual(frames0) && d0.Name == src0.Name,
            "aurora tables: the blob restores both tables, their frames, names and sources");
        yield return (t2.Devices.GetPluginState(-1).AsSpan().SequenceEqual(full), "aurora tables: a restored blob saves back byte for byte");

        var plain = full.AsSpan(0, Params * 4).ToArray();
        t2.Devices.SetPluginState(-1, plain);
        t2.Aurora.TryGetTableInfo(0, out var p0);
        yield return (p0.Frames == 0 && !p0.UseCustom, "aurora tables: a blob without a trailer puts both oscillators back on the built-in");

        t2.Devices.SetPluginState(-1, full);
        var future = (byte[])full.Clone();
        int sec = full.Length - 8 - BitConverter.ToInt32(full, full.Length - 8);
        future[sec + 4] = 2;   // version 2
        future[0] = 0; future[1] = 0; future[2] = 0; future[3] = 0;   // param 0 = 0.0
        t2.Devices.SetPluginParameter(-1, 0, 0.5f);
        t2.Devices.SetPluginState(-1, future);
        t2.Aurora.TryGetTableInfo(0, out var f0);
        yield return (f0.Frames == 64 && t2.Devices.GetPluginParameter(-1, 0) == 0f,
            "aurora tables: a newer trailer version is skipped: parameters load, the tables stay");

        var dup = e.Tracks.Duplicate(t)!;
        dup.Aurora.TryGetTableInfo(0, out var u0);
        dup.Aurora.TryGetTableInfo(1, out var u1);
        yield return (dup.Id > 0 && u0.Hash == src0.Hash && u0.UseCustom && u1.Frames == 64 && !u1.UseCustom,
            "aurora tables: a duplicated track keeps both tables and sources");

        bool copied = t.Devices.CopyInstrument();
        var t3 = e.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        int pasted = copied ? t3.Devices.PasteInstrument() : -1;
        t3.Aurora.TryGetTableInfo(0, out var c0);
        t3.Aurora.TryGetTableInfo(1, out var c1);
        yield return (copied && pasted == 0 && c0.Hash == src0.Hash && c0.UseCustom && !c1.UseCustom,
            $"aurora tables: a copied and pasted Aurora keeps its tables (paste {pasted})");

        // An Aurora grouped into an Instrument Rack keeps its table, through the rack's blob too.
        int rackAddr = t3.Devices.GroupDevices(0, 0, true, 0, 0);
        var rackBlob = t3.Devices.GetPluginState(-1);
        var t4 = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        t4.Devices.SetPluginState(-1, rackBlob);
        int un = t4.Devices.UngroupRack((int)DeviceFamily.Instrument, -1, out _);
        t4.Aurora.TryGetTableInfo(0, out var r0);
        yield return (rackAddr == -1 && t3.Devices.InstrumentKind == 3 && un >= 0 && r0.Hash == src0.Hash && r0.UseCustom,
            $"aurora tables: an Aurora in a rack chain keeps its table through the rack's state (group {rackAddr}, ungroup {un})");
    }

    // ---- T028: the sound ----
    private static IEnumerable<(bool, string)> Sound()
    {
        // The built-in Analog's last frame (harmonics 1/n up to 64), imported as a cycle,
        // sounds like the built-in at Position 1.
        var cycle = new float[Frame];
        double peak = 0;
        for (int i = 0; i < Frame; i++)
        {
            double s = 0, ph = (double)i / Frame;
            for (int n = 1; n <= 64; n++) s += 1.0 / n * Math.Sin(2 * Math.PI * n * ph);
            cycle[i] = (float)s; peak = Math.Max(peak, Math.Abs(s));
        }
        for (int i = 0; i < Frame; i++) cycle[i] = (float)(cycle[i] / peak);
        var builtin = RenderNote(48, t => Set(t, "position", 1f));
        var imported = RenderNote(48, t =>
        {
            Set(t, "position", 1f);
            var h = Build(cycle, 1, "analog-15");
            t.Aurora.SetTable(0, h, undoable: false); h.Dispose();
        });
        double rel = RelativeDb(builtin, imported);
        yield return (rel < -40, $"aurora tables: an imported copy of a built-in frame sounds like it at C3 ({rel:0} dB difference)");

        // A bright table at C7, Warp Off: what folds back stays 60 dB under the harmonics.
        var hi = RenderNote(96, t =>
        {
            Set(t, "cutoff", 1f); Set(t, "unison", 0f);
            var h = Build(AuroraFixtures.Morph(64), 64, "bright");
            t.Aurora.SetTable(0, h, undoable: false); h.Dispose();
        });
        double alias = AliasDb(hi, 440.0 * Math.Pow(2, (96 - 69) / 12.0));
        yield return (alias <= -60, $"aurora tables: a bright table at C7 does not fold back ({alias:0} dB alias energy vs harmonics)");
    }

    // ---- T029: project v29 ----
    private static IEnumerable<(bool, string)> Project(Dictionary<string, string> fx, string root)
    {
        var transport = new TransportState(120.0, 1.0, false, false);
        string bundle = Path.Combine(root, "p.nota");
        float[] a, b;
        string[] wavs;
        int warnCount;
        {
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var t1 = Chord(e);
            var t2 = Chord(e);
            foreach (var (t, o, file) in new[] { (t1, 0, "vowel-2s.flac"), (t1, 1, "table-64x2048.wav"), (t2, 0, "vowel-2s.flac") })
            {
                var h = BuildFile(fx[file]);
                t.Aurora.SetTable(o, h); h.Dispose();
            }
            Set(t1, "osc2on", 1f); Set(t1, "osc2level", 0.7f);
            t2.Aurora.SetSource(0, false);
            a = RenderSong(e);
            var w = new List<string>();
            var doc = ProjectService.Capture(e.Project(), transport, w);
            ProjectService.Save(doc, bundle, e.Audio);
            warnCount = w.Count;
            wavs = Directory.GetFiles(Path.Combine(bundle, "samples")).Select(Path.GetFileName).OfType<string>().ToArray();
        }
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(bundle, ProjectService.ManifestName)))!;
        yield return (json["formatVersion"]?.GetValue<int>() >= 31 && warnCount == 0, $"aurora tables: projects save as format 31 or later ({json["formatVersion"]})");
        yield return (wavs.Length == 2, $"aurora tables: two Auroras with the same table share one file ({wavs.Length} tables for 3 slots)");
        {
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var w = ProjectService.Apply(ProjectService.Load(bundle), e.Project(), bundle);
            b = RenderSong(e);
            e.Tracks.At(1)!.Aurora.TryGetTableInfo(0, out var s2);
            yield return (w.Count == 0 && s2 is { Frames: 16, UseCustom: false },
                $"aurora tables: reopening restores tables and sources ({w.Count} warnings)");
        }
        double res = ResidualDb(a, b);
        yield return (a.Length > 0 && res < -120, $"aurora tables: import → save → reopen renders bit-identically (residual {res:0} dBFS)");

        // A table file gone missing: the project opens, says so, and plays the built-in.
        foreach (var f in Directory.GetFiles(Path.Combine(bundle, "samples"))) File.Delete(f);
        {
            using var e = new Nota.Engine.Engine();
            var w = ProjectService.Apply(ProjectService.Load(bundle), e.Project(), bundle);
            e.Tracks.At(0)!.Aurora.TryGetTableInfo(0, out var m0);
            bool says = w.Any(x => x.Contains("Aurora Osc 1 table \"vowel-2s.flac\" is missing"));
            yield return (says && m0 is { Missing: true, Frames: 0, UseCustom: false } && m0.Name == "vowel-2s.flac",
                $"aurora tables: a missing table warns and plays the built-in ({w.Count} warnings: {w.FirstOrDefault()})");
            // Saving again keeps the name, so the warning repeats until the table is imported again.
            string again = Path.Combine(root, "p2.nota");
            ProjectService.Save(ProjectService.Capture(e.Project(), transport, new List<string>()), again, e.Audio);
            using var e2 = new Nota.Engine.Engine();
            var w2 = ProjectService.Apply(ProjectService.Load(again), e2.Project(), again);
            yield return (w2.Count(x => x.Contains("is missing")) == 3, $"aurora tables: a re-saved project still names its missing tables ({w2.Count})");
        }

        // A v27 project (before custom tables) loads as it did and migrates.
        {
            using var e = new Nota.Engine.Engine();
            Chord(e);
            string old = Path.Combine(root, "v27.nota");
            ProjectService.Save(ProjectService.Capture(e.Project(), transport, new List<string>()), old, e.Audio);
            string mf = Path.Combine(old, ProjectService.ManifestName);
            var node = JsonNode.Parse(File.ReadAllText(mf))!.AsObject();
            node["formatVersion"] = 27;
            File.WriteAllText(mf, node.ToJsonString());
            var doc = ProjectService.Load(old);
            using var e2 = new Nota.Engine.Engine();
            var w = ProjectService.Apply(doc, e2.Project(), old);
            var track = e2.Tracks.At(0)!;
            track.Aurora.TryGetTableInfo(0, out var v0);
            yield return (doc.FormatVersion == ProjectService.CurrentFormatVersion && w.Count == 0 && v0.Frames == 0
                          && track.Devices.GetPluginState(-1).Length == Params * 4,
                $"aurora tables: a v27 project loads unchanged and migrates to the current format ({doc.FormatVersion})");
        }
    }

    // ---- T030: presets ----
    private static IEnumerable<(bool, string)> Presets(Dictionary<string, string> fx)
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        var h = BuildFile(fx["table-64x2048.wav"]);
        t.Aurora.SetTable(1, h); h.Dispose();
        var frames = t.Aurora.ReadTable(1);
        var samples = new SampleProvenance(e.Tracks);
        var doc = PresetService.Capture(t, e.Audio, samples, -1, "Mine")!;
        yield return (doc.AuroraTables is { Count: 1 } && doc.AuroraTables[0] is { Osc: 1, Frames: 64 },
            $"aurora tables: a user preset carries its table ({doc.AuroraTables?.Count ?? 0})");
        string json = System.Text.Json.JsonSerializer.Serialize(doc);
        var back = System.Text.Json.JsonSerializer.Deserialize<PresetDocument>(json)!;

        var t2 = e.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        PresetService.ApplyInPlace(back, t2, e.History, samples, -1);
        t2.Aurora.TryGetTableInfo(1, out var i1);
        yield return (i1 is { Frames: 64, UseCustom: true } && t2.Aurora.ReadTable(1).AsSpan().SequenceEqual(frames),
            "aurora tables: applying it restores the frames exactly");
        e.History.Undo();
        t2.Aurora.TryGetTableInfo(1, out var i2);
        yield return (i2.Frames == 0, "aurora tables: the preset apply is one undo step");
        e.History.Redo();

        var cat = new FactoryPresetCatalog();
        var factories = cat.All().Where(p => p.IsInstrument && p.BuiltinKind == 5 && p.DisplayName != "Init").Take(1).ToList();
        string warn = factories.Count == 0 ? "none" : cat.ApplyInPlace(t2, e.History, samples, factories[0].Id!, -1);
        t2.Aurora.TryGetTableInfo(1, out var i3);
        yield return (factories.Count == 1 && warn.Length == 0 && i3.Frames == 0 && !i3.UseCustom,
            $"aurora tables: a factory preset plays the built-in tables ({(factories.Count == 1 ? factories[0].DisplayName : "none")})");
    }

    // ---- T047: live follow ----
    private static IEnumerable<(bool, string)> Scope(Dictionary<string, string> fx)
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        Set(t, "lfo1rate", 0.5f); Set(t, "lfo1depth", 1f); Set(t, "mtx2_2", 1f); Set(t, "position", 0.5f);
        var sc = new float[6];
        Render(e, 512);
        t.ReadInstrumentScope(sc);
        yield return (sc[0] == -1f && sc[1] == -1f && sc[2] == 0f, $"aurora tables: with no note the scope says none ({sc[0]}, serial {sc[2]})");
        e.Midi.NoteOn(t, 60, 0.8f);
        float lo = 2, hi = -2;
        bool inRange = true;
        for (int k = 0; k < 100; k++)   // about a second in 10 ms steps
        {
            Render(e, 480);
            t.ReadInstrumentScope(sc);
            lo = Math.Min(lo, sc[0]); hi = Math.Max(hi, sc[0]);
            inRange &= sc[0] is >= 0 and <= 1 && sc[1] is >= 0 and <= 1;
        }
        yield return (inRange && hi - lo > 0.5 && sc[4] >= 1, $"aurora tables: a held note's played position moves with the LFO ({lo:0.00}..{hi:0.00})");
        var h = BuildFile(fx["cycle-2048.wav"]);
        t.Aurora.SetTable(1, h, undoable: false); h.Dispose();
        t.ReadInstrumentScope(sc);
        t.Aurora.TryGetTableInfo(1, out var info);
        yield return (sc[3] > 0 && sc[3] == (info.Serial & 0xFFFFFF), $"aurora tables: the scope carries the table serial ({sc[3]})");
        float srcOn = sc[5];
        t.Aurora.SetSource(1, false);
        t.ReadInstrumentScope(sc);
        yield return (srcOn == 2f && sc[5] == 0f, $"aurora tables: the scope says which oscillators play their imported table ({srcOn} → {sc[5]})");
        e.Midi.NoteOff(t, 60);
    }

    // ---- helpers ----
    private static AuroraWavetable Build(float[] frames, int count, string name)
    {
        var result = AuroraWavetable.FromFrames(frames, count, name, 0, out var table);
        return table ?? throw new InvalidOperationException($"Could not build {name} ({result}).");
    }

    private static AuroraWavetable BuildFile(string path)
    {
        var result = AuroraWavetable.Build(path, out var table);
        return table ?? throw new InvalidOperationException($"Could not build {path} ({result}).");
    }

    private static float[] Saw64() => AuroraFixtures.Saw(Frame, 1);

    private static void Render(Nota.Engine.Engine e, int frames)
    {
        var buf = new float[frames * 2];
        e.RenderOffline(buf, frames, Sr);
    }

    private static Track Chord(Nota.Engine.Engine e)
    {
        var t = e.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        int clip = t.Clips.AddMidi(0, 4);
        t.Clips.SetNotes(clip, new[] { new MidiNote(48, 0, 4, 0.8f), new MidiNote(60, 0, 4, 0.7f), new MidiNote(67, 0, 4, 0.7f) });
        return t;
    }

    private static float[] RenderSong(Nota.Engine.Engine e)
    {
        const int frames = 2 * Sr, block = 512;
        var buf = new float[frames * 2];
        var chunk = new float[block * 2];
        e.Transport.Seek(0);
        e.Transport.Play();
        for (int done = 0; done < frames; done += block)
        {
            e.RenderOffline(chunk, block, Sr);
            Array.Copy(chunk, 0, buf, done * 2, Math.Min(block, frames - done) * 2);
        }
        e.Transport.Stop();
        return buf;
    }

    private static float[] RenderChord(Action<Track>? setup)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var t = Chord(e);
        Set(t, "unison", 0.5f); Set(t, "unispread", 0.6f);
        setup?.Invoke(t);
        return RenderSong(e);
    }

    private static float[] RenderNote(int pitch, Action<Track> setup)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var t = e.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        Set(t, "unison", 0f); Set(t, "cutoff", 1f); Set(t, "fxreverb", 0f); Set(t, "fxchorus", 0f);
        Set(t, "attack", 0f); Set(t, "sustain", 1f);
        setup(t);
        int clip = t.Clips.AddMidi(0, 4);
        t.Clips.SetNotes(clip, new[] { new MidiNote(pitch, 0, 4, 0.8f) });
        return RenderSong(e);
    }

    private static void Set(Track t, string id, float v)
    {
        int n = t.Devices.GetPluginParameterCount(-1);
        for (int i = 0; i < n; i++)
            if (t.Devices.GetPluginParameterId(-1, i) == id) { t.Devices.SetPluginParameter(-1, i, v); return; }
        throw new InvalidOperationException($"Aurora has no parameter '{id}'");
    }

    private static double ResidualDb(float[] a, float[] b)
    {
        if (a.Length != b.Length || a.Length == 0) return 0;
        double worst = 0;
        for (int i = 0; i < a.Length; i++) worst = Math.Max(worst, Math.Abs(a[i] - b[i]));
        return 20 * Math.Log10(Math.Max(worst, 1e-12));
    }

    // Energy of the difference relative to the reference, over the steady second half.
    private static double RelativeDb(float[] reference, float[] x)
    {
        double e = 0, d = 0;
        for (int i = reference.Length / 2; i < reference.Length; i++) { e += reference[i] * reference[i]; d += (x[i] - reference[i]) * (x[i] - reference[i]); }
        return 10 * Math.Log10(Math.Max(d, 1e-30) / Math.Max(e, 1e-30));
    }

    // Energy away from the harmonics of f0 against the energy on them: a windowed DFT of the
    // left channel's steady part, bins within ±3 of a harmonic counted as harmonic.
    private static double AliasDb(float[] stereo, double f0)
    {
        const int n = 32768;
        int start = Sr;   // frame Sr / 2: half a second into the held note
        var x = new double[n];
        for (int i = 0; i < n; i++)
        {
            double w = 0.35875 - 0.48829 * Math.Cos(2 * Math.PI * i / n) + 0.14128 * Math.Cos(4 * Math.PI * i / n) - 0.01168 * Math.Cos(6 * Math.PI * i / n);
            x[i] = stereo[start + 2 * i] * w;
        }
        var re = (double[])x.Clone(); var im = new double[n];
        Fft(re, im);
        double harm = 0, other = 0, binHz = (double)Sr / n;
        for (int k = 1; k < n / 2; k++)
        {
            double p = re[k] * re[k] + im[k] * im[k];
            double hz = k * binHz, nearest = Math.Round(hz / f0) * f0;
            if (nearest >= f0 && Math.Abs(hz - nearest) <= 4 * binHz) harm += p; else other += p;
        }
        return 10 * Math.Log10(Math.Max(other, 1e-30) / Math.Max(harm, 1e-30));
    }

    private static void Fft(double[] re, double[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len;
            for (int i = 0; i < n; i += len)
                for (int k = 0; k < len / 2; k++)
                {
                    double wr = Math.Cos(ang * k), wi = Math.Sin(ang * k);
                    double ur = re[i + k], ui = im[i + k];
                    double vr = re[i + k + len / 2] * wr - im[i + k + len / 2] * wi;
                    double vi = re[i + k + len / 2] * wi + im[i + k + len / 2] * wr;
                    re[i + k] = ur + vr; im[i + k] = ui + vi;
                    re[i + k + len / 2] = ur - vr; im[i + k + len / 2] = ui - vi;
                }
        }
    }
}
