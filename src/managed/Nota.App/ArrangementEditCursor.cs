// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Arrangement · edit cursor (specs/158, #1560): a second, stationary line for Split and Paste
// while the playhead runs. A lane click during playback places it; it stays after Stop, until
// the next lane click or Esc.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Application.Palette;

namespace Nota.App;

/// <param name="playing">Whether the transport runs, recording included.</param>
/// <param name="redraw">Redraws the arrangement.</param>
internal sealed class ArrangementEditCursor(ArrangementView view, Func<bool> playing, Action redraw)
{
    /// <summary>Px at each end of the ruler that an arrow to something out of view takes.</summary>
    public const double ArrowZone = 14;

    // Ink, never orange: orange is the playhead.
    private static readonly IBrush Ink = NotaPalette.TextPrimary;
    private static readonly IPen Dashed = new Pen(Ink, 1, new DashStyle([3, 3], 0));
    private static readonly IPen Solid = new Pen(Ink, 2);

    /// <summary>Where it stands, or null when there is none.</summary>
    public double? Beat { get; private set; }

    /// <summary>Where an edit lands: the cursor, else the playhead.</summary>
    public double At => Math.Max(0.0, Beat ?? view.PlayheadBeats);

    /// <summary>Raised when it appears or goes, not when it moves.</summary>
    public event Action? Toggled;

    // The names that say where an edit lands.
    public string SplitDone => Beat is null ? Loc.T("main.menu.split_clip_s_at_playhead") : Loc.T("main.menu.split_clip_s_at_edit_cursor");
    public string NothingToSplit => Beat is null ? Loc.T("main.menu.select_a_range_or_a") : Loc.T("main.menu.select_a_range_or_clip_at_edit_cursor");
    public string NoSection => Beat is null ? Loc.T("arrangement.sections.no_section_at_the_playhead") : Loc.T("arrangement.sections.no_section_at_the_edit_cursor");

    /// <summary>Names the Split command, in the palette and the menu, after the place it cuts at.</summary>
    public void Name(PaletteCommand? split, NativeMenuItem? item)
    {
        string title = Beat is null ? Loc.T("commands.split_at_playhead") : Loc.T("commands.split_at_edit_cursor");
        if (split is not null) split.Title = title;
        if (item is not null) item.Header = title;
    }

    /// <summary>A click on a lane or a clip. Stopped, it moves the playhead and the cursor goes.
    /// Playing, it places the cursor and pauses Follow, so the place stays in view. A Ctrl, Cmd
    /// or Shift click selects and leaves the cursor as it is.</summary>
    /// <param name="snap">The grid of the axis that was clicked; the Arrangement's when null.</param>
    public void Click(double beat, KeyModifiers keys, Func<double, double>? snap = null)
    {
        bool plain = (keys & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Shift)) == 0;
        if (!playing())
        {
            if (plain) Clear();
            view.SeekTo(beat, snap);
            return;
        }
        if (!plain) return;
        Set(Math.Max(0, (snap ?? view.Snap)(beat)));
        view.NoteManualScroll();
    }

    /// <summary>Removes it. False when there was none.</summary>
    public bool Clear()
    {
        if (Beat is null) return false;
        Set(null);
        return true;
    }

    private void Set(double? beat)
    {
        bool toggled = beat is null != Beat is null;
        Beat = beat;
        redraw();
        if (toggled) Toggled?.Invoke();
    }

    // -1 out of view on the left, 1 on the right, 0 in view or none.
    private int Side(double width)
        => Beat is not { } beat || width <= 0 ? 0 : view.BeatToX(beat) is var x && x < 0 ? -1 : x > width ? 1 : 0;

    // The arrow's left edge. The playhead's arrow keeps the outer place when both point the same way.
    private double ArrowLeft(int side, double width)
    {
        double inset = view.PlayheadOffscreen() == side ? ArrowZone : 0;
        return side < 0 ? inset : width - ArrowZone - inset;
    }

    /// <summary>A press on the ruler at <paramref name="x"/>: on the arrow, brings the cursor into view.</summary>
    public bool RevealAt(double x, double width)
    {
        int side = Side(width);
        if (side == 0 || x < ArrowLeft(side, width) || x > ArrowLeft(side, width) + ArrowZone) return false;
        view.ApplyOverviewView(view.PixelsPerBeat, view.ScrollBeatForX(Beat!.Value, width * 0.25));
        return true;
    }

    /// <summary>The flag at the foot of the ruler, or the arrow when it is out of view.</summary>
    public void DrawOnRuler(DrawingContext ctx, double width, double height, IBrush ground)
    {
        if (Beat is not { } beat) return;
        int side = Side(width);
        if (side == 0)
        {
            double x = view.BeatToX(beat);
            Triangle(ctx, new(x - 4.5, height), new(x + 4.5, height), new(x, height - 6));
            return;
        }
        double left = ArrowLeft(side, width), middle = height / 2;
        ctx.FillRectangle(ground, new Rect(left, 0, ArrowZone, height));   // over a bar label
        double tip = side < 0 ? left + 4 : left + ArrowZone - 4, back = tip - side * 6;
        Triangle(ctx, new(tip, middle), new(back, middle - 4.5), new(back, middle + 4.5));
    }

    /// <summary>The line across the tracks, solid on the one a paste lands on.</summary>
    public void DrawOnLanes(DrawingContext ctx, double width, double height)
    {
        DrawLine(ctx, width, height);
        if (Beat is not { } beat || Side(width) != 0) return;
        int row = view.RowOfTrack(view.PasteTargetTrackId());
        if (row < 0) return;
        double x = view.BeatToX(beat), top = view.RowTop(row);
        ctx.DrawLine(Solid, new Point(x, top), new Point(x, top + view.ClipAreaHeightAt(row)));
    }

    public void DrawLine(DrawingContext ctx, double width, double height)
    {
        if (Beat is not { } beat || Side(width) != 0) return;
        double x = view.BeatToX(beat);
        ctx.DrawLine(Dashed, new Point(x, 0), new Point(x, height));
    }

    /// <summary>The line on an axis of its own (Modular's timeline).</summary>
    public void DrawLine(DrawingContext ctx, Func<double, double> toX, double width, double height)
    {
        if (Beat is not { } beat || toX(beat) is not (>= 0 and var x) || x > width) return;
        ctx.DrawLine(Dashed, new Point(x, 0), new Point(x, height));
    }

    private static void Triangle(DrawingContext ctx, Point a, Point b, Point c)
    {
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(a, true);
            g.LineTo(b);
            g.LineTo(c);
            g.EndFigure(true);
        }
        ctx.DrawGeometry(Ink, null, shape);
    }
}
