// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Edits one instrument on the serialized control thread. A replacement at the
/// captured address expires it, and changing the current project expires the track.</summary>
public sealed class InstrumentEdit
{
    private const int ParameterGestureLimit = 64;
    private readonly Engine _engine;
    private readonly ChainInstrument? _chain;
    private readonly long _id;
    private readonly long _generation;

    internal InstrumentEdit(Engine engine, Track track, ChainInstrument? chain = null)
    {
        _engine = engine;
        Track = track;
        _chain = chain;
        _generation = engine.ProjectGeneration;
        if (chain is null && track.IsAvailable) _id = track.Devices.InstrumentId;
    }

    public Track Track { get; }
    public InstrumentPlace Place => _chain is { } chain ? new(_generation, Track.Id, chain.RackAddress, chain.ChainId) : new(_generation, Track.Id);
    public EditHistory History => _engine.History;
    public bool InChain => _chain is not null;
    public bool IsAvailable => _chain?.Target.IsAvailable
        ?? (_engine.ProjectGeneration == _generation && Track.IsAvailable && Track.Devices.InstrumentId == _id);
    public int Kind => IsAvailable ? _chain is { } chain ? chain.Target.BuiltinKind ?? -1 : Track.Devices.InstrumentKind : -2;
    public int Count => _chain?.Target.ParameterCount ?? (IsAvailable ? Track.Devices.GetPluginParameterCount(-1) : 0);
    public int VoiceCount => _chain?.ActiveVoiceCount ?? (IsAvailable ? Track.ActiveVoiceCount : -1);
    public string Id(int parameter) => _chain?.GetParameterId(parameter) ?? (IsAvailable ? Track.Devices.GetPluginParameterId(-1, parameter) : "");
    public string Name(int parameter) => _chain?.Target.GetParameterName(parameter) ?? (IsAvailable ? Track.Devices.GetPluginParameterName(-1, parameter) : "");
    public string Text(int parameter) => !InChain && IsAvailable ? Track.Devices.GetPluginParameterText(-1, parameter) : "";
    public float Default(int parameter) => _chain?.GetParameterDefault(parameter) ?? (IsAvailable ? Track.Devices.GetInstrumentParameterDefault(parameter) : 0f);

    public float Get(int parameter)
    {
        if (_chain is { } chain) return chain.Target.TryGetParameter(parameter, out float value) ? value : 0f;
        return IsAvailable ? Track.Devices.GetPluginParameter(-1, parameter) : 0f;
    }

    public void Set(int parameter, float value)
    {
        if (_chain is { } chain) chain.Target.TrySetParameter(parameter, value);
        else if (IsAvailable) Track.Devices.SetPluginParameter(-1, parameter, value);
    }

    public void BeginWrite(string id)
    {
        if (!InChain && IsAvailable) _engine.Automation.BeginWrite(Track, AutomationTarget.PluginParameter, -1, -1, id);
    }

    public void EndWrite(string id)
    {
        if (!InChain && IsAvailable) _engine.Automation.EndWrite(Track, AutomationTarget.PluginParameter, -1, -1, id);
    }

    public byte[] CaptureState() => _chain?.CaptureState() ?? (IsAvailable ? Track.Devices.GetPluginState(-1) : []);

    /// <summary>Reads the instrument effect modulation with three voice slots per frame. Returns the active voice count.</summary>
    public int ReadModulationEffectPreview(Span<float> output, int part = 0, int side = 0)
    {
        if (output.IsEmpty || !IsAvailable) return 0;
        return _chain?.ReadModulationEffectPreview(part, side, output)
            ?? NativeMethods.ReadInstrumentModFxPreview(_engine.Handle, Track.Id, -1, -1, part, side, output);
    }

    /// <summary>Read the configured LFO shape and any live playhead without advancing playback.</summary>
    public InstrumentLfoPreview ReadLfoPreview(int lfo, Span<float> output, int part = 0, int side = 0)
    {
        if (output.IsEmpty || !IsAvailable) return default;
        return _chain?.ReadLfoPreview(part, side, lfo, output)
            ?? NativeMethods.ReadLfoPreview(_engine.Handle, Track.Id, -1, -1, part, side, lfo, output);
    }

    public void SendAction(int id, int intArg = 0, float floatArg = 0f)
    {
        if (_chain is { } chain) chain.SendAction(id, intArg, floatArg);
        else if (IsAvailable) Track.SendInstrumentAction(id, intArg, floatArg);
    }

    /// <summary>Writes values as one undo step. Track instruments use mixer gestures.
    /// Chain instruments record the change against their captured state.</summary>
    public void WriteParameters(ReadOnlySpan<(int Index, float Value)> changes)
    {
        if (changes.IsEmpty || !IsAvailable) return;
        if (_chain is { } chain)
        {
            byte[] before = chain.CaptureState();
            foreach (var (index, value) in changes) chain.Target.TrySetParameter(index, value);
            chain.RecordStateUndo(before);
            return;
        }

        Span<MixGestureTarget> targets = stackalloc MixGestureTarget[ParameterGestureLimit];
        History.BeginGroup();
        try
        {
            while (!changes.IsEmpty)
            {
                int count = Math.Min(changes.Length, targets.Length);
                for (int i = 0; i < count; i++) targets[i] = MixGestureTarget.PluginParameter(Track.Id, -1, changes[i].Index);
                int gesture = _engine.Mixer.BeginMixGesture(targets[..count]);
                try
                {
                    foreach (var (index, value) in changes[..count]) Set(index, value);
                }
                finally { _engine.Mixer.EndMixGesture(gesture); }
                changes = changes[count..];
            }
        }
        finally { History.EndGroup(); }
    }
}

public readonly record struct InstrumentLfoPreview(int Count, float Phase, float Value);
