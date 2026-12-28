// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using CommunityToolkit.Mvvm.ComponentModel;
using Nota.Application;
using Nota.Application.Generation;
using Nota.Application.Localization;
using Nota.Application.Samples;

namespace Nota.Presentation.Generation;

public enum GenerateView { Setup, Ready, Generating, Results, Error, Models, Terms }

/// <summary>The place in the project a result is made for.</summary>
/// <param name="SelectionBeats">Length of the Arrangement's time selection; 0 without one.</param>
/// <param name="Metre">The time signature as the models take it.</param>
/// <param name="TrackId">The track picked for it, or -1.</param>
public readonly record struct GenerateSpot(double StartBeat, double SelectionBeats, double BeatsPerBar, string Metre, int Bar, double Bpm, MusicalKey? Key, int TrackId);

/// <summary>What the panel needs from the main window.</summary>
public interface IGenerateHost
{
    /// <param name="selection">From the time selection rather than the playhead.</param>
    GenerateSpot Spot(bool selection);
    /// <summary>Marks the target with a placeholder.</summary>
    void Begin(GenerateSpot spot, double lengthBeats);
    void ShowProgress(double fraction);
    /// <summary>Places the result where the placeholder is; null takes the placeholder away.</summary>
    void End(GeneratedAudio? result);
    void Replace(GeneratedAudio result);
    /// <summary>Asks for the separation model and downloads it if the user agrees.</summary>
    Task<bool> EnsureVoiceModelAsync();
    /// <summary>Downloads a model as Settings → Downloads does; false when another download runs.</summary>
    bool Download(string model, string name, long size);
    Task PlayAsync(GeneratedAudio audio);
    void StopPlaying();
}

/// <summary>What a kind remembers while another one is shown.</summary>
public sealed class KindInput(int bars)
{
    public string Description { get; set; } = "";
    /// <summary>0 takes the length of the time selection.</summary>
    public int Bars { get; set; } = bars;
    public int Group { get; set; }
}

/// <summary>The Generate audio panel (specs/152): what is asked for, which model makes it, and what
/// became of it. <see cref="Changed"/> asks for the panel to be drawn again; typing doesn't raise it.</summary>
public sealed class GenerateAudioViewModel : ObservableObject
{
    /// <summary>Longer pieces than this are songs, not clips, and the models lose the thread.</summary>
    public const double MaxSeconds = 240;
    private const double WordsPerSecond = 3;

    private readonly IAudioGenerator _generator;
    private readonly GeneratorChoice _choice;
    private readonly IModelStore _store;
    private readonly IGenerateHost _host;
    private readonly ILogSink? _log;
    private readonly Dictionary<GenerationKind, KindInput> _inputs = new()
    {
        [GenerationKind.Loop] = new(4), [GenerationKind.Melody] = new(4), [GenerationKind.Vocal] = new(8),
    };
    private CancellationTokenSource? _run;
    private GenerateView _view, _back;
    private string? _downloading;

    public GenerateAudioViewModel(IAudioGenerator generator, GeneratorChoice choice, IModelStore store, PromptIdeas ideas, IGenerateHost host, ILogSink? log = null)
    {
        (_generator, _choice, _store, Ideas, _host, _log) = (generator, choice, store, ideas, host, log);
        Card = choice.InUse ?? choice.Picked;
        _view = choice.InUse is null ? GenerateView.Setup : GenerateView.Ready;
    }

    public event Action? Changed;
    private void Redraw() => Changed?.Invoke();

    public PromptIdeas Ideas { get; }
    public GenerateView View => _view;

    // ---- what is asked for ---------------------------------------------------------------------

    public GenerationKind Kind { get; private set; }
    public KindInput Input => _inputs[Kind];
    public string Lyrics { get; set; } = "";
    public string Language { get; private set; } = "en";
    public bool VoiceOnly { get; private set; } = true;
    public int Variations { get; private set; } = 4;
    /// <summary>A tempo other than the project's, or null.</summary>
    public double? OwnBpm { get; private set; }
    /// <summary>A key other than the project's for melodies and vocals, or null; <see cref="UseProjectKey"/> decides.</summary>
    public MusicalKey? OwnKey { get; private set; }
    public bool UseProjectKey { get; private set; } = true;
    public bool LoopUsesKey { get; private set; }
    public string GenreSearch { get; set; } = "";
    private bool? _suggestions;
    public bool SuggestionsShown => _suggestions ?? View is GenerateView.Ready;

