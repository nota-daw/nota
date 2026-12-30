// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;

namespace Nota.UI;

/// <summary>A fader outside a device card. With <see cref="Volume"/> it sets a gain.</summary>
public abstract class Fader : RangedValueControl
{
    private bool _volume;

    private protected Fader() { }

    /// <summary>The value is a gain, 1 for 0 dB. Quiet levels get more of the travel. Set
    /// <see cref="RangedValueControl.Maximum"/> to the gain at the top; Nota's volume faders end at 1.5, +3.5 dB.</summary>
    public bool Volume { get => _volume; set { _volume = value; InvalidateVisual(); } }

    // A volume fader that does not start at silence still has its lowest gain at the very bottom.
    private double Bottom => FaderScale.Frac(_min, _max);

    private protected override double PlaceOf(double value)
    {
        if (!_volume) return base.PlaceOf(value);
        return _max > _min && _max > 0 ? Math.Max(0, (FaderScale.Frac(value, _max) - Bottom) / (1 - Bottom)) : 0;
    }

    private protected override double ValueAt(double place)
    {
        if (!_volume) return base.ValueAt(place);
        return place <= 0 ? Math.Max(0, _min) : FaderScale.Gain(Bottom + place * (1 - Bottom), _max);
    }
}
