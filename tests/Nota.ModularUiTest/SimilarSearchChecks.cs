// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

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

    private static async Task Exercise(Action<bool, string> check)
    {
        using var fixture = new BrowserFixture();
        // The waveform worker observes this generation between decode blocks.
        var player = new PreviewPlayer();
        int Generation() => (int)typeof(PreviewPlayer).GetField("_loadGen",
            BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(player)!;
        player.SetItem(BrowserFixture.Sample(fixture.FilePath));
        int loading = Generation();
        player.SetItem(null);
        check(loading != Generation() && !player.HasSample, "F2 Clearing the file selection cancels the active waveform decode");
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
