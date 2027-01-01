// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Nota.App;
using Nota.Application.Localization;
using Nota.Tests.Browser;

internal static class SimilarSearchChecks
{
    internal static void Run(Action<bool, string> check)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var task = Exercise(check);
        _ = task.ContinueWith(_ => stop.Cancel(), TaskScheduler.Default);
        Dispatcher.UIThread.MainLoop(stop.Token);
        if (!task.IsCompleted) throw new TimeoutException("Browser UI checks timed out");
        task.GetAwaiter().GetResult();
    }

    private sealed class ControlledDecoder : IWaveformDecoder
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Steps;

        public Nota.Engine.AudioImportStatus GetStatus() => new(1, 44100, 131072, 0, false);
        public int Step(long maxFrames)
        {
            if (++Steps > 1) return 0;
            Started.SetResult();
            Resume.Task.GetAwaiter().GetResult();
            return (int)maxFrames;
        }

        public int ReadPeaks(float[] minMax, int maxPoints) => 0;
        public void Dispose() => Disposed.SetResult();
    }

    // A FLAC whose header declares more frames than the file really carries (#1004): it decodes
    // in two blocks, then the header's frame count and the readable one part ways.
    private sealed class TruncatedDecoder : IWaveformDecoder
    {
        internal const long HeaderFrames = 352800;   // 8 s at 44.1 kHz, as the header declares
        internal const long DecodedFrames = 131072;  // what the truncated file really decodes to
        private int _steps;

        public Nota.Engine.AudioImportStatus GetStatus() => new(1, 44100, HeaderFrames,
            _steps >= 2 ? DecodedFrames : 0, _steps >= 2);

        public int Step(long maxFrames) => ++_steps >= 3 ? 0 : (int)Math.Min(maxFrames, HeaderFrames);

        public int ReadPeaks(float[] minMax, int maxPoints)
        {
            for (int i = 0; i < maxPoints; i++) { minMax[2 * i] = 0; minMax[2 * i + 1] = 0; }
            return maxPoints;
        }

        public void Dispose() { }
    }

    private sealed class FixtureSettings : Nota.Application.ISettingsService
    {
        public Nota.Application.Settings Current { get; } = new();
        public event Action? Changed { add { } remove { } }
        public void Save() { }
        public string ResolvedSamplesFolder() => "";
        public string ResolvedProjectsFolder() => "";
        public string PresetsFolder() => "";
    }

    private sealed class NoAudition : Nota.Application.IPresetAudition
    {
        public System.Collections.Generic.IReadOnlyList<Nota.Application.AuditionTrack> Tracks { get; } = [];
        public string AutoTrack(int effectKind) => Nota.Application.AuditionTrackIds.Auto;
        public Nota.Application.AuditionPlan? Plan(Nota.Application.AuditionSubject subject, string trackId,
            string? samplePath, out string reason) { reason = ""; return null; }
    }

    private static async Task CheckTruncatedDecodeDuration(string path, Action<bool, string> check)
    {
        var decoder = new TruncatedDecoder();
        using var engine = new Nota.Engine.Engine();
        var settings = new FixtureSettings();
        settings.Current.BrowserPreviewAuto = false;
        var player = new PreviewPlayer();
        player.Attach(engine.Preview, engine.Audio, settings, new NoAudition());
        player.OpenDecoder = _ => decoder;
        try
        {
            player.SetItem(BrowserFixture.Sample(path));
            // The worker posts the final entry, then the UI thread caches it; pump until it lands.
            double duration = double.NaN;
            string label = "";
            var cacheField = typeof(PreviewPlayer).GetField("_cache", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var infoType = typeof(PreviewPlayer).GetNestedType("FileInfoCache", BindingFlags.NonPublic)!;
            var durationProp = infoType.GetProperty("Duration")!;
            var metaProp = infoType.GetProperty("Meta")!;
            for (var until = DateTime.UtcNow.AddSeconds(20); DateTime.UtcNow < until;)
            {
                Dispatcher.UIThread.RunJobs();
                if (cacheField.GetValue(player) is System.Collections.IDictionary cache && cache.Contains(path))
                {
                    duration = (double)durationProp.GetValue(cache[path])!;
                    label = ((string[])metaProp.GetValue(cache[path])!)[0];
                    break;
                }
                await Task.Delay(5);
            }
            check(Math.Abs(duration - TruncatedDecoder.DecodedFrames / 44100.0) < 1e-9,
                $"B3 A truncated decode caches the readable duration, not the header estimate (got {duration:0.####} s)");
            check(label.StartsWith("2", StringComparison.Ordinal) && label.Contains("97"),
                $"B3 A truncated decode's footer text shows the readable duration too (got {label})");
        }
        finally
        {
            await player.ShutdownAsync();
        }
    }

    private static async Task CheckWaveformCancellation(string path, Action<bool, string> check)
    {
        var decoder = new ControlledDecoder();
        var player = new PreviewPlayer { OpenDecoder = _ => decoder };
        try
        {
            player.SetItem(BrowserFixture.Sample(path));
            await decoder.Started.Task.WaitAsync(ControlledSampleIndex.Timeout);
            player.SetItem(null);
            decoder.Resume.SetResult();
            // Shutdown also cancels the worker, so observe disposal before calling it.
            await decoder.Disposed.Task.WaitAsync(ControlledSampleIndex.Timeout);
            check(decoder.Steps == 1 && !player.HasSample,
                "F2 Clearing the file selection releases the decoder before the next block");
        }
        finally
        {
            decoder.Resume.TrySetResult();
            await player.ShutdownAsync();
        }
    }

    private static async Task Exercise(Action<bool, string> check)
    {
        using var fixture = new BrowserFixture();
        await CheckWaveformCancellation(fixture.FilePath, check);
        await CheckTruncatedDecodeDuration(fixture.FilePath, check);
        var model = fixture.Model;
        await model.RebuildSamplesAsync();
        var view = new BrowserView();
        view.SetViewModel(model);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        T Field<T>(string name) => (T)typeof(BrowserView).GetField(name, flags)!.GetValue(view)!;
        typeof(BrowserView).GetMethod("SelectTab", flags)!.Invoke(view, [3]);
        var window = new Window { Content = view, Width = 620, Height = 640 };
        window.Show();
        try
        {
            var status = Field<TextBlock>("_statusText");
            var chips = Field<WrapPanel>("_sampleChips");
            var folders = model.Samples.ToArray();
            string? folderStatus = status.Text;
            bool onUi = true;
            model.Samples.CollectionChanged += (_, _) => onUi &= Dispatcher.UIThread.CheckAccess();
            model.SimilarStatusChanged += () => onUi &= Dispatcher.UIThread.CheckAccess();

            CheckBpmPanel();

            // #1485: the panel is anchored to the BPM chip, so the filter it types must not replace the chip.
            void CheckBpmPanel()
            {
                Flyout? Panel() => (Flyout?)typeof(BrowserView).GetField("_bpmPanel", flags)!.GetValue(view);
                window.UpdateLayout();
                var bpm = chips.Children[2];
                var at = bpm.TranslatePoint(new Point(bpm.Bounds.Width / 2, bpm.Bounds.Height / 2), window)!.Value;
                window.MouseDown(at, MouseButton.Left);
                window.MouseUp(at, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                var panel = Panel();
                check(panel is { IsOpen: true } && chips.Children.Contains(bpm), "#1485 The tempo panel stays open after the click");
                if (panel is null) return;
                var min = ((StackPanel)((StackPanel)panel.Content!).Children[0]).Children.OfType<TextBox>().First();
                min.Text = "1";
                min.Text = "12";
                min.Text = "120";
                Dispatcher.UIThread.RunJobs();
                check(panel.IsOpen && model.SampleFilter.BpmMin == 120, $"#1485 …and while a range is typed, filtering live ({model.SampleFilter.BpmMin})");
                string Caption(Control chip) => ((StackPanel)((Border)chip).Child!).Children.OfType<TextBlock>().First().Text ?? "";
                check(Caption(chips.Children[2]).Contains("120"), $"#1485 The chip shows the range while the panel is open ({Caption(chips.Children[2])})");
                panel.Hide();
                Dispatcher.UIThread.RunJobs();
                check(Panel() is null && Caption(chips.Children[2]).Contains("120"), "#1485 The range stays after the panel closes");
                model.SampleFilter = model.SampleFilter with { BpmMin = 0, BpmMax = 0 };
                typeof(BrowserView).GetMethod("RebuildSampleChips", flags)!.Invoke(view, null);
                Dispatcher.UIThread.RunJobs();
            }

            async Task<(ControlledSampleIndex.Request Request, Task Done)> Start(string path)
            {
                var request = fixture.Index.Expect(path);
                var done = model.ShowSimilarAsync(BrowserFixture.Sample(path));
                await request.Started.Task.WaitAsync(ControlledSampleIndex.Timeout);
                return (request, done.WaitAsync(ControlledSampleIndex.Timeout));
            }

            var (first, obsolete) = await Start("A.wav");
            var (second, current) = await Start("B.wav");
            check(status.Text == Loc.F("browser.finding_sounds_like", "B.wav"), "B1 Pending label follows B");
            second.Finish("hit.wav");
            await current;
            var hitStatus = status.Text;
            first.Finish();
            await obsolete;
            check(model.SimilarAnchor?.Path == "B.wav" && model.Samples.Single().Path == "hit.wav" &&
                status.Text == hitStatus && hitStatus == Loc.Plural("browser.samples", 1), "B1 Late empty A leaves B visible");

            var (replacement, replacing) = await Start("C.wav");
            window.UpdateLayout();
            var chip = chips.Children[0];
            check(chip.IsEffectivelyVisible && chip.Bounds.Width > 0, "B2 Existing anchor chip remains visible");
            var point = chip.TranslatePoint(new Point(chip.Bounds.Width / 2, chip.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            check(model.SimilarAnchor == null && model.SimilarPending == null, "B2 Clicking the chip clears the pending replacement");
            replacement.Finish("late.wav");
            await replacing;
            check(model.Samples.SequenceEqual(folders) && status.Text == folderStatus, "B2 Folder rows and label restored");

            var (empty, completed) = await Start("empty.wav");
            empty.Finish();
            await completed;
            var unavailable = Loc.T("browser.couldnt_analyse_that_sample");
            check(status.Text == unavailable && model.Samples.Count == 0, "B3 Current empty result shows the existing feedback");
            var (failure, failed) = await Start("bad.wav");
            failure.Fail();
            await failed;
            check(status.Text == unavailable && model.SimilarAnchor?.Path == "empty.wav", "Current failure retains the anchor");

            var (tree, rebuilt) = await Start("tree.wav");
            await model.RebuildSamplesAsync();
            tree.Fail();
            await rebuilt;
            check(model.SimilarAnchor == null && status.Text == folderStatus, "B4 Rebuild survives a late error");
            var (reveal, revealed) = await Start("reveal.wav");
            var selected = model.RevealSample(fixture.FilePath);
            reveal.Finish("late.wav");
            await revealed;
            check(selected != null && model.Samples.Contains(selected) && status.Text == folderStatus, "B4 Revealed file stays visible");

            var (last, closed) = await Start("closed.wav");
            var before = status.Text;
            model.Dispose();
            last.Fail();
            await closed;
            check(status.Text == before, "Disposal suppresses late feedback");
            check(onUi, "Search notifications stay on the Avalonia UI thread");
        }
        finally { window.Close(); }
    }
}
