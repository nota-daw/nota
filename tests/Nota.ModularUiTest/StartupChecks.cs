// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// S1–S2 (#1247, 014): startup and shutdown ownership. S1: every disposable service the app
// built is the container's, once, and quitting releases them. S2: dismissing an update leaves
// the window and its project open.

using System.Reflection;
using Avalonia.Controls;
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
