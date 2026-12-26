// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.OnScreenController;

/// <summary>Notes played on the computer keyboard: one octave, one velocity and one destination
/// for every window that takes typed notes (specs/151 R2). A key keeps the track and pitch it
/// started on, so changing any of the three never leaves a note hanging.</summary>
public sealed class TypedNotePlayer(NoteHolds holds)
{
    public const int MinOctave = -4, MaxOctave = 4;
    private const int BasePitch = 60;   // the note map's first key at octave 0 is C4

    private readonly Dictionary<NoteHolder, (int Track, int Pitch)> _keys = new();

    /// <summary>Octaves up or down from C4.</summary>
    public int Octave { get; private set; }

    /// <summary>1 to 127.</summary>
    public int Velocity { get; private set; } = 100;

    /// <summary>The velocity as the engine takes it, 0 to 1.</summary>
    public float VelocityLevel => Velocity / 127f;

    /// <summary>The track typed notes play, or the armed tracks. Read when a key goes down.</summary>
    public int TrackId { get; set; } = NoteHolds.ArmedTracks;

    /// <summary>The octave or the velocity changed.</summary>
    public event Action? Changed;

    /// <param name="step">Semitones above the note map's first key.</param>
    public void KeyDown(NoteHolder key, int step)
    {
        KeyUp(key);   // its release was missed: end that note before starting another
        int pitch = Math.Clamp(BasePitch + step + Octave * 12, 0, 127);
        _keys[key] = (TrackId, pitch);
        holds.Press(TrackId, pitch, key, VelocityLevel);
    }

    /// <summary>True when the key was holding a note.</summary>
    public bool KeyUp(NoteHolder key)
    {
        if (!_keys.Remove(key, out var note)) return false;
        holds.Release(note.Track, note.Pitch, key);
        return true;
    }

    /// <summary>End the notes one keyboard holds. Letting go of a key afterwards sends nothing.</summary>
    public void ReleaseAll(NoteHand hand)
    {
        foreach (var key in _keys.Keys.Where(k => k.Hand == hand).ToArray()) KeyUp(key);
    }

    /// <summary>False at the end of the range.</summary>
    public bool ShiftOctave(int delta)
    {
        int next = Math.Clamp(Octave + delta, MinOctave, MaxOctave);
        if (next == Octave) return false;
        Octave = next;
        Changed?.Invoke();
        return true;
    }

    /// <summary>False at the end of the range.</summary>
    public bool ShiftVelocity(int delta) => SetVelocity(Velocity + delta);

    /// <summary>False when it stays the same.</summary>
    public bool SetVelocity(int velocity)
    {
        int next = Math.Clamp(velocity, 1, 127);
        if (next == Velocity) return false;
        Velocity = next;
        Changed?.Invoke();
        return true;
    }
}
