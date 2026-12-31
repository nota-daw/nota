// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Nota.Application;
using Nota.Application.Generation;
using Nota.Application.Localization;

namespace Nota.Infrastructure.Generation;

/// <summary>A whole generation (specs/152): the model's program makes the pieces, the voice is cut
/// out where asked, each piece is fitted to the grid and the key, and the files are kept together
/// in the Generated folder, or not at all.</summary>
public sealed class AudioGenerator : IAudioGenerator
{
    public const string Folder = "Generated";
    /// <summary>A piece with nothing in it is made again this many times, from another seed.</summary>
    private const int SilentRetries = 1, RetrySeed = 7919;

    private readonly IModelStore _store;
    private readonly ISettingsService _settings;
    private readonly ILogSink? _log;
    private readonly string _pidFile;
    private readonly Func<AudioData, IProgress<double>, CancellationToken, AudioData> _separate;
    private readonly GeneratorProtocol[] _protocols;
    private int _busy;

    public AudioGenerator(IModelStore store, ISettingsService settings, ILogSink? log = null) : this(store, settings, log, null, null) { }

    /// <param name="separate">Tests: stands in for the separation model.</param>
    public AudioGenerator(IModelStore store, ISettingsService settings, ILogSink? log, string? pidFile,
                          Func<AudioData, IProgress<double>, CancellationToken, AudioData>? separate)
    {
        (_store, _settings, _log) = (store, settings, log);
        _pidFile = pidFile ?? Path.Combine(NotaPaths.DataDir, "generator.pid");
        _separate = separate ?? CutVoice;
        _protocols = [new FlashProtocol(GeneratorCatalog.Models[0]), new AceStepProtocol(GeneratorCatalog.Models[1])];
    }

    public IReadOnlyList<GeneratorModel> Models => GeneratorCatalog.Models;
    public string? Computer => ComputerInfo.Description;
    public bool Busy => Volatile.Read(ref _busy) != 0;

    public IReadOnlyList<GenerationStep> StepsOf(string model, bool voiceOnly)
        => [.. Protocol(model).Steps, .. voiceOnly ? new[] { GenerationStep.Separating } : [], GenerationStep.Fitting];

    public string? TermsOf(string model)
    {
        if (model != AiModels.Flash) return null;
        using var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Nota.FlashTerms.txt")!);
        return r.ReadToEnd();
    }

    private GeneratorProtocol Protocol(string model) => _protocols.First(p => p.Model.Id == model);

