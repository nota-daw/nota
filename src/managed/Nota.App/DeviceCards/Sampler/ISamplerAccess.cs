// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Devices — a uniform view over a built-in Sampler so the one editor drives
// either the track's Sampler (deviceIndex -1) or a rack chain's Sampler. Chain params
// ride the generic rackChainInstrumentParam* surface; the sample/root/playhead use the
// rackChainSampler* API. Chain params follow macros (not direct automation), so their
// gestures are no-ops and they are not registered for automation live-follow.

using System;
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.App;

internal interface ISamplerAccess
{
    byte[] State();
    bool SetProgram(SamplerSliceProgram program);
    void Audition(int note);
    bool CanCreateMidi => false;
    bool CreateMidi(SamplerSlice[] slices, double sampleRate, double bpm, double position, string name) => false;
    bool SliceToDrumRack(SamplerSlice[] slices, SamplerSliceProgram program, double position, string name) => false;
    int ParamCount();
    string ParamId(int i);
    float ParamGet(int i);
    void ParamSet(int i, float v);
    float ParamDefault(int i);
    bool Info(out long sampleId, out int root);
    void SetRoot(int note);
    void LoadSample(string path);   // load a new sample file (from a drop)
    float PlayPosition();
    void BeginGesture(string id);
    void EndGesture(string id);
    bool Automatable { get; }   // true → wire automation write + live-follow (track only)
    string ParamName(int i);
    /// <summary>The engine's telemetry (SamplerModel scope); 0 floats when there is none (a rack chain).</summary>
    int Scope(float[] buf);
    /// <summary>MIDI Learn / CV for a control bound to param i (track only).</summary>
    void Learn(Avalonia.Controls.Control c, int i);
    /// <summary>The output spectrum for the filter graph (#531); none in a chain.</summary>
    FilterSpectrum? Spectrum() => null;
}

internal sealed class TrackSamplerAccess(IAudioEngine engine, int trackId) : ISamplerAccess
{
    public byte[] State() => engine.GetPluginState(trackId, -1);
    public bool SetProgram(SamplerSliceProgram program) => engine.SetInstrumentStateUndoable(trackId, program.Encode());
    public void Audition(int note) => engine.InstrumentAction(trackId, 1, note, 1);
    public bool CanCreateMidi => true;
    public bool CreateMidi(SamplerSlice[] slices, double sampleRate, double bpm, double position, string name)
    {
        if (slices.Length == 0 || sampleRate <= 0) return false;
        position = Math.Max(0, position);
        double startSeconds = engine.BeatToSeconds(position);
        var notes = SamplerSliceProgram.ToMidi(slices, sampleRate, bpm,
            elapsed => engine.SecondsToBeat(startSeconds + elapsed) - position);
        double length = notes[^1].StartBeat + notes[^1].LengthBeats;
        engine.BeginUndoGroup();
        try
        {
            int clip = engine.AddMidiClip(trackId, position, length);
            if (clip < 0) return false;
            engine.SetClipNotes(trackId, clip, notes);
            if (name.Length > 0) engine.SetClipName(trackId, clip, name);
            return true;
        }
        finally { engine.EndUndoGroup(); }
    }

    public bool SliceToDrumRack(SamplerSlice[] slices, SamplerSliceProgram program, double position, string name)
        => SamplerDrumRackExport.Create(engine, trackId, slices, program, position, name) > 0;

    public int ParamCount() => engine.PluginParamCount(trackId, -1);
    public string ParamId(int i) => engine.PluginParamId(trackId, -1, i);
    public float ParamGet(int i) => engine.PluginParamGet(trackId, -1, i);
    public void ParamSet(int i, float val) => engine.PluginParamSet(trackId, -1, i, val);
    public float ParamDefault(int i) => engine.InstrumentParamDefault(trackId, i);
    public bool Info(out long sampleId, out int root)
    {
        if (engine.TryGetSamplerInfo(trackId, out var si)) { sampleId = si.SampleId; root = si.RootNote; return true; }
        sampleId = 0; root = 60; return false;
    }
    public void SetRoot(int note) => engine.SetTrackSamplerRoot(trackId, note);
    public void LoadSample(string path) => engine.SetTrackSamplerSample(trackId, path, 60);
    public float PlayPosition() => engine.SamplerPlayPosition(trackId);
    public void BeginGesture(string id) => engine.BeginAutomationWrite(trackId, AutomationTarget.PluginParam, -1, -1, id);
    public void EndGesture(string id) => engine.EndAutomationWrite(trackId, AutomationTarget.PluginParam, -1, -1, id);
    public bool Automatable => true;
    public string ParamName(int i) => engine.PluginParamName(trackId, -1, i);
    public int Scope(float[] buf) => engine.InstrumentScope(trackId, buf);
    public void Learn(Avalonia.Controls.Control c, int i) => MidiLearn.Bind(c, MidiTarget.PluginParam(trackId, -1, i), ParamName(i));
    public FilterSpectrum? Spectrum() => new(engine, trackId);
}

internal sealed class ChainSamplerAccess(IAudioEngine engine, int trackId, int chain, int address = -1) : ISamplerAccess
{
    public byte[] State() => engine.RackDevGetChainInstrumentState(trackId, address, chain);
    public bool SetProgram(SamplerSliceProgram program) => engine.RackDevSetChainInstrumentStateUndoable(trackId, address, chain, program.Encode());
    public void Audition(int note) => engine.RackDevChainInstrumentAction(trackId, address, chain, 1, note, 1);

    public int ParamCount() => engine.RackDevChainInstrumentParamCount(trackId, address, chain);
    public string ParamId(int i) => engine.RackDevChainInstrumentParamId(trackId, address, chain, i);
    public float ParamGet(int i) => engine.RackDevChainInstrumentParamGet(trackId, address, chain, i);
    public void ParamSet(int i, float val) => engine.RackDevChainInstrumentParamSet(trackId, address, chain, i, val);
    public float ParamDefault(int i) => engine.RackDevChainInstrumentParamDefault(trackId, address, chain, i);
    public bool Info(out long sampleId, out int root)
    {
        if (engine.RackDevChainSamplerInfo(trackId, address, chain, out var si)) { sampleId = si.SampleId; root = si.RootNote; return true; }
        sampleId = 0; root = 60; return false;
    }
    public void SetRoot(int note) => engine.RackDevSetChainSamplerRoot(trackId, address, chain, note);
    public void LoadSample(string path) => engine.RackDevSetChainSamplerSample(trackId, address, chain, path, 60);
    public float PlayPosition() => engine.RackDevChainSamplerPlayPosition(trackId, address, chain);
    public void BeginGesture(string id) { }   // chain instrument params follow macros, not direct automation
    public void EndGesture(string id) { }
    public bool Automatable => false;
    public string ParamName(int i) => engine.RackDevChainInstrumentParamName(trackId, address, chain, i);
    public int Scope(float[] buf) => 0;
    public void Learn(Avalonia.Controls.Control c, int i) { }
}

/// <summary>The envelope graph's view of a Sampler's params, wherever the Sampler lives (#531).</summary>
internal sealed class SamplerEnvParams(ISamplerAccess acc) : IEnvParams
{
    public float Get(int i) => acc.ParamGet(i);
    public void Set(int i, float v) => acc.ParamSet(i, v);
    public float Default(int i) => acc.ParamDefault(i);
    public string Text(int i) => NotaNum.Pct(acc.ParamGet(i));
    public void Begin(string id) => acc.BeginGesture(id);
    public void End(string id) => acc.EndGesture(id);
    public MidiTarget? LearnTarget(int i) => null;   // the knobs under the graph learn
}
