// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Nota.App;

/// <summary>The drag of an EQ band's node, with the other picked bands: sideways the frequency, up and down
/// the gain, with Ctrl or ⌘ the Q, with Shift finer. Every move counts from where the press found the bands,
/// so one that ran into a limit comes back with the pointer. EQ-8 and the Dynamic EQ lay a band out alike.</summary>
internal sealed class EqBandDrag
{
    private const int TypeF = 1, FreqF = 2, GainF = 3, QF = 4;

    private readonly EffectCardEditing _edit;
    private readonly int _perBand;
    private readonly ParamHold _hold;
    private readonly ValueGrab _grab;
    private readonly Action _changed;
    private int[] _bands = [];
    private Point _from;

    /// <param name="perBand">How many parameters a band has.</param>
    /// <param name="changed">Runs after the bands moved, and once the drag ended.</param>
    public EqBandDrag(Control owner, EffectCardEditing edit, int perBand, Action changed)
    {
        (_edit, _perBand, _changed, _hold) = (edit, perBand, changed, new ParamHold(edit));
        _grab = new ValueGrab(owner, () => { Band = -1; _hold.Close(); changed(); });
    }

    /// <summary>The band under the hand, or −1.</summary>
    public int Band { get; private set; } = -1;

    /// <param name="bands">The ones that move, this one too.</param>
    /// <param name="gain">Whether up and down is the gain.</param>
    public void Take(PointerPressedEventArgs e, Point at, int band, IEnumerable<int> bands, bool gain)
    {
        if (!_grab.Take(e, _hold.Restore)) return;
        (Band, _bands, _from) = (band, [.. bands], at);
        _hold.Open();
        foreach (int b in _bands)
        {
            _hold.Add(P(b, FreqF));
            if (gain && EqMath.HasGain(TypeOf(b))) _hold.Add(P(b, GainF));
            if (EqMath.HasQ(TypeOf(b))) _hold.Add(P(b, QF));
        }
    }

    public void LetGo() => _grab.LetGo();

    /// <param name="gainAt">The gain at a height of the graph.</param>
    /// <param name="semitones">Whether the frequency goes by semitones, but for Shift.</param>
    public void Move(PointerEventArgs e, Point to, double width, Func<double, double> gainAt, bool semitones)
    {
        bool fine = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        double sens = fine ? 0.15 : 1.0;
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0 && EqMath.HasQ(TypeOf(Band)))
        {
            double by = Math.Exp((_from.Y - to.Y) / 45.0 * sens);
            foreach (int b in _bands) Set(P(b, QF), q => Math.Clamp(q * by, 0.025, 40));
        }
        else
        {
            double found = _hold.Found(P(Band, FreqF)), hz = EqMath.Axis.Moved(found, (to.X - _from.X) / width * sens);
            if (semitones && !fine) hz = EqMath.SnapToSemitone(hz);
            double by = EqMath.Axis.Within(hz) - EqMath.Axis.Within(found);
            foreach (int b in _bands) Set(P(b, FreqF), f => b == Band ? hz : EqMath.Axis.Moved(f, by));
            double up = (gainAt(to.Y) - gainAt(_from.Y)) * sens;
            foreach (int b in _bands) Set(P(b, GainF), g => Math.Clamp(g + up, -30, 30));
        }
        _changed();
    }

    // From the value the press found, for a parameter that is in hand.
    private void Set(int parameter, Func<double, double> value)
    {
        if (_hold.Has(parameter))
            _edit.Set(parameter, (float)Math.Clamp(value(_hold.Found(parameter)), _edit.Minimum(parameter), _edit.Maximum(parameter)));
    }

    private int P(int band, int field) => band * _perBand + field;
    private int TypeOf(int band) => Math.Clamp((int)Math.Round(_edit.Get(P(band, TypeF))), 0, EqMath.NumTypes - 1);
}
