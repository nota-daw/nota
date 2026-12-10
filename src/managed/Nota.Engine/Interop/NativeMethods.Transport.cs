// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_transport_play")]
    internal static partial EngineResult Play(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_stop")]
    internal static partial EngineResult StopTransport(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_set_bpm")]
    internal static partial EngineResult SetBpm(EngineHandle engine, double bpm);

    [LibraryImport(Library, EntryPoint = "nota_transport_bpm")]
    internal static partial double Bpm(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_seek")]
    internal static partial EngineResult Seek(EngineHandle engine, double beat);

    [LibraryImport(Library, EntryPoint = "nota_transport_position_beats")]
    internal static partial double PositionBeats(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_is_playing")]
    internal static partial int IsPlaying(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_snapshot")]
    internal static partial int GetTransportSnapshot(EngineHandle engine, out NativeTransportSnapshot snapshot);
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeTransportSnapshot
{
    public double StartBeat;
    public double PositionBeats;
    public double Bpm;
    public double LoopStart;
    public double LoopEnd;
    public double DurationSeconds;
    public double ElapsedSeconds;
    public int Playing;
    public int Looping;
}
