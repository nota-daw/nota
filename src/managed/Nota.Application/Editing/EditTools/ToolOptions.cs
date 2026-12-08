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

public static class ToolOptions
{
    public static int ClampVelocity(int v) => Math.Clamp(v, 1, 127);
}
