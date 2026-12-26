// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;

namespace Nota.Presentation.Pattern;

/// <summary>
/// The clip the step grid edits: its notes as last read or written, and the edits of a step or
/// a row, each addressed by the row's pitch. An edit returns whether it changed a note.
/// </summary>
public sealed class PatternClip
{
    private readonly List<MidiNote> _notes = new();

    // The clip's mutes from before a solo, so un-soloing puts them back rather than unmuting
    // everything. Without it un-solo unmutes the clip's notes.
    private HashSet<(int Pitch, double Start)>? _soloRestore;

    public IReadOnlyList<MidiNote> Notes => _notes;
    public double Length { get; private set; } = 4;

    public void Load(IReadOnlyList<MidiNote> notes, double length)
    {
        Length = length;
        _notes.Clear();
        _notes.AddRange(notes);
    }

    /// <summary>These are the notes the grid holds, so nothing else has edited the clip. Their order
    /// does not count: an edit adds a note at the end, and the engine sorts it in.</summary>
    public bool Holds(IReadOnlyList<MidiNote> notes) => _notes.Count == notes.Count && Sorted(_notes).SequenceEqual(Sorted(notes));

    private static IEnumerable<MidiNote> Sorted(IEnumerable<MidiNote> notes)
        => notes.OrderBy(n => (n.StartBeat, n.Pitch, n.LengthBeats, n.Velocity));

    // ---- reading a row ---------------------------------------------------------------------

    public StepCell[] Cells(int pitch, StepResolution res) => PatternNoteEdits.Cells(_notes, pitch, res, Length);
    public IReadOnlyCollection<double> Starts(int pitch) => PatternNoteEdits.Starts(_notes, pitch, Length);
    public bool HasNotes(int pitch) => _notes.Exists(n => n.Pitch == pitch);
    public bool Muted(int pitch) => PatternNoteEdits.RowMuted(_notes, pitch);
    public bool Soloed(int pitch) => PatternNoteEdits.RowSoloed(_notes, pitch);

    // ---- steps -----------------------------------------------------------------------------

    public bool Paint(int pitch, StepResolution res, int step, bool on, float velocity)
    {
        bool muted = NewNotesMuted(pitch);
        if (!PatternNoteEdits.Paint(_notes, pitch, res, step, Length, on, velocity)) return false;
        KeepMuted(pitch, muted);
        return true;
    }

    public void SetVelocity(int pitch, StepResolution res, int step, float velocity, bool addWhenEmpty)
    {
        bool muted = NewNotesMuted(pitch);
        PatternNoteEdits.SetVelocity(_notes, pitch, res, step, Length, velocity, addWhenEmpty);
        KeepMuted(pitch, muted);
    }

    public void Accent(int pitch, StepResolution res, int step)
    {
        bool muted = NewNotesMuted(pitch);
        PatternNoteEdits.Accent(_notes, pitch, res, step, Length);
        KeepMuted(pitch, muted);
    }

    // Notes added to a row come in muted while it is muted, or while another row is soloed
    // (an empty row has no notes to say so itself).
    private bool NewNotesMuted(int pitch) => Muted(pitch) || PatternNoteEdits.SoloedPitch(_notes) is int s && s != pitch;

    private void KeepMuted(int pitch, bool wasMuted)
    {
        if (wasMuted) PatternNoteEdits.SetMuted(_notes, p => p == pitch, true);
    }

    // ---- rows ------------------------------------------------------------------------------

    /// <summary>Mute or unmute a row: its notes' own mute flag, so the piano roll shows it and an
    /// export plays what you hear.</summary>
    public bool ToggleMute(int pitch)
    {
        bool mute = !Muted(pitch);
        _soloRestore = null;   // muting by hand ends what a solo would put back
        return PatternNoteEdits.SetMuted(_notes, p => p == pitch, mute) > 0;
    }

    /// <summary>Solo a row: every other note of the clip is muted; again to put them back.</summary>
    public bool ToggleSolo(int pitch)
    {
        if (Soloed(pitch))
        {
            for (int i = 0; i < _notes.Count; i++)
                _notes[i] = _notes[i] with { IsMuted = _soloRestore?.Contains((_notes[i].Pitch, _notes[i].StartBeat)) == true };
            _soloRestore = null;
            return true;
        }
        if (_soloRestore is null || PatternNoteEdits.SoloedPitch(_notes) is null)
            _soloRestore = _notes.Where(n => n.IsMuted).Select(n => (n.Pitch, n.StartBeat)).ToHashSet();
        return PatternNoteEdits.Solo(_notes, pitch) > 0;
    }

    public bool Repitch(int from, int to)
    {
        // The mutes a solo will put back follow their notes to the new pitch.
        _soloRestore = _soloRestore?.Select(k => k.Pitch == from ? (to, k.Start) : k).ToHashSet();
        return PatternNoteEdits.Repitch(_notes, from, to) > 0;
    }

    /// <summary>Every note on these pitches goes, on the grid or between steps.</summary>
    public bool Clear(params IReadOnlyCollection<int> pitches) => PatternNoteEdits.Clear(_notes, pitches) > 0;
}
