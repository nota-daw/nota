// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Detail · Pattern — the step sequencer for any MIDI clip (specs/123, #665). On a Drum Rack
// its rows are the pads; on any other track they are the track's own rows (a pitch and a
// name). Each row has its own straight or triplet resolution over the whole clip, and every
// lit step shows its velocity as the height of its fill.
//
// It owns no pattern state: the grid IS the MIDI clip. A lit step is a note of the row's pitch
// starting inside it, so an edit here rewrites the clip (one undo entry per click, one per
// drag) and a note drawn in the piano roll shows here on the next Reload. Only the steps the
// user touches change; a note on another pitch or between steps is left exactly as it was.
// What it does keep — row names, pitches, resolutions — lives in PatternRowStore, per track.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Presentation;
using Nota.Presentation.Pattern;

namespace Nota.App.Pattern;

public sealed partial class PatternView : UserControl, IPatternLaneHost
{
    private static int BeatsPerBar => Meter.BeatsPerBar;   // the project's bars, as everywhere else (#405)
    internal const double HeaderW = 280;
    private const double LaneMarginRight = 12;
    private const double MinStepW = 10;   // the finest row keeps at least this per step; a page shows fewer bars

    private readonly MidiIo _midi;
    private readonly Track _track;
    private readonly Func<MidiNote[]> _getNotes;
    private readonly Action<MidiNote[]> _setNotes;
    private readonly Action<MidiNote[]>? _setNotesLive;
    private readonly Func<double> _getLength;
    private readonly string _title;
    private readonly PatternRowStore _store;
    private readonly ISettingsService? _settings;
    private readonly int _trackColor;

    private readonly List<MidiNote> _notes = new();
    private List<PatternRow> _rows = new();
    private readonly List<LaneRow> _lane = new();
    // The step size each row shows in this clip, by pitch. Detection runs once per row when the
    // clip opens (or on request); rebuilding for a rename or a new row height keeps the choice.
    private readonly Dictionary<int, StepResolution> _chosen = new();
    private bool _isRack;
    private int _foldedRows;   // rows of this track the scale hides
    private List<DrumPad> _pads = new();
    private double _len = 4;
    private int _builtBpb;
    private int _page, _pageBeats = 4;   // a page is whole bars, or whole beats when one bar is too fine to fit

    private readonly PatternLane _laneCtl;
    private readonly PatternRuler _ruler = new();
    private readonly List<PatternRowHeader> _headers = new();

    /// <summary>The clip was rewritten — refresh the arrangement and any open piano roll.</summary>
    public event Action? Changed;
    /// <summary>A short message for the status bar (a refused pitch, say).</summary>
    public event Action<string>? Status;

    public int TrackId => _track.Id;

    /// <param name="setNotesLive">No-undo write for every frame of a gesture after its first
    /// edit, so a painted run or a velocity sweep is one undo step. Falls back to
    /// <paramref name="setNotes"/> when the source has none (a Session slot).</param>
    /// <param name="trackColorIndex">The track's palette index: rows that aren't pads wear it.</param>
    public PatternView(MidiIo midi, Track track, string title,
                       Func<MidiNote[]> getNotes, Action<MidiNote[]> setNotes, Func<double> getLength,
                       Action<MidiNote[]>? setNotesLive, PatternRowStore store, ISettingsService? settings,
                       int trackColorIndex)
    {
        _midi = midi;
        _track = track;
        _title = title;
        _getNotes = getNotes;
        _setNotes = setNotes;
        _setNotesLive = setNotesLive;
        _getLength = getLength;
        _store = store;
        _settings = settings;
        _trackColor = trackColorIndex;
        _laneCtl = new PatternLane(this) { Margin = new Thickness(0, 0, LaneMarginRight, 0) };
        _laneCtl.SizeChanged += (_, _) => FitPage();
        Rebuild();
    }

    // Normal (18) or Tall (34, the default); a 14 left by the removed Compact size reads as Normal.
    private double StepHeight => Math.Clamp(_settings?.Current.PatternRowHeight ?? 34, 18, 64);

    // ---- outside world ----------------------------------------------------------------------

    /// <summary>Re-read the clip (a piano-roll edit, recording, undo, a project load) and
    /// repaint; rebuilds when the pads, the clip length or the meter changed.</summary>
    public void Reload()
    {
        if (_laneCtl.Busy) return;   // mid gesture: our own writes are already on screen
        bool rack = IsDrumRack();
        if (rack != _isRack || (rack && !SamePads(DrumPads.Scan(_track.Rack)))
            || Math.Abs(Length() - _len) > 1e-9 || _builtBpb != BeatsPerBar)
        {
            Rebuild();
            return;
        }
        ReadNotes();
        RefreshCells();
    }

