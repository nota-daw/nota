// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// K1–K3 (#1247, 013): menu and palette run one set of commands. K1: what the menu offers on
// this host, the palette offers, and nothing the host withholds. K2: an enabled command does
// the same from either. K3: a focused text field keeps its own editing keys. Runs a host
// without an in-window menu key (macOS: the menu lives in the system bar).

using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application.Palette;
using Nota.Presentation;

internal static class CommandsChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    internal static void Run(Action<bool, string> check, Action pump)
    {
        bool menuKey = MainWindow.HasMenuKey;
        MainWindow.HasMenuKey = false;
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        track.Clips.AddMidi(0, 4);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        pump();
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, Flags)!.GetValue(window)!;
        object? Call(string name, params object?[] args) => typeof(MainWindow).GetMethod(name, Flags)!.Invoke(window, args);
        var menu = Field<Dictionary<string, NativeMenuItem>>("_menuItems");
        var registry = Field<CommandRegistry>("_commands");
        PaletteContext Context() => (PaletteContext)Call("SnapshotContext", [null])!;
        var actions = Field<PaletteIndex>("_paletteIndex").Items.Where(i => i.Kind == PaletteKind.Action && i.Payload is string)
            .ToDictionary(i => (string)i.Payload!);
        bool Offered(string id) => actions.ContainsKey(id) && ((Availability)Call("ActionAvailability", id, Context())!).Ok;

        // ---- K1: one eligibility for both
        var missing = menu.Keys.Where(id => registry.Get(id) is { HideInPalette: false } && !actions.ContainsKey(id)).ToList();
        check(menu.Count > 40 && missing.Count == 0,
            $"K1 Every command in the menu is in the palette ({menu.Count} menu commands; missing: {(missing.Count == 0 ? "none" : string.Join(", ", missing))})");
        check(!menu.ContainsKey("view.menuBar") && !Offered("view.menuBar"),
            $"K1 A command this host withholds is in neither (menu: {menu.ContainsKey("view.menuBar")}, palette: {Offered("view.menuBar")})");

        // ---- K2: same effect from either. The macOS app menu runs registered commands too.
        var appItems = NativeMenu.GetMenu(Avalonia.Application.Current!)!.Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator).ToList();
        var timeline = window.FindControl<ArrangementView>("Timeline")!;
        bool meter = timeline.ShowMeterTrack, settingMeter = vm.Settings.Current.ArrangementShowMeterTrack;
        foreach (var (id, read) in new (string, Func<bool>)[]
                 {
                     ("transport.metronome", () => vm.Transport.MetronomeOn),
                     ("edit.lockEnvelopes", () => engine.Tracks.AutomationLock),
                     ("view.toggleMeterTrack", () => timeline.ShowMeterTrack),
                     ("transport.loopRecordMode", () => vm.Transport.LoopRecordReplace),
                 })
        {
            bool start = read();
            int ran = 0;
            void Count(string r) { if (r == id) ran++; }
            registry.Ran += Count;
            ((INativeMenuItemExporterEventsImplBridge)menu[id]).RaiseClicked();
            pump();
            bool byMenu = read();
            bool offered = Offered(id);
            Call("ApplyPaletteItem", actions[id], ApplyMode.Default, Context());
            pump();
            bool byPalette = read();
            registry.Ran -= Count;
            check(byMenu != start && offered && byPalette == start && ran == 2,
                $"K2 {id}: the menu turns it {(byMenu ? "on" : "off")}, the palette back {(byPalette ? "on" : "off")} ({ran} registry runs)");
        }
        timeline.ShowMeterTrack = meter;
        vm.Settings.Current.ArrangementShowMeterTrack = settingMeter;
        vm.Settings.Save();

        // ---- K3: a focused text field keeps its editing keys
        var field = window.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.IsEnabled);
        int Clips() { int n = 0; while (track.Clips.TryGetSnapshot(n, out _)) n++; return n; }
        int clips = Clips(), tracks;
        engine.Tracks.AddAudio();   // something the project could undo
        tracks = engine.Tracks.Count;
        field.Focus();
        pump();
        field.Text = "";
        window.KeyTextInput("ab");
        pump();
        // The field's own keys follow the platform's hotkeys (the headless platform's on every OS);
        // the app's command keys use ⌘ on macOS. Both must leave the project alone.
        var keys = Avalonia.Application.Current!.PlatformSettings!.HotkeyConfiguration.CommandModifiers;
        var mod = (keys.HasFlag(KeyModifiers.Meta) ? RawInputModifiers.Meta : 0) | (keys.HasFlag(KeyModifiers.Control) ? RawInputModifiers.Control : 0);
        var app = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        window.KeyPressQwerty(PhysicalKey.A, mod);
        pump();
        bool selectedText = field.SelectionStart == 0 && field.SelectionEnd == 2 && timeline.SelectionCount == 0;
        window.KeyPressQwerty(PhysicalKey.A, app);
        window.KeyPressQwerty(PhysicalKey.Z, mod);
        window.KeyPressQwerty(PhysicalKey.Z, app);
        pump();
        bool undoText = engine.Tracks.Count == tracks && timeline.SelectionCount == 0;
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        pump();
        bool typed = !vm.Transport.IsPlaying && Clips() == clips;
        check(field.IsFocused && selectedText && undoText && typed,
            $"K3 A focused text field keeps select all, undo, delete and space (text \"{field.Text}\", clips selected {timeline.SelectionCount}, tracks {engine.Tracks.Count}/{tracks}, playing {vm.Transport.IsPlaying})");

        // ---- K2: a click in the macOS app menu runs its registered command once. The handlers
        // are swapped for counters so About, Settings and the update check don't open.
        var lifetime = new Avalonia.Controls.ApplicationLifetimes.ClassicDesktopStyleApplicationLifetime { MainWindow = window };
        // Avalonia refuses a lifetime after start-up; the headless app has none, so set its field.
        var lifetimeField = typeof(Avalonia.Application).GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
            .First(f => f.FieldType == typeof(Avalonia.Controls.ApplicationLifetimes.IApplicationLifetime));
        var previous = lifetimeField.GetValue(Avalonia.Application.Current);
        lifetimeField.SetValue(Avalonia.Application.Current, lifetime);
        var appRuns = new List<string>();
        var appIds = appItems.Select(Commands.GetId).ToList();
        foreach (var id in appIds.OfType<string>()) registry.Bind(id, (_, _) => appRuns.Add(id));
        foreach (var item in appItems) ((INativeMenuItemExporterEventsImplBridge)item).RaiseClicked();
        pump();
        lifetimeField.SetValue(Avalonia.Application.Current, previous);
        check(appItems.Count == 3 && appRuns.SequenceEqual(appIds.OfType<string>()) && appIds.All(id => id is not null),
            $"K2 Each app menu click runs its registered command once ({string.Join(", ", appRuns)})");
        MainWindow.HasMenuKey = menuKey;
    }
}
