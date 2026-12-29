// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.UI;

/// <summary>A fader outside a device card. With <see cref="Volume"/> it sets a gain.</summary>
public abstract class Fader : RangedValueControl
{
    private bool _volume;

    private protected Fader() { }

    /// <summary>The value is a gain, 1 for 0 dB. Quiet levels get more of the travel. Set
    /// <see cref="RangedValueControl.Maximum"/> to the gain at the top; Nota's volume faders end at 1.5, +3.5 dB.</summary>
    public bool Volume { get => _volume; set { _volume = value; InvalidateVisual(); } }

    private protected override double PlaceOf(double value) => _volume ? FaderScale.Frac(value, _max) : base.PlaceOf(value);

    private protected override double ValueAt(double place) => _volume ? FaderScale.Gain(place, _max) : base.ValueAt(place);
}