    public IReadOnlyList<int> BarChoices => Kind == GenerationKind.Vocal ? [8, 16, 32] : [1, 2, 4, 8];

    public void SetKind(GenerationKind kind) { Kind = kind; GenreSearch = ""; Redraw(); }
    public void SetBars(int bars) { Input.Bars = bars; Redraw(); }
    public void SetGroup(int group) { Input.Group = group; Redraw(); }
    public void SetVariations(int n) { Variations = n; Redraw(); }
    public void SetVoiceOnly(bool on) { VoiceOnly = on; Redraw(); }
    public void SetLanguage(string code) { Language = code; Redraw(); }
    public void SetOwnBpm(double? bpm) { OwnBpm = bpm; Redraw(); }
    /// <summary>The own tempo while it is being dragged: nothing is drawn again under the pointer.</summary>
    public void DragOwnBpm(double bpm) => OwnBpm = bpm;
    public void SetLoopUsesKey(bool on) { LoopUsesKey = on; Redraw(); }
    public void SetKey(bool project, MusicalKey? own) { (UseProjectKey, OwnKey) = (project, own); Redraw(); }
    public void ToggleSuggestions() { _suggestions = !SuggestionsShown; Redraw(); }

    public GenerateSpot Spot => _host.Spot(Input.Bars == 0);
    public MusicalKey? Key(GenerateSpot spot) => Kind == GenerationKind.Loop ? LoopUsesKey ? spot.Key : null : UseProjectKey ? spot.Key : OwnKey;
    public double Bpm(GenerateSpot spot) => OwnBpm ?? spot.Bpm;
    public double LengthBeats(GenerateSpot spot) => Input.Bars == 0 ? spot.SelectionBeats : Input.Bars * spot.BeatsPerBar;

    /// <summary>"4 bars, 5.52 s at bar 5"; without a selection, what to do.</summary>
    public string LengthNote(GenerateSpot spot)
    {
        double beats = LengthBeats(spot), bars = beats / spot.BeatsPerBar;
        if (beats <= 0) return Loc.T("generate.length.select_first");
        double seconds = beats * 60 / Bpm(spot);
        if (seconds > MaxSeconds) return Loc.F("generate.length.too_long", MaxSeconds / 60);
        return Loc.F("generate.length.note", BarsText(bars), seconds.ToString("0.00", System.Globalization.CultureInfo.CurrentCulture), spot.Bar);
    }

