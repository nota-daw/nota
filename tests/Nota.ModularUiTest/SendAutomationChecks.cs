// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Sends in undo and automation (specs/166, #637) in the real main window: the lane target menu
// has an entry per return, every send control carries its automation mark and menu, and a drag
// is one undo step that overrides the lane. With a folder, it also saves the pictures.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Infrastructure;
using Nota.Presentation;
using EngineTarget = Nota.Engine.AutomationTarget;

internal static class SendAutomationChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    internal static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        if (shots is not null) Directory.CreateDirectory(shots);
        AutomationMarkers? marks = null;
        void Shot(TopLevel? top, string name)
        {
            if (shots is null || top is null) return;
            pump();
            marks?.Tick(now: true);   // the app's own timer does this on screen
            pump();
            using var frame = top.CaptureRenderedFrame();
            frame?.Save(Path.Combine(shots, name + ".png"));
        }

        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var e = vm.Engine;
        e.Audio.Stop();
        var window = new MainWindow { DataContext = vm, Width = 1400, Height = 900 };
        window.Show();
        pump();
        while (e.Tracks.Count > 0) e.Tracks.Remove(e.Tracks.At(0)!);
        var keys = e.Tracks.AddInstrument();
        keys.Name = "Keys";
        var vocals = e.Tracks.AddAudio();
        vocals.Name = "Vocals";
        var reverb = e.Tracks.AddReturn()!;
        reverb.Name = "Reverb";
        var delay = e.Tracks.AddReturn()!;
        delay.Name = "Delay";
        keys.SetSend(0, 0.35f);
        vocals.SetSend(0, 0.5f);

        void RightClick(Window on, Control c)
        {
            var at = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), on)!.Value;
            on.MouseMove(at);
            on.MouseDown(at, MouseButton.Right);
            on.MouseUp(at, MouseButton.Right);
            pump();
        }

        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, Any)!.GetValue(window)!;
        var lanes = window.GetVisualDescendants().OfType<ArrangementView>().First();
        lanes.Refresh();
        lanes.SetAllTrackHeights(ArrangementView.LargeRowHeight);
        pump();

        Control SendControlOf(int trackId, int returnId, Visual root) => root.GetVisualDescendants().OfType<Control>()
            .First(c => AutomationMarker.GetSendTarget(c) is { } t && t.TrackId == trackId && t.ReturnId == returnId);
        Shot(window, "header-plain");

        // The target menu: one entry per return, after Pan; none on a return.
        lanes.AutoShown.Toggle(keys.Id);
        pump();
        var row = lanes.Tracks.Single(t => t.Id == keys.Id);
        List<string> Targets(int trackId, string? shot)
        {
            var anchor = SendControlOf(keys.Id, reverb.Id, lanes);
            MenuFlyout? open = null;
            using var _ = FlyoutBase.IsOpenProperty.Changed.Subscribe(
                new Avalonia.Reactive.AnonymousObserver<Avalonia.AvaloniaPropertyChangedEventArgs<bool>>(a => { if (a.Sender is MenuFlyout f && f.IsOpen) open = f; }));
            lanes.ShowAutoTargetMenu(anchor, lanes.AutomationRow(trackId)!);
            pump();
            var names = open?.Items.OfType<MenuItem>().Select(m => m.Header is string s ? s
                : (m.Header as Control)?.GetVisualDescendants().Prepend((Visual)m.Header).OfType<TextBlock>().FirstOrDefault()?.Text ?? "").ToList() ?? [];
            if (shot is not null && open?.Items.OfType<MenuItem>().FirstOrDefault() is { } first) Shot(TopLevel.GetTopLevel(first), shot);
            open?.Hide();
            pump();
            return names;
        }
        var names = Targets(keys.Id, "target-menu");
        int panAt = names.IndexOf("Pan");
        check(panAt >= 0 && names.Skip(panAt + 1).Take(2).SequenceEqual(["Send A · Reverb", "Send B · Delay"]),
            $"the lane target menu lists a send per return after Pan ({string.Join(", ", names)})");
        check(!Targets(reverb.Id, null).Any(n => n.StartsWith("Send ")), "a return's target menu has no sends");

        lanes.SetAutoTarget(row, EngineTarget.Send, 0, -1);
        row.AutoPoints.Clear();
        foreach (var (beat, value) in new[] { (0.0, .1f), (4, .8f), (8, .8f), (12, .2f) }) row.AutoPoints.Add(new ArrangementView.AutoPt { Beat = beat, Value = value });
        lanes.CommitAuto(row);
        check(keys.Automation.Count == 1 && keys.Automation.GetReturnId(0) == reverb.Id && keys.Automation.GetPoints(0).Length == 4,
            "points drawn on a send lane belong to its return");

        // Each send control: marked, with the automation menu; a drag is one step and overrides.
        var markers = marks = new AutomationMarkers(e.Tracks, e.Automation, e.Mixer);
        markers.Tick(now: true);
        pump();
        var knob = SendControlOf(keys.Id, reverb.Id, lanes);
        check(AutomationMarker.GetState(knob) == AutomationState.Automated
              && AutomationMarker.GetState(SendControlOf(vocals.Id, reverb.Id, lanes)) == AutomationState.None,
            "a header send with a lane is marked automated, another track's is not");
        Shot(window, "lane-automated");
        var menu = new AutomationContextMenu(e.Tracks, new Quiet(), e.Mixer);
        string Items() => string.Join(", ", menu.Items(knob, AutomationAddress.Of(knob, e.Tracks)).OfType<MenuItem>().Select(m => m.Header));
        check(Items().Contains("Show automation") && Items().Contains("Delete automation"), $"its menu has the automation items ({Items()})");

        e.History.Clear();
        float before = keys.GetSend(0);
        Drag(knob, .6);
        check(Math.Abs(keys.GetSend(0) - .6f) < 1e-3f && keys.Automation.IsOverridden(0), "a drag moves the send and overrides its lane");
        markers.Tick(now: true);
        check(AutomationMarker.GetState(knob) == AutomationState.Overridden && Items().Contains("Re-enable automation"),
            "it is marked overridden and its menu re-enables the lane");
        // The dot is on top of the bar, and a right click opens one menu. A new override rebuilds the
        // headers, so the control is looked up once they are settled.
        for (int i = 0; i < 10; i++) { Thread.Sleep(50); pump(); }
        knob = SendControlOf(keys.Id, reverb.Id, lanes);
        check(DotShows(window, () => SendControlOf(keys.Id, reverb.Id, lanes)), "the overridden dot is drawn over the value bar");
        knob = SendControlOf(keys.Id, reverb.Id, lanes);
        RightClick(window, knob);
        check(Opened(window) is ["Show automation", "Re-enable automation", "Type value…", "Reset to default", "Delete automation"],
            $"a right click on a send opens its automation menu alone ({string.Join(", ", Opened(window))})");
        Shot(window, "lane-overridden");
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        pump();
        check(e.History.Undo() && Math.Abs(keys.GetSend(0) - before) < 1e-4f && !e.History.CanUndo, "one undo takes the whole drag back");
        keys.Automation.Reenable(0);

        // Held for longer than a marker pass: the header is not rebuilt under the hand.
        void Settle() { for (int i = 0; i < 10; i++) { Thread.Sleep(50); window.SyncReenableAutomation(); pump(); } }   // the window's own tick
        Settle();
        e.History.Clear();
        knob = SendControlOf(keys.Id, reverb.Id, lanes);
        var left = knob.TranslatePoint(new Point(0, knob.Bounds.Height / 2), window)!.Value;
        double wide = knob.Bounds.Width;
        Point At(double x) => left + new Vector(wide * x, 0);
        window.MouseMove(At(.3)); window.MouseDown(At(.3), MouseButton.Left); window.MouseMove(At(.5)); pump();
        Settle();
        float halfway = keys.GetSend(0);
        bool kept = ReferenceEquals(knob, SendControlOf(keys.Id, reverb.Id, lanes)) && keys.Automation.IsOverridden(0);
        window.MouseMove(At(.8)); pump();
        float after = keys.GetSend(0);
        window.MouseUp(At(.8), MouseButton.Left);
        Settle();
        check(kept && after > halfway + .05f && !ReferenceEquals(knob, SendControlOf(keys.Id, reverb.Id, lanes)),
            $"a header send drag goes on after it took the lane over, and the header follows on release ({kept}/{halfway}/{after})");
        check(e.History.Undo() && Math.Abs(keys.GetSend(0) - before) < 1e-4f && !e.History.CanUndo, "and it is one undo step");
        keys.Automation.Reenable(0);

        // A controller: a touched fader, then a knob that sends values alone.
        var applier = new Nota.App.Controllers.ControlApplier(e);
        var target = new Nota.App.MidiTarget(Nota.App.MidiTargetKind.TrackSend, vocals.Id, -1, 0);
        foreach (bool touch in new[] { true, false })
        {
            before = vocals.GetSend(0);
            e.History.Clear();
            e.Automation.IsRecording = true;
            if (touch) applier.TouchBegin(target);
            applier.SetNormalized(target, .9);
            if (touch) applier.TouchEnd(target); else applier.Poll(Environment.TickCount64 + 60_000);
            e.Automation.IsRecording = false;
            check(vocals.Automation.Count == 1 && Math.Abs(vocals.GetSend(0) - .9f) < 1e-3f && e.History.Undo()
                  && vocals.Automation.Count == 0 && Math.Abs(vocals.GetSend(0) - before) < 1e-4f && !e.History.CanUndo,
                $"a send recorded from a controller {(touch ? "fader held by its touch" : "knob")} is one undo step");
        }

        // The return moves to another bus: the lane, its label and the control follow.
        lanes.SetAutoTarget(row = lanes.Tracks.Single(t => t.Id == keys.Id), EngineTarget.Send, 1, -1);
        row.AutoPoints.Clear();
        row.AutoPoints.Add(new ArrangementView.AutoPt { Beat = 0, Value = .25f });
        lanes.CommitAuto(row);
        e.Tracks.Remove(reverb);
        lanes.Refresh();
        pump();
        row = lanes.Tracks.Single(t => t.Id == keys.Id);
        check(row.AutoTarget == EngineTarget.Send && row.AutoDeviceIndex == 0 && row.AutoPoints is [{ Value: .25f }] && row.AutoLabel.Contains("Delay"),
            $"a shown send lane follows its return to another bus ({row.AutoLabel}/{row.AutoDeviceIndex})");
        e.History.Undo();
        lanes.Refresh();
        pump();

        // The Mixer, the Session mixer and the Sends card.
        typeof(MainWindow).GetMethod("ShowMixer", Any)!.Invoke(window, null);
        pump();
        var mixer = Field<MixerView>("_mixer");
        mixer.Refresh();
        pump();
        foreach (bool compact in new[] { false, true })
        {
            mixer.Compact = compact;
            pump();
            var fader = SendControlOf(keys.Id, reverb.Id, mixer);
            e.History.Clear();
            before = keys.GetSend(0);
            Drag(fader, .45);
            check(Math.Abs(keys.GetSend(0) - .45f) < 1e-3f && e.History.Undo() && Math.Abs(keys.GetSend(0) - before) < 1e-4f && !e.History.CanUndo,
                $"a {(compact ? "compact " : "")}Mixer send drag is one undo step");
            markers.Tick(now: true);
            if (!compact) Shot(window, "mixer");
        }
        mixer.Compact = false;
        window.Close();
        var chain = new DeviceChainView(e.Tracks, new FactoryPresetCatalog(), e.Audio, midi: e.Midi, transport: e.Transport, mixer: e.Mixer);
        var cards = new Window { Content = chain, Width = 1100, Height = 320 };
        cards.Show();
        chain.Show(keys.Id);
        markers.Tick(now: true);
        pump();
        markers.Tick(now: true);
        Shot(cards, "sends-card");
        var card = SendControlOf(keys.Id, reverb.Id, chain);
        e.History.Clear();
        Drag(card, .7);
        check(Math.Abs(keys.GetSend(0) - .7f) < 1e-3f && e.History.Undo() && !e.History.CanUndo, "a Sends card drag is one undo step");
        cards.Close();
    }

    private static List<string> Opened(Window window) => window.GetVisualDescendants().OfType<MenuFlyoutPresenter>()
        .SelectMany(p => p.GetVisualDescendants().OfType<MenuItem>()).Select(m => m.Header as string ?? "").ToList();

    // The ring's own colour at its left edge, where a bar without one shows its ground.
    private static bool DotShows(Window window, Func<Control> find)
    {
        using var frame = window.CaptureRenderedFrame()!;
        var c = find();   // after the capture, which can rebuild the header
        var at = c.TranslatePoint(new Point(c.Bounds.Width - 5, 1), window)!.Value;
        using var stream = new MemoryStream();
        frame.Save(stream);
        stream.Position = 0;
        using var pixels = SkiaSharp.SKBitmap.Decode(stream);
        int brightest = 0;
        for (int x = 0; x < 5; x++)
            for (int y = 0; y < 5; y++) brightest = Math.Max(brightest, pixels.GetPixel((int)at.X + x, (int)at.Y + y).Green);
        return brightest > 70;
    }

    private sealed class Quiet : IAutomationMenuHost
    {
        public void ShowAutomation(AutomationAddress address) { }
        public void AutomationChanged(int trackId) { }
    }

    // A press, a few moves and a release, as the control raises them.
    private static void Drag(Control c, double to)
    {
        void Raise(string name, params object[] args)
        {
            for (var type = c.GetType(); type is not null; type = type.BaseType)
                if (type.GetField(name, Any)?.GetValue(c) is Delegate d) { d.DynamicInvoke(args); return; }
        }
        Raise("GestureBegin");
        Raise("ValueChanged", to / 2);
        Raise("ValueChanged", to);
        Raise("GestureEnd");
    }
}
