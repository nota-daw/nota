// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Thin managed wrapper over the single native SF2 parser (Sf2Reader.cpp / Sf2Inspect.cpp).

using System.Buffers;
using System.Text;
using Nota.Engine.Interop;

namespace Nota.Engine;

public static class Sf2Native
{
    private const int InitialBufBytes = 16 * 1024;

    public static unsafe string Inspect(string path) =>
        ReadUtf8((ptr, cap) => NativeMethods.Sf2Inspect(path, ptr, cap));

    public static unsafe string Inspect(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return ReadUtf8((ptr, cap) => NativeMethods.Sf2InspectBytes(null, 0, ptr, cap));
        fixed (byte* src = bytes)
        {
            byte* p = src;
            int n = bytes.Length;
            return ReadUtf8((ptr, cap) => NativeMethods.Sf2InspectBytes(p, n, ptr, cap));
        }
    }

    public static unsafe string ImportPreset(string path, int bank = -1, int program = -1, int presetIndex = -1) =>
        ReadUtf8((ptr, cap) => NativeMethods.Sf2ImportPreset(path, bank, program, presetIndex, ptr, cap));

    private unsafe delegate int FillFn(byte* ptr, int cap);

    private static unsafe string ReadUtf8(FillFn fill)
    {
        byte[] buf = ArrayPool<byte>.Shared.Rent(InitialBufBytes);
        try
        {
            int needed;
            fixed (byte* p = buf) needed = fill(p, buf.Length);
            if (needed <= 0) return "";
            if (needed < buf.Length) return Encoding.UTF8.GetString(buf, 0, needed);

            ArrayPool<byte>.Shared.Return(buf);
            buf = ArrayPool<byte>.Shared.Rent(needed + 1);
            fixed (byte* p = buf) needed = fill(p, buf.Length);
            return needed <= 0 ? "" : Encoding.UTF8.GetString(buf, 0, Math.Min(needed, buf.Length - 1));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buf);
        }
    }
}