    public static string BarsText(double bars) => Math.Abs(bars - 1) < 0.001 ? Loc.T("generate.one_bar")
        : Loc.F("generate.bars", bars.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture));

    /// <summary>Whether the lyrics have more words than can be sung in the time.</summary>
    public bool LyricsTooLong(GenerateSpot spot)
        => Kind == GenerationKind.Vocal && LengthBeats(spot) * 60 / Bpm(spot) * WordsPerSecond is > 0 and var room
           && Lyrics.Split('\n').Where(l => !l.TrimStart().StartsWith('[')).Sum(l => l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length) > room;

    public bool IsLongPrompt => PromptIdeas.IsLong(Input.Description);
    public IdeaGroup Group => Ideas.Groups(Kind)[Math.Clamp(Input.Group, 0, Ideas.Groups(Kind).Count - 1)];
    public void ToggleIdea(string word) => Input.Description = Ideas.Toggle(Kind, Group, Input.Description, word);

    /// <summary>The languages of the model in use; one it can't sing has to be picked again.</summary>
    public IReadOnlyList<string> Languages => Model?.Languages ?? [];
    public bool LanguageMissing => Kind == GenerationKind.Vocal && !Languages.Contains(Language);

    public bool CanGenerate => View is GenerateView.Ready or GenerateView.Results or GenerateView.Error && _choice.InUse is not null
        && Input.Description.Trim().Length > 0 && !LanguageMissing
        && Spot is var spot && LengthBeats(spot) is > 0 and var beats && beats * 60 / Bpm(spot) <= MaxSeconds;

    // ---- the model -----------------------------------------------------------------------------

    public IReadOnlyList<GeneratorModel> Models => _generator.Models;
    public string? Computer => _generator.Computer;
    public GeneratorModel? Model => _choice.Find(_choice.InUse);
    /// <summary>The model whose card is picked in the list, in use or not.</summary>
    public string Card { get; private set; }
    public GeneratorModel CardModel => _choice.Find(Card)!;
    public bool First => _choice.InUse is null;
    public bool IsInstalled(string id) => _store.IsInstalled(id);
    public bool IsAvailable(string id) => _store.IsAvailable(id);
    public long DownloadSize(string id) => _store.DownloadSize(id);
    public string? Downloading => _downloading;
    public DateTimeOffset? Accepted => _choice.Accepted(Card);
    public string Terms => _generator.TermsOf(Card) ?? "";
    /// <summary>The picked model was removed and the other one stands in for it.</summary>
    public string? StandsInFor => _choice.InUse is { } use && use != _choice.Picked ? _choice.Find(_choice.Picked)!.Name : null;

    public void PickCard(string id) { Card = id; Redraw(); }

    public void ShowModels()
    {
        if (View == GenerateView.Generating) return;
        if (View is not (GenerateView.Models or GenerateView.Terms)) { _back = View; Card = _choice.InUse ?? _choice.Picked; }
        Go(First ? GenerateView.Setup : GenerateView.Models);
    }

    public void ShowTerms() => Go(GenerateView.Terms);

    public void Back() => Go(View == GenerateView.Terms ? First ? GenerateView.Setup : GenerateView.Models : _back);

    /// <summary>The button under the cards: use the model, downloading it first when it isn't here.
    /// For a model with terms, pressing it is accepting them, and the button says so.</summary>
    public void UseCard()
    {
        if (IsInstalled(Card))
        {
            _choice.Pick(Card);
            Go(_back is GenerateView.Results or GenerateView.Error ? _back : GenerateView.Ready);
            return;
        }
        if (_downloading is not null || !IsAvailable(Card)) return;
        _choice.Accept(Card);
        _downloading = Card;
        if (!_host.Download(Card, CardModel.Name, DownloadSize(Card))) _downloading = null;
        Redraw();
    }

    /// <summary>A download or removal ended, here or in Settings.</summary>
    public void ModelsChanged(string? busy)
    {
        if (_downloading is { } id && busy != "model:" + id)
        {
            _downloading = null;
            if (IsInstalled(id))
            {
                _choice.Pick(id);
                if (View is GenerateView.Setup or GenerateView.Models or GenerateView.Terms)
                    _view = View == GenerateView.Setup || _back is GenerateView.Setup ? GenerateView.Ready : _back;
            }
        }
        if (View == GenerateView.Generating) return;
        if (_choice.InUse is null) _view = View == GenerateView.Terms ? View : GenerateView.Setup;
        else if (View == GenerateView.Setup) _view = GenerateView.Ready;
        Redraw();
    }

    /// <summary>Another model was picked: its name, link and languages are drawn again.</summary>
    public void ChoiceChanged()
    {
        if (View != GenerateView.Generating) Redraw();
    }

    private void Go(GenerateView view) { _view = view; Redraw(); }

    // ---- a run ---------------------------------------------------------------------------------

    public IReadOnlyList<GenerationStep> Steps { get; private set; } = [];
    public GenerationProgress Progress { get; private set; }
    public IReadOnlyList<GeneratedAudio> Results { get; private set; } = [];
    public int PlacedIndex { get; private set; } = -1;
    public int PlayingIndex { get; private set; } = -1;
    public string Error { get; private set; } = "";
    /// <summary>Raised for each progress report, so that only the bar and the steps are drawn again.</summary>
    public event Action? Progressed;
    public bool Busy => _run is not null;
    public bool Cancelling => _run is { IsCancellationRequested: true };
    public void Cancel() { _run?.Cancel(); Redraw(); }

    public async Task GenerateAsync()
    {
        if (!CanGenerate || _run is not null || _choice.InUse is not { } model) return;
        bool voice = Kind == GenerationKind.Vocal && VoiceOnly;
        var run = _run = new CancellationTokenSource();
        var before = View;
        bool marked = false;
        try
        {
            if (voice && !await _host.EnsureVoiceModelAsync()) return;
            StopPlaying();
            var spot = Spot;
            var request = new GenerationRequest(Kind, Input.Description, LengthBeats(spot), Bpm(spot))
            {
                StepsPerBar = Math.Max(1, (int)Math.Round(spot.BeatsPerBar * 4)), Metre = spot.Metre, Key = Key(spot), Lyrics = Kind == GenerationKind.Vocal ? Lyrics : "",
                Language = Kind == GenerationKind.Vocal ? Language : "", VoiceOnly = voice, Variations = Variations, Seed = Random.Shared.Next(1, 1_000_000_000),
            };
            Steps = _generator.StepsOf(model, voice);
            Progress = new GenerationProgress(Steps[0], 0, Variations, 0);
            _suggestions = null;
            _host.Begin(spot, request.LengthBeats);
            marked = true;
            Go(GenerateView.Generating);
            var progress = new Progress<GenerationProgress>(p =>
            {
                if (_run != run || run.IsCancellationRequested) return;
                Progress = p;
                _host.ShowProgress(p.Fraction);
                Progressed?.Invoke();
            });
            var made = await _generator.GenerateAsync(model, request, progress, run.Token);
            marked = false;
            _host.End(made[0]);
            (Results, PlacedIndex, PlayingIndex) = (made, 0, -1);
            _view = GenerateView.Results;
        }
        catch (OperationCanceledException) { _view = before; }
        catch (GenerationException e)
        {
            Error = e.Message;
            if (e.Failure == GenerationFailure.OutOfMemory) Error += " " + (model == AiModels.Flash ? Loc.T("generate.error.memory_advice") : Loc.T("generate.error.memory_advice_switch"));
            _view = e.Failure == GenerationFailure.NoModel ? GenerateView.Setup : GenerateView.Error;
        }
        catch (Exception e)
        {
            _log?.Error("Generate audio failed", e);
            Error = Loc.F("generate.error.unexpected", e.Message);
            _view = GenerateView.Error;
        }
        finally
        {
            if (marked) _host.End(null);
            _run = null;
            run.Dispose();
            Redraw();
        }
    }

    // ---- results -------------------------------------------------------------------------------

    public void Replace(int index)
    {
        if (index == PlacedIndex) return;
        _host.Replace(Results[index]);
        PlacedIndex = index;
        Redraw();
    }

    public async Task TogglePlayAsync(int index)
    {
        if (PlayingIndex == index) { StopPlaying(); Redraw(); return; }
        PlayingIndex = index;
        Redraw();
        try { await _host.PlayAsync(Results[index]); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            _log?.Warn($"Generate audio: could not play {Results[index].Path}: {e.Message}");
            if (PlayingIndex != index) return;   // another one was started meanwhile
            PlayingIndex = -1;
            Redraw();
        }
    }

    /// <summary>The player stopped by itself, or something else is playing.</summary>
    public void PlayingEnded()
    {
        if (PlayingIndex < 0) return;
        PlayingIndex = -1;
        Redraw();
    }

    public void StopPlaying()
    {
        if (PlayingIndex < 0) return;
        PlayingIndex = -1;
        _host.StopPlaying();
    }

    /// <summary>Another project is open: its clips are not this one's results.</summary>
    public void ProjectChanged()
    {
        Results = [];
        PlacedIndex = -1;
        if (View is GenerateView.Results or GenerateView.Error) _view = GenerateView.Ready;
        if (_back is GenerateView.Results or GenerateView.Error) _back = GenerateView.Ready;
        StopPlaying();
        Redraw();
    }

    /// <summary>What was heard and changed (FR-011): for a loop its tempo, else whether the notes fit the key.</summary>
    public static string HeardText(GeneratedAudio a)
    {
        if (!a.Aligned) return Loc.T("generate.heard.no_beat");
        if (a.Kind != GenerationKind.Loop)
            return a.Key.Length == 0 ? Loc.F("generate.heard.tempo", Whole(a.HeardBpm))
                : a.Semitones != 0 ? Loc.F("generate.heard.moved", (a.Semitones > 0 ? "+" : "\u2212") + Math.Abs(a.Semitones), a.Key)
                : a.FitsKey ? Loc.F("generate.heard.fits", a.Key) : Loc.F("generate.heard.may_not_fit", a.Key);
        double ratio = a.FittedBpm / a.HeardBpm;
        if (ratio > 1.5) return Loc.F("generate.heard.doubled", Whole(a.HeardBpm));
        if (ratio < 0.67) return Loc.F("generate.heard.halved", Whole(a.HeardBpm));
        return Whole(a.FittedBpm) == Whole(a.Bpm) ? Loc.F("generate.heard.tempo", Whole(a.HeardBpm))
            : Loc.F("generate.heard.set", Whole(a.HeardBpm), Whole(a.Bpm));
    }

    public static string Whole(double bpm) => bpm.ToString("0", System.Globalization.CultureInfo.CurrentCulture);
}
