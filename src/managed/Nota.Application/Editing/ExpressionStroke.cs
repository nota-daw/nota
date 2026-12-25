// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A freehand expression-lane stroke (Bend, Pressure, Slide), kept in beat order with a cursor
// at the last sample so one beat can only ever hold one value (#1329). Going back over beats
// already drawn replaces them: the samples the pointer sweeps on the way back are dropped
// instead of being left beside the new pass for a zigzag curve.

using System.Collections.Generic;

namespace Nota.Application.Editing;

public sealed class ExpressionStroke
{
    private readonly LinkedList<(double Beat, float Value)> _samples = new();
    private LinkedListNode<(double Beat, float Value)>? _cursor;
    private (double Beat, float Value) _pressed;   // the first sample, kept for straight lines

    public bool IsEmpty => _cursor is null;
    public int Count => _samples.Count;

    /// <summary>The last sample the pointer placed.</summary>
    public (double Beat, float Value) Current => _cursor!.Value;

    public void Clear()
    {
        _samples.Clear();
        _cursor = null;
        _pressed = default;
    }

    /// <summary>Adds a pointer sample: samples the pointer sweeps over on its way there leave
    /// the stroke, and a sample at the cursor's own beat replaces it.</summary>
    public void Add((double Beat, float Value) sample)
    {
        if (_cursor is not { } cursor)
        {
            _pressed = sample;
            _cursor = _samples.AddFirst(sample);
            return;
        }
        if (sample.Beat == cursor.Value.Beat)
        {
            cursor.Value = sample;
            return;
        }

        bool forward = sample.Beat > cursor.Value.Beat;
        var outside = forward ? cursor.Next : cursor.Previous;
        while (outside is not null
               && (forward ? outside.Value.Beat <= sample.Beat : outside.Value.Beat >= sample.Beat))
        {
            var swept = outside;
            outside = forward ? swept.Next : swept.Previous;
            _samples.Remove(swept);
        }
        _cursor = forward ? _samples.AddAfter(cursor, sample) : _samples.AddBefore(cursor, sample);
    }

    /// <summary>Makes the stroke a straight line from the pressed sample to <paramref name="end"/>,
    /// whichever side of the press the pointer moved to (Alt-drag).</summary>
    public void Straighten((double Beat, float Value) end)
    {
        if (_cursor is null)
        {
            Add(end);
            return;
        }
        _samples.Clear();
        _cursor = _samples.AddFirst(_pressed);
        Add(end);
    }

    /// <summary>Moves the whole stroke in time: the clip it is drawn on begins somewhere else now.</summary>
    public void Shift(double beats)
    {
        for (var node = _samples.First; node is not null; node = node.Next)
            node.Value = (node.Value.Beat + beats, node.Value.Value);
        _pressed.Beat += beats;
    }

    /// <summary>The stroke in beat order.</summary>
    public List<(double Beat, float Value)> Samples() => new(_samples);
}