    /// <summary>Clip-local playback position in beats (negative / past the end = silent).</summary>
    public void SetPlayhead(double localBeats, bool playing)
    {
        double b = playing && localBeats >= 0 && localBeats < _len ? localBeats : -1;
        _laneCtl.SetPlayhead(b);
        _ruler.SetPlayhead(b);
    }

    // ---- model ----------------------------------------------------------------------------

    private bool IsDrumRack() => _track.IsAvailable && _track.Devices.InstrumentKind == (int)InstrumentKind.DrumRack;
    private double Length() { double l = _getLength(); return l > 0 ? l : 4; }

    private bool SamePads(List<DrumPad> pads)
    {
        if (pads.Count != _pads.Count) return false;
        for (int i = 0; i < pads.Count; i++) if (pads[i] != _pads[i]) return false;
        return true;
    }

    private void ReadNotes()
    {
        _notes.Clear();
        _notes.AddRange(_getNotes());
    }

    private void BuildRows()
    {
        var state = _store.For(TrackId);
        _isRack = IsDrumRack();
        if (_isRack)
        {
            _pads = DrumPads.Scan(_track.Rack);
            _rows = PatternRows.FromPads(_pads, state.Names);
        }
        else
        {
            _pads = new List<DrumPad>();
            if (state.Rows is null) { state.Rows = PatternRows.Seed(_notes); state.RowsSeeded = true; }
            // A scale folds the rows to its notes; the others stay stored (and keep their notes).
            var scale = state.Scale;
            _rows = PatternRows.FromStored(state.Rows, _trackColor).Where(r => scale is null || scale.Contains(r.Pitch)).ToList();
            _foldedRows = state.Rows.Count - _rows.Count;
        }
    }

    private LaneRow MakeLaneRow(PatternRow row, StepResolution res)
    {
        var (solid, wash, now) = Hues(row);
        return new LaneRow { Res = res, Cells = PatternNoteEdits.Cells(_notes, row.Pitch, res, _len), Solid = solid, Wash = wash, WashNow = now };
    }

    // A pad wears its chain's colour slot (as on the pad grid); a row of any other track wears
    // the track's colour. Both brushes follow the theme.
    internal (IBrush Solid, IBrush Wash, IBrush Now) Hues(PatternRow row)
    {
        if (row.FromPad)
        {
            var slot = NotaPalette.TrackBrushes[((row.Hue % 8) + 8) % 8];
            return (slot, NotaPalette.Wash(slot, 0x38), NotaPalette.Wash(slot, 0x66));
        }
        return (ArrangementView.TrackBrush(_trackColor), ArrangementView.TrackTint(_trackColor, 0.22), ArrangementView.TrackTint(_trackColor, 0.40));
    }

    private StepResolution ChooseResolution(int pitch)
    {
        if (_chosen.TryGetValue(pitch, out var kept)) return kept;
        var res = ResolutionDetector.Choose(_store.Remembered(TrackId, pitch), PatternNoteEdits.Starts(_notes, pitch, _len), _store.LastPicked);
        _chosen[pitch] = res;
        return res;
    }

    private void RefreshCells()
    {
        for (int i = 0; i < _rows.Count && i < _lane.Count; i++)
            _lane[i].Cells = PatternNoteEdits.Cells(_notes, _rows[i].Pitch, _lane[i].Res, _len);
        for (int i = 0; i < _rows.Count && i < _headers.Count; i++)
            _headers[i].SetMuteSolo(RowHasNotes(i), PatternNoteEdits.RowMuted(_notes, _rows[i].Pitch), PatternNoteEdits.RowSoloed(_notes, _rows[i].Pitch));
        _laneCtl.InvalidateVisual();
        UpdateSummary();
    }

    private void Commit(bool live = false)
    {
        var arr = _notes.ToArray();
        if (live && _setNotesLive is not null) _setNotesLive(arr); else _setNotes(arr);
        RefreshCells();
        Changed?.Invoke();
    }

    // ---- IPatternLaneHost --------------------------------------------------------------------

    public void PaintStep(int row, int step, bool on, bool live, float velocity = PatternNoteEdits.DefaultVelocity)
    {
        if (row < 0 || row >= _rows.Count) return;
        bool muted = NewNotesMuted(row);
        if (!PatternNoteEdits.Paint(_notes, _rows[row].Pitch, _lane[row].Res, step, _len, on, velocity)) return;
        KeepMuted(row, muted);
        Commit(live);
    }

