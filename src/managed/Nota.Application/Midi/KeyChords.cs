// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The scale and the chords of a key for playing on screen (specs/151 R12): the arithmetic of
// Nota Remote's lib/music.ts, so a phone and the app play the same cells.

using Nota.Application.Samples;

namespace Nota.Application.Midi;

/// <summary>A triad on one degree of a key: "ii", "Dm" and its three pitches, root first.</summary>
public sealed record KeyChord(string Roman, string Name, IReadOnlyList<int> Pitches);

public static class KeyChords
{
    private static readonly int[] Major = [0, 2, 4, 5, 7, 9, 11], Minor = [0, 2, 3, 5, 7, 8, 10];
    private static readonly string[] Sharps = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private static readonly string[] Flats = ["C", "Db", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B"];
    private static readonly string[] Roman = ["i", "ii", "iii", "iv", "v", "vi", "vii"];

    /// <summary>The key to play in: a project without one, or with only a pitch, plays in C major.</summary>
    public static MusicalKey PlayedKey(MusicalKey? project) =>
        project is { Mode: not KeyMode.Note } key ? key : new(0, KeyMode.Major);

    /// <summary>The pitch of a scale degree: 0 is the tonic in the octave that starts at
    /// <paramref name="octaveStart"/> (a C), 7 the tonic above it.</summary>
    public static int DegreePitch(MusicalKey key, int octaveStart, int degree)
    {
        int octave = Math.DivRem(degree, 7, out int step);
        if (step < 0) (octave, step) = (octave - 1, step + 7);
        return octaveStart + key.Tonic + Scale(key)[step] + 12 * octave;
    }

    /// <summary>The name of a pitch in the key, without its octave.</summary>
    public static string PitchName(MusicalKey key, int pitch) => (key.Mode == KeyMode.Minor ? Sharps : Flats)[(pitch % 12 + 12) % 12];

    /// <summary>The key's seven triads, by degree.</summary>
    public static IReadOnlyList<KeyChord> For(MusicalKey key, int octaveStart) => Enumerable.Range(0, 7).Select(degree =>
    {
        int[] pitches = [.. new[] { 0, 2, 4 }.Select(above => DegreePitch(key, octaveStart, degree + above))];
        bool major = pitches[1] - pitches[0] == 4, diminished = pitches[2] - pitches[0] == 6;
        string roman = major ? Roman[degree].ToUpperInvariant() : Roman[degree] + (diminished ? "°" : "");
        return new KeyChord(roman, PitchName(key, pitches[0]) + (major ? "" : diminished ? "°" : "m"), pitches);
    }).ToArray();

    private static int[] Scale(MusicalKey key) => key.Mode == KeyMode.Minor ? Minor : Major;
}
