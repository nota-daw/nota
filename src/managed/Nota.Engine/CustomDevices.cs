// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;
using System.Text;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Custom DSP device loading, verification, trust, and telemetry.</summary>
public sealed class CustomDevices
{
    private const int AudioEffectCustomKind = 28;
    private const int MidiEffectCustomKind = 7;
    private const int InstrumentCustomKind = 20;
    private const int AudioEffectRackKind = 5;
    private const int DrumRackInstrumentKind = 4;

    private readonly Engine _engine;

    internal CustomDevices(Engine engine) => _engine = engine;

    /// <summary>JSON description of the engine's built-in DSP intrinsics for custom device kind <paramref name="kind"/>.</summary>
    public unsafe string IntrinsicsJson(int kind = 0)
    {
        EngineHandle handle = _engine.Handle;
        return NativeText.ReadUtf8((buffer, capacity) =>
        {
            fixed (byte* ptr = buffer)
                return NativeMethods.CustomIntrinsicsJson(handle, kind, ptr, capacity);
        });
    }

    /// <summary>Verify a compiled bytecode blob with the engine's verifier without installing it.</summary>
    public unsafe CustomProgramError? CheckProgram(ReadOnlySpan<byte> bytecode)
    {
        if (bytecode.IsEmpty)
            return new CustomProgramError(-1, -1, "empty program");

        EngineHandle handle = _engine.Handle;
        IntPtr program;
        NativeCustomError error;
        fixed (byte* ptr = bytecode)
            program = NativeMethods.CustomProgramLoad(handle, ptr, bytecode.Length, out error);

        if (program == IntPtr.Zero)
            return ToError(in error);

        NativeMethods.CustomProgramFree(program);
        return null;
    }

    /// <summary>Verify and install a compiled bytecode blob on a custom device slot. Returns null on success.</summary>
    public unsafe CustomProgramError? SetProgram(
        int trackId, int deviceIndex, ReadOnlySpan<byte> bytecode, bool checkpoint = false, int chain = 0)
    {
        if (bytecode.IsEmpty)
            return new CustomProgramError(-1, -1, "empty program");

        EngineHandle handle = _engine.Handle;
        IntPtr program;
        NativeCustomError error;
        fixed (byte* ptr = bytecode)
            program = NativeMethods.CustomProgramLoad(handle, ptr, bytecode.Length, out error);

        if (program == IntPtr.Zero)
            return ToError(in error);

        EngineResult result = NativeMethods.CustomSet(handle, trackId, chain, deviceIndex, program, checkpoint ? 1 : 0);
        return result == EngineResult.Ok ? null : new CustomProgramError((int)result, -1, "device rejected program");
    }

    /// <summary>Load audio into a Custom instrument's sample slot (0–7); empty audio clears it.
    /// <paramref name="interleaved"/> holds <paramref name="channels"/> (1 or 2) values a frame;
    /// <paramref name="fingerprint"/> (64 hex digits, or empty) names it in the device's state.</summary>
    public unsafe bool SetSample(int trackId, int deviceIndex, int slot, ReadOnlySpan<float> interleaved, int channels,
        double sampleRate, string fingerprint = "", int chain = 0)
    {
        if (channels is < 1 or > 2) return false;
        int frames = interleaved.Length / channels;
        byte[]? digest = fingerprint.Length == 64 ? Convert.FromHexString(fingerprint) : null;
        EngineHandle handle = _engine.Handle;
        fixed (float* ptr = interleaved)
        fixed (byte* fp = digest)
            return NativeMethods.CustomBufferSet(handle, trackId, chain, deviceIndex, slot, ptr, frames, channels, sampleRate, fp)
                == EngineResult.Ok;
    }

    /// <summary>A sample slot's fingerprint as 64 hex digits (all zero: none): the audio the
    /// device's state names, or with <paramref name="loaded"/> the audio it holds now. Empty when
    /// the device is not a Custom instrument.</summary>
    public unsafe string GetSampleFingerprint(int trackId, int deviceIndex, int slot, bool loaded = false, int chain = 0)
    {
        byte* digest = stackalloc byte[32];
        if (NativeMethods.CustomBufferFingerprint(_engine.Handle, trackId, chain, deviceIndex, slot, loaded ? 1 : 0, digest) == 0)
            return "";
        return Convert.ToHexStringLower(new ReadOnlySpan<byte>(digest, 32));
    }

