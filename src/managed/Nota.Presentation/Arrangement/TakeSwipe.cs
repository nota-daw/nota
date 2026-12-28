// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Arrangement;

/// <summary>The range swiped over one take lane, fixed to the track and take it started on.
/// A press that never travels is a click: it comps nothing.</summary>
public sealed class TakeSwipe(double threshold)
{
    private double _pressX, _from, _to;
    private bool _moved;

    public bool IsActive { get; private set; }
    public int TrackId { get; private set; }
    public int TakeId { get; private set; }

    public void Press(int trackId, int takeId, double x, double beat)
    {
        (TrackId, TakeId, _pressX) = (trackId, takeId, x);
        _from = _to = Math.Max(0, beat);
        _moved = false;
        IsActive = true;
    }

    /// <summary>True once the pointer has travelled past the click threshold.</summary>
    public bool Travels(double x) => IsActive && (_moved |= Math.Abs(x - _pressX) >= threshold);

    /// <summary>Extends the range to <paramref name="beat"/>. True when it changed.</summary>
    public bool ExtendTo(double beat)
    {
        beat = Math.Max(0, beat);
        if (!IsActive || !_moved || beat == _to) return false;
        _to = beat;
        return true;
    }

    /// <summary>The range to draw on this take's lane, or null when there is none.</summary>
    public (double Start, double End)? RangeOn(int trackId, int takeId)
        => IsActive && trackId == TrackId && takeId == TakeId ? Range : null;

    /// <summary>Ends the swipe. The range to comp, or null for a click or an empty range.</summary>
    public (double Start, double End)? Release()
    {
        var range = IsActive && _moved ? Range : null;
        Cancel();
        return range;
    }

    /// <summary>Drops the swipe; it comps nothing.</summary>
    public void Cancel()
    {
        IsActive = false;
        _moved = false;
    }

    private (double Start, double End)? Range
        => Math.Abs(_to - _from) < 1e-9 ? null : (Math.Min(_from, _to), Math.Max(_from, _to));
}
