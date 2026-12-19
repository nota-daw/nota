// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// specs/138 (#144, #253, #264, #456) against the real Arrangement and a real engine, headless:
// a control's automation menu (Show / Re-enable / Delete), the markers on a bound control,
// the dimmed overridden lane, per-track lanes (header key, toolbar toggle as "all", saved with
// the view file) and a touched control switching only a shown track's lane.

using Avalonia.Controls;
using Nota.App;
using Nota.Engine;
using EngineTarget = Nota.Engine.AutomationTarget;

internal static class AutomationDiscoverabilityChecks
{
    private sealed class Host : IAutomationMenuHost
    {
        public AutomationAddress? Shown;
        public int Changed;
        public void ShowAutomation(AutomationAddress address) => Shown = address;
        public void AutomationChanged(int trackId) => Changed++;
    }

    private static List<string> Headers(List<Control> items) => items.OfType<MenuItem>().Select(m => m.Header as string ?? "").ToList();

    internal static void Run(Action<bool, string> check, Action pump)
    {
        using var e = new Engine();
        var tracks = e.Tracks;
        var a = tracks.AddAudio();
        var b = tracks.AddAudio();
        int pan = a.Automation.Add(EngineTarget.Pan);
        a.Automation.SetPoints(pan, [new(0, -0.5f), new(4, 0.5f)]);
        e.History.Clear();

        // The address a control's binding names.
        var panTarget = new MidiTarget(MidiTargetKind.TrackPan, a.Id, -1, -1);
        var address = AutomationAddress.FromMidiTarget(panTarget, tracks);
        check(address is { Target: EngineTarget.Pan } ad && ad.TrackId == a.Id && ad.FindLane(a.Automation) == pan,
            "a Pan control's binding maps to its track's Pan lane");
        check(AutomationAddress.FromMidiTarget(new MidiTarget(MidiTargetKind.TrackVolume, b.Id, -1, -1), tracks) is { Target: EngineTarget.Volume } vb
            && vb.FindLane(b.Automation) < 0, "a Volume control with no lane maps to an address with no lane yet");
        check(AutomationAddress.FromMidiTarget(new MidiTarget(MidiTargetKind.TransportPlay, -1, -1, -1), tracks) is null,
            "a control that drives no automatable parameter has no address");

        // The menu: Show always; Delete while the lane has points; Re-enable while overridden.
        var host = new Host();
        var menu = new AutomationContextMenu(tracks, host, e.Mixer);
        var knob = new Knob(0.5);
        var items = Headers(menu.Items(knob, panTarget));
        check(items.Contains("Show automation") && items.Contains("Delete automation") && !items.Contains("Re-enable automation"),
            $"an automated control's menu has Show and Delete, no Re-enable ({string.Join(", ", items)})");
        var show = menu.Items(knob, panTarget).OfType<MenuItem>().First(m => (string?)m.Header == "Show automation");
        show.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        check(host.Shown == address, "Show automation asks for the control's own lane");

        // Markers and the dimmed lane, through a bound control on screen.
        var markers = new AutomationMarkers(tracks, e.Automation, e.Mixer);
        MidiLearn.Bind(knob, panTarget, "Pan");
        var window = new Window { Content = knob, Width = 200, Height = 200 };
        window.Show();
        pump();
        markers.Tick(now: true);
        check(AutomationMarker.GetState(knob) == AutomationState.Automated, "a control whose lane has points is marked automated");

        e.Automation.IsRecording = false;
        e.Automation.BeginWrite(a, EngineTarget.Pan, -1, -1, "");
        e.Automation.EndWrite(a, EngineTarget.Pan, -1, -1, "");
        markers.Tick(now: true);
        check(AutomationMarker.GetState(knob) == AutomationState.Overridden && AutomationMarkers.LaneOpacity(address!.Value) < 1,
            "a hand move marks the control overridden and dims its lane");
        items = Headers(menu.Items(knob, panTarget));
        check(items.Contains("Re-enable automation"), "an overridden control's menu offers Re-enable automation");
        menu.Items(knob, panTarget).OfType<MenuItem>().First(m => (string?)m.Header == "Re-enable automation")
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        markers.Tick(now: true);
        check(!a.Automation.IsOverridden(pan) && AutomationMarker.GetState(knob) == AutomationState.Automated
            && AutomationMarkers.LaneOpacity(address.Value) == 1, "Re-enable hands that one lane back to playback");

        // Per-track lanes: a header key on the automated track only; showing one track alone.
        var arrangement = new ArrangementView(e);
        check(AutomationHeaderKey.Create(a.Id, tracks, arrangement.AutoShown, k => new Border { Child = k }) is not null
            && AutomationHeaderKey.Create(b.Id, tracks, arrangement.AutoShown, k => new Border { Child = k }) is null,
            "only a track with automation gets a header key");
        arrangement.AutoShown.Changed += () => arrangement.Refresh();
        arrangement.AutoShown.Toggle(a.Id);
        var rowA = arrangement.Tracks.Single(t => t.Id == a.Id);
        check(arrangement.AutoShown.Shows(a.Id) && !arrangement.AutoShown.Shows(b.Id) && !arrangement.AutomationMode
            && rowA.AutoTarget == EngineTarget.Pan && rowA.AutoPoints.Count == 2,
            "the header key shows that track's lane alone, the toolbar toggle stays off");

        // A touched control switches only a shown track's lane.
        var rowB = arrangement.Tracks.Single(t => t.Id == b.Id);
        e.Automation.BeginWrite(b, EngineTarget.Pan, -1, -1, "");
        e.Automation.EndWrite(b, EngineTarget.Pan, -1, -1, "");
        rowB = arrangement.Tracks.Single(t => t.Id == b.Id);
        check(rowB.AutoTarget == EngineTarget.Volume, "a touch on a hidden track leaves its lane alone");
        e.Automation.BeginWrite(a, EngineTarget.Volume, -1, -1, "");
        e.Automation.EndWrite(a, EngineTarget.Volume, -1, -1, "");
        rowA = arrangement.Tracks.Single(t => t.Id == a.Id);
        check(rowA.AutoTarget == EngineTarget.Volume, "a touch on a shown track switches its lane to the control");

        // Saved with the view file; the toolbar toggle means every track and clears the flips.
        string dir = Path.Combine(Path.GetTempPath(), "nota-automation-view-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            arrangement.SaveTrackView(dir);
            var reopened = new ArrangementView(e);
            reopened.LoadTrackView(dir);
            check(reopened.AutoShown.Shows(a.Id) && !reopened.AutoShown.Shows(b.Id), "the tracks showing their lane alone come back with the project");
            reopened.AutomationMode = true;
            check(reopened.AutoShown.Shows(a.Id) && reopened.AutoShown.Shows(b.Id), "the toolbar toggle shows every track");
            reopened.AutoShown.Toggle(b.Id);
            reopened.SaveTrackView(dir);
            foreach (bool all in new[] { true, false })
            {
                var restored = new ArrangementView(e) { AutomationMode = all };
                restored.LoadTrackView(dir);
                check(restored.AutoShown.Shows(a.Id) && !restored.AutoShown.Shows(b.Id)
                    && restored.AutoShown.Shows(tracks.Master.Id), $"hidden exception survives reload with toolbar {all}");
            }
            reopened.AutomationMode = false;
            reopened.SaveTrackView(dir);
            var hidden = new ArrangementView(e) { AutomationMode = true };
            hidden.LoadTrackView(dir);
            check(!hidden.AutoShown.Shows(a.Id) && !hidden.AutoShown.Shows(tracks.Master.Id), "an all-hidden view overrides the previous project's toolbar");
            check(!reopened.AutoShown.Any, "turning the toggle off hides every lane, the single ones too");
        }
        finally { Directory.Delete(dir, true); }

        // Delete automation removes the lane (one undo brings it back).
        menu.Items(knob, panTarget).OfType<MenuItem>().First(m => (string?)m.Header == "Delete automation")
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        check(address.Value.FindLane(a.Automation) < 0 && host.Changed > 0, "Delete automation removes the control's lane");
        check(e.History.Undo() && address.Value.FindLane(a.Automation) >= 0, "one undo brings the deleted lane back");
        var group = tracks.AddGroup();
        tracks.SetGroup(b, group);
        arrangement.Fold.Toggle(group.Id);
        var nav = new AutomationNavigator(tracks, arrangement, () => { }, () => { });
        nav.ShowAutomation(new(b.Id, EngineTarget.Pan, -1, -1, ""));
        check(!arrangement.Fold.IsFolded(group.Id) && arrangement.AutomationRow(b.Id)?.AutoTarget == EngineTarget.Pan,
            "Show automation expands a folded group and targets the refreshed row");
        nav.ShowAutomation(address.Value);
        arrangement.SetAutoSelection(arrangement.AutomationRow(a.Id)!, 0, 4);
        check(!arrangement.AutomationMode && arrangement.AutoShown.Any && arrangement.CopyAutoSelection(),
            "a per-track automation selection can be copied with the toolbar off");

        ClipTransfer.TookFromArrangement();
        check(!arrangement.PasteAuto(), "copying clips takes keyboard paste priority over earlier automation");
        int volume = b.Automation.Add(EngineTarget.Volume);
        int shifted = b.Automation.Add(EngineTarget.Pan);
        b.Automation.SetPoints(shifted, [new(0, 0.25f)]);
        e.Automation.BeginWrite(b, EngineTarget.Pan, -1, -1, "");
        e.Automation.EndWrite(b, EngineTarget.Pan, -1, -1, "");
        var action = menu.Items(knob, new MidiTarget(MidiTargetKind.TrackPan, b.Id, -1, -1))
            .OfType<MenuItem>().Single(m => (string?)m.Header == "Re-enable automation");
        b.Automation.Remove(volume);
        action.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        check(!b.Automation.IsOverridden(shifted - 1), "Re-enable resolves a shifted lane at click time");

        var toggle = DeviceCardKit.Switch("On", () => true, () => { }, out _);
        AutomationMarker.SetState(toggle, AutomationState.Overridden);
        check(AutomationMarker.GetState((Control)((StackPanel)toggle.Child!).Children[0]) == AutomationState.Overridden,
            "the switch drawing control receives its bound host's override state");

        e.Mixer.SetMasterVolumeAutomation([new(0, 0.5f), new(4, 1f)]);
        var master = menu.Items(knob, MidiTarget.MasterVolume).OfType<MenuItem>().ToList();
        master.First(m => (string?)m.Header == "Show automation").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        nav.ShowAutomation(host.Shown!.Value);
        check(arrangement.AutoShown.Shows(tracks.Master.Id) && arrangement._masterVm.AutoPoints.Count == 2,
            "master volume opens the graph-level lane");
        master.First(m => m.Name == "delete").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        check(!e.Mixer.HasMasterVolumeAutomation && e.History.Undo() && e.Mixer.HasMasterVolumeAutomation,
            "master volume automation can be deleted and restored");
        var slider = DeviceCardKit.SliderRow("Mix", () => 0.5, _ => { }, () => "50%", out _);
        AutomationMarker.SetState(slider, AutomationState.Automated);
        check(AutomationMarker.GetState(slider.Children.OfType<SliderTrack>().Single()) == AutomationState.Automated,
            "slider rows pass their marker to the drawing control");
        var inst = tracks.AddInstrument(InstrumentKind.InstrumentRack);
        int chain = inst.Rack.AddChain((int)InstrumentKind.Synth);
        int fx = inst.Rack.AddChainDevice(chain, 4);
        int fxLane = inst.Automation.AddNested(EngineTarget.DeviceParameter, -1, chain, fx, 0);
        var fxAddress = AutomationAddress.FromMidiTarget(MidiTarget.RackChainDeviceParam(inst.Id, -1, chain, fx, 0), tracks);
        check(fxLane >= 0 && fxAddress?.FindLane(inst.Automation) == fxLane, "instrument rack controls find their nested lane");
        int rack = inst.Devices.AddMidiEffect(6);
        int velocity = inst.Devices.MidiRackAt(rack).AddChainDevice(0, 4);
        int hostId = MidiEffectRack.AddressOf(rack);
        int midiLane = inst.Automation.AddNested(EngineTarget.MidiEffectParameter, hostId, 0, RackMapping.MidiDeviceAddress(velocity), 5);
        var midiAddress = AutomationAddress.FromMidiTarget(MidiTarget.RackChainDeviceParam(inst.Id, hostId, 0, velocity, 5), tracks);
        check(midiLane >= 0 && midiAddress?.FindLane(inst.Automation) == midiLane, "MIDI rack controls find their encoded MIDI lane");
        window.Close();
    }
}
