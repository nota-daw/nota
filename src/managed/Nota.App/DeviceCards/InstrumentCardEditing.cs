// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections.Generic;
using Avalonia.Controls;
using Nota.Application;
using Nota.Engine;

namespace Nota.App;

internal sealed class InstrumentCardEditing : IEnvParams, ISpectrumSource
{
    private readonly DeviceCardContext _context;
    private readonly Track? _track;
    private ChainInstrument? _chain;

    public InstrumentCardEditing(DeviceCardContext context, ChainInstrument? chain)
    {
        _context = context;
        _track = context.TargetTrack;
        Rebind(chain);
    }

    public InstrumentEdit? Instrument { get; private set; }
    public void Rebind(ChainInstrument? chain)
    {
        _chain = chain;
        Instrument = chain?.Edit() ?? _track?.Devices.EditInstrument();
    }
    public bool IsAvailable => Instrument?.IsAvailable == true;
    public int TrackId => _context.TrackId;
    public InstrumentPlace Place => Instrument?.Place ?? default;
    public int Count => Instrument?.Count ?? 0;
    public int ViewIndex
    {
        get
        {
            for (int p = Count - 1; p >= 0; p--)
                if (Id(p) == InstrumentView.ParamId) return p;
            return -1;
        }
    }

    public bool IsMini => ViewIndex is var index and >= 0 && Get(index) >= 0.5f;
    public void SetMini(bool mini)
    {
        if (ViewIndex is var index and >= 0) Set(index, mini ? 1f : 0f);
    }

    public int VoiceCount => Instrument?.VoiceCount ?? -1;
    public bool HasOutputTap => _chain is null && _track is not null;
    public double SampleRate => _context.Audio?.SampleRate ?? 44100.0;
    public int ReadOutput(float[] output) => HasOutputTap && IsAvailable ? _track!.ReadInstrumentOutput(output) : 0;
    bool ISpectrumSource.CanRead => HasOutputTap;
    int ISpectrumSource.Read(float[] samples) => ReadOutput(samples);
    public int ReadScope(float[] output) => _chain?.ReadScope(output) ?? (IsAvailable ? _track!.ReadInstrumentScope(output) : 0);
    public int ReadHeldNotes(int[] output) => _chain?.ReadHeldNotes(output) ?? (IsAvailable ? _track!.ReadHeldNotes(output) : 0);

    public string Id(int parameter) => Instrument?.Id(parameter) ?? "";
    public string Name(int parameter) => Instrument?.Name(parameter) ?? "";
    public string Text(int parameter) => Instrument?.Text(parameter) ?? "";
    public float Default(int parameter) => Instrument?.Default(parameter) ?? 0f;
    public float Get(int parameter) => Instrument?.Get(parameter) ?? 0f;
    public void Set(int parameter, float value) => Instrument?.Set(parameter, value);
    public void Begin(string id) => Instrument?.BeginWrite(id);
    public void End(string id) => Instrument?.EndWrite(id);

    public MidiTarget? LearnTarget(int parameter) => parameter < 0 || !IsAvailable ? null : _chain is null
        ? MidiTarget.PluginParam(_context.TrackId, -1, parameter) : _context.RackInstrumentLearnTarget(parameter);

    public void BindLearn(Control control, int parameter, string name)
    {
        if (LearnTarget(parameter) is { } target) MidiLearn.Bind(control, target, name);
    }

    public string MosaicProgram => _chain?.GetMosaicProgram() ?? (IsAvailable ? _track!.GetMosaicProgram() : "");
    public long MosaicSampleId(int zone) => _chain?.GetMosaicZoneSampleId(zone) ?? (IsAvailable ? _track!.GetMosaicZoneSampleId(zone) : 0);
    public bool SetMosaicProgram(string text, bool undoable = true)
    {
        if (_chain is not null)
        {
            if (_chain.ReplaceMosaicProgram(text, undoable) is not { } replacement) return false;
            Rebind(replacement);
            _context.NotifyChainInstrumentReplaced(replacement);
            return true;
        }
        if (!IsAvailable || !_track!.SetMosaicProgram(text, undoable)) return false;
        Rebind(null);
        return true;
    }

    /// <summary>Changes the program in place (another SF2 preset, specs/138) with the parameter
    /// values (by id) that come with it, as one undo step that brings both back: the instrument
    /// stays, so the notes it is playing ring on.</summary>
    public bool SwitchMosaicProgram(string text, IReadOnlyDictionary<string, float> values)
    {
        if (!IsAvailable) return false;
        byte[] before = _chain?.CaptureState() ?? _track!.Devices.GetPluginState(-1);
        if (Nota.Application.MosaicModel.StateWithProgram(before, text) is not { } state) return false;
        _context.History?.BeginGroup();
        try
        {
            if (!(_chain is { } chain ? chain.RestoreStateUndoable(state) : _track!.SetInstrumentStateUndoable(state))) return false;
            for (int i = 0, n = Instrument!.Count; i < n; i++)
                if (values.TryGetValue(Id(i), out float v)) { Begin(Id(i)); Set(i, v); End(Id(i)); }
            // A chain's parameters record no undo of their own: the step swaps its whole state back too.
            _chain?.RecordStateUndo(before);
            return true;
        }
        finally { _context.History?.EndGroup(); }
    }

    public bool TryGetMosaicStatus(out MosaicStatusInfo status)
    {
        status = default;
        return _chain is { } chain ? chain.TryGetMosaicStatus(out status) : IsAvailable && _track!.TryGetMosaicStatus(out status);
    }
}
