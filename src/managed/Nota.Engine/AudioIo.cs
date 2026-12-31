// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Lifecycle of the engine's live audio output.</summary>
public sealed partial class AudioIo
{
    private readonly Engine _engine;

    internal AudioIo(Engine engine) => _engine = engine;

    public double SampleRate => NativeMethods.SampleRate(_engine.Handle);
    public bool IsRunning => NativeMethods.IsRunning(_engine.Handle) != 0;
    public double NegotiatedSampleRate => NativeMethods.AudioNegotiatedSampleRate(_engine.Handle);
    public int NegotiatedBufferFrames => NativeMethods.AudioNegotiatedBufferFrames(_engine.Handle);

    public static IReadOnlyList<ConnectedDevice> GetOutputDevices() => GetDevices(capture: false);
    public static IReadOnlyList<ConnectedDevice> GetInputDevices() => GetDevices(capture: true);

    public void Start() => EngineException.Check(StartOutput(), nameof(Start));
    public void Stop() => EngineException.Check(StopOutput(), nameof(Stop));

    /// <summary>Stage a device. A null UID selects the system default.</summary>
    public void SetOutputDevice(string? uid) => EngineException.Check(
        NativeMethods.AudioSetOutputDevice(_engine.Handle, uid ?? ""), nameof(SetOutputDevice));

    public void SetInputDevice(string? uid) => EngineException.Check(
        NativeMethods.AudioSetInputDevice(_engine.Handle, uid ?? ""), nameof(SetInputDevice));

    public void SetSampleRate(double rate) => EngineException.Check(
        NativeMethods.AudioSetSampleRate(_engine.Handle, rate), nameof(SetSampleRate));

    public void SetBufferFrames(int frames) => EngineException.Check(
        NativeMethods.AudioSetBufferFrames(_engine.Handle, frames), nameof(SetBufferFrames));

    /// <summary>Persist staged settings and restart the backend.</summary>
    public void ApplySettings() => EngineException.Check(NativeMethods.AudioApply(_engine.Handle), nameof(ApplySettings));

    public bool TryGetSampleInfo(long sampleId, out SampleInfo info)
    {
        bool ok = NativeMethods.SampleGetInfo(_engine.Handle, sampleId, out var native) != 0;
        info = ok ? new SampleInfo(native.Channels, native.Frames, native.SampleRate) : default;
        return ok;
    }

    public float[] ReadSample(long sampleId)
    {
        EngineHandle handle = _engine.Handle;
        long total = NativeMethods.SampleRead(handle, sampleId, null, 0);
        if (total <= 0)
            return [];
        var buffer = new float[total];
        long read = NativeMethods.SampleRead(handle, sampleId, buffer, total);
        if (read <= 0)
            return [];
        return read < total ? buffer[..(int)read] : buffer;
    }

    /// <summary>The whole sample as min/max pairs from its peak table: quick however long the sample is.
    /// Returns the pairs read, 0 when it is gone.</summary>
    public int ReadSamplePeaks(long sampleId, float[] outMinMax)
        => outMinMax.Length < 2 ? 0 : NativeMethods.SamplePeaks(_engine.Handle, sampleId, outMinMax, outMinMax.Length / 2);

    private EngineResult StartOutput() => NativeMethods.Start(_engine.Handle);
    private EngineResult StopOutput() => NativeMethods.Stop(_engine.Handle);

    private static IReadOnlyList<ConnectedDevice> GetDevices(bool capture)
    {
        NativeMethods.AudioRefreshDevices();
        int count = capture ? NativeMethods.AudioInputDeviceCount() : NativeMethods.AudioOutputDeviceCount();
        var devices = new ConnectedDevice[Math.Max(0, count)];
        for (int i = 0; i < devices.Length; i++)
        {
            string uid = Marshal.PtrToStringUTF8(capture ? NativeMethods.AudioInputDeviceUid(i) : NativeMethods.AudioOutputDeviceUid(i)) ?? "";
            string name = Marshal.PtrToStringUTF8(capture ? NativeMethods.AudioInputDeviceName(i) : NativeMethods.AudioOutputDeviceName(i)) ?? "";
            devices[i] = new ConnectedDevice(uid, name);
        }
        return devices;
    }
}

public readonly record struct ConnectedDevice(string Uid, string Name);
public readonly record struct SampleInfo(int Channels, long Frames, double SampleRate);
