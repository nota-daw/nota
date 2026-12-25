// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application.Editing;

public enum TrimEdge { None, Start, End }

/// <summary>
/// The part of a clip's content that plays, and the drag of one of its edges. The unit is the
/// content's own: beats of the warp, or frames of the source. A drag belongs to the bounds it was
/// pressed on, so it ends when the clip comes back with other ones.
/// </summary>
/// <param name="slides">Dragging the start keeps the length, so the end moves along.</param>
public sealed class TrimWindow(bool slides = false)
{
    private (double Start, double End) _loaded;

    public double Start { get; private set; }
    public double End { get; private set; }
    /// <summary>The length of the whole content. 0 when the clip has no such bounds.</summary>
    public double Total { get; private set; }
    public double Length => End - Start;
    public bool IsShown => Total > 0;
    public TrimEdge Held { get; private set; }
    /// <summary>The length when the edge was pressed.</summary>
    public double PressLength => _loaded.End - _loaded.Start;

    /// <summary>These are the clip's bounds as last loaded, whatever a drag shows.</summary>
    public bool IsLoaded(double start, double end, double total) => (start, end) == _loaded && total == Total;

    /// <summary>Takes the clip's bounds. The same bounds again leave a drag alone. True when a drag ended.</summary>
    public bool Load(double start, double end, double total)
    {
        bool held = Held != TrimEdge.None;
        if (held && IsLoaded(start, end, total)) return false;
        Held = TrimEdge.None;
        (_loaded, Start, End, Total) = ((start, end), start, end, total);
        return held;
    }

    public void Press(TrimEdge edge) => Held = edge;

    /// <summary>Moves the held edge, inside the content and at least <paramref name="min"/> from the other one.</summary>
    public void Drag(double to, double min)
    {
        double length = Length;
        if (Held == TrimEdge.Start)
        {
            Start = Math.Clamp(to, 0, Math.Max(0, End - min));
            if (slides) End = Start + length;
        }
        else if (Held == TrimEdge.End) End = Math.Clamp(to, Math.Min(Total, Start + min), Total);
    }

    /// <summary>Ends the drag with its bounds. False when nothing is held.</summary>
    public bool Release()
    {
        bool held = Held != TrimEdge.None;
        Held = TrimEdge.None;
        return held;
    }

    /// <summary>Ends the drag with the clip's own bounds.</summary>
    public bool Cancel()
    {
        if (!Release()) return false;
        (Start, End) = _loaded;
        return true;
    }
}
