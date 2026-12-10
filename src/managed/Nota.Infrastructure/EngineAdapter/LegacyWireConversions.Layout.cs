// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

// The application port still exchanges these legacy values. Its adapter keeps their
// current layouts and pins the same arrays for bulk operations until callers migrate.
internal static partial class LegacyWireConversions
{
    private static Span<TWire> AsWireSpan<TValue, TWire>(Span<TValue> values)
        where TValue : unmanaged
        where TWire : unmanaged
    {
        if (Unsafe.SizeOf<TValue>() != Unsafe.SizeOf<TWire>())
            throw new InvalidOperationException($"{typeof(TValue).Name} no longer matches {typeof(TWire).Name}.");
        return MemoryMarshal.Cast<TValue, TWire>(values);
    }
}
