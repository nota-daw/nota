// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Deactivated tracks (specs/153): the one rule for switching tracks on and off, the power key
// beside a name while its track is off, and the off look every view gives its own controls.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal static class TrackPower
{
    /// <summary>Whether the engine can switch this track: audio, instrument and group tracks.</summary>
    public static bool Can(TrackCollection tracks, int id)
        => tracks.FindById(id) is { } track && track.TryGetSnapshot(out var ti) && ti.Kind != TrackKind.Return && id != tracks.Master.Id;

    /// <summary>Switches a set of tracks in one undo step. While any of them is on, all go off; otherwise
    /// they come back, a member of a group that is off with that group. Returns the new state, or null
    /// when nothing changed (no such track, or the engine is recording or freezing).</summary>
    public static bool? Toggle(TrackCollection tracks, IEnumerable<int> ids)
    {
        var set = ids.Where(id => Can(tracks, id)).ToArray();
        if (set.Length == 0) return null;
        var on = set.Where(id => tracks.FindById(id)?.IsOff == false).ToArray();
        if (on.Length > 0) return tracks.SetActive(on, false) ? false : null;
        return tracks.SetActive(set.SelectMany(id => OffBy(tracks, id)).Distinct().ToArray(), true) ? true : null;
    }

    // What keeps a track off: the groups above it that are, else its own state.
    private static List<int> OffBy(TrackCollection tracks, int id)
    {
        var groups = new List<int>();
        int at = id;
        for (int hops = 0; hops < 64 && tracks.FindById(at)?.TryGetSnapshot(out var ti) == true && ti.GroupId >= 0; hops++)
        {
            at = ti.GroupId;
            if (tracks.FindById(at)?.IsActive == false) groups.Add(at);
        }
        if (groups.Count == 0) groups.Add(id);
        return groups;
    }

    /// <summary>True when the track is on itself and only a group above it is off.</summary>
    public static bool OffWithGroup(Track track) => track.IsOff && track.IsActive;

    /// <summary>The power key: shown only on a track that is off, it brings it back.</summary>
    public static Control CreateKey(string trackName, double size, Action activate)
    {
        var key = new PowerKey(size, activate);
        ToolTip.SetTip(key, Loc.T("track_power.activate"));
        AutomationProperties.SetName(key, Loc.F("track_power.activate_n", trackName));
        return key;
    }

    /// <summary>A track's colour mark: the seam grey while the track is off.</summary>
    public static IBrush Stripe(IBrush colour, bool off) => off ? NotaPalette.Rule : colour;

    /// <summary>The scrim over a Session slot, the one a deactivated clip has in the Arrangement.</summary>
    public static void DrawVeil(DrawingContext ctx, Rect slot, bool off)
    {
        if (off) ctx.DrawRectangle(NotaPalette.Wash(NotaPalette.Veil, 0xB0), null, slot.Deflate(1), NotaRadius.CellValue, NotaRadius.CellValue);
    }

    /// <summary>Gives a header, strip or column the off look, by colour alone, and keeps it after a
    /// press on one of its keys. Its controls stay usable; the view rebuilds it when the track is on.</summary>
    public static void DimWhenShown(Control root, bool off)
    {
        if (!off) return;
        void Dim()
        {
            Inactive.Set(root, true, interactive: true);
            foreach (var b in root.GetVisualDescendants().OfType<Border>())
            {
                if (b is PowerKey power) { power.Paint(); continue; }
                if (!IsStateFill(b.Background)) continue;
                b.Background = NotaPalette.Well;
                if (IsStateFill(b.BorderBrush)) b.BorderBrush = NotaPalette.Seam;
            }
        }
        root.AttachedToVisualTree += (_, _) => Dim();
        root.Loaded += (_, _) => Dim();   // what its templates made since
        root.AddHandler(InputElement.PointerPressedEvent, (_, _) => Dispatcher.UIThread.Post(Dim), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private static bool IsStateFill(IBrush? brush)
        => ReferenceEquals(brush, NotaPalette.Mute) || ReferenceEquals(brush, NotaPalette.Solo) || ReferenceEquals(brush, NotaPalette.Record);

    private sealed class PowerKey : Border
    {
        private readonly Glyph _glyph;

        public PowerKey(double size, Action activate)
        {
            Width = Height = size;
            CornerRadius = NotaRadius.Cell;
            Margin = new Thickness(-2, 0, 3, 0);
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            Focusable = true;
            Cursor = new Cursor(StandardCursorType.Hand);
            Child = _glyph = new Glyph(GlyphKind.Power, size - 5)
            {
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            };
            PointerEntered += (_, _) => Paint();
            PointerExited += (_, _) => Paint();
            PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                activate();
            };
            KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Enter or Key.Space)) return;
                e.Handled = true;
                activate();
            };
            Paint();
        }

        public void Paint()
        {
            Background = IsPointerOver ? NotaPalette.Well : Brushes.Transparent;
            _glyph.Foreground = IsPointerOver ? NotaPalette.TextPrimary : NotaPalette.TextSecondary;
        }
    }
}
