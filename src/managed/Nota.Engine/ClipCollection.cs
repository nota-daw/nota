// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Arrangement clips addressed by their current position on a track.</summary>
public sealed partial class ClipCollection
{
    private readonly Engine _engine;
    private readonly Track _track;

    internal ClipCollection(Engine engine, Track track)
    {
        _engine = engine;
        _track = track;
    }

    /// <summary>Decode an audio file and return the new clip's current zero-based position.</summary>
    public int AddAudio(string path, double startBeat)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!TryAddAudio(path, startBeat, out int index))
            throw new InvalidOperationException("The engine could not add this audio clip to the track.");
        return index;
    }

    public bool TryAddAudio(string path, double startBeat, out int index)
    {
        _track.EnsureAvailable();
        index = AddAudio(_engine, _track.Id, path, startBeat);
        return index >= 0;
    }

    /// <summary>Add a MIDI clip and return its current zero-based position.</summary>
    public int AddMidi(double startBeat, double lengthBeats)
    {
        if (!TryAddMidi(startBeat, lengthBeats, out int index))
            throw new InvalidOperationException("The engine could not add a MIDI clip to this track.");
        return index;
    }

    public bool TryAddMidi(double startBeat, double lengthBeats, out int index)
    {
        _track.EnsureAvailable();
        index = AddMidi(_engine, _track.Id, startBeat, lengthBeats);
        return index >= 0;
    }

    /// <summary>Replace the notes at the supplied clip position. Pass true for <paramref name="live"/>
    /// to update during a gesture without creating an undo checkpoint.</summary>
    public void SetNotes(int index, ReadOnlySpan<MidiNote> notes, bool live = false)
    {
        _track.EnsureAvailable();
        Span<NativeMidiNote> native = notes.Length <= 64
            ? stackalloc NativeMidiNote[notes.Length] : new NativeMidiNote[notes.Length];
        for (int i = 0; i < notes.Length; i++)
        {
            native[i] = notes[i].ToNative();
        }
        EngineException.Check(WriteNotes(_engine, _track.Id, index, native, live), nameof(SetNotes));
    }

    public MidiNote[] GetNotes(int index)
    {
        _track.EnsureAvailable();
        int count = CountNotes(_engine, _track.Id, index);
        if (count == 0)
            return [];

        Span<NativeMidiNote> native = count <= 64
            ? stackalloc NativeMidiNote[count] : new NativeMidiNote[count];
        int written = ReadNotes(_engine, _track.Id, index, native);
        var notes = new MidiNote[written];
        for (int i = 0; i < written; i++)
        {
            notes[i] = MidiNote.FromNative(native[i]);
        }
        return notes;
    }

    private static int AddMidi(Engine engine, int trackId, double startBeat, double lengthBeats) =>
        NativeMethods.AddMidiClip(engine.Handle, trackId, startBeat, lengthBeats);

    private static int AddAudio(Engine engine, int trackId, string path, double startBeat) =>
        NativeMethods.AddAudioClip(engine.Handle, trackId, path, startBeat);

    private static unsafe EngineResult WriteNotes(Engine engine, int trackId, int index,
        ReadOnlySpan<NativeMidiNote> notes, bool live)
    {
        fixed (NativeMidiNote* pointer = notes)
            return live
                ? NativeMethods.SetClipNotesLive(engine.Handle, trackId, index, pointer, notes.Length)
                : NativeMethods.SetClipNotes(engine.Handle, trackId, index, pointer, notes.Length);
    }

    private static int CountNotes(Engine engine, int trackId, int index) =>
        Math.Max(0, NativeMethods.ClipNoteCount(engine.Handle, trackId, index));

    private static unsafe int ReadNotes(Engine engine, int trackId, int index, Span<NativeMidiNote> destination)
    {
        fixed (NativeMidiNote* pointer = destination)
            return Math.Clamp(NativeMethods.GetClipNotes(engine.Handle, trackId, index, pointer, destination.Length),
                0, destination.Length);
    }
}

/// <summary>A MIDI note with start and duration in beats relative to its clip.</summary>
public readonly record struct MidiNote(int Pitch, double StartBeat, double LengthBeats, float Velocity,
    int ExpressionId = 0, int ArticulationId = 0, bool IsMuted = false)
{
    internal NativeMidiNote ToNative() => new(Pitch, StartBeat, LengthBeats, Velocity, ExpressionId, ArticulationId, IsMuted ? 1 : 0);

    internal static MidiNote FromNative(NativeMidiNote note) => new(note.Pitch, note.StartBeat, note.LengthBeats,
        note.Velocity, note.ExpressionId, note.ArticulationId, note.Muted != 0);
}
