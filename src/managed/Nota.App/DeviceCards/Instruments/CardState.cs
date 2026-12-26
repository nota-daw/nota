// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.App;

/// <summary>What a card remembers between its rebuilds (the open tab, the edited side), for each place an
/// instrument can be. Track numbers start again with every project, so what an earlier one left is dropped.</summary>
internal sealed class CardState<T> where T : class, new()
{
    private readonly Dictionary<InstrumentPlace, T> _kept = [];

    public int Count => _kept.Count;
    public IReadOnlyCollection<T> Kept => _kept.Values;

    public T At(InstrumentPlace place)
    {
        if (_kept.TryGetValue(place, out var state)) return state;
        foreach (var old in _kept.Keys.Where(k => k.Project != place.Project).ToArray()) _kept.Remove(old);
        return _kept[place] = new T();
    }
}
