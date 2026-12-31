// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>An insert effect identified by native instance ID within its owning chain.</summary>
public sealed class AudioEffect
{
    private const int EffectRackKind = 5;
    private readonly Engine _engine;
    private readonly Track _track;

    internal AudioEffect(Engine engine, Track track, long id)
    {
        _engine = engine;
        _track = track;
        Id = id;
    }

    public long Id { get; }
    public bool IsAvailable => TryGetIndex(out _);
    public bool IsBypassed => NativeMethods.DeviceBypassed(_engine.Handle, _track.Id, CurrentIndex()) != 0;
    public int ParameterCount => NativeMethods.DeviceParamCount(_engine.Handle, _track.Id, CurrentIndex());
    internal Track Track => _track;

    /// <summary>Find the effect's current index after a chain reorder.</summary>
    public bool TryGetIndex(out int index)
    {
        index = -1;
        if (!_track.IsAvailable) return false;

        var handle = _engine.Handle;
        int count = NativeMethods.TrackDeviceCount(handle, _track.Id);
        for (int i = 0; i < count; i++)
        {
            if (NativeMethods.TrackDeviceId(handle, _track.Id, i) != Id) continue;
            index = i;
            return true;
        }
        return false;
    }

    public AudioEffectInfo GetInfo()
    {
        int index = CurrentIndex();
        var handle = _engine.Handle;
        string name = Marshal.PtrToStringUTF8(NativeMethods.DeviceName(handle, _track.Id, index)) ?? "";
        string? pluginId = Marshal.PtrToStringUTF8(NativeMethods.TrackDevicePluginId(handle, _track.Id, index));
        int kind = NativeMethods.TrackDeviceBuiltinKind(handle, _track.Id, index);
        return new AudioEffectInfo(name, kind >= 0 ? kind : null, string.IsNullOrEmpty(pluginId) ? null : pluginId);
    }

    public void SetBypassed(bool bypassed) => EngineException.Check(
        NativeMethods.SetDeviceBypassed(_engine.Handle, _track.Id, CurrentIndex(), bypassed ? 1 : 0), nameof(SetBypassed));

    public void Move(int index) => EngineException.Check(
        NativeMethods.MoveDevice(_engine.Handle, _track.Id, CurrentIndex(), index), nameof(Move));

    public bool Remove() => NativeMethods.RemoveDevice(_engine.Handle, _track.Id, CurrentIndex()) == EngineResult.Ok;

    public DeviceParameterInfo ReadParameter(int parameterIndex)
    {
        int index = CurrentIndex();
        var handle = _engine.Handle;
        int track = _track.Id;
        string name = Marshal.PtrToStringUTF8(NativeMethods.DeviceParamName(handle, track, index, parameterIndex)) ?? "";
        return new DeviceParameterInfo(parameterIndex, name,
            NativeMethods.DeviceGetParam(handle, track, index, parameterIndex),
            NativeMethods.DeviceParamMin(handle, track, index, parameterIndex),
            NativeMethods.DeviceParamMax(handle, track, index, parameterIndex),
            NativeMethods.DeviceParamDefault(handle, track, index, parameterIndex));
    }

    public void SetParameter(int parameterIndex, float value) => EngineException.Check(
        NativeMethods.DeviceSetParam(_engine.Handle, _track.Id, CurrentIndex(), parameterIndex, value), nameof(SetParameter));

    public void SetPluginParameter(int parameterIndex, float normalized) => EngineException.Check(
        NativeMethods.PluginParamSet(_engine.Handle, _track.Id, CurrentIndex(), parameterIndex, normalized), nameof(SetPluginParameter));

    public EffectRack? AsRack() => GetInfo().BuiltinKind == EffectRackKind ? new EffectRack(_engine, _track, this) : null;

    public PluginLoadStatus GetPluginLoadStatus()
    {
        int index = CurrentIndex();
        var handle = _engine.Handle;
        var state = (PluginLoadState)NativeMethods.DevicePluginLoadState(handle, _track.Id, index);
        int reason = NativeMethods.DevicePluginLoadReasonCode(handle, _track.Id, index);
        string? argument = Marshal.PtrToStringUTF8(NativeMethods.DevicePluginLoadReasonArg(handle, _track.Id, index));
        return new PluginLoadStatus(state, reason, argument);
    }

    internal int CurrentIndex()
    {
        ObjectDisposedException.ThrowIf(_engine.IsDisposed, _engine);
        return TryGetIndex(out int index) ? index : throw new InvalidOperationException("The effect is no longer available on this track.");
    }
}

public readonly record struct AudioEffectInfo(string Name, int? BuiltinKind, string? PluginId);
public readonly record struct DeviceParameterInfo(int Index, string Name, float Value, float Minimum, float Maximum, float DefaultValue);
/// <summary><see cref="Unloaded"/>: out of memory while its track is off (specs/153).</summary>
public enum PluginLoadState { Loaded = 0, Waiting = 1, Loading = 2, NotResponding = 3, Failed = 4, Unloaded = 5 }
public readonly record struct PluginLoadStatus(PluginLoadState State, int ReasonCode, string? ReasonArgument);

/// <summary>What the device card's buttons do to a load.</summary>
public enum PluginLoadAction { KeepWaiting = 1, GiveUp = 2, TryAgain = 3 }

/// <summary>Why a hosted plug-in hasn't loaded (yet), as the engine reports it; the app words it.
/// The argument (DevicePluginLoadReasonArg) is the plug-in waited for (<see cref="WaitingFor"/>),
/// this plug-in's name (<see cref="NotResponding"/>) or the format's message (<see cref="Failed"/>).</summary>
public enum PluginLoadReason
{
    None = 0, WaitingFor = 1, NotResponding = 2, GaveUp = 3, RestartRequired = 4,
    FrozeNota = 5, Failed = 6, Removed = 7, NotInstalled = 8,
}

/// <summary>Auto-sleep policy for hosted plugins and instruments (matches native NotaPluginSleepMode).</summary>
public enum PluginSleepMode
{
    Auto = 0,
    Never = 1,
}
