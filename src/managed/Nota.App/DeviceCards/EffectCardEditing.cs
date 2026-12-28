// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Nota.Application;
using Nota.Engine;

namespace Nota.App;

/// <summary>Parameter, readout and gesture controls shared by an insert and a rack editor.</summary>
internal sealed class EffectCardEditing(DeviceCardContext ctx, int index, DeviceEditTarget? target, Func<int, MidiTarget?>? learnTarget)
{
    private int Track => ctx.TrackId;
    private DeviceChain? Devices => ctx.Devices;
    private ChainAudioEffect? ChainEffect => target?.AudioEffect;
    private readonly Dictionary<int, float> _found = [];   // what each value in hand was before the drag
    private readonly List<int> _along = [];

    public bool IsChainEffect => ctx.IsChainEffect;
    public bool IsAvailable => target?.IsAvailable ?? Devices is not null;
    public double SampleRate => ctx.Audio?.SampleRate ?? 44100.0;
    public ulong RackEffectIdentity => target?.Identity ?? 0;
    /// <summary>What a card's own view is remembered under: this very effect, wherever it is moved on its track.</summary>
    public InstrumentPlace Place => ctx.PlaceOf(IsChainEffect ? -2 : -1) with
        { Chain = IsChainEffect ? (long)RackEffectIdentity : Devices?.GetAudioEffectId(index) ?? 0 };
    public bool IsBypassed => target?.IsBypassed ?? Devices?.IsAudioEffectBypassed(index) ?? false;
    public int ParameterCount => target?.ParameterCount ?? Devices?.GetAudioEffectParameterCount(index) ?? 0;
    public string Name(int parameter) => target?.GetParameterName(parameter) ?? Devices?.GetAudioEffectParameterName(index, parameter) ?? "";
    public float Minimum(int parameter) => target?.GetParameterRange(parameter).Minimum ?? Devices?.GetAudioEffectParameterMin(index, parameter) ?? 0f;
    public float Maximum(int parameter) => target?.GetParameterRange(parameter).Maximum ?? Devices?.GetAudioEffectParameterMax(index, parameter) ?? 1f;
    public float Default(int parameter) => ChainEffect?.GetParameterDefault(parameter) ?? Devices?.GetAudioEffectParameterDefault(index, parameter) ?? 0f;
    public DeviceParamFlags Flags(int parameter) =>
        ChainEffect is { } effect ? (DeviceParamFlags)effect.GetParameterFlags(parameter)
        : Devices is { } devices ? (DeviceParamFlags)devices.GetAudioEffectParameterFlags(index, parameter) : DeviceParamFlags.Sound;

    public float Get(int parameter) => target is null ? (Devices?.GetAudioEffectParameter(index, parameter) ?? 0f)
        : target.TryGetParameter(parameter, out float value) ? value : 0f;

    public void Set(int parameter, float value)
    {
        if (target is null) Devices?.SetAudioEffectParameter(index, parameter, value);
        else target.TrySetParameter(parameter, value);
    }

    public void Begin(int parameter)
    {
        if (!ValueGrab.TakingBack) _found.TryAdd(parameter, Get(parameter));
        if (target is null && ctx.TargetTrack is { IsAvailable: true } track)
            track.Automation.BeginWrite(Nota.Engine.AutomationTarget.DeviceParameter, index, parameter, "");
    }

    /// <summary>Esc ends a drag too: then the value goes back to what it was at <see cref="Begin"/>.</summary>
    public void End(int parameter)
    {
        if (_found.Remove(parameter, out float found) && ValueGrab.TakingBack) Set(parameter, found);
        if (target is null && ctx.TargetTrack is { IsAvailable: true } track)
            track.Automation.EndWrite(Nota.Engine.AutomationTarget.DeviceParameter, index, parameter, "");
        if (_along.Count == 0) return;
        int[] along = [.. _along];
        _along.Clear();
        foreach (int other in along) End(other);
    }

    /// <summary>A value the drag that is beginning needs, such as the switch of what it moves. It ends with the
    /// drag, and Esc puts it back too.</summary>
    public void SetAlong(int parameter, float value)
    {
        if (Get(parameter).Equals(value)) return;
        Begin(parameter);
        Set(parameter, value);
        _along.Add(parameter);
    }

    public void BeginUndoGroup() => ctx.History?.BeginGroup();
    public void EndUndoGroup() => ctx.History?.EndGroup();

    public string GetBandText(int band, int field) => IsChainEffect ? "" : Devices?.GetEqBandText(index, band, field) ?? "";

    public void SetBandText(int band, string label, string note)
    {
        if (!IsChainEffect) Devices?.SetEqBandText(index, band, label, note);
    }

    public string SidechainName(string none) => SidechainSourcePicker.Name(ctx.Tracks, CurrentSidechainKey, none);

    public List<(string Label, bool Checked, Action? Pick, string? Tip)> SidechainMenuRows(Action changed) =>
        SidechainSourcePicker.MenuRows(ctx, this, changed);

    public MidiTarget? LearnTarget(int parameter) =>
        target is null ? MidiTarget.DeviceParam(Track, index, parameter) : learnTarget?.Invoke(parameter);

