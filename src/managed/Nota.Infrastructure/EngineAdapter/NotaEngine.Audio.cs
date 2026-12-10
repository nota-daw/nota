// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    // --- audio device settings (M7-1) ---

    /// <summary>Re-scans connected audio devices and returns the playback-capable ones.</summary>
    public static IReadOnlyList<AudioDevice> AudioOutputDevices() => Nota.Engine.AudioIo.GetOutputDevices()
        .Select(static device => new AudioDevice(device.Uid, device.Name)).ToArray();

    /// <summary>Re-scans connected audio devices and returns the capture-capable ones.</summary>
    public static IReadOnlyList<AudioDevice> AudioInputDevices() => Nota.Engine.AudioIo.GetInputDevices()
        .Select(static device => new AudioDevice(device.Uid, device.Name)).ToArray();

    /// <summary>Stages the output device (UID; "" = system default). Call <see cref="ApplyAudio"/> to apply.</summary>
    public void SetAudioOutputDevice(string uid)
    { ThrowIfDisposed(); Check(EngineNativeMethods.AudioSetOutputDevice(_handle, uid ?? "")); }

    /// <summary>Stages the input device (UID; "" = system default). Call <see cref="ApplyAudio"/> to apply.</summary>
    public void SetAudioInputDevice(string uid)
    { ThrowIfDisposed(); Check(EngineNativeMethods.AudioSetInputDevice(_handle, uid ?? "")); }

    /// <summary>Stages the sample rate (0 = device default). Call <see cref="ApplyAudio"/> to apply.</summary>
    public void SetAudioSampleRate(double sampleRate)
    { ThrowIfDisposed(); Check(EngineNativeMethods.AudioSetSampleRate(_handle, sampleRate)); }

    /// <summary>Stages the buffer size in frames (0 = device default). Call <see cref="ApplyAudio"/> to apply.</summary>
    public void SetAudioBufferFrames(int frames)
    { ThrowIfDisposed(); Check(EngineNativeMethods.AudioSetBufferFrames(_handle, frames)); }

    /// <summary>Stages WASAPI exclusive mode (Windows only; ignored on other platforms).
    /// Call <see cref="ApplyAudio"/> to apply. When enabled, Nota opens the output
    /// device exclusively — other apps can't play through it, and the device's
    /// native sample rate / buffer size override any requested values.</summary>
    public void SetAudioWasapiExclusive(bool on)
    { ThrowIfDisposed(); Check(EngineNativeMethods.AudioSetWasapiExclusive(_handle, on ? 1 : 0)); }

    /// <summary>Currently staged audio config (output UID, input UID, sample rate, buffer frames,
    /// WASAPI exclusive flag).</summary>
    public (string OutputUid, string InputUid, double SampleRate, int BufferFrames, bool WasapiExclusive) GetAudioConfig()
    {
        ThrowIfDisposed();
        return (
            Marshal.PtrToStringUTF8(EngineNativeMethods.AudioOutputDevice(_handle)) ?? "",
            Marshal.PtrToStringUTF8(EngineNativeMethods.AudioInputDevice(_handle)) ?? "",
            EngineNativeMethods.AudioSampleRate(_handle),
            EngineNativeMethods.AudioBufferFrames(_handle),
            EngineNativeMethods.AudioWasapiExclusive(_handle) != 0);
    }

    /// <summary>The uid of the input device the staged config opens: the chosen one when it is
    /// connected, else the system default ("" when there is none) — specs/086.</summary>
    public string EffectiveInputUid()
    { ThrowIfDisposed(); return ReadNativeString((b, c) => EngineNativeMethods.AudioEffectiveInputUid(_handle, b, c)); }

    /// <summary>The uid of the output device the staged config opens (specs/089).</summary>
    public string EffectiveOutputUid()
    { ThrowIfDisposed(); return ReadNativeString((b, c) => EngineNativeMethods.AudioEffectiveOutputUid(_handle, b, c)); }

    /// <summary>Persists the staged config and restarts the backend. Throws on device failure.</summary>
    public void ApplyAudio()
    { ThrowIfDisposed(); Check(EngineNativeMethods.AudioApply(_handle)); }

    /// <summary>Negotiated sample rate after the backend started (0 if not running).</summary>
    public double NegotiatedSampleRate
    { get { ThrowIfDisposed(); return EngineNativeMethods.AudioNegotiatedSampleRate(_handle); } }

    /// <summary>Negotiated buffer size in frames after the backend started (0 if unknown).</summary>
    public int NegotiatedBufferFrames
    { get { ThrowIfDisposed(); return EngineNativeMethods.AudioNegotiatedBufferFrames(_handle); } }

    /// <summary>True if the last <see cref="ApplyAudio"/> requested WASAPI exclusive mode
    /// but the device refused it and the backend fell back to shared mode. Always false
    /// on platforms without exclusive mode. Read after ApplyAudio() to warn the user.</summary>
    public bool AudioExclusiveFallback
    { get { ThrowIfDisposed(); return EngineNativeMethods.AudioExclusiveFallback(_handle) != 0; } }

    /// <summary>True when no output device opened and the engine runs on a silent stand-in
    /// device: everything works, nothing is heard until a device opens (Settings → Audio).</summary>
    public bool AudioSilentFallback
    { get { ThrowIfDisposed(); return EngineNativeMethods.AudioSilentFallback(_handle) != 0; } }

    // --- ASIO (Windows; specs/049) ---
    // Staged like the device settings above: ApplyAudio() persists and restarts. Off Windows
    // the setters change nothing and the lists are empty.

    /// <summary>The staged audio system (WASAPI or ASIO).</summary>
    public AudioSystem AudioSystem
    { get { ThrowIfDisposed(); return EngineNativeMethods.AudioSystem(_handle) == 1 ? AudioSystem.Asio : AudioSystem.Wasapi; } }

    /// <summary>The audio system actually running: WASAPI after a failed ASIO start fell back.</summary>
    public AudioSystem ActiveAudioSystem
    { get { ThrowIfDisposed(); return EngineNativeMethods.AudioActiveSystem(_handle) == 1 ? AudioSystem.Asio : AudioSystem.Wasapi; } }

    /// <summary>True if this build can drive ASIO drivers (Windows).</summary>
    public bool AsioAvailable => EngineNativeMethods.AudioAsioAvailable() != 0;

    /// <summary>Re-scans the installed ASIO drivers: Uid is the driver's CLSID, Name its
    /// display name (duplicates numbered).</summary>
    public IReadOnlyList<AudioDevice> AsioDrivers()
    {
        EngineNativeMethods.AudioRefreshDevices();
        int n = EngineNativeMethods.AudioAsioDriverCount();
        var list = new List<AudioDevice>(n);
        for (int i = 0; i < n; i++)
            list.Add(new AudioDevice(
                Marshal.PtrToStringUTF8(EngineNativeMethods.AudioAsioDriverId(i)) ?? "",
                Marshal.PtrToStringUTF8(EngineNativeMethods.AudioAsioDriverName(i)) ?? ""));
        return list;
    }

    /// <summary>Stages the audio system. Call <see cref="ApplyAudio"/> to apply.</summary>
    public void SetAudioSystem(AudioSystem system)
    { ThrowIfDisposed(); Check(EngineNativeMethods.AudioSetSystem(_handle, (int)system)); }

    /// <summary>Stages the ASIO driver by id ("" = the first installed). Call <see cref="ApplyAudio"/>.</summary>
    public void SetAsioDriver(string id)
    { ThrowIfDisposed(); Check(EngineNativeMethods.AudioSetAsioDriver(_handle, id ?? "")); }

    /// <summary>The staged ASIO driver id ("" = none chosen).</summary>
    public string AsioDriver
    { get { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.AudioAsioDriver(_handle)) ?? ""; } }

    /// <summary>Channel names of the open ASIO driver (empty when ASIO isn't running).</summary>
    public IReadOnlyList<string> AsioChannels(bool input)
    {
        ThrowIfDisposed();
        int flag = input ? 1 : 0;
        int n = EngineNativeMethods.AudioAsioChannelCount(_handle, flag);
        var list = new List<string>(n);
        for (int i = 0; i < n; i++)
            list.Add(Marshal.PtrToStringUTF8(EngineNativeMethods.AudioAsioChannelName(_handle, flag, i)) ?? $"{i + 1}");
        return list;
    }

    /// <summary>The staged first channel of the ASIO input or output pair.</summary>
    public int AsioPair(bool input)
    { ThrowIfDisposed(); return EngineNativeMethods.AudioAsioPair(_handle, input ? 1 : 0); }

    /// <summary>Stages the ASIO pair by its first channel. Call <see cref="ApplyAudio"/>.</summary>
    public void SetAsioPair(bool input, int firstChannel)
    { ThrowIfDisposed(); Check(EngineNativeMethods.AudioSetAsioPair(_handle, input ? 1 : 0, Math.Max(0, firstChannel))); }

    /// <summary>Opens the running ASIO driver's own settings panel; false if none runs.</summary>
    public bool OpenAsioControlPanel()
    { ThrowIfDisposed(); return EngineNativeMethods.AudioAsioOpenControlPanel(_handle) == EngineResult.Ok; }

    /// <summary>True while the ASIO driver's own settings panel is open: hold applies back.</summary>
    public bool AsioPanelOpen
    { get { ThrowIfDisposed(); return EngineNativeMethods.AudioAsioPanelOpen(_handle) != 0; } }

    /// <summary>What the driver asked for since the last call (cleared on read).</summary>
    public AudioDeviceEvent PollDeviceEvent()
    { ThrowIfDisposed(); return (AudioDeviceEvent)EngineNativeMethods.AudioPollDeviceEvent(_handle); }

    /// <summary>Why the last ASIO start failed and WASAPI runs instead ("" if it didn't).</summary>
    public string AudioFallbackReason
    { get { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.AudioFallbackReason(_handle)) ?? ""; } }

    /// <summary>The running device's input latency in frames (0 = unknown).</summary>
    public int InputLatencyFrames
    { get { ThrowIfDisposed(); return EngineNativeMethods.AudioInputLatencyFrames(_handle); } }

    /// <summary>The running device's output latency in frames (0 = unknown).</summary>
    public int OutputLatencyFrames
    { get { ThrowIfDisposed(); return EngineNativeMethods.AudioOutputLatencyFrames(_handle); } }

    /// <summary>Device-free ASIO self-test on a fake driver (every platform).</summary>
    public static bool AsioSelfTest() => EngineNativeMethods.AsioSelfTest() == 1;

    // --- MIDI device settings (M7-2) ---

    /// <summary>Re-scans connected MIDI input sources.</summary>
    public static IReadOnlyList<MidiDevice> MidiInputDevices() => Nota.Engine.MidiIo.GetInputDevices()
        .Select(static device => new MidiDevice(device.Uid, device.Name)).ToArray();

    /// <summary>Whether the MIDI input with <paramref name="uid"/> is active in the staged config.</summary>
    public bool IsMidiInputEnabled(string uid)
    { ThrowIfDisposed(); return EngineNativeMethods.MidiInputEnabled(_handle, uid ?? "") != 0; }

    /// <summary>Stages whether the MIDI input is active. Call <see cref="ApplyMidi"/> to apply.</summary>
    public void SetMidiInputEnabled(string uid, bool enabled)
    { ThrowIfDisposed(); Check(EngineNativeMethods.MidiSetInputEnabled(_handle, uid ?? "", enabled ? 1 : 0)); }

    /// <summary>MPE input: channels per MPE zones, and the member channels' bend range in
    /// semitones (staged; <see cref="ApplyMidi"/> persists and reconnects).</summary>
    public (bool Enabled, int BendRange) GetMpe()
    { ThrowIfDisposed(); return (EngineNativeMethods.MidiMpeEnabled(_handle) != 0, EngineNativeMethods.MidiMpeBendRange(_handle)); }
    /// <summary>The MPE decoder's self-test: 0 = pass, else the first failed check.</summary>
    public static int MpeSelfTest() => EngineNativeMethods.MpeSelfTest();
    public void SetMpe(bool enabled, int bendRange)
    { ThrowIfDisposed(); Check(EngineNativeMethods.MidiSetMpe(_handle, enabled ? 1 : 0, Math.Clamp(bendRange, 1, 96))); }

    /// <summary>Persists the staged MIDI selection and reconnects the MIDI port.</summary>
    public void ApplyMidi()
    { ThrowIfDisposed(); Check(EngineNativeMethods.MidiApply(_handle)); }

    /// <summary>MIDI-learn: drains incoming CC/note-on events into <paramref name="quadBuffer"/>
    /// (4 int32 per event: kind, channel, number, value) and returns the event count.
    /// The buffer is caller-owned and reused each tick to avoid per-frame allocation.</summary>
    public int PollMidiControlEvents(int[] quadBuffer)
    {
        ThrowIfDisposed();
        if (quadBuffer is null || quadBuffer.Length < 4) return 0;
        return EngineNativeMethods.MidiPollControlEvents(_handle, quadBuffer, quadBuffer.Length / 4);
    }

    // --- control surfaces (specs/051) ---

    public uint MidiPortsGeneration => EngineNativeMethods.MidiPortsGeneration();

    public IReadOnlyList<MidiPortInfo> MidiPorts()
    {
        ThrowIfDisposed();
        int n = EngineNativeMethods.MidiPortCount(_handle);
        var list = new List<MidiPortInfo>(n);
        for (int i = 0; i < n; i++)
            list.Add(new MidiPortInfo(
                Marshal.PtrToStringUTF8(EngineNativeMethods.MidiPortUid(_handle, i)) ?? "",
                Marshal.PtrToStringUTF8(EngineNativeMethods.MidiPortName(_handle, i)) ?? "",
                EngineNativeMethods.MidiPortSource(_handle, i),
                Marshal.PtrToStringUTF8(EngineNativeMethods.MidiPortOutputUid(_handle, i)) ?? "",
                EngineNativeMethods.MidiPortOverLimit(_handle, i) != 0));
        return list;
    }

    public IReadOnlyList<MidiOutputInfo> MidiOutputs()
    {
        ThrowIfDisposed();
        int n = EngineNativeMethods.MidiOutputCount(_handle);
        var list = new List<MidiOutputInfo>(n);
        for (int i = 0; i < n; i++)
            list.Add(new MidiOutputInfo(
                Marshal.PtrToStringUTF8(EngineNativeMethods.MidiOutputUid(_handle, i)) ?? "",
                Marshal.PtrToStringUTF8(EngineNativeMethods.MidiOutputName(_handle, i)) ?? ""));
        return list;
    }

    /// <summary>The source-index assignment self-test (#1011): 0 = pass.</summary>
    public static int MidiIndexSelfTest(int simulatedPorts) => EngineNativeMethods.MidiIndexSelfTest(simulatedPorts);

    public bool MidiTestPortRemove(string name)
    { ThrowIfDisposed(); return EngineNativeMethods.MidiTestPortRemove(_handle, name ?? "") == EngineResult.Ok; }

    public IReadOnlyList<MidiSentMessage> MidiTestOutputRead(string name)
    {
        ThrowIfDisposed();
        var all = new List<MidiSentMessage>();
        var bytes = new byte[8192];
        var due = new ulong[512];
        var lens = new int[512];
        while (true)
        {
            int n = EngineNativeMethods.MidiTestOutputRead(_handle, name ?? "", bytes, bytes.Length, due, lens, lens.Length);
            int at = 0;
            for (int i = 0; i < n; i++)
            {
                all.Add(new MidiSentMessage(bytes.AsSpan(at, lens[i]).ToArray(), due[i]));
                at += lens[i];
            }
            if (n < lens.Length) return all;
        }
    }

    public unsafe bool SetMidiClaims(ReadOnlySpan<MidiClaim> claims)
    {
        ThrowIfDisposed();
        fixed (MidiClaim* p = claims)
            return LegacyWireConversions.MidiSetClaims(_handle, p, claims.Length) == EngineResult.Ok;
    }

    public void SetMidiLearnListening(bool listening)
    { ThrowIfDisposed(); EngineNativeMethods.MidiSetLearnListening(_handle, listening ? 1 : 0); }

    public int PollMidiSurfaceEvents(int[] quintBuffer)
    {
        ThrowIfDisposed();
        if (quintBuffer is null || quintBuffer.Length < 5) return 0;
        return EngineNativeMethods.MidiPollSurfaceEvents(_handle, quintBuffer, quintBuffer.Length / 5);
    }

    public uint MidiSurfaceDropped
    { get { ThrowIfDisposed(); return EngineNativeMethods.MidiSurfaceDropped(_handle); } }

    public int PollMidiSysex(out int source, byte[] buffer)
    {
        ThrowIfDisposed();
        source = -1;
        if (buffer is null) return 0;
        return EngineNativeMethods.MidiPollSysex(_handle, out source, buffer, buffer.Length);
    }

    public unsafe bool MidiSend(string outputUid, ReadOnlySpan<byte> bytes)
    {
        ThrowIfDisposed();
        if (string.IsNullOrEmpty(outputUid) || bytes.IsEmpty) return false;
        fixed (byte* p = bytes)
            return EngineNativeMethods.MidiSend(_handle, outputUid, p, bytes.Length) == EngineResult.Ok;
    }

    /// <summary>The control-surface layer's self-test (claims, SysEx, loopback): 0 = pass.</summary>
    public static int MidiSurfaceSelfTest() => EngineNativeMethods.MidiSurfaceSelfTest();

    public int MidiTestPortAdd(string name)
    { ThrowIfDisposed(); return EngineNativeMethods.MidiTestPortAdd(_handle, name ?? ""); }

    public unsafe bool MidiTestInject(int source, ReadOnlySpan<byte> bytes)
    {
        ThrowIfDisposed();
        if (bytes.IsEmpty) return false;
        fixed (byte* p = bytes)
            return EngineNativeMethods.MidiTestInject(_handle, source, p, bytes.Length) == EngineResult.Ok;
    }

    public int MidiTestTakeSent(int source, byte[] buffer)
    {
        ThrowIfDisposed();
        return buffer is null ? 0 : EngineNativeMethods.MidiTestTakeSent(_handle, source, buffer, buffer.Length);
    }
}
