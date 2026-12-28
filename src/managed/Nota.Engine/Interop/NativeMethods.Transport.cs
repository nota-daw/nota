// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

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

    [LibraryImport(Library, EntryPoint = "nota_transport_set_time_signature")]
    internal static partial EngineResult SetTimeSignature(EngineHandle engine, int num, int denom);

    [LibraryImport(Library, EntryPoint = "nota_transport_set_meter_markers")]
    internal static unsafe partial EngineResult SetMeterMarkers(EngineHandle engine, NativeMeterMarker* markers, int count);

    [LibraryImport(Library, EntryPoint = "nota_transport_meter_marker_count")]
    internal static partial int MeterMarkerCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_meter_marker")]
    internal static partial EngineResult GetMeterMarker(EngineHandle engine, int index, out NativeMeterMarker marker);

    [LibraryImport(Library, EntryPoint = "nota_transport_set_loop")]
    internal static partial EngineResult SetLoop(EngineHandle engine, int enabled, double startBeat, double endBeat);

    [LibraryImport(Library, EntryPoint = "nota_transport_play_count_in")]
    internal static partial EngineResult TransportPlayCountIn(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_set_count_in")]
    internal static partial EngineResult SetCountIn(EngineHandle engine, int bars);

    [LibraryImport(Library, EntryPoint = "nota_transport_count_in_beats")]
    internal static partial double CountInBeats(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_set_loop_record_mode")]
    internal static partial EngineResult SetLoopRecordMode(EngineHandle engine, int mode);

    [LibraryImport(Library, EntryPoint = "nota_transport_loop_record_mode")]
    internal static partial int LoopRecordMode(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_click_sound_prepare", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr PrepareClickSound(string path);

    [LibraryImport(Library, EntryPoint = "nota_click_sound_destroy")]
    internal static partial void DestroyClickSound(IntPtr sound);

    [LibraryImport(Library, EntryPoint = "nota_transport_set_click_sound")]
    internal static partial EngineResult SetClickSound(EngineHandle engine, int strong, IntPtr sound);

    [LibraryImport(Library, EntryPoint = "nota_transport_set_metronome")]
    internal static partial EngineResult SetMetronome(EngineHandle engine, int enabled);

    [LibraryImport(Library, EntryPoint = "nota_transport_set_click_preview")]
    internal static partial EngineResult SetClickPreview(EngineHandle engine, int regionBar);

    [LibraryImport(Library, EntryPoint = "nota_transport_click_preview_step")]
    internal static partial int ClickPreviewStep(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_loop_enabled")]
    internal static partial int LoopEnabled(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_loop_start")]
    internal static partial double LoopStart(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_loop_end")]
    internal static partial double LoopEnd(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_set_click_destination")]
    internal static partial EngineResult SetClickDestination(EngineHandle engine, int dest);

    [LibraryImport(Library, EntryPoint = "nota_transport_click_destination")]
    internal static partial int ClickDestination(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_transport_set_click_volume")]
    internal static partial EngineResult SetClickVolume(EngineHandle engine, float gain);

    [LibraryImport(Library, EntryPoint = "nota_engine_tempo_automated")]
    internal static partial int TempoAutomated(EngineHandle e);

    [LibraryImport(Library, EntryPoint = "nota_engine_tempo_lane_selftest")]
    internal static partial int TempoLaneSelfTest(EngineHandle e);

    [LibraryImport(Library, EntryPoint = "nota_tempo_beat_to_seconds")]
    internal static partial double TempoBeatToSeconds(EngineHandle e, double beat);

    [LibraryImport(Library, EntryPoint = "nota_tempo_seconds_to_beat")]
    internal static partial double TempoSecondsToBeat(EngineHandle e, double seconds);

    [LibraryImport(Library, EntryPoint = "nota_tempo_bpm_at")]
    internal static partial double TempoBpmAt(EngineHandle e, double beat);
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

[StructLayout(LayoutKind.Sequential)]
internal readonly struct NativeMeterMarker(int bar, int numerator, int denominator, int clickCount,
    ulong clickAccents, int gridCount, uint gridAccents)
{
    public readonly int Bar = bar;
    public readonly int Numerator = numerator;
    public readonly int Denominator = denominator;
    public readonly int ClickCount = clickCount;
    public readonly ulong ClickAccents = clickAccents;
    public readonly int GridCount = gridCount;
    public readonly uint GridAccents = gridAccents;
}
