// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class MidiIo
{
    public static int RunMpeSelfTest() => NativeMethods.MpeSelfTest();
    public static int RunIndexSelfTest(int simulatedPorts) => NativeMethods.MidiIndexSelfTest(simulatedPorts);
    public static int RunSurfaceSelfTest() => NativeMethods.MidiSurfaceSelfTest();

    public void PushTestMessage(int source, int status, int channel, int data1, int data2) =>
        NativeMethods.EnginePushMidiForTest(_engine.Handle, source, status, channel, data1, data2);

    public int AddTestPort(string name) => NativeMethods.MidiTestPortAdd(_engine.Handle, name ?? "");
    public bool RemoveTestPort(string name) => NativeMethods.MidiTestPortRemove(_engine.Handle, name ?? "") == EngineResult.Ok;

    public unsafe bool TryInjectTestMessage(int source, ReadOnlySpan<byte> bytes)
    {
        EngineHandle handle = _engine.Handle;
        if (bytes.IsEmpty)
            return false;
        fixed (byte* pointer = bytes)
            return NativeMethods.MidiTestInject(handle, source, pointer, bytes.Length) == EngineResult.Ok;
    }

    public int ReadTestMessages(int source, byte[]? buffer)
    {
        EngineHandle handle = _engine.Handle;
        return buffer is null ? 0 : NativeMethods.MidiTestTakeSent(handle, source, buffer, buffer.Length);
    }

    public IReadOnlyList<MidiOutputMessage> ReadTestOutput(string name)
    {
        EngineHandle handle = _engine.Handle;
        var messages = new List<MidiOutputMessage>();
        var bytes = new byte[8192];
        var due = new ulong[512];
        var lengths = new int[512];
        while (true)
        {
            int count = NativeMethods.MidiTestOutputRead(handle, name ?? "", bytes, bytes.Length, due, lengths, lengths.Length);
            int offset = 0;
            for (int i = 0; i < count; i++)
            {
                messages.Add(new MidiOutputMessage(bytes.AsSpan(offset, lengths[i]).ToArray(), due[i]));
                offset += lengths[i];
            }
            if (count < lengths.Length)
                return messages;
        }
    }
}

public readonly record struct MidiOutputMessage(byte[] Bytes, ulong DueNanoseconds);
