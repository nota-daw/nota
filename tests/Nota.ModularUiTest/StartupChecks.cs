// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// S1–S2 (#1247, 014): startup and shutdown ownership. S1: every disposable service the app
// built is the container's, once, and quitting releases them. S2: dismissing an update leaves
// the window and its project open.

using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application.Localization;
using Nota.Application;
using Nota.Presentation;

internal static class StartupChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    internal static void Run(Action<bool, string> check, Action pump)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        // No launch check against GitHub: S2 sets the offers itself.
        App.Services.GetRequiredService<ISettingsService>().Current.CheckForUpdates = false;
        var window = new MainWindow { DataContext = vm };
        int closing = 0;
        window.Closing += (_, _) => closing++;
        window.Show();
        pump();

        CheckAbout(window, check, pump);

        // ---- S1: one owner for each disposable service
        var tracked = Tracked();
        // The container's own scope is listed as a service (IServiceProvider) and isn't one of the app's.
        var built = WindowBindingChecks.Singletons().OfType<IDisposable>().Where(d => d.GetType().Assembly != App.Services.GetType().Assembly)
            .Distinct(ReferenceEqualityComparer.Instance).ToList();
        var untracked = built.Where(d => !tracked.Contains(d, ReferenceEqualityComparer.Instance)).Select(d => d.GetType().Name).ToList();
        int twice = tracked.Count - tracked.Distinct(ReferenceEqualityComparer.Instance).Count();
        check(untracked.Count == 0 && twice == 0 && built.Count > 0,
            $"S1 Every disposable service the app built is the container's, once ({built.Count} built, "
            + $"{string.Join(", ", built.Select(d => d.GetType().Name).Order(StringComparer.Ordinal))}"
            + (untracked.Count > 0 ? $"; not tracked: {string.Join(", ", untracked)}" : "") + (twice > 0 ? $"; {twice} tracked twice" : "") + ")");

        // ---- S2: dismissing an update leaves the window and project open
        var updates = AppUpdates.Shared;
        var updater = App.Services.GetRequiredService<IAppUpdater>();
        int tracks = engine.Tracks.Count;
        var cross = Field<Button>(window, "_upClose");
        void Offer(AppUpdates.Stage stage)
        {
            Set(updates, "Release", new AppRelease("99.0.0", "https://example.invalid/release", null));
            Set(updates, "State", stage);
            Set(updates, "Dismissed", false);
            window.GetType().GetMethod("UpdateUpdateIndicator", Flags)!.Invoke(window, null);
            pump();
        }
        bool Intact() => window.IsVisible && closing == 0 && engine.Tracks.Count == tracks && !updater.RelaunchAfterInstall;
        var outcomes = new List<string>();
        bool ok = true;
        foreach (var stage in new[] { AppUpdates.Stage.Available, AppUpdates.Stage.Ready, AppUpdates.Stage.Failed })
        {
            Offer(stage);
            bool shown = Field<StackPanel>(window, "_upPanel").IsVisible;
            cross.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pump();
            bool fromCross = shown && updates.Dismissed && Intact();
            Offer(stage);
            var menu = (ContextMenu)window.GetType().GetMethod("UpdateMenu", Flags)!.Invoke(window, null)!;
            var notNow = menu.Items.OfType<MenuItem>().First(i => Equals(i.Header, Loc.T("main.not_now")));
            notNow.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            pump();
            bool fromMenu = updates.Dismissed && Intact();
            ok &= fromCross && fromMenu;
            outcomes.Add($"{stage}: cross {(fromCross ? "open" : $"shown {shown}, dismissed {updates.Dismissed}, intact {Intact()}")}, not now {(fromMenu ? "open" : "changed")}");
        }
        check(ok, $"S2 Dismissing an update leaves the window and project open ({string.Join("; ", outcomes)})");
        Set(updates, "State", AppUpdates.Stage.None);
        Set(updates, "Release", null);
        Set(updates, "Dismissed", false);

        window.Close();
        pump();

        // ---- S1: quitting releases every service once, the engine last. Last here: nothing
        // can resolve a service after it.
        // Found by name: this test project doesn't reference the scripting assembly.
        var scripting = WindowBindingChecks.Singletons().First(o => o.GetType().Name == "ScriptingService");
        var index = App.Services.GetRequiredService<ISampleIndex>();
        string file = Field<string>(index, "_file");
        File.Delete(file);
        Set(index, "_loaded", true);
        Set(index, "_dirty", true);   // an analysis that landed since the index last saved
        // A scan thread's save still writing as the app quits: it holds the save until released,
        // and the quit's last save must not finish before that.
        var saving = Field<object>(index, "_saving");
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int releasedFlag = 0;
        var writer = new Thread(() => { lock (saving) { held.Set(); release.Wait(); } }) { IsBackground = true };
        writer.Start();
        held.Wait();
        var releaser = new Thread(() => { Thread.Sleep(500); Volatile.Write(ref releasedFlag, 1); release.Set(); }) { IsBackground = true };
        releaser.Start();
        App.Shutdown(App.Services, engine, null);
        bool waited = Volatile.Read(ref releasedFlag) == 1;
        bool released;
        try { App.Services.GetService(typeof(ISettingsService)); released = false; }
        catch (ObjectDisposedException) { released = true; }
        var queue = Field<System.Collections.Concurrent.BlockingCollection<Action>>(scripting.GetType().GetProperty("Host")!.GetValue(scripting)!, "_queue");
        check(released && engine.IsDisposed && queue.IsAddingCompleted && File.Exists(file) && waited,
            $"S1 Quitting releases the services: container {(released ? "released" : "kept")}, engine {(engine.IsDisposed ? "disposed" : "kept")}, "
            + $"scripts {(queue.IsAddingCompleted ? "stopped" : "running")}, sample index {(File.Exists(file) ? "saved" : "unsaved")} {(waited ? "after" : "without waiting for")} a save already running");
    }

    private static void CheckAbout(MainWindow owner, Action<bool, string> check, Action pump)
    {
        var help = NativeMenu.GetMenu(owner)!.Items.OfType<NativeMenuItem>()
            .Select(item => item.Menu)
            .Single(menu => menu is not null && Commands.IdsIn(menu).Contains("help.docs"))!;
        var appMenu = NativeMenu.GetMenu(Avalonia.Application.Current!);
        bool mac = OperatingSystem.IsMacOS();
        check(Commands.IdsIn(help).Count(id => id == "help.about") == (mac ? 0 : 1)
            && help.Items.LastOrDefault() is NativeMenuItem
            && (!mac || (appMenu is not null && Commands.IdsIn(appMenu).Count(id => id == "help.about") == 1)),
            "About: macOS uses the Nota menu, Windows and Linux use Help");
        check(Nota.App.Input.Keys.Bindings.Get("help.about") is { IsMenuCommand: true },
            "About: user shortcut remains a menu shortcut");

        var original = NotaThemeService.Choice;
        owner.ShowAbout();
        pump();
        var about = owner.OwnedWindows.OfType<AboutWindow>().Single();
        IEnumerable<string?> Labels() => about.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text);
        Button? Find(string key) => about.GetVisualDescendants().OfType<Button>().FirstOrDefault(b =>
            b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Loc.T(key)));
        void Click(string key)
        {
            Find(key)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pump();
        }
        void Capture(string name, Window? target = null)
        {
            if (Environment.GetEnvironmentVariable("NOTA_ABOUT_SHOTS") is not { Length: > 0 } dir) return;
            Directory.CreateDirectory(dir);
            using var image = (target ?? about).CaptureRenderedFrame()!;
            image.Save(Path.Combine(dir, name + ".png"), new PngBitmapEncoderOptions());
        }

        string engine = App.Services.GetRequiredService<EngineBuildInfo>().Version;
        check(Labels().Contains(AppInfo.Version) && Labels().Contains(engine), "About: both build numbers");
        check(Labels().Contains(Loc.T("about.2026_nota_daw_team_and_contributors"))
            && !Labels().Any(t => t?.Contains("Desktop DAW") == true), "About: team copyright and no tagline");
        using var resource = typeof(AboutWindow).Assembly.GetManifestResourceStream("Nota.Contributors.txt");
        using var reader = new StreamReader(resource!);
        var names = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var theme in new[] { "studio-dark", "studio-light" })
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
            pump();
            Capture(theme);
            check((Find("about.contributors") != null) == (names.Length > 0), "About: only offer available credits");
            if (names.Length > 0)
            {
                Click("about.contributors");
                check(names.All(Labels().Contains) && names.All(n => !n.Contains('@')), "About: embedded names without addresses");
                Capture(theme + "-people");
            }
            Click("about.third_party");
            string notice = Loc.T("about.attribution");
            check(Labels().Contains(notice) && !Labels().Intersect(names).Any(), "About: notices replace contributors");
            var table = about.GetVisualDescendants().OfType<AboutLibraries>().Single();
            var scroll = table.GetVisualDescendants().OfType<ScrollViewer>().Single();
            string[] headings = ["about.desktop", "about.audio_engine", "about.remote", "about.optional_models", "about.build_and_test"];
            check(headings.Select(Loc.T).All(Labels().Contains) && !table.GetVisualDescendants().OfType<TextBox>().Any(),
                "About: five library sections without search");
            var rows = scroll.GetVisualDescendants().OfType<Grid>()
                .Select(g => g.Children.OfType<TextBlock>().Select(t => t.Text).ToArray())
                .Where(cells => cells.Length == 2).ToArray();
            bool Pair(string name, string license) => rows.Any(c => c[0] == name && c[1] == license);
            check(rows.Select(c => c[0]).Distinct().Count() == rows.Length
                && rows.All(c => c.All(s => !string.IsNullOrWhiteSpace(s)))
                && Pair("Avalonia", "MIT") && !Labels().Contains("Avalonia.Wayland")
                && Pair("ANGLE", "BSD-3-Clause"), "About: one row per family with separate license exceptions");
            check(Pair("JUCE", "AGPL-3.0") && Pair("miniaudio", "Unlicense or MIT-0")
                && Pair("Svelte", "MIT") && Pair("basic-pitch", "Apache-2.0") && Pair("Roslyn", "MIT")
                && Pair("AvaloniaUI.DiagnosticsSupport", Loc.T("about.unspecified")),
                "About: library and license pairs across all sections");
            Capture(theme + "-notices");
            var size = about.ClientSize;
            scroll.Offset = new Avalonia.Vector(0, scroll.Extent.Height);
            pump();
            check(scroll.Offset.Y > 0 && scroll.Offset.Y + scroll.Viewport.Height >= scroll.Extent.Height - 1
                && about.ClientSize == size && Labels().Contains(Loc.T("about.license"))
                && Labels().Contains(notice), "About: scroll to the last license inside the window");
            Capture(theme + "-notices-end");
            scroll.Offset = default;
            Click("about.third_party");
            check(!Labels().Contains(notice), "About: notices collapse");
        }
        Click("about.copy_versions");
        check(about.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult() == Loc.F("about.version_pair", AppInfo.Version, engine),
            "About: copy both versions");
        about.Close();
        NotaThemeService.Set(original);

        var welcome = new WelcomeWindow([], () => { }, () => { }, _ => { }, () => { }, () => { }, true, _ => { });
        welcome.Show(owner);
        pump();
        string versions = Loc.F("welcome.version_engine", AppInfo.Version, engine);
        check(welcome.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == versions)
            && !versions.Contains("Desktop DAW"), "About: the start screen shows just the version pair");
        Capture("start-screen", welcome);
        welcome.Close();
    }

    /// <summary>The disposables the app's container will release: its root scope's list.</summary>
    private static List<object> Tracked()
    {
        var root = App.Services.GetType().GetProperty("Root", Flags)?.GetValue(App.Services)
            ?? throw new InvalidOperationException("The service provider's root scope is not readable");
        var list = root.GetType().GetProperty("Disposables", Flags)?.GetValue(root)
            ?? root.GetType().GetField("_disposables", Flags)?.GetValue(root);
        return list is System.Collections.IEnumerable items ? items.Cast<object>().ToList() : new List<object>();
    }

    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Flags)!.GetValue(owner)!;

    private static void Set(object owner, string member, object? value)
    {
        if (owner.GetType().GetProperty(member, Flags) is { } property) property.SetValue(owner, value);
        else owner.GetType().GetField(member, Flags)!.SetValue(owner, value);
    }
}
