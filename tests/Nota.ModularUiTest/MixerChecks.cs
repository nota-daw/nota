// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Mixer in its two hosts (#1247, 048): Cue and send edits reach their track in either, and only a
// Mixer that can be seen reads meters and draws the Stereo Map, once per tick and per frame.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Engine;
using Nota.Presentation;

internal static class MixerChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        foreach (bool compact in new[] { false, true }) Edits(Check, pump, compact);
        Fade(Check, pump);
        SessionMaster(Check, pump);
        MapFrames(Check, pump);
        Hosts(Check, pump);
        return ran;
    }

    // Sends and Cue keys, in the panel, in a window, and after the tracks changed.
    private static void Edits(Action<bool, string> check, Action pump, bool compact)
    {
        using var r = new Rig(pump, compact);
        var (a, b, c) = (r.Tracks[0], r.Tracks[1], r.Tracks[2]);
        string kind = compact ? "compact" : "full";
        foreach (string host in new[] { "the panel", "its window", "the panel again" })
        {
            r.MoveTo(host == "its window" ? r.Floating : r.Docked);
            float before = b.GetSend(1);
            var others = (a.GetSend(1), c.GetSend(1), b.GetSend(0));
            r.DragSend(b, 1);
            check(b.GetSend(1) > before && others == (a.GetSend(1), c.GetSend(1), b.GetSend(0)),
                $"in {host}, a {kind} strip's send B changes that send of its track only ({before} → {b.GetSend(1)})");
            bool cued = b.IsCued;
            r.ClickCue(b);
            check(b.IsCued != cued && a.IsCued && !c.IsCued, $"in {host}, a {kind} strip's Cue key changes its track only");
            check(r.Lit(b) == b.IsCued, $"in {host}, the {kind} Cue key shows it");
        }
        b.SetCue(true); CueKey.NotifyChanged(); pump();
        check(r.Lit(b), $"a {kind} Cue key follows a change made elsewhere");
        r.MoveTo(null);
        b.SetCue(false); CueKey.NotifyChanged();
        r.MoveTo(r.Floating);
        check(!r.Lit(b), $"a {kind} Cue key shows a change made while the Mixer was hidden");

        // A track goes in the middle of a drag of the next one's send, before the next tick.
        float was = c.GetSend(0);
        r.DragSend(c, 0, () => r.Engine.Tracks.Remove([a.Id]));
        check(c.GetSend(0) > was && b.GetSend(0) == 0, $"a {kind} send drag stays on its track when another one goes");
        r.View.UpdateMeters(); pump();
        r.VolumeDrag(b, () => { r.Engine.Tracks.AddAudio(); r.View.UpdateMeters(); }, out float start, out float left);
        r.Engine.History.Undo();
        r.Engine.History.Undo();
        check(left != start && b.TryGetSnapshot(out var back) && back.Volume == start, $"a {kind} fader drag cut short by a new track is one undo step ({start}, {left})");
        r.DragSend(c, 1);
        check(c.GetSend(1) > 0, $"after the strips are built again, the {kind} send still reaches its track");
    }

    // A volume faded from elsewhere takes the fader all the way down (#452).
    private static void Fade(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump, compact: false);
        foreach (float v in new[] { 0.0009f, 0f }) { r.Tracks[1].SetVolume(v); r.View.UpdateMeters(); pump(); }
        check(r.FaderValue(r.Tracks[1]) == 0, $"a strip's fader ends a fade at the bottom ({r.FaderValue(r.Tracks[1])})");
    }

    // The Master fader below the Session grid follows a level set elsewhere, but not out of the hand (#452).
    private static void SessionMaster(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        engine.Tracks.AddAudio();
        float master = 1;
        var view = new SessionView(engine) { GetMasterVolume = () => master, SetMasterVolume = v => master = v };
        var window = new Window { Width = 1300, Height = 860, Content = view };
        window.Show(); view.Refresh(); pump();
        var fader = view.GetVisualDescendants().OfType<MiniFader>().Last();
        foreach (float v in new[] { 0.25f, 0.0009f, 0f, 0.5f })
        {
            master = v; view.UpdateStates(); pump();
            check(fader.Value == v, $"Session's Master fader follows a level set elsewhere ({v}, shows {fader.Value})");
        }
        var at = fader.TranslatePoint(new Point(fader.Bounds.Width / 2, fader.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        master = 0.1f; view.UpdateStates();
        check(fader.Value == 0.5, $"and stays in the hand during a drag ({fader.Value})");
        window.MouseUp(at, MouseButton.Left);
        view.UpdateStates();
        check(Math.Abs(fader.Value - 0.1) < 1e-6, $"then catches up when let go ({fader.Value})");
        window.Close(); pump();
    }

    // One Pull per rendered frame while the map is seen, none while it is not.
    private static void MapFrames(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump, compact: false);
        r.View.View = MixerViewMode.StereoMap;
        r.MoveTo(r.Docked);
        check(r.FramesIn() == 10, $"the Stereo Map draws once a frame ({r.FramesIn()} in 10)");
        r.MoveTo(null);
        check(r.FramesIn() == 0, "a detached map draws nothing");
        for (int i = 0; i < 3; i++) { r.MoveTo(r.Floating); r.MoveTo(r.Docked); }
        check(r.FramesIn() == 10, $"after moving to a window and back three times, still once a frame ({r.FramesIn()} in 10)");

        // The window closes with a frame asked for, and that frame never comes.
        r.MoveTo(r.Floating);
        r.Floating.Content = null;
        r.Floating.Close();
        r.MoveTo(r.Docked);
        check(r.FramesIn() == 10, $"after its window closed, the docked map goes on drawing ({r.FramesIn()} in 10)");

        r.View.IsVisible = false; pump();
        r.FramesIn();
        check(r.FramesIn() == 0 && !r.FrameAsked, "a hidden map draws nothing and asks for no frames");
        r.View.IsVisible = true; r.View.UpdateMeters(); pump();
        check(r.FramesIn() == 10, $"shown again, it draws once a frame ({r.FramesIn()} in 10)");
        r.View.View = MixerViewMode.Strips; pump();
        check(r.FramesIn() == 0, "with the strips picked, the map draws nothing");
        r.View.View = MixerViewMode.StereoMap; pump();
        check(r.FramesIn() == 10, $"picked again, it draws once a frame ({r.FramesIn()} in 10)");
    }

    // The app's tick reads the meters of a Mixer that can be seen, wherever it is, and of no other.
    private static void Hosts(Action<bool, string> check, Action pump)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        vm.Engine.Audio.Stop();
        vm.Engine.Tracks.AddAudio();
        var settings = App.Services.GetRequiredService<Nota.Application.ISettingsService>().Current;
        settings.MixerFloating = false;
        var window = new MainWindow { DataContext = vm };
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, Flags)!.GetValue(window)!;
        void Call(string name, params object[] args) => typeof(MainWindow).GetMethod(name, Flags)!.Invoke(window, args);
        window.Show(); pump();
        var mixer = Field<MixerView>("_mixer");
        var tick = typeof(MainWindowViewModel).GetMethod("OnTick", Flags)!;
        var count = typeof(MixerView).GetField("_shapeTick", Flags)!;
        // Each reading of the strips steps this counter by one.
        int Reads()
        {
            mixer.Refresh();
            count.SetValue(mixer, 0);
            for (int i = 0; i < 4; i++) tick.Invoke(vm, null);
            return (int)count.GetValue(mixer)!;
        }
        void Expect(int want, string label) { pump(); int got = Reads(); check(got == want, $"{label}: {want} readings in 4 ticks ({got})"); }

        if (window.IsMixerShown) window.HideMixer();
        Expect(0, "a Mixer that was never opened");
        window.ShowMixer(); Expect(4, "the docked Mixer");
        Call("SetDetailMaximized", true); Expect(0, "a docked Mixer behind the maximized editor");
        Call("SetDetailMaximized", false); Expect(4, "the docked Mixer when the editor lets go");
        window.HideMixer(); Expect(0, "a closed Mixer");
        window.ShowMixer(); window.SetMixerFloating(true); Expect(4, "the Mixer in its window");
        var own = Field<MixerWindow>("_mixerWindow");
        own.WindowState = WindowState.Minimized; Expect(0, "a minimized Mixer window");
        own.WindowState = WindowState.Normal; Expect(4, "the Mixer window restored");
        window.WindowState = WindowState.Minimized; Expect(4, "the Mixer window over a minimized main window");
        var arrangement = Field<ArrangementView>("Timeline");
        arrangement.SetPlayhead(3);
        tick.Invoke(vm, null);
        double shown = (double)typeof(ArrangementView).GetField("_playheadBeats", Flags)!.GetValue(arrangement)!;
        check(shown == 3, $"and the hidden Arrangement is left alone (playhead {shown})");
        window.WindowState = WindowState.Normal;
        window.SetMixerFloating(false); Expect(4, "the Mixer docked again");
        window.HideMixer(); pump();
    }

    private sealed class Rig : IDisposable
    {
        private readonly Action _pump;
        internal readonly Engine Engine = new();
        internal readonly Track[] Tracks;
        internal readonly MixerView View;
        internal readonly Window Docked = new() { Width = 1300, Height = 620 };
        internal readonly Window Floating = new() { Width = 1300, Height = 620 };

        internal Rig(Action pump, bool compact)
        {
            _pump = pump;
            Engine.Audio.Stop();
            Tracks = [.. Enumerable.Range(0, 3).Select(_ => Engine.Tracks.AddAudio())];
            Engine.Tracks.AddReturn(); Engine.Tracks.AddReturn();
            Tracks[0].SetCue(true);   // the Cue keys show while a track is in Cue
            View = new MixerView(Engine, new MidiRoutesPanel(Engine.Tracks, Engine.Midi)) { Compact = compact };
            Docked.Show(); Floating.Show();
            MoveTo(Docked);
        }

        // As the app does it: out of the old host, into the new one, then the strips are built again.
        internal void MoveTo(Window? host)
        {
            if (View.Parent is Window old) old.Content = null;
            if (host is not null) { host.Content = View; View.Refresh(); }
            _pump();
        }

        private Window Host => (Window)TopLevel.GetTopLevel(View)!;

        private Control Strip(Track track)
        {
            var strips = EnvelopeEditingChecks.Prop<System.Collections.IDictionary>(View, "_stripById");
            return EnvelopeEditingChecks.Prop<Control>(strips[track.Id]!, "Strip");
        }

        internal void DragSend(Track track, int bus, Action? meanwhile = null)
        {
            var fader = Strip(track).GetVisualDescendants().OfType<MiniFader>().ElementAt(bus);
            var at = fader.TranslatePoint(new Point(fader.Bounds.Width / 2, fader.Bounds.Height / 2), Host)!.Value;
            var host = Host;
            host.MouseDown(at, MouseButton.Left);
            meanwhile?.Invoke();
            host.MouseMove(at + new Vector(12, 0));
            host.MouseUp(at + new Vector(12, 0), MouseButton.Left);
            _pump();
        }

        internal double FaderValue(Track track) => Strip(track).GetVisualDescendants().OfType<VFader>().First().Value;

        internal void VolumeDrag(Track track, Action meanwhile, out float start, out float left)
        {
            float Volume() => track.TryGetSnapshot(out var s) ? s.Volume : -1;
            start = Volume();
            var fader = Strip(track).GetVisualDescendants().OfType<Control>().First(x => x is VFader or MeterFader);
            var host = Host;
            var at = fader.TranslatePoint(new Point(fader.Bounds.Width / 2, fader.Bounds.Height / 2), host)!.Value;
            host.MouseDown(at, MouseButton.Left);
            host.MouseMove(at + new Vector(0, 12));
            left = Volume();
            meanwhile();
            _pump();
            host.MouseMove(at + new Vector(0, 30));
            host.MouseUp(at + new Vector(0, 30), MouseButton.Left);
            _pump();
        }

        private Border CueOf(Track track) => Strip(track).GetVisualDescendants().OfType<Border>()
            .First(x => x.Child is Glyph { Kind: GlyphKind.Headphones });

        internal bool Lit(Track track) => ReferenceEquals(CueOf(track).Background, NotaPalette.Accent);

        internal void ClickCue(Track track)
        {
            var key = CueOf(track);
            var at = key.TranslatePoint(new Point(key.Bounds.Width / 2, key.Bounds.Height / 2), Host)!.Value;
            Host.MouseDown(at, MouseButton.Left);
            Host.MouseUp(at, MouseButton.Left);
            _pump();
        }

        internal bool FrameAsked => EnvelopeEditingChecks.Prop<bool>(View.Map!, "_frameRequested");

        /// <summary>Frames the map drew for each ten that were rendered.</summary>
        internal double FramesIn()
        {
            int Frame() => EnvelopeEditingChecks.Prop<int>(View.Map!, "_frame");
            int before = Frame(), rendered = 0;
            bool on = true;
            void Next() { if (on) Docked.RequestAnimationFrame(_ => { if (!on) return; rendered++; Next(); }); }
            Next();
            for (int i = 0; i < 30; i++) { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }
            on = false;
            return Math.Round((Frame() - before) * 10.0 / rendered);
        }

        public void Dispose()
        {
            Docked.Content = null; Floating.Content = null;
            Docked.Close(); Floating.Close();
            Engine.Dispose();
        }
    }
}
