// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;

namespace Nota.App;

/// <summary>The values a graph read while it was last drawn. A card refreshes its graphs on every tick of the
/// clock; with this one is drawn again only when something it shows is no longer the same.</summary>
/// <param name="read">The present value of a key: a parameter by its index or its id.</param>
internal sealed class DrawnFrom<TKey>(Func<TKey, float> read) where TKey : notnull
{
    private readonly Dictionary<TKey, float> _seen = [];
    private bool _drawing;

    public float Get(TKey key)
    {
        float value = read(key);
        if (_drawing) _seen[key] = value;
        return value;
    }

    /// <summary>Draws the graph, noting what it reads. The code that draws must read through <see cref="Get"/>.</summary>
    public void Draw(Action draw)
    {
        using (Drawing()) draw();
    }

    /// <summary>Notes what is read until the result is disposed, for a Render that is one long method.</summary>
    public Reading Drawing()
    {
        _seen.Clear();
        _drawing = true;
        return new Reading(this);
    }

    public readonly struct Reading(DrawnFrom<TKey> from) : IDisposable
    {
        public void Dispose() => from._drawing = false;
    }

    /// <summary>False before the first drawing too: that one is already asked for.</summary>
    public bool Changed()
    {
        foreach (var (key, value) in _seen)
            if (!read(key).Equals(value)) return true;
        return false;
    }
}
