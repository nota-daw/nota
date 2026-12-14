// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Pattern grid's edits as plain list operations (specs/123). The grid IS the clip: a lit
// step is one or more notes of the row's pitch starting inside it, so every edit here rewrites
// the clip's note list and touches only the notes of the row it acts on — a note on another
// pitch, or one the user never clicked, is left exactly as it was. Notes are copied and
// changed in place (never rebuilt) so their MPE / articulation / mute ride along.

using Nota.Engine;
using Nota.Application;

namespace Nota.Presentation.Pattern;

/// <summary>What one step of a row holds: the notes starting in it, the loudest velocity, and
/// whether any of them starts between steps.</summary>
public readonly record struct StepCell(int[] Notes, float Velocity, bool OffGrid, double[] OffGridBeats)
{
    public bool On => Notes.Length > 0;
    /// <summary>Every note in the step is muted: it is drawn grey and does not play.</summary>
    public bool Muted { get; init; }
    public static readonly StepCell Empty = new(Array.Empty<int>(), 0f, false, Array.Empty<double>());
}

public static class PatternNoteEdits
{
    public const float DefaultVelocity = 0.78f;
    public const float AccentVelocity = 1.0f;
    public const float AccentFloor = 0.95f;
    public const float MinVelocity = 1f / 127f;

    /// <summary>The row's steps over a clip: index = step, from the notes of <paramref name="pitch"/>
    /// that start inside the clip.</summary>
    public static StepCell[] Cells(IReadOnlyList<MidiNote> notes, int pitch, StepResolution res, double lengthBeats)
    {
        int n = res.StepCount(lengthBeats);
        var idx = new List<int>?[n];
        for (int i = 0; i < notes.Count; i++)
        {
            var note = notes[i];
            if (note.Pitch != pitch || note.StartBeat < -StepResolution.Tolerance || note.StartBeat >= lengthBeats) continue;
            int s = Math.Clamp(StepNear(res, note.StartBeat), 0, n - 1);
            (idx[s] ??= new List<int>()).Add(i);
        }
        var cells = new StepCell[n];
        for (int s = 0; s < n; s++)
        {
            if (idx[s] is not { } list) { cells[s] = StepCell.Empty; continue; }
            float vel = 0f;
            bool muted = true;
            var off = new List<double>();
            foreach (int i in list)
            {
                vel = Math.Max(vel, notes[i].Velocity);
                muted &= notes[i].IsMuted;
                if (!res.OnGrid(notes[i].StartBeat)) off.Add(notes[i].StartBeat);
            }
            cells[s] = new StepCell(list.ToArray(), Math.Clamp(vel, 0f, 1f), off.Count > 0, off.ToArray()) { Muted = muted };
        }
        return cells;
    }

    // An on-grid note sits in the step it starts on even when it is a hair early (humanised);
    // an off-grid note sits in the step it falls in.
    private static int StepNear(StepResolution res, double beat)
        => res.OnGrid(beat) ? (int)Math.Round(beat / res.Beats) : res.StepOf(beat);

    /// <summary>Indices of the row's notes in <paramref name="step"/>.</summary>
    public static List<int> InStep(IReadOnlyList<MidiNote> notes, int pitch, StepResolution res, int step, double lengthBeats)
    {
        var found = new List<int>();
        int n = res.StepCount(lengthBeats);
        for (int i = 0; i < notes.Count; i++)
        {
            var note = notes[i];
            if (note.Pitch != pitch || note.StartBeat < -StepResolution.Tolerance || note.StartBeat >= lengthBeats) continue;
            if (Math.Clamp(StepNear(res, note.StartBeat), 0, n - 1) == step) found.Add(i);
        }
        return found;
    }

    public static bool IsOn(IReadOnlyList<MidiNote> notes, int pitch, StepResolution res, int step, double lengthBeats)
        => InStep(notes, pitch, res, step, lengthBeats).Count > 0;

    /// <summary>Light or clear one step. Clearing removes every note in it, on-grid or not.
    /// Returns false when the step already was what was asked (nothing changed).</summary>
    public static bool Paint(List<MidiNote> notes, int pitch, StepResolution res, int step, double lengthBeats, bool on,
                             float velocity = DefaultVelocity)
    {
        if (step < 0 || step >= res.StepCount(lengthBeats)) return false;
        var inStep = InStep(notes, pitch, res, step, lengthBeats);
        if (on)
        {
            // An off-grid note alone doesn't make the step "on" for painting: the click adds the on-grid hit.
            foreach (int i in inStep) if (res.OnGrid(notes[i].StartBeat)) return false;
            notes.Add(new MidiNote(pitch, res.BeatOf(step), res.NoteLength(step, lengthBeats), Math.Clamp(velocity, MinVelocity, 1f)));
            return true;
        }
        if (inStep.Count == 0) return false;
        for (int k = inStep.Count - 1; k >= 0; k--) notes.RemoveAt(inStep[k]);
        return true;
    }

    /// <summary>Flip a step: an on-grid hit there turns it off, otherwise it turns on.</summary>
    public static void Toggle(List<MidiNote> notes, int pitch, StepResolution res, int step, double lengthBeats)
    {
        bool lit = false;
        foreach (int i in InStep(notes, pitch, res, step, lengthBeats)) if (res.OnGrid(notes[i].StartBeat)) { lit = true; break; }
        Paint(notes, pitch, res, step, lengthBeats, on: !lit);
    }

