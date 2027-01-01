// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// ARA 2 plug-ins on audio clips (#668, specs/155), with the ARA probe VST3: it plays its regions as
// they are in the recording, so with no edits the track must sound as it did without the plug-in.
// In a child process, with its own catalog and data directory.

using System.Diagnostics;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class AraTests
{
    private const int Rate = 48000, Block = 256, Bar = 4 * Rate / 2; // 4/4 at 120 BPM

    private static string NativeDir
    {
        get
        {
            if (Environment.GetEnvironmentVariable("NOTA_RENDER_NATIVE_DIR") is { Length: > 0 } path) return path;
            for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir is not null; dir = dir.Parent)
            {
                path = Path.Combine(dir.FullName, "src", "native", "nota.engine", "build");
                if (Directory.Exists(path)) return path;
            }
            throw new DirectoryNotFoundException("Native build directory unavailable for ARA tests.");
        }
    }

    public static (bool Ok, string Label) RunIsolated()
    {
        const string label = "isolated ARA plug-in checks";
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true,
            RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(typeof(AraTests).Assembly.Location);
        start.ArgumentList.Add("--ara");
        start.Environment["NOTA_RENDER_NATIVE_DIR"] = NativeDir;
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Couldn't start " + label);
        var stdout = child.StandardOutput.ReadToEndAsync();
        var stderr = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(180_000))
        {
            try { child.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            return (false, label + " (did not finish within 3 minutes, killed)");
        }
        Console.Write(stdout.GetAwaiter().GetResult());
        if (child.ExitCode != 0) Console.Write(stderr.GetAwaiter().GetResult());
        return (child.ExitCode == 0, label);
    }

    // ---- the project under test ---------------------------------------------------------------

    private sealed class Song : IDisposable
    {
        public readonly Nota.Engine.Engine Engine = new();
        public readonly Track Track;
        public int Plugin = -1;

        public Song(string? wav, double beat = 0)
        {
            Engine.RenderOffline(new float[Block * 2], Block, Rate);
            Track = Engine.Tracks.AddAudio();
            if (wav is not null) Track.Clips.AddAudio(wav, beat);
        }

        public Song(Nota.Engine.Engine engine, Track track, int plugin) { Engine = engine; Track = track; Plugin = plugin; }

        /// <summary>A saved project with one track and the plug-in on it.</summary>
        public Song(Nota.Engine.Engine engine, string bundle)
        {
            Engine = engine;
            engine.RenderOffline(new float[Block * 2], Block, Rate);
            ProjectService.Apply(ProjectService.Load(bundle), engine.Project(), bundle);
            engine.WaitForPluginLoads(30000);
            engine.Tracks.TryGetSnapshot(0, out var snapshot);
            Track = engine.Tracks.FindById(snapshot.Id)!;
            Plugin = 0;
        }

        public Song WithPlugin(int catalog)
        {
            Plugin = Track.Devices.AddAudioPluginIndex(catalog);
            Engine.WaitForPluginLoads(30000);
            return Settle();
        }

        /// <summary>The app's tick, until no clip is being analysed.</summary>
        public Song Settle()
        {
            var clock = Stopwatch.StartNew();
            for (int i = 0; i < 4 || (Engine.Tracks.PendingAraClips > 0 && clock.ElapsedMilliseconds < 5000); i++)
            {
                Engine.ServicePluginLoads();
                Engine.Tracks.WarpBuildStep(1 << 20);
                Engine.Tracks.WarpBuildPoll();
            }
            return this;
        }

        public void Set(string name, bool on)
        {
            var d = Track.Devices;
            int index = Enumerable.Range(0, d.GetPluginParameterCount(Plugin)).First(i => d.GetPluginParameterName(Plugin, i) == name);
            d.SetPluginParameter(Plugin, index, on ? 1 : 0);
            Engine.Transport.Play(); // the plug-in hears of it with the next block it plays
            Engine.RenderOffline(new float[Block * 2], Block, Rate);
            Engine.Transport.Stop();
        }

        public void Edit(int clip) { Track.ShowAraClip(clip); Set("Invert", false); Set("Invert", true); }

        /// <summary>The song from `beat`, with the track's latency taken off.</summary>
        public float[] Render(int frames, double beat = 0, int? latency = null)
        {
            Settle();
            int late = latency ?? Track.Devices.LatencySamples;
            Engine.Transport.Stop();
            Engine.Transport.Seek(beat);
            Engine.Transport.Play();
            var all = new List<float>();
            var block = new float[Block * 2];
            while (all.Count < (frames + late) * 2) { Engine.RenderOffline(block, Block, Rate); all.AddRange(block); }
            Engine.Transport.Stop();
            return all.Skip(late * 2).Take(frames * 2).ToArray();
        }

        public void Dispose() => Engine.Dispose();
    }

    // Away from the ends, where the click guard of a plain clip and the plug-in's own start differ.
    private static double Difference(float[] a, float[] b, int from = 0, int to = int.MaxValue, float sign = 1)
    {
        double worst = 0;
        for (int i = from * 2; i < Math.Min(Math.Min(a.Length, b.Length), to == int.MaxValue ? int.MaxValue : to * 2); i++)
            worst = Math.Max(worst, Math.Abs(a[i] - sign * b[i]));
        return worst;
    }

    private static double Peak(float[] a, int from = 0, int to = int.MaxValue) => Difference(a, new float[a.Length], from, to);

    private static string WriteWav(string path, int frames, int seed)
    {
        // Band-limited noise: nothing in it repeats, so audio from a wrong place can't pass.
        var random = new Random(seed);
        using var w = new BinaryWriter(File.Create(path));
        int bytes = frames * 2 * 4;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)3); w.Write((short)2);
        w.Write(Rate); w.Write(Rate * 8); w.Write((short)8); w.Write((short)32); w.Write("data"u8); w.Write(bytes);
        float l = 0, r = 0;
        for (int i = 0; i < frames; i++)
        {
            l += 0.2f * ((float)random.NextDouble() - 0.5f - l);
            r += 0.2f * ((float)random.NextDouble() - 0.5f - r);
            w.Write(l); w.Write(r);
        }
        return path;
    }

    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        string scratch = Directory.CreateTempSubdirectory("nota-ara-").FullName;
        try
        {
            Nota.Engine.Engine.SetDataDirectory(scratch);
            string fixture = Path.Combine(NativeDir, "nota-ara-probe_artefacts", "Release", "VST3");
            string worker = Path.Combine(NativeDir, OperatingSystem.IsWindows() ? "nota-scanworker.exe" : "nota-scanworker");
            if (!Directory.Exists(fixture)) throw new DirectoryNotFoundException("Build nota-ara-probe_VST3 before the ARA tests.");
            PluginHost.Scan(worker, fixture, true);
            var entry = Enumerable.Range(0, PluginHost.Count).Select(PluginHost.GetEntry)
                .FirstOrDefault(e => e?.Name == "Nota ARA Probe");
            yield return (entry is { HasAra: true }, "the scan finds that the plug-in supports ARA");
            if (entry is null) yield break;
            string wav = WriteWav(Path.Combine(scratch, "take.wav"), Bar * 2, 1);

            foreach (var r in Playback(entry.Index, wav)) yield return r;
            foreach (var r in Editing(entry.Index, wav)) yield return r;
            foreach (var r in Analysis(entry.Index, wav)) yield return r;
            foreach (var r in Roles(entry.Index, wav)) yield return r;
            foreach (var r in InRack(entry.Index, wav, scratch)) yield return r;
            foreach (var r in Saved(entry.Index, wav, scratch)) yield return r;
        }
        finally
        {
            Nota.Engine.Engine.SetDataDirectory("");
            try { Directory.Delete(scratch, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    // Each edit is made with and without the plug-in; both must sound the same.
    private static IEnumerable<(bool Ok, string Label)> Playback(int catalog, string wav)
    {
        (string Name, Action<ClipCollection> Edit)[] cases =
        [
            ("as recorded", _ => { }),
            ("moved to beat 1.5", c => c.Move(0, 1.5)),
            ("trimmed at both ends", c => c.Trim(0, 1.0, 4.0)),
            ("split and the second part moved", c => { int b = c.Split(0, 3.0); c.Move(b, 4.0); }),
            ("quieter, with an envelope", c => { c.SetGain(0, 0.5f); c.SetAdsr(0, new ClipAdsrSettings(1, 0.5, 1, 0.7f)); }),
            ("reversed", c => c.SetReverse(0, true)),
            ("looped", c => { c.Trim(0, 0, 2); c.SetArrangementLoop(0, 0, 2, 0, 6, false); }),
            ("deactivated", c => c.SetActive(0, false)),
        ];
        foreach (var (name, edit) in cases)
        {
            using var plain = new Song(wav);
            using var ara = new Song(wav).WithPlugin(catalog);
            edit(plain.Track.Clips);
            edit(ara.Track.Clips);
            var a = plain.Render(Bar * 2);
            var b = ara.Render(Bar * 2);
            double d = Difference(a, b);
            var state = ara.Track.GetAraClipInfo(0);
            yield return (d < 2e-3 && (name == "deactivated" || state is { State: AraClipState.Playing, Plays: true }),
                $"a clip {name} sounds the same through the plug-in (off by {d:0.0000}, {state.State})");
        }

        using (var plain = new Song(wav))
        using (var ara = new Song(wav).WithPlugin(catalog))
        {
            double d = Difference(plain.Render(Rate, 2.25), ara.Render(Rate, 2.25));
            yield return (d < 2e-3, $"and so it does from the middle (off by {d:0.0000})");
            plain.Track.Clips.SetPitch(0, 3); ara.Track.Clips.SetPitch(0, 3);
            d = Difference(plain.Render(Bar), ara.Render(Bar));
            yield return (d < 2e-3, $"a transposed clip gives the plug-in the transposed sound (off by {d:0.0000})");
        }

        // The probe is silent for good once it has been left playing without a clip; Melodyne hangs there.
        using (var plain = new Song(wav))
        using (var ara = new Song(null).WithPlugin(catalog))
        {
            ara.Render(Bar);
            ara.Track.Clips.AddAudio(wav, 0);
            double d = Difference(plain.Render(Bar), ara.Render(Bar));
            ara.Track.Clips.Delete(0);
            ara.Render(Bar);
            ara.Engine.History.Undo();
            double back = Difference(plain.Render(Bar), ara.Render(Bar));
            yield return (d < 2e-3 && back < 2e-3, $"the plug-in isn't left playing without a clip: it sounds once there is one (off by {d:0.0000}, {back:0.0000})");
        }

        // The engine and the plug-in stretch differently, so only when it sounds is compared.
        using (var stretched = new Song(wav).WithPlugin(catalog))
        {
            stretched.Track.Clips.SetWarp(0, true, WarpMode.Complex);
            stretched.Track.Clips.SetWarpLength(0, 4);
            var a = stretched.Render(Bar * 2);
            var info = stretched.Track.GetAraClipInfo(0);
            yield return (info.Stretches && Peak(a, 0, Bar - 2000) > 0.02 && Peak(a, Bar + 2000) < 1e-4,
                $"a warped clip is stretched by the plug-in to its length ({Peak(a, 0, Bar):0.000}, then {Peak(a, Bar + 2000):0.0000})");
        }

        // The plug-in finds a note every half second of the recording: a beat of the clip, at any tempo.
        using (var tempo = new Song(wav).WithPlugin(catalog))
        {
            tempo.Track.Clips.SetWarp(0, true, WarpMode.Complex);
            tempo.Track.Clips.SetWarpLength(0, 8);
            tempo.Track.Clips.SetArrangementLoop(0, 0, 2, 0, 8, false);
            var lanes = tempo.Engine.MasterTrack.Automation;
            lanes.SetPoints(lanes.Add(AutomationTarget.Tempo), [new(0, 120, 0), new(3, 120, 0), new(3, 60, 0), new(5, 60, 0), new(5, 150, 0)]);
            tempo.Settle();
            var notes = tempo.Track.ReadAraNotes(0).Select(n => (n.StartBeat, n.LengthBeats, n.Pitch)).OrderBy(n => n.StartBeat).ToArray();
            yield return (notes.Length == 8 && notes.Select((n, i) => Math.Abs(n.StartBeat - i) < 1e-3 && Math.Abs(n.LengthBeats - 1) < 1e-3 && n.Pitch == 60 + i % 2).All(ok => ok),
                $"every repetition of a warped loop follows the tempo where it plays ({string.Join(", ", notes.Select(n => $"{n.StartBeat:0.###}+{n.LengthBeats:0.###} {n.Pitch}"))})");
        }

        // Markers in the middle of the second note and where the fourth begins. All notes have one pitch, so
        // two that only meet at a marker could be taken for one that is held.
        using (var held = new Song(wav).WithPlugin(catalog))
        {
            held.Set("One pitch", true);
            held.Track.Clips.SetWarp(0, true, WarpMode.Complex);
            held.Track.Clips.SetWarpMarkers(0, [0, Rate * 0.75, Rate * 1.5, Rate * 4], [0, 1.5, 3, 8]);
            held.Settle();
            var notes = held.Track.ReadAraNotes(0).OrderBy(n => n.StartBeat).ToArray();
            yield return (notes.Length == 8 && notes.Select((n, i) => Math.Abs(n.StartBeat - i) < 1e-3 && Math.Abs(n.LengthBeats - 1) < 1e-3).All(ok => ok),
                $"a note held over a warp marker stays one, and two that meet at one stay two ({string.Join(", ", notes.Select(n => $"{n.StartBeat:0.###}+{n.LengthBeats:0.###}"))})");
        }

        // 4400 repetitions have a region each; for 17600 the plug-in would have too much to do.
        foreach (var (period, state) in new[] { (0.25, AraClipState.Playing), (0.0625, AraClipState.AsRecorded) })
        {
            using var plain = new Song(wav);
            using var ara = new Song(wav).WithPlugin(catalog);
            foreach (var song in new[] { plain, ara }) song.Track.Clips.SetArrangementLoop(0, 0, period, 0, 1100, false);
            var a = plain.Render(Bar, 1092);
            double d = Difference(a, ara.Render(Bar, 1092));
            var info = ara.Track.GetAraClipInfo(0);
            yield return (Peak(a) > 0.02 && d < 2e-3 && info.State == state, $"a loop of {1100 / period:0} repetitions sounds to its end (off by {d:0.0000}, {info.State})");
        }
    }

    private static IEnumerable<(bool Ok, string Label)> Editing(int catalog, string wav)
    {
        using var plain = new Song(wav);
        var original = plain.Render(Bar * 2);
        using var song = new Song(wav).WithPlugin(catalog);
        var clips = song.Track.Clips;

        song.Edit(0);
        yield return (Difference(song.Render(Bar * 2), original, sign: -1) < 2e-3, "an edit made in the plug-in is what plays");

        int second = clips.Split(0, 4.0);
        song.Settle();
        plain.Track.Clips.Split(0, 4.0); // a cut fades both sides by a few samples
        var cut = plain.Render(Bar * 2);
        double split = Difference(song.Render(Bar * 2), cut, sign: -1);
        yield return (song.Track.GetClipAraVersion(0) == song.Track.GetClipAraVersion(second) && song.Track.GetClipAraVersion(0) > 0 && split < 2e-3,
            $"the parts of a split clip keep the edit and share it (off by {split:0.0000}, {song.Track.GetClipAraVersion(0)} and {song.Track.GetClipAraVersion(second)})");

        int copy = clips.Duplicate(0);
        song.Settle();
        for (int i = 0; clips.TryGetSnapshot(i, out var s); i++) if (s.StartBeat >= 4 && song.Track.GetClipAraVersion(i) != song.Track.GetClipAraVersion(0)) copy = i;
        yield return (song.Track.GetClipAraVersion(copy) is > 0 and var v && v != song.Track.GetClipAraVersion(0),
            "a copy has edits of its own");
        while (song.Engine.History.Undo()) if (!clips.TryGetSnapshot(1, out _)) break;
        song.Settle();

        song.Track.Devices.SetAudioEffectBypassed(song.Plugin, true);
        // An effect that is bypassed adds no delay, though the track still counts it.
        double bypassed = Difference(song.Render(Bar * 2, latency: 0), original);
        yield return (bypassed < 2e-3 && !song.Track.GetAraClipInfo(0).Plays,
            $"with the plug-in bypassed the clip plays as recorded (off by {bypassed:0.0000}, {song.Track.GetAraClipInfo(0)})");
        song.Track.Devices.SetAudioEffectBypassed(song.Plugin, false);
        yield return (Difference(song.Render(Bar * 2), original, sign: -1) < 2e-3, "and with the edit once it is on again");

        song.Track.Devices.RemoveAudioEffect(song.Plugin);
        double removed = Difference(song.Render(Bar * 2), original);
        song.Engine.History.Undo();
        song.Engine.WaitForPluginLoads(30000);
        double back = Difference(song.Render(Bar * 2), original, sign: -1);
        yield return (removed < 2e-3 && back < 2e-3,
            $"removing the plug-in leaves the recording, undo brings the edits back (off by {removed:0.0000}, {back:0.0000})");

        using (var tiny = new Song(wav).WithPlugin(catalog))
        {
            tiny.Track.Clips.Trim(0, 1.0, 0.03); // 15 ms
            tiny.Settle();
            tiny.Track.Clips.Duplicate(0);
            tiny.Settle();
            tiny.Track.Clips.TryGetSnapshot(0, out var s);
            int a = tiny.Track.GetClipAraVersion(0), b = tiny.Track.GetClipAraVersion(1);
            yield return (s.LengthBeats < 0.035 && a > 0 && b > 0 && a != b, $"a copy of a very short clip has edits of its own too ({s.LengthBeats:0.000} beats, {a} and {b})");
        }

        // A plug-in is unloaded with its track off, and loaded into a new, empty document after that.
        for (int i = 0; i < 2; i++)
        {
            song.Engine.Tracks.SetActive([song.Track.Id], false);
            song.Settle();
            var off = song.Track.Devices.GetPluginLoadStatus(song.Plugin).State;
            if (i == 0) song.Engine.Tracks.SetActive([song.Track.Id], true);
            else song.Engine.History.Undo();
            song.Engine.WaitForPluginLoads(30000);
            double again = Difference(song.Render(Bar * 2), original, sign: -1);
            yield return (off == PluginLoadState.Unloaded && again < 2e-3 && song.Track.GetAraClipInfo(0) is { State: AraClipState.Playing, Plays: true },
                $"{(i == 0 ? "a track turned off and on" : "one whose turning off is undone")} plays the edits again (off by {again:0.0000}, {off})");
        }

        var other = song.Engine.Tracks.AddAudio();
        int there = other.Devices.AddAudioPluginIndex(catalog);
        song.Engine.WaitForPluginLoads(30000);
        song.Settle();
        clips.MoveTo(0, other, 0);
        double moved = Difference(song.Render(Bar * 2), original, sign: -1);
        yield return (moved < 2e-3 && other.AraDeviceIndex == there,
            $"a clip dragged to a track with the same plug-in takes its edits along (off by {moved:0.0000})");
    }

    private static IEnumerable<(bool Ok, string Label)> Analysis(int catalog, string wav)
    {
        using var plain = new Song(wav);
        var original = plain.Render(Bar);
        using var song = new Song(null).WithPlugin(catalog);
        yield return (song.Track.AraDeviceIndex == song.Plugin && song.Track.GetAraInfo(song.Plugin) is
            { Capable: true, HasClips: true, PlaysClips: true, CanStretch: true, SharesNotes: true, Clips: 0 },
            $"a plug-in on an empty track is ready for clips ({song.Track.GetAraInfo(song.Plugin)})");
        song.Set("Hold", true);
        song.Track.Clips.AddAudio(wav, 0);
        for (int i = 0; i < 4; i++) song.Engine.ServicePluginLoads();
        var info = song.Track.GetAraClipInfo(0);
        yield return (info is { State: AraClipState.Analysing, Progress: > 0.2f and < 0.3f } && song.Engine.Tracks.PendingAraClips == 1
            && song.Track.GetAraInfo(song.Plugin).Analysing == 1, $"a clip shows that it is being analysed ({info})");
        int revision = song.Engine.AraRevision;
        song.Set("Hold", false);
        song.Settle();
        info = song.Track.GetAraClipInfo(0);
        yield return (info.State == AraClipState.Playing && song.Engine.Tracks.PendingAraClips == 0 && song.Engine.AraRevision != revision
            && Difference(song.Render(Bar), original) < 2e-3, $"and plays through the plug-in when that is done ({info})");

        // Half a second is a beat at 120 BPM.
        song.Track.Clips.Trim(0, 2.0, 3.0);
        song.Settle();
        var notes = song.Track.ReadAraNotes(0);
        yield return (notes.Length == 3 && notes[0] is { Pitch: 62 } && Math.Abs(notes[0].StartBeat) < 1e-6 && Math.Abs(notes[1].StartBeat - 1) < 1e-6
            && Math.Abs(notes[2].LengthBeats - 1) < 1e-6, $"the notes it found come in the clip's beats ({string.Join(", ", notes)})");
    }

    private static IEnumerable<(bool Ok, string Label)> Roles(int catalog, string wav)
    {
        using var plain = new Song(wav);
        var original = plain.Render(Bar);
        using var song = new Song(wav).WithPlugin(catalog);
        int first = song.Plugin;
        int second = song.Track.Devices.AddAudioPluginIndex(catalog);
        song.Engine.WaitForPluginLoads(30000);
        song.Settle();
        yield return (song.Track.AraDeviceIndex == first && song.Track.GetAraInfo(second) is { Capable: true, HasClips: false },
            "one plug-in on a track has the clips, a second is an ordinary effect");
        song.Track.Devices.RemoveAudioEffect(second);

        // An effect ahead of it in the chain still works on what the plug-in plays.
        plain.Track.Devices.AddAudioEffectIndex(0);
        int gain = song.Track.Devices.AddAudioEffectIndex(0);
        song.Track.Devices.MoveAudioEffect(gain, 0);
        song.Settle();
        double d = Difference(plain.Render(Bar), song.Render(Bar), 2000);
        yield return (d < 5e-3 && song.Track.AraDeviceIndex == 1, $"wherever it stands in the chain, the clips start there (off by {d:0.0000})");

        // On a track without clips it is an ordinary effect.
        var master = song.Engine.Tracks.Master;
        int there = song.Track.Devices.TransferDevice(0, 1, master, -1, false, out _);
        song.Settle();
        song.Engine.WaitForPluginLoads(30000);
        song.Settle();
        yield return (there >= 0 && master.GetAraInfo(there) is { Capable: true, HasClips: false } && song.Track.AraDeviceIndex < 0,
            $"moved to the master track it lets go of the clips ({master.GetAraInfo(there)})");
        song.Engine.History.Undo();
        song.Settle();
        song.Engine.WaitForPluginLoads(30000);
        song.Settle();
        yield return (song.Track.AraDeviceIndex == 1 && song.Track.GetAraInfo(1).HasClips, "and has them again when that is undone");
    }

    // In a rack the plug-in is an ordinary effect. Its settings and edits are kept there, in a saved project too.
    private static IEnumerable<(bool Ok, string Label)> InRack(int catalog, string wav, string scratch)
    {
        using var plain = new Song(wav);
        var original = plain.Render(Bar);
        using var song = new Song(wav).WithPlugin(catalog);
        song.Set("Text field", true);
        song.Edit(0);
        double edited = Difference(song.Render(Bar), original, sign: -1);

        int rack = song.Track.Devices.GroupDevices(0, 0, false, song.Plugin, 1);
        song.Settle();
        song.Engine.WaitForPluginLoads(30000);
        song.Settle();
        yield return (edited < 2e-3 && rack >= 0 && song.Track.AraDeviceIndex < 0, "grouped into a rack the plug-in lets go of the clips");
        string bundle = Path.Combine(scratch, "rack.nota");
        ProjectService.Save(Captured(song.Engine), bundle, song.Engine.Audio);

        using var opened = new Song(new Nota.Engine.Engine(), bundle);
        foreach (var (what, s) in new[] { ("taken out of the rack", song), ("and in a project saved with the rack", opened) })
        {
            s.Track.Devices.UngroupRack(0, 0, out _);
            s.Plugin = 0;
            s.Settle();
            s.Engine.WaitForPluginLoads(30000);
            s.Settle();
            var d = s.Track.Devices;
            int field = Enumerable.Range(0, d.GetPluginParameterCount(0)).FirstOrDefault(i => d.GetPluginParameterName(0, i) == "Text field", -1);
            float value = field < 0 ? -1 : d.GetPluginParameter(0, field);
            double off = Difference(s.Render(Bar), original, sign: -1);
            yield return (s.Track.AraDeviceIndex == 0 && value > 0.5f && off < 2e-3,
                $"{what} it has its edits and settings (off by {off:0.0000}, setting {value:0.0})");
        }
    }

    private static byte[] Replaced(byte[] bytes, string from, string to)
    {
        var copy = bytes.ToArray();
        byte[] a = System.Text.Encoding.ASCII.GetBytes(from), b = System.Text.Encoding.ASCII.GetBytes(to);
        for (int at; (at = copy.AsSpan().IndexOf(a)) >= 0;) b.CopyTo(copy, at);
        return copy;
    }

    private static ProjectDocument Captured(Nota.Engine.Engine e) =>
        ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());

    private static IEnumerable<(bool Ok, string Label)> Saved(int catalog, string wav, string scratch)
    {
        // A copy of a clip that is turned off has nothing to play, but its edits are saved all the same.
        string off = Path.Combine(scratch, "off.nota");
        using (var twice = new Song(wav))
        {
            twice.Track.Clips.Duplicate(0);
            twice.Track.Clips.SetActive(0, false);
            using (var song = new Song(wav).WithPlugin(catalog))
            {
                song.Edit(0);
                song.Track.Clips.SetActive(0, false);
                song.Track.Clips.Duplicate(0);
                song.Settle();
                ProjectService.Save(Captured(song.Engine), off, song.Engine.Audio);
            }
            using var reopened = new Song(new Nota.Engine.Engine(), off);
            reopened.Track.Clips.SetActive(1, true);
            double copy = Difference(reopened.Render(Bar * 4), twice.Render(Bar * 4), sign: -1);
            yield return (copy < 2e-3 && reopened.Track.GetClipAraVersion(0) != reopened.Track.GetClipAraVersion(1),
                $"a copy of a clip that was turned off has its edits after reopening (off by {copy:0.0000})");
        }

        using var plain = new Song(wav);
        plain.Track.Clips.Split(0, 4.0);
        var original = plain.Render(Bar * 2);
        string bundle = Path.Combine(scratch, "song.nota");
        using (var song = new Song(wav).WithPlugin(catalog))
        {
            int second = song.Track.Clips.Split(0, 4.0);
            song.Settle();
            song.Edit(0);
            song.Settle();
            ProjectService.Save(Captured(song.Engine), bundle, song.Engine.Audio);
        }
        var doc = ProjectService.Load(bundle);
        using var engine = new Nota.Engine.Engine();
        engine.RenderOffline(new float[Block * 2], Block, Rate);
        var warnings = ProjectService.Apply(doc, engine.Project(), bundle);
        engine.WaitForPluginLoads(30000);
        engine.Tracks.TryGetSnapshot(0, out var snapshot);
        using var opened = new Song(engine, engine.Tracks.FindById(snapshot.Id)!, 0);
        double d = Difference(opened.Render(Bar * 2), original, sign: -1);
        yield return (warnings.Count == 0 && d < 2e-3 && opened.Track.GetClipAraVersion(0) == opened.Track.GetClipAraVersion(1),
            $"a saved project opens with its edits (off by {d:0.0000}, {string.Join("; ", warnings)})");

        // A plug-in that fails to store its edits: the last ones it had stay in the project.
        opened.Set("Refuse to store", true);
        string refused = Path.Combine(scratch, "refused.nota");
        var told_ = new List<string>();
        ProjectService.Save(ProjectService.Capture(engine.Project(), new TransportState(120.0, 1.0, false, false), told_), refused, engine.Audio);
        using (var after = new Song(new Nota.Engine.Engine(), refused))
        {
            d = Difference(after.Render(Bar * 2), original, sign: -1);
            yield return (d < 2e-3 && told_.Any(w => w.Contains("latest edits", StringComparison.Ordinal)),
                $"when it can't store its edits, saving says so and keeps the last ones (off by {d:0.0000}, {string.Join("; ", told_)})");
        }
        opened.Set("Refuse to store", false);

        // Without the plug-in the project still opens, and saving it again loses nothing.
        string again = Path.Combine(scratch, "again.nota");
        ProjectService.Save(Captured(engine), again, engine.Audio);
        var stored = ProjectService.Load(again);
        yield return (stored.Tracks[0].AudioClips.All(c => c.AraVersion > 0) && stored.FormatVersion == ProjectService.CurrentFormatVersion,
            "and saves them again");

        // Edits this version of the plug-in can't read stay in the project until one can.
        string bundled = Path.Combine(again, stored.Tracks[0].Devices.Single().State!);
        byte[] good = File.ReadAllBytes(bundled);
        foreach (var (what, mark, strange) in new[]
                 { ("edits", "nota-ara-probe-1", "nota-ara-probe-9"), ("a format", "aradocumentarchive", "aradocumentarchivx") })
        {
            File.WriteAllBytes(bundled, Replaced(good, mark, strange));
            string unread = Path.Combine(scratch, $"unread-{strange}.nota");
            using (var refusing = new Song(new Nota.Engine.Engine(), again))
            {
                double unedited = Difference(refusing.Render(Bar * 2), original);
                refusing.Engine.Tracks.SetActive([refusing.Track.Id], false);
                refusing.Settle();
                refusing.Engine.Tracks.SetActive([refusing.Track.Id], true);
                refusing.Engine.WaitForPluginLoads(30000);
                refusing.Settle();
                ProjectService.Save(Captured(refusing.Engine), unread, refusing.Engine.Audio);
                yield return (unedited < 2e-3, $"with {what} the plug-in can't read, the clips play without them (off by {unedited:0.0000})");
            }
            File.WriteAllBytes(bundled, good);
            string stateFile = Path.Combine(unread, ProjectService.Load(unread).Tracks[0].Devices.Single().State!);
            File.WriteAllBytes(stateFile, Replaced(File.ReadAllBytes(stateFile), strange, mark));
            using (var reading = new Song(new Nota.Engine.Engine(), unread))
            {
                d = Difference(reading.Render(Bar * 2), original, sign: -1);
                yield return (d < 2e-3, $"and the edits are there again once it can (off by {d:0.0000})");
            }
        }

        // On a computer without the plug-in: a card in its place, clips as recorded, nothing lost.
        var device = stored.Tracks[0].Devices.Single();
        string id = device.PluginId!;
        byte[] state = File.ReadAllBytes(Path.Combine(again, device.State!));
        device.PluginId = id + "0";
        using var other = new Nota.Engine.Engine();
        other.RenderOffline(new float[Block * 2], Block, Rate);
        var told = ProjectService.Apply(stored, other.Project(), again);
        other.WaitForPluginLoads(30000);
        other.Tracks.TryGetSnapshot(0, out var there);
        using var without = new Song(other, other.Tracks.FindById(there.Id)!, 0);
        var status = without.Track.Devices.GetPluginLoadStatus(0);
        yield return (told.Count == 1 && status.State == PluginLoadState.Failed && (PluginLoadReason)status.ReasonCode == PluginLoadReason.NotInstalled,
            $"a project opens without the plug-in ({string.Join("; ", told)}; {status.State})");
        d = Difference(without.Render(Bar * 2, latency: 0), original);
        yield return (d < 2e-3, $"its clips play as recorded (off by {d:0.0000})");
        string third = Path.Combine(scratch, "third.nota");
        ProjectService.Save(Captured(other), third, other.Audio);
        var kept = ProjectService.Load(third);
        var keptDevice = kept.Tracks[0].Devices.Single();
        yield return (keptDevice.PluginId == device.PluginId && File.ReadAllBytes(Path.Combine(third, keptDevice.State!)).AsSpan().SequenceEqual(state)
            && kept.Tracks[0].AudioClips.All(c => c.AraVersion > 0), "and the edits are saved again unchanged");

        // Back where the plug-in is installed.
        keptDevice.PluginId = id;
        using var back = new Nota.Engine.Engine();
        back.RenderOffline(new float[Block * 2], Block, Rate);
        ProjectService.Apply(kept, back.Project(), third);
        back.WaitForPluginLoads(30000);
        back.Tracks.TryGetSnapshot(0, out var home);
        using var returned = new Song(back, back.Tracks.FindById(home.Id)!, 0);
        d = Difference(returned.Render(Bar * 2), original, sign: -1);
        yield return (d < 2e-3, $"so they are there again with the plug-in (off by {d:0.0000})");
    }
}
