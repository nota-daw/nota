// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.App.Generation;
using Nota.Application;
using Nota.Application.Generation;
using Nota.Application.Localization;
using Nota.Presentation;
using Nota.Presentation.Generation;

// The Generate audio panel in the main window (specs/152), with a stand-in for the model: setup and
// terms, a run with its placeholder and clip, another variation, a failure, the voice, and the models
// in Settings. A folder after --generate-audio saves each state as PNG.
internal static class GenerateAudioChecks
{
    internal static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        var real = App.Services.GetRequiredService<GenerateServices>();
        var fake = new Fake(real.Generator);
        var folder = Directory.CreateTempSubdirectory("nota-generate-ui-").FullName;
        fake.Folder = folder;
        var copies = new Copies();
        var services = real with { Audition = copies, Generator = fake, Store = fake, Choice = new GeneratorChoice(real.Settings, fake, fake) };
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        engine.Transport.SetBpm(174);
        var window = new MainWindow { DataContext = vm, Width = 1400, Height = 900, Generation = services };
        window.Show();
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        T Named<T>(string name) where T : Control => window.FindControl<T>(name)!;
        void Settle() { for (int i = 0; i < 6; i++) pump(); }
        void Until(Func<bool> done)
        {
            for (var until = DateTime.UtcNow.AddSeconds(20); !done() && DateTime.UtcNow < until;) { pump(); Thread.Sleep(5); }
            Settle();
        }
        HashSet<string> Texts() => [.. Named<Control>("GenerateSide").GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text!)];
        void Shot(string name) => Save(window, shots, name);
        try
        {
            Settle();
            var side = Named<Control>("GenerateSide");
            check(Named<Control>("GenerateToggle").IsVisible && !side.IsVisible, "G1 The toolbar has the button and the panel is closed at first");
            typeof(MainWindow).GetMethod("SetView", flags)!.Invoke(window, [Enum.Parse(typeof(MainWindow).GetNestedType("MainView", flags)!, "Arrangement")]);
            object host = typeof(MainWindow).GetField("_generate", flags)!.GetValue(window)!;
            host.GetType().GetMethod("Toggle")!.Invoke(host, null);
            Settle();
            var model = (GenerateAudioViewModel)host.GetType().GetProperty("Model", flags)!.GetValue(host)!;
            check(side.IsVisible && side.Bounds.Width >= 320 && real.Settings.Current.GenerateShown, $"G1 It opens on the right, {side.Bounds.Width:0} wide, and stays open next time");
            check(model.View == GenerateView.Setup && Texts().Contains(Loc.T("generate.terms.commercial")), "G2 Without a model it offers one and says what its terms come to");
            Shot("setup");
            model.ShowTerms(); Settle();
            check(side.GetVisualDescendants().OfType<SelectableTextBlock>().Any(t => t.Text?.Length > 2000), "G2 …with the full text to read before the download");
            Shot("terms");
            model.Back();

            fake.Have.Add(AiModels.Flash);
            model.ModelsChanged(null);
            model.Input.Description = "Jungle, dusty, chopped amen";
            model.SetKind(GenerationKind.Loop); Settle();
            var link = side.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible && ToolTip.GetTip(b) as string is { } t && t.Contains("acemusic"))
                ?? side.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "ACE Music"));
            check(link is not null, "G3 The ACE Music link is on the panel while its model is in use");
            Shot("loop");

            int tracks = engine.Tracks.Count;
            fake.Hold = new TaskCompletionSource();
            var run = model.GenerateAsync();
            Until(() => model.Progress.Fraction > 0);
            var pending = (System.Collections.ICollection)typeof(ArrangementView).GetField("_pendingImports", flags)!.GetValue(Named<ArrangementView>("Timeline"))!;
            check(model.View == GenerateView.Generating && pending.Count == 1 && engine.Tracks.Count == tracks + 1, "G4 A run shows a placeholder where the clip will be");
            Shot("generating");
            fake.Hold.SetResult();
            Until(() => run.IsCompleted);
            check(model.View == GenerateView.Results && pending.Count == 0 && model.PlacedIndex == 0, "G4 …which the first variation replaces");
            var track = engine.Tracks.At(engine.Tracks.Count - 1)!;
            check(track.Clips.TryGetSnapshot(0, out var clip) && clip.StartBeat == 0 && Math.Abs(clip.LengthBeats - 16) < 1e-6, $"G4 …at four bars ({clip.LengthBeats})");
            bool Drawn() => typeof(ArrangementView).GetField("_tracks", flags)!.GetValue(Named<ArrangementView>("Timeline")) is System.Collections.IEnumerable all
                && all.Cast<dynamic>().Last().Clips[0].Peaks is float[] peaks && peaks.Max() > 0.05f;
            Until(Drawn);
            check(Drawn(), "G4 …with its waveform, once it is stretched");
            Shot("results");
            Save(window, shots, "results-light", "studio-light");
            model.Replace(1); Settle();
            Until(Drawn);
            check(Drawn() && model.PlacedIndex == 1 && track.Clips.TryGetSnapshot(0, out _) && !track.Clips.TryGetSnapshot(1, out _), $"G5 Replace swaps the clip for another variation ({Drawn()}, {model.PlacedIndex}, {track.Clips.TryGetSnapshot(0, out _)}, {track.Clips.TryGetSnapshot(1, out _)})");

            // A copy asked for first and ready first belongs to a play that was stopped.
            var early = model.TogglePlayAsync(0);
            _ = model.TogglePlayAsync(0);
            var late = model.TogglePlayAsync(1);
            copies.Asked[0].SetResult(model.Results[0].Path);
            Until(() => early.IsCompleted);
            check(!engine.Preview.IsPlaying && model.PlayingIndex == 1, "G5 A stopped play does not start when its copy is ready");
            copies.Asked[1].SetResult(model.Results[1].Path);
            Until(() => late.IsCompleted);
            check(late.IsCompletedSuccessfully && model.PlayingIndex == 1, "G5 …and the one asked for last does");
            model.StopPlaying();

            fake.Have.Add(AiModels.AceStep);
            services.Choice.Pick(AiModels.AceStep); Settle();
            check(Texts().Contains("ACE-Step 1.5") && !Texts().Contains("ACE Music"), "G6 A model picked in Settings shows in the open panel at once");
            services.Choice.Pick(AiModels.Flash); Settle();
            check(Texts().Contains("ACE Music"), "G6 …and so does going back");
            fake.Have.Remove(AiModels.AceStep);

            model.ShowModels(); Settle();
            check(Texts().Contains(model.Models[1].Name), "G6 The model can be changed from the panel");
            Shot("models");
            model.Back();

            model.SetKind(GenerationKind.Vocal);
            model.Input.Description = "Female voice, soft";
            model.Lyrics = "Hold the light a little longer\nWe were never good at leaving";
            model.ToggleSuggestions();
            Settle();
            Shot("vocal");
            model.SetKind(GenerationKind.Melody);
            model.Input.Description = "Rhodes, warm";
            fake.Hold = null;
            fake.Fails = new GenerationException(GenerationFailure.OutOfMemory, Loc.T("generate.error.out_of_memory"));
            tracks = engine.Tracks.Count;
            run = model.GenerateAsync();
            Until(() => run.IsCompleted);
            check(model.View == GenerateView.Error && Texts().Any(t => t.StartsWith(Loc.T("generate.error.out_of_memory"))) && engine.Tracks.Count == tracks && pending.Count == 0,
                "G7 A failure is explained and leaves the project as it was");
            Shot("error");
            fake.Fails = null;

            window.ShowAssistant(); Settle();
            var upper = Named<Control>("SideUpper");
            check(upper.IsVisible && side.IsVisible && side.TranslatePoint(default, window)!.Value.Y >= upper.TranslatePoint(default, window)!.Value.Y + upper.Bounds.Height - 1,
                "G8 With the Assistant open the two share the side");
            Shot("with-assistant");
            window.HideAssistant();
            host.GetType().GetMethod("Toggle")!.Invoke(host, null); Settle();
            check(!side.IsVisible, "G8 The button closes it again");

            Settings(check, Settle, services, fake, shots);
        }
        finally
        {
            real.Settings.Current.GenerateShown = false;
            window.Close(); Settle();
            try { Directory.Delete(folder, true); } catch (IOException) { }
        }
    }

    private static void Settings(Action<bool, string> check, Action settle, GenerateServices services, Fake fake, string? shots)
    {
        fake.Have.Add(AiModels.AceStep);
        var page = new PreferencesWindow(services.Settings) { Generation = services };
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(PreferencesWindow).GetField("_models", flags)!.SetValue(page, fake);
        typeof(PreferencesWindow).GetField("_downloadSource", flags)!.SetValue(page, 2);
        page.Show();
        page.ShowPage("Downloads");
        settle();
        var labels = page.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        check(labels.Contains(Loc.T("generate.model.use")) && labels.Contains(Loc.T("generate.model.in_use")) && fake.Models.Where(m => services.Choice.Find(m.Id) is not null).All(m => labels.Contains(m.Name)),
            "G9 Settings lists both models and one can be picked");
        Save(page, shots, "settings");
        page.Close(); settle();
        var terms = new ModelTermsWindow("ACE Music V1 Flash", fake.TermsOf(AiModels.Flash)!, Loc.T("generate.terms.accept")) { WindowStartupLocation = WindowStartupLocation.Manual };
        terms.Show(); settle();
        Save(terms, shots, "settings-terms");
        terms.Close(); settle();
    }

    private static void Save(Window window, string? folder, string name, string theme = "studio-dark")
    {
        if (folder is null) return;
        Directory.CreateDirectory(folder);
        NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
        for (int i = 0; i < 4; i++) Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        using (var frame = window.CaptureRenderedFrame()!) frame.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
        NotaThemeService.Set(new AppearanceChoice(false, "studio-dark", "studio-dark", "studio-dark"));
    }

    private sealed class Copies : IAuditionCopies
    {
        public List<TaskCompletionSource<string>> Asked { get; } = [];
        public Task<string> CopyAsync(GeneratedAudio audio, double bpm, CancellationToken ct = default)
        {
            Asked.Add(new TaskCompletionSource<string>());
            return Asked[^1].Task;
        }
    }

    private sealed class Fake(IAudioGenerator real) : IAudioGenerator, IModelStore
    {
        public HashSet<string> Have { get; } = [];
        public string Folder = "";
        public TaskCompletionSource? Hold;
        public Exception? Fails;

        IReadOnlyList<GeneratorModel> IAudioGenerator.Models => real.Models;
        public IReadOnlyList<GenerationStep> StepsOf(string model, bool voiceOnly) => real.StepsOf(model, voiceOnly);
        public string? TermsOf(string model) => real.TermsOf(model);
        public string? Computer => "Apple M2 Max, 32 GB";
        public bool Busy => false;

        public async Task<IReadOnlyList<GeneratedAudio>> GenerateAsync(string model, GenerationRequest request, IProgress<GenerationProgress>? progress = null, CancellationToken ct = default)
        {
            progress?.Report(new GenerationProgress(GenerationStep.Making, 2, request.Variations, 0.38));
            if (Fails is not null) throw Fails;
            if (Hold is not null) await Hold.Task.WaitAsync(ct);
            double[] heard = [request.Bpm, request.Bpm / 2, request.Bpm - 2, 0];
            return [.. heard.Select((bpm, i) =>
            {
                string path = Path.Combine(Folder, $"{request.Description} {i + 1}.wav");
                double fitted = i == 2 ? bpm : request.Bpm;
                File.WriteAllBytes(path, Wav(fitted, request.LengthBeats * 60 / fitted, i));
                return new GeneratedAudio
                {
                    Path = path, Kind = request.Kind, Description = request.Description, Model = model, ModelName = real.Models.First(m => m.Id == model).Name, Seed = i,
                    Bpm = request.Bpm, HeardBpm = bpm, FittedBpm = fitted, Aligned = i != 3, LengthBeats = request.LengthBeats, BeatsPerBar = request.BeatsPerBar,
                };
            })];
        }

        private static byte[] Wav(double bpm, double seconds, int kind)
        {
            const int rate = 44100;
            int n = (int)(seconds * rate), step = (int)(30 / bpm * rate);
            var random = new Random(kind);
            using var s = new MemoryStream();
            using var w = new BinaryWriter(s, Encoding.ASCII);
            w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
            for (int i = 0; i < n; i++)
                w.Write((short)((random.NextDouble() * 2 - 1) * 26000 * Math.Exp(-(i % step) / 3000.0) * ((i / step * (kind + 3)) % 8 / 8.0 * 0.7 + 0.3)));
            return s.ToArray();
        }

        public IReadOnlyList<StoreModel> Models => App.Services.GetRequiredService<IModelStore>().Models;
        public StoreModel? Runtime => null;
        public bool IsAvailable(string id) => true;
        public bool IsInstalled(string id) => Have.Contains(id);
        public long DownloadSize(string id) => Models.FirstOrDefault(m => m.Id == id)?.Size ?? 0;
        public Task InstallAsync(string id, IProgress<StoreProgress>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public void Uninstall(string id) { }
        public string? RuntimePath => null;
        public string? ModelPath(string id) => null;
        public event Action? Changed { add { } remove { } }
    }
}
