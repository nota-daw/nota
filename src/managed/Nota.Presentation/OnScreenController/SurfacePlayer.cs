// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.OnScreenController;

/// <summary>Fingers and the mouse on the playing surface (specs/151 R3, R11). Each pointer holds
/// what is under it and takes the next key as it slides.</summary>
public sealed class SurfacePlayer(NoteHolds holds)
{
    private readonly Dictionary<int, (int Track, IReadOnlyList<int> Pitches)> _pointers = new();

    /// <summary>The surface itself holds this pitch.</summary>
    public bool Holds(int pitch) => _pointers.Values.Any(p => p.Pitches.Contains(pitch));

    /// <summary>A pointer went down.</summary>
    /// <param name="pitches">What is under it; empty beside the keys, and it may slide onto them.</param>
    public void Down(int pointer, int trackId, IReadOnlyList<int> pitches, float velocity)
    {
        Up(pointer);
        Press(pointer, trackId, pitches, velocity);
    }

    /// <summary>A pointer moved. True when it now holds something else. One that is not down, or
    /// whose notes were ended by <see cref="ReleaseAll"/>, does nothing.</summary>
    public bool Move(int pointer, IReadOnlyList<int> pitches, float velocity)
    {
        if (!_pointers.TryGetValue(pointer, out var held) || held.Pitches.SequenceEqual(pitches)) return false;
        Up(pointer);
        Press(pointer, held.Track, pitches, velocity);
        return true;
    }

    /// <summary>A pointer went up, or the surface lost it.</summary>
    public void Up(int pointer)
    {
        if (!_pointers.Remove(pointer, out var held)) return;
        foreach (int pitch in held.Pitches) holds.Release(held.Track, pitch, new(NoteHand.Pointer, pointer));
    }

    /// <summary>End what the surface plays. A finger still down plays again only after it lifts.</summary>
    public void ReleaseAll()
    {
        foreach (int pointer in _pointers.Keys.ToArray()) Up(pointer);
    }

    private void Press(int pointer, int trackId, IReadOnlyList<int> pitches, float velocity)
    {
        _pointers[pointer] = (trackId, pitches);
        foreach (int pitch in pitches) holds.Press(trackId, pitch, new(NoteHand.Pointer, pointer), velocity);
    }
}
