// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// How loud an audio clip plays along its length (specs/148): its ADSR times its Volume envelope,
// as the engine multiplies them, so a wave can be drawn the way it sounds. Pan is not loudness.

using System;
using System.Collections.Generic;
using Nota.Engine;

namespace Nota.Application.Editing;

/// <param name="adsr">The clip's ADSR, over <paramref name="beats"/>.</param>
/// <param name="volume">The points of its Volume envelope, in time order; none plays at full level.</param>
public readonly struct ClipLoudness(ClipAdsrSettings adsr, double beats, IReadOnlyList<AutomationPoint> volume)
{
    private readonly bool _plain = adsr.IsIdentity;

    /// <summary>The clip plays as its sample is.</summary>
    public bool IsFlat => _plain && volume.Count == 0;

    /// <summary>The level at a beat of the clip. On a looped clip Volume repeats with the material, so
    /// it is read at <paramref name="materialBeat"/>, while the ADSR runs over the whole clip.</summary>
    public double At(double clipBeat, double materialBeat)
        => (_plain ? 1 : adsr.GainAt(clipBeat, beats)) * VolumeAt(materialBeat);

    private double VolumeAt(double beat)
    {
        if (volume.Count == 0) return 1;
        int after = 0, end = volume.Count;   // the first point past the beat
        while (after < end)
        {
            int middle = (after + end) / 2;
            if (volume[middle].Beat > beat) end = middle; else after = middle + 1;
        }
        if (after == 0) return Level(volume[0].Value);
        var a = volume[after - 1];
        if (after == volume.Count) return Level(a.Value);
        var b = volume[after];
        return Level(AutomationCurve.Lerp(a.Value, b.Value, (beat - a.Beat) / (b.Beat - a.Beat), a.Curve));
    }

    private static double Level(double value) => Math.Clamp(value, 0, 1);
}
