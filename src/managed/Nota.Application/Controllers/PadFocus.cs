// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;

namespace Nota.Application.Controllers;

/// <summary>What one pad does at a moment: where its sample plays (0..1, −1 when silent) and its level.</summary>
public readonly record struct PadReading(long Id, float Position, float Level);

/// <summary>The Drum Rack pad a surface shows (specs/163): the one that sounded last, whoever played
/// it. It stays while one of its knobs is held and for two seconds after the last turn. Each surface
/// has its own. UI thread only.</summary>
public sealed class PadFocus(Func<long> clock)
{
    private static int s_made;
    /// <summary>Tells this surface's Pad page from another's.</summary>
    internal int Id { get; } = Interlocked.Increment(ref s_made);

    public const long HoldMs = 2000;
    /// <summary>How much of a hit <see cref="Hit"/> keeps.</summary>
    public const long HitMs = 2000;
    private const float Sounding = 0.02f;   // as the pads light on the rack's card

    private sealed class Rack
    {
        public long Shown;
        public long HeldUntil;
        public long HitAt;
        public PadReading[] Pads = [];
        public readonly List<(long Ms, float Level)> Hit = [];
    }

    private readonly Dictionary<int, Rack> _racks = [];
    private readonly Dictionary<object, (int TrackId, long Until)> _holders = [];

    /// <summary>The chain of the pad to show, −1 for a rack without pads. Reads the rack's pads.</summary>
    public int Shown(Track track)
    {
        var rack = track.Devices.EffectRackAt(-1);   // the track's own rack; this reading of it knows the pads' ids
        var pads = new PadReading[Math.Max(0, rack.ChainCount)];
        for (int c = 0; c < pads.Length; c++)
            pads[c] = new(rack.GetChainId(c), rack.GetChainSamplerPlayPosition(c), rack.GetChainMeter(c));
        return Update(track.Id, pads);
    }

    /// <summary>Take the pads as they are now; returns the index of the pad to show, −1 for none.</summary>
    public int Update(int trackId, IReadOnlyList<PadReading> pads)
    {
        if (!_racks.TryGetValue(trackId, out var rack)) _racks[trackId] = rack = new Rack();
        long now = clock();
        int struck = -1;
        foreach (var pad in pads)
        {
            var before = rack.Pads.FirstOrDefault(p => p.Id == pad.Id, new(pad.Id, -1, 0));
            if (Struck(before, pad) && (struck < 0 || pad.Level > pads[struck].Level)) struck = IndexOf(pads, pad.Id);
        }
        bool held = now < rack.HeldUntil || _holders.Values.Any(h => h.TrackId == trackId && now < h.Until);
        int shown = IndexOf(pads, rack.Shown);
        if (struck >= 0 && (!held || shown < 0 || pads[struck].Id == rack.Shown)) { shown = struck; Start(rack, pads[struck].Id, now); }
        else if (shown < 0 && pads.Count > 0) { shown = 0; Start(rack, pads[0].Id, now - HitMs); }
        if (shown >= 0 && now - rack.HitAt < HitMs) rack.Hit.Add((now - rack.HitAt, pads[shown].Level));
        rack.Pads = [.. pads];
        return shown;
    }

    /// <summary>The shown pad's level since it was last struck, oldest first.</summary>
    public IReadOnlyList<(long Ms, float Level)> Hit(int trackId) => _racks.TryGetValue(trackId, out var r) ? r.Hit : [];

    /// <summary>A knob of the track's pad is held by <paramref name="holder"/> until <see cref="Release"/>, or
    /// for <paramref name="ms"/> after the last call when the release may never come (a phone).</summary>
    public void Hold(int trackId, object holder, long? ms = null) => _holders[holder] = (trackId, ms is { } m ? clock() + m : long.MaxValue);

    public void Release(object holder)
    {
        if (_holders.Remove(holder, out var held)) Touch(held.TrackId);
    }

    /// <summary>A knob of the track's pad was turned.</summary>
    public void Touch(int trackId)
    {
        if (_racks.TryGetValue(trackId, out var rack)) rack.HeldUntil = clock() + HoldMs;
    }

    /// <summary>Another project.</summary>
    public void Clear()
    {
        _racks.Clear();
        _holders.Clear();
    }

    private static void Start(Rack rack, long id, long now)
    {
        rack.Shown = id;
        rack.HitAt = now;
        rack.Hit.Clear();
    }

    // It began to sound, or began again: its sample jumped back to the start or its level rose sharply.
    private static bool Struck(PadReading before, PadReading now)
    {
        if (now.Position >= 0) return before.Position < 0 || now.Position < before.Position - 0.01f;
        if (before.Position >= 0) return false;   // a sample that has just ended
        return now.Level > Sounding && (before.Level <= Sounding || now.Level > before.Level * 2);
    }

    private static int IndexOf(IReadOnlyList<PadReading> pads, long id)
    {
        for (int i = 0; i < pads.Count; i++) if (pads[i].Id == id) return i;
        return -1;
    }
}
