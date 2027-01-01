// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The automation items in any automatable control's right-click menu (specs/138, #144 / #253):
//   Show automation          the owning track shows this parameter's lane
//   Re-enable automation     while a hand move has taken the lane over
//   Delete automation        while the parameter has a lane with points
//   Reset to default         when the control can reset and its own menu has no such item
// A window-level handler finds the control by its MIDI Learn binding, as the Controller submenu
// does, so no card or mixer strip needs code of its own. The items go first in the control's own
// menu; a control with no menu gets one with them (and the Controller submenu, if it has one).

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

/// <summary>What the menu asks of the window it sits in.</summary>
public interface IAutomationMenuHost
{
    /// <summary>Show this parameter's lane on its track in the Arrangement.</summary>
    void ShowAutomation(AutomationAddress address);

    /// <summary>A lane was removed or re-enabled: refresh what draws lanes and overrides.</summary>
    void AutomationChanged(int trackId);
}

public sealed class AutomationContextMenu(TrackCollection tracks, IAutomationMenuHost host, Mixer mixer,
    Func<MidiTarget, MenuItem?>? controllerSubmenu = null)
{
    private const string Tag = "nota.automation-menu";

    /// <summary>A view with lanes of its own shows a control's lane there and answers true
    /// (Modular's timeline, specs/164); otherwise the Arrangement shows it.</summary>
    internal Func<Control, AutomationAddress, bool>? ShowNearby { private get; set; }

    /// <summary>A view's own items for one of its controls (Modular's CV patching).</summary>
    internal Action<Control, MenuFlyout>? ExtendMenu { private get; set; }

    /// <summary>The lane pill menu's own items (contracts/ui.md): Re-enable automation while the lane
    /// is overridden, Delete automation while it has points; then a separator before the targets.</summary>
    internal void AddLaneItems(MenuFlyout flyout, AutomationAddress address)
    {
        var items = LaneItems(address);
        foreach (var i in items) flyout.Items.Add(i);
        if (items.Count > 0) flyout.Items.Add(new Separator());
    }

    /// <summary>Listen for right-clicks in <paramref name="root"/> (a window). Attach before the
    /// Controller menu so these items come first.</summary>
    public void Attach(Control root)
        => root.AddHandler(Control.ContextRequestedEvent, OnContextRequested, RoutingStrategies.Tunnel);

    /// <summary>A right click on <paramref name="source"/> opens this menu by itself, so what holds
    /// the control must not open its own as well.</summary>
    internal static bool OpensOn(object? source, TrackCollection? tracks)
        => source is Visual v && tracks is not null
           && BoundControlHit.Find(v, Drives, out var owner) is { } bound && owner is null && AutomationAddress.Of(bound, tracks) is not null;

    private static bool Drives(Control c) => MidiLearn.GetBinding(c) is not null
        || AutomationMarker.GetMasterTarget(c) is not null || AutomationMarker.GetSendTarget(c) is not null;

    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is not Visual v || BoundControlHit.Find(v, Drives, out var owner) is not { } bound) return;
        var items = Items(bound, AutomationAddress.Of(bound, tracks));
        if (items.Count == 0) return;

        if (owner?.ContextMenu is { } cm) { Insert(cm.Items, items); return; }
        if (owner?.ContextFlyout is MenuFlyout mf) { Insert(mf.Items, items); return; }
        if (owner is not null) return;   // some other flyout: leave it alone

        // No menu of its own: open one with these items. This handler takes the event, so what the
        // control, its view and the Controller menu would have shown goes in here too.
        var value = ValueEntry.MenuItems(bound).ToList();   // Type value… and Reset to default
        if (value.Count > 0)
        {
            items.RemoveAll(i => i.Name == "reset");
            int at = items.FindIndex(i => i.Name == "delete");
            items.InsertRange(at < 0 ? items.Count : at, value);
        }
        var flyout = new MenuFlyout();
        foreach (var i in items) flyout.Items.Add(i);
        ExtendMenu?.Invoke(bound, flyout);
        if (MidiLearn.GetBinding(bound) is { } binding && controllerSubmenu?.Invoke(binding.Target) is { } sub)
        {
            flyout.Items.Add(new Separator());
            flyout.Items.Add(sub);
        }
        flyout.ShowAt(bound, showAtPointer: true);
        e.Handled = true;
    }

    // Our items at the top of the control's own menu, replacing the last time's.
    private static void Insert(ItemCollection menu, List<Control> items)
    {
        foreach (var old in menu.OfType<Control>().Where(c => Equals(c.Tag, Tag)).ToList()) menu.Remove(old);
        bool hasReset = menu.OfType<MenuItem>().Any(m => m.Header as string == Loc.T("control.value_entry.reset_to_default"));
        int at = 0;
        foreach (var i in items)
        {
            if (hasReset && i is MenuItem { Name: "reset" }) continue;
            i.Tag = Tag;
            menu.Insert(at++, i);
        }
        if (at > 0 && menu.Count > at) menu.Insert(at, new Separator { Tag = Tag });
    }

    /// <summary>The automation items for a bound control; empty when it automates nothing.</summary>
    internal List<Control> Items(Control bound, MidiTarget target) => Items(bound, AutomationAddress.FromMidiTarget(target, tracks));

    internal List<Control> Items(Control bound, AutomationAddress? automated)
    {
        var list = new List<Control>();
        if (automated is not { } address) return list;

        list.Add(MenuKit.Item(Loc.T("automation.menu.show"), GlyphKind.Automation, () =>
        {
            if (ShowNearby?.Invoke(bound, address) != true) host.ShowAutomation(address);
        }));
        var lane = LaneItems(address);
        var delete = lane.OfType<MenuItem>().FirstOrDefault(m => m.Name == "delete");
        if (delete is not null) lane.Remove(delete);
        list.AddRange(lane);
        if (bound is IResettableControl { CanReset: true } r)
        {
            var reset = MenuKit.Item(Loc.T("control.value_entry.reset_to_default"), null, r.ResetToDefault);
            reset.Name = "reset";
            list.Add(reset);
        }
        if (delete is not null) list.Add(delete);   // destructive last
        return list;
    }

    // Re-enable (while overridden) and Delete (while it has points), for a control or a lane pill.
    private List<Control> LaneItems(AutomationAddress address)
    {
        var list = new List<Control>();
        if (address.IsMasterVolume(tracks))
        {
            if (mixer.HasMasterVolumeAutomation) list.Add(DeleteItem(address));
            return list;
        }
        if (tracks.FindById(address.TrackId)?.Automation is not { } lanes) return list;
        int lane = address.FindLane(lanes);
        if (lane < 0) return list;
        if (lanes.IsOverridden(lane))
            list.Add(MenuKit.Item(Loc.T("automation.menu.reenable"), GlyphKind.Cycle, () => Reenable(address)));
        if (lanes.TryGetInfo(lane, out var info) && info.PointCount > 0)
            list.Add(DeleteItem(address));
        return list;
    }

    private MenuItem DeleteItem(AutomationAddress address)
    {
        var delete = MenuKit.Danger(Loc.T("automation.menu.delete"), GlyphKind.Trash, () => Delete(address));
        delete.Name = "delete";
        return delete;
    }

    internal void Reenable(AutomationAddress address)
    {
        if (tracks.FindById(address.TrackId)?.Automation is { } now && address.FindLane(now) is var at and >= 0)
            now.Reenable(at);
        host.AutomationChanged(address.TrackId);
    }

    internal void Delete(AutomationAddress address)
    {
        if (address.IsMasterVolume(tracks)) mixer.SetMasterVolumeAutomation([]);
        else if (tracks.FindById(address.TrackId)?.Automation is { } now && address.FindLane(now) is var at and >= 0)
            now.Remove(at);
        host.AutomationChanged(address.TrackId);
    }
}
