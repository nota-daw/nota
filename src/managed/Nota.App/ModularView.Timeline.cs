// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Where Modular meets the shown track's timeline (specs/164): the dock under the graph, the
// toolbar's key, the lane and the node that pick each other, and what a CV node's controls
// write while they are moved.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ModularView
{
    private const double MinGraphHeight = 140;

    private readonly Grid _timelineDock = new() { RowDefinitions = new RowDefinitions("1,*"), IsVisible = false };
    private ToggleButton _timelineKey = null!;
    private ArrangementView.ModularTimeline? _timeline;
    private Action<bool, double>? _timelineChanged;
    private bool _timelineShown;
    private double _timelineHeight;

    internal ArrangementView.ModularTimeline? TrackTimeline => _timeline;
    internal ToggleButton TimelineKey => _timelineKey;

    /// <summary>Takes the timeline in. <paramref name="changed"/> hears of its key and its height.</summary>
    internal void AttachTimeline(ArrangementView.ModularTimeline timeline, bool shown, double height, Action<bool, double> changed)
    {
        (_timeline, _timelineShown, _timelineHeight, _timelineChanged) = (timeline, shown, height, changed);
        if (!(double.IsFinite(height) && height > 0)) _timelineHeight = ArrangementView.ModularTimeline.DefaultHeight;
        var seam = new Border { Background = NotaPalette.Seam };
        var grip = new Border { Height = 6, Margin = new Thickness(0, -3, 0, 0), VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.SizeNorthSouth) };
        ToolTip.SetTip(grip, Loc.T("modular.timeline.resize"));
        Grid.SetRow(timeline, 1);
        Grid.SetRowSpan(grip, 2);
        _timelineDock.Children.AddRange([seam, timeline, grip]);

        (double Y, double Height)? drag = null;
        grip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
            drag = (e.GetPosition(this).Y, _timelineDock.Height);
            e.Pointer.Capture(grip);
            e.Handled = true;
        };
        grip.PointerMoved += (_, e) =>
        {
            if (drag is not { } d) return;
            _timelineHeight = d.Height + d.Y - e.GetPosition(this).Y;
            FitTimeline();
            _timelineHeight = _timelineDock.Height;
        };
        grip.PointerReleased += (_, e) => e.Pointer.Capture(null);
        grip.PointerCaptureLost += (_, _) =>
        {
            if (drag is null) return;
            drag = null;
            _timelineChanged?.Invoke(_timelineShown, _timelineHeight);
        };
        SizeChanged += (_, _) => FitTimeline();

        timeline.LanePicked += (node, _) =>
        {
            if (_nodes.Find(n => n.Id == node) is { } n) SelectNode(n);
            HighlightLane();
        };
        FitTimeline();
        SyncTimeline();
    }

    // A small window keeps part of the graph in sight; the chosen height comes back with the room.
    private void FitTimeline()
    {
        double room = Bounds.Height > 0 ? Bounds.Height - 34 - 22 - MinGraphHeight : double.PositiveInfinity;
        _timelineDock.Height = Math.Max(ArrangementView.ModularTimeline.MinHeightShown, Math.Min(_timelineHeight, room));
    }

    private ToggleButton TimelineChip()
    {
        _timelineKey = new ToggleButton
        {
            Classes = { "chip" }, FontSize = 11, Height = 28, Padding = new Thickness(9, 0), VerticalContentAlignment = VerticalAlignment.Center,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Glyph(GlyphKind.Automation, 14), new TextBlock { Text = Loc.T("modular.timeline"), VerticalAlignment = VerticalAlignment.Center } } },
        };
        ToolTip.SetShowOnDisabled(_timelineKey, true);
        _timelineKey.Click += (_, _) => ShowTimeline(_timelineKey.IsChecked == true);
        return _timelineKey;
    }

    internal void ShowTimeline(bool on)
    {
        _timelineShown = on;
        SyncTimeline();
        _timelineChanged?.Invoke(on, _timelineHeight);
    }

    /// <summary>Show / Re-enable / Delete automation for a control here. Modular opens its own menu
    /// on device parameters, so it asks for these items itself.</summary>
    internal Func<Control, MidiTarget, List<Control>>? AutomationItems { private get; set; }

    /// <summary>The CV items of a device parameter here, for the menu the window opens on it.</summary>
    internal void AddModulateItems(Control bound, MenuFlyout menu)
    {
        if (MidiLearn.GetBinding(bound) is not { } binding) return;
        var node = bound.GetSelfAndVisualAncestors().Select(a => _nodes.FirstOrDefault(n => n.View == a)).FirstOrDefault(n => n is not null);
        if (node is null || ResolveRaw(binding.Target, node) is not { } at || at.Kind == 1) return;   // the instrument is patched by dragging
        menu.Items.Add(new Separator());
        PopulateModulateItems(menu.Items, menu.Hide, bound, _trackId, new(at.Kind, at.Device, at.Param, at.Identity),
            ParamName(_trackId, at.Kind, at.Device, at.Param), _tracks.ReadCvTopology(), lanes: false);
    }

    // The menu's automation items for a device parameter, its Delete apart: that goes last.
    private (List<Control> Items, Control? Delete) AutomationMenuItems(Control anchor, int track, TargetRef target)
    {
        var bound = MidiLearn.GetBinding(anchor)?.Target ?? (target.Kind == 2
            ? MidiTarget.MidiDeviceParam(track, target.Device, target.Param)
            : MidiTarget.DeviceParam(track, target.Device, target.Param));
        var items = AutomationItems?.Invoke(anchor, bound) ?? [];
        items.RemoveAll(i => i.Name == "reset");   // the menu has its own
        var delete = items.Find(i => i.Name == "delete");
        if (delete is not null) items.Remove(delete);
        return (items, delete);
    }

    private void SyncTimeline()
    {
        if (_timeline is not { } timeline) return;
        _timelineKey.IsEnabled = !_global;
        _timelineKey.IsChecked = _timelineShown && !_global;
        ToolTip.SetTip(_timelineKey, _global ? Loc.T("modular.timeline.global_tip") : Loc.T("modular.timeline.tip"));
        timeline.IsVisible = _timelineDock.IsVisible = _timelineShown && !_global && _trackId > 0;
        timeline.ShowTrack(_global ? -1 : _trackId);
        Dispatcher.UIThread.Post(HighlightLane, DispatcherPriority.Background);   // once the nodes are drawn again
    }

    /// <summary>"Show automation" on a control in Modular: its lane, here. False for any other.</summary>
    internal bool ShowAutomation(Control control, AutomationAddress address)
    {
        if (_timeline is not { } timeline || _global || address.TrackId != _trackId || !this.IsVisualAncestorOf(control)) return false;
        if (!_timelineShown) ShowTimeline(true);
        timeline.Show(address);
        return true;
    }

    // The control whose lane is picked wears the soft tint.
    private void HighlightLane()
    {
        var picked = _timeline is { IsVisible: true, Picked: { } lane } ? lane : (AutomationAddress?)null;
        foreach (var row in _world.GetVisualDescendants().OfType<Grid>())
            if (row.Tag is SliderTrack bar)
                row.Background = picked is { } p && AutomationAddress.Of(bar, _tracks) is { } a && ArrangementView.SameLane(a, p) ? NotaPalette.AccentSoft : null;
    }

    // ---- a CV node's fields -----------------------------------------------

    private void BeginField(int modId, int field) => CurrentTrack?.Automation.BeginWrite(AutomationTarget.ModulatorParameter, modId, field, "");
    private void EndField(int modId, int field) => CurrentTrack?.Automation.EndWrite(AutomationTarget.ModulatorParameter, modId, field, "");

    private void SetChoice(int modId, int choice)
    {
        BeginField(modId, ModulatorFields.Choice);
        CurrentTrack?.Modulation.SetFieldById(modId, ModulatorFields.Choice, choice);
        EndField(modId, ModulatorFields.Choice);
    }

    // The waveform or the MIDI source: follows its automation like a knob.
    private Control ChoiceRow(int modId, string[] names, string name, double padX)
    {
        var mods = CurrentTrack?.Modulation;
        int Current() => (int)Math.Round(mods?.ReadFieldById(modId, ModulatorFields.Choice) ?? 0f);
        var strip = (Segments)DeviceCardKit.Segments(names, Current, i => SetChoice(modId, i), out var sync, fill: true, padX: padX);
        _liveKnobs.Add(() => { if (strip.SelectedIndex != Current()) sync(); });
        MidiLearn.Bind(strip, MidiTarget.ModulatorParam(_trackId, modId, ModulatorFields.Choice), name);
        return SelectRow(strip);
    }
}
