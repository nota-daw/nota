// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class MidiIo
{
    public bool IsInputEnabled(string? uid) => NativeMethods.MidiInputEnabled(_engine.Handle, uid ?? "") != 0;

    public void SetInputEnabled(string? uid, bool enabled) => EngineException.Check(
        NativeMethods.MidiSetInputEnabled(_engine.Handle, uid ?? "", enabled ? 1 : 0), nameof(SetInputEnabled));

    public (bool Enabled, int BendRange) GetMpe()
    {
        EngineHandle handle = _engine.Handle;
        return (NativeMethods.MidiMpeEnabled(handle) != 0, NativeMethods.MidiMpeBendRange(handle));
    }

    public void SetMpe(bool enabled, int bendRange) => EngineException.Check(
        NativeMethods.MidiSetMpe(_engine.Handle, enabled ? 1 : 0, Math.Clamp(bendRange, 1, 96)), nameof(SetMpe));

    /// <summary>Persist staged MIDI settings and reconnect MIDI inputs.</summary>
    public void ApplySettings() => EngineException.Check(NativeMethods.MidiApply(_engine.Handle), nameof(ApplySettings));

    public static uint PortsGeneration => NativeMethods.MidiPortsGeneration();

    public IReadOnlyList<MidiPort> GetPorts()
    {
        EngineHandle handle = _engine.Handle;
        var ports = new MidiPort[NativeMethods.MidiPortCount(handle)];
        for (int i = 0; i < ports.Length; i++)
        {
            ports[i] = new MidiPort(
                NativeText.PtrToUtf8(NativeMethods.MidiPortUid(handle, i)) ?? "",
                NativeText.PtrToUtf8(NativeMethods.MidiPortName(handle, i)) ?? "",
                NativeMethods.MidiPortSource(handle, i),
                NativeText.PtrToUtf8(NativeMethods.MidiPortOutputUid(handle, i)) ?? "",
                NativeMethods.MidiPortOverLimit(handle, i) != 0);
        }
        return ports;
    }

    public IReadOnlyList<ConnectedDevice> GetOutputs()
    {
        EngineHandle handle = _engine.Handle;
        var ports = new ConnectedDevice[NativeMethods.MidiOutputCount(handle)];
        for (int i = 0; i < ports.Length; i++)
        {
            string uid = NativeText.PtrToUtf8(NativeMethods.MidiOutputUid(handle, i)) ?? "";
            string name = NativeText.PtrToUtf8(NativeMethods.MidiOutputName(handle, i)) ?? "";
            ports[i] = new ConnectedDevice(uid, name);
        }
        return ports;
    }

    /// <summary>Drain incoming CC and note-on events. Each event occupies four integers in order: kind, channel, number, value.</summary>
    /// <returns>The number of events written.</returns>
    public int ReadControlEvents(int[]? buffer)
    {
        EngineHandle handle = _engine.Handle;
        return buffer is { Length: >= 4 } ? NativeMethods.MidiPollControlEvents(handle, buffer, buffer.Length / 4) : 0;
    }

    public unsafe bool TrySetClaims(ReadOnlySpan<MidiMessageClaim> claims)
    {
        EngineHandle handle = _engine.Handle;
        Span<NativeMidiClaim> native = claims.Length <= 64
            ? stackalloc NativeMidiClaim[claims.Length]
            : new NativeMidiClaim[claims.Length];
        for (int i = 0; i < claims.Length; i++)
        {
            MidiMessageClaim claim = claims[i];
            native[i] = new NativeMidiClaim
            {
                Source = claim.Source,
                WholePort = claim.WholePort ? 1 : 0,
                Status = claim.Status,
                Channel = claim.Channel,
                Data1 = claim.Data1,
            };
        }
        fixed (NativeMidiClaim* pointer = native)
            return NativeMethods.MidiSetClaims(handle, pointer, native.Length) == EngineResult.Ok;
    }

    public void SetLearnListening(bool listening) => NativeMethods.MidiSetLearnListening(_engine.Handle, listening ? 1 : 0);

    /// <summary>Drain control-surface messages. Each record occupies five integers in order: source, status, channel, data1, data2.</summary>
    /// <returns>The number of events written.</returns>
    public int ReadSurfaceEvents(int[]? buffer)
    {
        EngineHandle handle = _engine.Handle;
        return buffer is { Length: >= 5 } ? NativeMethods.MidiPollSurfaceEvents(handle, buffer, buffer.Length / 5) : 0;
    }

    public uint DroppedSurfaceEvents => NativeMethods.MidiSurfaceDropped(_engine.Handle);

    public int ReadSysex(out int source, byte[]? buffer)
    {
        EngineHandle handle = _engine.Handle;
        source = -1;
        return buffer is null ? 0 : NativeMethods.MidiPollSysex(handle, out source, buffer, buffer.Length);
    }

    public unsafe bool TrySend(string outputUid, ReadOnlySpan<byte> bytes)
    {
        EngineHandle handle = _engine.Handle;
        if (string.IsNullOrEmpty(outputUid) || bytes.IsEmpty)
            return false;
        fixed (byte* pointer = bytes)
            return NativeMethods.MidiSend(handle, outputUid, pointer, bytes.Length) == EngineResult.Ok;
    }
}

public readonly record struct MidiPort(string Uid, string Name, int Source, string OutputUid, bool OverLimit);
public readonly record struct MidiMessageClaim(int Source, bool WholePort, int Status, int Channel, int Data1);
