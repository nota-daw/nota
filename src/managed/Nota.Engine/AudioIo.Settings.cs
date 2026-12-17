// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class AudioIo
{
    /// <summary>Read the staged configuration. Call <see cref="ApplySettings"/> to activate changes.</summary>
    public AudioConfiguration GetConfiguration()
    {
        EngineHandle handle = _engine.Handle;
        return new AudioConfiguration(
            NativeText.PtrToUtf8(NativeMethods.AudioOutputDevice(handle)) ?? "",
            NativeText.PtrToUtf8(NativeMethods.AudioInputDevice(handle)) ?? "",
            NativeMethods.AudioSampleRate(handle),
            NativeMethods.AudioBufferFrames(handle),
            NativeMethods.AudioWasapiExclusive(handle) != 0);
    }

    /// <summary>Stage WASAPI exclusive mode (Windows only; ignored elsewhere). Call <see cref="ApplySettings"/> to apply.</summary>
    public void SetWasapiExclusive(bool enabled) => EngineException.Check(
        NativeMethods.AudioSetWasapiExclusive(_engine.Handle, enabled ? 1 : 0), nameof(SetWasapiExclusive));

    public string EffectiveInputUid => NativeText.ReadUtf8(
        (buffer, capacity) => NativeMethods.AudioEffectiveInputUid(_engine.Handle, buffer, capacity));

    public string EffectiveOutputUid => NativeText.ReadUtf8(
        (buffer, capacity) => NativeMethods.AudioEffectiveOutputUid(_engine.Handle, buffer, capacity));

    /// <summary>True when the last <see cref="ApplySettings"/> fell back from exclusive to shared mode.</summary>
    public bool ExclusiveFallback => NativeMethods.AudioExclusiveFallback(_engine.Handle) != 0;
    /// <summary>True when no audio output device opened and the engine is running on a silent stand-in.</summary>
    public bool SilentFallback => NativeMethods.AudioSilentFallback(_engine.Handle) != 0;
    public string FallbackReason => NativeText.PtrToUtf8(NativeMethods.AudioFallbackReason(_engine.Handle)) ?? "";
    public int InputLatencyFrames => NativeMethods.AudioInputLatencyFrames(_engine.Handle);
    public int OutputLatencyFrames => NativeMethods.AudioOutputLatencyFrames(_engine.Handle);

    public AudioBackend Backend => (AudioBackend)NativeMethods.AudioSystem(_engine.Handle);
    public AudioBackend ActiveBackend => (AudioBackend)NativeMethods.AudioActiveSystem(_engine.Handle);

    /// <summary>Stage the audio backend on Windows (no-op on other platforms). Call <see cref="ApplySettings"/> to apply.</summary>
    public void SetBackend(AudioBackend backend) => EngineException.Check(
        NativeMethods.AudioSetSystem(_engine.Handle, (int)backend), nameof(SetBackend));

    public static bool IsAsioAvailable => NativeMethods.AudioAsioAvailable() != 0;

    public static IReadOnlyList<ConnectedDevice> GetAsioDrivers()
    {
        NativeMethods.AudioRefreshDevices();
        var drivers = new ConnectedDevice[NativeMethods.AudioAsioDriverCount()];
        for (int i = 0; i < drivers.Length; i++)
        {
            string id = NativeText.PtrToUtf8(NativeMethods.AudioAsioDriverId(i)) ?? "";
            string name = NativeText.PtrToUtf8(NativeMethods.AudioAsioDriverName(i)) ?? "";
            drivers[i] = new ConnectedDevice(id, name);
        }
        return drivers;
    }

    public string AsioDriver => NativeText.PtrToUtf8(NativeMethods.AudioAsioDriver(_engine.Handle)) ?? "";

    public void SetAsioDriver(string? id) => EngineException.Check(
        NativeMethods.AudioSetAsioDriver(_engine.Handle, id ?? ""), nameof(SetAsioDriver));

    public IReadOnlyList<string> GetAsioChannels(bool input)
    {
        EngineHandle handle = _engine.Handle;
        int direction = input ? 1 : 0;
        var channels = new string[NativeMethods.AudioAsioChannelCount(handle, direction)];
        for (int i = 0; i < channels.Length; i++)
            channels[i] = NativeText.PtrToUtf8(NativeMethods.AudioAsioChannelName(handle, direction, i)) ?? $"{i + 1}";
        return channels;
    }

    public int GetAsioPair(bool input) => NativeMethods.AudioAsioPair(_engine.Handle, input ? 1 : 0);

    public void SetAsioPair(bool input, int firstChannel) => EngineException.Check(
        NativeMethods.AudioSetAsioPair(_engine.Handle, input ? 1 : 0, Math.Max(0, firstChannel)), nameof(SetAsioPair));

    public bool TryOpenAsioControlPanel() => NativeMethods.AudioAsioOpenControlPanel(_engine.Handle) == EngineResult.Ok;
    /// <summary>True while an ASIO driver's control panel is open; defer <see cref="ApplySettings"/> until it closes.</summary>
    public bool IsAsioControlPanelOpen => NativeMethods.AudioAsioPanelOpen(_engine.Handle) != 0;
    public AudioIoEvent PollDeviceEvent() => (AudioIoEvent)NativeMethods.AudioPollDeviceEvent(_engine.Handle);
    public static bool RunAsioSelfTest() => NativeMethods.AsioSelfTest() == 1;

    public int InputChannelCount => NativeMethods.AudioInputChannelCount(_engine.Handle);
    public int OutputChannelCount => NativeMethods.AudioOutputChannelCount(_engine.Handle);

    public string GetInputChannelName(int index) => NativeText.ReadUtf8(
        (buffer, capacity) => NativeMethods.AudioInputChannelName(_engine.Handle, index, buffer, capacity));

    public string GetOutputChannelName(int index) => NativeText.ReadUtf8(
        (buffer, capacity) => NativeMethods.AudioOutputChannelName(_engine.Handle, index, buffer, capacity));

    public int ProbeInput() => NativeMethods.AudioInputProbe(_engine.Handle);

    public void SetDisabledInputs(int[] channels) => NativeMethods.AudioInputSetDisabled(_engine.Handle, channels, channels.Length);

    /// <summary>Assign Main and Cue to zero-based device channels. A negative Cue channel disables its output.</summary>
    public bool TrySetOutputRouting(int mainFirst, int mainWidth, int cueFirst, int cueWidth) =>
        NativeMethods.AudioSetOutputRouting(_engine.Handle, mainFirst, mainWidth, cueFirst, cueWidth) == EngineResult.Ok;

    public AudioOutputRoutingState OutputRouting => (AudioOutputRoutingState)NativeMethods.AudioOutputRoutingState(_engine.Handle);
}

public readonly record struct AudioConfiguration(string OutputUid, string InputUid, double SampleRate,
    int BufferFrames, bool WasapiExclusive);
public enum AudioBackend { Wasapi = 0, Asio = 1 }
public enum AudioIoEvent { None = 0, ResetRequested = 1, DriverFailed = 2 }
[Flags]
public enum AudioOutputRoutingState { Ok = 0, MainFellBack = 1, CueUnavailable = 2 }