    public async Task<IReadOnlyList<GeneratedAudio>> GenerateAsync(string model, GenerationRequest request,
        IProgress<GenerationProgress>? progress = null, CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0) throw new InvalidOperationException(Loc.T("generate.error.busy"));
        try { return await Task.Run(() => RunAsync(Protocol(model), request, progress, ct), ct).ConfigureAwait(false); }
        catch (IOException e) when (IsDiskFull(e)) { throw new GenerationException(GenerationFailure.DiskFull, Loc.T("generate.error.disk_full"), e); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new GenerationException(GenerationFailure.Stopped, Loc.F("generate.error.could_not_save", e.Message), e);
        }
        finally { Volatile.Write(ref _busy, 0); }
    }

    // ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL; ENOSPC.
    private static bool IsDiskFull(IOException e) => (e.HResult & 0xFFFF) is 0x70 or 0x27 || (!OperatingSystem.IsWindows() && e.HResult == 28);

    private async Task<IReadOnlyList<GeneratedAudio>> RunAsync(GeneratorProtocol protocol, GenerationRequest request,
        IProgress<GenerationProgress>? progress, CancellationToken ct)
    {
        string id = protocol.Model.Id;
        if (!_store.IsInstalled(id)) throw new GenerationException(GenerationFailure.NoModel, Loc.T("generate.error.no_model"));
        bool voice = request is { Kind: GenerationKind.Vocal, VoiceOnly: true };
        if (voice && _separate == CutVoice && !(_store.IsInstalled(AiModels.Stems) && _store.RuntimePath is not null))
            throw new GenerationException(GenerationFailure.NoVoiceModel, Loc.T("generate.error.no_voice_model"));

        var steps = StepsOf(id, voice);
        int count = request.Variations;
        void Report(GenerationStep step, int piece, double within = 0)
        {
            // Making the pieces takes most of the time; loading and fitting are short.
            double making = voice ? 0.7 : 0.9;
            double at = step switch
            {
                GenerationStep.Loading => 0,
                GenerationStep.Composing => 0.05 + (making - 0.05) * (piece - 1) / count,
                GenerationStep.Making => 0.05 + (making - 0.05) * (piece - 1 + (steps.Contains(GenerationStep.Composing) ? 0.4 : 0)) / count,
                GenerationStep.Separating => making + (0.95 - making) * (piece - 1 + within) / count,
                _ => 0.95 + 0.05 * (piece - 1) / count,
            };
            progress?.Report(new GenerationProgress(step, piece, count, at));
        }

        var songs = await MakeAsync(protocol, request, Report, ct).ConfigureAwait(false);

        var voices = new AudioData?[count];
        if (voice)
            for (int i = 0; i < count; i++)
            {
                int piece = i + 1;
                Report(GenerationStep.Separating, piece);
                voices[i] = _separate(songs[i].Audio, new Within(p => Report(GenerationStep.Separating, piece, p)), ct);
            }

        // Built aside and moved in together, so that a failure or Cancel leaves nothing behind.
        string folder = Directory.CreateDirectory(Path.Combine(_settings.ResolvedSamplesFolder(), Folder)).FullName;
        string aside = Directory.CreateDirectory(Path.Combine(folder, ".making-" + Guid.NewGuid().ToString("N"))).FullName;
        var made = new List<GeneratedAudio>();
        try
        {
            for (int i = 0; i < count; i++)
            {
                Report(GenerationStep.Fitting, i + 1);
                made.Add(Finish(protocol.Model, request, songs[i], voices[i], Path.Combine(aside, $"{i}.wav"), ct));
            }
            ct.ThrowIfCancellationRequested();
            return Keep(made, folder);
        }
        finally
        {
            try { Directory.Delete(aside, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private sealed class Within(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    private async Task<List<(AudioData Audio, int Seed)>> MakeAsync(GeneratorProtocol protocol, GenerationRequest request,
        Action<GenerationStep, int, double> report, CancellationToken ct)
    {
        var songs = new List<(AudioData, int)>();
        for (bool low = false; ; low = true)
        {
            try
            {
                report(GenerationStep.Loading, 0, 0);
                using var server = await GeneratorServer.StartAsync(_store.ProgramPath(protocol.Model.Id)!, protocol.Arguments(_store, low), _pidFile, _log, ct).ConfigureAwait(false);
                while (songs.Count < request.Variations)
                {
                    int piece = songs.Count + 1, seed = request.Seed + songs.Count;
                    AudioData? audio = null;
                    for (int t = 0; t <= SilentRetries && audio is null; t++, seed += RetrySeed)
                    {
                        var a = await protocol.MakeAsync(server, request, seed, s => report(s, piece, 0), ct).ConfigureAwait(false);
                        if (AudioFit.IsSilent(a.Mono())) continue;
                        audio = a;
                        songs.Add((a, seed));
                    }
                    if (audio is null) throw new GenerationException(GenerationFailure.NoAudio, Loc.T("generate.error.no_audio"));
                }
                return songs;
            }
            catch (GenerationException e) when (e.Failure == GenerationFailure.OutOfMemory && !low && protocol.HasLowMemoryMode)
            {
                _log?.Info("Generate audio: trying again with less graphics memory");
            }
        }
    }

    private static GeneratedAudio Finish(GeneratorModel model, GenerationRequest request, (AudioData Audio, int Seed) song, AudioData? voice, string path, CancellationToken ct)
    {
        var mono = song.Audio.Mono();
        var use = voice ?? song.Audio;
        // The cut is chosen by what is kept: bars where nobody sings are no use to a voice alone.
        float[]? choose = voice is null ? null : voice.Rate == song.Audio.Rate ? voice.Mono() : Resampler.Convert(voice.Mono(), voice.Rate, song.Audio.Rate, ct);
        var fit = AudioFit.Fit(mono, song.Audio.Rate, request, choose, ct);
        int shift = 0;
        double notes = 0;
        if (request.Kind != GenerationKind.Loop && request.Key is { } key)
            (shift, notes) = KeyFit.Choose(AudioFit.Chroma(mono, song.Audio.Rate, ct), key);
        new AudioData(use.Rate, AudioFit.Cut(use.Channels, use.Rate, fit)).Save(path);
        return new GeneratedAudio
        {
            Path = path, Kind = request.Kind, Description = request.Description.Trim(), Lyrics = request.Lyrics, Language = request.Language,
            VoiceOnly = voice is not null, Model = model.Id, ModelName = model.Name, Seed = song.Seed,
            Bpm = request.Bpm, HeardBpm = Math.Round(fit.HeardBpm, 2), FittedBpm = Math.Round(fit.FittedBpm, 2),
            LengthBeats = request.LengthBeats, BeatsPerBar = request.BeatsPerBar, Aligned = fit.Aligned,
            Key = request.Kind == GenerationKind.Loop ? "" : request.Key?.Long ?? "", NotesFit = Math.Round(notes, 3), Semitones = shift, Made = DateTimeOffset.Now,
        };
    }

    private static List<GeneratedAudio> Keep(List<GeneratedAudio> made, string folder)
    {
        var kept = new List<GeneratedAudio>();
        try
        {
            string name = NameOf(made[0].Description);
            int n = 0;
            foreach (var a in made)
            {
                string path;
                do path = Path.Combine(folder, $"{name} {++n}.wav");
                while (File.Exists(path) || File.Exists(GeneratedAudio.SidecarOf(path)));
                File.Move(a.Path, path);
                var audio = a with { Path = path };
                kept.Add(audio);
                audio.SaveSidecar();
            }
            return kept;
        }
        catch
        {
            foreach (var a in kept)
                foreach (var f in new[] { a.Path, GeneratedAudio.SidecarOf(a.Path) })
                    try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>A file name from the start of a description, cut at a word.</summary>
    internal static string NameOf(string description)
    {
        var bad = Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToHashSet();
        var text = new string(description.Select(c => char.IsControl(c) || bad.Contains(c) ? ' ' : c).ToArray());
        text = string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (text.Length > 48) text = text[..48] is var cut && cut.LastIndexOf(' ') is > 20 and var at ? cut[..at] : text[..48];
        text = text.Trim(' ', '.', ',');
        return text.Length == 0 ? Folder : text;
    }

    private AudioData CutVoice(AudioData song, IProgress<double> progress, CancellationToken ct)
    {
        float[] Side(int c) => Resampler.Convert(song.Channels[Math.Min(c, song.Channels.Length - 1)], song.Rate, StemSeparator.SampleRate, ct);
        using var separator = new StemSeparator(_store.RuntimePath!, _store.ModelPath(AiModels.Stems)!);
        var stems = separator.Separate(Side(0), Side(1), progress, ct);
        return new AudioData(StemSeparator.SampleRate, stems[Array.IndexOf(StemSeparator.Stems, "Vocals")]);
    }
}
