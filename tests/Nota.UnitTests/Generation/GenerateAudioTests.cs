// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Application.Generation;
using Nota.Application.Samples;
using Nota.Presentation.Generation;
using Xunit;

namespace Nota.UnitTests.Generation;

public class PromptIdeasTests
{
    private static readonly PromptIdeas Ideas = new([("house", "House", ["electronic", "club"]), ("new-style", "New style", ["fresh"])]);

    private static string Toggle(GenerationKind kind, string group, string text, string word)
        => Ideas.Toggle(kind, Ideas.Groups(kind).First(g => g.Name == group), text, word);

    [Fact]
    public void PickingAWordAddsItAndPickingItAgainRemovesIt()
    {
        string text = Toggle(GenerationKind.Loop, "sound", "Jungle", "Dusty");
        Assert.Equal("Jungle, dusty", text);
        Assert.Equal("Jungle", Toggle(GenerationKind.Loop, "sound", text, "Dusty"));
    }

    [Fact]
    public void ANewGenreReplacesTheOldWithItsDetailsAndKeepsOwnWords()
    {
        string text = Toggle(GenerationKind.Loop, "details", "Jungle, my own words", "Chopped amen");
        Assert.Equal("Jungle, my own words, chopped amen", text);
        Assert.Equal("House, my own words", Toggle(GenerationKind.Loop, "genre", text, "House"));
    }

    [Fact]
    public void ASkillThatIsNotInTheListStillAppears()
    {
        Assert.Contains(Ideas.Genres, g => g.Name == "New style");
        Assert.Contains(Ideas.Find("FRESH"), f => f.Any(g => g.Name == "New style"));
        Assert.Empty(Ideas.Find("no such genre"));
        // Its skill isn't there, so neither is the genre; one without a skill always is.
        Assert.DoesNotContain(Ideas.Genres, g => g.Name == "Dubstep");
        Assert.Contains(Ideas.Genres, g => g.Name == "Jungle");
    }

    [Theory]
    [InlineData("a, b, c, d, e, f", false)]
    [InlineData("a, b, c, d, e, f, g", true)]
    public void MoreThanSixPhrasesAreLong(string text, bool expected) => Assert.Equal(expected, PromptIdeas.IsLong(text));
}

public class KeyFitTests
{
    private static readonly MusicalKey AMinor = new(9, KeyMode.Minor);

    private static double[] Scale(int shift) => [.. Enumerable.Range(0, 12).Select(i => new[] { 0, 2, 4, 5, 7, 9, 11 }.Contains(((i - shift) % 12 + 12) % 12) ? 1.0 : 0)];

    [Fact]
    public void NotesOnTheScaleStay() => Assert.Equal((0, 1.0), KeyFit.Choose(Scale(0), AMinor));

    [Fact]
    public void ANeighbourKeyStays() => Assert.Equal(0, KeyFit.Choose(Scale(7), AMinor).Semitones);   // G major: one note differs

    [Theory]
    [InlineData(2, -2)]
    [InlineData(-1, 1)]
    public void NotesOffTheScaleMoveByTheSmallestShift(int off, int move) => Assert.Equal((move, 1.0), KeyFit.Choose(Scale(off), AMinor));

    [Fact]
    public void NoClearlyBetterShiftLeavesThePitch() => Assert.Equal(0, KeyFit.Choose([.. Enumerable.Repeat(1.0, 12)], AMinor).Semitones);
}

public class GenerateAudioViewModelTests
{
    private readonly Fakes _f = new();

    private GenerateAudioViewModel Model() => new(_f, new GeneratorChoice(_f, _f, _f), _f, new PromptIdeas([]), _f);

    [Fact]
    public void WithoutAModelItSetsUpAndTheTermsAreAcceptedByTheDownload()
    {
        var m = Model();
        Assert.Equal(GenerateView.Setup, m.View);
        m.Input.Description = "Jungle";
        Assert.False(m.CanGenerate);
        Assert.Null(m.Accepted);
        m.UseCard();
        Assert.Equal(AiModels.Flash, _f.Downloading);
        Assert.NotNull(m.Accepted);
        _f.Installed.Add(AiModels.Flash);
        m.ModelsChanged(null);
        Assert.Equal(GenerateView.Ready, m.View);
        Assert.True(m.CanGenerate);
    }

    [Fact]
    public void TheLimitGoesByTheTempoAskedFor()
    {
        _f.Installed.Add(AiModels.Flash);
        var m = Model();
        m.Input.Description = "Pad";
        _f.Bpm = 30;
        m.SetBars(32);
        Assert.False(m.CanGenerate);
        m.SetOwnBpm(120);
        Assert.True(m.CanGenerate);
        Assert.Contains(64.0.ToString("0.00", System.Globalization.CultureInfo.CurrentCulture), m.LengthNote(m.Spot));
        _f.Bpm = 120;
        m.SetOwnBpm(30);
        Assert.False(m.CanGenerate);
    }

