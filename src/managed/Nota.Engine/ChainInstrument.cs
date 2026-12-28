// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Engine;

/// <summary>Instrument operations bound to the identity captured at a rack chain position.
/// Use on the serialized control thread. A replacement at that position rejects edits.</summary>
public sealed class ChainInstrument
{
    private readonly EffectRack _rack;
    private readonly int _chain;

    internal ChainInstrument(DeviceEditTarget target, EffectRack rack, int chain)
    {
        Target = target;
        _rack = rack;
        _chain = chain;
    }

    internal int RackAddress => _rack.DeviceAddress;
    internal long ChainId => _rack.GetChainId(_chain);

    public DeviceEditTarget Target { get; }
    public InstrumentEdit Edit() => _rack.EditInstrument(this);
    public string Name => Target.IsAvailable ? _rack.GetChainInstrumentName(_chain) : "";
    public string PluginId => Target.IsAvailable ? _rack.GetChainInstrumentPluginId(_chain) : "";
    public string GetParameterId(int parameter) => parameter >= 0 && parameter < Target.ParameterCount
        ? _rack.GetChainInstrumentParameterId(_chain, parameter) : "";
    public float GetParameterDefault(int parameter) => parameter >= 0 && parameter < Target.ParameterCount
        ? _rack.GetChainInstrumentParameterDefault(_chain, parameter) : 0f;
    public int ReadScope(float[] output) => Target.IsAvailable ? _rack.ReadChainInstrumentScope(_chain, output) : 0;
    internal int ReadModulationEffectPreview(int part, int side, Span<float> output) =>
        _rack.ReadInstrumentModFxPreview(_chain, part, side, output);

    internal InstrumentLfoPreview ReadLfoPreview(int part, int side, int lfo, Span<float> output) =>
        _rack.ReadLfoPreview(_chain, part, side, lfo, output);
    public int ActiveVoiceCount => Target.IsAvailable ? _rack.GetChainInstrumentVoiceCount(_chain) : 0;
    public int ReadHeldNotes(int[] output) => Target.IsAvailable ? _rack.ReadChainInstrumentHeldNotes(_chain, output) : 0;
    public void SendAction(int id, int intArg = 0, float floatArg = 0f)
    {
        if (Target.IsAvailable) _rack.SendChainInstrumentAction(_chain, id, intArg, floatArg);
    }

    public byte[] CaptureState() => Target.IsAvailable ? _rack.GetChainInstrumentState(_chain) : [];
    public bool RestoreStateUndoable(byte[] state) => Target.IsAvailable && _rack.SetChainInstrumentStateUndoable(_chain, state);
    public bool RecordStateUndo(byte[] before) => Target.IsAvailable && before.Length > 0 && _rack.RecordChainInstrumentStateUndo(_chain, before);

    public EffectRack? DrumRack => Target.IsAvailable && Target.BuiltinKind == 4 ? _rack.BindDrumRack(_chain, Target) : null;
    /// <summary>Load a Sampler source and return the instrument now occupying its slot.</summary>
    public ChainInstrument? ReplaceSamplerSample(string path, int rootNote) =>
        Target.IsAvailable && _rack.SetChainSamplerSample(_chain, path, rootNote)
            ? _rack.GetChainInstrumentTarget(_chain)?.Instrument : null;
    public bool TryGetSamplerInfo(out SamplerInfo info)
    {
        info = default;
        return Target.IsAvailable && _rack.TryGetChainSamplerInfo(_chain, out info);
    }

    public bool SetSamplerRoot(int note) => Target.IsAvailable && _rack.SetChainSamplerRoot(_chain, note);
    public float SamplerPlayPosition => Target.IsAvailable ? _rack.GetChainSamplerPlayPosition(_chain) : -1f;

    /// <summary>Load a Grain source and bind the replacement in the same control-thread operation.</summary>
    public ChainInstrument? ReplaceGrainSample(string path, int rootNote) =>
        Target.IsAvailable && _rack.SetChainGrainSample(_chain, path, rootNote)
            ? _rack.GetChainInstrumentTarget(_chain)?.Instrument : null;
    public bool TryGetGrainInfo(out SamplerInfo info)
    {
        info = default;
        return Target.IsAvailable && _rack.TryGetChainGrainInfo(_chain, out info);
    }

    public string GetMosaicProgram() => Target.IsAvailable ? _rack.GetChainMosaicProgram(_chain) : "";
    public ChainInstrument? ReplaceMosaicProgram(string text, bool undoable = true) =>
        Target.IsAvailable && _rack.SetChainMosaicProgram(_chain, text, undoable)
            ? _rack.GetChainInstrumentTarget(_chain)?.Instrument : null;
    public bool SetMosaicProgram(string text, bool undoable = true) => Target.IsAvailable && _rack.SetChainMosaicProgram(_chain, text, undoable);
    public bool TryGetMosaicStatus(out MosaicStatusInfo status)
    {
        status = default;
        return Target.IsAvailable && _rack.TryGetChainMosaicStatus(_chain, out status);
    }

    public long GetMosaicZoneSampleId(int zone) => Target.IsAvailable ? _rack.GetChainMosaicZoneSampleId(_chain, zone) : 0;
}
