// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections.Generic;

namespace Nota.App;

/// <summary>The effect parameters a drag on a graph has in hand: each begun and ended once, put back exactly
/// as they were found by Esc, and one undo step together.</summary>
internal sealed class ParamHold(EffectCardEditing edit)
{
    private readonly Dictionary<int, float> _found = [];

    public void Open() => edit.BeginUndoGroup();

    /// <summary>Take a parameter in hand too, unless it is.</summary>
    public void Add(int parameter)
    {
        if (_found.TryAdd(parameter, edit.Get(parameter))) edit.Begin(parameter);
    }

    public bool Has(int parameter) => _found.ContainsKey(parameter);

    /// <summary>The value it had when it was taken.</summary>
    public double Found(int parameter) => _found[parameter];

    public void Restore()
    {
        foreach (var (parameter, value) in _found) edit.Set(parameter, value);
    }

    public void Close()
    {
        foreach (int parameter in _found.Keys) edit.End(parameter);
        _found.Clear();
        edit.EndUndoGroup();
    }
}
