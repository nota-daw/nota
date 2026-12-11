// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    // --- audio device settings (M7-1) ---

    /// <summary>Stages the output device (UID; "" = system default). Call <see cref="ApplyAudio"/> to apply.</summary>
    public void SetAudioOutputDevice(string uid)
        => InvokeEngine(() => _engine.Audio.SetOutputDevice(uid));

    /// <summary>Stages the input device (UID; "" = system default). Call <see cref="ApplyAudio"/> to apply.</summary>
    public void SetAudioInputDevice(string uid)
        => InvokeEngine(() => _engine.Audio.SetInputDevice(uid));

    /// <summary>Stages the sample rate (0 = device default). Call <see cref="ApplyAudio"/> to apply.</summary>
    public void SetAudioSampleRate(double sampleRate)
        => InvokeEngine(() => _engine.Audio.SetSampleRate(sampleRate));

    /// <summary>Stages the buffer size in frames (0 = device default). Call <see cref="ApplyAudio"/> to apply.</summary>
    public void SetAudioBufferFrames(int frames)
        => InvokeEngine(() => _engine.Audio.SetBufferFrames(frames));

    /// <summary>Stages WASAPI exclusive mode (Windows only; ignored on other platforms).
    /// Call <see cref="ApplyAudio"/> to apply. When enabled, Nota opens the output
    /// device exclusively — other apps can't play through it, and the device's
    /// native sample rate / buffer size override any requested values.</summary>
    public void SetAudioWasapiExclusive(bool on)
        => InvokeEngine(() => _engine.Audio.SetWasapiExclusive(on));

    /// <summary>Currently staged audio config (output UID, input UID, sample rate, buffer frames,
    /// WASAPI exclusive flag).</summary>
    public (string OutputUid, string InputUid, double SampleRate, int BufferFrames, bool WasapiExclusive) GetAudioConfig()
    {
        ThrowIfDisposed();
        var config = _engine.Audio.GetConfiguration();
        return (config.OutputUid, config.InputUid, config.SampleRate, config.BufferFrames, config.WasapiExclusive);
    }

    /// <summary>The uid of the input device the staged config opens: the chosen one when it is
    /// connected, else the system default ("" when there is none) — specs/086.</summary>
    public string EffectiveInputUid()
    {
        ThrowIfDisposed();
        return _engine.Audio.EffectiveInputUid;
    }

    /// <summary>The uid of the output device the staged config opens (specs/089).</summary>
    public string EffectiveOutputUid()
    {
        ThrowIfDisposed();
        return _engine.Audio.EffectiveOutputUid;
    }

    /// <summary>Persists the staged config and restarts the backend. Throws on device failure.</summary>
    public void ApplyAudio()
        => InvokeEngine(() => _engine.Audio.ApplySettings());

    /// <summary>Negotiated sample rate after the backend started (0 if not running).</summary>
    public double NegotiatedSampleRate
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.NegotiatedSampleRate;
        }
    }

    /// <summary>Negotiated buffer size in frames after the backend started (0 if unknown).</summary>
    public int NegotiatedBufferFrames
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.NegotiatedBufferFrames;
        }
    }

    /// <summary>True if the last <see cref="ApplyAudio"/> requested WASAPI exclusive mode
    /// but the device refused it and the backend fell back to shared mode. Always false
    /// on platforms without exclusive mode. Read after ApplyAudio() to warn the user.</summary>
    public bool AudioExclusiveFallback
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.ExclusiveFallback;
        }
    }

    /// <summary>True when no output device opened and the engine runs on a silent stand-in
    /// device: everything works, nothing is heard until a device opens (Settings → Audio).</summary>
    public bool AudioSilentFallback
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.SilentFallback;
        }
    }

    // --- ASIO (Windows; specs/049) ---
    // Staged like the device settings above: ApplyAudio() persists and restarts. Off Windows
    // the setters change nothing and the lists are empty.

    /// <summary>The staged audio system (WASAPI or ASIO).</summary>
    public AudioSystem AudioSystem
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.Backend == AudioBackend.Asio ? AudioSystem.Asio : AudioSystem.Wasapi;
        }
    }

    /// <summary>The audio system actually running: WASAPI after a failed ASIO start fell back.</summary>
    public AudioSystem ActiveAudioSystem
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.ActiveBackend == AudioBackend.Asio ? AudioSystem.Asio : AudioSystem.Wasapi;
        }
    }

    /// <summary>True if this build can drive ASIO drivers (Windows).</summary>
    public bool AsioAvailable => AudioIo.IsAsioAvailable;

    /// <summary>Re-scans the installed ASIO drivers: Uid is the driver's CLSID, Name its
    /// display name (duplicates numbered).</summary>
    public IReadOnlyList<AudioDevice> AsioDrivers()
        => AudioIo.GetAsioDrivers().Select(static driver => new AudioDevice(driver.Uid, driver.Name)).ToArray();

    /// <summary>Stages the audio system. Call <see cref="ApplyAudio"/> to apply.</summary>
    public void SetAudioSystem(AudioSystem system)
        => InvokeEngine(() => _engine.Audio.SetBackend((AudioBackend)system));

    /// <summary>Stages the ASIO driver by id ("" = the first installed). Call <see cref="ApplyAudio"/>.</summary>
    public void SetAsioDriver(string id)
        => InvokeEngine(() => _engine.Audio.SetAsioDriver(id));

    /// <summary>The staged ASIO driver id ("" = none chosen).</summary>
    public string AsioDriver
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.AsioDriver;
        }
    }

    /// <summary>Channel names of the open ASIO driver (empty when ASIO isn't running).</summary>
    public IReadOnlyList<string> AsioChannels(bool input)
    {
        ThrowIfDisposed();
        return _engine.Audio.GetAsioChannels(input);
    }

    /// <summary>The staged first channel of the ASIO input or output pair.</summary>
    public int AsioPair(bool input)
    {
        ThrowIfDisposed();
        return _engine.Audio.GetAsioPair(input);
    }

    /// <summary>Stages the ASIO pair by its first channel. Call <see cref="ApplyAudio"/>.</summary>
    public void SetAsioPair(bool input, int firstChannel)
        => InvokeEngine(() => _engine.Audio.SetAsioPair(input, firstChannel));

    /// <summary>Opens the running ASIO driver's own settings panel; false if none runs.</summary>
    public bool OpenAsioControlPanel()
    {
        ThrowIfDisposed();
        return _engine.Audio.TryOpenAsioControlPanel();
    }

    /// <summary>True while the ASIO driver's own settings panel is open: hold applies back.</summary>
    public bool AsioPanelOpen
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.IsAsioControlPanelOpen;
        }
    }

    /// <summary>What the driver asked for since the last call (cleared on read).</summary>
    public AudioDeviceEvent PollDeviceEvent()
    {
        ThrowIfDisposed();
        return (AudioDeviceEvent)_engine.Audio.PollDeviceEvent();
    }

    /// <summary>Why the last ASIO start failed and WASAPI runs instead ("" if it didn't).</summary>
    public string AudioFallbackReason
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.FallbackReason;
        }
    }

    /// <summary>The running device's input latency in frames (0 = unknown).</summary>
    public int InputLatencyFrames
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.InputLatencyFrames;
        }
    }

    /// <summary>The running device's output latency in frames (0 = unknown).</summary>
    public int OutputLatencyFrames
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.OutputLatencyFrames;
        }
    }

    /// <summary>Device-free ASIO self-test on a fake driver (every platform).</summary>
    public static bool AsioSelfTest() => AudioIo.RunAsioSelfTest();

    // --- MIDI device settings (M7-2) ---

    /// <summary>Re-scans connected MIDI input sources.</summary>
    /// <summary>Whether the MIDI input with <paramref name="uid"/> is active in the staged config.</summary>
    public bool IsMidiInputEnabled(string uid)
    {
        ThrowIfDisposed();
        return _engine.Midi.IsInputEnabled(uid);
    }

    /// <summary>Stages whether the MIDI input is active. Call <see cref="ApplyMidi"/> to apply.</summary>
    public void SetMidiInputEnabled(string uid, bool enabled)
        => InvokeEngine(() => _engine.Midi.SetInputEnabled(uid, enabled));

    /// <summary>MPE input: channels per MPE zones, and the member channels' bend range in
    /// semitones (staged; <see cref="ApplyMidi"/> persists and reconnects).</summary>
    public (bool Enabled, int BendRange) GetMpe()
    {
        ThrowIfDisposed();
        return _engine.Midi.GetMpe();
    }
    /// <summary>The MPE decoder's self-test: 0 = pass, else the first failed check.</summary>
    public static int MpeSelfTest() => MidiIo.RunMpeSelfTest();
    public void SetMpe(bool enabled, int bendRange)
        => InvokeEngine(() => _engine.Midi.SetMpe(enabled, bendRange));

    /// <summary>Persists the staged MIDI selection and reconnects the MIDI port.</summary>
    public void ApplyMidi()
        => InvokeEngine(() => _engine.Midi.ApplySettings());

    /// <summary>MIDI-learn: drains incoming CC/note-on events into <paramref name="quadBuffer"/>
    /// (4 int32 per event: kind, channel, number, value) and returns the event count.
    /// The buffer is caller-owned and reused each tick to avoid per-frame allocation.</summary>
    public int PollMidiControlEvents(int[] quadBuffer)
    {
        ThrowIfDisposed();
        return _engine.Midi.ReadControlEvents(quadBuffer);
    }

    // --- control surfaces (specs/051) ---

    public uint MidiPortsGeneration => MidiIo.PortsGeneration;

    public IReadOnlyList<MidiPortInfo> MidiPorts()
    {
        ThrowIfDisposed();
        return _engine.Midi.GetPorts().Select(static port =>
            new MidiPortInfo(port.Uid, port.Name, port.Source, port.OutputUid, port.OverLimit)).ToArray();
    }

    public IReadOnlyList<MidiOutputInfo> MidiOutputs()
    {
        ThrowIfDisposed();
        return _engine.Midi.GetOutputs().Select(static port => new MidiOutputInfo(port.Uid, port.Name)).ToArray();
    }

    /// <summary>The source-index assignment self-test (#1011): 0 = pass.</summary>
    public static int MidiIndexSelfTest(int simulatedPorts) => MidiIo.RunIndexSelfTest(simulatedPorts);

    public bool MidiTestPortRemove(string name)
    {
        ThrowIfDisposed();
        return _engine.Midi.RemoveTestPort(name);
    }

    public IReadOnlyList<MidiSentMessage> MidiTestOutputRead(string name)
    {
        ThrowIfDisposed();
        return _engine.Midi.ReadTestOutput(name).Select(static message =>
            new MidiSentMessage(message.Bytes, message.DueNanoseconds)).ToArray();
    }

    public bool SetMidiClaims(ReadOnlySpan<MidiClaim> claims)
    {
        ThrowIfDisposed();
        Span<MidiMessageClaim> mapped = claims.Length <= 64
            ? stackalloc MidiMessageClaim[claims.Length]
            : new MidiMessageClaim[claims.Length];
        for (int i = 0; i < claims.Length; i++)
        {
            MidiClaim claim = claims[i];
            mapped[i] = new MidiMessageClaim(claim.Source, claim.WholePort != 0, claim.Status, claim.Channel, claim.Data1);
        }
        return _engine.Midi.TrySetClaims(mapped);
    }

    public void SetMidiLearnListening(bool listening)
    {
        ThrowIfDisposed();
        _engine.Midi.SetLearnListening(listening);
    }

    public int PollMidiSurfaceEvents(int[] quintBuffer)
    {
        ThrowIfDisposed();
        return _engine.Midi.ReadSurfaceEvents(quintBuffer);
    }

    public uint MidiSurfaceDropped
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Midi.DroppedSurfaceEvents;
        }
    }

    public int PollMidiSysex(out int source, byte[] buffer)
    {
        ThrowIfDisposed();
        return _engine.Midi.ReadSysex(out source, buffer);
    }

    public bool MidiSend(string outputUid, ReadOnlySpan<byte> bytes)
    {
        ThrowIfDisposed();
        return _engine.Midi.TrySend(outputUid, bytes);
    }

    /// <summary>The control-surface layer's self-test (claims, SysEx, loopback): 0 = pass.</summary>
    public static int MidiSurfaceSelfTest() => MidiIo.RunSurfaceSelfTest();

    public int MidiTestPortAdd(string name)
    {
        ThrowIfDisposed();
        return _engine.Midi.AddTestPort(name);
    }

    public bool MidiTestInject(int source, ReadOnlySpan<byte> bytes)
    {
        ThrowIfDisposed();
        return _engine.Midi.TryInjectTestMessage(source, bytes);
    }

    public int MidiTestTakeSent(int source, byte[] buffer)
    {
        ThrowIfDisposed();
        return _engine.Midi.ReadTestMessages(source, buffer);
    }
}
