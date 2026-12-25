// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Arrangement;

/// <summary>The automation lane a gesture was pressed on. A row can show another lane while the
/// button is still down; the gesture may write only while its own lane is shown.</summary>
public sealed class LaneHold<TLane> where TLane : struct, IEquatable<TLane>
{
    private TLane? _lane;

    /// <summary>The gesture has written to its lane.</summary>
    public bool HasWritten { get; private set; }

    public void Press(TLane lane)
    {
        _lane = lane;
        HasWritten = false;
    }

    /// <summary>True while the gesture is live and its row still shows the pressed lane.</summary>
    public bool Holds(TLane shown) => _lane is { } lane && lane.Equals(shown);

    /// <summary>Counts a write. True for the gesture's first one, which takes the undo step.</summary>
    public bool FirstWrite()
    {
        bool first = !HasWritten;
        HasWritten = true;
        return first;
    }

    public void Release()
    {
        _lane = null;
        HasWritten = false;
    }
}
