// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The preset panel in the window (specs/159, #1567): real clicks and keys on a card's field, on a
// small card's key and in a device window; what "Back to …" brings back on every built-in device.

using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.App.Presets;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Application.Controllers;
using Nota.Application.Presets;
using Nota.Engine;
using Nota.Presentation;

internal static class PresetPanelChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    internal static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var user = App.Services.GetRequiredService<UserPresets>();
        string folder = App.Services.GetRequiredService<ISettingsService>().PresetsFolder();
        Sounds(check, engine, user);

        var track = engine.Tracks.AddInstrument(InstrumentKind.Synth);
        var devices = track.Devices;
        if (!devices.TrySetBuiltinInstrument(16)) throw new InvalidOperationException("No Nota Keys");
        engine.History.Clear();
        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 860 };
        window.Show();
        var chain = (DeviceChainView)typeof(MainWindow).GetField("_deviceChain", Flags)!.GetValue(window)!;
        var panel = (PresetPanel)typeof(DeviceChainView).GetField("_presetPanel", Flags)!.GetValue(chain)!;
        window.FindControl<ArrangementView>("Timeline")!.Refresh();
        window.FindControl<ArrangementView>("Timeline")!.Select(track.Id, -1);
        typeof(MainWindow).GetMethod("OnDetailDevices", Flags)!.Invoke(window, [window, new RoutedEventArgs()]);
        chain.Show(track.Id);
        pump();

        PresetPanelView View() => panel.View ?? throw new InvalidOperationException("The panel is closed");
        TopLevel Root() => TopLevel.GetTopLevel(View())!;
        void Click(Control on, int times = 1)
        {
            var top = TopLevel.GetTopLevel(on)!;
            on.BringIntoView();
            pump();
            var at = on.TranslatePoint(new Point(Math.Min(20, on.Bounds.Width / 2), on.Bounds.Height / 2), top)!.Value;
            using (ClickClock.Hold(top))
                for (int i = 0; i < times; i++)
                {
                    top.MouseMove(at);
                    top.MouseDown(at, MouseButton.Left);
                    top.MouseUp(at, MouseButton.Left);
                }
            pump();
        }
        void Key(PhysicalKey key, RawInputModifiers keys = RawInputModifiers.None)
        {
            var top = panel.IsOpen ? Root() : window;
            top.KeyPressQwerty(key, keys);
            if (panel.IsOpen) top.KeyReleaseQwerty(key, keys);
            pump();
        }
        bool Searching() => Root().FocusManager?.GetFocusedElement() is TextBox;
        // The pitch a note key sounds while it is down, and after it.
        (int Down, int Up) Note(TopLevel top, PhysicalKey key)
        {
            int Sounding()
            {
                pump();
                for (int block = 0; block < 4; block++) engine.Diagnostics.RenderDeviceBlock(new float[1024], 512);
                track.ReadSoundingNotes(out ulong low, out ulong high);
                return high != 0 ? 64 + System.Numerics.BitOperations.TrailingZeroCount(high) : low != 0 ? System.Numerics.BitOperations.TrailingZeroCount(low) : -1;
            }
            top.KeyPressQwerty(key, RawInputModifiers.None);
            int down = Sounding();
            top.KeyReleaseQwerty(key, RawInputModifiers.None);
            return (down, Sounding());
        }
        void Type(string text) { Root().KeyTextInput(text); pump(); }
        Border Field(Visual? within = null) => (within ?? chain).GetVisualDescendants().OfType<Border>()
            .First(b => b.IsEffectivelyVisible && ToolTip.GetTip(b) is string tip && (tip == Loc.T("device.card.choose_a_preset") || tip.StartsWith("Changed since", StringComparison.Ordinal)));
        PresetRow[] Rows() => View().GetVisualDescendants().OfType<PresetRow>().ToArray();
        PresetRow Row(string name) => Rows().First(r => r.Entry.Name == name);
        CategoryItem Category(string name) => View().GetVisualDescendants().OfType<CategoryItem>()
            .First(c => c.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == name));
        PanelButton? Button(string starts) => View().GetVisualDescendants().OfType<PanelButton>().FirstOrDefault(b => b.IsEffectivelyVisible && b.Text.StartsWith(starts, StringComparison.Ordinal));
        string Name() => PresetEdit.Name(track, PresetSurfaceKind.Instrument, -1);
        string Marked() => string.Join("|", Rows().Where(r => r.IsCurrent).Select(r => r.Entry.Name));
        float[] Parameters() => [.. Enumerable.Range(0, devices.GetPluginParameterCount(-1)).Select(i => devices.GetPluginParameter(-1, i))];
        void Shot(string name)
        {
            if (shots is null) return;
            Directory.CreateDirectory(shots);
            foreach (string theme in new[] { "studio-light", "studio-dark" })
            {
                NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
                pump();
                foreach (var (top, part) in new[] { ((TopLevel)window, "window"), (panel.IsOpen ? Root() : window, "panel") }.Distinct())
                {
                    using var frame = top.CaptureRenderedFrame();
                    frame?.Save(Path.Combine(shots, $"{name}-{theme}-{part}.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                }
            }
        }

        // ---- opening
        Click(Field());
        check(panel.IsOpen && View().Bounds.Size == new Size(440, 380), $"P1 a click on the field opens the panel ({panel.View?.Bounds.Size})");
        track.SetArmed(true);
        check(Searching() && Note(Root(), PhysicalKey.A).Down == -1, "P1 the keyboard is in the search");
        check(Marked() == "Init" && Button("Back") is null && Button(Loc.T("device.presets.save_as")) is not null, $"P1 Init is marked and there is nothing to go back to ({Marked()})");
        var library = PresetEntry.Factory(App.Services.GetRequiredService<IFactoryPresets>(), PresetSurfaceKind.Instrument, 16).Where(e => e.Origin == PresetOrigin.Factory).ToArray();
        check(library.All(e => Rows().Any(r => r.Entry == e)), "P1 every factory preset is there");

        // ---- trying presets
        devices.SetPluginParameter(-1, 2, 0.123f);
        var before = Parameters();
        string first = library[4].Name, second = library[9].Name;
        engine.Transport.Play();
        engine.Diagnostics.RenderDeviceBlock(new float[1024], 512);
        var view = View();
        Click(Row(first));
        check(Name() == first && Marked() == first && ReferenceEquals(view, panel.View), $"P2 a click loads the preset and the panel stays ({Name()}, {Marked()})");
        Click(Row(second));
        check(Name() == second && engine.Transport.IsPlaying, "P2 so does the next, and playback runs on");
        Key(PhysicalKey.ArrowDown);
        check(Name() == library[10].Name && Marked() == Name(), $"P2 the down key loads the next one ({Name()})");
        Shot("tried");
        check(!Searching() && Note(Root(), PhysicalKey.A) == (60, -1), "P2 after a preset by key, the note keys play it");
        Click(Row(second));
        var played = Note(Root(), PhysicalKey.D);
        check(!Searching() && played == (64, -1) && panel.IsOpen && Rows().Length == library.Length + 1, $"P2 and after a click ({played})");
        // Play and Stop reach the transport with the next block.
        void Space() { Key(PhysicalKey.Space); engine.Diagnostics.RenderDeviceBlock(new float[1024], 512); pump(); }
        Space();
        bool stopped = !engine.Transport.IsPlaying;
        Space();
        check(stopped && engine.Transport.IsPlaying && panel.IsOpen, "P2 Space stops and plays the song");
        Root().KeyPressQwerty(PhysicalKey.A, RawInputModifiers.None);
        Click(View().GetVisualDescendants().OfType<TextBox>().Single());
        check(Searching() && Note(Root(), PhysicalKey.A) == (60, -1), "P2 a note held while the search takes the keyboard ends with its key");
        Click(Row(second));
        Click(Category(library[9].Category));
        check(!Searching() && Note(Root(), PhysicalKey.A) == (60, -1), "P2 another category leaves the note keys playing");
        Click(Category(Loc.T("device.presets.all")));
        Key(PhysicalKey.Tab);
        check(Searching(), "P2 Tab goes back to the search");
        for (int i = 0; i < 2; i++) engine.History.Undo();   // the two clicks since the down key
        chain.Refresh(); pump();
        check(Button("Back")?.Text == Loc.F("device.presets.back_to", "Init"), $"P2 Back names the starting preset ({Button("Back")?.Text})");
        Click(Button("Back")!);
        check(Parameters().SequenceEqual(before) && Name() == "" && Marked() == "Init" && Button("Back") is null, $"P2 Back restores the starting sound ({Name()}, {Marked()})");
        engine.History.Undo(); chain.Refresh(); pump();
        check(Name() == library[10].Name && Marked() == Name(), $"P2 one undo takes Back back, and the mark follows ({Name()}, {Marked()})");
        engine.History.Undo(); chain.Refresh(); pump();
        check(Name() == second && panel.IsOpen, "P2 one undo for each preset tried");
        Key(PhysicalKey.Z, OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control);
        check(Name() == first && Marked() == first && panel.IsOpen, $"P2 the undo key works with the panel open ({Name()})");
        Click(Row(second));

        // ---- search
        string word = library[4].Name[..4];
        Click(View().GetVisualDescendants().OfType<TextBox>().Single());
        check(Searching(), "P3 a click on the search takes the keyboard back");
        Type(word);
        check(Rows().Length > 0 && Rows().All(r => r.Entry.Name.Contains(word, StringComparison.OrdinalIgnoreCase)), "P3 a search narrows the list");
        Shot("search");
        Type(" ");
        check(engine.Transport.IsPlaying, "P3 a space in the search does not stop playback");
        Key(PhysicalKey.Escape);
        check(panel.IsOpen && Rows().Length == library.Length + 1, "P3 Esc clears the search first");
        Type(first);
        Key(PhysicalKey.Enter);
        check(!panel.IsOpen && Name() == first && engine.Transport.IsPlaying, $"P3 Enter loads the match, closes and does not stop playback ({Name()})");

        // ---- categories, favorites, a double-click
        Click(Field());
        Type("zzz");
        Shot("no-match");
        Click(Category(library[9].Category));
        check(Rows().All(r => r.Entry.Category == library[9].Category) && Rows().Length > 0, "P4 a category clears the search and shows its presets");
        Shot("category");
        var star = Row(second).GetVisualDescendants().OfType<Border>().First(b => b.Child is Glyph);
        Click(star);
        check(Name() == first && user.IsFavorite(library[9].FavoriteKey), "P4 a star keeps the preset without loading it");
        Click(Category(Loc.T("device.presets.favorites")));
        check(Rows().Length == 1 && Rows()[0].Entry.Name == second, "P4 Favorites lists it");
        Shot("favorites");
        check(new Nota.Infrastructure.BrowserLibraryService().IsFavorite(library[9].FavoriteKey), "P4 it is kept for the next start");
        Click(Rows()[0], times: 2);
        check(!panel.IsOpen && Name() == second, "P4 a double-click loads and closes");

        // ---- the user's own
        devices.SetPluginParameter(-1, 2, 0.77f);
        check(user.Store.Save(track, PresetSurfaceKind.Instrument, -1, "My tine", folder), "P5 a preset is saved");
        Click(Field());
        // The window's clock only runs while input is simulated, for a different number of ticks on each
        // machine. The field looks for a change on every sixth, so the check makes six of its own.
        bool Starred() => Field().GetVisualDescendants().OfType<TextBlock>().First().Text == second + " *";
        for (int i = 0; i < 6; i++) chain.RefreshSynthLive();
        check(Starred(), "P5 a changed sound is starred in the field");
        Click(Row(second));
        check(Button("Back")?.Text == Loc.F("device.presets.back_to", second + " *"), $"P5 loading the same preset again offers the changes back ({Button("Back")?.Text})");
        Click(Button("Back")!);
        check(devices.GetPluginParameter(-1, 2) == 0.77f && devices.IsPresetModified(PresetSurfaceKind.Instrument, -1) == 1, "P5 and they come back as changes");
        Click(Category(Loc.T("device.presets.mine")));
        Shot("mine");
        Click(Row("My tine"));
        check(Name() == "My tine" && Marked() == "My tine" && devices.IsPresetModified(PresetSurfaceKind.Instrument, -1) != 1, $"P5 a saved preset loads in place ({Name()})");
        int asked = 0;
        chain.PresetSaveRequested += (_, _) => asked++;
        window.OwnedWindows.ToList().ForEach(w => w.Close());
        Click(Button(Loc.T("device.presets.save_as"))!);
        check(!panel.IsOpen && asked == 1, "P5 Save as… closes the panel and asks for a name");
        foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
        pump();

        // ---- the keyboard alone
        Click(Field());
        for (int i = 0; i < 3; i++) Key(PhysicalKey.Tab);
        Key(PhysicalKey.Enter);
        check(panel.IsOpen && engine.Transport.IsPlaying && Rows().Length < library.Length, "P6 Tab and Enter pick a category");
        Key(PhysicalKey.Delete);
        check(track.IsAvailable && devices.HasInstrument && devices.InstrumentKind == 16, "P6 Delete in the panel leaves the device");
        Key(PhysicalKey.Escape);
        check(!panel.IsOpen, "P6 Esc closes");
        engine.Transport.Stop();

        Click(Field());
        var loaded = Rows().First(r => r.IsCurrent);
        string sound = Name();
        loaded.FocusStar();
        Key(PhysicalKey.ArrowDown);
        var next = Rows().Single(r => r.StarHasKeyboard);
        bool was = user.IsFavorite(next.Entry.FavoriteKey);
        Key(PhysicalKey.Space);
        check(next != loaded && Name() == sound && user.IsFavorite(next.Entry.FavoriteKey) != was && next.StarHasKeyboard, $"P6 the keyboard stars another preset without loading it ({next.Entry.Name})");
        Key(PhysicalKey.Space);
        Key(PhysicalKey.Escape);
        check(!panel.IsOpen, "P6 and Esc still closes");

        // ---- a handful of presets: the list alone, on an effect, with 100 saved ones after that
        int strata = Enumerable.Range(0, 60).First(k => PresetEntry.Factory(App.Services.GetRequiredService<IFactoryPresets>(), PresetSurfaceKind.Effect, k)
            .Count(e => e.Origin == PresetOrigin.Factory) is > 2 and <= 12);
        devices.AddAudioEffect(strata);
        devices.SetAudioEffectBypassed(-1, false);
        chain.Refresh(); pump();
        var card = chain.GetVisualDescendants().OfType<Control>().Where(c => Controllers(c) is { Section: FocusSection.Audio, Index: 0 }).First();
        card.BringIntoView(); pump();
        Click(Field(card));
        check(View().Bounds.Width == 240 && !View().GetVisualDescendants().OfType<TextBox>().Any(), "P7 a short list has no search");
        Shot("short");
        string start = Marked();
        check(Note(Root(), PhysicalKey.A) == (60, -1), "P7 the note keys play from the start");
        Key(PhysicalKey.ArrowDown);
        check(PresetEdit.Name(track, PresetSurfaceKind.Effect, 0).Length > 0 && Marked() != start, "P7 its keys work");
        devices.RemoveAudioEffect(0);
        chain.Refresh(); pump();
        check(!panel.IsOpen, "P7 the panel closes with its device");
        var other = engine.Tracks.AddInstrument(InstrumentKind.Synth);
        Click(Field());
        chain.Show(other.Id); pump();
        check(!panel.IsOpen, "P7 and with another track");
        chain.Show(track.Id); pump();

        for (int i = 0; i < 100; i++) user.Store.Save(track, PresetSurfaceKind.Instrument, -1, $"Saved {i:000}", folder);
        user.For(new PresetTarget(PresetSurfaceKind.Instrument, 16));
        var times = new List<double>();
        for (int i = 0; i < 5; i++)
        {
            var clock = Stopwatch.StartNew();
            var source = new PresetPanelView(Source(chain, track), () => { }, _ => { });
            source.Measure(new Size(440, 380));
            source.Arrange(new Rect(0, 0, 440, 380));
            times.Add(clock.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        Console.WriteLine($"  panel built in {times[2]:0.0} ms with {library.Length + 100} presets");
        check(times[2] < 100, $"P8 the panel is ready within 100 ms ({times[2]:0.0})");

        // ---- a small card's key, and a device in its own window
        InstrumentView.SetMini(devices, true);
        chain.Refresh(); pump();
        var key = chain.GetVisualDescendants().OfType<Border>().First(b => b.IsEffectivelyVisible && b.Child is Glyph { Kind: GlyphKind.List });
        Click(key);
        Click(Row(first));
        check(panel.IsOpen && Name() == first && InstrumentView.IsMini(devices), "P9 the key of a small card opens the panel, and the card stays small");
        Shot("small-card");
        Key(PhysicalKey.Escape);

        const int eq = 0;   // Nota EQ-8 opens in its own window
        devices.AddAudioEffect(eq);
        chain.Refresh(); pump();
        typeof(DeviceChainView).GetMethod("OpenDeviceWindow", Flags)!.Invoke(chain, [0]);
        pump();
        var popout = window.OwnedWindows.OfType<DeviceWindow>().Single();
        var own = (PresetPanel)typeof(DeviceWindow).GetField("_presetPanel", Flags)!.GetValue(popout)!;
        Click(Field(popout));
        check(own.IsOpen, "P9 the field in a device window opens the panel");
        var pick = own.View!.GetVisualDescendants().OfType<PresetRow>().Where(r => r.Entry.Origin == PresetOrigin.Factory).ElementAt(1);
        Click(pick);
        check(own.IsOpen && PresetEdit.Name(track, PresetSurfaceKind.Effect, 0) == pick.Entry.Name && pick.IsCurrent, "P9 and it stays there over the rebuilt window");
        played = Note(TopLevel.GetTopLevel(own.View!)!, PhysicalKey.A);
        check(played == (60, -1), $"P9 the note keys play from its panel too ({played})");
        string kept = pick.Entry.Name;
        Click(own.View!.GetVisualDescendants().OfType<PresetRow>().Where(r => r.Entry.Origin == PresetOrigin.Factory).ElementAt(2));
        engine.History.Undo();
        for (int i = 0; i < 6; i++) typeof(DeviceWindow).GetMethod("Tick", Flags)!.Invoke(popout, []);
        pump();
        check(own.View!.GetVisualDescendants().OfType<PresetRow>().Single(r => r.IsCurrent).Entry.Name == kept, "P9 the mark in a device window follows an undo");
        check(Field(popout).GetVisualDescendants().OfType<TextBlock>().First().Text == kept, "P9 and so does the name in its field");
        popout.Close(); pump();
        devices.RemoveAudioEffect(0);

        // ---- racks: kits, and a device in a chain
        Racks(check, engine, user);
        Plugin(check, engine, user, folder);
        window.Close();
    }

    // A hosted plug-in, the CLAP probe effect: Back restores its state. With its gain at 0 it refuses to
    // save its state (#1578): the preset still loads, and there is no Back.
    private static void Plugin(Action<bool, string> check, Engine engine, UserPresets user, string folder)
    {
        string? native = NativeBuild();
        string probes = Path.Combine(native ?? "", "nota-clap-probe_artefacts", "Release", "CLAP");
        check(Directory.Exists(probes), "C the CLAP probe is built (nota-clap-probe)");
        if (!Directory.Exists(probes)) return;
        Engine.SetDataDirectory(Environment.GetEnvironmentVariable("NOTA_DATA_DIR")!);   // the scan's cache, not the user's
        PluginHost.AddScanPath("CLAP", probes);
        PluginHost.Scan(Path.Combine(native!, OperatingSystem.IsWindows() ? "nota-scanworker.exe" : "nota-scanworker"), probes, true);
        int probe = PluginHost.FindIndex("CLAP:org.nota.probe.gain");
        check(probe >= 0, "C the scan finds it");
        if (probe < 0) return;

        var track = engine.Tracks.AddAudio();
        var d = track.Devices;
        d.AddAudioPluginIndex(probe);
        engine.WaitForPluginLoads(60000);
        void Gain(float value) => d.SetPluginParameter(0, 0, value);
        bool Holds(float value) => Math.Abs(d.GetPluginParameter(0, 0) - value) < 1e-4;
        foreach (var (name, gain) in new[] { ("Quiet", 0.2f), ("Loud", 0.6f) })
        {
            Gain(gain);
            check(user.Store.Save(track, PresetSurfaceKind.Effect, 0, name, folder), $"C {name} is saved");
        }
        var services = new PresetServices(App.Services.GetRequiredService<IFactoryPresets>(), engine.Mixer, engine.History,
            App.Services.GetRequiredService<Nota.Application.Samples.SampleProvenance>(), user, _ => { });
        var label = new Label();
        var source = new DevicePresets(services, track, PresetSurfaceKind.Effect, 0, d.GetAudioEffectBuiltinKind(0), null, () => label, () => { });
        var quiet = source.Saved().Single(e => e.Name == "Quiet");
        // A click on a row of a new panel; whether it offers Back, and what that brings back.
        (bool Offered, IDeviceSnapshot? Start) Pick()
        {
            var view = new PresetPanelView(source, () => { }, _ => { });
            typeof(PresetPanelView).GetMethod("Pick", Flags)!.Invoke(view, [quiet]);
            return (((PanelButton)typeof(PresetPanelView).GetField("_back", Flags)!.GetValue(view)!).IsVisible,
                (IDeviceSnapshot?)typeof(PresetPanelView).GetField("_start", Flags)!.GetValue(view));
        }

        Gain(0.6f);
        source.Apply(source.Saved().Single(e => e.Name == "Loud"));
        var (offered, start) = Pick();
        check(Holds(0.2f) && offered, "C a plug-in's preset loads and Back is offered");
        if (start is not null) source.Restore(start);
        check(Holds(0.6f) && source.Title == "Loud", $"C Back restores the plug-in's state and name ({source.Title})");

        Gain(0);
        string failure = "";
        try { (offered, start) = Pick(); }
        catch (TargetInvocationException e) { failure = e.InnerException!.Message; }
        check(failure == "" && Holds(0.2f) && !offered && source.Title == "Quiet",
            $"C a plug-in that refuses to save its state still takes a preset, without Back ({failure}{source.Title})");
        engine.Tracks.Remove(track);
    }

    private static string? NativeBuild()
    {
        for (var at = new DirectoryInfo(AppContext.BaseDirectory); at is not null; at = at.Parent)
            if (Directory.Exists(Path.Combine(at.FullName, "src", "native", "nota.engine", "build")))
                return Path.Combine(at.FullName, "src", "native", "nota.engine", "build");
        return null;
    }

    private static DeviceAddress? Controllers(Control c) => Nota.App.Controllers.ControllerFocusOverlay.GetCardAddress(c);

    private static IPresetSource Source(DeviceChainView chain, Track track)
    {
        var services = (PresetServices)typeof(DeviceChainView).GetProperty("PresetServices", Flags)!.GetValue(chain)!;
        var label = new Label();
        return new DevicePresets(services, track, PresetSurfaceKind.Instrument, -1, track.Devices.InstrumentKind, null, () => label, () => { });
    }

    private sealed class Label : IPresetLabel
    {
        public string Preset { get; set; } = "";
        public string PresetId { get; set; } = "";
    }

    // Every built-in device: change its sound, try two presets, go back. Each parameter, the state
    // behind the parameters, the preset's name and its " *" have to be what they were.
    private static void Sounds(Action<bool, string> check, Engine engine, UserPresets user)
    {
        var factory = App.Services.GetRequiredService<IFactoryPresets>();
        var samples = App.Services.GetRequiredService<Nota.Application.Samples.SampleProvenance>();
        var services = new PresetServices(factory, engine.Mixer, engine.History, samples, user, _ => { });
        int tried = 0;
        var without = new List<string>();
        var hidden = new HashSet<string>();
        foreach (var surface in Enum.GetValues<PresetSurfaceKind>())
            foreach (int kind in factory.All().Where(p => p.IsMidiEffect == (surface == PresetSurfaceKind.MidiEffect) && p.IsInstrument == (surface == PresetSurfaceKind.Instrument))
                         .Select(p => p.BuiltinKind).Distinct().ToArray())
            {
                var track = engine.Tracks.AddInstrument(InstrumentKind.Synth);
                var d = track.Devices;
                int index = surface == PresetSurfaceKind.Instrument ? -1 : 0;
                bool made = surface switch
                {
                    PresetSurfaceKind.Instrument => d.InstrumentKind == kind || d.TrySetBuiltinInstrument(kind),
                    PresetSurfaceKind.MidiEffect => d.AddMidiEffect(kind) >= 0,
                    _ => d.AddAudioEffect(kind) is not null,
                };
                string name = $"{surface} {kind} {(surface == PresetSurfaceKind.MidiEffect ? d.GetMidiEffectName(0) : d.GetAudioEffectName(index))}";
                if (!made) { check(false, $"B {name} could not be added"); continue; }
                int Count() => surface switch { PresetSurfaceKind.Instrument => d.GetPluginParameterCount(-1), PresetSurfaceKind.MidiEffect => d.GetMidiEffectParameterCount(0), _ => d.GetAudioEffectParameterCount(0) };
                float Get(int i) => surface switch { PresetSurfaceKind.Instrument => d.GetPluginParameter(-1, i), PresetSurfaceKind.MidiEffect => d.GetMidiEffectParameter(0, i), _ => d.GetAudioEffectParameter(0, i) };
                void Set(int i, float v) { if (surface == PresetSurfaceKind.Instrument) d.SetPluginParameter(-1, i, v); else if (surface == PresetSurfaceKind.MidiEffect) d.SetMidiEffectParameter(0, i, v); else d.SetAudioEffectParameter(0, i, v); }
                (string, long) Source() => surface == PresetSurfaceKind.Instrument ? (d.InstrumentKind == MosaicModel.Kind ? track.GetMosaicProgram() : "", d.InstrumentKind == 10 && track.TryGetGrainInfo(out var g) ? g.SampleId : 0) : ("", 0);
                byte[] State() => surface switch { PresetSurfaceKind.Instrument => d.GetPluginState(-1), PresetSurfaceKind.MidiEffect => d.GetMidiEffectState(0), _ => d.GetAudioEffectState(0) ?? [] };
                var label = new Label();
                IPresetSource Bind() => new DevicePresets(services, track, surface, index, kind, null, () => label, () => { });
                var source = Bind();
                var presets = source.Listed.Where(e => e.Origin == PresetOrigin.Factory).ToArray();
                if (presets.Length == 0) continue;
                // From a device as it was added: everything a preset brings has to go again, or no Back is offered.
                var fresh = (Enumerable.Range(0, Count()).Select(Get).ToArray(), State(), Source());
                if (source.Snapshot() is { } untouched)
                    foreach (var preset in presets.Take(5))
                    {
                        source.Apply(preset);
                        if (!untouched.CanRestore) { hidden.Add(name); engine.History.Undo(); source = Bind(); continue; }
                        source.Restore(untouched);
                        if (!Enumerable.Range(0, Count()).Select(Get).SequenceEqual(fresh.Item1) || !State().AsSpan().SequenceEqual(fresh.Item2) || Source() != fresh.Item3 || source.Title != "")
                            check(false, $"B {name}: Back restores the untouched device after {preset.Name} ({State().Length}/{fresh.Item2.Length}, {Source()} / {fresh.Item3}, \"{source.Title}\")");
                    }
                source.Apply(presets[0]);
                // Move a few parameters by hand: every third, a little.
                for (int i = 0; i < Count(); i += 3) { float v = Get(i); Set(i, v > 0.5f ? v - 0.11f : v + 0.11f); }
                var values = Enumerable.Range(0, Count()).Select(Get).ToArray();
                byte[] state = State();
                bool modified = source.IsModified;
                var start = source.Snapshot();
                if (start is null) { without.Add(name); engine.Tracks.Remove(track); continue; }
                foreach (var preset in presets.Skip(1).Take(2)) source.Apply(preset);
                source.Restore(start);
                var now = Enumerable.Range(0, Count()).Select(Get).ToArray();
                int off = now.Length != values.Length ? -2 : Enumerable.Range(0, now.Length).FirstOrDefault(i => Math.Abs(now[i] - values[i]) > 1e-4f, -1);
                bool same = off == -1 && State().AsSpan().SequenceEqual(state) && source.Title == presets[0].Title && source.IsModified == modified;
                if (!same) check(false, $"B {name}: Back restores the sound (parameter {off}: {(off >= 0 ? $"{values[off]} → {now[off]}" : "")}, state {State().Length}/{state.Length} {State().AsSpan().SequenceEqual(state)}, \"{source.Title}\", {source.IsModified}/{modified})");
                tried++;
                engine.Tracks.Remove(track);
            }
        check(tried > 40, $"B Back restores every parameter on {tried} built-in devices");
        check(without.All(n => n.Contains(" 12 ", StringComparison.Ordinal)), $"B only Nota Rhythm has no Back ({string.Join(", ", without)})");
        check(hidden.SetEquals(["Instrument 10 Nota Grain"]), $"B only an untouched Nota Grain hides Back once a sample is loaded ({string.Join(", ", hidden)})");
        engine.History.Clear();
    }

    private static void Racks(Action<bool, string> check, Engine engine, UserPresets user)
    {
        var services = new PresetServices(App.Services.GetRequiredService<IFactoryPresets>(), engine.Mixer, engine.History,
            App.Services.GetRequiredService<Nota.Application.Samples.SampleProvenance>(), user, _ => { });
        var kits = App.Services.GetRequiredService<IDrumKits>();
        var track = engine.Tracks.AddInstrument(InstrumentKind.Synth);
        track.Devices.TrySetBuiltinInstrument(4);
        var label = new Label();
        var own = new CardPresets(DeviceChainView.KitEntries(kits), () => track.IsAvailable ? kits.Identify(track) : "", id =>
        {
            kits.LoadInto(track, engine.History, services.Samples, id, out string warn);
            return warn;
        });
        IPresetSource source = new DevicePresets(services, track, PresetSurfaceKind.Instrument, -1, 4, own, () => label, () => { });
        source.Apply(source.Listed[0]);
        string first = source.Title;
        byte[] state = track.Devices.GetPluginState(-1);
        var start = source.Snapshot();
        source.Apply(source.Listed[1]);
        check(source.IsAvailable && source.Title == source.Listed[1].Title && start is { CanRestore: true }, $"R a kit loads and stays the same device ({source.Title})");
        source.Restore(start!);
        check(source.Title == first && track.Devices.GetPluginState(-1).AsSpan().SequenceEqual(state) && kits.Identify(track) == source.Listed[0].Id,
            $"R Back brings the first kit back ({source.Title})");
        engine.Tracks.Remove(track);

        // A device in a chain: its parameters are all of its sound.
        var rackTrack = engine.Tracks.AddInstrument(InstrumentKind.Synth);
        rackTrack.Devices.TrySetBuiltinInstrument(3);
        while (rackTrack.Rack.ChainCount < 1) rackTrack.Rack.AddChain(6);
        var target = rackTrack.Rack.GetChainInstrumentTarget(0)!;
        var instrument = target.Instrument!;
        int volt = target.BuiltinKind!.Value;
        var entries = PresetEntry.Factory(services.Factory, PresetSurfaceKind.Instrument, volt).ToArray();
        string slot = "check:0";
        IPresetSource inChain = new ChainPresets(slot, entries, () => target.IsAvailable,
            id => services.Factory.ApplyRackInstrumentInPlace(instrument, engine.History, services.Samples, id), _ => { }, () => { }, user)
        { Sound = () => new ParameterSnapshot(target, ChainPresets.LoadedIn(slot), i => !InstrumentView.IsViewParam(instrument.GetParameterId(i)), values => instrument.Edit().WriteParameters(values)) };
        float[] Values() => [.. Enumerable.Range(0, target.ParameterCount).Select(i => target.TryGetParameter(i, out float v) ? v : -1)];
        target.TrySetParameter(1, 0.42f);
        var values = Values();
        var sound = inChain.Snapshot()!;
        inChain.Apply(entries.Last(e => e.Origin == PresetOrigin.Factory));
        bool moved = !Values().SequenceEqual(values);
        inChain.Restore(sound);
        check(moved && Values().SequenceEqual(values) && inChain.Title == "", $"R Back in a rack chain restores every parameter ({inChain.Title})");
        engine.History.Undo();
        check(target.IsAvailable && !Values().SequenceEqual(values), "R and is one undo step");

        // A preset loaded again over changes a chain cannot report: Back has to offer them.
        inChain.Apply(entries.Last(e => e.Origin == PresetOrigin.Factory));
        target.TrySetParameter(1, 0.31f);
        values = Values();
        var again = new PresetPanelView(inChain, () => { }, _ => { });
        typeof(PresetPanelView).GetMethod("Pick", Flags)!.Invoke(again, [entries.Last(e => e.Origin == PresetOrigin.Factory)]);
        var back = (PanelButton)typeof(PresetPanelView).GetField("_back", Flags)!.GetValue(again)!;
        check(back.IsVisible && !Values().SequenceEqual(values), "R loading the same preset again in a chain offers Back");

        // What an open panel asks again and again reads no files.
        var files = new CountingLibrary();
        IPresetSource asked = new ChainPresets("check:1", entries, () => true, _ => "", _ => { }, () => { },
            new UserPresets(files, user.Store, App.Services!.GetRequiredService<IBrowserLibrary>(), App.Services!.GetRequiredService<ISettingsService>()),
            new PresetTarget(PresetSurfaceKind.Instrument, volt), _ => "");
        asked.Apply(new PresetEntry("saved.notapreset", "Saved", "", PresetOrigin.User));
        string holds = asked.Holds;
        check(holds == "saved.notapreset" && files.Reads == 0 && asked.Title == "" && files.Reads > 0, $"R following a loaded preset reads no files ({holds}, {files.Reads})");

        // An effect in a chain, through the window's own presets.
        int added = rackTrack.Rack.AddChainDevice(0, 0);
        var context = new DeviceCardContext(rackTrack.Id, _ => { }, () => { }, (_, _, _, _) => { }, _ => { }, _ => { }, () => 0, _ => { },
            _ => { }, () => { }, () => { }, _ => { }, () => { }, services.Factory, targetTrack: rackTrack, tracks: engine.Tracks, mixer: engine.Mixer, history: engine.History, samples: services.Samples, userPresets: user);
        var effect = rackTrack.Rack.GetChainDeviceTarget(0, 0)!;
        var effectPresets = (IPresetSource)typeof(RackCardView).GetMethod("DevicePresets", Flags)!.Invoke(new RackCardView(context),
            [new InstrumentRackAccess(rackTrack.Rack), 0, 0, 0, effect])!;
        float[] Effect() { var t = rackTrack.Rack.GetChainDeviceTarget(0, 0)!; return [.. Enumerable.Range(0, t.ParameterCount).Select(i => t.TryGetParameter(i, out float v) ? v : -1)]; }
        var clean = Effect();
        var untouched = effectPresets.Snapshot()!;
        effectPresets.Apply(effectPresets.Listed.Last());
        var tried = Effect();
        effectPresets.Restore(untouched);
        check(effect.IsAvailable && !tried.SequenceEqual(clean) && Effect().SequenceEqual(clean), $"R Back restores an effect in a chain ({added}, {effect.IsAvailable})");
        engine.Tracks.Remove(rackTrack);
    }

    private sealed class CountingLibrary : IPresetLibrary
    {
        public int Reads { get; private set; }
        public IReadOnlyList<PresetInfo> List(string folder) { Reads++; return []; }
    }
}
