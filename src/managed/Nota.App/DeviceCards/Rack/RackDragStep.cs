// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.App;

/// <summary>One drag on a rack's card as one undo step. The step holds a copy of every control of the rack, so Esc
/// drops it only when nothing but the drag changed meanwhile. Otherwise it stays, with what a controller, a key or a
/// tool did, and the control alone puts its own value back.</summary>
internal sealed class RackDragStep(IRackAccess rack, EditHistory? history, bool checkpoint = true)
{
    private double[] _found = [];
    private ulong _edits;      // the engine's count after the drag's last change
    private bool _open, _others;

    /// <summary>The first call of a drag opens the step.</summary>
    public void Begin()
    {
        if (_open) return;
        _open = true;
        history?.BeginGroup();
        if (checkpoint) rack.Checkpoint();
        (_found, _others) = (Controls(), false);
        _edits = history?.EditCount ?? 0;
    }

    /// <summary>One change the drag makes. An edit counted since the last one was not the drag's.</summary>
    public void Do(Action change)
    {
        _others |= (history?.EditCount ?? 0) != _edits;
        change();
        _edits = history?.EditCount ?? 0;
    }

    /// <summary>The drag ended. True when Esc took the step away: the card shows a rack that was replaced then.</summary>
    public bool End()
    {
        if (!_open) return false;
        _open = false;
        bool alone = ValueGrab.TakingBack && !_others && history is not null && history.EditCount == _edits && Controls().AsSpan().SequenceEqual(_found);
        if (alone) history!.CancelGroup(); else history?.EndGroup();
        return alone;
    }

    // What the step would put back. The devices in the chains carry over by themselves.
    private double[] Controls()
    {
        static double N(bool on) => on ? 1 : 0;
        var all = new List<double>
        {
            rack.RackMode(), rack.Selector(), N(rack.SelectorFollows()), rack.RackVolume(), rack.RackGlide(), N(rack.RackMono()), rack.RackDryWet(),
            N(rack.RackPdc()), N(rack.RackMerge()), N(rack.RackThru()),
        };
        all.AddRange(Enumerable.Range(0, 8).Select(i => (double)rack.MacroGet(i)));
        for (int c = 0; c < rack.ChainCount(); c++)
        {
            rack.ChainZone(c, out int keyLo, out int keyHi, out int velLo, out int velHi);
            rack.SelectRange(c, out int lo, out int hi);
            all.AddRange([rack.ChainGain(c), rack.ChainPan(c), N(rack.ChainMute(c)), N(rack.ChainSolo(c)), rack.ChainTriggerNote(c),
                keyLo, keyHi, velLo, velHi, lo, hi, rack.ChainTranspose(c), rack.ChainVelScale(c)]);
        }
        return [.. all];
    }
}
