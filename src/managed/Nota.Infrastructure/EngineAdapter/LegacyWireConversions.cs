// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.CompilerServices;
using Nota.Engine.Interop;

namespace Nota.Infrastructure;

internal static partial class LegacyWireConversions
{
    internal static EngineResult StreamingStats(EngineHandle engine, out NotaStreamingStats stats)
    {
        var result = EngineNativeMethods.StreamingStats(engine, out var nativeStats);
        stats = Unsafe.BitCast<NativeStreamingStats, NotaStreamingStats>(nativeStats);
        return result;
    }

    internal static EngineResult HybridStats(EngineHandle engine, out NotaHybridBufferStats stats)
    {
        var result = EngineNativeMethods.HybridStats(engine, out var nativeStats);
        stats = Unsafe.BitCast<NativeHybridBufferStats, NotaHybridBufferStats>(nativeStats);
        return result;
    }
}