    /// <summary>Set the velocity of every note in the step, or place one at that velocity.</summary>
    public static void SetVelocity(List<MidiNote> notes, int pitch, StepResolution res, int step, double lengthBeats, float velocity,
                                   bool addWhenEmpty = true)
    {
        velocity = Math.Clamp(velocity, MinVelocity, 1f);
        var inStep = InStep(notes, pitch, res, step, lengthBeats);
        if (inStep.Count == 0)
        {
            if (addWhenEmpty && step >= 0 && step < res.StepCount(lengthBeats))
                notes.Add(new MidiNote(pitch, res.BeatOf(step), res.NoteLength(step, lengthBeats), velocity));
            return;
        }
        foreach (int i in inStep) { var n = notes[i]; n = n with { Velocity = velocity }; notes[i] = n; }
    }

    /// <summary>Today's Shift-click: default ↔ full velocity; an empty step gets an accented hit.</summary>
    public static void Accent(List<MidiNote> notes, int pitch, StepResolution res, int step, double lengthBeats)
    {
        var inStep = InStep(notes, pitch, res, step, lengthBeats);
        if (inStep.Count == 0) { Paint(notes, pitch, res, step, lengthBeats, true, AccentVelocity); return; }
        float loud = 0f;
        foreach (int i in inStep) loud = Math.Max(loud, notes[i].Velocity);
        float v = loud >= AccentFloor ? DefaultVelocity : AccentVelocity;
        foreach (int i in inStep) { var n = notes[i]; n = n with { Velocity = v }; notes[i] = n; }
    }

    /// <summary>Move every note of <paramref name="from"/> to <paramref name="to"/>. Returns the count moved.</summary>
    public static int Repitch(List<MidiNote> notes, int from, int to)
    {
        int moved = 0;
        for (int i = 0; i < notes.Count; i++)
            if (notes[i].Pitch == from) { var n = notes[i]; n = n with { Pitch = to }; notes[i] = n; moved++; }
        return moved;
    }

    /// <summary>Delete every note of <paramref name="pitch"/>. Returns the count removed.</summary>
    public static int RemovePitch(List<MidiNote> notes, int pitch) => notes.RemoveAll(n => n.Pitch == pitch);

    /// <summary>Delete the notes on the rows' pitches; others stay. Returns the count removed.</summary>
    public static int Clear(List<MidiNote> notes, IReadOnlyCollection<int> rowPitches)
    {
        var set = rowPitches as ISet<int> ?? new HashSet<int>(rowPitches);
        return notes.RemoveAll(n => set.Contains(n.Pitch));
    }

    // ---- mute and solo (a row's state lives in its notes' own mute flag) ------------------

    /// <summary>A row is muted when it has notes and every one of them is muted.</summary>
    public static bool RowMuted(IReadOnlyList<MidiNote> notes, int pitch)
    {
        bool any = false;
        foreach (var n in notes)
        {
            if (n.Pitch != pitch) continue;
            if (!n.IsMuted) return false;
            any = true;
        }
        return any;
    }

    /// <summary>A row is soloed when its notes all play and every other note of the clip is muted
    /// (and there is another note to silence).</summary>
    public static bool RowSoloed(IReadOnlyList<MidiNote> notes, int pitch)
    {
        bool mine = false, other = false;
        foreach (var n in notes)
        {
            if (n.Pitch == pitch) { if (n.IsMuted) return false; mine = true; }
            else { if (!n.IsMuted) return false; other = true; }
        }
        return mine && other;
    }

    /// <summary>The soloed pitch: the one pitch whose notes still play while every other note is
    /// muted, or null when no row is soloed.</summary>
    public static int? SoloedPitch(IReadOnlyList<MidiNote> notes)
    {
        // The one pitch still playing, if any, soloed only by the same test RowSoloed uses: all
        // its notes play and every other pitch's notes are muted (a partly muted row is not a solo).
        int? playing = null;
        foreach (var n in notes)
        {
            if (n.IsMuted) continue;
            if (playing is int p && p != n.Pitch) return null;
            playing = n.Pitch;
        }
        return playing is int s && RowSoloed(notes, s) ? s : null;
    }

    /// <summary>Mute or unmute the notes whose pitch <paramref name="which"/> picks. Returns the count changed.</summary>
    public static int SetMuted(List<MidiNote> notes, Func<int, bool> which, bool muted)
    {
        int changed = 0;
        for (int i = 0; i < notes.Count; i++)
        {
            if (!which(notes[i].Pitch) || notes[i].IsMuted == muted) continue;
            notes[i] = notes[i] with { IsMuted = muted };
            changed++;
        }
        return changed;
    }

    /// <summary>Solo a row: its notes play, every other note of the clip is muted. Returns the count changed.</summary>
    public static int Solo(List<MidiNote> notes, int pitch)
        => SetMuted(notes, p => p == pitch, false) + SetMuted(notes, p => p != pitch, true);

    /// <summary>Notes whose pitch has no row, and those pitches (ascending).</summary>
    public static (int Count, List<int> Pitches) Unmapped(IReadOnlyList<MidiNote> notes, IReadOnlyCollection<int> rowPitches)
    {
        var set = rowPitches as ISet<int> ?? new HashSet<int>(rowPitches);
        var pitches = new SortedSet<int>();
        int count = 0;
        foreach (var n in notes) if (!set.Contains(n.Pitch)) { count++; pitches.Add(n.Pitch); }
        return (count, pitches.ToList());
    }

    /// <summary>Start beats of the row's notes inside the clip (for detection).</summary>
    public static List<double> Starts(IReadOnlyList<MidiNote> notes, int pitch, double lengthBeats)
    {
        var starts = new List<double>();
        foreach (var n in notes)
            if (n.Pitch == pitch && n.StartBeat >= -StepResolution.Tolerance && n.StartBeat < lengthBeats) starts.Add(n.StartBeat);
        return starts;
    }
}
