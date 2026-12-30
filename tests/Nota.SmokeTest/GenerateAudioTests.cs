// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Tools;
using Nota.Application;
using Nota.Application.Generation;
using Nota.Application.Samples;
using Nota.Infrastructure;
using Nota.Infrastructure.Generation;

namespace Nota.SmokeTest;

/// <summary>Generate audio end to end with a stand-in for the model's program (specs/152): the fit,
/// the files, what failures leave behind, the clip and its undo steps, and the assistant tool.
/// Also runnable alone: <c>--generate-audio</c>.</summary>
internal static class GenerateAudioTests
{
    private static readonly GenerationRequest Loop = new(GenerationKind.Loop, "Jungle, dusty", 16, 174) { Variations = 2, Seed = 7 };

    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        var tmp = Directory.CreateTempSubdirectory("nota-generate-test-").FullName;
        try
        {
            foreach (var r in Fits(tmp)) yield return r;
            foreach (var r in Runs(tmp)) yield return r;
        }
        finally
        {
            Environment.SetEnvironmentVariable(FakeGenerator.Variable, null);
            try { Directory.Delete(tmp, recursive: true); } catch (IOException) { }
        }
    }

    private static IEnumerable<(bool, string)> Fits(string tmp)
    {
        foreach (double bpm in new[] { 90.0, 120, 174 })
        {
            var a = AudioData.FromWav(FakeGenerator.Clicks(bpm, 20))!;
            var fit = AudioFit.Fit(a.Mono(), a.Rate, Loop with { Bpm = bpm });
            var cut = AudioFit.Cut(a.Channels, a.Rate, fit);
            double exact = 16 * 60 / bpm * a.Rate;
            yield return (fit.Aligned && Math.Abs(fit.FittedBpm / bpm - 1) < 0.005 && Math.Abs(cut[0].Length / exact - 1) < 0.005,
                $"generate: clicks at {bpm} BPM are heard as {fit.HeardBpm:0.00} and cut to four bars");
            int first = Array.FindIndex(cut[0], v => Math.Abs(v) > 0.2f);
            yield return (first >= 0 && first < a.Rate * 0.03, $"generate: …starting on a beat ({first / (double)a.Rate * 1000:0} ms)");
        }

        var b = AudioData.FromWav(FakeGenerator.Clicks(120, 8))!;
        string path = Path.Combine(tmp, "24.wav");
        b.Save(path);
        var again = AudioData.FromWav(File.ReadAllBytes(path));
        yield return (again is not null && again.Rate == b.Rate && again.Channels.Length == 2 && again.Channels[0].Length == b.Channels[0].Length
            && again.Channels[0].Zip(b.Channels[0]).Max(p => Math.Abs(p.First - p.Second)) < 1e-4, "generate: a 24-bit file reads back as it was written");
        yield return (AudioData.FromWav([1, 2, 3]) is null && AudioData.FromWav(FakeGenerator.Clicks(120, 1).AsSpan(0, 40)) is null, "generate: broken audio is refused");

        var faster = AuditionCopies.Render(b, 6, 0);
        var moved = AuditionCopies.Render(b, 8, 5);
        yield return (faster.Channels[0].Length == 6 * b.Rate && Math.Abs(moved.Channels[0].Length - 8 * b.Rate) <= 1 && faster.Channels[0].Max() > 0.4,
            "generate: a copy to listen to has the project's length, with and without a shift");
        yield return (Math.Abs(AudioFit.Fit(faster.Mono(), b.Rate, Loop with { Bpm = 160, LengthBeats = 4 }).HeardBpm - 160) < 3, "generate: …and its tempo");
    }

    private static IEnumerable<(bool, string)> Runs(string tmp)
    {
        var settings = new Folders(Path.Combine(tmp, "samples"));
        var store = new Installed();
        string made = Path.Combine(settings.Current.SamplesFolder!, AudioGenerator.Folder);
        string pid = Path.Combine(tmp, "generator.pid");
        AudioGenerator Generator() => new(store, settings, null, pid, (song, _, _) => song);

        GenerationFailure? Fails(string mode)
        {
            Environment.SetEnvironmentVariable(FakeGenerator.Variable, mode);
            try { Generator().GenerateAsync(AiModels.Flash, Loop).GetAwaiter().GetResult(); return null; }
            catch (GenerationException e) { return e.Failure; }
        }

        yield return (Fails("crash") == GenerationFailure.Stopped && Fails("silent") == GenerationFailure.NoAudio, "generate: a crash and silence are told apart");
        Environment.SetEnvironmentVariable(FakeGenerator.Variable, "hang");
        using (var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
        {
            bool cancelled = false;
            var hanging = Generator();
            try { hanging.GenerateAsync(AiModels.Flash, Loop, ct: stop.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { cancelled = true; }
            yield return (cancelled && !hanging.Busy && !File.Exists(pid), "generate: Cancel ends the program at once");
        }
        yield return (!Directory.Exists(made) || !Directory.EnumerateFileSystemEntries(made).Any(), "generate: …and none of them leaves a file");

        Environment.SetEnvironmentVariable(FakeGenerator.Variable, "memory");
        var steps = new List<GenerationProgress>();
        var results = Generator().GenerateAsync(AiModels.Flash, Loop, new Sync(steps.Add)).GetAwaiter().GetResult();
        yield return (results.Count == 2 && results.All(r => File.Exists(r.Path) && r.Aligned && r.LengthBeats == 16), "generate: out of memory is tried again in the low-memory mode");
        yield return (results[0].Name == "Jungle, dusty 1" && GeneratedAudio.Load(results[1].Path) == results[1] && results[1].Seed == 8,
            "generate: each file is named by its description and keeps how it was made");
        yield return (steps.Zip(steps.Skip(1)).All(p => p.Second.Fraction >= p.First.Fraction || p.Second.Step == GenerationStep.Loading) && steps[^1] is { Step: GenerationStep.Fitting, Piece: 2, Count: 2 },
            "generate: progress goes through the steps");

        Environment.SetEnvironmentVariable(FakeGenerator.Variable, "half");
        var half = Generator().GenerateAsync(AiModels.Flash, Loop with { Variations = 1 }).GetAwaiter().GetResult()[0];
        yield return (Math.Abs(half.FittedBpm - 174) < 1 && half.Aligned, $"generate: half the tempo is recognised ({half.HeardBpm} heard, {half.FittedBpm} fitted)");
        Environment.SetEnvironmentVariable(FakeGenerator.Variable, "ok");
        var voice = Generator().GenerateAsync(AiModels.Flash, new GenerationRequest(GenerationKind.Vocal, "Female voice", 16, 120)
            { VoiceOnly = true, Lyrics = "la", Language = "en", Key = new MusicalKey(9, KeyMode.Minor) }).GetAwaiter().GetResult()[0];
        yield return (voice is { VoiceOnly: true, Key: "A minor" } && voice.NotesFit > 0, "generate: a voice is cut out and its notes are checked");

        foreach (var r in Places(results)) yield return r;
        foreach (var r in Tool(Generator(), settings, store)) yield return r;
    }

    private static IEnumerable<(bool, string)> Places(IReadOnlyList<GeneratedAudio> results)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(174);
        e.RenderOffline(new float[1024], 512, sampleRate: 44100);   // the engine takes the tempo as it runs
        var clips = new GeneratedClips(e.Tracks, e.History, new SampleProvenance(e.Tracks));
        int before = e.Tracks.Count;

        var target = clips.Begin(null, 16, 16);
        yield return (target.Own && e.Tracks.Count == before + 1, "generate: without a free audio track the placeholder gets a new one");
        var placed = clips.Finish(target, results[0]);
        int at = clips.IndexOf(placed);
        yield return (at >= 0 && placed.Track.Clips.TryGetSnapshot(at, out var clip) && clip.StartBeat == 16 && Math.Abs(clip.LengthBeats - 16) < 1e-6 && e.Tracks.Count == before + 1,
            "generate: the clip takes its place at the exact length");
        var (source, beats) = placed.Track.Clips.GetWarpMarkers(at);
        var file = AudioData.FromWav(File.ReadAllBytes(results[0].Path))!;
        yield return (beats.SequenceEqual([0, 4, 8, 12, 16]) && source.Select((f, i) => Math.Abs(f - file.Channels[0].Length * i / 4.0)).Max() < 1, "generate: …with a warp marker on each bar line");
        var sound = new float[(int)(44100 * 60 / 174.0 * 34) * 2];
        e.Transport.Seek(0);
        e.Transport.Play();
        e.RenderOffline(sound, sound.Length / 2, sampleRate: 44100);
        e.Transport.Stop();
        int heard = Array.FindIndex(sound, v => Math.Abs(v) > 0.2f) / 2, due = (int)(16 * 60 / 174.0 * 44100), over = (int)(33 * 60 / 174.0 * 44100);
        // Every beat of the four bars starts louder than the moment before it.
        double Loud(double beat) => sound.Skip((int)(beat * 60 / 174.0 * 44100) * 2).Take(2000).Max(v => Math.Abs(v));
        yield return (Enumerable.Range(16, 16).All(b => Loud(b) > 0.3 && Loud(b - 0.1) < Loud(b) / 2), "generate: …with a hit on every beat of the project");
        yield return (heard >= due - 200 && heard < due + 1500 && sound.Skip(over * 2).All(v => Math.Abs(v) < 0.01f),
            $"generate: …and is heard from its first beat to its last bar ({(heard - due) / 44.1:0} ms after the bar line)");
        e.History.Undo();
        yield return (e.Tracks.Count == before, "generate: one undo takes the track and the clip");
        e.History.Redo();
        yield return (e.Tracks.Count == before + 1, "generate: …and one redo brings both back");

        placed = clips.Place(results[0], e.Tracks.AddAudio(), 0);
        var second = clips.Replace(placed, results[1], 0);
        yield return (clips.IndexOf(placed) < 0 && clips.IndexOf(second) >= 0 && second.Track == placed.Track && second.StartBeat == 0, "generate: Replace puts another variation in the same place");
        e.History.Undo();
        yield return (clips.IndexOf(placed) >= 0, "generate: …in one undo step");
        yield return (!GeneratedClips.IsFree(placed.Track, 8, 16) && GeneratedClips.IsFree(placed.Track, 16, 16)
            && clips.Place(results[1], placed.Track, 8).Track != placed.Track, "generate: a clip in the way is never covered");

        var off = e.Tracks.AddAudio();
        e.Tracks.SetActive([off.Id], false);
        target = clips.Begin(off, 0, 16);
        yield return (target.Own && target.Track != off, "generate: a track that is off is not a target, where the clip would be silent");
        clips.Abandon(target);

        string known = GeneratedAudio.SidecarOf(results[1].Path), good = File.ReadAllText(known);
        bool Refused(string text) { File.WriteAllText(known, text); return GeneratedAudio.Load(results[1].Path) is null; }
        yield return (Refused("null") && Refused("[]") && Refused(good.Replace("\"BeatsPerBar\": 4", "\"BeatsPerBar\": 0")) && Refused(good.Replace("\"BeatsPerBar\": 4", "\"BeatsPerBar\": -4"))
            && Refused(good.Replace("\"BeatsPerBar\": 4", "\"BeatsPerBar\": 1e-9")) && !Refused(good), "generate: a file whose notes are broken is an ordinary sample");

        int count = e.Tracks.Count;
        clips.Abandon(clips.Begin(null, 0, 16));
        yield return (e.Tracks.Count == count, "generate: a cancelled run takes its empty track away");
        target = clips.Begin(null, 0, 16);
        target.Track.Devices.AddAudioEffect(0);
        clips.Abandon(target);
        yield return (e.Tracks.Contains(target.Track) && target.Track.Devices.AudioEffectCount == 1, "generate: …but not one that got an effect meanwhile");
        target = clips.Begin(null, 0, 16);
        e.Session.AddAudioFile(target.Track, 0, results[0].Path);
        clips.Abandon(target);
        yield return (e.Tracks.Contains(target.Track) && e.Session.GetSlotState(target.Track, 0) == Nota.Engine.SlotState.Filled, "generate: …nor one that got a Session slot");
        count = e.Tracks.Count;
        target = clips.Begin(null, 0, 16);
        var edited = e.Tracks.AddAudio();
        placed = clips.Finish(target, results[0]);
        yield return (placed.Track == target.Track && e.Tracks.Contains(edited) && e.Tracks.Count == count + 2, "generate: an edit made meanwhile stays");
        target = clips.Begin(null, 0, 16);
        e.Tracks.Remove(target.Track);
        placed = clips.Finish(target, results[0]);
        yield return (clips.IndexOf(placed) >= 0 && e.Tracks.Contains(placed.Track), "generate: a target that is gone gets a new track");

        // What the panel plays has to sound like the clip: the same tone, shifted up and down, both ways.
        string tone = Path.Combine(Path.GetDirectoryName(results[0].Path)!, "tone.wav");
        double secondsAt = 16 * 60 / 174.0;
        var sine = Enumerable.Range(0, (int)(secondsAt * 44100)).Select(i => 0.5f * MathF.Sin(2 * MathF.PI * 440 * i / 44100f)).ToArray();
        new AudioData(44100, [sine, sine]).Save(tone);
        // From the zero crossings of the second in the middle.
        static double Pitch(Func<int, float> at) => Enumerable.Range(88200, 44100).Count(i => at(i - 1) < 0 && at(i) >= 0);
        foreach (int shift in new[] { 5, -4 })
        {
            var shifted = results[0] with { Path = tone, Kind = GenerationKind.Melody, Semitones = shift };
            var preview = AuditionCopies.Render(AudioData.FromWav(File.ReadAllBytes(tone))!, secondsAt, shift).Channels[0];
            var shiftedClip = clips.Place(shifted, null, 400);
            var played = new float[44100 * 4 * 2];
            e.Transport.Seek(400);
            e.Transport.Play();
            e.RenderOffline(played, played.Length / 2, sampleRate: 44100);
            e.Transport.Stop();
            e.Tracks.Remove(shiftedClip.Track);
            double wanted = 440 * Math.Pow(2, shift / 12.0), inPreview = Pitch(i => preview[i]), inClip = Pitch(i => played[i * 2]);
            yield return (Math.Abs(inPreview / wanted - 1) < 0.015 && Math.Abs(inClip / wanted - 1) < 0.015,
                $"generate: the panel and the clip move the pitch alike ({shift:+0;-0} st: {inPreview:0} and {inClip:0} Hz, {wanted:0} due)");
        }

        var slot = e.Tracks.AddAudio();
        yield return (e.Session.AddAudioFile(slot, 0, results[0].Path) != 0, "generate: a Session slot takes the file");
        int index = Nota.Engine.Session.AudioClipIndex(0);
        GeneratedClips.Shape(slot.Clips, index, results[0]);
        yield return (slot.Clips.GetWarpMarkers(index).SourceFrames.SequenceEqual(placed.Track.Clips.GetWarpMarkers(clips.IndexOf(placed)).SourceFrames), "generate: …with the same markers");
    }

    private static IEnumerable<(bool, string)> Tool(IAudioGenerator generator, ISettingsService settings, Installed store)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var clips = new GeneratedClips(e.Tracks, e.History, new SampleProvenance(e.Tracks));
        var choice = new GeneratorChoice(settings, store, generator);
        var tool = new Nota.Mcp.Tools.GenerateTools(e.Tracks, e.Transport, e.History, new SyncDispatch(), new NoRefresh(), generator, choice, clips, new Key());
        int before = e.Tracks.Count;
        var loop = tool.GenerateAudio("loop", "Boom bap", 2, 8).GetAwaiter().GetResult();
        yield return (loop is { ClipIndex: 0, Aligned: true, FitsKey: null } && e.Tracks.FindById(loop.TrackId)!.Clips.TryGetSnapshot(0, out var c) && c.StartBeat == 8 && Math.Abs(c.LengthBeats - 8) < 1e-6,
            "generate_audio: a loop lands where it was asked for");
        yield return (tool.GenerateAudio("melody", "Piano", 2, 0).GetAwaiter().GetResult().FitsKey is not null, "generate_audio: a melody is checked against the project key");
        e.History.Undo(); e.History.Undo();
        yield return (e.Tracks.Count == before, "generate_audio: each is one undo step");
        store.None = true;
        string said = "";
        try { tool.GenerateAudio("loop", "Boom bap", 2, 0).GetAwaiter().GetResult(); } catch (InvalidOperationException x) { said = x.Message; }
        yield return (said.Contains("Ask the user"), "generate_audio: without a model it asks for the user, never downloads");
    }

    private sealed class Key : IProjectKeyAccess { public int KeyCode { get; set; } = new MusicalKey(9, KeyMode.Minor).Code; }

    private sealed class Sync(Action<GenerationProgress> heard) : IProgress<GenerationProgress> { public void Report(GenerationProgress value) => heard(value); }

    private sealed class Folders(string samples) : ISettingsService
    {
        public Settings Current { get; } = new() { SamplesFolder = samples };
        public string ResolvedProjectsFolder() => samples;
        public string ResolvedSamplesFolder() => samples;
        public string PresetsFolder() => samples;
        public void Save() { }
        public event Action? Changed { add { } remove { } }
    }

    private sealed class Installed : IModelStore
    {
        public bool None;
        public IReadOnlyList<StoreModel> Models => [];
        public StoreModel? Runtime => null;
        public bool IsInstalled(string id) => !None && id == AiModels.Flash;
        public long DownloadSize(string id) => 0;
        public Task InstallAsync(string id, IProgress<StoreProgress>? progress = null, CancellationToken ct = default) => throw new InvalidOperationException("no download may start");
        public void Uninstall(string id) { }
        public string? RuntimePath => null;
        public string? ModelPath(string id) => "model.gguf";
        public string? ModelFile(string id, string name) => name;
        public string? ProgramPath(string id) => Path.Combine(AppContext.BaseDirectory, "Nota.SmokeTest" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        public event Action? Changed { add { } remove { } }
    }
}
