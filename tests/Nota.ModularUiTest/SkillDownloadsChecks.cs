// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Application.Localization;

// Settings → Downloads → Skills and the prompt before an agent's downloads (specs/143 part C), over a
// store with no network: a downloaded skill the registry dropped stays removable, also when the list
// can't be read, and the prompt names stores, kinds and sources in the app's language.
// A folder after --skill-downloads saves both as PNG.
internal static class SkillDownloadsChecks
{
    internal static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        var store = new FakeStore();
        SkillsPage.Use(() => store, (id, _) => id == "deep-house");
        var window = Open(pump);
        var texts = Texts(window);
        check(texts.Contains("Deep House") && texts.Contains("New Genre") && texts.Contains("Old Synth") && texts.Contains(Loc.T("preferences.skills.kind_plugin")),
            "SD1 A downloaded skill the registry no longer lists is still shown");
        check(Labels(window).Contains(Loc.T("preferences.install")) && Labels(window).Contains(Loc.T("preferences.remove")),
            "SD1 …with Remove, next to Install on the listed one");
        check(texts.Contains(Loc.T("preferences.skills.built_in")), "SD1 …and a skill Nota brings itself says so instead of Install");
        Shot(window, shots, "skills-page.png");
        window.Close(); pump();

        store.Offline = true;
        window = Open(pump);
        texts = Texts(window);
        check(texts.Contains("Old Synth") && texts.Contains("offline") && !texts.Contains("Deep House"),
            "SD2 Without the registry's list the downloaded skills are shown with the reason");
        window.Close(); pump();

        InstallItem[] items =
        [
            new("deep-house", "Deep House", "genre", 5_400, "CC-BY-4.0", "Nota skill registry", "install", "skills"),
            new("free-synth", "Free Synth", "instrument", 48_000_000, "GPL-3.0-only", "example/free-synth", "update", "plugins"),
            new("drum-kit", "Drum Kit", "one-shots", 12_000_000, "CC0-1.0", "example.org", "install", "packs"),
        ];
        var prompt = new InstallApprovalWindow(items) { WindowStartupLocation = WindowStartupLocation.Manual };
        prompt.Show();
        for (int i = 0; i < 4; i++) pump();
        var lines = Texts(prompt);
        check(lines.Any(t => t.StartsWith(Loc.T("install_approval.store_skill")) && t.Contains(Loc.T("preferences.skills.kind_genre")) && t.EndsWith(Loc.T("install_approval.source_skills")))
            && lines.Any(t => t.StartsWith(Loc.T("install_approval.store_plugin")) && t.Contains(Loc.T("common.instrument")) && t.EndsWith("example/free-synth"))
            && lines.Any(t => t.StartsWith(Loc.T("install_approval.store_pack")) && t.Contains(Loc.T("preferences.samples.one_shots"))),
            "SD3 The prompt names store, kind and source with the app's own labels");
        Shot(prompt, shots, "install-approval.png");
        prompt.Close(); pump();
    }

    private static PreferencesWindow Open(Action pump)
    {
        var window = new PreferencesWindow(App.Services.GetRequiredService<ISettingsService>());
        // Straight to Skills: the page's first side would ask the plug-in registry over the network.
        typeof(PreferencesWindow).GetField("_downloadSource", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, 4);
        window.Show();
        window.ShowPage("Downloads");
        for (int i = 0; i < 6; i++) pump();
        return window;
    }

    private static HashSet<string> Texts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is not null).Select(t => t.Text!).ToHashSet();

    private static HashSet<string> Labels(Window window) =>
        [.. Texts(window), .. window.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string ?? "")];

    private static void Shot(Window window, string? folder, string name)
    {
        if (folder is null) return;
        Directory.CreateDirectory(folder);
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame()!;
        frame.Save(Path.Combine(folder, name), new PngBitmapEncoderOptions());
    }

    private sealed class FakeStore : ISkillStore
    {
        public bool Offline;
        public string SkillsDir => "skills";
        public IReadOnlyList<InstalledSkill> Installed { get; } =
            [new("old-synth", "1.0.0", new string('a', 64), DateTimeOffset.UnixEpoch, "Old Synth", "plugin", "How Old Synth's controls work together.", "CC-BY-4.0", 4_200)];

        public Task<SkillRegistryListing> FetchAsync(bool refresh = false, CancellationToken ct = default) => Offline
            ? Task.FromException<SkillRegistryListing>(new SkillStoreException("offline"))
            : Task.FromResult(new SkillRegistryListing([new RegistrySkill("deep-house", "genre", "1.0.0", "Deep House",
                "Tempo, groove, chords and arrangement for deep house.", ["house"], default(JsonElement), [], [], "CC-BY-4.0", "Nota", "", 5_400, new string('b', 64)),
                new RegistrySkill("new-genre", "genre", "1.0.0", "New Genre", "A genre this Nota does not bring yet.", [], default(JsonElement), [], [], "CC-BY-4.0", "Nota", "", 3_100, new string('c', 64))],
                false, DateTimeOffset.UnixEpoch));

        public Task InstallAsync(RegistrySkill skill, IProgress<StoreProgress>? progress = null, CancellationToken ct = default) => Task.CompletedTask;
        public void Remove(string id) { }
        public event Action? Changed { add { } remove { } }
    }
}
