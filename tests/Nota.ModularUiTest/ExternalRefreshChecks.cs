// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the window does with an edit made outside it — by an MCP client, the Assistant or a script,
// and by a phone (#1247, 053): each view on screen is refreshed once, and nothing arrives from a
// service that is off or after the window closed.

using System.Collections.Specialized;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Engine;
using Nota.Presentation;

internal static class ExternalRefreshChecks
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    public static void Run(Action<bool, string> check, Action pump)
    {
        var services = App.Services;
        var settings = services.GetRequiredService<ISettingsService>();
        settings.Current.McpEnabled = settings.Current.RemoteEnabled = false;
        var vm = services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 800 };
        window.Show();
        pump();

        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, Private)!.GetValue(window)!;
        object? Call(string name, params object?[] args) => typeof(MainWindow).GetMethod(name, Private)!.Invoke(window, args);
        T Part<T>(object of, string name) => (T)of.GetType().GetField(name, Private)!.GetValue(of)!;
        void Show(string view) { Call("SetView", Enum.Parse(typeof(MainWindow).GetNestedType("MainView", Private)!, view)); pump(); }

        var timeline = Field<ArrangementView>("Timeline");
        var session = Field<SessionView>("_session");
        var modular = Field<ModularView>("_modular");
        var chain = Field<DeviceChainView>("_deviceChain");
        var mixer = Field<MixerView>("_mixer");

        // One clear of a view's row is one rebuild of it.
        var counts = new Dictionary<string, int>();
        void Count(string name) => counts[name] = counts.GetValueOrDefault(name) + 1;
        void CountClears(string name, Panel row) => row.Children.CollectionChanged += (_, e) =>
        {
            if (e.Action is NotifyCollectionChangedAction.Reset or NotifyCollectionChangedAction.Remove) Count(name);
        };
        var starting = timeline.RefreshStarting;
        timeline.RefreshStarting = () => { Count("arrangement"); starting?.Invoke(); };
        CountClears("session", Part<Panel>(session, "_headerRow"));
        CountClears("devices", Part<Panel>(chain, "_row"));
        CountClears("modular", Part<Panel>(modular, "_world"));
        mixer.StripsChanged += () => Count("mixer");
        string After(Action edit)
        {
            pump();
            counts.Clear();
            edit();
            pump();
            return string.Join(" ", counts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Key}×{c.Value}"));
        }

        var track = engine.Tracks.AddInstrument();
        var other = engine.Tracks.AddInstrument();
        int clip = track.Clips.AddMidi(0, 4);
        track.Clips.SetNotes(clip, [new MidiNote(60, 0, 1, 0.8f)]);
        timeline.Refresh();
        Call("ShowDevices", track.Id, false, true);
        pump();

        var outside = services.GetRequiredService<ArrangementRefresh>();
        // Found by name: this suite does not reference Nota.Remote (EngineInteropBoundary).
        var refresh = typeof(MainWindow).GetMethod("Nota.Remote.IRemoteHost.Refresh", Private)!.CreateDelegate<Action>(window);

        // ---- one refresh for each view on screen
        foreach (var (view, want) in new[] { ("Arrangement", "arrangement×1 devices×1"), ("Session", "arrangement×1 devices×1 session×1"), ("Modular", "arrangement×1 devices×1 modular×1") })
        {
            Show(view);
            string tool = After(outside.Refresh);
            check(tool == want, $"a tool's edit in {view}: {tool}");
        }
        foreach (var (view, want) in new[] { ("Arrangement", "arrangement×1 devices×1"), ("Session", "arrangement×1 devices×1 session×1") })
        {
            Show(view);
            string from = After(refresh);
            check(from == want, $"a phone's edit in {view}: {from}");
        }

        // ---- the Mixer follows the engine by itself, so a phone's edit must not take a fader from the hand on it
        Show("Arrangement");
        Call("DockMixer");
        pump();
        string withMixer = After(refresh);
        check(withMixer == "arrangement×1 devices×1", $"a phone's edit with the Mixer open: {withMixer}");
        track.SetVolume(0.25f);
        refresh();
        mixer.UpdateMeters();
        pump();
        check(MixerShows(mixer, track.Id, 0.25f), "and its fader shows what the phone set");

        // ---- an open clip shows what a tool wrote into it
        Call("OpenClipEditor", track.Id, clip);
        pump();
        var roll = Field<PianoRollView>("_editorRoll");
        check(roll.SourceNotes.Count == 1, $"the open clip has one note ({roll.SourceNotes.Count})");
        track.Clips.SetNotes(clip, [new MidiNote(60, 0, 1, 0.8f), new MidiNote(64, 1, 1, 0.8f)]);
        outside.Refresh();
        pump();
        roll = Field<PianoRollView>("_editorRoll");
        check(roll.SourceNotes.Count == 2, $"a tool's note shows in the open clip ({roll.SourceNotes.Count})");
        roll.ShowPreview([new MidiNote(72, 0, 1, 0.8f)]);
        outside.Refresh();
        pump();
        check(roll.Previewing && roll.SourceNotes.Count == 2, $"a tool preview stays open and unapplied ({roll.SourceNotes.Count} notes under it)");
        roll.CancelPreview();
        check(track.Clips.GetNotes(clip).Length == 2, "and cancelling it puts the notes back");
        track.Clips.Remove(clip);
        outside.Refresh();
        pump();
        check(typeof(MainWindow).GetField("_editorRoll", Private)!.GetValue(window) is not PianoRollView { Clips.Clips.Count: > 0 },
            "a clip a tool removed leaves its editor");

        // ---- Modular shows a device a tool added
        Show("Modular");
        modular.Show(track.Id);
        pump();
        int before = Part<Panel>(modular, "_world").Children.Count;
        track.Devices.AddAudioEffect(1);
        outside.Refresh();
        pump();
        int now = Part<Panel>(modular, "_world").Children.Count;
        check(now > before, $"a tool's device shows in Modular ({before} → {now})");
        Show("Arrangement");

        // ---- the device panel leaves a track a tool removed
        Call("ShowDevices", track.Id, false, true);
        pump();
        engine.Tracks.Remove(track);
        outside.Refresh();
        pump();
        check(chain.TrackId != track.Id, $"the device panel leaves a removed track (shows {(chain.TrackId == other.Id ? "the other one" : chain.TrackId)})");

        // ---- master volume set by a tool
        engine.Mixer.SetMasterVolume(0.5f);
        outside.Refresh();
        pump();
        check(Math.Abs(vm.Transport.MasterVolume - 0.5) < 1e-3, $"the master volume follows a tool ({vm.Transport.MasterVolume:0.00})");

        // ---- off at startup: nothing runs and nothing calls back
        var remote = services.GetRequiredService<RemoteService>();
        var mcp = services.GetRequiredService<McpService>();
        int changed = 0;
        void Changed() => changed++;
        remote.Changed += Changed;
        string off = After(() => { remote.ApplyAsync().Wait(2000); mcp.ApplyAsync().Wait(2000); });
        check(!remote.Running && !mcp.Running && changed == 0 && off == "", $"both services off: {changed} callbacks, refreshed: {(off == "" ? "nothing" : off)}");
        NetworkMoved(remote);
        Settle(pump, 1100);
        check(changed == 0, $"a network change with Remote off: {changed} callbacks");

        // ---- on, a phone's news reaches the window once
        settings.Current.RemotePort = FreePort();
        settings.Current.RemoteEnabled = true;
        remote.ApplyAsync().Wait(5000);
        pump();
        check(remote.Running && changed == 1, $"Remote starts with one callback ({changed})");
        changed = 0;
        string news = After(remote.RaiseChanged);
        check(changed == 1 && news == "arrangement×1", $"a phone comes or goes: {news}");

        // ---- closed: nothing is left to call
        dynamic hub = typeof(RemoteService).GetProperty("Hub")!.GetValue(remote)!;   // by name, as above
        remote.RaiseChanged();   // posted, but not run yet
        typeof(MainWindow).GetField("_closeConfirmed", Private)!.SetValue(window, true);
        counts.Clear();
        window.Close();
        pump();
        check(counts.Count == 0, $"news that arrives as the window closes refreshes nothing ({string.Join(" ", counts.Keys)})");
        string late = After(() => { outside.Refresh(); remote.RaiseChanged(); hub.Tick(); });
        check(late == "" && (object?)hub.Host is null, $"later news refreshes nothing ({late})");
        foreach (var name in new[] { "_scriptEventsTick", "_midiToolsTick" })
            check(typeof(MainWindow).GetField(name, Private)?.GetValue(window) is not DispatcherTimer { IsEnabled: true }, $"{name} is stopped");
        var left = WindowBindingChecks.Attached(window, vm);
        check(left.Count == 0, $"no service holds the window ({WindowBindingChecks.Show(left)})");
        remote.ShutdownAsync().Wait(5000);
        changed = 0;
        NetworkMoved(remote);
        Settle(pump, 1100);
        check(!remote.Running && changed == 0, $"a network change after shutdown: {changed} callbacks");
        remote.Changed -= Changed;
    }

    private static bool MixerShows(MixerView mixer, int track, float volume)
    {
        var syncs = (System.Collections.IDictionary)typeof(MixerView).GetField("_syncs", Private)!.GetValue(mixer)!;
        var sync = syncs[track]!;
        const BindingFlags any = Private | BindingFlags.Public;
        object? fader = sync.GetType().GetField("Fader", any)?.GetValue(sync) ?? sync.GetType().GetField("MeterFader", any)?.GetValue(sync);
        return fader?.GetType().GetProperty("Value", any)?.GetValue(fader) is { } v && Math.Abs(Convert.ToDouble(v) - volume) < 1e-3;
    }

    private static void Settle(Action pump, int ms)
    {
        for (long end = Environment.TickCount64 + ms; Environment.TickCount64 < end; Thread.Sleep(20)) pump();
    }

    private static void NetworkMoved(RemoteService remote)
    {
        var handler = typeof(RemoteService).GetMethod("OnNetworkChanged", Private)!;
        handler.Invoke(remote, new object?[handler.GetParameters().Length]);
    }

    private static int FreePort()
    {
        using var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        return ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
    }
}
