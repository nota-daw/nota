// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — a uniform view over a built-in Sampler so the one editor drives
// either the track's Sampler (deviceIndex -1) or a rack chain's Sampler. Chain params
// ride the generic rackChainInstrumentParam* surface; the sample/root/playhead use the
// rackChainSampler* API. Chain params follow macros (not direct automation), so their
// gestures are no-ops and they are not registered for automation live-follow.

using System;
using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;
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
    InstrumentLfoPreview ReadLfoPreview(float[] samples);
    /// <summary>MIDI Learn / CV for a control bound to param i (track only).</summary>
    void Learn(Avalonia.Controls.Control c, int i);
    /// <summary>The output spectrum for the filter graph (#531); none in a chain.</summary>
    FilterSpectrum? Spectrum() => null;
}

internal sealed class TrackSamplerAccess(Track track, InstrumentCardEditing edit, TrackCollection tracks,
    AudioIo audio, Transport transport, SampleProvenance samples) : ISamplerAccess
{
    public byte[] State() => edit.Instrument?.CaptureState() ?? [];
    public bool SetProgram(SamplerSliceProgram program) => edit.IsAvailable && track.SetInstrumentStateUndoable(program.Encode());
    public void Audition(int note) => edit.Instrument?.SendAction(1, note, 1);
    public bool CanCreateMidi => true;
    public bool CreateMidi(SamplerSlice[] slices, double sampleRate, double bpm, double position, string name)
    {
        if (slices.Length == 0 || sampleRate <= 0 || edit.Instrument is not { IsAvailable: true } instrument) return false;
        position = Math.Max(0, position);
        double startSeconds = transport.BeatToSeconds(position);
        var notes = SamplerSliceProgram.ToMidi(slices, sampleRate, bpm,
            elapsed => transport.SecondsToBeat(startSeconds + elapsed) - position);
        double length = notes[^1].StartBeat + notes[^1].LengthBeats;
        var history = instrument.History;
        var clips = track.Clips;
        history.BeginGroup();
        try
        {
            if (!clips.TryAddMidi(position, length, out int clip)) return false;
            clips.SetNotes(clip, notes);
            if (name.Length > 0) clips.SetName(clip, name);
            return true;
        }
        finally { history.EndGroup(); }
    }

    public bool SliceToDrumRack(SamplerSlice[] slices, SamplerSliceProgram program, double position, string name)
        => edit.Instrument is { IsAvailable: true } instrument
            && SamplerDrumRackExport.Create(tracks, track, audio, transport, instrument.History, samples, slices, program, position, name) > 0;

    public int ParamCount() => edit.Count;
    public string ParamId(int i) => edit.Id(i);
    public float ParamGet(int i) => edit.Get(i);
    public void ParamSet(int i, float val) => edit.Set(i, val);
    public float ParamDefault(int i) => edit.Default(i);
    public bool Info(out long sampleId, out int root)
    {
        if (edit.IsAvailable && track.TryGetSamplerInfo(out var info))
        {
            sampleId = info.SampleId;
            root = info.RootNote;
            return true;
        }
        sampleId = 0;
        root = 60;
        return false;
    }

    public void SetRoot(int note)
    {
        if (edit.IsAvailable) track.SetSamplerRoot(note);
    }

    public void LoadSample(string path)
    {
        if (edit.IsAvailable && track.SetSamplerSample(path) && track.TryGetSamplerInfo(out var info))
            samples.RememberSample(info.SampleId, path);
    }

    public float PlayPosition() => edit.IsAvailable ? track.SamplerPlayPosition : -1f;
    public void BeginGesture(string id) => edit.Begin(id);
    public void EndGesture(string id) => edit.End(id);
    public bool Automatable => true;
    public string ParamName(int i) => edit.Name(i);
    public int Scope(float[] buf) => edit.ReadScope(buf);
    public InstrumentLfoPreview ReadLfoPreview(float[] samples) => edit.Instrument?.ReadLfoPreview(0, samples) ?? default;
    public void Learn(Avalonia.Controls.Control c, int i) => edit.BindLearn(c, i, ParamName(i));
    public FilterSpectrum? Spectrum() => new(edit);
}

internal sealed class ChainSamplerAccess(Nota.Engine.ChainInstrument instrument, Func<int, MidiTarget?> learn,
    Nota.Application.Samples.SampleProvenance? samples) : ISamplerAccess
{
    private Nota.Engine.ChainInstrument _instrument = instrument;
    private InstrumentEdit _edit = instrument.Edit();
    public Nota.Engine.ChainInstrument Instrument => _instrument;
    internal void Rebind(Nota.Engine.ChainInstrument replacement)
    {
        _instrument = replacement;
        _edit = replacement.Edit();
    }
    public byte[] State() => _instrument.CaptureState();
    public bool SetProgram(SamplerSliceProgram program) => _instrument.RestoreStateUndoable(program.Encode());
    public void Audition(int note) => _instrument.SendAction(1, note, 1);

    public int ParamCount() => _instrument.Target.ParameterCount;
    public string ParamId(int i) => _instrument.GetParameterId(i);
    public float ParamGet(int i) => _instrument.Target.TryGetParameter(i, out float value) ? value : 0f;
    public void ParamSet(int i, float val) => _instrument.Target.TrySetParameter(i, val);
    public float ParamDefault(int i) => _instrument.GetParameterDefault(i);
    public bool Info(out long sampleId, out int root)
    {
        if (_instrument.TryGetSamplerInfo(out var si)) { sampleId = si.SampleId; root = si.RootNote; return true; }
        sampleId = 0; root = 60; return false;
    }
    public void SetRoot(int note) => _instrument.SetSamplerRoot(note);
    public void LoadSample(string path)
    {
        if (_instrument.ReplaceSamplerSample(path, 60) is not { } replacement) return;
        Rebind(replacement);
        if (_instrument.TryGetSamplerInfo(out var info)) samples?.RememberSample(info.SampleId, path);
    }

    public float PlayPosition() => _instrument.SamplerPlayPosition;
    public void BeginGesture(string id) { }   // chain instrument params follow macros, not direct automation
    public void EndGesture(string id) { }
    public bool Automatable => false;
    public string ParamName(int i) => _instrument.Target.GetParameterName(i);
    public int Scope(float[] buf) => 0;
    public InstrumentLfoPreview ReadLfoPreview(float[] samples) => _edit.ReadLfoPreview(0, samples);
    public void Learn(Avalonia.Controls.Control c, int i)
    {
        if (_instrument.Target.IsAvailable && learn(i) is { } target) MidiLearn.Bind(c, target, ParamName(i));
    }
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
