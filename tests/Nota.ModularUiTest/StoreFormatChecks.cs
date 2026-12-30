// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Application.Localization;

// Settings → Downloads → Plug-ins (specs/161) over a store with no network: every row names its
// format, and the kind and format filters narrow the list and each other's counts.
internal static class StoreFormatChecks
{
    internal static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        var store = new FakeStore();
        var window = new PreferencesWindow(App.Services.GetRequiredService<ISettingsService>());
        FieldInfo Field(string name) => typeof(PreferencesWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        // The window asks the real registry as soon as it is made: let that end, then start over on the fake.
        for (var until = DateTime.UtcNow.AddSeconds(60); Field("_storeLoad").GetValue(window) is Task { IsCompleted: false } && DateTime.UtcNow < until; Thread.Sleep(20)) pump();
        Field("_store").SetValue(window, store);
        Field("_storeLoad").SetValue(window, null);
        Field("_storePlugins").SetValue(window, null);
        Field("_storeMessage").SetValue(window, null);
        window.Show();
        window.ShowPage("Downloads");
        for (int i = 0; i < 8; i++) pump();

        string instrument = Loc.T("common.instrument"), effect = Loc.T("preferences.store.effect");
        var texts = Texts(window);
        check(texts.Contains($"{instrument} · VST3") && texts.Contains($"{instrument} · CLAP") && texts.Contains($"{effect} · LV2") && texts.Contains($"{effect} · VST2"),
            "SF1 Every row names its format beside its kind");
        check(Segment(window, Loc.T("preferences.store.all_formats")) == (true, "4") && Segment(window, "CLAP") == (false, "1") && Segment(window, Loc.T("common.instruments")) == (false, "2"),
            "SF2 Both filter rows count what they would show");
        check(texts.Contains(Loc.F("preferences.installed_to", store.PluginsRootDir)), "SF3 With every format shown, the common plug-in folder is named");
        Shot(window, shots, "store-all");

        Click(window, "CLAP", pump);
        texts = Texts(window);
        check(texts.Contains("Clap Synth") && !texts.Contains("Vst Synth") && Segment(window, "CLAP").Picked && Segment(window, Loc.T("preferences.store.effects")) == (false, "0"),
            "SF4 A picked format narrows the list and the kinds' counts");
        check(texts.Contains(Loc.F("preferences.installed_to", store.PluginsDirFor("CLAP"))), "SF4 …and names that format's folder");
        Shot(window, shots, "store-clap");

        Click(window, Loc.T("preferences.store.effects"), pump);
        check(Texts(window).Contains(Loc.T("preferences.nothing_matches")) && Segment(window, "CLAP") == (true, "0") && Segment(window, "LV2") == (false, "1"),
            "SF5 A kind on top of it narrows further, and an empty result says so");
        Click(window, "LV2", pump);
        texts = Texts(window);
        check(texts.Contains("Lv Reverb") && !texts.Contains("Clap Synth"), "SF6 Another format replaces the picked one");
        window.Close(); pump();
    }

    private static ToggleButton Button(Window window, string label) => window.GetVisualDescendants().OfType<ToggleButton>()
        .First(b => b.IsEffectivelyVisible && b.Content is StackPanel { Children: [TextBlock { Text: { } t }, TextBlock] } && t == label);

    private static (bool Picked, string Count) Segment(Window window, string label)
    {
        var b = Button(window, label);
        return (b.IsChecked == true, ((TextBlock)((StackPanel)b.Content!).Children[1]).Text ?? "");
    }

    private static void Click(Window window, string label, Action pump)
    {
        Button(window, label).RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        for (int i = 0; i < 6; i++) pump();
    }

    private static HashSet<string> Texts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is not null).Select(t => t.Text!).ToHashSet();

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

    private sealed class FakeStore : IPluginStore
    {
        private static StorePlugin Make(string id, string name, string kind, string format, params string[] platforms) =>
            new(id, name, "Test Audio", "An open-source plug-in for the check.", kind, "MIT", "https://example.org/" + id, null, [], [name], "1.0.0",
                new("test", "https://example.org/" + id + ".zip", new string('a', 64), 2_400_000, "zip", null, [name])) { Format = format, Platforms = platforms };

        private readonly StorePlugin[] _list =
        [
            Make("vst-synth", "Vst Synth", "instrument", "VST3", "macos-universal", "windows-x64", "linux-x64"),
            Make("clap-synth", "Clap Synth", "instrument", "CLAP", "windows-x64", "linux-x64"),
            Make("lv-reverb", "Lv Reverb", "effect", "LV2", "macos-universal", "linux-x64"),
            Make("old-delay", "Old Delay", "effect", "VST2", "macos-universal", "windows-x64", "linux-x64"),
        ];

        public string PluginsRootDir => "plugins";
        public string PluginsDir => Path.Combine(PluginsRootDir, "VST3");
        public string? PluginsDirFor(string format) => Path.Combine(PluginsRootDir, format);
        public Task<IReadOnlyList<StorePlugin>> FetchAsync(bool refresh = false, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<StorePlugin>>(_list);
        public IReadOnlyList<InstalledStorePlugin> Installed { get; } =
            [new("vst-synth", "1.0.0", "test", new string('a', 64), ["Vst Synth.vst3"], DateTimeOffset.UnixEpoch)];
        public Task InstallAsync(StorePlugin plugin, IProgress<StoreProgress>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public void Uninstall(string id) { }
        public StorePlugin? FindProvider(string pluginIdentifier) => null;
    }
}