    /// <summary>Current runtime fault state reported by a custom device slot.</summary>
    public CustomFault GetFault(int trackId, int deviceIndex, int chain = 0)
    {
        int raw = NativeMethods.CustomFault(_engine.Handle, trackId, chain, deviceIndex, out double atBeat, out float overrunMs, out int codeOffset);
        var state = Enum.IsDefined(typeof(CustomFaultState), raw) ? (CustomFaultState)raw : CustomFaultState.NotCustom;
        return new CustomFault(state, atBeat, overrunMs, codeOffset);
    }

    /// <summary>Clear any latched runtime fault so the custom device may resume processing.</summary>
    public void ClearFault(int trackId, int deviceIndex, int chain = 0) =>
        NativeMethods.CustomClearFault(_engine.Handle, trackId, chain, deviceIndex);

    /// <summary>Set whether the custom device's loaded program is trusted to process audio.</summary>
    public void SetTrusted(int trackId, int deviceIndex, bool trusted, int chain = 0) =>
        NativeMethods.CustomSetTrusted(_engine.Handle, trackId, chain, deviceIndex, trusted ? 1 : 0);

    /// <summary>Read recent samples published to a custom device tap buffer.</summary>
    public unsafe int ReadTap(int trackId, int deviceIndex, int tapId, Span<float> destination, int chain = 0)
    {
        if (destination.IsEmpty) return 0;
        EngineHandle handle = _engine.Handle;
        fixed (float* ptr = destination)
            return NativeMethods.CustomTapRead(handle, trackId, chain, deviceIndex, tapId, ptr, destination.Length);
    }

    /// <summary>Last measured audio-thread CPU load fraction of a custom device, or -1 if unavailable.</summary>
    public float GetLoad(int trackId, int deviceIndex, int chain = 0) =>
        NativeMethods.CustomLoad(_engine.Handle, trackId, chain, deviceIndex);

    /// <summary>64-character hex SHA-256 fingerprint of the slot's desired or running program.</summary>
    public unsafe string GetFingerprint(int trackId, int deviceIndex, bool running = false, int chain = 0)
    {
        byte* digest = stackalloc byte[32];
        if (NativeMethods.CustomFingerprint(_engine.Handle, trackId, chain, deviceIndex, running ? 1 : 0, digest) == 0)
            return "";
        return Convert.ToHexStringLower(new ReadOnlySpan<byte>(digest, 32));
    }

    /// <summary>Formatted/scaled live value of parameter slot <paramref name="slot"/> on a custom device.</summary>
    public double GetParamDisplay(int trackId, int deviceIndex, int slot, int chain = 0) =>
        NativeMethods.CustomParamDisplay(_engine.Handle, trackId, chain, deviceIndex, slot, out double value) != 0 ? value : 0;

    /// <summary>Run the native custom-device VM and verifier self-tests.</summary>
    public static unsafe (int Failures, string Report) SelfTest()
    {
        var buffer = new byte[16384];
        int failures;
        fixed (byte* ptr = buffer)
            failures = NativeMethods.CustomSelfTest(ptr, buffer.Length);
        int length = Array.IndexOf(buffer, (byte)0);
        if (length < 0) length = buffer.Length;
        return (failures, Encoding.UTF8.GetString(buffer, 0, length));
    }

    /// <summary>Display label ("Track · Device") for a custom audio effect on a track or inside a rack chain.</summary>
    public string GetDeviceDisplayName(int trackId, int deviceIndex, int chain = 0)
    {
        EngineHandle handle = _engine.Handle;
        string trackName = NativeText.ReadUtf8((buffer, capacity) => NativeMethods.TrackGetName(handle, trackId, buffer, capacity));
        string deviceName = chain == 0 && deviceIndex < 0 ? "Custom instrument"
            : chain == 0
            ? NativeText.PtrToUtf8(NativeMethods.DeviceName(handle, trackId, deviceIndex)) ?? ""
            : NativeText.PtrToUtf8(NativeMethods.RackDevChainDeviceName(handle, trackId, chain - 2, deviceIndex >> 16, deviceIndex & 0xffff)) ?? "";
        return string.IsNullOrEmpty(trackName) ? deviceName : $"{trackName} · {deviceName}";
    }

