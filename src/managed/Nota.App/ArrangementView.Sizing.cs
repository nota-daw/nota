// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Arrangement · track-list sizing (specs/015-track-list-sizing). Track rows can be resized
// one by one, as a multi-selection or all at once, and the header column can be widened or
// narrowed. Both are view state: they never reach the engine or the undo history, and they
// ride in the bundle as a sidecar (track-view.json) so a project reopens as it was laid out.
// This file holds the size state, the snap/clamp rules, the two drag controllers (row seam,
// column seam), the live relayout that keeps a drag smooth, and the sidecar.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ArrangementView
{
    // Row heights: a track row is 30–256 px; drags snap lightly to the three presets.
    internal const double DefaultRowHeight = 54;
    internal const double MinRowHeight = 30;
    internal const double MaxRowHeight = 256;
    internal const double CompactRowHeight = 30;
    internal const double StandardRowHeight = 54;
    internal const double LargeRowHeight = 128;
    private const double SnapPx = 4;
    private static readonly double[] RowPresets = { CompactRowHeight, StandardRowHeight, LargeRowHeight };

    // Header column: 160–480 px, and never so wide that the lanes drop under 240 px.
    internal const double DefaultHeaderW = 252;
    internal const double MinHeaderW = 160;
    internal const double MaxHeaderW = 480;
    private const double MinLanesW = 240;

    private const double SeamGrabPx = 6;   // the band around a seam that grabs a resize

    // Track id → row height; absent = the default. Survives Refresh (TrackVMs don't).
    private readonly Dictionary<int, double> _trackHeights = new();
    // The width the user chose; the effective one (_headerW) may be clamped by a narrow window.
    private double _userHeaderW = DefaultHeaderW;
    private double _headerW = DefaultHeaderW;
    // Every fixed-width part of the header column (canvas, chrome strips, footer, markers).
    private readonly List<Control> _headerColumnParts = new();
    // Header-side row seam grips, one per resizable row, kept so a live drag can move them.
    private readonly List<(Border grip, int trackId)> _rowSeamGrips = new();
    // Layout tier each live card was built at, so a drag rebuilds a card only when it crosses one.
    private readonly Dictionary<int, HeaderTier> _cardTiers = new();
    // Whether each live card was built with its send row (specs/072).
    private readonly Dictionary<int, bool> _cardSends = new();
    // Heights of the tracks last copied/cut, in order — the engine's track clipboard knows no view sizes.
    private List<double?>? _clipboardHeights;
    private Border _columnSeam = null!;

    internal enum HeaderTier { Compact, Standard, Large }

    // A live card was built for another layout than this height asks for: another tier, or the
    // send row (specs/072) coming or going inside one.
    private bool CardLayoutStale(TrackVM t, double h)
        => _cardTiers.TryGetValue(t.Id, out var built)
           && (built != TierFor(h) || (_cardSends.TryGetValue(t.Id, out var sends) && sends != ShowSendsOn(t, TierFor(h), h)));

    // The standard header needs ~50 px (two 18px rows 6 apart, with room above and below), the
    // large one ~80 (a third row for the input picker), so each tier starts where its layout
    // fits — below 50 a row is compact, the name row alone.
    internal static HeaderTier TierFor(double height)
        => height < 50 ? HeaderTier.Compact : height < 100 ? HeaderTier.Standard : HeaderTier.Large;

    internal static double ClampRowHeight(double h) => Math.Clamp(h, MinRowHeight, MaxRowHeight);

    internal static double SnapRowHeight(double h)
    {
        foreach (var p in RowPresets)
            if (Math.Abs(h - p) <= SnapPx) return p;
        return ClampRowHeight(Math.Round(h));
    }

    private double TrackRowHeight(TrackVM t) => StoredRowHeight(t.Id);

    // Return and master rows sit in the pinned footer, so they start compact (specs/045):
    // the tracks get the room. A track row starts at the standard height.
    internal const double DefaultFooterRowHeight = CompactRowHeight;
    private double _masterHeight = DefaultFooterRowHeight;

    // Asks the engine rather than _returns: a project load stores heights before Refresh
    // rebuilds the VMs.
    private double DefaultHeightFor(int trackId)
        => _engine?.Tracks.GetReturnIndex(trackId) >= 0 ? DefaultFooterRowHeight : DefaultRowHeight;

    private double StoredRowHeight(int trackId)
        => _trackHeights.TryGetValue(trackId, out var h) ? h : DefaultHeightFor(trackId);

    private void StoreRowHeight(int trackId, double h, bool exact = false)
    {
        h = ClampRowHeight(h);
        double difference = Math.Abs(h - DefaultHeightFor(trackId));
        if (difference == 0 || (!exact && difference < 0.5)) _trackHeights.Remove(trackId);
        else _trackHeights[trackId] = h;
    }

    /// <summary>Every non-return track id in the engine, hidden (collapsed) children too, so
    /// "all tracks" still holds when a group is expanded later.</summary>
    private List<int> AllTrackRowIds()
    {
        var ids = new List<int>();
        if (_engine is null) return ids;
        for (int i = 0; i < _engine.Tracks.Count; i++)
            if (_engine.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind != TrackKind.Return) ids.Add(ti.Id);
        return ids;
    }

    /// <summary>Drop heights of tracks and returns that no longer exist (deleted, or undone away).</summary>
    private void PruneTrackHeights()
    {
        if (_engine is null || (_trackHeights.Count == 0 && _trackZoomHeights.Count == 0)) return;
        var alive = new HashSet<int>(AllTrackRowIds().Concat(_returns.Select(r => r.Id)));
        foreach (var id in _trackHeights.Keys.Where(id => !alive.Contains(id)).ToList())
            _trackHeights.Remove(id);
        foreach (var id in _trackZoomHeights.Keys.Where(id => !alive.Contains(id)).ToList())
            _trackZoomHeights.Remove(id);
    }

    // ---- row resize (drag a row's bottom edge) -------------------------------

    private bool _rowResizing, _rowResizeChanged;
    private int[] _rowResizeTargets = Array.Empty<int>();
    private double _rowResizeStartH, _rowResizeStartY;
    private int _rowResizeRowsAbove;   // target rows above the dragged one (they grow too)
    private bool _relayoutPending;

    internal bool IsRowResizing => _rowResizing;

    /// <summary>Row <c>i</c> whose bottom edge is within the grab band of <paramref name="y"/>
    /// (slim group bars aren't resizable), or -1.</summary>
    internal int RowSeamAtY(double y)
    {
        for (int i = 0; i < _tracks.Count; i++)
        {
            double bottom = _rowTops[i + 1];
            if (Math.Abs(y - bottom) <= SeamGrabPx / 2) return IsSlimRow(_tracks[i]) ? -1 : i;
            if (bottom > y + SeamGrabPx) break;
        }
        return -1;
    }

    // Alt/Option → every track; a row inside a multi-selection → the selection; else the row.
    private int[] RowResizeTargets(int trackId, bool all)
    {
        if (all) return AllTrackRowIds().ToArray();
        var sel = SelectedTrackIds();
        return sel.Count > 1 && sel.Contains(trackId) ? sel.ToArray() : new[] { trackId };
    }

    internal void BeginRowResize(int trackId, double pointerY, KeyModifiers mods)
    {
        int row = _tracks.FindIndex(t => t.Id == trackId);
        if (row < 0) return;
        if (_trackZoomTimer is not null)
        {
            StopTrackZoom();
            RelayoutRows();
        }
        _rowResizing = true;
        _rowResizeChanged = false;
        _rowResizeTargets = RowResizeTargets(trackId, (mods & KeyModifiers.Alt) != 0);
        _rowResizeStartH = StoredRowHeight(trackId);
        _rowResizeStartY = pointerY;
        // Rows above the dragged one that resize with it push its edge down too; dividing the
        // pointer travel among them keeps the dragged edge under the pointer.
        var targets = new HashSet<int>(_rowResizeTargets);
        _rowResizeRowsAbove = 0;
        for (int i = 0; i < row; i++)
            if (targets.Contains(_tracks[i].Id) && !IsSlimRow(_tracks[i])) _rowResizeRowsAbove++;
    }

    internal void UpdateRowResize(double pointerY)
    {
        if (!_rowResizing) return;
        // Growing a row at the bottom of the view: scroll so the edge stays reachable.
        double inView = pointerY - _scroller.Offset.Y;
        if (pointerY > _rowResizeStartY && inView > _scroller.Viewport.Height - 16)
            _scroller.Offset = new Vector(_scroller.Offset.X, _scroller.Offset.Y + 6);
        double h = SnapRowHeight(_rowResizeStartH + (pointerY - _rowResizeStartY) / (_rowResizeRowsAbove + 1));
        bool changed = false;
        foreach (var id in _rowResizeTargets)
        {
            if (Math.Abs(StoredRowHeight(id) - h) < 0.5) continue;
            StoreRowHeight(id, h);
            changed = true;
        }
        if (changed) { _rowResizeChanged = true; ScheduleLiveRelayout(); }
    }

    internal void EndRowResize()
    {
        if (!_rowResizing) return;
        _rowResizing = false;
        _rowResizeTargets = Array.Empty<int>();
        // A plain click on the seam changed nothing; after a drag, one full rebuild settles the cards.
        if (_rowResizeChanged) Dispatcher.UIThread.Post(RelayoutRows, DispatcherPriority.Render);
    }

    /// <summary>Double-click on a row seam: the row (or the selection it is in) back to the default height.</summary>
    internal void ResetRowHeight(int trackId)
    {
        _rowResizing = false;
        SetTrackHeights(RowResizeTargets(trackId, all: false), DefaultRowHeight);
    }

    internal void SetTrackHeights(IEnumerable<int> ids, double h)
    {
        StopTrackZoom();
        foreach (var id in ids) StoreRowHeight(id, h);
        RelayoutRows();
    }

    internal void SetAllTrackHeights(double h) => SetTrackHeights(AllTrackRowIds(), h);

    private (int TrackId, double Fraction, double PointerY)? _trackZoomAnchor;
    private double? _trackZoomOffset;
    private readonly Dictionary<int, (double Start, double Target)> _trackZoomHeights = new();
    private DispatcherTimer? _trackZoomTimer;
    private long _trackZoomStarted;
    private const double TrackZoomDurationMs = 120;

    private void OnTrackZoomWheel(object? sender, PointerWheelEventArgs e)
    {
        var mods = e.KeyModifiers;
        if (!IsPrimaryDown(mods) || (mods & (KeyModifiers.Alt | KeyModifiers.Shift)) != KeyModifiers.Alt
            || !WheelInput.IsVertical(e)) return;

        e.Handled = true;
        if (_tracks.Count == 0 || _rowResizing) return;
        double viewportY = e.GetPosition(_scroller).Y;
        double laneY = e.GetPosition(_lanes).Y;
        int row = RowAtY(laneY);
        bool overTrackHeader = row >= 0 && viewportY >= 0 && viewportY < _scroller.Viewport.Height
            && laneY < RowTop(row) + ClipAreaHeightAt(row)
            && e.Source is Visual source && (source == _headers || _headers.IsVisualAncestorOf(source));
        var ids = overTrackHeader ? new[] { _tracks[row].Id } : AllTrackRowIds().ToArray();

        // Outside the track area use the nearest visible edge. Blank space below the tracks
        // uses the bottom of the last row so growing it does not jump the viewport.
        double viewportAnchor = Math.Clamp(viewportY, 0, _scroller.Viewport.Height);
        double anchorY = Math.Clamp(laneY + viewportAnchor - viewportY, 0, Math.BitDecrement(RowsHeight));
        int anchorRow = RowAtY(anchorY);
        ZoomTrackHeights(ids, anchorRow, anchorY, viewportY + anchorY - laneY, WheelInput.ZoomFactor(e.Delta.Y, 1.25));
    }

    private void ZoomTrackHeights(IEnumerable<int> ids, int row, double laneY, double pointerY, double scale)
    {
        bool changed = false;
        foreach (int id in ids)
        {
            double initialHeight = StoredRowHeight(id);
            double previousTarget = _trackZoomHeights.TryGetValue(id, out var animation) ? animation.Target : initialHeight;
            double height = ClampRowHeight(previousTarget * scale);
            if (height == previousTarget) continue;
            _trackZoomHeights[id] = (initialHeight, height);
            changed = true;
        }
        if (!changed) return;
        // Each wheel update retargets from what is visible now, while the wheel steps accumulate
        // against the previous destination. This avoids jumps and lost steps on fast scrolling.
        foreach (int id in _trackZoomHeights.Keys.ToArray())
            _trackZoomHeights[id] = (StoredRowHeight(id), _trackZoomHeights[id].Target);
        _trackZoomStarted = Stopwatch.GetTimestamp();
        double fraction = (laneY - RowTop(row)) / (RowTop(row + 1) - RowTop(row));
        _trackZoomAnchor = (_tracks[row].Id, fraction, pointerY);
        _trackZoomTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render,
            (_, _) => AnimateTrackZoom());
    }

    private void AnimateTrackZoom()
    {
        double progress = Math.Min(1, Stopwatch.GetElapsedTime(_trackZoomStarted).TotalMilliseconds / TrackZoomDurationMs);
        double rest = 1 - progress;
        double weight = 1 - rest * rest * rest;
        foreach (var (id, size) in _trackZoomHeights)
            StoreRowHeight(id, size.Start + (size.Target - size.Start) * weight, exact: true);

        if (progress < 1)
        {
            RelayoutRowsLive();
            ApplyTrackZoomAnchor();
            return;
        }

        // Finish with a full layout so headers that crossed a layout tier catch up.
        RelayoutRows();
        ApplyTrackZoomAnchor();
        StopTrackZoom(clearOffset: false);
    }

    private void StopTrackZoom(bool clearOffset = true)
    {
        _trackZoomTimer?.Stop();
        _trackZoomTimer = null;
        _trackZoomHeights.Clear();
        _trackZoomAnchor = null;
        if (clearOffset) _trackZoomOffset = null;
    }

    private void ApplyTrackZoomAnchor()
    {
        if (_trackZoomAnchor is not { } anchor) return;
        int row = _tracks.FindIndex(track => track.Id == anchor.TrackId);
        if (row < 0) return;
        double localY = anchor.Fraction * (RowTop(row + 1) - RowTop(row));
        _trackZoomOffset = RowTop(row) + localY - anchor.PointerY;
        // ScrollViewer clamps against its arranged extent, which updates after row layout.
        Dispatcher.UIThread.Post(() =>
        {
            if (_trackZoomOffset is not { } y) return;
            _trackZoomOffset = null;
            _scroller.Offset = new Vector(_scroller.Offset.X, Math.Max(0, y));
        }, DispatcherPriority.Background);
    }

    // One relayout per frame however fast pointer moves arrive.
    private void ScheduleLiveRelayout()
    {
        if (_relayoutPending) return;
        _relayoutPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _relayoutPending = false;
            RelayoutRowsLive();
        }, DispatcherPriority.Render);
    }

    // Re-measure rows and move the existing header cards instead of rebuilding them all —
    // a full rebuild makes dozens of controls per track, too slow per pointer move on a big
    // song. A card is rebuilt only when its height crosses a layout tier, and only while few
    // cards cross at once: an Alt-drag over 40 tracks crossing together would stall a frame
    // (~7 ms a card), so those cards keep their old layout, clipped, until the release.
    private const int LiveTierRebuildLimit = 4;

    private void RelayoutRowsLive()
    {
        RebuildRowGeometry();
        var children = _headers.Children;
        int crossing = 0;
        for (int i = 0; i < _tracks.Count; i++)
            if (!IsSlimRow(_tracks[i]) && CardLayoutStale(_tracks[i], ClipAreaHeightAt(i))) crossing++;
        bool rebuildTiers = crossing <= LiveTierRebuildLimit;
        for (int i = 0; i < _tracks.Count; i++)
        {
            var t = _tracks[i];
            if (!_headerCards.TryGetValue(t.Id, out var hc)) continue;
            Control card = hc.card;
            double h = ClipAreaHeightAt(i);
            if (rebuildTiers && !IsSlimRow(t) && CardLayoutStale(t, h))
            {
                int at = children.IndexOf(card);
                var fresh = BuildHeaderCard(t);
                if (at >= 0) children[at] = fresh; else children.Insert(0, fresh);
                Canvas.SetLeft(fresh, 0);
                card = fresh;
            }
            Canvas.SetTop(card, RowTop(i));
            card.Height = h;
        }
        PlaceTakeHeaders();
        PlaceRowSeamGrips();
        _headers.Height = Math.Max(DefaultRowHeight, RowsHeight);
        _lanes.Height = _headers.Height;
        _overlay.Height = _lanes.Height;
        _lanes.InvalidateVisual();
        _overlay.InvalidateVisual();
    }

    // Header side of the row seams: a thin grip on each resizable row's bottom edge, above
    // the cards so it wins over the card's select/reorder gestures in that band only.
    private void AddRowSeamGrips()
    {
        _rowSeamGrips.Clear();
        for (int i = 0; i < _tracks.Count; i++)
        {
            var t = _tracks[i];
            if (IsSlimRow(t)) continue;
            var grip = RowSeamGrip(t.Id);
            _rowSeamGrips.Add((grip, t.Id));
            _headers.Children.Add(grip);
        }
        PlaceRowSeamGrips();
    }

    private void PlaceRowSeamGrips()
    {
        foreach (var (grip, id) in _rowSeamGrips)
        {
            int i = _tracks.FindIndex(t => t.Id == id);
            grip.IsVisible = i >= 0;
            if (i < 0) continue;
            grip.Width = _headerW;
            Canvas.SetLeft(grip, 0);
            Canvas.SetTop(grip, RowTop(i + 1) - SeamGrabPx / 2);
        }
    }

    private Border RowSeamGrip(int trackId)
    {
        var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
        var grip = new Border
        {
            Height = SeamGrabPx, Background = Brushes.Transparent, Child = line,
            Cursor = new Cursor(StandardCursorType.SizeNorthSouth),
        };
        grip.PointerEntered += (_, _) => line.Background = Brush("Brush.BorderStrong");
        grip.PointerExited += (_, _) => { if (!_rowResizing) line.Background = Brushes.Transparent; };
        grip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            if (e.ClickCount == 2) { ResetRowHeight(trackId); return; }
            BeginRowResize(trackId, e.GetPosition(_headers).Y, e.KeyModifiers);
            e.Pointer.Capture(grip);
        };
        grip.PointerMoved += (_, e) => { if (_rowResizing) { UpdateRowResize(e.GetPosition(_headers).Y); e.Handled = true; } };
        grip.PointerReleased += (_, e) =>
        {
            if (!_rowResizing) return;
            e.Handled = true;
            e.Pointer.Capture(null);
            line.Background = Brushes.Transparent;
            EndRowResize();
        };
        grip.PointerCaptureLost += (_, _) => { line.Background = Brushes.Transparent; EndRowResize(); };
        return grip;
    }

    // ---- footer row resize (return / master rows, specs/045) -----------------
    // The same snap and limits as a track row, but never "all tracks": Alt is ignored, and a
    // track-row gesture never reaches the footer. Five rows at most, so a drag simply rebuilds
    // the footer headers each frame.

    private bool _footerResizing, _footerResizeChanged;
    private int[] _footerResizeReturns = Array.Empty<int>();
    private bool _footerResizeMaster;
    private double _footerResizeStartH, _footerResizeStartY;
    private int _footerResizeRowsAbove;

    internal bool IsFooterResizing => _footerResizing;

    /// <summary>Footer row whose bottom edge is within the grab band of <paramref name="y"/>, or -1.</summary>
    internal int FooterSeamAtY(double y)
    {
        for (int i = 0; i + 1 < _footerRowTops.Length; i++)
            if (Math.Abs(y - _footerRowTops[i + 1]) <= SeamGrabPx / 2) return i;
        return -1;
    }

    // A return inside the selection takes the selected returns with it; the master goes alone.
    private (int[] returns, bool master) FooterResizeTargets(int footerRow)
    {
        if (footerRow >= _returns.Count) return (Array.Empty<int>(), true);
        int id = _returns[footerRow].Id;
        var sel = _returns.Where(r => IsTrackMultiSelected(r.Id)).Select(r => r.Id).ToArray();
        return (sel.Length > 1 && sel.Contains(id) ? sel : new[] { id }, false);
    }

    // pointerY is in ArrangementView coordinates: the footer is docked to the bottom and grows
    // upwards, so its own coordinates shift under the pointer while a row grows.
    internal void BeginFooterResize(int footerRow, double pointerY)
    {
        if (footerRow < 0 || footerRow > _returns.Count) return;
        (_footerResizeReturns, _footerResizeMaster) = FooterResizeTargets(footerRow);
        _footerResizing = true;
        _footerResizeChanged = false;
        _footerResizeStartH = FooterRowHeight(footerRow);
        _footerResizeStartY = pointerY;
        var targets = new HashSet<int>(_footerResizeReturns);
        _footerResizeRowsAbove = 0;
        for (int i = 0; i < footerRow && i < _returns.Count; i++)
            if (targets.Contains(_returns[i].Id)) _footerResizeRowsAbove++;
    }

    internal void UpdateFooterResize(double pointerY)
    {
        if (!_footerResizing) return;
        double h = SnapRowHeight(_footerResizeStartH + (pointerY - _footerResizeStartY) / (_footerResizeRowsAbove + 1));
        if (SetFooterHeightsRaw(_footerResizeReturns, _footerResizeMaster, h))
        {
            _footerResizeChanged = true;
            RelayoutFooterLive();
        }
    }

    internal void EndFooterResize()
    {
        if (!_footerResizing) return;
        _footerResizing = false;
        _footerResizeReturns = Array.Empty<int>();
        // After a drag, one full rebuild settles the cards (posted: the grip still holds the pointer).
        if (_footerResizeChanged) Dispatcher.UIThread.Post(RelayoutFooter, DispatcherPriority.Render);
    }

    /// <summary>Double-click on a footer seam: the row (or the selected returns) back to compact.</summary>
    internal void ResetFooterRowHeight(int footerRow)
    {
        _footerResizing = false;
        var (returns, master) = FooterResizeTargets(footerRow);
        SetFooterHeights(returns, master, DefaultFooterRowHeight);
    }

    internal void SetFooterHeights(IEnumerable<int> returnIds, bool master, double h)
    {
        if (SetFooterHeightsRaw(returnIds, master, h)) RelayoutFooter();
    }

    private bool SetFooterHeightsRaw(IEnumerable<int> returnIds, bool master, double h)
    {
        bool changed = false;
        foreach (var id in returnIds)
        {
            if (Math.Abs(StoredRowHeight(id) - h) < 0.5) continue;
            StoreRowHeight(id, h);
            changed = true;
        }
        if (master && Math.Abs(_masterHeight - ClampRowHeight(h)) >= 0.5)
        {
            _masterHeight = ClampRowHeight(h);
            changed = true;
        }
        return changed;
    }

    private void RelayoutFooter()
    {
        RebuildFooterGeometry();
        RebuildFooterHeaders();
        ApplyFooterHeight();
    }

    // Header side of a footer row's bottom seam, like a track row's grip.
    private Border FooterSeamGrip(int footerRow)
    {
        var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
        var grip = new Border
        {
            Height = SeamGrabPx, Background = Brushes.Transparent, Child = line,
            Cursor = new Cursor(StandardCursorType.SizeNorthSouth),
        };
        grip.PointerEntered += (_, _) => line.Background = Brush("Brush.BorderStrong");
        grip.PointerExited += (_, _) => { if (!_footerResizing) line.Background = Brushes.Transparent; };
        grip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            if (e.ClickCount == 2) { ResetFooterRowHeight(footerRow); return; }
            BeginFooterResize(footerRow, e.GetPosition(this).Y);
            e.Pointer.Capture(grip);
        };
        grip.PointerMoved += (_, e) => { if (_footerResizing) { UpdateFooterResize(e.GetPosition(this).Y); e.Handled = true; } };
        grip.PointerReleased += (_, e) =>
        {
            if (!_footerResizing) return;
            e.Handled = true;
            e.Pointer.Capture(null);
            line.Background = Brushes.Transparent;
            EndFooterResize();
        };
        grip.PointerCaptureLost += (_, _) => { line.Background = Brushes.Transparent; EndFooterResize(); };
        return grip;
    }

    // ---- column resize (drag the seam between headers and lanes) -------------

    private bool _colResizing;
    private double _colResizeStartW, _colResizeStartX;

    private double EffectiveHeaderW(double wanted)
    {
        double w = Math.Clamp(wanted, MinHeaderW, MaxHeaderW);
        double room = Bounds.Width - MinLanesW;   // a narrow window squeezes the lanes first, then the headers
        // Headers only (Modular, specs/095): the view is the column, the canvas beside it has the room.
        if (!_headersOnly && Bounds.Width > 0 && w > room) w = Math.Max(MinHeaderW, room);
        return Math.Round(w);
    }

    /// <summary>Apply a header width the user chose. <paramref name="final"/> rebuilds the
    /// cards so their inner layouts settle; during a drag only widths move.</summary>
    internal void SetHeaderWidth(double wanted, bool final)
    {
        _userHeaderW = Math.Round(Math.Clamp(wanted, MinHeaderW, MaxHeaderW));
        ApplyHeaderWidth(final);
    }

    private void ApplyHeaderWidth(bool final)
    {
        double w = EffectiveHeaderW(_userHeaderW);
        bool moved = Math.Abs(w - _headerW) >= 0.5;
        _headerW = w;
        foreach (var part in _headerColumnParts) part.Width = w;
        foreach (var hc in _headerCards.Values) hc.card.Width = w;
        foreach (var c in _footerHeaders.Children) c.Width = w;
        PlaceRowSeamGrips();
        PlaceColumnSeam();
        FitHeadersOnlyWidth();
        if (final)
        {
            RebuildHeaders();
            RebuildFooterHeaders();
        }
        if (moved) { _lanes.InvalidateVisual(); _overlay.InvalidateVisual(); }
    }

    // The window resized: re-clamp the effective width (the user's choice is kept).
    private void OnViewSizeChanged()
    {
        if (Math.Abs(EffectiveHeaderW(_userHeaderW) - _headerW) >= 0.5) ApplyHeaderWidth(final: true);
    }

    private Border BuildColumnSeam()
    {
        var line = new Border { Width = 1, HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent };
        var seam = new Border
        {
            Width = SeamGrabPx, VerticalAlignment = VerticalAlignment.Stretch,
            Background = Brushes.Transparent, Child = line,
            Cursor = new Cursor(StandardCursorType.SizeWestEast),
        };
        seam.PointerEntered += (_, _) => line.Background = Brush("Brush.BorderStrong");
        seam.PointerExited += (_, _) => { if (!_colResizing) line.Background = Brushes.Transparent; };
        seam.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(seam).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            if (e.ClickCount == 2) { _colResizing = false; SetHeaderWidth(DefaultHeaderW, final: true); return; }
            _colResizing = true;
            _colResizeStartW = _userHeaderW;
            _colResizeStartX = e.GetPosition(this).X;
            e.Pointer.Capture(seam);
        };
        seam.PointerMoved += (_, e) =>
        {
            if (!_colResizing) return;
            e.Handled = true;
            double dx = e.GetPosition(this).X - _colResizeStartX;
            SetHeaderWidth(_colResizeStartW + (_headersRight ? -dx : dx), final: false);
        };
        void End()
        {
            if (!_colResizing) return;
            _colResizing = false;
            line.Background = Brushes.Transparent;
            ApplyHeaderWidth(final: true);
        }
        seam.PointerReleased += (_, e) => { if (_colResizing) { e.Handled = true; e.Pointer.Capture(null); End(); } };
        seam.PointerCaptureLost += (_, _) => End();
        return seam;
    }

    private void PlaceColumnSeam()
    {
        if (_columnSeam is null) return;
        double inset = _headerW - SeamGrabPx / 2;
        _columnSeam.HorizontalAlignment = _headersRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        _columnSeam.Margin = _headersRight ? new Thickness(0, 0, inset, 0) : new Thickness(inset, 0, 0, 0);
    }

    // ---- header column side (specs/065) -----------------------------------------
    // Every horizontal band is a two-column grid: the header part and the lane part(s).
    // Moving the column to the right swaps those columns; hit-testing is relative to the
    // header canvases and the lane controls, so the gestures need no change.

    private bool _headersRight;
    private readonly List<(Grid grid, Control header, Control[] lanes)> _sideRows = new();
    // Header-column borders whose 1 px divider must face the lanes.
    private readonly List<Border> _columnDividers = new();
    private Border _columnBackdrop = null!;

    private Thickness ColumnDivider => _headersRight ? new Thickness(1, 0, 0, 0) : new Thickness(0, 0, 1, 0);
    // A header card also keeps its bottom rule.
    private Thickness CardBorder => _headersRight ? new Thickness(1, 0, 0, 1) : new Thickness(0, 0, 1, 1);

    /// <summary>The track-header column sits on the right of the lanes (View ▸ Track headers
    /// on the right, Settings → Appearance). A per-user view preference, not project state.</summary>
    public bool HeadersOnRight
    {
        get => _headersRight;
        set
        {
            if (_headersRight == value) return;
            _headersRight = value;
            ApplyHeaderSide();
        }
    }

    private void AddSideRow(Grid grid, Control header, params Control[] lanes)
    {
        _sideRows.Add((grid, header, lanes));
        PlaceSideRow(grid, header, lanes);
    }

    private void PlaceSideRow(Grid grid, Control header, Control[] lanes)
    {
        grid.ColumnDefinitions = new ColumnDefinitions(_headersRight ? "*,Auto" : "Auto,*");
        Grid.SetColumn(header, _headersRight ? 1 : 0);
        foreach (var lane in lanes) Grid.SetColumn(lane, _headersRight ? 0 : 1);
    }

    private void ApplyHeaderSide()
    {
        foreach (var (grid, header, lanes) in _sideRows) PlaceSideRow(grid, header, lanes);
        foreach (var b in _columnDividers) b.BorderThickness = ColumnDivider;
        _columnBackdrop.HorizontalAlignment = _headersRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        PlaceColumnSeam();
        FitHeadersOnlyWidth();
        // The cards carry their own divider: rebuild them with it on the new side.
        RebuildHeaders();
        RebuildFooterHeaders();
        _lanes.InvalidateVisual();
        _overlay.InvalidateVisual();
        _footerLanes.InvalidateVisual();
    }

    // ---- duplicate / copy / paste carry the height ----------------------------

    private bool CopyTracksToClipboard(IReadOnlyList<int> ids)
    {
        if (_engine?.Tracks is not { } tracks || ids.Count == 0 || !tracks.Copy(ids.ToArray())) return false;
        _clipboardHeights = ids.Select(id => _trackHeights.TryGetValue(id, out var h) ? h : (double?)null).ToList();
        return true;
    }

    // Engine copies come back in the order asked; when a group brought its children along the
    // counts differ and the pairing is unknown, so those copies keep the default height.
    private void CarryHeights(IReadOnlyList<double?> heights, IReadOnlyList<int> newIds)
    {
        if (heights.Count != newIds.Count) return;
        for (int i = 0; i < newIds.Count; i++)
            if (heights[i] is { } h) StoreRowHeight(newIds[i], h);
    }

    private void CarryHeightsFrom(IReadOnlyList<int> sourceIds, IReadOnlyList<int> newIds)
        => CarryHeights(sourceIds.Select(id => _trackHeights.TryGetValue(id, out var h) ? h : (double?)null).ToList(), newIds);

    // ---- sidecar persistence --------------------------------------------------

    private const string TrackViewSidecar = "track-view.json";

    private sealed class TrackViewDto
    {
        [JsonPropertyName("version")] public int Version { get; set; } = 1;
        [JsonPropertyName("headerWidth")] public double? HeaderWidth { get; set; }
        [JsonPropertyName("trackHeights")] public List<TrackHeightDto> TrackHeights { get; set; } = new();
        // specs/045: return rows ride in trackHeights by index; the master has no index.
        [JsonPropertyName("masterHeight")] public double? MasterHeight { get; set; }
        // specs/070: folded groups by track index, shared with the Mixer. Additive — version stays 1.
        [JsonPropertyName("collapsedGroups")] public List<int>? CollapsedGroups { get; set; }
        // specs/099: the master Tempo lane's shown range (FR-003a). Additive — version stays 1.
        [JsonPropertyName("tempoLaneMin")] public double? TempoLaneMin { get; set; }
        [JsonPropertyName("tempoLaneMax")] public double? TempoLaneMax { get; set; }
        // specs/138: tracks showing their automation lane on their own (-1 = master). Additive — version stays 1.
        [JsonPropertyName("automationShown")] public List<int>? AutomationShown { get; set; }
    }

    private sealed class TrackHeightDto
    {
        [JsonPropertyName("index")] public int Index { get; set; }
        [JsonPropertyName("height")] public double Height { get; set; }
    }

    /// <summary>Write the track, return and master heights, the header width and the folded groups
    /// into a .nota bundle, keyed by track index (ids only last a session). Cosmetic — a failure here never fails the save.</summary>
    public void SaveTrackView(string bundleDir)
    {
        var path = System.IO.Path.Combine(bundleDir, TrackViewSidecar);
        try
        {
            var dto = new TrackViewDto();
            if (Math.Abs(_userHeaderW - DefaultHeaderW) >= 0.5) dto.HeaderWidth = _userHeaderW;
            if (_engine is not null)
                for (int i = 0; i < _engine.Tracks.Count; i++)
                    if (_engine.Tracks.TryGetSnapshot(i, out var ti))
                    {
                        if (_trackZoomHeights.TryGetValue(ti.Id, out var zoom))
                            dto.TrackHeights.Add(new TrackHeightDto { Index = i, Height = zoom.Target });
                        else if (_trackHeights.TryGetValue(ti.Id, out var h))
                            dto.TrackHeights.Add(new TrackHeightDto { Index = i, Height = h });
                    }
            if (Math.Abs(_masterHeight - DefaultFooterRowHeight) >= 0.5) dto.MasterHeight = _masterHeight;
            if (_engine is not null && _fold.Folded.Count > 0)
            {
                var folded = new List<int>();
                for (int i = 0; i < _engine.Tracks.Count; i++)
                    if (_engine.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == TrackKind.Group && _fold.IsFolded(ti.Id)) folded.Add(i);
                if (folded.Count > 0) dto.CollapsedGroups = folded;
            }
            if (TempoLaneRange is { } tr) (dto.TempoLaneMin, dto.TempoLaneMax) = (tr.Min, tr.Max);
            dto.AutomationShown = AutoShown.Save(_engine?.Tracks, _masterVm.Id);
            if (dto.HeaderWidth is null && dto.TrackHeights.Count == 0 && dto.MasterHeight is null && dto.CollapsedGroups is null
                && (dto.TempoLaneMin, dto.AutomationShown) is (null, null))
            {
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
                return;
            }
            System.IO.File.WriteAllText(path, JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* layout is cosmetic — never block a save */ }
    }

    /// <summary>Read the layout back out of a bundle (absent / corrupt / newer → defaults).
    /// Call after the engine holds the loaded project, before the arrangement refreshes.</summary>
    public void LoadTrackView(string bundleDir)
    {
        ResetTrackView();
        var path = System.IO.Path.Combine(bundleDir, TrackViewSidecar);
        if (!System.IO.File.Exists(path) || _engine is null) return;
        try
        {
            var dto = JsonSerializer.Deserialize<TrackViewDto>(System.IO.File.ReadAllText(path));
            if (dto is null || dto.Version > 1) return;
            if (dto.HeaderWidth is { } w) _userHeaderW = Math.Round(Math.Clamp(w, MinHeaderW, MaxHeaderW));
            foreach (var th in dto.TrackHeights)   // tracks and returns alike (specs/045)
                if (th.Index >= 0 && _engine.Tracks.TryGetSnapshot(th.Index, out var ti))
                    StoreRowHeight(ti.Id, th.Height);
            if (dto.MasterHeight is { } mh) _masterHeight = ClampRowHeight(mh);
            if (dto.TempoLaneMin is { } tmin && dto.TempoLaneMax is { } tmax) TempoLaneRange = (tmin, tmax);
            AutoShown.Restore(dto.AutomationShown, _engine.Tracks, _engine.MasterTrackId);
            if (dto.CollapsedGroups is { } groups)   // an index out of range or not a group is skipped
            {
                var ids = new List<int>();
                foreach (int idx in groups)
                    if (idx >= 0 && _engine.Tracks.TryGetSnapshot(idx, out var gi) && gi.Kind == TrackKind.Group) ids.Add(gi.Id);
                _fold.Set(ids);
            }
        }
        catch { /* a corrupt sidecar just means the default layout */ }
        finally { ApplyHeaderWidth(final: false); }
    }

    /// <summary>Back to the default layout (New project, or before a load).</summary>
    public void ResetTrackView()
    {
        StopTrackZoom();
        _trackHeights.Clear();
        _fold.Clear();
        _masterHeight = DefaultFooterRowHeight;
        TempoLaneRange = null;
        AutoShown.Restore(null, null, -1);   // no track shows its lane alone
        _clipboardHeights = null;
        _userHeaderW = DefaultHeaderW;
        ApplyHeaderWidth(final: false);
    }
}
