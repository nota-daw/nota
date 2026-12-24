// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// One pointer gesture on a clip's or a lane's points, heard while it lasts (specs/145, #117).
// Every update is an ordinary engine edit inside one undo group, so the gesture is one step
// however long it is, and a cancel takes the group back and leaves none (research R1). If
// any other edit is made meanwhile, the gesture stops writing: the clip may now be another one
// that looks the same, and a cancel would take that edit back too.

using System;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

/// <summary>Reads what a gesture edits. Null when it is gone.</summary>
public delegate (object Owner, AutomationPoint[] Points)? EnvelopeReader();

public sealed class LiveEnvelopeEdit
{
    private readonly EditHistory _history;
    private readonly EnvelopeReader _read;
    private readonly Action<AutomationPoint[]> _write;
    private readonly object? _owner;
    private readonly AutomationPoint[] _before = [];
    private AutomationPoint[] _written;
    private ulong _edits;   // the engine's count after the last write
    private bool _grouped, _done;

    /// <summary>Starts holding the envelope as it is now; nothing is written until it changes.</summary>
    public LiveEnvelopeEdit(EditHistory history, EnvelopeReader read, Action<AutomationPoint[]> write)
    {
        (_history, _read, _write) = (history, read, write);
        if (read() is { } now) (_owner, _before) = now;
        else _done = true;
        _written = _before;
        _edits = history.EditCount;
    }

    /// <summary>The points from before the gesture.</summary>
    public AutomationPoint[] Before => _before;

    /// <summary>Makes the engine play these points. False when the gesture has ended.</summary>
    public bool Update(AutomationPoint[] points)
    {
        if (_done) return false;
        if (!StillOurs()) { Close(); return false; }
        if (points.SequenceEqual(_written)) return true;
        if (!_grouped) { _history.BeginGroup(); _grouped = true; }
        _write(points);
        _written = _read()?.Points ?? points;
        _edits = _history.EditCount;
        return true;
    }

    /// <summary>Ends the gesture as one undo step, or none when it ended where it began.</summary>
    public void Commit(AutomationPoint[] points)
    {
        if (Update(points) && _grouped && _written.SequenceEqual(_before)) Cancel();
        else Close();
    }

    /// <summary>Puts the envelope back and leaves no undo step.</summary>
    public void Cancel()
    {
        if (_grouped && !_done && StillOurs()) { _done = true; _grouped = false; _history.CancelGroup(); }
        else Close();
    }

    private bool StillOurs() => _history.EditCount == _edits && _read() is { } now && Equals(now.Owner, _owner) && now.Points.SequenceEqual(_written);

    private void Close()
    {
        _done = true;
        if (_grouped) _history.EndGroup();
        _grouped = false;
    }
}