    public void SetStepVelocity(int row, int step, float velocity, bool live, bool addWhenEmpty)
    {
        if (row < 0 || row >= _rows.Count) return;
        bool muted = NewNotesMuted(row);
        PatternNoteEdits.SetVelocity(_notes, _rows[row].Pitch, _lane[row].Res, step, _len, velocity, addWhenEmpty);
        KeepMuted(row, muted);
        Commit(live);
    }

    public void AccentStep(int row, int step)
    {
        if (row < 0 || row >= _rows.Count) return;
        bool muted = NewNotesMuted(row);
        PatternNoteEdits.Accent(_notes, _rows[row].Pitch, _lane[row].Res, step, _len);
        KeepMuted(row, muted);
        Commit();
    }

    // Notes added to this row come in muted while it is muted, or while another row is soloed
    // (an empty row has no notes to say so itself).
    private bool NewNotesMuted(int row)
    {
        int pitch = _rows[row].Pitch;
        return PatternNoteEdits.RowMuted(_notes, pitch) || PatternNoteEdits.SoloedPitch(_notes) is int s && s != pitch;
    }

    // A note placed on a muted row (or one silenced by another row's solo) comes in muted too.
    private void KeepMuted(int row, bool wasMuted)
    {
        if (!wasMuted) return;
        int pitch = _rows[row].Pitch;
        PatternNoteEdits.SetMuted(_notes, p => p == pitch, true);
    }

    public bool StepLit(int row, int step)
    {
        if (row < 0 || row >= _lane.Count || step < 0 || step >= _lane[row].Cells.Length) return false;
        var c = _lane[row].Cells[step];
        return c.On && c.OffGridBeats.Length < c.Notes.Length;   // only an on-grid hit makes a step lit
    }

    public float StepVelocity(int row, int step)
        => row >= 0 && row < _lane.Count && step >= 0 && step < _lane[row].Cells.Length ? _lane[row].Cells[step].Velocity : 0f;

    // ---- row operations (from the row headers and the header) -------------------------------

    internal void SetRowResolution(int row, StepResolution res)
    {
        if (row < 0 || row >= _rows.Count) return;
        _store.SetResolution(TrackId, _rows[row].Pitch, res);
        _chosen[_rows[row].Pitch] = res;
        _lane[row].Res = res;
        _headers[row].SetResolution(res, res.StepCount(_len));
        FitPage();
        RefreshCells();
        RebuildHeaderBar();   // All rows shows the shared size only while every row has it
    }

    internal void SetAllResolutions(StepResolution res)
    {
        // Every row of the track, folded ones included: turning the scale off later must not
        // bring back rows on their old size.
        foreach (int pitch in AllRowPitches())
        {
            _store.SetResolution(TrackId, pitch, res);
            _chosen[pitch] = res;
        }
        for (int i = 0; i < _rows.Count; i++)
        {
            _lane[i].Res = res;
            _headers[i].SetResolution(res, res.StepCount(_len));
        }
        FitPage();
        RefreshCells();
        RebuildHeaderBar();
    }

    internal void DetectRow(int row)
    {
        if (row < 0 || row >= _rows.Count) return;
        var found = ResolutionDetector.Detect(PatternNoteEdits.Starts(_notes, _rows[row].Pitch, _len));
        SetRowResolution(row, found ?? _lane[row].Res);
    }

    internal void RenameRow(int row, string? name)
    {
        if (row < 0 || row >= _rows.Count) return;
        _store.Rename(TrackId, _rows[row].Pitch, name, _rows[row].FromPad);
        Rebuild();
    }

    internal void RepitchRow(int row, int to)
    {
        if (row < 0 || row >= _rows.Count || _rows[row].FromPad) return;
        int from = _rows[row].Pitch;
        if (to is < 0 or > 127) return;
        if (!_store.Repitch(TrackId, from, to))
        {
            Status?.Invoke(Loc.F("pattern.pitch_taken", PatternRows.NoteName(to)));
            return;
        }
        if (_chosen.Remove(from, out var moved)) _chosen[to] = moved;
        // The mutes a solo will put back follow their notes to the new pitch.
        if (_soloRestore is { } keep)
            _soloRestore = keep.Select(k => k.Pitch == from ? (to, k.Start) : k).ToHashSet();
        if (PatternNoteEdits.Repitch(_notes, from, to) > 0) Commit();
        Rebuild();
    }