    [Fact]
    public void AFailedDownloadStaysAtSetup()
    {
        var m = Model();
        m.UseCard();
        m.ModelsChanged("model:" + AiModels.Flash);
        Assert.Equal(AiModels.Flash, m.Downloading);
        m.ModelsChanged(null);
        Assert.Null(m.Downloading);
        Assert.Equal(GenerateView.Setup, m.View);
    }

    [Fact]
    public async Task ARunPlacesTheFirstAndReplaceTakesAnother()
    {
        _f.Installed.Add(AiModels.Flash);
        var m = Model();
        m.Input.Description = "Jungle";
        await m.GenerateAsync();
        Assert.Equal(GenerateView.Results, m.View);
        Assert.Equal(4, m.Results.Count);
        Assert.Equal(["begin 16", "end 1"], _f.Calls);
        Assert.Equal(174, _f.Asked!.Bpm);
        Assert.Null(_f.Asked.Key);   // a loop asks for no key
        m.Replace(2);
        Assert.Equal("replace 3", _f.Calls[^1]);
        Assert.Equal(2, m.PlacedIndex);
    }

    [Fact]
    public async Task CancelLeavesTheProjectAndGoesBack()
    {
        _f.Installed.Add(AiModels.Flash);
        _f.Hold = new TaskCompletionSource();
        var m = Model();
        m.Input.Description = "Jungle";
        var run = m.GenerateAsync();
        Assert.Equal(GenerateView.Generating, m.View);
        Assert.False(m.CanGenerate);
        m.Cancel();
        await run;
        Assert.Equal(GenerateView.Ready, m.View);
        Assert.Equal(["begin 16", "end nothing"], _f.Calls);
        Assert.False(m.Busy);
    }

    [Theory]
    [InlineData(AiModels.Flash, false)]
    [InlineData(AiModels.AceStep, true)]
    public async Task OutOfMemorySaysWhatToDo(string model, bool offersOther)
    {
        _f.Installed.Add(model);
        _f.Current.GenerateModel = model;
        _f.Fails = new GenerationException(GenerationFailure.OutOfMemory, "Memory.");
        var m = Model();
        m.Input.Description = "Jungle";
        await m.GenerateAsync();
        Assert.Equal(GenerateView.Error, m.View);
        Assert.StartsWith("Memory. ", m.Error);
        Assert.Equal(offersOther, m.Error.Contains("Flash"));
        Assert.True(m.CanGenerate);
    }

    [Fact]
    public async Task AVoiceAsksForTheSeparationModelFirst()
    {
        _f.Installed.Add(AiModels.Flash);
        _f.VoiceModel = false;
        var m = Model();
        m.SetKind(GenerationKind.Vocal);
        m.Input.Description = "Female voice";
        await m.GenerateAsync();
        Assert.Empty(_f.Calls);
        Assert.Equal(GenerateView.Ready, m.View);
        m.SetVoiceOnly(false);
        await m.GenerateAsync();
        Assert.Equal(GenerateView.Results, m.View);
        Assert.Equal("A minor", _f.Asked!.Key?.Long);
    }

    [Fact]
    public void ALanguageTheModelCannotSingHasToBePickedAgain()
    {
        _f.Installed.UnionWith([AiModels.Flash, AiModels.AceStep]);
        var m = Model();
        m.SetKind(GenerationKind.Vocal);
        m.Input.Description = "Female voice";
        m.SetLanguage("ja");
        Assert.True(m.CanGenerate);
        m.ShowModels();
        m.PickCard(AiModels.AceStep);
        m.UseCard();
        Assert.Equal(GenerateView.Ready, m.View);
        Assert.True(m.LanguageMissing);
        Assert.False(m.CanGenerate);
    }

    [Fact]
    public void AnotherModelStandsInWhenThePickedOneIsRemoved()
    {
        _f.Installed.UnionWith([AiModels.Flash, AiModels.AceStep]);
        var m = Model();
        Assert.Equal("One", m.Model?.Name);
        _f.Installed.Remove(AiModels.Flash);
        m.ModelsChanged(null);
        Assert.Equal("Two", m.Model?.Name);
        Assert.Equal("One", m.StandsInFor);
        _f.Installed.Clear();
        m.ModelsChanged(null);
        Assert.Equal(GenerateView.Setup, m.View);
    }

    [Fact]
    public void TheSelectionGivesTheLength()
    {
        _f.Installed.Add(AiModels.Flash);
        var m = Model();
        m.Input.Description = "Jungle";
        m.SetBars(0);
        Assert.False(m.CanGenerate);   // nothing is selected
        _f.Selection = 12;
        Assert.True(m.CanGenerate);
        Assert.Equal(12, m.LengthBeats(m.Spot));
        _f.Selection = 4000;
        Assert.False(m.CanGenerate);
    }

