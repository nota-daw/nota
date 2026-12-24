// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Arrangement;

/// <summary>One clip of a trim drag (#1247, 039): the edges it had when the drag started and
/// the ones the drag gives it now. The preview draws these edges and the release commits them.</summary>
public sealed class ClipTrim(int track, int clip, bool midi, double start, double length)
{
    public int Track { get; } = track;
    public int Clip { get; } = clip;
    public bool Midi { get; } = midi;
    public double OriginalStart { get; } = start;
    public double OriginalLength { get; } = length;
    public double Start { get; private set; } = start;
    public double Length { get; private set; } = length;

    /// <summary>Moves the left edge by <paramref name="delta"/> beats. The right edge stays, the
    /// clip keeps at least <paramref name="minimum"/> beats and never starts before the song.</summary>
    public void Left(double delta, double minimum)
    {
        double end = OriginalStart + OriginalLength;
        Start = Math.Clamp(OriginalStart + delta, 0, end - minimum);
        Length = end - Start;
    }

    /// <summary>Moves the right edge by <paramref name="delta"/> beats, keeping the start.</summary>
    public void Right(double delta, double minimum)
    {
        Start = OriginalStart;
        Length = Math.Max(minimum, OriginalLength + delta);
    }

    /// <summary>Takes edges already decided for the grabbed clip.</summary>
    public ClipTrim At(double start, double length)
    {
        (Start, Length) = (start, length);
        return this;
    }

    /// <summary>The order to apply a trim of several clips in: the leading edge first, so a
    /// growing clip cannot carve into a selected neighbour that has not moved yet.</summary>
    public static IReadOnlyList<ClipTrim> InCommitOrder(IEnumerable<ClipTrim> clips, bool rightEdge)
        => (rightEdge ? clips.OrderByDescending(c => c.Start) : clips.OrderBy(c => c.Start)).ToArray();
}
