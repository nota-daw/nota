// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;

namespace Nota.Application;

public static class ClipAdsrEditing
{
    /// <summary>Gain at clip-local beat <paramref name="t"/> of a clip <paramref name="len"/> beats
    /// long — the same shape the engine renders (see Track.h ClipAdsr::gainAt).</summary>
    public static double GainAt(this ClipAdsrSettings a, double t, double len)
    {
        double g = a.DecayBeats <= 0
            ? a.AttackBeats > 0 && t < a.AttackBeats ? a.Sustain * (t / a.AttackBeats) : a.Sustain
            : t < a.AttackBeats ? (a.AttackBeats > 0 ? t / a.AttackBeats : 0)
            : t < a.AttackBeats + a.DecayBeats ? 1 - (1 - a.Sustain) * ((t - a.AttackBeats) / a.DecayBeats)
            : a.Sustain;
        if (a.ReleaseBeats > 0 && t > len - a.ReleaseBeats) g *= Math.Max(0, (len - t) / a.ReleaseBeats);
        return Math.Clamp(g, 0, 1);
    }

    /// <summary>Fits attack, decay and release into the clip's played length.</summary>
    public static ClipAdsrSettings Fit(this ClipAdsrSettings a, double length)
    {
        length = Math.Max(0, length);
        double attack = Math.Clamp(a.AttackBeats, 0, length);
        return a with
        {
            Sustain = Math.Clamp(a.Sustain, 0f, 1f),
            AttackBeats = attack,
            DecayBeats = Math.Clamp(a.DecayBeats, 0, length - attack),
            ReleaseBeats = Math.Clamp(a.ReleaseBeats, 0, length),
        };
    }
}
