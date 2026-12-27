// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;

namespace Nota.Presentation.Devices;

/// <summary>What a graph was last given to draw. A card feeds its graphs on every tick, and one that was given
/// the same again has nothing new to show: <c>if (_last.Start().Add(level).Add(on).Changed) InvalidateVisual();</c></summary>
public sealed class LastInputs
{
    private readonly List<double> _numbers = [];
    private readonly List<string?> _texts = [];
    private int _number, _text;
    private bool _changed;

    public LastInputs Start()
    {
        (_number, _text, _changed) = (0, 0, false);
        return this;
    }

    public LastInputs Add(double value)
    {
        if (_number == _numbers.Count) { _numbers.Add(value); _changed = true; }
        else if (!_numbers[_number].Equals(value)) { _numbers[_number] = value; _changed = true; }
        _number++;
        return this;
    }

    public LastInputs Add(bool value) => Add(value ? 1.0 : 0.0);

    public LastInputs Add(string? value)
    {
        if (_text == _texts.Count) { _texts.Add(value); _changed = true; }
        else if (_texts[_text] != value) { _texts[_text] = value; _changed = true; }
        _text++;
        return this;
    }

    /// <summary>A row of values and its length, so two rows after each other cannot be taken for others.</summary>
    public LastInputs Add(ReadOnlySpan<float> values)
    {
        Add(values.Length);
        foreach (float value in values) Add(value);
        return this;
    }

    public LastInputs Add(ReadOnlySpan<double> values)
    {
        Add(values.Length);
        foreach (double value in values) Add(value);
        return this;
    }

    /// <summary>The graph showed something of its own meanwhile (a drag): whatever it is given next is new.</summary>
    public void Forget()
    {
        _numbers.Clear();
        _texts.Clear();
    }

    /// <summary>Whether anything differs from the last time, the first time included.</summary>
    public bool Changed
    {
        get
        {
            bool fewer = _number < _numbers.Count || _text < _texts.Count;
            if (_number < _numbers.Count) _numbers.RemoveRange(_number, _numbers.Count - _number);
            if (_text < _texts.Count) _texts.RemoveRange(_text, _texts.Count - _text);
            return _changed || fewer;
        }
    }
}
