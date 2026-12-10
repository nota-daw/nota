// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_engine_add_audio_track")]
    internal static partial int AddAudioTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_instrument_track")]
    internal static partial int AddInstrumentTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_track_count")]
    internal static partial int TrackCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_get_track_info")]
    internal static partial int GetTrackInfo(EngineHandle engine, int index, out NativeTrackInfo info);

    [LibraryImport(Library, EntryPoint = "nota_track_set_pan")]
    internal static partial EngineResult SetTrackPan(EngineHandle engine, int trackId, float pan);

    [LibraryImport(Library, EntryPoint = "nota_track_add_audio_clip", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddAudioClip(EngineHandle engine, int trackId, string path, double startBeat);

    [LibraryImport(Library, EntryPoint = "nota_track_add_midi_clip")]
    internal static partial int AddMidiClip(EngineHandle engine, int trackId, double startBeat, double lengthBeats);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_notes")]
    internal static unsafe partial EngineResult SetClipNotes(EngineHandle engine, int trackId, int clipIndex,
        NativeMidiNote* notes, int count);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_notes_live")]
    internal static unsafe partial EngineResult SetClipNotesLive(EngineHandle engine, int trackId, int clipIndex,
        NativeMidiNote* notes, int count);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_notes")]
    internal static unsafe partial int GetClipNotes(EngineHandle engine, int trackId, int clipIndex,
        NativeMidiNote* notes, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_clip_note_count")]
    internal static partial int ClipNoteCount(EngineHandle engine, int trackId, int clipIndex);
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeTrackInfo
{
    public int Id;
    public int Kind;
    public int ClipCount;
    public int Muted;
    public int Soloed;
    public int Armed;
    public float Volume;
    public float Pan;
    public int GroupId;
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct NativeMidiNote(int pitch, double startBeat, double lengthBeats, float velocity,
    int expressionId, int articulationId, int muted)
{
    public readonly int Pitch = pitch;
    public readonly double StartBeat = startBeat;
    public readonly double LengthBeats = lengthBeats;
    public readonly float Velocity = velocity;
    public readonly int ExpressionId = expressionId;
    public readonly int ArticulationId = articulationId;
    public readonly int Muted = muted;
}
