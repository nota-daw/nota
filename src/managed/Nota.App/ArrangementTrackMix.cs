// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Arrangement · solo and mute (specs/156): the headers' M and S keys, kept current in place
// whoever changes them, and the veil over clips that are not heard.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Nota.Engine;

namespace Nota.App;

/// <param name="redraw">Redraws the lanes.</param>
internal sealed class ArrangementTrackMix(Func<TrackCollection?> tracks, Action redraw)
{
    // A deactivated clip or track, and a lighter one for a clip that only isn't heard now.
    private static readonly IBrush OffVeil = NotaPalette.Wash(NotaPalette.Veil, 0xB0);
    private static readonly IBrush UnheardVeil = NotaPalette.Wash(NotaPalette.Veil, 0x6B);

    private readonly TrackMixReading _reading = new();
    private readonly Dictionary<TrackMixKey, int> _keys = [];   // those on screen, and their track

    public TrackMixKey MuteKey(int trackId, bool off) => Key(false, trackId, off);
    public TrackMixKey SoloKey(int trackId, bool off) => Key(true, trackId, off);

    private TrackMixKey Key(bool solo, int trackId, bool off)
    {
        var key = TrackMixKeys.Create(solo, TrackMixLook.Header, _reading[trackId], off, keys =>
        {
            if (tracks() is not { } all) return;
            if (solo) TrackMix.PressSolo(all, trackId, keys); else TrackMix.PressMute(all, trackId);
            Follow();
        });
        key.AttachedToVisualTree += (_, _) => { _keys[key] = trackId; key.Show(_reading[trackId]); };
        key.DetachedFromVisualTree += (_, _) => _keys.Remove(key);
        return key;
    }

    /// <summary>Reads the engine, and on a change repaints the keys and the lanes.</summary>
    public void Follow()
    {
        if (tracks() is not { } all || !_reading.Refresh(all)) return;
        foreach (var (key, id) in _keys) key.Show(_reading[id]);
        redraw();
    }

    /// <summary>The scrim over a clip, or null for one that is on and heard.</summary>
    public IBrush? Veil(int trackId, bool on)
        => !on ? OffVeil : _reading[trackId].HasFlag(TrackMixFlags.ClipsUnheard) ? UnheardVeil : null;

    /// <summary>Draws it over <paramref name="clip"/>.</summary>
    public void Cover(DrawingContext ctx, int trackId, bool on, Rect clip, double radius)
    {
        if (Veil(trackId, on) is { } veil) ctx.DrawRectangle(veil, null, clip, radius, radius);
    }
}
