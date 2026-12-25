// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Midi;
using Nota.Application.Samples;

namespace Nota.Presentation.OnScreenController;

/// <summary>What the controller's keyboard shows.</summary>
public enum SurfaceMode { Keys, Scale, Chords }

public enum SurfaceKeyKind { White, Black, Degree, Tonic, Chord, Pad, EmptyPad }

/// <summary>One key or cell. A chord has three pitches, root first, and its degree in <paramref name="Detail"/>.</summary>
public sealed record SurfaceKey(SurfaceKeyKind Kind, LayoutRect Area, IReadOnlyList<int> Pitches, string Label, string Detail = "");

/// <summary>The keys of the playing surface for a size, mode, octave and project key (specs/151,
/// from the agreed mockup). The number of keys follows the width; no pitch leaves 0 to 127.</summary>
public sealed class KeySurface
{
    private const double KeyWidth = 34, CellWidth = 62, CellHeight = 40, CellGap = 5, ChordsInOneRowFrom = 460;
    private const double BlackWidth = 0.62, BlackHeight = 0.6;
    private const int PadCount = 16, FirstPad = 36;
    private const int TopPitch = 127, MiddleC = 60, MinWhites = 8, MaxWhites = 52;
    private static readonly int[] Whites = [0, 2, 4, 5, 7, 9, 11];
    private static readonly string[] Names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    /// <summary>In drawing order: a black key is after the white ones it lies on.</summary>
    public required IReadOnlyList<SurfaceKey> Keys { get; init; }

    public static KeySurface Empty { get; } = new() { Keys = [] };

    /// <summary>The first pitch of the octave that typed notes play.</summary>
    public static int OctaveStart(int octave) => MiddleC + 12 * octave;

