// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The clip editors' tool state and tool options (specs/125, FR-013–FR-015): one ToolState for
// the whole session, so every piano roll and audio editor — docked or detached — shares the
// primary tool, the secondary tool and the hold. The primary tool starts as Select on every
// launch; the secondary tool and the options are settings (loaded and stored with the panel
// preferences). No Avalonia here.

using System;
using Nota.Application;
using Nota.Application.Editing.EditTools;

namespace Nota.App;

internal static class ClipToolPrefs
{
    public static ToolState State { get; } = new();
    public static SelectOptions Select { get; private set; } = new();
    public static DrawOptions Draw { get; private set; } = new();
    public static EraseOptions Erase { get; private set; } = new();
    public static PaintOptions Paint { get; private set; } = new();
    public static LineOptions Line { get; private set; } = new();
    public static SplitOptions Split { get; private set; } = new();
    /// <summary>Keep drawn notes in the scale (US5): Draw, Paint, Line and chord tones land on the clip's scale.</summary>
    public static bool KeepInScale { get; private set; }

    /// <summary>The tool state or an option changed (the palette repaints, the editors re-hint).</summary>
    public static event Action? Changed;

    /// <summary>A setting changed that the main window saves.</summary>
    public static event Action? Persist;

    static ClipToolPrefs()
    {
        EditTool secondary = State.Secondary;
        State.Changed += () =>
        {
            Changed?.Invoke();
            if (State.Secondary != secondary) { secondary = State.Secondary; Persist?.Invoke(); }
        };
    }

    public static void Load(Settings s)
    {
        State.SetSecondary(s.ClipSecondaryTool);
        Select = s.ClipSelectOptions ?? new();
        Draw = (s.ClipDrawOptions ?? new()).Valid();
        Erase = s.ClipEraseOptions ?? new();
        Paint = (s.ClipPaintOptions ?? new()).Valid();
        Line = (s.ClipLineOptions ?? new()).Valid();
        Split = s.ClipSplitOptions ?? new();
        KeepInScale = s.ClipKeepInScale;
        Changed?.Invoke();
    }

    public static void Store(Settings s)
    {
        s.ClipSecondaryTool = State.Secondary;
        s.ClipSelectOptions = Select;
        s.ClipDrawOptions = Draw;
        s.ClipEraseOptions = Erase;
        s.ClipPaintOptions = Paint;
        s.ClipLineOptions = Line;
        s.ClipSplitOptions = Split;
        s.ClipKeepInScale = KeepInScale;
    }

    public static void SetSelect(SelectOptions o) { if (o == Select) return; Select = o; Changed?.Invoke(); Persist?.Invoke(); }
    public static void SetDraw(DrawOptions o) { o = o.Valid(); if (o == Draw) return; Draw = o; Changed?.Invoke(); Persist?.Invoke(); }
    public static void SetErase(EraseOptions o) { if (o == Erase) return; Erase = o; Changed?.Invoke(); Persist?.Invoke(); }
    public static void SetPaint(PaintOptions o) { o = o.Valid(); if (o == Paint) return; Paint = o; Changed?.Invoke(); Persist?.Invoke(); }
    public static void SetLine(LineOptions o) { o = o.Valid(); if (o == Line) return; Line = o; Changed?.Invoke(); Persist?.Invoke(); }
    public static void SetSplit(SplitOptions o) { if (o == Split) return; Split = o; Changed?.Invoke(); Persist?.Invoke(); }
    public static void SetKeepInScale(bool on) { if (on == KeepInScale) return; KeepInScale = on; Changed?.Invoke(); Persist?.Invoke(); }
}
