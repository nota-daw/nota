// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// EQ-8 band labels and notes (specs/049, #135): each band keeps a label and a note, cleaned to
// their limits; an edit is one undo step; they ride on the device's state through a project, a
// user preset, a device duplicate and a track duplicate; a factory preset / Init clears them; a
// plain EQ-8 still saves no state; MCP reads them; and the sound is bit-identical with or
// without them. Also runnable alone: `--eq-labels`.

using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class EqLabelTests
{
    private const int Eq8Kind = 0, LabelsP = 62, Rate = 44100;

    public static IEnumerable<(bool, string)> Run()
    {
        var tmp = new List<string>();
        try
        {
            foreach (var r in Text()) yield return r;
            foreach (var r in Undo()) yield return r;
            foreach (var r in Copies()) yield return r;
            foreach (var r in Project()) yield return r;
            foreach (var r in Presets()) yield return r;
            foreach (var r in DynamicEqPresets()) yield return r;
            foreach (var r in Sound(tmp)) yield return r;
        }
        finally { foreach (var f in tmp) try { File.Delete(f); } catch (IOException) { } }
    }

    private static (Nota.Engine.Engine E, Track T, int D) NewEq()
    {
        var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddAudio();
        return (e, t, t.Devices.AddAudioEffectIndex(Eq8Kind));
    }

    private static string L(Track t, int d, int b) => t.Devices.GetEqBandText(d, b, 0);
    private static string N(Track t, int d, int b) => t.Devices.GetEqBandText(d, b, 1);

    private static IEnumerable<(bool, string)> Text()
    {
        var (e, t, d) = NewEq();
        using var _ = e;
        yield return (t.Devices.GetAudioEffectParameterCount(d) == 75
                      && t.Devices.GetAudioEffectParameterName(d, LabelsP) == "Labels"
                      && t.Devices.GetAudioEffectParameter(d, LabelsP) == 1f
                      && t.Devices.GetAudioEffectState(d).Length == 0 && L(t, d, 0) == "",
            "EQ-8 exposes 75 params including Labels (on by default); a fresh EQ-8 has no labels and saves no state");

        bool set = t.Devices.SetEqBandText(d, 3, "  Resonance ", "Narrow cut for the ring.\nDon't go past −6 dB.");
        yield return (set && L(t, d, 3) == "Resonance" && N(t, d, 3) == "Narrow cut for the ring.\nDon't go past −6 dB."
                      && L(t, d, 2) == "",
            $"a band takes a label (trimmed) and a multiline note: \"{L(t, d, 3)}\"");

        t.Devices.SetEqBandText(d, 0, "Гул\nснизу\tи", "");
        string longLabel = new string('x', 40), longNote = new string('n', 2500);
        t.Devices.SetEqBandText(d, 1, longLabel, longNote);
        yield return (L(t, d, 0) == "Гул снизу и" && L(t, d, 1).Length == 24 && N(t, d, 1).Length == 2000,
            $"labels keep Cyrillic, turn line breaks into spaces (\"{L(t, d, 0)}\") and stop at 24 characters, notes at 2000");

        t.Devices.SetEqBandText(d, 2, " x ", "  - indented\nlast line\n\n");
        string exact = N(t, d, 2);
        t.Devices.SetEqBandText(d, 2, "", " \n ");
        yield return (exact == "  - indented\nlast line\n\n" && N(t, d, 2) == "",
            "a note is kept exactly (leading spaces, blank lines) and a blank note is empty");

        bool same = t.Devices.SetEqBandText(d, 3, "Resonance", N(t, d, 3));
        bool bad = t.Devices.SetEqBandText(d, 8, "x", "") || t.Devices.SetEqBandText(d, -1, "x", "");
        int other = t.Devices.AddAudioEffectIndex(3);   // a Delay
        bool notEq = t.Devices.SetEqBandText(other, 0, "x", "");
        yield return (!same && !bad && !notEq && L(t, other, 0) == "",
            "the same text changes nothing; bands outside 1–8 and other devices are refused");

        string summary = t.Devices.GetAudioEffectText(d, 0);
        yield return (summary.Contains("B4 label \"Resonance\"") && summary.Contains("note \"Narrow cut"),
            "the device text (MCP) lists the labels and notes");
    }

    private static IEnumerable<(bool, string)> Undo()
    {
        var (e, t, d) = NewEq();
        using var _ = e;
        var samples = new SampleProvenance(e.Tracks);
        t.Devices.SetEqBandText(d, 2, "Mud", "");
        t.Devices.SetEqBandText(d, 2, "Mud", "200 Hz build-up");
        bool u1 = e.History.Undo();
        bool afterOne = L(t, d, 2) == "Mud" && N(t, d, 2) == "";
        bool u2 = e.History.Undo();
        bool afterTwo = L(t, d, 2) == "" && t.Devices.GetAudioEffectState(d).Length == 0;
        bool r = e.History.Redo() && e.History.Redo();
        yield return (u1 && afterOne && u2 && afterTwo && r && N(t, d, 2) == "200 Hz build-up",
            "each label or note edit is one undo step, and redo brings it back");

        // A band param edit in between keeps its own step.
        t.Devices.SetAudioEffectParameter(d, 2 * 5 + 2, 250f);
        t.Devices.SetEqBandText(d, 2, "Mud 250", "200 Hz build-up");
        e.History.Undo();
        yield return (L(t, d, 2) == "Mud" && t.Devices.GetAudioEffectParameter(d, 2 * 5 + 2) == 250f,
            "undoing a label leaves the band's params as they are");

        // A preset applied in place is one step, its labels with its params (63 params: one gesture).
        var preset = new PresetDocument { Type = "builtin-effect", BuiltinKind = Eq8Kind, NamedParams = new() { ["Labels"] = 1f },
            BandText = [new PresetBandText { Band = 1, Label = "Low", Note = "" }] };
        Nota.Application.Editing.PresetEdit.Apply(t, e.Mixer, e.History, PresetSurfaceKind.Effect, d, "", "",
            () => PresetService.ApplyInPlace(preset, t, e.History, samples, d));
        bool applied = L(t, d, 0) == "Low" && L(t, d, 2) == "" && t.Devices.GetAudioEffectParameter(d, 2 * 5 + 2) != 250f;
        yield return (applied && e.History.Undo() && L(t, d, 2) == "Mud" && L(t, d, 0) == "" && t.Devices.GetAudioEffectParameter(d, 2 * 5 + 2) == 250f,
            $"one undo takes back a preset's labels with its params (\"{L(t, d, 2)}\")");
    }

    private static IEnumerable<(bool, string)> Copies()
    {
        var (e, t, d) = NewEq();
        using var _ = e;
        t.Devices.SetEqBandText(d, 5, "Air", "Gentle lift");
        int dd = t.Devices.DuplicateAudioEffect(d);
        var t2 = e.Tracks.Duplicate(t);
        int d2 = -1;
        for (int i = 0; t2 is not null && i < t2.Devices.AudioEffectCount; i++)
            if (t2.Devices.GetAudioEffectBuiltinKind(i) == Eq8Kind) { d2 = i; break; }
        yield return (dd >= 0 && L(t, dd, 5) == "Air" && N(t, dd, 5) == "Gentle lift" && d2 >= 0 && L(t2!, d2, 5) == "Air",
            "a duplicated device and a duplicated track keep the labels and notes");
        t.Devices.SetEqBandText(dd, 5, "Copy", "");
        yield return (L(t, d, 5) == "Air", "editing the copy leaves the original alone");
    }

    private static IEnumerable<(bool, string)> Project()
    {
        var (e, t, d) = NewEq();
        using var _ = e;
        for (int b = 0; b < 8; b++) t.Devices.SetEqBandText(d, b, $"Band {b + 1} ✓", $"Line one of {b + 1}\nЛиния два");
        t.Devices.SetAudioEffectParameter(d, LabelsP, 0f);
        var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-eql-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            ProjectService.Save(doc, dir, e.Audio);
            doc = ProjectService.Load(dir);
            using var back = new Nota.Engine.Engine();
            ProjectService.Apply(doc, back.Project(), dir);
            Track? bt = null;
            for (int i = 0; i < back.Tracks.Count; i++)
                if (back.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == TrackKind.Audio) { bt = back.Tracks.At(i); break; }
            bool all = bt is not null;
            for (int b = 0; b < 8 && all; b++)
                all = L(bt!, 0, b) == L(t, d, b) && N(bt!, 0, b) == N(t, d, b);
            yield return (all && bt!.Devices.GetAudioEffectParameter(0, LabelsP) == 0f
                          && bt.Devices.GetAudioEffectState(0).AsSpan().SequenceEqual(t.Devices.GetAudioEffectState(d)),
                "all eight labels and notes and the Labels switch come back byte-identical from a saved project");

            // An EQ-8 saved before labels: 62 params, no state.
            var dev = doc.Tracks.SelectMany(tr => tr.Devices).First(x => x.BuiltinKind == Eq8Kind);
            dev.Params = dev.Params[..62];
            dev.State = null;
            using var old = new Nota.Engine.Engine();
            ProjectService.Apply(doc, old.Project(), dir);
            Track? ot = null;
            for (int i = 0; i < old.Tracks.Count; i++)
                if (old.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == TrackKind.Audio) { ot = old.Tracks.At(i); break; }
            yield return (ot is not null && L(ot, 0, 0) == "" && ot.Devices.GetAudioEffectParameter(0, LabelsP) == 1f,
                "an older project opens with no labels and Labels on");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static IEnumerable<(bool, string)> Presets()
    {
        var (e, t, d) = NewEq();
        using var _ = e;
        var samples = new SampleProvenance(e.Tracks);
        t.Devices.SetEqBandText(d, 1, "Body", "Warmth around 300 Hz");
        t.Devices.SetAudioEffectParameter(d, 1 * 5 + 3, 3f);
        t.Devices.SetAudioEffectParameter(d, 72, 2f);   // Solo Band 2 active during save must NOT be captured
        var doc = PresetService.Capture(t, e.Audio, samples, d, "Vocal");
        yield return (doc?.BandText is { Count: 1 } bt && bt[0].Band == 2 && bt[0].Label == "Body"
                      && doc.NamedParams is not null && !doc.NamedParams.ContainsKey("Solo Band"),
            "a user preset of an EQ-8 saves its band labels and notes without capturing Solo Band");

        // Through the file format, then onto a new EQ-8 and in place onto another one.
        string json = System.Text.Json.JsonSerializer.Serialize(doc);
        var loaded = System.Text.Json.JsonSerializer.Deserialize<PresetDocument>(json)!;
        var t2 = e.Tracks.AddAudio();
        PresetService.Apply(loaded, e.Tracks, e.History, samples, t2);
        int nd = t2.Devices.AudioEffectCount - 1;
        int other = t2.Devices.AddAudioEffectIndex(Eq8Kind);
        t2.Devices.SetEqBandText(other, 6, "Old", "left over");
        PresetService.ApplyInPlace(loaded, t2, e.History, samples, other);
        yield return (L(t2, nd, 1) == "Body" && N(t2, nd, 1) == "Warmth around 300 Hz"
                      && L(t2, other, 1) == "Body" && L(t2, other, 6) == "",
            "loading it, new or in place, gives the EQ-8 exactly the preset's labels");

        // A preset without labels (a factory one) and Init clear them.
        var plain = new PresetDocument { Type = "builtin-effect", BuiltinKind = Eq8Kind, NamedParams = new() };
        PresetService.ApplyInPlace(plain, t, e.History, samples, d);
        bool clearedByPreset = L(t, d, 1) == "";
        t.Devices.SetEqBandText(d, 4, "Again", "");
        PresetService.ResetInPlace(t, e.History, samples, d, false);
        yield return (clearedByPreset && L(t, d, 4) == "", "a factory preset and Init clear the labels");

        var tools = new Nota.Mcp.Tools.DeviceTools(e.Tracks, e.Mixer, e.History, new SyncDispatch(), new NoRefresh());
        var band = tools.SetEq8Band(t.Id, d, 3, label: "Presence", note: "Keep it subtle").GetAwaiter().GetResult();
        yield return (band.Label == "Presence" && band.Note == "Keep it subtle" && L(t, d, 2) == "Presence",
            "MCP set_eq8_band sets a band's label and note, and read_eq8 reads them back");

        float freqBefore = t.Devices.GetAudioEffectParameter(d, 2 * 5 + 2);
        bool refused = false;
        try { tools.SetEq8Band(t.Id, d, 3, label: "Changed", freqHz: 5000, slope: 19).GetAwaiter().GetResult(); }
        catch (ArgumentException) { refused = true; }
        yield return (refused && L(t, d, 2) == "Presence" && t.Devices.GetAudioEffectParameter(d, 2 * 5 + 2) == freqBefore,
            "a refused set_eq8_band (bad slope) changes neither the text nor the params");
    }

    private static IEnumerable<(bool, string)> DynamicEqPresets()
    {
        using var e = new Nota.Engine.Engine();
        var samples = new SampleProvenance(e.Tracks);
        var t = e.Tracks.AddAudio();
        int d = t.Devices.AddAudioEffectIndex(13);
        t.Devices.SetEqBandText(d, 2, "Box Cut", "Tame 300 Hz room buildup.");
        t.Devices.SetAudioEffectParameter(d, 82, 3f);   // Solo active during save must NOT be captured
        var doc = PresetService.Capture(t, e.Audio, samples, d, "User DynEq");
        yield return (doc?.BandText is { Count: 1 } bt && bt[0].Band == 3 && bt[0].Label == "Box Cut"
                      && doc.NamedParams is not null && !doc.NamedParams.ContainsKey("Solo"),
            "Dynamic EQ-8 user preset captures band labels and notes without capturing Solo");

        int d2 = t.Devices.AddAudioEffectIndex(13);
        t.Devices.SetEqBandText(d2, 4, "Old", "stale");
        PresetService.ApplyInPlace(doc!, t, e.History, samples, d2);
        bool loadedOk = L(t, d2, 2) == "Box Cut" && N(t, d2, 2) == "Tame 300 Hz room buildup." && L(t, d2, 4) == "";
        PresetService.ResetInPlace(t, e.History, samples, d2, false);
        yield return (loadedOk && L(t, d2, 2) == "",
            "Dynamic EQ-8 ApplyInPlace restores band text and Init clears it");

        var tools = new Nota.Mcp.Tools.DeviceTools(e.Tracks, e.Mixer, e.History, new SyncDispatch(), new NoRefresh());
        var b = tools.SetDynamicEqBand(t.Id, d, 4, autoThresh: true, kneeDb: 12, label: "Ess", note: "De-ess vocal").GetAwaiter().GetResult();
        var read = tools.ReadDynamicEq(t.Id, d).GetAwaiter().GetResult();
        yield return (b.AutoThresh && Math.Abs(b.KneeDb - 12) < 0.05 && b.Label == "Ess" && read.Bands[3].Note == "De-ess vocal",
            "MCP set_dynamic_eq_band sets AutoThresh, Knee, Label, Note and read_dynamic_eq reports them");
    }

    private static IEnumerable<(bool, string)> Sound(List<string> tmp)
    {
        var path = Path.Combine(Path.GetTempPath(), $"nota-eql-{Guid.NewGuid():N}.wav");
        int n = Rate * 2;
        var x = new float[n * 2];
        for (int i = 0; i < n; i++) x[2 * i] = x[2 * i + 1] = (float)(0.25 * Math.Sin(2 * Math.PI * 220 * i / Rate) + 0.1 * Math.Sin(2 * Math.PI * 3100 * i / Rate));
        using (var w = new Nota.Infrastructure.WavWriter(path, Rate, 2, WavBitDepth.Float32)) w.WriteFrames(x, n);
        tmp.Add(path);

        float[] RenderWith(bool labelled)
        {
            using var e = new Nota.Engine.Engine();
            var t = e.Tracks.AddAudio();
            t.Clips.AddAudio(path, 0.0);
            int d = t.Devices.AddAudioEffectIndex(Eq8Kind);
            t.Devices.SetAudioEffectParameter(d, 1 * 5 + 3, 6f);   // band 2 bell +6 dB, so the EQ does something
            if (labelled)
            {
                for (int b = 0; b < 8; b++) t.Devices.SetEqBandText(d, b, $"B{b}", "note");
                t.Devices.SetAudioEffectParameter(d, LabelsP, 0f);
            }
            var buf = new float[16384 * 2];
            e.Transport.Seek(0); e.Transport.Play(); e.RenderOffline(buf, 16384, sampleRate: null); e.Transport.Stop();
            return buf;
        }
        var plain = RenderWith(false);
        var labelled = RenderWith(true);
        yield return (plain.AsSpan().SequenceEqual(labelled) && plain.Any(v => Math.Abs(v) > 0.01f),
            "labels, notes and the Labels switch leave the sound bit-identical");
    }
}
