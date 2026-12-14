// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// One wiring for every send control (specs/069, #143): the arrangement header's knobs, the
// Mixer window's and Session mixer's faders and the Devices panel's Sends card. A send is a
// live level only — not an undo step and not an automation target — so this writes
// SetTrackSend and nothing else, whichever surface moves it.

using System;
using Nota.Application;

namespace Nota.App;

internal static class SendControl
{
    public static void Attach(Knob knob, Nota.Engine.Track track, int bus, Action<double>? changed = null)
        => knob.ValueChanged += v =>
        {
            if (!track.IsAvailable) return;
            track.SetSend(bus, (float)v);
            changed?.Invoke(v);
        };

    public static void Attach(MiniFader fader, Nota.Engine.Track track, int bus)
        => fader.ValueChanged += v =>
        {
            if (track.IsAvailable) track.SetSend(bus, (float)v);
        };
}
