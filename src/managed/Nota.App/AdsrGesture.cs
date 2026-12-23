// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// One drag on an audio clip's ADSR: a handle, or the line of a stage being bent (specs/145,
// #319). The Arrangement lane and the audio clip editor hold it the same way, so both feel the
// same. It moves relative to the press: the line does not jump to the pointer when grabbed.

using System;
using Avalonia;
using Nota.Application;
using Nota.Engine;

namespace Nota.App;

internal sealed class AdsrGesture
{
    private double _len, _beat, _level;
    private Point _press;

    /// <summary>What is held; None when nothing is.</summary>
    public AdsrHandle Handle { get; private set; }
    /// <summary>The shape from before the press.</summary>
    public ClipAdsrSettings Start { get; private set; }
    public bool IsActive => Handle != AdsrHandle.None;

    public void Press(AdsrHandle handle, ClipAdsrSettings adsr, double len, Point at)
    {
        (Handle, Start, _len, _press) = (handle, adsr.Fit(len), len, at);
        (_beat, _level) = ClipAdsrKit.Anchor(handle, Start, len);
    }

    /// <summary>The shape with the held part at the pointer; null while a grab of the corner that
    /// attack and sustain share has not picked one.</summary>
    public ClipAdsrSettings? Move(Point p, in AdsrFrame f)
    {
        var d = p - _press;
        if (Handle == AdsrHandle.AttackOrSustain)
        {
            if (Math.Abs(d.X) < 3 && Math.Abs(d.Y) < 3) return null;
            Handle = ClipAdsrKit.Resolve(Handle, d.X, d.Y);
            (_beat, _level) = ClipAdsrKit.Anchor(Handle, Start, _len);
        }
        if (d == default || (d.Y == 0 && ClipAdsrKit.StageOf(Handle) is not null)) return Start;
        double beat = _beat + d.X / Math.Max(1, f.Right - f.Left) * _len;
        double level = _level - d.Y / Math.Max(1, f.Bottom - f.Top);
        return ClipAdsrKit.Drag(Handle, Start, beat, level, _len);
    }

    public void End() => Handle = AdsrHandle.None;
}
