// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the window does with an edit made outside it — by an MCP client, the Assistant or a script,
// and by a phone (#1247, 053): each view on screen is refreshed once, and nothing arrives from a
// service that is off or after the window closed.

using Nota.Application.Remote;
using System.Collections.Specialized;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application.Tools;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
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
        var phone = (IRemoteHost)typeof(MainWindow).GetField("_phoneHost", Private)!.GetValue(window)!;
        Action refresh = phone.Refresh;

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

        // ---- what a phone sees and does here
        phone.SelectTrack(other.Id);
        pump();
        check(phone.SelectedTrackId == other.Id && timeline.SelectedTrackId == other.Id, $"a phone selects a track ({phone.SelectedTrackId})");
        phone.SelectTrack(track.Id);
        pump();
        check(phone.SelectedTrackId == track.Id, "and the first one again");
        Show("Arrangement");
        check(phone.SessionSelection == RemoteSessionSelection.None, "a hidden Session has no selection for the phone");
        bool loop = vm.Transport.LoopOn;
        phone.SetLoop(!loop);
        check(vm.Transport.LoopOn == !loop && phone.LoopOn == !loop, "the phone's loop switch turns the transport's");
        phone.SetLoop(loop);
        check(ReferenceEquals(phone.Appearance, phone.Appearance), "the same colours until the theme changes");
        int tracks = engine.Tracks.Count;
        engine.Tracks.AddInstrument();
        bool phoneUndid = phone.Undo();
        check(phoneUndid && engine.Tracks.Count == tracks, $"undo from a phone ({engine.Tracks.Count} of {tracks} tracks)");
        pump();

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

        // ---- an edit that shifts the clips: each open editor stays with its own
        PianoRollView? Roll() => (PianoRollView?)typeof(MainWindow).GetField("_editorRoll", Private)!.GetValue(window);
        string Open() => Roll() is { Clips.Clips.Count: > 0 } r ? $"clip {r.ActiveClip.ClipIndex}, notes {string.Join(",", r.SourceNotes.Select(n => n.Pitch))}" : "nothing";
        void Tool(Action edit) { edit(); outside.Refresh(); pump(); }
        void Fill(Track to)
        {
            while (to.Clips.TryGetSnapshot(0, out _)) to.Clips.Remove(0);
            for (int i = 0; i < 4; i++) to.Clips.SetNotes(to.Clips.AddMidi(i * 4, 4), [new MidiNote(60 + i, 0, 1, 0.8f)]);
            timeline.Refresh();
        }
        Fill(track);
        Call("OpenClipEditor", track.Id, 1);
        pump();
        Tool(() => track.Clips.Remove(0));
        check(Open() == "clip 0, notes 61", $"a tool removes the clip before the open one: {Open()}");
        Roll()!.ShowPreview([new MidiNote(72, 0, 1, 0.8f)]);
        pump();
        Tool(() => { track.Clips.AddMidi(20, 4); track.Clips.Remove(0); });
        string held = string.Join(" ", Enumerable.Range(0, 3).Select(i => string.Join(",", track.Clips.GetNotes(i).Select(n => n.Pitch))));
        check(Open() == "nothing" && held == "62 63 ", $"it removes the open one, a tool preview in it: {Open()}, clips hold {held}");
        Fill(track);
        Call("OpenClipEditor", track.Id, 2);
        pump();
        Roll()!.ShowPreview([new MidiNote(72, 0, 1, 0.8f)]);
        pump();
        Tool(() => track.Clips.Remove(0));
        held = string.Join(" ", Enumerable.Range(0, 3).Select(i => string.Join(",", track.Clips.GetNotes(i).Select(n => n.Pitch))));
        check(Open() == "clip 1, notes 62" && held == "61 62 63", $"a preview is taken out of its own clip: {Open()}, clips hold {held}");
        // One request to the Assistant is one step, and the window refreshes after each of its tools.
        Fill(track);
        Call("OpenClipEditor", track.Id, 3);
        pump();
        engine.History.BeginGroup();
        Tool(() => track.Clips.Remove(0));
        Tool(() => track.Clips.Remove(0));
        engine.History.EndGroup();
        string asked = Open();
        engine.History.Undo();
        Call("RefreshAfterUndoRedo");
        pump();
        string undone = Open();
        engine.History.Redo();
        Call("RefreshAfterUndoRedo");
        pump();
        check(asked == "clip 1, notes 63" && undone == "clip 3, notes 63" && Open() == asked,
            $"two removals in one step, undone and redone: {asked} -> {undone} -> {Open()}");
        // A step elsewhere, whose clip was drawn again since, is not part of the one undone.
        Fill(other);
        Fill(track);
        Tool(() => other.Clips.Remove(3));
        other.Clips.AddMidi(12, 4);
        timeline.Refresh();
        Call("OpenClipEditor", track.Id, 1);
        pump();
        Tool(() => track.Clips.Remove(0));
        asked = Open();
        engine.History.Undo();
        Call("RefreshAfterUndoRedo");
        pump();
        undone = Open();
        engine.History.Redo();
        Call("RefreshAfterUndoRedo");
        pump();
        check(asked == "clip 0, notes 61" && undone == "clip 1, notes 61" && Open() == asked,
            $"undone and redone with an older removal on another track: {asked} -> {undone} -> {Open()}");
        while (other.Clips.TryGetSnapshot(0, out _)) other.Clips.Remove(0);
        timeline.Refresh();
        var folder = engine.Tracks.AddGroup();
        engine.Tracks.SetGroup(track, folder);
        timeline.SetCollapsedGroups([folder.Id]);
        Fill(track);
        Call("OpenClipEditor", track.Id, 1);
        pump();
        Tool(() => track.Clips.Remove(0));
        check(Open() == "clip 0, notes 61", $"in a folded group too: {Open()}");
        timeline.SetCollapsedGroups([]);
        engine.Tracks.SetGroup(track, null);
        engine.Tracks.Remove(folder);

        // ---- a Session slot: the selection stays, and a cleared slot closes its editor
        engine.Session.AddMidiClip(track, 0);
        engine.Session.SetNotes(track, 0, [new MidiNote(60, 0, 1, 0.8f), new MidiNote(64, 1, 1, 0.8f)]);
        Call("OpenSessionClipEditor", track.Id, 0, true);
        pump();
        Part<HashSet<int>>(Roll()!, "_selection").Add(1);
        Tool(() => engine.Mixer.SetMasterVolume(0.9f));
        check(Roll()!.SelectionIndices.SequenceEqual([1]), $"a tool's edit elsewhere keeps the notes picked in a slot ({string.Join(",", Roll()!.SelectionIndices)})");
        Tool(() => engine.Session.SetNotes(track, 0, [new MidiNote(60, 0, 1, 0.8f), new MidiNote(64, 1, 1, 0.8f), new MidiNote(67, 2, 1, 0.8f)]));
        check(Roll()!.SourceNotes.Count == 3, $"and a note it writes into the slot shows ({Roll()!.SourceNotes.Count})");
        Tool(() => engine.Session.ClearSlot(track, 0));
        check(Roll() is null, "a slot a tool cleared leaves its editor");
        string wave = Path.Combine(Path.GetTempPath(), $"nota-external-{Guid.NewGuid():N}.wav");
        using (var writer = new WavWriter(wave, 48000, 1, WavBitDepth.Float32)) writer.WriteFrames(new float[4800], 4800);
        var sound = engine.Tracks.AddAudio();
        engine.Session.AddAudioFile(sound, 0, wave);
        timeline.Refresh();
        Call("OpenSessionClipEditor", sound.Id, 0, true);
        pump();
        object? Audio() => typeof(MainWindow).GetField("_audioEditor", Private)!.GetValue(window);
        bool opened = Audio() is not null;
        Tool(() => engine.Session.ClearSlot(sound, 0));
        check(opened && Audio() is null, "and so does an audio slot");
        engine.Tracks.Remove(sound);
        timeline.Refresh();
        try { File.Delete(wave); } catch (IOException) { }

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
        var mcp = services.GetRequiredService<IToolServer>();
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
