// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.CompilerServices;
using Nota.Engine.Interop;

namespace Nota.Infrastructure;

internal static partial class LegacyWireConversions
{
    internal static int RackDevChainGrainInfo(
        EngineHandle engine,
        int trackId,
        int deviceIndex,
        int chain,
        out NotaSamplerInfo info)
    {
        var result = EngineNativeMethods.RackDevChainGrainInfo(engine, trackId, deviceIndex, chain, out var nativeInfo);
        info = Unsafe.BitCast<NativeSamplerInfo, NotaSamplerInfo>(nativeInfo);
        return result;
    }
}
