// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The demo song (nota#124, specs/122-demo-project): what DemoProject.Apply builds — tracks,
// instruments, factory presets, the kit, clips, sections, scenes, the mix and its automation —
// that it opens with nothing to undo, that a kit that can't be rendered leaves only the drums
// out, that it plays (every section heard, every part heard on its own, nothing clipping), and
// that it saves and reloads unchanged.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --demo`.

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class DemoProjectTests
{
    private const int DrumRack = 4, Volt = 6, Pentad = 14, Keys = 16;
    private const int OfflineRate = 44100;
    private static readonly string[] Parts = { "Drums", "Bass", "Keys", "Pad", "Lead" };

    // Pitch classes of A natural minor: A B C D E F G.
    private static readonly HashSet<int> AMinor = new() { 9, 11, 0, 2, 4, 5, 7 };

    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in Build()) yield return r;
        foreach (var r in WithoutKit()) yield return r;
        foreach (var r in Plays()) yield return r;
        foreach (var r in RoundTrip()) yield return r;
    }

    private static NotaEngine Open(out string warning)
    {
        var eng = new NotaEngine();
        warning = DemoProject.Apply(eng, new FactoryPresetCatalog(), new DrumKitService());
        return eng;
    }

    // The song's tracks by name (groups and returns included).
    private static Dictionary<string, NotaTrackInfo> ByName(IAudioEngine eng)
    {
        var all = new Dictionary<string, NotaTrackInfo>();
        for (int i = 0; i < eng.TrackCount; i++)
            if (eng.TryGetTrackInfo(i, out var t)) all[eng.GetTrackName(t.Id)] = t;
        return all;
    }

    private static List<string> ClipNames(IAudioEngine eng, int track)
        => Enumerable.Range(0, eng.TryGetTrackInfo(IndexOf(eng, track), out var t) ? t.ClipCount : 0)
            .Select(c => eng.GetClipName(track, c)).ToList();

    private static int IndexOf(IAudioEngine eng, int trackId)
    {
        for (int i = 0; i < eng.TrackCount; i++)
            if (eng.TryGetTrackInfo(i, out var t) && t.Id == trackId) return i;
        return -1;
    }

    private static double SongEnd => DemoProject.Sections[^1].StartBeat + DemoProject.Sections[^1].LengthBeats;

    // Checks shared by the freshly built song and its reloaded copy.
    private static IEnumerable<(bool, string)> Shape(IAudioEngine eng, string tag)
    {
        var tracks = ByName(eng);
        var missing = Parts.Concat(new[] { "Rhythm", "Reverb", "Delay" }).Where(n => !tracks.ContainsKey(n)).ToList();
        yield return (missing.Count == 0 && tracks.Count == 8,
            missing.Count == 0 ? $"{tag}: five parts, the Rhythm group and two returns ({tracks.Count} tracks)"
                : $"{tag}: missing {string.Join(", ", missing)}");
        if (missing.Count > 0) yield break;

        var order = new List<string>();
        for (int i = 0; i < eng.TrackCount; i++)
            if (eng.TryGetTrackInfo(i, out var t) && !t.IsGroup && !t.IsReturn) order.Add(eng.GetTrackName(t.Id));
        yield return (order.SequenceEqual(Parts), $"{tag}: parts in order {string.Join(" · ", order)}");

        int drums = tracks["Drums"].Id, bass = tracks["Bass"].Id, keys = tracks["Keys"].Id, pad = tracks["Pad"].Id, lead = tracks["Lead"].Id;
        yield return (eng.TrackInstrumentKind(drums) == DrumRack && eng.TrackInstrumentKind(bass) == Volt
                      && eng.TrackInstrumentKind(keys) == Keys && eng.TrackInstrumentKind(pad) == Pentad
                      && eng.TrackInstrumentKind(lead) == Volt,
            $"{tag}: Drum Rack, Nota Volt, Nota Keys, Nota Pentad and Nota Volt");
        string kit = new DrumKitService().Identify(eng, drums);
        yield return (kit == DemoProject.Kit, $"{tag}: the drums are the factory kit '{kit}'");

        var expected = new[]
        {
            (bass, DemoProject.BassPreset), (keys, DemoProject.KeysPreset), (pad, DemoProject.PadPreset), (lead, DemoProject.LeadPreset),
        };
        var badTags = expected.Where(x =>
        {
            var info = eng.PresetTagInfo(eng.DevicePresetTag(x.Item1, PresetSurface.Instrument, -1));
            return info is null || info.Id != x.Item2 || eng.DevicePresetModified(x.Item1, PresetSurface.Instrument, -1) != 0;
        }).Select(x => x.Item2).ToList();
        yield return (badTags.Count == 0, badTags.Count == 0 ? $"{tag}: every instrument shows its factory preset, unmodified"
            : $"{tag}: preset not shown or modified: {string.Join(", ", badTags)}");

        int group = tracks["Rhythm"].Id;
        yield return (tracks["Rhythm"].IsGroup && tracks["Drums"].GroupId == group && tracks["Bass"].GroupId == group
                      && new[] { "Keys", "Pad", "Lead" }.All(n => tracks[n].GroupId == -1),
            $"{tag}: Drums and Bass sit in the Rhythm group, the rest at the top level");
        yield return (eng.TrackReturnIndex(tracks["Reverb"].Id) == 0 && eng.TrackReturnIndex(tracks["Delay"].Id) == 1
                      && eng.TrackDeviceBuiltinKind(tracks["Reverb"].Id, 0) == 2 && eng.TrackDeviceBuiltinKind(tracks["Delay"].Id, 0) == 3,
            $"{tag}: returns A \"Reverb\" and B \"Delay\", as in a new project");
        yield return (eng.GetTrackSend(keys, 0) > 0 && eng.GetTrackSend(pad, 0) > 0 && eng.GetTrackSend(lead, 0) > 0
                      && eng.GetTrackSend(lead, 1) > 0 && eng.GetTrackSend(drums, 0) == 0 && eng.GetTrackSend(bass, 0) == 0,
            $"{tag}: keys, pad and lead send to the reverb, the lead to the delay, the rhythm stays dry");

        var clips = new Dictionary<string, string>
        {
            ["Drums"] = "Hats,Beat,Full beat,Hats", ["Bass"] = "Bass,Bass,Bass", ["Keys"] = "Chords,Chords,Chords,Chords",
            ["Pad"] = "Pad,Pad,Pad,Pad", ["Lead"] = "Hook,Hook",
        };
        var badClips = clips.Where(c => string.Join(",", ClipNames(eng, tracks[c.Key].Id)) != c.Value)
            .Select(c => $"{c.Key}: {string.Join(",", ClipNames(eng, tracks[c.Key].Id))}").ToList();
        yield return (badClips.Count == 0, badClips.Count == 0 ? $"{tag}: every part has its named clips"
            : $"{tag}: clips differ — {string.Join(" · ", badClips)}");

        // Clips stay inside the song, notes inside their clips; the melodic parts keep to A minor
        // and the drums play only pads the kit has.
        double end = 0;
        var outside = new List<string>();
        var offKey = new List<string>();
        var pads = Enumerable.Range(0, eng.RackChainCount(drums)).Select(c => eng.RackChainTriggerNote(drums, c)).ToHashSet();
        int notes = 0;
        foreach (var name in Parts)
        {
            int id = tracks[name].Id;
            for (int c = 0; c < tracks[name].ClipCount; c++)
            {
                if (!eng.TryGetClipInfo(id, c, out var ci) || !ci.IsMidi) { outside.Add($"{name}#{c} not MIDI"); continue; }
                end = Math.Max(end, ci.StartBeat + ci.LengthBeats);
                foreach (var n in eng.GetClipNotes(id, c))
                {
                    notes++;
                    if (n.StartBeat < 0 || n.StartBeat + n.LengthBeats > ci.LengthBeats + 1e-9) outside.Add($"{name}#{c}@{n.StartBeat}");
                    bool fits = name == "Drums" ? pads.Contains(n.Pitch) : AMinor.Contains(n.Pitch % 12);
                    if (!fits) offKey.Add($"{name}:{n.Pitch}");
                }
            }
        }
        yield return (outside.Count == 0 && Math.Abs(end - SongEnd) < 1e-9,
            outside.Count == 0 ? $"{tag}: {notes} notes, all inside their clips; the arrangement ends at beat {end} (song end {SongEnd})"
                : $"{tag}: outside their clips: {string.Join(", ", outside.Take(5))}");
        yield return (offKey.Count == 0, offKey.Count == 0 ? $"{tag}: every melodic note is in A minor, every drum note hits a pad"
            : $"{tag}: wrong notes: {string.Join(", ", offKey.Distinct().Take(8))}");

        var sections = eng.Sections;
        bool contiguous = sections.Count == 4 && sections[0].StartBeat == 0
            && Enumerable.Range(1, sections.Count - 1)
                .All(i => Math.Abs(sections[i].StartBeat - (sections[i - 1].StartBeat + sections[i - 1].LengthBeats)) < 1e-9);
        yield return (contiguous && sections.Select(s => s.Name).SequenceEqual(DemoProject.Scenes),
            $"{tag}: sections {string.Join(" · ", sections.Select(s => $"{s.Name} {s.StartBeat}+{s.LengthBeats}"))}");

        var scenes = Enumerable.Range(0, DemoProject.Scenes.Count).Select(s => eng.GetSceneName(s)).ToList();
        bool Filled(int track, int scene) => eng.GetSessionNotes(track, scene).Length > 0;
        var slots = Enumerable.Range(0, scenes.Count).Select(s => Parts.Count(p => Filled(tracks[p].Id, s))).ToList();
        yield return (eng.SceneCount >= 4 && scenes.SequenceEqual(DemoProject.Scenes) && slots.SequenceEqual(new[] { 2, 4, 5, 4 }),
            $"{tag}: scenes {string.Join(" · ", scenes.Select((n, i) => $"{n} ({slots[i]} parts)"))}");

        bool lane = eng.AutomationLaneCount(pad) == 1 && eng.AutomationLaneInfo(pad, 0).Target == AutomationTarget.Volume
            && eng.GetAutomationPoints(pad, 0) is { Length: 2 } pts && pts[0].Value == 0f
            && Math.Abs(pts[1].Value - VolumeOf(eng, pad)) < 1e-6;
        yield return (lane, $"{tag}: the pad fades in on its Volume lane to its fader level");

        yield return (eng.PanLaw == PanLaw.Stereo, $"{tag}: the Stereo pan law of a new project");
    }

    private static float VolumeOf(IAudioEngine eng, int trackId)
        => eng.TryGetTrackInfo(IndexOf(eng, trackId), out var t) ? t.Volume : float.NaN;

    private static IEnumerable<(bool, string)> Build()
    {
        using var eng = Open(out string warning);
        yield return (warning.Length == 0, warning.Length == 0 ? "demo: built from the app's own instruments and kit, no warnings"
            : $"demo: {warning}");
        foreach (var r in Shape(eng, "demo")) yield return r;
        yield return (!eng.CanUndo && !eng.CanRedo, "demo: opens with nothing to undo");

        // Opening it again on the same engine after a reset gives the same song.
        eng.Reset();
        DemoProject.Apply(eng, new FactoryPresetCatalog(), new DrumKitService());
        yield return (ByName(eng).Count == 8 && !eng.CanUndo, "demo: builds again on a reset engine");
    }

    // The factory kits as they behave when their samples can't be written (a full disk, a data
    // folder that can't be written to): rendering throws, and loading a kit adds its rack first.
    private sealed class UnwritableKits : IDrumKits
    {
        private readonly DrumKitService _kits = new();
        public IReadOnlyList<DrumKitInfo> All() => _kits.All();
        public string Root => _kits.Root;
        public string FolderOf(string id) => _kits.FolderOf(id);
        public bool IsRendered(string id) => false;
        public int EnsureRendered(string id = "") => throw new IOException("No space left on device");
        public int CreateTrack(IAudioEngine engine, string id, out string warning)
        {
            engine.AddDrumRackTrack();
            throw new IOException("No space left on device");
        }
        public int CreateRhythmTrack(IAudioEngine engine, string id, out string warning) => throw new IOException("No space left on device");
        public string DefaultRhythmKit => _kits.DefaultRhythmKit;
        public bool LoadInto(IAudioEngine engine, int trackId, string id, out string warning) => throw new IOException("No space left on device");
        public string Identify(IAudioEngine engine, int trackId) => _kits.Identify(engine, trackId);
    }

    // A kit that can't be rendered leaves the drums out and says so; the rest of the song is built.
    private static IEnumerable<(bool, string)> WithoutKit()
    {
        using var eng = new NotaEngine();
        string warning = DemoProject.Apply(eng, new FactoryPresetCatalog(), new UnwritableKits());
        yield return (warning.Contains("Linnwood"), $"demo without its kit: the warning names it ({warning})");
        var tracks = ByName(eng);
        bool rest = new[] { "Bass", "Keys", "Pad", "Lead", "Reverb", "Delay" }.All(tracks.ContainsKey) && tracks.Count == 6;
        yield return (rest, $"demo without its kit: the other parts and both returns, no empty rack ({string.Join(", ", tracks.Keys)})");
        yield return (rest && tracks["Lead"].ClipCount == 2 && eng.Sections.Count == DemoProject.Sections.Count
                      && eng.SceneCount >= DemoProject.Scenes.Count && !eng.CanUndo,
            "demo without its kit: clips, sections and scenes are built, nothing to undo");
    }

    // ── playback ────────────────────────────────────────────────────────────────────────────

    private static int FrameAt(double beat) => (int)(beat * 60.0 / DemoProject.Bpm * OfflineRate);

    private static float[] Render(NotaEngine eng, double fromBeat, double toBeat)
    {
        int frames = FrameAt(toBeat) - FrameAt(fromBeat);
        var buf = new float[frames * 2];
        var block = new float[4096 * 2];
        eng.Seek(fromBeat);
        eng.Play();
        for (int at = 0; at < frames; at += 4096)
        {
            int n = Math.Min(4096, frames - at);
            eng.RenderOffline(block, n);
            Array.Copy(block, 0, buf, at * 2, n * 2);
        }
        eng.StopTransport();
        return buf;
    }

    private static (double Peak, double Rms) Level(float[] buf, int fromFrame, int toFrame)
    {
        double peak = 0, sum = 0;
        int to = Math.Min(toFrame * 2, buf.Length);
        for (int i = fromFrame * 2; i < to; i++)
        {
            double v = Math.Abs(buf[i]);
            if (!double.IsFinite(v)) return (double.PositiveInfinity, double.PositiveInfinity);
            peak = Math.Max(peak, v);
            sum += v * v;
        }
        return (peak, Math.Sqrt(sum / Math.Max(1, to - fromFrame * 2)));
    }

    private static string Db(double v) => $"{20 * Math.Log10(Math.Max(v, 1e-9)):F1} dB";

    private static IEnumerable<(bool, string)> Plays()
    {
        // The whole song and a bar of tail: every section is heard, nothing clips.
        float[] mix;
        double bpm;
        using (var eng = Open(out _))
        {
            mix = Render(eng, 0, SongEnd + DemoProject.BeatsPerBar);
            bpm = eng.Bpm;
        }
        yield return (Math.Abs(bpm - DemoProject.Bpm) < 1e-9, $"demo plays: at {bpm} BPM");
        var levels = DemoProject.Sections.Select(s => Level(mix, FrameAt(s.StartBeat), FrameAt(s.StartBeat + s.LengthBeats))).ToList();
        var all = Level(mix, 0, mix.Length / 2);
        yield return (levels.All(l => l.Rms > 0.01), "demo plays: every section is heard ("
            + string.Join(" · ", DemoProject.Sections.Select((s, i) => $"{s.Name} {Db(levels[i].Rms)}")) + " RMS)");
        yield return (all.Peak < 0.9, $"demo plays: the mix peaks at {Db(all.Peak)}, below full scale");
        yield return (levels[2].Rms > levels[0].Rms, "demo plays: the Drop is louder than the Intro");

        // Each part on its own through the Drop, where all five play.
        var drop = DemoProject.Sections[2];
        var quiet = new List<string>();
        var heard = new List<string>();
        foreach (var part in Parts)
        {
            using var eng = Open(out _);
            eng.SetTrackSolo(ByName(eng)[part].Id, true);
            var buf = Render(eng, drop.StartBeat, drop.StartBeat + drop.LengthBeats);
            var l = Level(buf, 0, buf.Length / 2);
            heard.Add($"{part} {Db(l.Rms)}");
            if (!(l.Rms > 0.005)) quiet.Add(part);
        }
        yield return (quiet.Count == 0, quiet.Count == 0 ? $"demo plays: every part is heard on its own ({string.Join(" · ", heard)})"
            : $"demo plays: silent when soloed: {string.Join(", ", quiet)} ({string.Join(" · ", heard)})");
    }

    // ── save and reload ─────────────────────────────────────────────────────────────────────

    private static IEnumerable<(bool, string)> RoundTrip()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-demo-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var eng = Open(out _);
            var warnings = new List<string>();
            var transport = new TransportState(DemoProject.Bpm, 1, false, false, DemoProject.BeatsPerBar, 4, DemoProject.KeyCode);
            var doc = ProjectService.Capture(eng, transport, warnings);
            ProjectService.Save(doc, dir, eng);
            using var eng2 = new NotaEngine();
            var loaded = ProjectService.Load(dir);
            var applied = ProjectService.Apply(loaded, eng2, dir);
            yield return (warnings.Count == 0 && applied.Count == 0, "demo round-trip: saved and reloaded without warnings");
            var key = Nota.Application.Samples.MusicalKey.Parse(loaded.Transport.Key);
            yield return (key?.Code == DemoProject.KeyCode && loaded.Transport.Bpm == DemoProject.Bpm,
                $"demo round-trip: {loaded.Transport.Bpm} BPM in {loaded.Transport.Key}");
            foreach (var r in Shape(eng2, "demo round-trip")) yield return r;
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }
}
