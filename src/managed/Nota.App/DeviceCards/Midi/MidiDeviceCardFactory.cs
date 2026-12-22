// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — maps a MIDI-effect kind to its body: Nota Arp (kind 0) the step editor,
// Nota Chord (kind 1) its chord/keyboard editor, Nota Scale (kind 2) its note-map editor;
// a Custom MIDI effect (kind 7) the knobs its script declares; anything else falls back to
// generic param faders.

using System.Collections.Generic;

namespace Nota.App;

internal sealed class MidiDeviceCardFactory
{
    private readonly IMidiDeviceBody _generic = new GenericMidiBody();
    private readonly Dictionary<int, IMidiDeviceBody> _editors = new()
    {
        [0] = new ArpMidiBody(),
        [1] = new ChordMidiBody(),
        [2] = new ScaleMidiBody(),
        [3] = new LengthMidiBody(),
        [4] = new VelocityMidiBody(),
        [5] = new RandomMidiBody(),
        [CustomDevices.CustomMidiBody.Kind] = new CustomDevices.CustomMidiBody(),
    };

    public IMidiDeviceBody Resolve(int midiEffectKind) => _editors.GetValueOrDefault(midiEffectKind, _generic);
}