    /// <summary>Enumerate every custom device: a track's instrument (chain 0, device −1), its audio
    /// effects (chain 0), its MIDI effects (chain 1) and the audio effects in its racks.</summary>
    public IReadOnlyList<(int TrackId, int DeviceIndex, int Chain)> EnumerateDevices()
    {
        EngineHandle handle = _engine.Handle;
        var found = new List<(int TrackId, int DeviceIndex, int Chain)>();
        int count = NativeMethods.TrackCount(handle);
        for (int i = -1; i < count; i++)
        {
            int trackId;
            if (i < 0)
                trackId = NativeMethods.MasterTrackId(handle);
            else if (NativeMethods.GetTrackInfo(handle, i, out var info) != 0)
                trackId = info.Id;
            else
                continue;

            if (NativeMethods.TrackInstrumentKind(handle, trackId) == InstrumentCustomKind) found.Add((trackId, -1, 0));
            CollectRack(handle, trackId, -1, found);
            int deviceCount = NativeMethods.TrackDeviceCount(handle, trackId);
            for (int d = 0; d < deviceCount; d++)
            {
                int kind = NativeMethods.TrackDeviceBuiltinKind(handle, trackId, d);
                if (kind == AudioEffectCustomKind) found.Add((trackId, d, 0));
                if (kind == AudioEffectRackKind) CollectRack(handle, trackId, d, found);
            }
            int midiCount = NativeMethods.TrackMidiEffectCount(handle, trackId);
            for (int d = 0; d < midiCount; d++)
                if (NativeMethods.MidiEffectKind(handle, trackId, d) == MidiEffectCustomKind) found.Add((trackId, d, 1));
        }
        return found;
    }

    private static void CollectRack(EngineHandle handle, int trackId, int rack, List<(int TrackId, int DeviceIndex, int Chain)> found)
    {
        int chains = NativeMethods.RackDevChainCount(handle, trackId, rack);
        for (int c = 0; c < chains; c++)
        {
            if (rack == -1 && NativeMethods.RackDevChainInstrumentKind(handle, trackId, rack, c) == DrumRackInstrumentKind)
                CollectRack(handle, trackId, InstrumentRack.NestedRackAddress(c), found);
            int count = NativeMethods.RackDevChainDeviceCount(handle, trackId, rack, c);
            for (int d = 0; d < count; d++)
            {
                if (NativeMethods.RackDevChainDeviceBuiltinKind(handle, trackId, rack, c, d) == AudioEffectCustomKind)
                    found.Add((trackId, (c << 16) | d, rack + 2));
            }
        }
    }

    private static unsafe CustomProgramError ToError(in NativeCustomError error)
    {
        fixed (byte* message = error.Message)
            return new CustomProgramError(error.Code, error.CodeOffset, NativeText.ReadFixedUtf8(message, 256));
    }
}

/// <summary>Verifier or load failure details returned when installing a custom device program.</summary>
public sealed record CustomProgramError(int Code, int CodeOffset, string Message);

/// <summary>Execution state reported for a custom audio device slot.</summary>
public enum CustomFaultState
{
    Running = 0,
    NonFinite = 1,
    Dropout = 2,
    Untrusted = 3,
    NoProgram = 4,
    Overrun = 5,
    NotCustom = -1,
}

/// <summary>Fault telemetry snapshot for a custom audio device slot.</summary>
public readonly record struct CustomFault(CustomFaultState State, double AtBeat, float OverrunMs, int CodeOffset)
{
    /// <summary>True when execution halted due to a runtime error or CPU overrun.</summary>
    public bool Stopped => State is CustomFaultState.NonFinite or CustomFaultState.Dropout or CustomFaultState.Overrun;
}
