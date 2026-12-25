// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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

    private readonly PatternClip _clip = new();
    private List<PatternRow> _rows = new();
    private readonly List<LaneRow> _lane = new();
    // The step size each row shows in this clip, by pitch. Detection runs once per row when the
    // clip opens (or on request); rebuilding for a rename or a new row height keeps the choice.
    private readonly Dictionary<int, StepResolution> _chosen = new();
    private bool _isRack;
    private int _foldedRows;   // rows of this track the scale hides
    private List<DrumPad> _pads = new();
    private double _len => _clip.Length;
    private int _builtBpb;
    private int _page, _pageBeats = 4;   // a page is whole bars, or whole beats when one bar is too fine to fit
    private double _pageAt;              // the beat the picked page starts on: other page sizes keep it on screen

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
    /// repaint; rebuilds when the pads, the clip length or the meter changed. A change made
    /// elsewhere ends a gesture, so it cannot write over that change; only a recording's new notes
    /// let it go on, over them.</summary>
    public void Reload(bool recordingRefresh = false)
    {
        if (_announcing) return;   // our own write, already on screen
        bool rack = IsDrumRack();
        bool rebuild = rack != _isRack || (rack && !SamePads(DrumPads.Scan(_track.Rack)))
            || Math.Abs(Length() - _len) > 1e-9 || _builtBpb != BeatsPerBar;
        var notes = _getNotes();
        if (rebuild || !_clip.Holds(notes)) _laneCtl.ClipChanged(goOn: recordingRefresh && !rebuild);
        else if (_laneCtl.Busy) return;
        if (rebuild) { Rebuild(); return; }
        _clip.Load(notes, _len);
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
            if (state.Rows is null) { state.Rows = PatternRows.Seed(_clip.Notes); state.RowsSeeded = true; }
            // A scale folds the rows to its notes; the others stay stored (and keep their notes).
            var scale = state.Scale;
            _rows = PatternRows.FromStored(state.Rows, _trackColor).Where(r => scale is null || scale.Contains(r.Pitch)).ToList();
            _foldedRows = state.Rows.Count - _rows.Count;
        }
    }

    private LaneRow MakeLaneRow(PatternRow row, StepResolution res)
    {
        var (solid, wash, now) = Hues(row);
        return new LaneRow { Res = res, Cells = _clip.Cells(row.Pitch, res), Solid = solid, Wash = wash, WashNow = now };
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
        var res = ResolutionDetector.Choose(_store.Remembered(TrackId, pitch), _clip.Starts(pitch), _store.LastPicked);
        _chosen[pitch] = res;
        return res;
    }

    private void RefreshCells()
    {
        for (int i = 0; i < _rows.Count && i < _lane.Count; i++)
            _lane[i].Cells = _clip.Cells(_rows[i].Pitch, _lane[i].Res);
        ShowMuteSolo();
        _laneCtl.InvalidateVisual();
        UpdateSummary();
    }

    private void ShowMuteSolo()
    {
        foreach (var h in _headers) h.SetMuteSolo(_clip.HasNotes(h.Pitch), _clip.Muted(h.Pitch), _clip.Soloed(h.Pitch));
    }

    private void Commit(bool live = false)
    {
        var arr = _clip.Notes.ToArray();
        if (live && _setNotesLive is not null) _setNotesLive(arr); else _setNotes(arr);
        RefreshCells();
        _announcing = true;
        try { Changed?.Invoke(); }
        finally { _announcing = false; }
    }

    private bool _announcing;

    // ---- IPatternLaneHost --------------------------------------------------------------------

    public bool PaintStep(int row, int step, bool on, bool live, float velocity = PatternNoteEdits.DefaultVelocity)
    {
        if (row < 0 || row >= _rows.Count || !_clip.Paint(_rows[row].Pitch, _lane[row].Res, step, on, velocity)) return false;
        Commit(live);
        return true;
    }

    public void SetStepVelocity(int row, int step, float velocity, bool live, bool addWhenEmpty)
    {
        if (row < 0 || row >= _rows.Count) return;
        _clip.SetVelocity(_rows[row].Pitch, _lane[row].Res, step, velocity, addWhenEmpty);
        Commit(live);
    }

    public void AccentStep(int row, int step)
    {
        if (row < 0 || row >= _rows.Count) return;
        _clip.Accent(_rows[row].Pitch, _lane[row].Res, step);
        Commit();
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
    //
    // A header names its row by pitch: a row's place in the grid changes with the pads and the scale.

    private int RowAt(int pitch) => _rows.FindIndex(r => r.Pitch == pitch);

    internal void SetRowResolution(int pitch, StepResolution res)
    {
        int row = RowAt(pitch);
        if (row < 0) return;
        _store.SetResolution(TrackId, pitch, res);
        _chosen[pitch] = res;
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

    internal void DetectRow(int pitch)
    {
        if (RowAt(pitch) is >= 0 and var row) SetRowResolution(pitch, ResolutionDetector.Detect(_clip.Starts(pitch)) ?? _lane[row].Res);
    }

    internal void RenameRow(PatternRow row, string? name)
    {
        _store.Rename(TrackId, row.Pitch, name, row.FromPad);
        Rebuild();
    }

    internal void RepitchRow(int from, int to)
    {
        if (_isRack || RowAt(from) < 0 || to is < 0 or > 127) return;
        if (!_store.Repitch(TrackId, from, to))
        {
            Status?.Invoke(Loc.F("pattern.pitch_taken", PatternRows.NoteName(to)));
            return;
        }
        if (_chosen.Remove(from, out var moved)) _chosen[to] = moved;
        if (_clip.Repitch(from, to)) Commit();
        Rebuild();
    }

    internal void RemoveRow(int pitch)
    {
        if (_isRack || RowAt(pitch) < 0) return;
        _store.RemoveRow(TrackId, pitch);
        _chosen.Remove(pitch);   // a row added later on this pitch starts fresh, not on the removed row's size
        if (_clip.Clear(pitch)) Commit();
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
        foreach (int p in PatternNoteEdits.Unmapped(_clip.Notes, AllRowPitches()).Pitches) _store.AddRow(TrackId, p);
        Rebuild();
    }

    private void ClearPattern()
    {
        if (_clip.Clear(RowPitches())) Commit();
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

    // Each of these is one undo step.
    internal void ToggleMute(int pitch) { if (_clip.ToggleMute(pitch)) Commit(); }
    internal void ToggleSolo(int pitch) { if (_clip.ToggleSolo(pitch)) Commit(); }
    internal void ClearRow(int pitch) { if (_clip.Clear(pitch)) Commit(); }

    // Audition one row on this track only, as the pad grid does (#307).
    private int _heldNote = -1;

    internal void Audition(int pitch)
    {
        ReleaseHeld();
        if (_track.IsAvailable) _midi.NoteOn(_track, pitch, 1.0f);
        _heldNote = pitch;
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
        int page = Math.Clamp((int)(_pageAt / beats + 1e-9), 0, PageCount - 1);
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
        _pageAt = _page * _pageBeats;
        ApplyPage();
        RebuildHeaderBar();
    }

    // ---- build ----------------------------------------------------------------------------

    private void Rebuild()
    {
        ReleaseHeld();
        // The rows are built anew: a name being typed goes with its row, not with the field.
        foreach (var h in _headers) if (h.TakeName() is { } name) _store.Rename(TrackId, h.Pitch, name, _isRack);
        _clip.Load(_getNotes(), Length());
        _builtBpb = BeatsPerBar;
        BuildRows();

        _lane.Clear();
        foreach (var row in _rows) _lane.Add(MakeLaneRow(row, ChooseResolution(row.Pitch)));
        _laneCtl.StepHeight = StepHeight;
        _laneCtl.Rows = _lane.ToArray();

        _headers.Clear();
        Content = _isRack && _rows.Count == 0 ? EmptyState() : Body();
        ShowMuteSolo();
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
            var h = new PatternRowHeader(this, _rows[i], _lane[i].Res, _lane[i].Res.StepCount(_len), Hues(_rows[i]).Solid,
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
