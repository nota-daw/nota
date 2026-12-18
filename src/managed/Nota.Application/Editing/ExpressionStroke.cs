// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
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

    public bool IsEmpty => _cursor is null;
    public int Count => _samples.Count;

    /// <summary>The last sample the pointer placed.</summary>
    public (double Beat, float Value) Current => _cursor!.Value;

    /// <summary>The first sample of the stroke, wherever the pointer went after it.</summary>
    public (double Beat, float Value) First => _samples.First!.Value;

    public void Clear()
    {
        _samples.Clear();
        _cursor = null;
    }

    /// <summary>Adds a pointer sample: samples the pointer sweeps over on its way there leave
    /// the stroke, and a sample at the cursor's own beat replaces it.</summary>
    public void Add((double Beat, float Value) sample)
    {
        if (_cursor is not { } cursor)
        {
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

    /// <summary>The stroke in beat order.</summary>
    public List<(double Beat, float Value)> Samples() => new(_samples);
}
