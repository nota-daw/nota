// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Localization;

namespace Nota.Application.Instruments;

/// <summary>The built-in instruments that only ever play a whole track, never a rack chain.</summary>
public static class RackChainRules
{
    /// <summary>Why a built-in instrument of this kind can't go in a rack chain; null when it can.
    /// External MIDI plays a whole track out to a port (specs/115); a Custom instrument's script,
    /// samples and editor are its track's (specs/127).</summary>
    public static string? WhyNot(int builtinKind) => builtinKind switch
    {
        Nota.Engine.ExternalMidiInfo.Kind => Loc.T("device.rack.external_midi_cant_go"),
        CustomDeviceKinds.Instrument => Loc.T("device.rack.custom_cant_go"),
        SoundFontModel.Kind => Loc.T("device.rack.soundfont_cant_go"),
        _ => null,
    };
}