    public void Learn(Control control, int parameter, string name)
    {
        if (LearnTarget(parameter) is { } binding) MidiLearn.Bind(control, binding, name);
    }

    public ValueField Field(int parameter, string name, Func<double, string> format, Action? after = null) =>
        new(name, () => Get(parameter), format, value => Set(parameter, (float)Math.Clamp(value, 0, 1)),
            () => Begin(parameter), () => End(parameter), Default(parameter)) { After = after };

    public int ReadScope(float[] output, int count) =>
        ChainEffect?.ReadScope(output, count) ?? (Devices?.ReadAudioEffectScope(index, output, count) ?? 0);

    public Func<bool, float[], int> BindChorusLfo()
    {
        if (ChainEffect is { } effect) return (cents, output) => effect.ReadChorusLfoPreview(cents, output);
        if (Devices is not { } devices) return (_, _) => 0;
        long identity = devices.GetAudioEffectId(index);
        return (cents, output) => ctx.TargetTrack is { IsAvailable: true } && identity > 0
            && devices.GetAudioEffectId(index) == identity ? devices.ReadChorusLfoPreview(index, cents, output) : 0;
    }

    public Func<float[], float[], StereoLfoPreview> BindStereoLfo()
    {
        if (ChainEffect is { } effect) return (left, right) => effect.ReadStereoLfoPreview(left, right);
        if (Devices is not { } devices) return (_, _) => default;
        long identity = devices.GetAudioEffectId(index);
        return (left, right) => ctx.TargetTrack is { IsAvailable: true } && identity > 0
            && devices.GetAudioEffectId(index) == identity ? devices.ReadStereoLfoPreview(index, left, right) : default;
    }

    public Func<float[], float[], float[], AutoFilterLfoPreview> BindAutoFilterLfo()
    {
        if (ChainEffect is { } effect) return (raw, left, right) => effect.ReadAutoFilterLfoPreview(raw, left, right);
        if (Devices is not { } devices) return (_, _, _) => default;
        long identity = devices.GetAudioEffectId(index);
        return (raw, left, right) => ctx.TargetTrack is { IsAvailable: true } && identity > 0
            && devices.GetAudioEffectId(index) == identity ? devices.ReadAutoFilterLfoPreview(index, raw, left, right) : default;
    }

    public int ReadLayerWave(int layer, float[] output, int count) =>
        ChainEffect?.ReadLayerWave(layer, output, count) ?? (Devices?.ReadAudioEffectLayerWave(index, layer, output, count) ?? 0);

    public string ReadText(int id) => ChainEffect?.GetText(id) ?? Devices?.GetAudioEffectText(index, id) ?? "";
    public bool TryLoadFile(string path) => ChainEffect?.LoadFile(path) ?? (Devices?.LoadAudioEffectFile(index, path) == true);

    public byte[] CaptureState() => ChainEffect?.CaptureState() ?? Devices?.GetAudioEffectState(index) ?? [];

    public void SendAction(int id, int intArg, float floatArg)
    {
        if (ChainEffect is { } effect) effect.TrySendAction(id, intArg, floatArg);
        else Devices?.SendAudioEffectAction(index, id, intArg, floatArg);
    }

    public SidechainKey CurrentSidechainKey
    {
        get
        {
            if (ChainEffect is { } effect)
            {
                var key = effect.GetSidechain();
                return key.Source > 0 ? new(key.Source, key.Part) : SidechainKey.None;
            }
            return Devices?.GetAudioEffectSidechainKey(index) is { } top && top.SourceTrackId > 0
                ? top : SidechainKey.None;
        }
    }

    public bool AcceptsSidechain => ChainEffect?.AcceptsSidechain ?? Devices?.DoesAudioEffectAcceptSidechain(index) ?? false;
    public int SidechainSource => ChainEffect?.GetSidechain().Source ?? Devices?.GetAudioEffectSidechainSource(index) ?? -1;
    public bool SidechainTapPre => ChainEffect?.GetSidechain().TapPre ?? Devices?.GetAudioEffectSidechainTapPre(index) ?? false;
    public float SidechainGain => ChainEffect?.GetSidechain().GainDb ?? Devices?.GetAudioEffectSidechainGain(index) ?? 0f;

    public int SetSidechainKey(int source, int part)
    {
        if (ChainEffect is not { } effect) return Devices?.SetAudioEffectSidechainKey(index, source, part) ?? -1;
        return effect.SetSidechain(effect.GetSidechain() with { Source = source, Part = part });
    }

    public void SetSidechainSource(int source)
    {
        if (ChainEffect is null) Devices?.SetAudioEffectSidechainSource(index, source);
        else SetSidechainKey(source, SidechainKey.WholeTrack);
    }

    public void SetSidechainGain(float gainDb)
    {
        if (ChainEffect is not { } effect) Devices?.SetAudioEffectSidechainGain(index, gainDb);
        else effect.SetSidechain(effect.GetSidechain() with { GainDb = gainDb });
    }

    public void SetSidechainTapPre(bool tapPre)
    {
        if (ChainEffect is not { } effect) Devices?.SetAudioEffectSidechainTapPre(index, tapPre);
        else effect.SetSidechain(effect.GetSidechain() with { TapPre = tapPre });
    }
}
