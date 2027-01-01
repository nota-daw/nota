// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Specs/165: the sidechain source on the S plug-in card (#551), the format switches in
// Preferences → Plug-ins (#306) and the sample nudge in the Arrangement (#339).

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using ToggleSwitch = Nota.UI.ToggleSwitch;

internal static class PluginControlChecks
{
    private const int Compressor = 1, Utility = 4;

    internal static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        SmallCard(check, pump, shots);
        Formats(check, pump, shots);
        Nudge(check, pump);
        Shortcuts(check, pump, shots);
    }

    // The card reads its device through the chain, so a built-in with a sidechain stands in for a plug-in.
    private static void SmallCard(Action<bool, string> check, Action pump, string? shots)
    {
        using var engine = new Engine();
        var drums = engine.Tracks.AddInstrument(InstrumentKind.DrumRack);
        var track = engine.Tracks.AddInstrument();
        int keyed = track.Devices.AddAudioEffectIndex(Compressor), plain = track.Devices.AddAudioEffectIndex(Utility);
        var info = new PluginInfo("Comp One", "Acme Audio", "VST3", false);
        SidechainKey? Key() => track.Devices.GetAudioEffectSidechainKey(keyed);
        int Source() => Key()?.SourceTrackId ?? -1;

        using (var stage = new CardStage(engine, track, pump, ctx => new Border { Width = PluginCard.MiniWidth, Child = PluginCard.Build(ctx, plain, info, new()) }))
            check(!stage.Body.GetVisualDescendants().OfType<ComboBox>().Any(), "PC1 No Sidechain field on a plug-in without a sidechain input");

        using var card = new CardStage(engine, track, pump, ctx => new Border { Width = PluginCard.MiniWidth, Child = PluginCard.Build(ctx, keyed, info, new()) });
        var combo = card.Find<ComboBox>();
        check(combo.SelectedIndex == 0 && combo.ItemCount >= 2 && Source() <= 0, $"PC2 The S card lists None and the other tracks ({combo.ItemCount} rows)");
        check(combo.Bounds.Width >= 140 && combo.Bounds.Height <= 20, $"PC2 …in one compact field ({combo.Bounds.Size})");
        Shot(card.Window, shots, "card-none");
        engine.History.Clear();
        combo.SelectedIndex = 1;
        pump();
        check(Source() == drums.Id, "PC3 A pick keys the plug-in at once");
        card.Tick();
        Shot(card.Window, shots, "card-picked");
        check(engine.History.Undo() && Source() <= 0 && !engine.History.CanUndo, "PC3 …as one undo step");
        card.Tick();
        check(card.Find<ComboBox>().SelectedIndex == 0, "PC4 The field follows undo");
        track.Devices.SetAudioEffectSidechainKey(keyed, drums.Id, SidechainKey.WholeTrack);
        card.Tick();
        check(card.Find<ComboBox>().SelectedIndex == 1, "PC4 …and a source set elsewhere");
        combo = card.Find<ComboBox>();
        combo.IsDropDownOpen = true;
        pump();
        Shot(card.Window, shots, "card-open");
        combo.IsDropDownOpen = false;
        pump();
    }

    private static void Formats(Action<bool, string> check, Action pump, string? shots)
    {
        var folder = Directory.CreateTempSubdirectory("nota-plugin-formats-");
        var real = App.Services;
        try
        {
            var settings = new Nota.Infrastructure.SettingsService(Path.Combine(folder.FullName, "settings.json"));
            var catalog = new Catalog();
            var plugins = new PluginAvailability(catalog, settings);
            SetServices(new Overlay(real, new() { [typeof(IPluginCatalog)] = catalog, [typeof(PluginAvailability)] = plugins, [typeof(ISettingsService)] = settings }));
            plugins.SetEnabled("old", false);
            var window = new PreferencesWindow(settings);
            CardStage.ShowWithoutTips(window);
            window.ShowPage("Plug-ins");
            for (int i = 0; i < 8; i++) pump();

            ToggleSwitch Use(string format) => window.GetVisualDescendants().OfType<ToggleSwitch>()
                .First(s => AutomationProperties.GetName(s) == Loc.F("preferences.plugins.use_format", format));
            CheckBox Box(string name, string format) => window.GetVisualDescendants().OfType<CheckBox>()
                .First(c => AutomationProperties.GetName(c) == Loc.F("preferences.plugins.enable_plugin", name, format));
            bool Says(string text) => window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == text);

            check(Use("VST3").IsOn && Use("VST2").IsOn && plugins.FormatsToScan() is null, "PF1 Every format starts on and is scanned");
            Shot(window, shots, "formats-on");
            Use("VST2").Toggle();
            for (int i = 0; i < 6; i++) pump();
            check(!Use("VST2").IsOn && Says(Loc.T("preferences.plugins.format_off")) && plugins.Entries().All(e => e.Format != "VST2"),
                "PF2 The switch takes the format's plug-ins off every list");
            check(!Box("Comp One", "VST2").IsEnabled && Box("Comp One", "VST2").IsChecked == true && Box("Comp One", "VST3").IsEnabled,
                "PF2 …and greys their rows without changing their own choice");
            check(plugins.FormatsToScan() is { } scan && !scan.Contains("VST2") && scan.Contains("VST3"), "PF3 A rescan leaves the format out");
            Shot(window, shots, "formats-off");
            Use("VST2").Toggle();
            for (int i = 0; i < 6; i++) pump();
            check(Use("VST2").IsOn && plugins.Entries().Count(e => e.Format == "VST2") == 1 && Box("Old Tape", "VST2") is { IsEnabled: true, IsChecked: false },
                "PF4 Turned on again, each plug-in has its own choice back");
            window.Close(); pump();
        }
        finally
        {
            SetServices(real);
            folder.Delete(recursive: true);
        }
    }

    private static void Nudge(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var one = engine.Tracks.AddInstrument();
        var two = engine.Tracks.AddInstrument();
        one.Clips.AddMidi(4, 4);
        two.Clips.AddMidi(6, 4);
        engine.History.Clear();
        var view = new ArrangementView(engine);
        var host = new Window { Width = 900, Height = 500, Content = view };
        host.Show();
        view.Refresh();
        pump();
        double At(Track t) => t.Clips.TryGetSnapshot(0, out var c) ? c.StartBeat : -1;
        double Samples(double from, double to) => (engine.Transport.BeatToSeconds(to) - engine.Transport.BeatToSeconds(from)) * (engine.Audio.SampleRate > 0 ? engine.Audio.SampleRate : 44100);

        check(!view.NudgeSelectedClips(1, fine: true, samples: 1), "PN1 With nothing selected the key is not taken");
        view.SetSelection([(one.Id, 0), (two.Id, 0)]);
        check(view.NudgeSelectedClips(1, fine: true, samples: 10) && Math.Abs(Samples(4, At(one)) - 10) < 1e-3 && Math.Abs(At(two) - At(one) - 2) < 1e-9,
            $"PN2 Ten samples right, both clips together ({Samples(4, At(one)):F4})");
        check(view.NudgeSelectedClips(-1, fine: true, samples: 1) && Math.Abs(Samples(4, At(one)) - 9) < 1e-3, "PN2 …then one back");
        check(engine.History.Undo() && engine.History.Undo() && At(one) == 4 && At(two) == 6 && !engine.History.CanUndo, "PN3 Each press is one undo step");
        host.Close(); pump();
    }

    private static void Shortcuts(Action<bool, string> check, Action pump, string? shots)
    {
        var window = new PreferencesWindow(App.Services.GetRequiredService<ISettingsService>());
        window.Show();
        window.ShowPage("Shortcuts");
        for (int i = 0; i < 8; i++) pump();
        var row = window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Text == Loc.T("keys.arr_nudge_10_samples_left"));
        check(row is not null, "PN4 Shortcuts lists the sample nudges");
        window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Text == Loc.T("keys.arr_move_to_track_down"))?.BringIntoView();
        for (int i = 0; i < 4; i++) pump();
        Shot(window, shots, "shortcuts");
        window.Close(); pump();
    }

    private static void Shot(Window window, string? folder, string name)
    {
        if (folder is null) return;
        Directory.CreateDirectory(folder);
        foreach (var theme in new[] { "studio-light", "studio-dark" })
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
            for (int i = 0; i < 4; i++) Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame()!;
            frame.Save(Path.Combine(folder, $"{name}-{theme}.png"), new PngBitmapEncoderOptions());
        }
    }

    private static void SetServices(IServiceProvider services) => typeof(App).GetProperty(nameof(App.Services))!.SetValue(null, services);

    private sealed class Overlay(IServiceProvider inner, Dictionary<Type, object> own) : IServiceProvider
    {
        public object? GetService(Type type) => own.GetValueOrDefault(type) ?? inner.GetService(type);
    }

    private sealed class Catalog : IPluginCatalog
    {
        private readonly PluginEntry[] _all =
        [
            new(0, "comp3", "Comp One", "VST3", "Acme Audio", "", false), new(1, "comp2", "Comp One", "VST2", "Acme Audio", "", false),
            new(2, "pad", "Glass Pad", "CLAP", "North Labs", "", true), new(3, "old", "Old Tape", "VST2", "Reel Works", "", false),
            new(4, "room", "Room Kit", "LV2", "Open Audio", "", true), new(5, "wide", "Wide EQ", "VST3", "Acme Audio", "", false),
        ];
        public int Count => _all.Length;
        public string? Id(int index) => Entry(index)?.Id;
        public int IndexOfId(string identifier) => Array.FindIndex(_all, e => e.Id == identifier);
        public PluginEntry? Entry(int index) => index >= 0 && index < _all.Length ? _all[index] : null;
        public IReadOnlyList<PluginFormat> Formats { get; } = [new("VST3", "VST3", true), new("CLAP", "CLAP", true), new("LV2", "LV2", true), new("VST2", "VST2", true)];
    }
}