    internal void RemoveRow(int row)
    {
        if (row < 0 || row >= _rows.Count || _rows[row].FromPad) return;
        int pitch = _rows[row].Pitch;
        _store.RemoveRow(TrackId, pitch);
        _chosen.Remove(pitch);   // a row added later on this pitch starts fresh, not on the removed row's size
        if (PatternNoteEdits.RemovePitch(_notes, pitch) > 0) Commit();
        Rebuild();
    }

    private void AddRow()
    {
        int p = _store.NextFreePitch(TrackId);
        if (p < 0 || !_store.AddRow(TrackId, p)) return;
        Rebuild();
    }

    private void AddUnmappedRows()
    {
        if (_isRack) return;
        foreach (int p in PatternNoteEdits.Unmapped(_notes, AllRowPitches()).Pitches) _store.AddRow(TrackId, p);
        Rebuild();
    }

    private void ClearPattern()
    {
        if (PatternNoteEdits.Clear(_notes, RowPitches()) > 0) Commit();
    }

    private int[] RowPitches() => _rows.Select(r => r.Pitch).ToArray();

    // Every pitch that has a row, folded or not: notes on a folded row are not "other pitches".
    private int[] AllRowPitches()
        => _isRack ? RowPitches() : (_store.For(TrackId).Rows ?? new List<StoredRow>()).Select(r => r.Pitch).ToArray();

    internal PatternScale? Scale => _isRack ? null : _store.For(TrackId).Scale;

    internal void SetScale(PatternScale? scale)
    {
        if (_isRack) return;
        _store.SetScale(TrackId, scale);
        Rebuild();
    }

    private bool RowHasNotes(int row) => _notes.Exists(n => n.Pitch == _rows[row].Pitch);

    /// <summary>Mute or unmute a row: its notes' own mute flag, so the piano roll shows it and an
    /// export plays what you hear. One undo step.</summary>
    internal void ToggleMute(int row)
    {
        if (row < 0 || row >= _rows.Count) return;
        int pitch = _rows[row].Pitch;
        bool mute = !PatternNoteEdits.RowMuted(_notes, pitch);
        _soloRestore = null;   // muting by hand ends what a solo would put back
        if (PatternNoteEdits.SetMuted(_notes, p => p == pitch, mute) > 0) Commit();
    }

    // The clip's mutes from before a solo, so un-soloing puts them back rather than unmuting
    // everything. Kept while this view lives; without it un-solo unmutes the clip's notes.
    private HashSet<(int Pitch, double Start)>? _soloRestore;

    /// <summary>Solo a row: every other note of the clip is muted; again to put them back. One undo step.</summary>
    internal void ToggleSolo(int row)
    {
        if (row < 0 || row >= _rows.Count) return;
        int pitch = _rows[row].Pitch;
        if (PatternNoteEdits.RowSoloed(_notes, pitch))
        {
            var keep = _soloRestore;
            for (int i = 0; i < _notes.Count; i++)
            {
                var n = _notes[i];
                n = n with { IsMuted = keep is not null && keep.Contains((n.Pitch, n.StartBeat)) };
                _notes[i] = n;
            }
            _soloRestore = null;
            Commit();
            return;
        }
        if (_soloRestore is null || !_notes.Exists(n => PatternNoteEdits.RowSoloed(_notes, n.Pitch)))
            _soloRestore = _notes.Where(n => n.IsMuted).Select(n => (n.Pitch, n.StartBeat)).ToHashSet();
        if (PatternNoteEdits.Solo(_notes, pitch) > 0) Commit();
    }

    /// <summary>Clear one row: every note on its pitch, on the grid or between steps. One undo step.</summary>
    internal void ClearRow(int row)
    {
        if (row < 0 || row >= _rows.Count) return;
        if (PatternNoteEdits.Clear(_notes, new[] { _rows[row].Pitch }) > 0) Commit();
    }

    // Audition one row on this track only, as the pad grid does (#307).
    private int _heldNote = -1;

    internal void Audition(int row)
    {
        ReleaseHeld();
        if (row < 0 || row >= _rows.Count) return;
        if (_track.IsAvailable) _midi.NoteOn(_track, _rows[row].Pitch, 1.0f);
        _heldNote = _rows[row].Pitch;
    }

    internal void ReleaseHeld()
    {
        if (_heldNote < 0) return;
        if (_track.IsAvailable) _midi.NoteOff(_track, _heldNote);
        _heldNote = -1;
    }

    internal void SetRowHeight(int px)
    {
        if (_settings is { } s && s.Current.PatternRowHeight != px)
        {
            s.Current.PatternRowHeight = px;
            s.Save();
        }
        Rebuild();
    }

    // ---- paging ---------------------------------------------------------------------------

