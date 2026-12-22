// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — maps a track's instrument kind to its editor card: the built-in
// synths (Synth/Physical/Aurora/Volt) and the Sampler. The racks (Instrument Rack 3 /
// Drum Rack 4) are still built inline by the view.

using Nota.Engine;
using System.Collections.Generic;

namespace Nota.App;

internal sealed class InstrumentCardFactory
{
    private readonly IInstrumentCard _generic = new GenericInstrumentCard();
    private sealed record Editor(IInstrumentCard Card, bool RequiresParameters = true);

    private readonly Dictionary<InstrumentKind, Editor> _byKind = new()
    {
        [InstrumentKind.Synth] = new(new SynthInstrumentCard()),
        [InstrumentKind.Sampler] = new(new SamplerInstrumentCard(), RequiresParameters: false),
        [InstrumentKind.PhysicalSynth] = new(new PhysicalInstrumentCard()),
        [InstrumentKind.WavetableSynth] = new(new AuroraInstrumentCard()),
        [InstrumentKind.VoltSynth] = new(new VoltInstrumentCard()),
        [InstrumentKind.BassSynth] = new(new BassInstrumentCard()),
        [InstrumentKind.PendulumSynth] = new(new PendulumInstrumentCard()),
        [InstrumentKind.OperatorSynth] = new(new OperatorInstrumentCard()),
        [InstrumentKind.GrainSynth] = new(new GrainInstrumentCard()),
        [InstrumentKind.FluxSynth] = new(new FluxInstrumentCard()),
        [InstrumentKind.RhythmMachine] = new(new RhythmInstrumentCard()),
        [InstrumentKind.Monolith] = new(new MonolithInstrumentCard()),
        [InstrumentKind.Pentad] = new(new PentadInstrumentCard()),
        [InstrumentKind.Consort] = new(new ConsortInstrumentCard()),
        [InstrumentKind.Keys] = new(new KeysInstrumentCard()),
        [InstrumentKind.Mosaic] = new(new MosaicInstrumentCard()),
        [InstrumentKind.Twin] = new(new TwinInstrumentCard()),
        [InstrumentKind.ExternalMidi] = new(new ExternalMidiInstrumentCard(), RequiresParameters: false),
        [InstrumentKind.Custom] = new(new CustomDevices.CustomInstrumentCard(), RequiresParameters: false),
        [InstrumentKind.Fossil] = new(new FossilInstrumentCard()),
    };

    /// <summary>Resolve the editor for a built-in instrument kind. The Sampler (1) always
    /// renders; the synths render only when the instrument exposes plugin-params;
    /// otherwise (and for any unmapped kind, including hosted plugins) the generic
    /// Open-GUI card is used.</summary>
    public IInstrumentCard Resolve(int instrumentKind, bool hasParams)
    {
        if (!_byKind.TryGetValue((InstrumentKind)instrumentKind, out var editor)) return _generic;
        return hasParams || !editor.RequiresParameters ? editor.Card : _generic;
    }
}
