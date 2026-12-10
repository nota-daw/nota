// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using System.Text;

namespace Nota.Engine;

internal static class NativeText
{
    internal static string ReadUtf8(Func<byte[], int, int> fill)
    {
        var buffer = new byte[128];
        int length = fill(buffer, buffer.Length);
        if (length >= buffer.Length)
        {
            buffer = new byte[length + 1];
            length = fill(buffer, buffer.Length);
        }
        return length <= 0 ? "" : Encoding.UTF8.GetString(buffer, 0, Math.Min(length, buffer.Length));
    }

    internal static string? PtrToUtf8(IntPtr value) => Marshal.PtrToStringUTF8(value);

    internal static unsafe string ReadFixedUtf8(byte* bytes, int maxLength)
    {
        int length = 0;
        while (length < maxLength && bytes[length] != 0)
            length++;
        return Encoding.UTF8.GetString(bytes, length);
    }
}
