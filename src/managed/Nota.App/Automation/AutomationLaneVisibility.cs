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

    /// <summary>The tracks shown on their own, by track index (the master as -1) for the
    /// project's view file; null with the toggle on or nothing shown.</summary>
    public List<int>? Save(TrackCollection? tracks, int masterId)
    {
        if (All || _flipped.Count == 0 || tracks is null) return null;
        var list = new List<int>();
        if (_flipped.Contains(masterId)) list.Add(-1);
        for (int i = 0; i < tracks.Count; i++)
            if (tracks.TryGetSnapshot(i, out var ti) && _flipped.Contains(ti.Id)) list.Add(i);
        return list.Count > 0 ? list : null;
    }

    /// <summary>Back from the view file. With the toggle on every track shows anyway, so the
    /// list is skipped (no <see cref="Changed"/>: the load refreshes).</summary>
    public void Restore(IEnumerable<int>? indices, TrackCollection? tracks, int masterId)
    {
        _flipped.Clear();
        if (All || tracks is null) return;
        foreach (int i in indices ?? [])
            if (i == -1) _flipped.Add(masterId);
            else if (tracks.TryGetSnapshot(i, out var ti)) _flipped.Add(ti.Id);
    }
}