    /// <summary>"C4" for middle C.</summary>
    public static string PitchName(int pitch) => Names[pitch % 12] + (pitch / 12 - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <param name="octave">Octaves from C4, as in <see cref="TypedNotePlayer.Octave"/>.</param>
    /// <param name="project">The project's key; none means C major.</param>
    public static KeySurface Plan(SurfaceMode mode, double width, double height, int octave, MusicalKey? project)
    {
        if (width <= 0 || height <= 0) return Empty;
        var key = KeyChords.PlayedKey(project);
        return new() { Keys = mode switch
        {
            SurfaceMode.Scale => Scale(width, height, OctaveStart(octave), key),
            SurfaceMode.Chords => Chords(width, height, OctaveStart(octave), key),
            _ => Piano(width, height, octave),
        } };
    }

    /// <summary>Sixteen pads, 4 × 4 or 8 × 2 where the place is wide, the lowest note at the bottom
    /// left. A drum rack's pads have its names; one it leaves empty, and any other instrument's, has
    /// its note.</summary>
    /// <param name="names">A drum rack's names by note; null for another instrument.</param>
    public static KeySurface Pads(double width, double height, IReadOnlyDictionary<int, string>? names)
    {
        if (width <= 0 || height <= 0) return Empty;
        int columns = width > height * 2 ? 8 : 4, rows = PadCount / columns, lowest = LowestPad(names);
        return new() { Keys = [.. Enumerable.Range(0, PadCount).Select(i =>
        {
            int pitch = lowest + i;
            string? name = names?.GetValueOrDefault(pitch);
            return new SurfaceKey(names is not null && name is null ? SurfaceKeyKind.EmptyPad : SurfaceKeyKind.Pad,
                Cell(width, height, columns, rows, i % columns, rows - 1 - i / columns), [pitch], name ?? PitchName(pitch));
        })] };
    }

    // From C2, where kits start; a kit that has no sound there starts with its first one.
    private static int LowestPad(IReadOnlyDictionary<int, string>? names)
    {
        if (names is null or { Count: 0 } || names.Keys.Any(n => n is >= FirstPad and < FirstPad + PadCount)) return FirstPad;
        return Math.Min(names.Keys.Min(), TopPitch - PadCount + 1);
    }

    /// <summary>The nearest key in a direction, as the arrow keys walk them; null at the edge.</summary>
    public SurfaceKey? Beside(SurfaceKey from, int right, int down)
    {
        var (x, y) = (from.Area.X + from.Area.Width / 2, from.Area.Y + from.Area.Height / 2);
        SurfaceKey? best = null;
        double nearest = double.MaxValue;
        foreach (var key in Keys)
        {
            double dx = key.Area.X + key.Area.Width / 2 - x, dy = key.Area.Y + key.Area.Height / 2 - y;
            double along = dx * right + dy * down, aside = Math.Abs(dx * down) + Math.Abs(dy * right);
            // On the piano, left and right take the black keys in turn although they sit higher.
            if (along < 0.5 || (right != 0 && aside > 1 && key.Kind is not (SurfaceKeyKind.White or SurfaceKeyKind.Black))) continue;
            double far = right != 0 ? along : along + aside * 4;
            if (far < nearest) (best, nearest) = (key, far);
        }
        return best;
    }

    /// <summary>The key under a point, or null. A black key is over the white ones.</summary>
    public SurfaceKey? At(double x, double y)
    {
        for (int i = Keys.Count - 1; i >= 0; i--)
        {
            var a = Keys[i].Area;
            if (x >= a.X && x < a.Right && y >= a.Y && y < a.Bottom) return Keys[i];
        }
        return null;
    }

    private static List<SurfaceKey> Piano(double width, double height, int octave)
    {
        int count = Math.Clamp((int)Math.Round(width / KeyWidth), MinWhites, MaxWhites);
        // The typing octave stands near the middle, and further aside where the keyboard ends. The
        // last key typed is the C above it, so the highest start still has room for that one.
        int lowest = OctaveStart(TypedNotePlayer.MinOctave), highest = OctaveStart(TypedNotePlayer.MaxOctave + 1) - 12 * ((count - 1) / 7);
        int start = Math.Clamp(OctaveStart(octave) - 12 * ((count / 7 - 1) / 2), lowest, highest);
        int[] whites = [.. Enumerable.Range(0, count).Select(i => start + 12 * (i / 7) + Whites[i % 7]).Where(p => p <= TopPitch)];

        double step = width / whites.Length;
        var keys = whites.Select((p, i) => new SurfaceKey(SurfaceKeyKind.White, new(i * step, 0, step, height), [p], p % 12 == 0 ? PitchName(p) : "")).ToList();
        for (int i = 0; i < whites.Length - 1; i++)
            if (whites[i + 1] - whites[i] == 2)
                keys.Add(new(SurfaceKeyKind.Black, new((i + 1 - BlackWidth / 2) * step, 0, BlackWidth * step, height * BlackHeight), [whites[i] + 1], ""));
        return keys;
    }

    // Each row starts three degrees above the one under it. A cell above the top pitch is left out.
    private static List<SurfaceKey> Scale(double width, double height, int octaveStart, MusicalKey key)
    {
        int columns = Math.Clamp((int)(width / CellWidth), 5, 14), rows = Math.Clamp((int)(height / CellHeight), 2, 5);
        var keys = new List<SurfaceKey>();
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                int degree = row * 3 + column, pitch = KeyChords.DegreePitch(key, octaveStart, degree);
                if (pitch > TopPitch) break;
                bool tonic = degree % 7 == 0;
                string name = KeyChords.PitchName(key, pitch);
                keys.Add(new(tonic ? SurfaceKeyKind.Tonic : SurfaceKeyKind.Degree, Cell(width, height, columns, rows, column, rows - 1 - row), [pitch],
                    tonic ? name + PitchName(pitch)[Names[pitch % 12].Length..] : name));
            }
        return keys;
    }

    private static List<SurfaceKey> Chords(double width, double height, int octaveStart, MusicalKey key)
    {
        int columns = width < ChordsInOneRowFrom ? 4 : 7, rows = columns == 4 ? 2 : 1;
        return KeyChords.For(key, octaveStart).Select((chord, i) =>
        {
            int down = chord.Pitches[^1] > TopPitch ? 12 : 0;   // the top octave has no room for a high chord
            return new SurfaceKey(SurfaceKeyKind.Chord, Cell(width, height, columns, rows, i % columns, i / columns), [.. chord.Pitches.Select(p => p - down)], chord.Name, chord.Roman);
        }).ToList();
    }

    private static LayoutRect Cell(double width, double height, int columns, int rows, int column, int row)
    {
        double w = (width - CellGap * (columns - 1)) / columns, h = (height - CellGap * (rows - 1)) / rows;
        return new(column * (w + CellGap), row * (h + CellGap), w, h);
    }
}