    [Fact]
    public async Task LabelsSayWhatWasHeard()
    {
        _f.Installed.Add(AiModels.Flash);
        GeneratedAudio A(GenerationKind kind, double heard, double fitted, string key = "", double fit = 0, int move = 0) => new()
        {
            Kind = kind, Description = "", Model = AiModels.Flash, ModelName = "One", Bpm = 174, HeardBpm = heard, FittedBpm = fitted, Aligned = true,
            Key = key, NotesFit = fit, Semitones = move,
        };
        await Task.CompletedTask;
        Assert.Equal("Heard 174 BPM", GenerateAudioViewModel.HeardText(A(GenerationKind.Loop, 174, 174)));
        Assert.Equal("Heard 87 BPM, doubled", GenerateAudioViewModel.HeardText(A(GenerationKind.Loop, 87, 174)));
        Assert.Equal("Heard 172 BPM, set to 174", GenerateAudioViewModel.HeardText(A(GenerationKind.Loop, 172, 172)));
        Assert.Equal("Fits A minor", GenerateAudioViewModel.HeardText(A(GenerationKind.Melody, 174, 174, "A minor", 0.9)));
        Assert.Equal("May not fit A minor", GenerateAudioViewModel.HeardText(A(GenerationKind.Melody, 174, 174, "A minor", 0.6)));
        Assert.Equal("Moved \u22122\u2009st to fit A minor", GenerateAudioViewModel.HeardText(A(GenerationKind.Vocal, 174, 174, "A minor", 0.9, -2)));
        Assert.Equal("No beat found, not aligned", GenerateAudioViewModel.HeardText(A(GenerationKind.Loop, 0, 174) with { Aligned = false }));
    }

    private sealed class Fakes : IAudioGenerator, IModelStore, ISettingsService, IGenerateHost
    {
        public HashSet<string> Installed { get; } = [];
        public List<string> Calls { get; } = [];
        public string? Downloading;
        public bool VoiceModel = true;
        public double Selection, Bpm = 174;
        public TaskCompletionSource? Hold;
        public Exception? Fails;
        public GenerationRequest? Asked;

        // The generator
        IReadOnlyList<GeneratorModel> IAudioGenerator.Models { get; } =
            [new(AiModels.Flash, "One", "", "", "1", ["en", "ja"]), new(AiModels.AceStep, "Two", "", "", null, ["en"])];
        public IReadOnlyList<GenerationStep> StepsOf(string model, bool voiceOnly) => [GenerationStep.Loading, GenerationStep.Making, GenerationStep.Fitting];
        public string? TermsOf(string model) => "Terms";
        public string? Computer => null;
        public bool Busy => false;
        public async Task<IReadOnlyList<GeneratedAudio>> GenerateAsync(string model, GenerationRequest request, IProgress<GenerationProgress>? progress = null, CancellationToken ct = default)
        {
            Asked = request;
            if (Fails is not null) throw Fails;
            if (Hold is not null) await Hold.Task.WaitAsync(ct);
            return [.. Enumerable.Range(1, request.Variations).Select(i => new GeneratedAudio
            {
                Path = $"{i}.wav", Kind = request.Kind, Description = request.Description, Model = model, ModelName = model, LengthBeats = request.LengthBeats,
            })];
        }

        // The store
        public IReadOnlyList<StoreModel> Models => [];
        public StoreModel? Runtime => null;
        public bool IsAvailable(string id) => true;
        public bool IsInstalled(string id) => Installed.Contains(id);
        public long DownloadSize(string id) => 6_000_000_000;
        public Task InstallAsync(string id, IProgress<StoreProgress>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public void Uninstall(string id) { }
        public string? RuntimePath => null;
        public string? ModelPath(string id) => null;
        event Action? IModelStore.Changed { add { } remove { } }

        // The settings
        public Settings Current { get; } = new() { GenerateModel = AiModels.Flash };
        public string ResolvedProjectsFolder() => "";
        public string ResolvedSamplesFolder() => "";
        public string PresetsFolder() => "";
        public void Save() { }
        event Action? ISettingsService.Changed { add { } remove { } }

        // The window
        public GenerateSpot Spot(bool selection) => new(16, Selection, 4, "4", 5, Bpm, new MusicalKey(9, KeyMode.Minor), -1);
        public void Begin(GenerateSpot spot, double lengthBeats) => Calls.Add($"begin {lengthBeats}");
        public void ShowProgress(double fraction) { }
        public void End(GeneratedAudio? result) => Calls.Add("end " + (result?.Name ?? "nothing"));
        public void Replace(GeneratedAudio result) => Calls.Add("replace " + result.Name);
        public Task<bool> EnsureVoiceModelAsync() => Task.FromResult(VoiceModel);
        public bool Download(string model, string name, long size) { Downloading = model; return true; }
        public Task PlayAsync(GeneratedAudio audio) => Task.CompletedTask;
        public void StopPlaying() { }
    }
}
