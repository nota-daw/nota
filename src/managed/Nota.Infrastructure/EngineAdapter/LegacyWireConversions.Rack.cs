// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.CompilerServices;
using Nota.Engine.Interop;

namespace Nota.Infrastructure;

internal static partial class LegacyWireConversions
{
    internal static int RackChainSamplerInfo(EngineHandle engine, int trackId, int chain, out NotaSamplerInfo info)
    {
        var result = EngineNativeMethods.RackChainSamplerInfo(engine, trackId, chain, out var nativeInfo);
        info = Unsafe.BitCast<NativeSamplerInfo, NotaSamplerInfo>(nativeInfo);
        return result;
    }

    internal static int RackDevChainSamplerInfo(
        EngineHandle engine,
        int trackId,
        int deviceIndex,
        int chain,
        out NotaSamplerInfo info)
    {
        var result = EngineNativeMethods.RackDevChainSamplerInfo(engine, trackId, deviceIndex, chain, out var nativeInfo);
        info = Unsafe.BitCast<NativeSamplerInfo, NotaSamplerInfo>(nativeInfo);
        return result;
    }

    internal static int RackDevChainMosaicStatus(
        EngineHandle engine,
        int trackId,
        int deviceIndex,
        int chain,
        out NotaMosaicStatus status)
    {
        var result = EngineNativeMethods.RackDevChainMosaicStatus(engine, trackId, deviceIndex, chain, out var nativeStatus);
        status = Unsafe.BitCast<NativeMosaicStatus, NotaMosaicStatus>(nativeStatus);
        return result;
    }
}
