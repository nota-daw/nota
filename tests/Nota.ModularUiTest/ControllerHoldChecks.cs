// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A hardware control event reaches one owner (#1247, 050): MIDI Learn, then a pin, then the profile's
// role. A button that holds a Gate clip lets go of it once, also when the button itself goes away.

using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.App.Controllers;
using Nota.Application.Controllers;
using Nota.Engine;

internal static class ControllerHoldChecks
{
    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        Order(Check);
        Holds(Check);
        Again(Check);
        Rows(Check);
        Window(Check);
        return ran;
    }

    private static void Order(Action<bool, string> check)
    {
        using var r = new Rig();
        r.Press(true);
        check(r.IsPlaying && r.PlayingSlot == -1, "a control with nothing of its own follows its profile's role");
        r.Press(false); r.Stop();

        r.Pin();
        r.Press(true);
        check(!r.IsPlaying && r.PlayingSlot == 0, $"a pinned control drives its pin instead of its role ({r})");
        r.Press(false); r.Stop();

        r.Learn.SelectForLearn(new MidiBinding(r.Slot(1), "Clip 2"));
        r.Tick();
        r.Press(true);
        check(!r.IsPlaying && r.PlayingSlot == -1 && r.Learn.Pending is null && r.Learn.Mappings.Count == 1,
            $"the press that is learned binds and does nothing else ({r})");
        r.Press(false); r.Tick();

        long events = r.Learn.EventCount;
        r.Press(true);
        check(!r.IsPlaying && r.PlayingSlot == 1 && r.Learn.EventCount == events + 1, $"a learned control drives its mapping, once ({r})");
        r.Press(false);
        check(r.PlayingSlot == -1, "and its release stops the Gate clip");
    }

    // Each way a held button can go away, for a mapping and for a pin.
    private static void Holds(Action<bool, string> check)
    {
        foreach (var (name, pinned, end) in new (string, bool, Action<Rig>)[]
        {
            ("a pinned button going up", true, r => r.Press(false)),
            ("unplugging the pinned controller", true, r => r.Unplug()),
            ("switching the pinned controller off", true, r => r.Service.SetChoice(r.Uid, null, enabled: false)),
            ("giving the control another pin", true, r => r.Pin(1)),
            ("learning another control meanwhile", true, r => { r.Learn.SelectForLearn(new MidiBinding(r.Slot(2), "Clip 3")); r.Press(false); }),
            ("a mapped button going up", false, r => r.Press(false)),
            ("unplugging the mapped controller", false, r => r.Unplug()),
            ("removing the mapping", false, r => r.Learn.RemoveMapping(r.Learn.Mappings[0])),
            ("removing the mapping by its place", false, r => r.Learn.RemoveMappingAt(0)),
            ("clearing the mappings", false, r => r.Learn.Clear()),
            ("inverting the mapping", false, r => r.Learn.SetMappingRange(0, 0, 1, invert: true)),
            ("learning the clip on a gamepad button", false, r =>
            {
                r.Learn.SelectForLearn(new MidiBinding(r.Slot(0), "Clip 1"));
                r.Learn.HandleGamepadButton(3, true);
            }),
        })
        {
            using var r = new Rig();
            if (pinned) r.Pin(); else r.Map();
            r.Press(true);
            int during = r.PlayingSlot;
            end(r);
            r.Tick(); r.Render();
            check(during == 0 && r.PlayingSlot == -1, $"{name} lets go of the clip ({during}, {r.PlayingSlot})");
        }

        using (var other = new Rig())
        {
            other.Pin();
            other.Press(true);
            int before = other.PlayingSlot;
            other.PinAnother(2);
            check(before == 0 && other.PlayingSlot == 0, $"pinning another control leaves the held clip playing ({before}, {other.PlayingSlot})");
            other.Press(false);
            check(other.PlayingSlot == -1, "and its release still stops it");
        }

        using var pad = new Rig();
        pad.Learn.SelectForLearn(new MidiBinding(pad.Slot(0), "Clip 1"));
        pad.Learn.HandleGamepadButton(3, true); pad.Learn.HandleGamepadButton(3, false);
        pad.Learn.HandleGamepadButton(3, true); pad.Render();
        int held = pad.PlayingSlot;
        pad.Learn.LetGo(MidiSourceKind.Gamepad); pad.Render();
        check(held == 0 && pad.PlayingSlot == -1, $"a gamepad that leaves lets go of the clip ({held}, {pad.PlayingSlot})");

        // Its last press is still unread, behind more than one batch, when it leaves.
        var queue = new Queue<GamepadButtonEdge>(Enumerable.Range(0, 40).Select(i => new GamepadButtonEdge(i % 2 == 0, 5, 0)).Append(new(true, 3, 0)));
        bool on = true;
        int handled = 0;
        var edges = new GamepadEdges(b => { int n = 0; while (n < b.Length && queue.TryDequeue(out b[n])) n++; return n; }, () => on,
            e => { handled++; pad.Learn.HandleGamepadButton(e.ButtonId, e.Pressed); }, () => pad.Learn.LetGo(MidiSourceKind.Gamepad));
        edges.PadLeft(); pad.Render();
        int left = pad.PlayingSlot;
        edges.Read(); pad.Render();
        check(queue.Count == 0 && left == -1 && pad.PlayingSlot == -1, $"a press still queued when the gamepad leaves does not start the clip again ({left}, {pad.PlayingSlot})");

        // Switched off, the driver goes on queuing: neither leaving nor switching it on again plays that back.
        edges.Read();
        pad.Learn.HandleGamepadButton(3, true); pad.Render();
        held = pad.PlayingSlot;
        (on, handled) = (false, 0);
        for (int i = 0; i < 40; i++) queue.Enqueue(new(i % 2 == 0, 3, 0));
        edges.PadLeft(); pad.Render();
        int off = handled;
        queue.Enqueue(new(true, 3, 0));
        edges.Read();
        on = true;
        edges.Read(); pad.Render();
        check(held == 0 && off == 0 && handled == 0 && pad.PlayingSlot == -1, $"a gamepad that is switched off only lets go ({held}, {off} and {handled} handled, {pad.PlayingSlot})");

        // The release of the press that taught the button may be lost the same way.
        pad.Learn.SelectForLearn(new MidiBinding(pad.Slot(0), "Clip 1"));
        pad.Learn.HandleGamepadButton(3, true);
        pad.Learn.HandleGamepadButton(3, true); pad.Render();
        held = pad.PlayingSlot;
        pad.Learn.HandleGamepadButton(3, false); pad.Render();
        check(held == 0 && pad.PlayingSlot == -1, $"a button whose first release was lost still lets go of the clip ({held}, {pad.PlayingSlot})");

        // A knob over half-way holds the clip, and what it sent last is still unread when it is unplugged.
        using var knob = new Rig();
        knob.Learn.SelectForLearn(new MidiBinding(knob.Slot(0), "Clip 1"));
        knob.Turn(0); knob.Tick();
        knob.Turn(100); knob.Tick(); knob.Render();
        int turned = knob.PlayingSlot;
        knob.Turn(110);
        knob.Unplug();
        check(turned == 0 && knob.PlayingSlot == -1, $"what an unplugged knob sent last does not start the clip again ({turned}, {knob.PlayingSlot})");

        using var once = new Rig();
        once.Map();
        once.Press(true); once.Unplug(); once.Launch(0);
        once.Press(false); once.Tick(); once.Render();
        check(once.PlayingSlot == 0, "a late release after the controller left does not stop the clip again");
    }

    // The next press of the same button counts, wherever the last one ended.
    private static void Again(Action<bool, string> check)
    {
        foreach (bool pinned in new[] { true, false })
        {
            using var r = new Rig();
            if (pinned) r.Pin(); else r.Map();
            r.Press(true); r.Unplug(); r.Stop(); r.Plug();
            r.Press(true);
            check(r.PlayingSlot == 0, $"after it is plugged in again the first press of a {(pinned ? "pinned" : "mapped")} button counts ({r.PlayingSlot})");
        }
    }

    // A scene is added above the clip, or its own is deleted, while a button holds it.
    private static void Rows(Action<bool, string> check)
    {
        foreach (bool pinned in new[] { true, false })
        {
            string name = pinned ? "pinned" : "mapped";
            using var r = new Rig();
            if (pinned) r.Pin(); else r.Map();
            r.Press(true);
            r.InsertAbove();
            int moved = r.PlayingSlot;
            r.Press(false);
            check(moved == 1 && r.PlayingSlot == -1, $"a {name} button lets go of a clip whose row moved ({moved}, {r.PlayingSlot})");
            r.Launch(1);
            r.Press(true);
            check(r.PlayingSlot == -1, $"its next press goes to the row it points at, which is empty now and stops the track ({r.PlayingSlot})");
        }
    }

    // The Session grid tells the services in the real window.
    private static void Window(Action<bool, string> check)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var vm = App.Services.GetRequiredService<Nota.Presentation.MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        engine.Session.SetLaunchQuantization(0);
        engine.Session.AddMidiClip(track, 0);
        engine.Session.SetNotes(track, 0, [new MidiNote(60, 0, 1, 0.8f)]);
        if (engine.Session.TryGetClipProps(track, 0, out var p)) engine.Session.SetClipProps(track, 0, p with { LaunchMode = (int)SessionLaunchMode.Gate });
        var window = new MainWindow { DataContext = vm };
        window.Show();
        var learn = App.Services.GetRequiredService<MidiLearnService>();
        var session = (SessionView)typeof(MainWindow).GetField("_session", flags)!.GetValue(window)!;
        int Playing() { engine.RenderOffline(new float[1024], 512, 48000); return engine.Session.GetPlayingSlot(track); }
        learn.SelectForLearn(new MidiBinding(MidiTarget.SessionSlotLaunch(track.Id, 0), "Clip 1"));
        learn.HandleGamepadButton(3, true); learn.HandleGamepadButton(3, false);
        learn.HandleGamepadButton(3, true);
        int before = Playing();
        session.Launches.MoveScene(0, 1);
        int moved = Playing();
        learn.HandleGamepadButton(3, false);
        check(before == 0 && moved == 1 && Playing() == -1, $"in the window, a held clip dragged to another row stops with its button ({before}, {moved}, {Playing()})");
        learn.Clear();
        window.Close();
    }

    private sealed class Rig : IDisposable
    {
        private const string Port = "Hold Test";
        private const byte Note = 40;
        private readonly Engine _engine = new();
        private readonly string _folder = Directory.CreateTempSubdirectory("nota-holds").FullName;
        private readonly Track _track;
        private readonly ControllerOverrides _overrides;
        private int _source;
        internal readonly MidiLearnService Learn;
        internal readonly ControllerService Service;

        internal Rig()
        {
            _engine.Audio.Stop();
            _track = _engine.Tracks.AddInstrument();
            _engine.Session.SetLaunchQuantization(0);
            while (_engine.Session.SceneCount < 3) _engine.Session.AddScene();
            for (int s = 0; s < 3; s++)
            {
                _engine.Session.AddMidiClip(_track, s);
                _engine.Session.SetNotes(_track, s, [new MidiNote(60 + s, 0, 1, 0.8f)]);
                if (_engine.Session.TryGetClipProps(_track, s, out var p)) _engine.Session.SetClipProps(_track, s, p with { LaunchMode = (int)SessionLaunchMode.Gate });
            }
            File.WriteAllText(Path.Combine(_folder, "hold.json"), """
                { "format": 1, "id": "test.hold", "name": "Hold Test", "protocol": "generic", "match": { "portNames": ["^Hold Test$"] },
                  "controls": [ { "role": "play", "message": "note", "channel": 1, "number": 40 } ] }
                """);
            _overrides = new ControllerOverrides(Path.Combine(_folder, "overrides.json"));
            var applier = new ControlApplier(_engine);
            Learn = new MidiLearnService(_engine.Tracks, _engine.Midi, _engine.Session, applier);
            Service = new ControllerService(_engine.Tracks, _engine.Midi, _engine.Transport, _engine.Recorder, _engine.Mixer, applier,
                new FixtureSettings(), _folder) { Overrides = _overrides };
            Service.AttachLearn(Learn);
            Plug();
        }

        internal string Uid => Service.Controllers.First(c => c.Name == Port).Uid;
        internal bool IsPlaying => _engine.Transport.IsPlaying && PlayingSlot == -1;
        internal int PlayingSlot => _engine.Session.GetPlayingSlot(_track);
        internal MidiTarget Slot(int scene) => MidiTarget.SessionSlotLaunch(_track.Id, scene);

        internal void Plug()
        {
            _source = _engine.Midi.AddTestPort(Port);
            Service.Tick(); Service.RescanNow();
            for (int i = 0; i < 40 && Service.Controllers.First(c => c.Name == Port).Stage != ControllerStage.Active; i++) { Thread.Sleep(20); Service.Tick(); }
            Tick();
        }

        internal void Unplug() { _engine.Midi.RemoveTestPort(Port); Service.RescanNow(); Tick(); Render(); }

        internal void Pin(int scene = 0)
        {
            var c = Service.Controllers.First(x => x.Name == Port);
            Service.PinControl(c, c.Profile!.Controls[0], Slot(scene));
            Tick();
        }

        // A control the port does not have, so only the pins change.
        internal void PinAnother(int scene)
        {
            _overrides.Pin("test.hold", "note:1:99", "Other", ControllerService.Store(Slot(scene)));
            Tick(); Render();
        }

        internal void Map()
        {
            Learn.SelectForLearn(new MidiBinding(Slot(0), "Clip 1"));
            Tick(); Press(true); Press(false); Tick();
        }

        internal void Press(bool down) { _engine.Midi.TryInjectTestMessage(_source, [(byte)(down ? 0x90 : 0x80), Note, (byte)(down ? 100 : 0)]); Tick(); Render(); }
        // A control the profile does not name: only MIDI Learn hears it.
        internal void Turn(int value) => _engine.Midi.TryInjectTestMessage(_source, [0xB0, 20, (byte)value]);
        internal void InsertAbove()
        {
            _engine.Session.InsertScene(0);
            Learn.RowsMoved(row => row + 1);
            Service.RowsMoved(row => row + 1);
            Render();
        }

        internal void Launch(int scene) { _engine.Session.LaunchSlot(_track, scene); Render(); }
        internal void Stop() { _engine.Session.StopSlot(_track); _engine.Transport.Stop(); Render(); }
        internal void Tick() { Service.Tick(); Learn.Tick(); }
        internal void Render() => _engine.RenderOffline(new float[1024], 512, 48000);
        public override string ToString() => $"transport {_engine.Transport.IsPlaying}, slot {PlayingSlot}, mappings {Learn.Mappings.Count}";
        public void Dispose() { _engine.Dispose(); Directory.Delete(_folder, true); }
    }

    private sealed class FixtureSettings : Nota.Application.ISettingsService
    {
        public Nota.Application.Settings Current { get; } = new();
        public event Action? Changed { add { } remove { } }
        public void Save() { }
        public string ResolvedSamplesFolder() => "";
        public string ResolvedProjectsFolder() => "";
        public string PresetsFolder() => "";
    }
}
