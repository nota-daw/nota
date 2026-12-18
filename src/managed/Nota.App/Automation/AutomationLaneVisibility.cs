// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Which Arrangement rows draw their automation lane over the clips (specs/138, #456). The
// toolbar's Automation toggle is "all"; a track's header key flips that one track against it,
// so with the toggle off a track can show its lane alone, and with it on one can hide its own.
// The toggle itself clears the flips: it always means every track or none.

using System;
using System.Collections.Generic;
using Nota.Engine;

namespace Nota.App;

internal sealed class AutomationLaneVisibility
{
    private readonly HashSet<int> _flipped = new();

    /// <summary>The toolbar toggle: every row shows its lane.</summary>
    public bool All { get; private set; }

    /// <summary>Some row shows its lane (the lanes draw their overlay at all).</summary>
    public bool Any => All || _flipped.Count > 0;

    /// <summary>A track's key changed what it shows: the Arrangement redraws.</summary>
    public event Action? Changed;

    public bool Shows(int trackId) => All ^ _flipped.Contains(trackId);

    /// <summary>The toolbar toggle (no <see cref="Changed"/>: its caller refreshes).</summary>
    public void SetAll(bool on)
    {
        All = on;
        _flipped.Clear();
    }

    public void Set(int trackId, bool on)
    {
        if (Shows(trackId) == on) return;
        if (!_flipped.Remove(trackId)) _flipped.Add(trackId);
        Changed?.Invoke();
    }

    public void Toggle(int trackId) => Set(trackId, !Shows(trackId));

    // Store effective visibility, independent of the toolbar state on the next open.
    // An empty list means every row was hidden. Null keeps the toolbar default.
    public List<int>? Save(TrackCollection? tracks, int masterId)
    {
        if (tracks is null || !Any) return null;
        var shown = new List<int>();
        if (Shows(masterId)) shown.Add(-1);
        for (int i = 0; i < tracks.Count; i++)
            if (tracks.TryGetSnapshot(i, out var ti) && Shows(ti.Id)) shown.Add(i);
        return shown;
    }

    public void Restore(IEnumerable<int>? indices, TrackCollection? tracks, int masterId)
    {
        _flipped.Clear();
        if (tracks is null || indices is null) return;
        var shown = new HashSet<int>(indices);
        if (shown.Contains(-1) != All) _flipped.Add(masterId);
        for (int i = 0; i < tracks.Count; i++)
            if (shown.Contains(i) != All && tracks.TryGetSnapshot(i, out var ti)) _flipped.Add(ti.Id);
    }
}
