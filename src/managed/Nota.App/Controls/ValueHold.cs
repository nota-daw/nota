// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;

namespace Nota.App;

/// <summary>The instrument values a drag has in hand: each begun and ended once, by the name it had at the press,
/// also when the graph is pointed at another envelope or side meanwhile. Esc puts back exactly what was found.</summary>
internal sealed class ValueHold
{
    private readonly List<(Action PutBack, Action End)> _held = [];

    public bool Any => _held.Count > 0;

    public void Add(Action begin, Action putBack, Action end)
    {
        _held.Add((putBack, end));
        begin();
    }

    /// <summary>Take these parameters in hand, leaving out the ones the instrument does not have.</summary>
    public void Add(IEnvParams on, params ReadOnlySpan<(int Index, string Id)> parameters)
    {
        foreach (var (index, id) in parameters)
        {
            if (index < 0) continue;
            float found = on.Get(index);
            Add(() => on.Begin(id), () => on.Set(index, found), () => on.End(id));
        }
    }

    public void PutBack()
    {
        foreach (var (putBack, _) in _held) putBack();
    }

    public void Close()
    {
        var held = _held.ToArray();
        _held.Clear();
        foreach (var (_, end) in held) end();
    }
}
