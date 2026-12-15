// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

internal static class WorkspaceChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var history = new DspHistory();
        history.Add(0, 12, 75);
        history.Add(31, 66, 77);
        history.Add(52, 96, 78);
        history.Add(60, 82, 80);
        check(history.Visible(10).Length == 2 && history.Visible(30).Length == 3 &&
            history.Visible(60).Length == 3, "History expires samples at interval boundaries");
        check(history.Visible(10).Sum(p => p.Dropouts) == 3, "Visible dropouts exclude earlier counts");
        history.TogglePause();
        history.Add(125, 23, 2);
        check(history.Visible(10)[^1].Load == 82, "Pause freezes the visible history");
        history.TogglePause();
        check(history.Visible(60).Single() == new DspPoint(125, 23, 0), "Resume shows fresh data after device counter reset");
        history.Reset(2);
        check(history.Visible(60).Length == 0, "Reset clears history");
        check(DspHistory.ThreadRates(2, [1, 2, 3], [1.5, double.NaN, 0]).SequenceEqual(new double?[] { 25, null, null }),
            "Worker and callback percentages use one logical CPU and reject invalid deltas");
        var reader = new SystemUsageReader();
        reader.Read();
        Thread.Sleep(150);
        var usage = reader.Read();
        Console.WriteLine($"System usage {usage.Ram}, {usage.Cpus.Length} logical CPUs");
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
        {
            check(usage.Ram is { Used: > 0, Available: >= 0 } ram &&
                (ram.Private == null || ram.Other + ram.Private == ram.Used), "RAM categories do not overlap");
            check(usage.Cpus.Any(c => c.Percent is >= 0 and <= 100 && c.Core.HasValue), "OS exposes logical CPU load and core membership");
        }
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        vm.Engine.Audio.Stop();
        bool mode = vm.Transport.LoopRecordReplace;
        var choices = MainWindow.RecordModes(vm).ToArray();
        check(choices.Length == 2 && choices[mode ? 1 : 0].IsChecked && !vm.Transport.RecordOn, "Opening record modes only reads transport");
        choices[mode ? 0 : 1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        check(vm.Transport.LoopRecordReplace != mode && !vm.Transport.RecordOn, "Choosing a mode leaves recording off");
        vm.Transport.LoopRecordReplace = mode;
        bool preview = false;
        ulong pattern = 0;
        ClickSounds? sounds = null;
        var editor = new ClickPatternEditor(new MeterMarker(0, 4, 4), vm.Settings,
            (_, _, bits) => { pattern = bits; return true; }, saved => sounds = saved, play => preview = play);
        var window = new Window { Width = 368, Height = 520, Content = editor };
        window.Show();
        editor.UpdatePreview(true, -1, 120);
        pump();
        editor.GetVisualDescendants().OfType<NumericUpDown>().Single().Value = 32;
        pump();
        var pads = editor.GetVisualDescendants().OfType<UniformGrid>().Single();
        check(pads.Children.Count == 32 && pads.Columns == 8 && pads.Children[31].Bounds.Y > pads.Children[0].Bounds.Y,
            "32 metronome pads wrap across four rows");
        void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pump();
        }
        foreach (int level in new[] { 1, 0, 2 })
        {
            Click((Button)pads.Children[0]);
            check((int)(pattern & 3) == level, $"Click level cycles to {level}");
        }
        var play = editor.GetVisualDescendants().OfType<Button>().Single(b =>
            AutomationProperties.GetName(b) == Loc.T("metronome.preview"));
        Click(play);
        check(preview, "Preview requests an independent audition");
        editor.UpdatePreview(true, 31, 120);
        Click(play);
        check(!preview, "Stop ends audition");
        void Capture(Window host, string file)
        {
            if (Environment.GetEnvironmentVariable("NOTA_WORKSPACE_SHOTS") is not { } folder) return;
            Directory.CreateDirectory(folder);
            using var frame = host.CaptureRenderedFrame()!;
            frame.Save(Path.Combine(folder, file + ".png"), new PngBitmapEncoderOptions());
        }
        Capture(window, "pattern");
        editor.UpdatePreview(true, -1, 120);
        var lastPad = (Button)pads.Children[31];
        var muted = lastPad.ContextMenu!.Items.OfType<MenuItem>().Single(i => i.Header as string == Loc.T("metronome.muted"));
        muted.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        check(pattern >> 62 == 0, "Context menu sets the last two accent bits");
        Click(editor.GetVisualDescendants().OfType<Button>().Single(b =>
            AutomationProperties.GetName(b) == Loc.T("common.save_preset")));
        var presetName = editor.GetVisualDescendants().OfType<TextBox>().Single(t =>
            t.PlaceholderText == Loc.T("metronome.preset_name"));
        presetName.Text = "Triplet test";
        pump();
        Click(editor.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == Loc.T("common.save_preset")));
        var presets = editor.GetVisualDescendants().OfType<ComboBox>().Single();
        int savedIndex = presets.SelectedIndex;
        presets.SelectedIndex = 0;
        check(pads.Children.Count == 4, "Factory preset restores the region default");
        presets.SelectedIndex = savedIndex;
        check(pads.Children.Count == 32 && pattern >> 62 == 0 && sounds == vm.Settings.Current.MetronomeSounds,
            "Saved preset restores pad count, muted accent and sounds");
        window.Close();

        bool settings = false;
        var monitor = new DspMonitor(vm.Engine.Diagnostics, vm.Engine.Audio,
            App.Services.GetRequiredService<IProcessCpu>(), reader, () => settings = true);
        monitor.Show();
        pump();
        Button Find(string text) => monitor.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text);
        Click(Find(Loc.T("monitor.pause")));
        Click(Find(Loc.T("monitor.reset")));
        Click(Find(Loc.T("monitor.resume")));
        Click(Find(Loc.T("monitor.settings")));
        check(settings && !vm.Transport.RecordOn && !vm.Engine.Audio.IsRunning, "Monitor controls leave device and recording unchanged");
        bool RamVisible() => monitor.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("GiB") == true);
        var wait = System.Diagnostics.Stopwatch.StartNew();
        while (!RamVisible() && wait.Elapsed.TotalSeconds < 4) pump();
        Click(Find(Loc.T("monitor.advanced")));
        Click(Find(Loc.T("monitor.overview")));
        if (usage.Ram.HasValue)
            check(RamVisible(), "Overview shows sampled system memory");
        Capture(monitor, "overview");
        Click(Find(Loc.T("monitor.pause")));
        var graph = monitor.GetVisualDescendants().OfType<DspGraph>().Single();
        graph.Update([new(1, 63, 2), new(2, 76, 0)], 10);
        graph.Focus(NavigationMethod.Tab);
        monitor.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        monitor.KeyReleaseQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        pump();
        check(monitor.GetVisualDescendants().OfType<TextBlock>().Any(t =>
            t.Text == Loc.F("monitor.sample", 1d.ToString("0.0"), DspMonitor.Percent(63), 2)),
            "Graph inspection reveals an individual dropout sample");
        Click(Find(Loc.T("monitor.resume")));
        Click(Find(Loc.T("monitor.advanced")));
        check(monitor.GetVisualDescendants().OfType<DspAdvanced>().Single().IsEffectivelyVisible, "Advanced switches to CPU and worker data");
        Capture(monitor, "advanced");
        if (Environment.GetEnvironmentVariable("NOTA_WORKSPACE_SHOTS") != null)
        {
            foreach (string theme in new[] { "studio-light", "ember-graphite", "ember-paper", "studio-dark" })
            {
                NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
                Click(Find(Loc.T("monitor.overview")));
                Capture(monitor, "overview-" + theme);
                Click(Find(Loc.T("monitor.advanced")));
                Capture(monitor, "advanced-" + theme);
            }
        }
        monitor.Close();
    }
}
