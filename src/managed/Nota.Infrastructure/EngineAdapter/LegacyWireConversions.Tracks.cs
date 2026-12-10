// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.CompilerServices;
using Nota.Engine.Interop;

namespace Nota.Infrastructure;

internal static partial class LegacyWireConversions
{
    internal static int MosaicStatus(EngineHandle engine, int trackId, out NotaMosaicStatus status)
    {
        var result = EngineNativeMethods.MosaicStatus(engine, trackId, out var nativeStatus);
        status = Unsafe.BitCast<NativeMosaicStatus, NotaMosaicStatus>(nativeStatus);
        return result;
    }

    internal static int TrackGrainInfo(EngineHandle engine, int trackId, out NotaSamplerInfo info)
    {
        var result = EngineNativeMethods.TrackGrainInfo(engine, trackId, out var nativeInfo);
        info = Unsafe.BitCast<NativeSamplerInfo, NotaSamplerInfo>(nativeInfo);
        return result;
    }

    internal static int RhythmVoiceInfo(EngineHandle engine, int trackId, int voice, out NotaSamplerInfo info)
    {
        var result = EngineNativeMethods.RhythmVoiceInfo(engine, trackId, voice, out var nativeInfo);
        info = Unsafe.BitCast<NativeSamplerInfo, NotaSamplerInfo>(nativeInfo);
        return result;
    }

    internal static int TrackSamplerInfo(EngineHandle engine, int trackId, out NotaSamplerInfo info)
    {
        var result = EngineNativeMethods.TrackSamplerInfo(engine, trackId, out var nativeInfo);
        info = Unsafe.BitCast<NativeSamplerInfo, NotaSamplerInfo>(nativeInfo);
        return result;
    }
}
