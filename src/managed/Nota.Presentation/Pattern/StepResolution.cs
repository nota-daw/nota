// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// One Pattern row's step grid (specs/122): a step length in beats, straight or triplet. Every
// row of the Pattern tab spans the whole clip at its own resolution, so this is the one place
// that turns beats into steps and back; the view, detection and the note edits all share it.

namespace Nota.Presentation.Pattern;

public sealed class StepResolution
{
    /// <summary>A note start this close to a step boundary counts as on the grid (±1/64 beat).</summary>
    public const double Tolerance = 1.0 / 64;
    private const double Eps = 1e-9;

    public string Id { get; }
    public double Beats { get; }
    public bool Triplet => Id.EndsWith('T');

    private StepResolution(string id, double beats) { Id = id; Beats = beats; }

    public static readonly StepResolution Quarter = new("1/4", 1);
    public static readonly StepResolution Eighth = new("1/8", 1.0 / 2);
    public static readonly StepResolution Sixteenth = new("1/16", 1.0 / 4);
    public static readonly StepResolution ThirtySecond = new("1/32", 1.0 / 8);
    public static readonly StepResolution QuarterT = new("1/4T", 2.0 / 3);
    public static readonly StepResolution EighthT = new("1/8T", 1.0 / 3);
    public static readonly StepResolution SixteenthT = new("1/16T", 1.0 / 6);
    public static readonly StepResolution ThirtySecondT = new("1/32T", 1.0 / 12);

    /// <summary>The default for a row with nothing to go on.</summary>
    public static StepResolution Default => Sixteenth;

    /// <summary>Straight resolutions, coarse to fine.</summary>
    public static readonly IReadOnlyList<StepResolution> Straight = new[] { Quarter, Eighth, Sixteenth, ThirtySecond };
    /// <summary>Triplet resolutions, coarse to fine.</summary>
    public static readonly IReadOnlyList<StepResolution> Triplets = new[] { QuarterT, EighthT, SixteenthT, ThirtySecondT };
    /// <summary>All eight, in the order detection tries them: each triplet right after its straight neighbour.</summary>
    public static readonly IReadOnlyList<StepResolution> DetectOrder =
        new[] { Quarter, QuarterT, Eighth, EighthT, Sixteenth, SixteenthT, ThirtySecond, ThirtySecondT };

    public static StepResolution? Parse(string? id)
    {
        if (id is null) return null;
        foreach (var r in DetectOrder) if (r.Id == id) return r;
        return null;
    }

    /// <summary>Steps over a clip of <paramref name="lengthBeats"/>; the last one may be partial.</summary>
    public int StepCount(double lengthBeats) => Math.Max(1, (int)Math.Ceiling(lengthBeats / Beats - Eps));

    /// <summary>The step a beat falls in (for drawing a note in its cell).</summary>
    public int StepOf(double beat) => (int)Math.Floor(beat / Beats + Eps);

    public double BeatOf(int step) => step * Beats;

    /// <summary>Length of a note the grid places on <paramref name="step"/>: one step, cut at the clip end.</summary>
    public double NoteLength(int step, double lengthBeats) => Math.Max(Eps, Math.Min(Beats, lengthBeats - BeatOf(step)));

    /// <summary>The beat sits on a step boundary, within <see cref="Tolerance"/>.</summary>
    public bool OnGrid(double beat) => Math.Abs(beat - Math.Round(beat / Beats) * Beats) <= Tolerance + Eps;

    public override string ToString() => Id;
}
