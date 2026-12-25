// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.OnScreenController;

/// <summary>Where notes played in the app go. A track id, or <see cref="NoteHolds.ArmedTracks"/>.</summary>
public interface INoteOutput
{
    void NoteOn(int trackId, int pitch, float velocity);
    void NoteOff(int trackId, int pitch);
}

/// <summary>What is holding a note down.</summary>
public enum NoteHand
{
    Pointer,     // a mouse, pen or finger: its pointer id
    Key,         // a computer key in one of Nota's windows
    EditorKey,   // a computer key over a plug-in's own window (#221)
}

/// <summary>One finger, mouse button or key.</summary>
public readonly record struct NoteHolder(NoteHand Hand, int Id);

/// <summary>Counts who holds each note. To the engine everything the app plays is one input, so
/// without this the first of two hands to leave a pitch would end the note under the other
/// (specs/151 R3). The first holder starts the note and the last one ends it.</summary>
public sealed class NoteHolds(INoteOutput output)
{
    /// <summary>The destination that means "the armed tracks" instead of one track; track ids start at 1.</summary>
    public const int ArmedTracks = 0;

    /// <summary>The destination of notes that must not sound: the shown track has nothing to play them.</summary>
    public const int Nowhere = -1;

    private readonly Dictionary<(int Track, int Pitch), HashSet<NoteHolder>> _held = new();

    public void Press(int trackId, int pitch, NoteHolder holder, float velocity)
    {
        if (_held.TryGetValue((trackId, pitch), out var holders))
        {
            if (!holders.Add(holder) || trackId != ArmedTracks) return;
            // Another track may have been armed since the first press, and this one has to reach it.
            // The note is struck again: the engine counts note-ons, so the first has to end.
            output.NoteOff(trackId, pitch);
            output.NoteOn(trackId, pitch, velocity);
            return;
        }
        // Counted before it is sent: if the engine refuses it, letting go still cleans up.
        _held[(trackId, pitch)] = [holder];
        output.NoteOn(trackId, pitch, velocity);
    }

    public void Release(int trackId, int pitch, NoteHolder holder)
    {
        if (!_held.TryGetValue((trackId, pitch), out var holders) || !holders.Remove(holder) || holders.Count > 0) return;
        _held.Remove((trackId, pitch));
        output.NoteOff(trackId, pitch);
    }

    public bool IsHeld(int trackId, int pitch) => _held.ContainsKey((trackId, pitch));

    /// <summary>End every note, whoever holds it. Letting go afterwards sends nothing.</summary>
    public void ReleaseAll()
    {
        var notes = _held.Keys.ToArray();
        _held.Clear();
        foreach (var (track, pitch) in notes) output.NoteOff(track, pitch);
    }
}
