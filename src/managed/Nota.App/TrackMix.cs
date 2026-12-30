// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Solo and mute on tracks (specs/156): what a press on M or S does in every view, and the reading
// of what each track's keys show.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal static class TrackMix
{
    /// <summary>A track silenced by a solo comes back with every solo cleared; any other is muted or unmuted.</summary>
    public static void PressMute(TrackCollection tracks, int id)
    {
        if (tracks.FindById(id) is not { } track || !track.TryGetSnapshot(out var ti)) return;
        var now = new TrackMixReading();
        now.Refresh(tracks);
        if (!ti.IsMuted && now[id].HasFlag(TrackMixFlags.SoloSilenced)) ClearSolos(tracks);
        else track.SetMute(!ti.IsMuted);
    }

    /// <summary>Solo on or off; ⇧ solo safe; ⌥ this track alone, or nothing when it already is.</summary>
    public static void PressSolo(TrackCollection tracks, int id, KeyModifiers keys)
    {
        if (tracks.FindById(id) is not { } track || !track.TryGetSnapshot(out var ti)) return;
        if (keys.HasFlag(KeyModifiers.Shift)) ToggleSoloSafe(tracks, [id]);
        else if (keys.HasFlag(KeyModifiers.Alt)) SoloAlone(tracks, track, ti.IsSoloed);
        else track.SetSolo(!ti.IsSoloed);
    }

    public static void ClearSolos(TrackCollection tracks, int except = -1)
    {
        foreach (var t in Soloed(tracks))
            if (t.Id != except) t.SetSolo(false);
    }

    // The new solo goes on before the others go off, so the full mix never sounds in between.
    private static void SoloAlone(TrackCollection tracks, Track track, bool soloed)
    {
        if (soloed && Soloed(tracks).Count == 1) { track.SetSolo(false); return; }
        track.SetSolo(true);
        ClearSolos(tracks, except: track.Id);
    }

    private static List<Track> Soloed(TrackCollection tracks)
    {
        var soloed = new List<Track>();
        for (int i = 0; i < tracks.Count; i++)
            if (tracks.TryGetSnapshot(i, out var ti) && ti.IsSoloed && tracks.At(i) is { } track) soloed.Add(track);
        return soloed;
    }

    /// <summary>All of them become solo safe, or none when all already are.</summary>
    public static void ToggleSoloSafe(TrackCollection tracks, IReadOnlyList<int> ids)
    {
        var set = Safeable(tracks, ids);
        bool on = set.Any(t => !t.IsSoloSafe);
        foreach (var t in set) t.SetSoloSafe(on);
    }

    private static List<Track> Safeable(TrackCollection tracks, IReadOnlyList<int> ids)
        => ids.Where(id => TrackPower.Can(tracks, id)).Select(id => tracks.FindById(id)).OfType<Track>().ToList();

    /// <summary>The menus' Solo safe switch; none when nothing in the set can take it.</summary>
    public static Control[] SoloSafeItem(TrackCollection tracks, IReadOnlyList<int> ids, Action? done = null)
    {
        var set = Safeable(tracks, ids);
        if (set.Count == 0) return [];
        return [MenuKit.SwitchItem(Loc.T("track_mix.solo_safe"), GlyphKind.Shield, set.All(t => t.IsSoloSafe),
            () => { ToggleSoloSafe(tracks, ids); done?.Invoke(); })];
    }
}

/// <summary>What every track's M and S show, as last read from the engine.</summary>
internal sealed class TrackMixReading
{
    private TrackMixState[] _states = [], _shown = [];
    private readonly Dictionary<int, TrackMixFlags> _byId = new();

    public TrackMixFlags this[int trackId] => _byId.GetValueOrDefault(trackId);

    /// <summary>Reads again. True when anything differs from the last reading.</summary>
    public bool Refresh(TrackCollection tracks)
    {
        int n = tracks.ReadMix(ref _states);
        var now = _states.AsSpan(0, Math.Min(n, _states.Length));
        if (now.SequenceEqual(_shown)) return false;
        _shown = now.ToArray();
        _byId.Clear();
        foreach (var s in _shown) _byId[s.TrackId] = s.Flags;
        return true;
    }
}
