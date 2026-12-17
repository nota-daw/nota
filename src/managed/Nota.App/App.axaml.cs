// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Samples;
using Nota.Application.Tools;
using Nota.Engine;
using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Generation;
using Nota.Application.Localization;
using Nota.Infrastructure;
using Nota.Presentation;
using EnginePluginHost = Nota.Engine.PluginHost;

namespace Nota.App;

public partial class App : Avalonia.Application
{
    /// <summary>App-wide service container (M4.1-A).</summary>
    public static IServiceProvider Services { get; private set; } = default!;

    public override void Initialize()
    {
        // Numbers read the same on every OS locale: a point, and U+2212 for the minus.
        NotaNum.Install();
        // One typeface with tabular figures, so digits keep their width everywhere.
        NotaFonts.InstallTabular();
        ValueGrab.IsCancel = e => Input.Keys.Is(e, "edit.cancel");   // a held value goes back on the user's own key
        ControlMark.Painter = AutomationMarker.Draw;   // the library's controls wear the automation dot
        UiText.Lookup = Nota.Application.Localization.Loc.ForLibrary;   // and speak the app's language
        NotaTextSize.Install();
        // A skin's typeface and corner radii (spec 087), by the same kind of coercion.
        NotaSkin.Install();
        // Rounded, bordered, clipping Borders clip their child to the inner edge.
        BorderInnerClip.Install();
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var services = new ServiceCollection();
        Nota.Engine.Engine? engine = null;
        // The desktop owns the engine. Resolve it lazily to preserve the splash startup path.
        // Tell native code where its data lives first, so it never has to guess:
        // audio.json / midi.json and the plugin catalog land next to C# settings.
        Nota.Engine.Engine.SetDataDirectory(NotaPaths.DataDir);
        services.AddSingleton(_ => engine ??= new Nota.Engine.Engine());
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().Tracks);
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().Transport);
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().Recorder);
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().Mixer);
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().Diagnostics);
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().Preview);
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().Gamepads);
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().Midi);
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().History);
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().Session);
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().Samples);
        services.AddSingleton(sp => new SampleProvenance(sp.GetRequiredService<Nota.Engine.Engine>().Tracks));
        services.AddSingleton(new EngineBuildInfo(Nota.Engine.Engine.Version));
        // Application ports → Infrastructure implementations.
        services.AddSingleton<ILogSink, LogSink>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IPluginCatalog, PluginCatalog>();
        services.AddSingleton<PluginAvailability>();
        services.AddSingleton<IPluginStore, PluginStore>();
        services.AddSingleton<ISampleStore, SampleStore>();
        services.AddSingleton<IThemeRegistry, ThemeRegistry>();
        services.AddSingleton<ISampleAnalyzer, SampleAnalyzer>();
        services.AddSingleton<ISampleIndex, SampleLibraryIndex>();
        services.AddSingleton<IModelStore>(_ => new ModelStore());
        // The Assistant's model server connection (specs/124): Ollama / OpenAI-compatible clients, keys in the OS store.
        services.AddSingleton(sp => new Nota.Application.Assistant.Model.ModelConnection(
            sp.GetRequiredService<ISettingsService>(),
            (kind, address, key) => Nota.Infrastructure.Ai.ModelServers.ModelServers.Create(kind, address, key),
            new Nota.Infrastructure.Ai.ModelServers.SecretStoreKeys()));
        // Its chats, per project, outside the project file (specs/124 FR-025).
        services.AddSingleton<Nota.Application.Assistant.Model.IChatStore>(_ => new ChatStore());
        services.AddSingleton(_ => NotaLanguages.Installed);
        services.AddSingleton<LanguageCatalog>();
        services.AddSingleton<IAppUpdater>(_ => new AppUpdater(AppInfo.Version));
        services.AddSingleton<IClipAi, ClipAi>();
        // Generate audio (specs/152): the models, the choice between them, and the clips made.
        services.AddSingleton<IAudioGenerator>(sp => new Nota.Infrastructure.Generation.AudioGenerator(
            sp.GetRequiredService<IModelStore>(), sp.GetRequiredService<ISettingsService>(), sp.GetRequiredService<ILogSink>()));
        services.AddSingleton<GeneratorChoice>();
        services.AddSingleton<GeneratedClips>();
        services.AddSingleton<IAuditionCopies, Nota.Infrastructure.Generation.AuditionCopies>();
        services.AddSingleton(_ => new PromptIdeas(Nota.Mcp.Skills.SkillLibrary.Shared.List("genre")
            .Select(s => (s.Id, s.Title, s.Tags))));
        services.AddSingleton<GenerateServices>();
        services.AddSingleton<IPresetLibrary, PresetLibrary>();
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().Audio);
        services.AddSingleton(sp => new ProjectReset(sp.GetRequiredService<Nota.Engine.Engine>().Reset));
        services.AddSingleton<ProjectStore>();
        services.AddSingleton<IProjectStore>(sp => sp.GetRequiredService<ProjectStore>());
        services.AddSingleton<IProjectHistory>(_ => new ProjectHistory(AppInfo.Version));
        services.AddSingleton<IPresetStore, PresetStore>();
        services.AddSingleton<Nota.Application.Presets.UserPresets>();
        // Built-in device skills plus those installed under <data>/skills (specs/143 part B).
        Nota.Mcp.Skills.SkillLibrary.UseInstalledFolder(NotaPaths.SubDir("skills"));
        // Skills from the registry, and the prompt that asks before an agent downloads anything (specs/143 part C).
        services.AddSingleton<ISkillStore, SkillStore>();
        services.AddSingleton<IInstallApproval>(_ => new QueuedInstallApproval(new InstallApprovalPrompt()));
        services.AddSingleton<IPluginRescan, StoreFolderRescan>();
        services.AddSingleton<Nota.Application.Articulations.IArticulationLibrary>(_ => new Nota.Infrastructure.Articulations.ArticulationLibraryStore());   // specs/085
        services.AddSingleton<IFactoryPresets, FactoryPresetCatalog>();
        services.AddSingleton<IPresetAudition, PresetAudition>();
        services.AddSingleton<IDrumKits, DrumKitService>();
        services.AddSingleton<IMosaicPacks, Nota.Infrastructure.Mosaic.MosaicPackLibrary>();
        services.AddSingleton<ISoundFontLibrary, Nota.Infrastructure.SoundFonts.SoundFontLibrary>();   // specs/134
        services.AddSingleton<IBrowserLibrary, BrowserLibraryService>();
        services.AddSingleton<Nota.Application.Midi.MidiRouteResolver>();   // specs/115
        services.AddSingleton<GamepadNotifications>();
        services.AddSingleton<IAudioExporter>(sp => new AudioExporter(
            sp.GetRequiredService<Nota.Engine.Engine>(),
            action => Avalonia.Threading.Dispatcher.UIThread.Invoke(action)));
        services.AddSingleton<IProcessCpu, ProcessCpuSampler>();
        services.AddTransient<ISystemUsageReader, SystemUsageReader>();
        // UI-thread timer factory lives in the App layer (over DispatcherTimer).
        services.AddSingleton<IPeriodicTimerFactory, AvaloniaPeriodicTimerFactory>();
        services.AddSingleton(sp => new RecoveryService(
            sp.GetRequiredService<ProjectStore>(), sp.GetRequiredService<Nota.Engine.AudioIo>()));
        services.AddSingleton<IRecoveryStore>(sp => sp.GetRequiredService<RecoveryService>());
        // MIDI Learn service (shared by the UI overlay and the MCP MIDI tools).
        services.AddSingleton<Nota.App.Controllers.ControlApplier>();
        services.AddSingleton<MidiLearnService>();
        // Controller auto-mapping (specs/051): recognises connected controllers by profile.
        services.AddSingleton(_ => new Nota.Application.Controllers.DevicePagesStore(
            System.IO.Path.Combine(NotaPaths.SubDir("controllers"), "pages.json")));
        services.AddSingleton(_ => new Nota.Application.Controllers.ControllerOverrides(
            System.IO.Path.Combine(NotaPaths.SubDir("controllers"), "overrides.json")));
        services.AddSingleton(sp => new Nota.App.Controllers.ControllerService(
            sp.GetRequiredService<Nota.Engine.TrackCollection>(),
            sp.GetRequiredService<Nota.Engine.MidiIo>(),
            sp.GetRequiredService<Nota.Engine.Transport>(),
            sp.GetRequiredService<Nota.Engine.Recorder>(),
            sp.GetRequiredService<Nota.Engine.Mixer>(),
            sp.GetRequiredService<Nota.App.Controllers.ControlApplier>(),
            sp.GetRequiredService<ISettingsService>(), NotaPaths.SubDir("controllers"), sp.GetService<ILogSink>()));
        // MCP server (AI drives the app) — off unless enabled in Preferences.
        services.AddSingleton<IEngineDispatch, AvaloniaEngineDispatch>();
        services.AddSingleton<ArrangementRefresh>();
        services.AddSingleton<IArrangementRefresh>(sp => sp.GetRequiredService<ArrangementRefresh>());
        services.AddSingleton<ProjectVersionsBridge>();
        services.AddSingleton<McpToolServices>();
        services.AddSingleton<Func<ICustomDeviceAuthoring>>(sp => () => sp.GetRequiredService<Nota.Scripting.Devices.CustomDeviceService>());
        services.AddSingleton(sp => new Nota.Mcp.ToolHost(sp.GetRequiredService<ISettingsService>(), sp.GetRequiredService<ILogSink>(),
            sp.GetRequiredService<McpToolServices>().RegisterToolServices));
        services.AddSingleton<IToolServer>(sp => sp.GetRequiredService<Nota.Mcp.ToolHost>());
        // The Assistant acts in the project through the same tools, in process (specs/124 US3).
        services.AddSingleton<Nota.Application.Assistant.Model.IAssistantTools>(sp => new Nota.Mcp.Assistant.AssistantTools(
            () => sp.GetRequiredService<Nota.Mcp.ToolHost>().Catalog, sp.GetRequiredService<Nota.Engine.TrackCollection>(),
            sp.GetRequiredService<Nota.Engine.EditHistory>(), sp.GetRequiredService<Nota.Engine.Recorder>(),
            sp.GetRequiredService<IEngineDispatch>(), sp.GetRequiredService<IArrangementRefresh>(),
            () => AssistantFocus.PinnedTools, AssistantFocus.Describe));
        services.AddSingleton(sp => sp.GetRequiredService<Nota.Engine.Engine>().CustomDevices);
        // Scripts and user tools (specs/127): the library, trust and the runtime; the MCP server
        // publishes the tools and the project store embeds the project's.
        services.AddSingleton(sp =>
        {
            var mcp = sp.GetRequiredService<Nota.Mcp.ToolHost>();
            var resolved = sp.GetRequiredService<Nota.Engine.Engine>();
            var scripting = new Nota.Scripting.ScriptingService(NotaPaths.SubDir("scripting"), () => mcp.Catalog,
                resolved.Tracks, resolved.Transport, resolved.Mixer, resolved.History,
                sp.GetRequiredService<IEngineDispatch>(),
                sp.GetRequiredService<IArrangementRefresh>());
            mcp.UserTools = scripting.Tools;
            sp.GetRequiredService<McpToolServices>().Drafts = scripting.Tools;
            if (sp.GetRequiredService<IProjectStore>() is ProjectStore store) store.Scripts = scripting;
            return scripting;
        });
        // Custom devices (specs/127 step 4): DSP scripts compiled for the engine, trusted like scripts.
        services.AddSingleton(sp =>
        {
            var resolved = sp.GetRequiredService<Nota.Engine.Engine>();
            var custom = new Nota.Scripting.Devices.CustomDeviceService(resolved.CustomDevices, resolved.Tracks,
                sp.GetRequiredService<Nota.Scripting.ScriptingService>().Trust,
                System.IO.Path.Combine(NotaPaths.SubDir("scripting"), "devices"));
            if (sp.GetRequiredService<IProjectStore>() is ProjectStore store) store.CustomDevices = custom;
            sp.GetRequiredService<IPresetStore>().CustomDevices = custom;
            return custom;
        });
        services.AddSingleton<ICustomDeviceEditing>(sp => sp.GetRequiredService<Nota.Scripting.Devices.CustomDeviceService>());
        services.AddSingleton<ISavedDevices>(sp => sp.GetRequiredService<Nota.Scripting.Devices.CustomDeviceService>());
        services.AddSingleton<Nota.Application.Remote.IPhoneRemote>(sp => new Nota.Remote.RemoteService(
            sp.GetRequiredService<Nota.Engine.Engine>(), sp.GetRequiredService<ISettingsService>(), sp.GetRequiredService<ILogSink>(),
            System.IO.Path.Combine(NotaPaths.SubDir("remote"), "trusted.json")));
        // Presentation.
        services.AddSingleton(sp =>
        {
            var resolved = sp.GetRequiredService<Nota.Engine.Engine>();
            return new TransportViewModel(resolved.Transport, resolved.Recorder, resolved.Mixer, resolved.Tracks);
        });
        services.AddSingleton<Nota.Application.Browser.IProjectSummaries, ProjectSummaryReader>();   // spec 092
        services.AddSingleton<BrowserViewModel>();
        services.AddSingleton<Func<IScriptRuns>>(sp => () => sp.GetRequiredService<Nota.Scripting.ScriptingService>().Host);
        // Through a Func: the container would dispose the service once more for a second registration.
        services.AddSingleton<Func<Nota.Application.Scripts.IScriptLibrary>>(sp => () => sp.GetRequiredService<Nota.Scripting.ScriptingService>());
        services.AddSingleton<Func<Func<string, string, string, System.Threading.Tasks.Task<bool>>, Nota.Presentation.Scripts.ScriptsModel>>(sp => ask => new(
            sp.GetRequiredService<Nota.Scripting.ScriptingService>(), sp.GetRequiredService<Nota.Scripting.Devices.CustomDeviceService>(), ask,
            action => Avalonia.Threading.Dispatcher.UIThread.Post(action), time => NotaNum.Unit(time.TotalMilliseconds, "0", "ms")));
        services.AddSingleton<MainWindowViewModel>();
        Services = services.BuildServiceProvider();
        SkillsPage.Use(() => Services.GetRequiredService<ISkillStore>(), Nota.Mcp.Skills.SkillLibrary.IsBuiltIn);
        // The custom device cards and editor reach scripts through the port only (specs/127).
        Nota.App.CustomDevices.CustomDeviceUi.Use(() => Services.GetService<ICustomDeviceEditing>(), () => Services.GetService<Nota.Engine.CustomDevices>(),
            () => Services.GetService<ISavedDevices>(), () => Services.GetService<Nota.Scripting.ScriptingService>());

        // Log crashes so a later bug report carries the stack trace.
        var log = Services.GetRequiredService<ILogSink>();
        log.Info($"App started · v{AppInfo.Version}");
        // Graphics (spec 121): what this run draws with, and — after a start that never drew a
        // frame — the stored choice put back to Automatic, so the next start is a normal one.
        if (GraphicsStartup.Current is { } graphics)
        {
            graphics.Log(log);
            var gfxSettings = Services.GetRequiredService<ISettingsService>();
            graphics.ApplyReset(gfxSettings.Current, gfxSettings.Save);
        }
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            log.Error("Unhandled exception", e.ExceptionObject as Exception);
        // A control moved between windows (the popped-out Detail window, the Mixer window) can
        // leave an entry in its old window's layout queue; that window's next arrange pass then
        // throws "Attempt to call InvalidateArrange on wrong LayoutManager" from Avalonia's
        // render loop, and the unhandled exception closed Nota (#164). The layout is only one
        // pass behind: keep running, note it, and lay every window out again.
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            if (e.Exception is not ArgumentException ae
                || !ae.Message.Contains("wrong LayoutManager", StringComparison.Ordinal)
                || ae.StackTrace?.Contains("Avalonia.Layout.LayoutManager", StringComparison.Ordinal) != true) return;
            e.Handled = true;
            log.Warn($"Layout pass recovered after a control moved between windows (#164): {ae.Message}\n{ae.StackTrace}");
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
                foreach (var w in desktop.Windows)
                {
                    w.InvalidateMeasure();
                    w.InvalidateArrange();
                }
            }, Avalonia.Threading.DispatcherPriority.Background);
        };
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.Error("Unobserved task exception", e.Exception);
            e.SetObserved();
        };

        // Interface language (spec 068), before any view model, window or static text table
        // exists — and before the themes, whose load problems are interface text (spec 087):
        // the language is fixed for the run, so those texts are built once, in it.
        InstallLanguage(Services.GetRequiredService<ISettingsService>().Current, log);
        // Experimental features (specs/127 FR-040), fixed for the run before anything asks.
        Nota.Application.Features.FeatureFlags.Start(Services.GetRequiredService<ISettingsService>().Current);
        // Keyboard shortcuts (specs/096): the defaults with the user's keys on top. After the
        // language, as the actions' titles are interface text.
        var keySettings = Services.GetRequiredService<ISettingsService>();
        Nota.Application.Input.KeyBindings.Instance = new Nota.Application.Input.KeyBindings(
            Nota.Application.Input.KeyActionCatalog.Create(), keySettings.Current, keySettings.Save, warn: m => log.Warn(m));
        // Colour theme (Preferences → Appearance), applied before the first window paints so
        // nothing flashes one theme on the way to another. Old Dark / Light / System
        // settings resolve onto the Studio themes (Appearance.Resolve).
        foreach (var err in System.Linq.Enumerable.Concat(NotaThemes.LoadErrors, ClassicThemes.LoadErrors)) log.Error($"Colour theme skipped — {err}", null);
        // User themes (spec 087) load first, so a stored user theme id resolves to itself.
        UserThemes.Reload();
        foreach (var (file, reason) in NotaThemes.UserLoadProblems) log.Info($"User theme skipped — {file}: {reason}");
        // The accent (spec 084) is resolved with it, so the first frame already wears it too.
        var startSettings = Services.GetRequiredService<ISettingsService>().Current;
        NotaThemeService.StoredChoice = () => Appearance.Resolve(
            Services.GetRequiredService<ISettingsService>().Current, NotaThemeService.KnownThemes);
        // The look (spec 091) too: a classic first frame, not a new one that switches.
        NotaThemeService.Start(Appearance.Resolve(startSettings, NotaThemeService.KnownThemes), Looks.Resolve(startSettings));
        NotaThemeService.SetAccent(AccentSettings.Resolve(startSettings));
        // Interface scale (spec 027), likewise before the first window: windows and every
        // popup they open take it from here.
        NotaUiScale.InitPopups();
        NotaUiScale.Set(Services.GetRequiredService<ISettingsService>().Current.InterfaceScale);
        // Text size (spec 038), likewise: every text the app draws takes its step.
        NotaTextSize.Set(Services.GetRequiredService<ISettingsService>().Current.TextSize);
        // Interface font (Settings → Appearance): worn over the Geist faces of every control, like
        // a skin's font.family but above it — and live, through the settings' Changed event.
        var fontSettings = Services.GetRequiredService<ISettingsService>();
        NotaSkin.SetUserFont(fontSettings.Current.UiFont);
        fontSettings.Changed += () => {
            if (!NotaSkin.SetUserFont(fontSettings.Current.UiFont)) return;
            // Save() can run on a background thread (the Assistant learns a model's tool support
            // from Task.Run), so the windows re-coercion goes through the UI thread.
            if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                Avalonia.Threading.Dispatcher.UIThread.Post(NotaSkin.Reapply);
            else
                NotaSkin.Reapply();
        };
        TranslateAppMenu();
        TextBoxMenu.Install();   // the text boxes' Cut / Copy / Paste menu is Avalonia's, in English

        // Nota Mosaic's samples resolve against the Samples and data folders; installed sample
        // packs get their Mosaic presets in the background (once per pack version).
        Nota.Infrastructure.Mosaic.MosaicRoots.Install(Services.GetRequiredService<ISettingsService>());
        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            await System.Threading.Tasks.Task.Delay(4000);
            try { await Services.GetRequiredService<IMosaicPacks>().ScanAsync(); }
            catch (Exception e) { log.Error("Couldn't make Mosaic presets for the sample packs", e); }
        });

        // SoundFont files (specs/134, 138): each .sf2 / .sfz in the browser's sample folders is an
        // instrument in the browser (and a Files-tab row) that opens in Nota Mosaic. Scanned at
        // start and when the sample folder list changes.
        var soundFonts = Services.GetRequiredService<ISoundFontLibrary>();
        Nota.Infrastructure.PresetService.SoundFonts = soundFonts;
        Nota.Infrastructure.SoundFonts.SoundFontLibrary.Follow(soundFonts, Services.GetRequiredService<ISettingsService>(),
            e => log.Error("Couldn't scan the sample folders for SoundFonts", e));

        // Plugins installed from the registry (Preferences → Get Plug-ins) live in their own folder.
        try { PluginStoreScanPaths.Ensure(Services.GetRequiredService<IPluginStore>()); }
        catch (Exception e) { log.Error("Couldn't register the Get Plug-ins folder", e); }

        // Linux: JUCE's message loop isn't shared with Avalonia's (it is on macOS/Windows),
        // so hosted plugins' editors and timers only run when we service it. Without this,
        // plugin windows stay black and unclosable and plugins stay silent.
        // Paced: 10 ms while plugins post messages, 100 ms once the queue stays empty (#55).
        Avalonia.Threading.DispatcherTimer? pump = null;
        if (OperatingSystem.IsLinux())
        {
            var pacer = new PumpPacer();
            pump = new Avalonia.Threading.DispatcherTimer(PumpPacer.Fast,
                Avalonia.Threading.DispatcherPriority.Normal, (_, _) =>
                {
                    var next = pacer.Next(EnginePluginHost.Pump());
                    if (pump!.Interval != next) pump.Interval = next;
                });
            pump.Start();
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Exit += (_, _) => Shutdown(Services, engine, pump);

            // Show the splash immediately, then defer the heavy engine spin-up to a
            // background dispatcher tick so the splash actually paints before the audio
            // backend loads (a synchronous VM resolve here would freeze the launch).
            var splash = new SplashWindow();
            // The splash's first drawn frame proves the graphics method works: the failed-start
            // marker goes (spec 121, research R8).
            splash.Opened += (_, _) => splash.RequestAnimationFrame(_ => GraphicsStartup.FirstFrameDrawn());
            splash.Show();
            var startedAt = DateTime.UtcNow;

            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                // Crash recovery (M7-7): check for a surviving session marker BEFORE
                // marking this session active, so a snapshot can be offered on launch.
                var recovery = Services.GetRequiredService<IRecoveryStore>();
                var pending = recovery.PendingRecovery();
                recovery.BeginSession();

                // Apply the disabled-input setup before starting the audio backend.
                try { InputSetupAccess.Push(Services.GetRequiredService<Nota.Engine.AudioIo>()); }
                catch (Exception e) { log.Error("Couldn't apply the Audio I/O setup", e); }
                var vm = Services.GetRequiredService<MainWindowViewModel>();
                // Main and Cue's output pairs and the click (specs/089), once the device runs: the
                // setup is keyed on the backend that actually started (ASIO, or its WASAPI fallback).
                try { OutputSetupAccess.Push(vm.Engine.Audio, vm.Engine.Transport); }
                catch (Exception e) { log.Error("Couldn't apply the output setup", e); }
                // Every audio restart may open another device (the system default changed):
                // its own input names and switched-off inputs (specs/086).
                vm.AudioApplied += () => PushIoSetup(vm.Engine, log);
                var main = new MainWindow { DataContext = vm, PendingRecovery = pending, Generation = Services.GetRequiredService<GenerateServices>() };
                main.ConnectTemplates(Services.GetRequiredService<ProjectStore>().CreateTemplateStore(), vm);
                desktop.MainWindow = main;

                // Keep the splash up for a short minimum so it doesn't just flash on a fast
                // machine, then swap it for the main window (which fires its launch dialogs).
                // Show the main window BEFORE closing the splash: with ShutdownMode =
                // OnLastWindowClose, a zero-window moment between the two would shut the app down.
                var remaining = Math.Max(0, 650 - (DateTime.UtcNow - startedAt).TotalMilliseconds);
                void Reveal() { main.Show(); splash.Close(); }
                if (remaining <= 0) Reveal();
                else
                {
                    var timer = new Avalonia.Threading.DispatcherTimer
                    { Interval = TimeSpan.FromMilliseconds(remaining) };
                    timer.Tick += (_, _) => { timer.Stop(); Reveal(); };
                    timer.Start();
                }
            }, Avalonia.Threading.DispatcherPriority.Background);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void PushIoSetup(Nota.Engine.Engine engine, ILogSink log)
    {
        try { InputSetupAccess.Push(engine.Audio); }
        catch (Exception e) { log.Error("Couldn't apply the Audio I/O setup", e); }
        try { OutputSetupAccess.Push(engine.Audio, engine.Transport); }
        catch (Exception e) { log.Error("Couldn't apply the output setup", e); }
    }

    /// <summary>App exit, the one place that decides what the app releases as it quits, in order:
    /// the Linux plugin pump, the audio device (if the launch got that far), a downloaded
    /// update's installer, running checks and downloads, the password store's pending writes,
    /// every service the container built (newest first, so the engine goes last), and then a
    /// restart the user asked for.</summary>
    internal static void Shutdown(IServiceProvider services, Nota.Engine.Engine? engine, Avalonia.Threading.DispatcherTimer? pump)
    {
        var log = services.GetRequiredService<ILogSink>();
        pump?.Stop();
        if (engine is not null)
        {
            try { engine.Audio.Stop(); }
            catch (Nota.Engine.EngineException ex) { log.Error("Couldn't stop the audio engine", ex); }
        }
        // A downloaded update installs once the app is gone (see AppUpdater).
        // When a language restart is also pending, the installer owns the relaunch: a second helper
        // would start the old app, or open the bundle between the installer's two moves.
        var updater = services.GetRequiredService<IAppUpdater>();
        if (updater.PendingVersion is not null && AppRestart.Pending)
        {
            updater.RelaunchAfterInstall = true;
            AppRestart.Cancel();
        }
        updater.RunPendingInstall();
        AppUpdates.Shared.CancelAll();
        // A Settings → Downloads install still running when the app quits is abandoned.
        DownloadJobs.Shared.CancelAll();
        // A GitHub connect / disconnect still saving to the password store finishes before the app goes.
        GitHubThemeRegistry.FlushSecretWork(TimeSpan.FromSeconds(5));
        // The scripts stop, the sample index saves what it analysed, and the engine is disposed.
        try { (services as IDisposable)?.Dispose(); }
        catch (Exception e) { log.Error("Couldn't release the app's services", e); }
        // A language change asked for a restart (Preferences → Appearance): start again once gone.
        AppRestart.RunPending();
    }

    /// <summary>Installs the interface language for this run. The saved choice, unless
    /// NOTA_UI_LANGUAGE names one — a code, or the path of a language file (spec 077) — which
    /// holds for this run only and is never saved, for screenshots, layout checks and
    /// translators. The OS language is deliberately not consulted: English is the default
    /// everywhere (spec 068). A language that is not installed reads as English; the stored
    /// choice is left as written, so it can still be downloaded (LanguageStartup).</summary>
    private static void InstallLanguage(Settings settings, ILogSink log)
    {
        var wanted = Environment.GetEnvironmentVariable("NOTA_UI_LANGUAGE");
        bool isPath = !string.IsNullOrWhiteSpace(wanted)
                      && (wanted.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || System.IO.File.Exists(wanted));
        TranslationTable? fromFile = null;
        if (isPath)
        {
            fromFile = NotaLanguages.FromFile(wanted, out var fileError);
            if (fromFile is null) log.Error($"Interface language — {wanted}: {fileError}", null);
        }
        foreach (var err in NotaLanguages.LoadErrors) log.Error($"Interface language — {err}", null);
        // A key in no table, not even English, shows as itself: the smoke test rules it out.
        Loc.MissingKey += key => log.Warn($"Interface text key not found: {key}");
        string code;
        TranslationTable? table;
        if (fromFile is not null) { code = fromFile.Code; table = fromFile; }
        else
        {
            code = UiLanguage.Normalize(isPath || string.IsNullOrWhiteSpace(wanted) ? settings.Language : wanted, NotaLanguages.Codes);
            table = NotaLanguages.Find(code);
        }
        // A text asked for before this point was built in English and will not follow the language.
        if (Loc.UsedBeforeInstall) log.Warn("Interface text was built before the language was installed");
        // English is the default whatever the OS language is: only the stored choice (or the override above) is read.
        Loc.Install(table, code);
        // The system's own text (application menu, open panels) follows an explicit choice from the next start.
        if (code != UiLanguage.Default) MacSystemLanguage.Set(code);
        log.Info($"Interface language · {code}" + (fromFile is not null ? $" (file {wanted})" : ""));
    }

    // App.axaml is loaded in Initialize(), before the language is installed, so the macOS
    // application menu's few texts are set here, once it is: each item is found by its English
    // header in App.axaml and given the text of its key.
    private void TranslateAppMenu()
    {
        if (NativeMenu.GetMenu(this) is not { } menu) return;
        foreach (var item in menu.Items.OfType<NativeMenuItem>())
            item.Header = item.Header switch
            {
                "About Nota" => Loc.T("common.about_nota"),
                "Check for updates…" => Loc.T("common.check_for_updates"),
                "Settings…" => Loc.T("app.settings"),
                var other => other,
            };
    }

    // macOS application-menu items (About / Check for updates / Settings) run the main window's
    // registered command, as its own menu does (#1247, 013).
    private MainWindow? MainWin =>
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow;
    private void OnAppCommand(object? sender, EventArgs e)
    {
        if (sender is NativeMenuItem item && Commands.GetId(item) is { } id) MainWin?.CommandsRegistry.Run(id);
    }
}
