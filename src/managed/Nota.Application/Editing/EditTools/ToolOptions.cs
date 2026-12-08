// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Each edit tool's options (specs/125, FR-013, data-model.md § Tool options), shown next to the
// palette and remembered across restarts. Velocity clamps to 1–127, a step must be one the
// snap chip offers (the ladder of GridStep), and an unknown chord reads as Off.

using System;

namespace Nota.Application.Editing.EditTools;

public enum SelectShape { Marquee, Lasso }
public enum EraseTarget { Notes, Lane, Both }
public enum PaintPattern { Repeat, Up, Down, Random }
public enum LineShape { Line, Curve, Steps }
public enum CutAt { Grid, Pointer }

public sealed record SelectOptions
{
    public SelectShape Shape { get; init; } = SelectShape.Marquee;
}

public sealed record DrawOptions
{
    /// <summary>The placed note's length: null = the last used length, else a grid step.</summary>
    public GridStep? Length { get; init; }
    public int Velocity { get; init; } = 100;
    /// <summary>A chord id from <see cref="Chords"/>, or "off".</summary>
    public string Chord { get; init; } = Chords.Off;

    public DrawOptions Valid() => this with
    {
        Length = Length?.Normalize(),
        Velocity = ToolOptions.ClampVelocity(Velocity),
        Chord = Chords.Known(Chord) ? Chord : Chords.Off,
    };
}

public sealed record EraseOptions
{
    public EraseTarget Target { get; init; } = EraseTarget.Notes;

    public bool Notes => Target is EraseTarget.Notes or EraseTarget.Both;
    public bool Lanes => Target is EraseTarget.Lane or EraseTarget.Both;
}

public sealed record PaintOptions
{
    public GridStep Step { get; init; } = ToolOptions.Sixteenth;
    public PaintPattern Pattern { get; init; } = PaintPattern.Repeat;
    public int Velocity { get; init; } = 100;

    public PaintOptions Valid() => this with { Step = Step.Normalize(), Velocity = ToolOptions.ClampVelocity(Velocity) };
}

public sealed record LineOptions
{
    public LineShape Shape { get; init; } = LineShape.Line;
    public GridStep Step { get; init; } = ToolOptions.Sixteenth;

    public LineOptions Valid() => this with { Step = Step.Normalize() };
}

public sealed record SplitOptions
{
    public CutAt CutAt { get; init; } = CutAt.Grid;
    /// <summary>Cut every note the cut crosses, not only the one under the pointer (⇧ does it for one cut).</summary>
    public bool AllUnderCut { get; init; }
}

public static class ToolOptions
{
    public static readonly GridStep Sixteenth = GridStep.Of(1, false);

    public static int ClampVelocity(int v) => Math.Clamp(v, 1, 127);
}
