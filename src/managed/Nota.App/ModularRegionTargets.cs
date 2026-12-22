// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Region-aware CV target resolution and unified context-menu builder for controls that
// expose multiple parameters via IMidiLearnRegions (XY pads, ADSR editors, filter graphs).

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Nota.Engine;

namespace Nota.App;

internal static class ModularRegionTargets
{
    internal readonly record struct Hit(Rect LocalRect, int Kind, int Device, int Param, CvEndpointIdentity Identity);
    internal readonly record struct Entry(int Kind, int Device, int Param, CvEndpointIdentity Identity, string FallbackName);

    public static (int Kind, int Device, int Param, CvEndpointIdentity Identity)? Match(
        MidiTarget tg, int trackId, int nodeKind, int nodeDevice, CvEndpointIdentity nodeIdentity,
        Func<int, int, int, CvEndpointIdentity, bool> isInput)
    {
        if (tg.TrackId != trackId) return null;
        (int Kind, int Device, int Param)? candidate = tg.Kind switch
        {
            MidiTargetKind.DeviceParam when nodeKind == 0 && tg.DeviceIndex == nodeDevice && tg.DeviceIndex >= 0 => (0, nodeDevice, tg.ParamIndex),
            MidiTargetKind.PluginParam when nodeKind == 1 && tg.DeviceIndex == -1 => (1, -1, tg.ParamIndex),
            // A hosted plug-in effect's card binds its knobs as plug-in params of device di —
            // the same parameters the engine exposes as that device's params.
            MidiTargetKind.PluginParam when nodeKind == 0 && tg.DeviceIndex == nodeDevice && nodeDevice >= 0 => (0, nodeDevice, tg.ParamIndex),
            MidiTargetKind.MidiDeviceParam when nodeKind == 2 && tg.DeviceIndex == nodeDevice => (2, nodeDevice, tg.ParamIndex),
            _ => null,
        };
        return candidate is { } c && isInput(c.Kind, c.Device, c.Param, nodeIdentity)
            ? (c.Kind, c.Device, c.Param, nodeIdentity) : null;
    }

    public static Hit? At(IMidiLearnRegions control, Point localPoint,
        Func<MidiTarget, (int Kind, int Device, int Param, CvEndpointIdentity Identity)?> resolve)
    {
        var regions = control.GetMidiLearnRegions();
        for (int i = regions.Count - 1; i >= 0; i--)
        {
            var (rect, tg, _) = regions[i];
            if (rect.Contains(localPoint) && resolve(tg) is { } r)
                return new Hit(rect, r.Kind, r.Device, r.Param, r.Identity);
        }
        return null;
    }

    public static List<Entry> Distinct(IMidiLearnRegions control,
        Func<MidiTarget, (int Kind, int Device, int Param, CvEndpointIdentity Identity)?> resolve,
        bool excludeInstruments = false)
    {
        var list = new List<Entry>();
        var seen = new HashSet<(int Kind, int Device, int Param)>();
        foreach (var (_, tg, name) in control.GetMidiLearnRegions())
        {
            if (resolve(tg) is not { } r) continue;
            if (excludeInstruments && r.Kind == 1) continue;
            if (seen.Add((r.Kind, r.Device, r.Param)))
                list.Add(new Entry(r.Kind, r.Device, r.Param, r.Identity, name));
        }
        return list;
    }

    public static void ShowUnifiedMenu(Control anchor, IReadOnlyList<Entry> entries,
        Func<Entry, string> getName, Action<ItemCollection, Action, Entry, string> populate)
    {
        var flyout = new MenuFlyout();
        var resetAll = ValueEntry.ResetAllMenuItem(anchor).ToList();
        foreach (var c in resetAll) flyout.Items.Add(c);
        if (resetAll.Count > 0) flyout.Items.Add(new Separator());
        foreach (var entry in entries)
        {
            string name = getName(entry);
            if (string.IsNullOrEmpty(name)) name = entry.FallbackName;
            var sub = new MenuItem { Header = name };
            var fieldItems = ValueEntry.MenuItemsForName(anchor, name).ToList();
            if (fieldItems.Count == 0) fieldItems = ValueEntry.MenuItemsForName(anchor, entry.FallbackName).ToList();
            foreach (var c in fieldItems) sub.Items.Add(c);
            if (fieldItems.Count > 0) sub.Items.Add(new Separator());
            populate(sub.Items, flyout.Hide, entry, name);
            flyout.Items.Add(sub);
        }
        flyout.ShowAt(anchor, showAtPointer: true);
    }

    public static bool TryShowContextMenu(Control control,
        Func<MidiTarget, (int Kind, int Device, int Param, CvEndpointIdentity Identity)?> resolve,
        Func<Entry, string> getName, Action<int, int, int, string> showSingle,
        Action<ItemCollection, Action, Entry, string> populate)
    {
        if (control is IMidiLearnRegions mr)
        {
            var entries = Distinct(mr, resolve, excludeInstruments: true);
            if (entries.Count == 0) return false;
            if (entries.Count == 1) showSingle(entries[0].Kind, entries[0].Device, entries[0].Param, getName(entries[0]));
            else ShowUnifiedMenu(control, entries, getName, populate);
            return true;
        }
        if (MidiLearn.GetBinding(control) is { } b && resolve(b.Target) is { } single && single.Kind != 1)
        {
            showSingle(single.Kind, single.Device, single.Param, getName(new Entry(single.Kind, single.Device, single.Param, single.Identity, "")));
            return true;
        }
        return false;
    }

    public static (Control Control, Hit Target)? FindInAncestors(Visual hit, Visual stop, Control? viewport, Point viewportPoint,
        Func<MidiTarget, (int Kind, int Device, int Param, CvEndpointIdentity Identity)?> resolve)
    {
        foreach (var anc in hit.GetSelfAndVisualAncestors())
        {
            if (anc == stop) break;
            if (anc is not Control c) continue;
            if (c is IMidiLearnRegions mr && viewport?.TranslatePoint(viewportPoint, c) is { } local
                && At(mr, local, resolve) is { } hitR)
                return (c, hitR);
            Control? bound = MidiLearn.GetBinding(c) is not null ? c
                : c is Grid { Tag: SliderTrack slider } && MidiLearn.GetBinding(slider) is not null ? slider : null;
            if (bound is not null && MidiLearn.GetBinding(bound) is { } b && resolve(b.Target) is { } r)
                return (bound, new Hit(new Rect(bound.Bounds.Size), r.Kind, r.Device, r.Param, r.Identity));
        }
        return null;
    }

    public static void PlaceRing(Control ring, Panel viewport, Control control, Rect localRect, double scale)
    {
        if (control.TranslatePoint(localRect.TopLeft, viewport) is not { } tl) { ring.IsVisible = false; return; }
        if (!viewport.Children.Contains(ring)) viewport.Children.Add(ring);
        double pad = 2;
        ring.Width = localRect.Width * scale + pad * 2;
        ring.Height = localRect.Height * scale + pad * 2;
        ring.Margin = new Thickness(tl.X - pad, tl.Y - pad, 0, 0);
        ring.IsVisible = true;
    }
}
