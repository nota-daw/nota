// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct NativeMidiClaim
{
    public int Source;
    public int WholePort;
    public int Status;
    public int Channel;
    public int Data1;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeGamepadButtonEvent
{
    public int Pressed;
    public int ButtonId;
    public int Pad;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeStreamingStats
{
    public int ActiveStreams;
    public long StreamThresholdBytes;
    public long StreamCacheBytes;
    public long ResidentSampleBytes;
    public long PagesFaulted;
    public long PagesServedAsync;
    public long PagesServedSync;
    public long RtUnderruns;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeHybridBufferStats
{
    public int Active;
    public int LiveTracks;
    public int AnticipativeTracks;
    public int LookaheadFrames;
    public int ChunkFrames;
    public long CacheHits;
    public long CacheMisses;
    public long Invalidations;
    public long DropTicks;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeStereoMeasure
{
    public int TrackId;
    public float LevelDb;
    public float Balance;
    public float Width;
    public float Correlation;
}