    private int TotalBars => Math.Max(1, (int)Math.Ceiling(_len / BeatsPerBar - 1e-9));
    private int PageCount => Math.Max(1, (int)Math.Ceiling(_len / _pageBeats - 1e-9));

    // Show as many whole bars as keep the finest row's steps at least MinStepW wide. When not
    // even one bar fits (a narrow detached window at 1/32T), a page holds whole beats instead,
    // so steps never shrink past MinStepW.
    private void FitPage()
    {
        double w = _laneCtl.Bounds.Width;
        int beats = TotalBars * BeatsPerBar;
        if (w > 1 && _lane.Count > 0)
        {
            double stepsPerBeat = 1 / _lane.Min(r => r.Res.Beats);
            int fitBeats = (int)Math.Floor(w / (MinStepW * stepsPerBeat));
            beats = fitBeats >= BeatsPerBar
                ? Math.Min(fitBeats / BeatsPerBar, TotalBars) * BeatsPerBar
                : Math.Max(1, fitBeats);
        }
        int pages = PageCount;
        bool changed = beats != _pageBeats;
        _pageBeats = beats;
        // The clip may have got shorter under a page past its new end: clamp on every fit.
        int page = Math.Clamp(_page, 0, PageCount - 1);
        if (changed || page != _page || pages != PageCount)
        {
            _page = page;
            RebuildHeaderBar();
        }
        ApplyPage();
    }

    private void ApplyPage()
    {
        double start = _page * _pageBeats;
        double beats = PageCount == 1 ? _len : _pageBeats;
        _laneCtl.PageStart = _ruler.PageStart = start;
        _laneCtl.PageBeats = _ruler.PageBeats = beats;
        _laneCtl.ClipLength = _ruler.ClipLength = _len;
        _ruler.BeatsPerBar = BeatsPerBar;
        _laneCtl.InvalidateVisual();
        _ruler.InvalidateVisual();
    }

    private void SetPage(int page)
    {
        _page = Math.Clamp(page, 0, PageCount - 1);
        ApplyPage();
        RebuildHeaderBar();
    }

    // ---- build ----------------------------------------------------------------------------

    private void Rebuild()
    {
        ReleaseHeld();
        ReadNotes();
        _len = Length();
        _builtBpb = BeatsPerBar;
        BuildRows();

        _lane.Clear();
        foreach (var row in _rows) _lane.Add(MakeLaneRow(row, ChooseResolution(row.Pitch)));
        _laneCtl.StepHeight = StepHeight;
        _laneCtl.Rows = _lane.ToArray();

        _headers.Clear();
        Content = _isRack && _rows.Count == 0 ? EmptyState() : Body();
        for (int i = 0; i < _rows.Count && i < _headers.Count; i++)
            _headers[i].SetMuteSolo(RowHasNotes(i), PatternNoteEdits.RowMuted(_notes, _rows[i].Pitch), PatternNoteEdits.RowSoloed(_notes, _rows[i].Pitch));
        FitPage();
        ApplyPage();
        UpdateSummary();
    }

    private Control EmptyState()
        => new Border
        {
            Background = NotaPalette.BgSunken,
            Child = new StackPanel
            {
                Spacing = 6,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = Loc.T("pattern.no_pads_loaded"), FontSize = NotaType.Body, Foreground = NotaPalette.TextSecondary, HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = Loc.T("pattern.drop_samples_on_the_drum"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, HorizontalAlignment = HorizontalAlignment.Center },
                },
            },
        };

    private Control Body()
    {
        var names = new StackPanel();
        for (int i = 0; i < _rows.Count; i++)
        {
            var h = new PatternRowHeader(this, i, _rows[i], _lane[i].Res, _lane[i].Res.StepCount(_len), Hues(_rows[i]).Solid,
                                         _laneCtl.RowPitch);
            _headers.Add(h);
            names.Children.Add(h);
        }
        if (!_isRack) names.Children.Add(AddRowButton());

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{HeaderW},*") };
        Grid.SetColumn(_laneCtl, 1);
        _laneCtl.VerticalAlignment = VerticalAlignment.Top;
        if (_laneCtl.Parent is Panel old) old.Children.Remove(_laneCtl);
        grid.Children.Add(names);
        grid.Children.Add(_laneCtl);
        var scroll = new ScrollViewer
        {
            Content = grid,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };

        var header = HeaderBar();
        var ruler = RulerRow();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(ruler, Dock.Top);
        return new DockPanel { LastChildFill = true, Background = NotaPalette.BgSunken, Children = { header, ruler, scroll } };
    }
}
