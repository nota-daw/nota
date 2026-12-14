// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Presentation;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ArrangementView
{
    // ---- lanes ------------------------------------------------------------
    private sealed partial class LaneControl : Control, IAutoRows, IValueEntryHost
    {
        private readonly ArrangementView _o;
        private readonly AutoEditor _auto;   // automation mode (M9-A3), shared with the footer's return rows
        public LaneControl(ArrangementView o)
        {
            _o = o;
            ClipToBounds = true;
            _auto = new AutoEditor(o, this);
            ValueEntry.AttachHost(this, menu: false);   // the right-press below shows the menu
        }

        // ⌥-click an audio clip's ADSR handle to type its stage (specs/035); one engine edit each.
        // The clip is found again by id on every read: a commit reloads the lane's clips.
        public IReadOnlyList<ValueField>? FieldsAt(Point p)
        {
            if (_o._automationMode || HitAdsr(p) is not { } ah) return null;
            int trackId = ah.track.Id, index = ah.clip.ClipIndex;
            ClipVM? Clip() => _o._tracks.FirstOrDefault(t => t.Id == trackId)?.Clips.FirstOrDefault(c => c.ClipIndex == index);
            var fs = ClipAdsrKit.Fields(ah.handle, () => Clip()?.Adsr ?? ah.clip.Adsr,
                a => { if (Clip() is { } c) CommitAdsr(trackId, c, a); }, ah.clip.LengthBeats, () => _o._engine?.Transport.Bpm ?? 120);
            _adsrFields = (trackId, index, ah.handle, fs);
            return fs;
        }
        private (int track, int clip, AdsrHandle handle, IReadOnlyList<ValueField> fields)? _adsrFields;   // the handle last asked about

        public Rect AnchorOf(ValueField field)
        {
            if (_adsrFields is not { } af) return default;
            int row = _o._tracks.FindIndex(t => t.Id == af.track);
            if (row < 0 || _o._tracks[row].Clips.FirstOrDefault(c => c.ClipIndex == af.clip) is not { } clip) return default;
            var f = AdsrFrameOf(clip, row); var a = clip.Adsr.Fit(clip.LengthBeats);
            var at = af.handle switch
            {
                AdsrHandle.Attack => ClipAdsrKit.AttackPt(f, a),
                AdsrHandle.Release => ClipAdsrKit.ReleasePt(f, a),
                _ => ClipAdsrKit.DecayPt(f, a),
            };
            return ValueEntry.Near(at, Bounds.Size);
        }

        public IReadOnlyList<ValueField> AllFields => _adsrFields?.fields ?? [];

        // The scrolling track rows, as the automation editor sees them.
        Control IAutoRows.Owner => this;
        int IAutoRows.RowAtY(double y) => _o.RowAtY(y);
        TrackVM IAutoRows.TrackAt(int i) => _o._tracks[i];
        int IAutoRows.IndexOf(TrackVM t) => _o._tracks.IndexOf(t);
        double IAutoRows.Top(int i) => _o.RowTop(i);
        double IAutoRows.Height(int i) => _o.ClipAreaHeightAt(i);
        bool IAutoRows.Editable(int i) => !_o.IsSlimRowAt(i);   // a slim group bar has no room for an envelope
        (int lo, int hi) IAutoRows.VisibleRange => _o.VisibleRowRange();

        public bool IsEditingPoint => _auto.IsEditingPoint;   // M9-C/D: don't clobber a hand-edit

        private enum Drag { None, Move, TrimL, TrimR, Loop, Slip, StretchL, StretchR }
        private Drag _drag;
        private int _dragTrackId, _dragClipIndex;
        private ClipVM? _dragClip;
        private double _grabBeat, _origStart, _origLen;
        private double _originalLoopOffset;
        private bool IsStretching => IsStretch(_drag);
        private static bool IsStretch(Drag mode) => mode is Drag.StretchL or Drag.StretchR;

        // Live-resize waveform preview (point 2): full-material peaks + the committed play
        // window [S0,S1] in that material's domain, captured at drag start. Drawing maps
        // each timeline beat through the committed anchor to a material point, so a resize
        // reveals/hides the REAL audio instead of squashing the fixed window peaks.
        private float[]? _rpPeaks, _rpRms;
        private int _rpCount;
        private double _rpMTotal, _rpS0, _rpS1;   // material total + committed window (frames for unwarped, beats for warped)
        private bool _rpWarped;
        private int _rpTrack, _rpClip;
        private float[]? _rpDetail;                // the lane's visible material at one bucket per pixel (#299)
        private float[]? _rpDetailRms;
        private int _rpDetailCount;
        private readonly WaveformPainter _painter = new();
        private double _rpDetailM0, _rpDetailM1;
        private const double EdgePx = 6;
        private const double LoopCornerHeight = 12;

        // ADSR handles on audio clips (shown on hover / selection). A drag previews on the
        // ClipVM and commits one engine edit (one undo step) on release.
        private AdsrHandle _adsrDrag;
        private ClipVM? _adsrClip;
        private int _adsrTrackId;
        private ClipAdsrSettings _adsrStart;
        private double _adsrAnchorBeat, _adsrAnchorLevel;
        private Point _adsrPress;
        private int _adsrHoverTrack = -1, _adsrHoverClip = -1;
        private AdsrHandle _adsrHoverHandle;
        private static readonly Cursor HandCursor = new(StandardCursorType.Hand);

        // The clip's ADSR frame: its span sideways, the content area (under the colour band) for level.
        private AdsrFrame AdsrFrameOf(ClipVM c, int row)
        {
            double top = RowTop(row) + 2 + BandH, bottom = RowTop(row) + RowH(row) - 2;
            double right = _o.BeatToX(c.StartBeat + c.LengthBeats);
            return new AdsrFrame(_o.BeatToX(c.StartBeat), right,
                                 top + 4, bottom - 3, c.LengthBeats, LoopCornerOf(right, row));
        }

        private Rect LoopCornerOf(double right, int row)
            => new(right - EdgePx, RowTop(row) + RowH(row) - LoopCornerHeight, EdgePx, LoopCornerHeight);

        // The ADSR handle under p on an audio clip (lanes view, not automation).
        private (TrackVM track, ClipVM clip, int row, AdsrHandle handle)? HitAdsr(Point p)
        {
            int row = _o.RowAtY(p.Y);
            if (row < 0 || _o._tracks[row].IsInstrument || _o._tracks[row].IsGroup) return null;
            var t = _o._tracks[row];
            foreach (var c in t.Clips)
            {
                if (c.IsMidi) continue;
                var h = ClipAdsrKit.Hit(p, AdsrFrameOf(c, row), c.Adsr);
                if (h != AdsrHandle.None) return (t, c, row, h);
            }
            return null;
        }

        // Press-pending: a clip was pressed but the 4px drag threshold isn't crossed yet, so
        // it's still a potential click (select / narrow selection), not a drag (req 2.3/2.12).
        private bool _pending;
        private Point _pressPos;
        private Drag _pendingMode;             // Move / TrimL / TrimR chosen at press
        private ClipVM? _pendingClip;
        private int _pendingTrackId, _pendingClipIndex;
        private double _pendingGrabBeat;
        private bool _pendingWasSelected;      // grabbed clip already in the multi-selection
        private KeyModifiers _pendingMods;     // the press's modifiers: ⌥-click bypasses a group Link (specs/076)
        private Point _lastPos;                // last pointer position (drag-tooltip anchor)

        // Clip-edge resize hover: which edge (if any) a resize would grab, so it's
        // clear whether a drag will move or resize (and which side).
        private int _hoverEdgeTrack = -1, _hoverEdgeClip = -1;
        private Drag _hoverEdge = Drag.None;
        private static readonly Cursor ArrowCursor = new(StandardCursorType.Arrow);
        private static readonly Cursor ResizeCursor = new(StandardCursorType.SizeWestEast);
        private bool _resizeCursorOn;

        // Group move (drag a clip that's part of the multi-selection → move all).
        private List<(int track, int clip, ClipVM vm, double origStart, int origRow)>? _groupMove;
        private bool _copyDrag;
        private bool _copyDestinationValid;
        // The group-move clips a group Link added (specs/076): they follow the time shift but stay
        // on their own tracks, and a drop onto new tracks leaves them be.
        private readonly HashSet<(int track, int clip)> _groupPartners = new();
        private bool IsPartner((int track, int clip, ClipVM vm, double origStart, int origRow) m) => _groupPartners.Contains((m.track, m.clip));
        // Trim / resize of a linked clip: its selected partners, previewed with it (specs/076).
        // Hidden ones (a folded inner group's tracks) have no ClipVM: edited from engine data, not previewed.
        // The other clips a trim drag resizes: a linked clip's partners (specs/076), or every
        // other clip of a multi-selection whose member was grabbed (#604). Each keeps its own
        // edges and takes the grabbed edge's shift; Start/Len are the live preview (also for
        // clips on hidden rows, which have no VM).
        private sealed class TrimTarget
        {
            public int Track, Clip;
            public bool Midi;
            public ClipVM? Vm;
            public double OrigStart, OrigLen, Start, Len;
        }
        private List<TrimTarget> _trimPartners = new();
        // Selected clips on rows not shown (a folded group's tracks): they take the move's time shift.
        private List<(int track, int clip, double origStart)> _groupHidden = new();
        private double _grabOrigStart;   // grabbed clip's original start (delta reference)
        private int _grabRow;            // grabbed clip's row (vertical delta reference)
        private int _moveRowDelta;       // rows to shift the group (instrument→instrument only)
        // Held below the last track (#301): each source track gets a new track like it, shown
        // as ghost rows under the lanes; the ids are the sources, top to bottom.
        private List<int>? _newTrackSources;

        // Audio clip → instrument (see ArrangementView.ClipDrag): the grabbed clip, the
        // sample-taking instrument row it's held over (-1 none: a plain move), and the press
        // a drag out of the arrangement starts its sample drag from.
        private ClipVM? _grabClip;
        private int _grabTrackId;
        private int _loadRow = -1;
        private PointerPressedEventArgs? _pressArgs;
        private bool _dragOutTried;
        private List<double> _snapTargets = new();   // neighbour clip edges + markers (magnetic snap, 2.4)

        // Rubber-band on empty lane space. Plain drag = clip marquee (select whole clips);
        // Shift+drag = time-range selection (req 1.2). Decided at press by _emptyTimeMode.
        private bool _marqueeArmed;      // pressed on empty space; may become a drag
        private Point _marqueePress;     // press point (control coords)
        private bool _rangeActive;       // the drag crossed the threshold → a band is live
        private bool _emptyTimeMode;     // Shift held at press → author a time range, not a marquee
        private Rect? _marquee;          // live clip-marquee rect (null unless a marquee drag)
        private int _shiftClipTrack = -1, _shiftClipIndex = -1;   // Shift-armed over a clip → click falls back to rectangular clip-select
        private const double DragThreshold = 4;

        /// <summary>A clip drag / trim, marquee, time-range or envelope edit is in progress:
        /// Follow must not scroll the lanes out from under it (#105).</summary>
        public bool IsGesturing => _drag != Drag.None || _marquee is not null || _auto.IsActive || _takeSwipe is not null;
        private double RowTop(int i) => _o.RowTop(i);
        private double RowH(int i) => _o.ClipAreaHeightAt(i);
        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
            => _o.HandleLaneWheel(e, e.GetPosition(this).X);

        private (TrackVM track, ClipVM clip)? HitTest(Point p, out double beat)
        {
            beat = _o.XToBeat(p.X);
            int ti = _o.RowAtY(p.Y);
            if (ti < 0 || p.Y >= RowTop(ti) + RowH(ti)) return null;   // below the clip area: take lanes
            var t = _o._tracks[ti];
            foreach (var c in t.Clips)
                if (beat >= c.StartBeat && beat <= c.StartBeat + c.LengthBeats)
                    return (t, c);
            return null;
        }

        // Row seams (specs/015): the thin band on a track row's bottom edge resizes the row —
        // checked before clips, trims and automation so the band always means "resize".
        private static readonly Cursor RowResizeCursor = new(StandardCursorType.SizeNorthSouth);
        private bool _rowSeamCursorOn;

        private bool RowSeamPressed(PointerPressedEventArgs e)
        {
            var pt = e.GetCurrentPoint(this);
            if (!pt.Properties.IsLeftButtonPressed) return false;
            int row = _o.RowSeamAtY(pt.Position.Y);
            if (row < 0) return false;
            int trackId = _o._tracks[row].Id;
            e.Handled = true;
            if (e.ClickCount == 2) { _o.ResetRowHeight(trackId); return true; }
            _o.BeginRowResize(trackId, pt.Position.Y, e.KeyModifiers);
            e.Pointer.Capture(this);
            return true;
        }

        // Hover over a row seam owns the cursor; leaving it hands the cursor back.
        private bool RowSeamHover(Point pos)
        {
            bool on = _o.RowSeamAtY(pos.Y) >= 0;
            if (on == _rowSeamCursorOn) return on;
            _rowSeamCursorOn = on;
            _resizeCursorOn = false;   // the clip-edge cursor state restarts from Arrow
            Cursor = on ? RowResizeCursor : ArrowCursor;
            return on;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (RowSeamPressed(e)) return;
            if (TakeLanePressed(e)) return;
            if (_o._automationMode) { _auto.AutoPointerPressed(e); return; }
            var pt = e.GetCurrentPoint(this);
            var hit = HitTest(pt.Position, out double beat);

            if (pt.Properties.IsRightButtonPressed)
            {
                if (FieldsAt(pt.Position) is { Count: > 0 } adsr) ValueEntry.ShowMenu(this, adsr);
                else if (hit is { } h) ShowClipMenu(h.track.Id, h.clip, beat);
                else ShowLaneMenu(pt.Position, beat);
                return;
            }

            if (hit is not { } hh)
            {
                // Double-click empty space on an instrument track's lane → new MIDI clip there;
                // on a group's lane → the group's devices in the Detail panel, as on its header (#490).
                if (e.ClickCount == 2)
                {
                    int ti = _o.RowAtY(pt.Position.Y);
                    if (ti >= 0 && _o._tracks[ti].IsGroup)
                    {
                        int gid = _o._tracks[ti].Id;
                        if (_o.SelTrackId != gid) _o.Select(gid, -1);
                        _o.TrackDevicesRequested?.Invoke(gid);
                        return;
                    }
                    if (ti >= 0 && _o._tracks[ti].IsInstrument)
                    {
                        _o.AddMidiClipAt(_o._tracks[ti].Id, beat);
                        return;
                    }
                }
                // Empty space: arm a rubber-band. Plain drag selects clips (marquee); Shift+drag
                // authors a time range; a plain click (no drag) moves the playhead (on release).
                _marqueeArmed = true;
                _marqueePress = pt.Position;
                _rangeActive = false;
                _emptyTimeMode = (e.KeyModifiers & KeyModifiers.Shift) != 0;
                _marquee = null;
                _shiftClipTrack = -1; _shiftClipIndex = -1;
                e.Pointer.Capture(this);
                InvalidateVisual();
                return;
            }

            // ADSR handle: double-click resets its stage, a press starts a handle drag. Checked
            // before the edge trims so the top corners belong to attack/release (as in Ableton).
            if (HitAdsr(pt.Position) is { } ah)
            {
                if (e.ClickCount == 2)
                {
                    CommitAdsr(ah.track.Id, ah.clip, ClipAdsrKit.Reset(ah.handle, ah.clip.Adsr.Fit(ah.clip.LengthBeats)));
                    return;
                }
                bool alone = _o.IsPickedAlone(ah.track.Id, ah.clip.ClipIndex);   // picked alone (⌥-click)
                _o.Select(ah.track.Id, ah.clip.ClipIndex, linked: !alone && !ArrangementView.IsLinkBypass(e.KeyModifiers));
                _adsrDrag = ah.handle;
                _adsrClip = ah.clip;
                _adsrTrackId = ah.track.Id;
                _adsrStart = ah.clip.Adsr.Fit(ah.clip.LengthBeats);
                (_adsrAnchorBeat, _adsrAnchorLevel) = ClipAdsrKit.Anchor(ah.handle, _adsrStart, ah.clip.LengthBeats);
                _adsrPress = pt.Position;
                _lastPos = pt.Position;
                e.Pointer.Capture(this);
                InvalidateVisual();
                return;
            }

            Drag mode = ClipEdgeAt(hh.track, hh.clip, pt.Position, e.KeyModifiers);
            if (e.ClickCount == 2 && !IsStretch(mode))
            {
                // Keep the selection in sync with the opened editor (without firing
                // the select→Devices path), so the Clip tab targets this clip.
                _o.SelTrackId = hh.track.Id;
                _o.SelClipIndex = hh.clip.ClipIndex;
                _o.RestoreNarrowed(hh.track.Id, hh.clip.ClipIndex);
                _o.OnClipDoubleClicked(hh.track.Id, hh.clip.ClipIndex, hh.clip.IsMidi);
                return;
            }

            if (mode == Drag.None) mode = Drag.Move;
            bool primary = ArrangementView.IsPrimaryDown(e.KeyModifiers);
            bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            // Shift over a clip: arm a time-range rubber-band (like empty space) so a drag
            // authors a range even when it starts on top of a clip. A plain click (no drag)
            // falls back to the rectangular clip selection from the anchor (req 1.1.3).
            if (mode == Drag.Move && !primary && !shift && (e.KeyModifiers & KeyModifiers.Alt) != 0
                && hh.clip.ArrangementLoop is not null)
                mode = Drag.Slip;
            if (shift && !(primary && mode == Drag.Move))
            {
                _marqueeArmed = true;
                _marqueePress = pt.Position;
                _rangeActive = false;
                _emptyTimeMode = true;
                _marquee = null;
                _shiftClipTrack = hh.track.Id; _shiftClipIndex = hh.clip.ClipIndex;
                e.Pointer.Capture(this);
                InvalidateVisual();
                return;
            }

            if (primary && mode != Drag.Move)
            {
                _o.ToggleSelect(hh.track.Id, hh.clip.ClipIndex);
                return;
            }

            // Arm a press-pending: whether this becomes a drag (move/trim) or a click
            // (select / narrow selection) is decided once the 4px threshold is crossed.
            _pending = true;
            _pressPos = pt.Position;
            _pendingMode = mode;
            _pendingClip = hh.clip;
            _pendingTrackId = hh.track.Id;
            _pendingClipIndex = hh.clip.ClipIndex;
            _pendingGrabBeat = beat;
            _pendingWasSelected = _o.IsSelected(hh.track.Id, hh.clip.ClipIndex);
            _pendingMods = e.KeyModifiers;
            _pressArgs = e;
            _dragOutTried = false;
            e.Pointer.Capture(this);
            InvalidateVisual();
        }

        // Snapshot start + row of every selected clip so the group moves rigidly.
        private void BeginGroupMove(int grabTrackId, double grabbedStart, double grabBeat)
        {
            _drag = Drag.Move;
            _grabBeat = grabBeat;
            _grabOrigStart = grabbedStart;
            _moveRowDelta = 0;
            _groupMove = new List<(int, int, ClipVM, double, int)>();
            _groupPartners.Clear();
            _groupHidden = new();
            // Grabbing a clip the link added (another clip's partner) swaps their roles (specs/076): the
            // grabbed one is picked and its matches become its partners. Clips picked by hand — a
            // marquee, ⌘A, ⌘-click — stay picked.
            int grabIdx = _grabClip?.ClipIndex ?? -1;
            bool grabIsPartner = grabIdx >= 0 && _o.IsLinkedPartner(grabTrackId, grabIdx);
            var grabMatches = grabIsPartner ? new HashSet<(int, int)>(_o.MatchesOf(grabTrackId, grabIdx)) : new HashSet<(int, int)>();
            for (int r = 0; r < _o._tracks.Count; r++)
            {
                var t = _o._tracks[r];
                if (t.Id == grabTrackId) _grabRow = r;
                foreach (var c in t.Clips)
                    if (_o.IsSelected(t.Id, c.ClipIndex))
                    {
                        _groupMove.Add((t.Id, c.ClipIndex, _copyDrag ? c.CopyForPreview(IsLinkedCopyDrag) : c, c.StartBeat, r));
                        bool grabbed = t.Id == grabTrackId && c.ClipIndex == grabIdx;
                        if (!grabbed && (grabMatches.Contains((t.Id, c.ClipIndex)) || _o.IsLinkedPartner(t.Id, c.ClipIndex)))
                            _groupPartners.Add((t.Id, c.ClipIndex));
                    }
            }
            if (_o._engine?.Tracks is { } tracks)
            {
                var shown = new HashSet<(int, int)>(_groupMove.Select(m => (m.track, m.clip)));
                foreach (var s in _o.Selection)
                    if (!shown.Contains(s) && tracks.TryGetClipSnapshot(s.track, s.clip, out var ci))
                        _groupHidden.Add((s.track, s.clip, ci.StartBeat));
            }
            // Magnetic-snap targets: every other clip's edges + markers (exclude the group).
            _snapTargets = _o.SnapTargets(new HashSet<(int, int)>(_groupMove.Select(m => (m.track, m.clip))));
        }

        // Vertical shift is allowed only when every dragged clip lands on a track of
        // the same type (instrument→instrument or audio→audio); else stay horizontal.
        private int ClampRowDelta(int delta)
        {
            if (delta == 0 || _groupMove is null) return 0;
            foreach (var m in _groupMove)
            {
                if (!_copyDrag && IsPartner(m)) continue;   // a linked partner keeps its track on move
                int tr = m.origRow + delta;
                if (tr < 0 || tr >= _o._tracks.Count) return 0;
                if (_copyDrag && _o._tracks[tr].IsGroup) return 0;
                if (_o._tracks[tr].IsInstrument != _o._tracks[m.origRow].IsInstrument) return 0;
            }
            return delta;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            if (_o.IsRowResizing) { _o.UpdateRowResize(e.GetPosition(this).Y); return; }
            if (_takeSwipe is not null) { TakeSwipeMoved(e); return; }
            if (e.GetCurrentPoint(this).Properties is { IsLeftButtonPressed: false, IsRightButtonPressed: false }
                && RowSeamHover(e.GetPosition(this))) return;
            if (_o._automationMode) { _auto.AutoPointerMoved(e); return; }
            var pos = e.GetPosition(this);
            _lastPos = pos;
            _lastMods = e.KeyModifiers;

            if (_adsrDrag != AdsrHandle.None && _adsrClip is { } ac)
            {
                double dx = pos.X - _adsrPress.X, dy = pos.Y - _adsrPress.Y;
                if (_adsrDrag == AdsrHandle.AttackOrSustain)
                {
                    if (Math.Abs(dx) < 3 && Math.Abs(dy) < 3) return;
                    _adsrDrag = ClipAdsrKit.Resolve(_adsrDrag, dx, dy);
                    (_adsrAnchorBeat, _adsrAnchorLevel) = ClipAdsrKit.Anchor(_adsrDrag, _adsrStart, ac.LengthBeats);
                }
                int row = _o._tracks.FindIndex(t => t.Id == _adsrTrackId);
                if (row < 0) return;
                var f = AdsrFrameOf(ac, row);
                double beat = _adsrAnchorBeat + dx / Math.Max(1e-9, _o._pixelsPerBeat);
                double level = _adsrAnchorLevel - dy / Math.Max(1, f.Bottom - f.Top);
                ac.Adsr = ClipAdsrKit.Drag(_adsrDrag, _adsrStart, beat, level, ac.LengthBeats);
                InvalidateVisual();
                return;
            }

            if (_marqueeArmed)
            {
                if (_rangeActive || Math.Abs(pos.X - _marqueePress.X) >= DragThreshold
                                 || Math.Abs(pos.Y - _marqueePress.Y) >= DragThreshold)
                {
                    _rangeActive = true;
                    if (_emptyTimeMode)
                    {
                        // Shift+drag authors a time-range live: snap both edges (Alt bypasses),
                        // extend across rows vertically (req 1.2.1/1.2.2).
                        double a = _o.SnapMaybe(_o.XToBeat(_marqueePress.X), e.KeyModifiers);
                        double b = _o.SnapMaybe(_o.XToBeat(pos.X), e.KeyModifiers);
                        int rowA = Math.Max(0, _o.RowAtYClamped(_marqueePress.Y));
                        int rowB = Math.Max(0, _o.RowAtYClamped(pos.Y));
                        _o.SetTimeSelection(a, b, rowA, rowB);
                    }
                    else
                    {
                        // Plain drag = clip marquee (normalised; drag can go up/left).
                        _marquee = new Rect(
                            Math.Min(_marqueePress.X, pos.X), Math.Min(_marqueePress.Y, pos.Y),
                            Math.Abs(pos.X - _marqueePress.X), Math.Abs(pos.Y - _marqueePress.Y));
                    }
                }
                InvalidateVisual();
                return;
            }

            // Promote a press-pending to a real drag once the threshold is crossed (req 2.3);
            // below the threshold it stays a click and the model is never touched.
            if (_pending)
            {
                if (Math.Abs(pos.X - _pressPos.X) < DragThreshold && Math.Abs(pos.Y - _pressPos.Y) < DragThreshold)
                    return;
                _pending = false;
                if (_pendingMode == Drag.Move)
                {
                    _copyDrag = ArrangementView.IsPrimaryDown(_pendingMods);
                    // Grabbing an already-selected clip moves the whole group; otherwise the
                    // clip becomes the sole selection first (req 2.1/2.2).
                    if (!_pendingWasSelected) _o.Select(_pendingTrackId, _pendingClipIndex);
                    _grabClip = _pendingClip; _grabTrackId = _pendingTrackId;
                    BeginGroupMove(_pendingTrackId, _pendingClip!.StartBeat, _pendingGrabBeat);
                }
                else if (IsStretch(_pendingMode))
                {
                    var clip = _pendingClip!;
                    if (clip.ArrangementLoop is not null || clip.SharesSource)
                    {
                        _o.StatusMessage?.Invoke(clip.ArrangementLoop is not null
                            ? Loc.T("arrangement.lane_control.stretch_looped_midi")
                            : Loc.T("arrangement.lane_control.stretch_linked_midi"));
                        e.Pointer.Capture(null);
                        return;
                    }
                    if (!_pendingWasSelected) _o.Select(_pendingTrackId, _pendingClipIndex, linked: false);
                    BeginEdgeDrag(clip);
                    _snapTargets = _o.SnapTargets(new HashSet<(int, int)> { (_dragTrackId, _dragClipIndex) });
                }
                else
                {
                    // A trim acts on its clip — and on a linked group, on the clips paired with it (specs/076).
                    // A clip picked alone (⌥-click) stays alone. Grabbing the edge of a clip in a
                    // multi-selection trims every selected clip by the same amount and keeps the
                    // selection (#604).
                    bool group = _pendingWasSelected && _o.SelectionCount > 1;
                    if (!group)
                    {
                        bool alone = _o.IsPickedAlone(_pendingTrackId, _pendingClipIndex);
                        _o.Select(_pendingTrackId, _pendingClipIndex, linked: !alone);
                    }
                    var tracks = _o._engine?.Tracks;
                    var others = group
                        ? _o.Selection.Where(p => p != (_pendingTrackId, _pendingClipIndex)).ToList()
                        : _o.SelectedPartnersOf(_pendingTrackId, _pendingClipIndex);
                    _trimPartners = new();
                    foreach (var (pt, pc) in _pendingMode is Drag.Loop or Drag.Slip ? Enumerable.Empty<(int, int)>() : others)
                    {
                        if (tracks is null || !tracks.TryGetClipSnapshot(pt, pc, out var pci)) continue;
                        _trimPartners.Add(new TrimTarget
                        {
                            Track = pt, Clip = pc, Midi = pci.Kind == ClipKind.Midi, Vm = _o.FindClipVM(pt, pc),
                            OrigStart = pci.StartBeat, OrigLen = pci.LengthBeats, Start = pci.StartBeat, Len = pci.LengthBeats,
                        });
                    }
                    BeginEdgeDrag(_pendingClip!);
                    var dragged = new HashSet<(int, int)> { (_pendingTrackId, _pendingClipIndex) };
                    foreach (var p in _trimPartners) dragged.Add((p.Track, p.Clip));
                    _snapTargets = _o.SnapTargets(dragged);
                    if (_dragClip is { IsMidi: false } && _drag is Drag.TrimL or Drag.TrimR) CaptureResizePreview(_dragTrackId, _dragClipIndex);   // real-audio resize preview (point 2)
                }
            }

            if (_drag == Drag.None) { if (!UpdateAdsrHover(pos)) UpdateEdgeHover(pos, e.KeyModifiers); return; }
            // An audio clip pulled out of the arrangement becomes a sample drag.
            if (_drag == Drag.Move && !_copyDrag && _groupMove is not null && !_dragOutTried && _grabClip is { IsMidi: false }
                && e.GetPosition(_o) is var op && (op.X < 0 || op.Y < 0 || op.X > _o.Bounds.Width || op.Y > _o.Bounds.Height))
            {
                _ = DragOutAsync();
                return;
            }
            EnsureAutoScroll();
            UpdateActiveDrag(pos, e.KeyModifiers);
        }

        private void BeginEdgeDrag(ClipVM clip)
        {
            _drag = _pendingMode;
            _dragTrackId = _pendingTrackId;
            _dragClipIndex = _pendingClipIndex;
            _dragClip = clip;
            _origStart = clip.StartBeat;
            _origLen = clip.LengthBeats;
            _grabBeat = _pendingGrabBeat;
            _originalLoopOffset = clip.ArrangementLoop?.Offset ?? 0;
        }

        // Apply a move/resize drag to the preview at the given pointer position + modifiers.
        // Split out so the autoscroll timer can re-run it after nudging the view (req 2.10).
        private void UpdateActiveDrag(Point pos, KeyModifiers mods)
        {
            double beat = _o.XToBeat(pos.X);

            if (_drag == Drag.Move && _groupMove is not null)
            {
                // Snap by the grabbed clip (Alt bypasses; magnetic to neighbours), then shift
                // the whole group by the same delta.
                double snappedStart = Math.Max(0, _o.SnapMagnetic(_grabOrigStart + (beat - _grabBeat), mods, _snapTargets));
                double delta = snappedStart - _grabOrigStart;
                if (_copyDrag)
                {
                    PreviewCopy(pos, delta);
                    return;
                }
                foreach (var m in _groupMove) m.vm.StartBeat = Math.Max(0, m.origStart + delta);
                // Vertical: how many rows to shift (instrument→instrument only).
                int targetRow = Math.Max(0, _o.RowAtYClamped(pos.Y));
                _moveRowDelta = ClampRowDelta(targetRow - _grabRow);
                // Over a sample-taking instrument row an audio clip loads there on release
                // instead of moving, so the group rests at home meanwhile.
                int hoverRow = _o.RowAtY(pos.Y);
                SetLoadRow(_grabClip is { IsMidi: false } && hoverRow != _grabRow && _o.TakesSample(hoverRow) ? hoverRow : -1);
                if (_loadRow >= 0)
                {
                    foreach (var m in _groupMove) m.vm.StartBeat = m.origStart;
                    _moveRowDelta = 0;
                }
                SetNewTrackRows(_loadRow < 0 && _o._tracks.Count > 0 && pos.Y >= _o.RowsHeight);
                if (_newTrackSources is not null) _moveRowDelta = 0;
                InvalidateVisual();
                return;
            }

            if (_dragClip is null) return;
            // Alt chooses stretch at pointer-down. The Arrangement snap setting still applies.
            if (IsStretching) mods &= ~KeyModifiers.Alt;
            double d = beat - _grabBeat;
            switch (_drag)
            {
                case Drag.Slip:
                    if (_dragClip.ArrangementLoop is { } loop)
                    {
                        double delta = _o.SnapMagnetic(beat, mods, _snapTargets) - _grabBeat;
                        double period = loop.End - loop.Begin;
                        double phase = (_originalLoopOffset - delta) % period;
                        _dragClip.ArrangementLoop = (loop.Begin, loop.End, phase < 0 ? phase + period : phase);
                    }
                    break;
                case Drag.Loop:
                case Drag.TrimR:
                case Drag.StretchR:
                    double newEnd = _o.SnapMagnetic(_origStart + _origLen + d, mods, _snapTargets);
                    _dragClip.LengthBeats = Math.Max(MinTrimLen(_origLen), newEnd - _dragClip.StartBeat);
                    double dEnd = _dragClip.StartBeat + _dragClip.LengthBeats - (_origStart + _origLen);
                    foreach (var p in _trimPartners) { p.Start = p.OrigStart; p.Len = Math.Max(MinTrimLen(p.OrigLen), p.OrigLen + dEnd); ShowTrim(p); }
                    break;
                case Drag.TrimL:
                case Drag.StretchL:
                    double ns = Math.Clamp(_o.SnapMagnetic(_origStart + d, mods, _snapTargets), 0, _origStart + _origLen - MinTrimLen(_origLen));
                    _dragClip.StartBeat = ns;
                    _dragClip.LengthBeats = IsStretching
                        ? Math.Max(MinTrimLen(_origLen), (_origStart + _origLen) - ns)
                        : (_origStart + _origLen) - ns;
                    double dStart = ns - _origStart;
                    foreach (var p in _trimPartners)
                    {
                        double end = p.OrigStart + p.OrigLen;
                        p.Start = Math.Clamp(p.OrigStart + dStart, 0, end - MinTrimLen(p.OrigLen));
                        p.Len = end - p.Start;
                        ShowTrim(p);
                    }
                    break;
            }
            InvalidateVisual();
        }

        // A trim leaves a clip at least a quarter beat long — or as long as it already was, for
        // a shorter piece (a split near a clip's start): growing it then, never shrinking it
        // past its own length, and never a clamp whose upper bound falls below 0 (#604 review).
        private static double MinTrimLen(double origLen) => Math.Min(0.25, origLen);

        private static void ShowTrim(TrimTarget p)
        {
            if (p.Vm is not { } v) return;
            v.StartBeat = p.Start;
            v.LengthBeats = p.Len;
        }

        // --- autoscroll near the viewport edges during a drag (req 2.10) --------
        private DispatcherTimer? _autoScroll;
        private KeyModifiers _lastMods;
        private void EnsureAutoScroll()
        {
            if (_autoScroll is not null) { if (!_autoScroll.IsEnabled) _autoScroll.Start(); return; }
            _autoScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _autoScroll.Tick += (_, _) => AutoScrollTick();
            _autoScroll.Start();
        }
        private void AutoScrollTick()
        {
            // Only clip move/resize drags autoscroll; anything else stops the timer.
            if (_drag is not (Drag.Move or Drag.TrimL or Drag.TrimR or Drag.Loop or Drag.Slip) && !IsStretching)
            {
                _autoScroll?.Stop();
                return;
            }
            const double zone = 40;                 // logical px from an edge where scrolling kicks in
            double w = Bounds.Width;
            double depth = _lastPos.X < zone ? -(zone - _lastPos.X)
                         : _lastPos.X > w - zone ? (_lastPos.X - (w - zone))
                         : 0;
            if (depth == 0) return;
            // Beats/tick scales with how deep into the edge the cursor is (0.3..~2 beats).
            double beats = Math.Sign(depth) * Math.Clamp(Math.Abs(depth) / zone, 0.15, 1.0) * 2.0;
            _o.ScrollByBeats(beats);
            UpdateActiveDrag(_lastPos, _lastMods);   // the clip follows the newly-scrolled view
        }

        private void PreviewCopy(Point pos, double delta)
        {
            if (_groupMove is not { Count: > 0 } group) return;
            double firstStart = group.Min(clip => clip.origStart);
            if (_groupHidden.Count > 0) firstStart = Math.Min(firstStart, _groupHidden.Min(clip => clip.origStart));
            delta = Math.Max(-firstStart, delta);
            foreach (var clip in group) clip.vm.StartBeat = clip.origStart + delta;

            int row = _o.RowAtY(pos.Y);
            int requestedDelta = row - _grabRow;
            _moveRowDelta = ClampRowDelta(requestedDelta);
            _copyDestinationValid = row >= 0 && _moveRowDelta == requestedDelta
                && (_moveRowDelta == 0 || _groupHidden.Count == 0)
                && (_moveRowDelta != 0 || Math.Abs(delta) > 1e-9);
            if (_copyDestinationValid)
            {
                _copyDestinationValid = !group.Any(copy => group.Any(source =>
                    source.origRow == copy.origRow + _moveRowDelta
                    && copy.vm.StartBeat < source.origStart + source.vm.LengthBeats - 1e-9
                    && copy.vm.StartBeat + copy.vm.LengthBeats > source.origStart + 1e-9));
            }
            InvalidateVisual();
        }

        private bool IsLinkedCopyDrag => (_pendingMods & KeyModifiers.Shift) != 0;

        private void CommitCopy()
        {
            bool copied = false;
            if (_copyDestinationValid && _groupMove is { Count: > 0 } group && _o._engine is { } engine)
            {
                var copies = group.Select(clip => new ClipPlacementMove(clip.track, clip.clip,
                    _o._tracks[clip.origRow + _moveRowDelta].Id, clip.vm.StartBeat)).ToList();
                double delta = group[0].vm.StartBeat - group[0].origStart;
                foreach (var clip in _groupHidden)
                    copies.Add(new ClipPlacementMove(clip.track, clip.clip, clip.track, clip.origStart + delta));
                var placement = copies.ToArray();
                copied = IsLinkedCopyDrag ? engine.Tracks.LinkClipBlockAt(placement) : engine.Tracks.CopyClipBlockAt(placement);
            }

            _copyDrag = false;
            _groupMove = null;
            _moveRowDelta = 0;
            _drag = Drag.None;
            _autoScroll?.Stop();
            if (copied)
            {
                _o.Refresh();
                _o.ReselectPlaced();
            }
            else InvalidateVisual();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            if (_o.IsRowResizing) { e.Pointer.Capture(null); _o.EndRowResize(); return; }
            if (_takeSwipe is not null) { TakeSwipeReleased(e); return; }
            if (_o._automationMode) { _auto.AutoPointerReleased(e); return; }

            if (_adsrDrag != AdsrHandle.None)
            {
                var clip = _adsrClip;
                var start = _adsrStart;
                _adsrDrag = AdsrHandle.None; _adsrClip = null;
                e.Pointer.Capture(null);
                if (clip is not null && !clip.Adsr.Equals(start)) CommitAdsr(_adsrTrackId, clip, clip.Adsr);
                else InvalidateVisual();
                return;
            }

            // A press that never crossed the drag threshold is a click on a clip: select it,
            // or narrow a multi-selection down to just it (req 2.2/2.12). No model change.
            if (_pending)
            {
                _pending = false;
                e.Pointer.Capture(null);
                if (ArrangementView.IsPrimaryDown(_pendingMods))
                {
                    if (IsLinkedCopyDrag) _o.ShiftSelectTo(_pendingTrackId, _pendingClipIndex);
                    else _o.ToggleSelect(_pendingTrackId, _pendingClipIndex);
                    return;
                }
                bool bypass = ArrangementView.IsLinkBypass(_pendingMods);
                // A plain click on a clip picked alone with ⌥ links it again (specs/076).
                if (!_pendingWasSelected || _o.SelectionCount > 1 || (_o.IsPickedAlone(_pendingTrackId, _pendingClipIndex) && !bypass))
                {
                    // The first click of a double-click narrows too; keep what it narrowed so the
                    // double-click can open the whole selection together (specs/029).
                    _o.RememberNarrowed(_pendingTrackId, _pendingClipIndex, _pendingWasSelected);
                    _o.Select(_pendingTrackId, _pendingClipIndex);
                }
                // ⌥-click: this clip alone, without the clips a group Link pairs it with (specs/076).
                if (bypass && (_o.SelectionCount > 1 || !_o.IsPickedAlone(_pendingTrackId, _pendingClipIndex)))
                    _o.Select(_pendingTrackId, _pendingClipIndex, linked: false);
                // Also drop the playhead where the user clicked (same as clicking empty lane) —
                // but not during playback: scrubbing off the grid is disruptive, use the ruler.
                if (_o._engine?.Transport.IsPlaying != true)
                    _o.SeekTo(_o.XToBeat(_pressPos.X));
                InvalidateVisual();
                return;
            }

            if (_marqueeArmed)
            {
                _marqueeArmed = false;
                e.Pointer.Capture(null);
                if (!_rangeActive)
                {
                    if (_shiftClipIndex >= 0)
                        _o.ShiftSelectTo(_shiftClipTrack, _shiftClipIndex);   // Shift-click on a clip: rectangular clip-select (req 1.1.3)
                    else
                    {
                        // Plain click on empty space: clear everything and move the playhead
                        // (except during playback — scrub from the ruler, not the grid). A group's
                        // lane holds no clips of its own, so a click there selects the group (#490).
                        int row = _o.RowAtY(_marqueePress.Y);
                        bool groupLane = row >= 0 && row < _o._tracks.Count && _o._tracks[row].IsGroup;
                        _o.Select(groupLane ? _o._tracks[row].Id : -1, -1);
                        _o.ClearTimeSelection();
                        if (row >= 0 && row < _o._tracks.Count) _o.FocusTrackId = _o._tracks[row].Id;
                        if (_o._engine?.Transport.IsPlaying != true)
                            _o.SeekTo(_o.XToBeat(_marqueePress.X));
                    }
                }
                else if (!_emptyTimeMode && _marquee is { } r)
                {
                    SelectInMarquee(r);   // plain drag selected whole clips
                }
                // Shift+drag already authored the live time range; nothing to commit.
                _rangeActive = false; _marquee = null;
                _shiftClipTrack = -1; _shiftClipIndex = -1;
                InvalidateVisual();
                return;
            }

            if (_copyDrag && _groupMove is not null)
            {
                UpdateActiveDrag(e.GetPosition(this), e.KeyModifiers);
                CommitCopy();
                e.Pointer.Capture(null);
                return;
            }

            if (_drag == Drag.Move && _groupMove is not null && _loadRow >= 0)
            {
                int trackId = _o._tracks[_loadRow].Id;
                var grabbed = _grabClip;
                SetLoadRow(-1);
                _groupMove = null; _drag = Drag.None; _moveRowDelta = 0;
                e.Pointer.Capture(null);
                InvalidateVisual();
                if (grabbed is not null && ClipSample(grabbed) is { } item)
                    _o.LoadClipIntoTrack(item, trackId);
                return;
            }

            if (_drag == Drag.Move && _groupMove is not null && _newTrackSources is { } sources)
            {
                var clips = _groupMove.Where(m => !IsPartner(m)).Select(m => (m.track, m.clip, m.vm.StartBeat)).ToList();
                SetNewTrackRows(false);
                _groupMove = null; _drag = Drag.None; _moveRowDelta = 0;
                e.Pointer.Capture(null);
                _o.MoveClipsToNewTracks(sources, clips);
                return;
            }

            if (_drag == Drag.Move && _groupMove is not null)
            {
                int rowDelta = _moveRowDelta;
                // Nothing actually moved (snap kept every start, no row change) → don't touch
                // the model, so a jiggle-and-release doesn't create a no-op undo step.
                bool moved = rowDelta != 0 || _groupMove.Any(m => Math.Abs(m.vm.StartBeat - m.origStart) > 1e-9);
                bool committed = false;
                Nota.Application.Editing.ClipBlockMove? move = null;
                if (_o._engine is not null && moved)
                {
                    // One atomic group move: moving the clips one by one let an early clip
                    // carve a not-yet-moved member of the group (clips vanished / got cut).
                    var moves = _groupMove.Select(m =>
                    {
                        int destRow = m.origRow + rowDelta;
                        int destTrack = (rowDelta != 0 && !IsPartner(m) && destRow >= 0 && destRow < _o._tracks.Count)
                            ? _o._tracks[destRow].Id : m.track;
                        return (m.track, m.clip, destTrack, m.vm.StartBeat);
                    }).ToList();
                    // Clips on hidden rows (a folded group's tracks, partners included) take the same
                    // time shift on their own tracks, so linked takes stay in step.
                    double shift = _grabClip is { } gcv ? gcv.StartBeat - _grabOrigStart : 0;
                    if (Math.Abs(shift) > 1e-9)
                        foreach (var h in _groupHidden) moves.Add((h.track, h.clip, h.track, Math.Max(0, h.origStart + shift)));
                    move = _o.MoveBlock(moves.ToArray());
                    committed = move is not null;
                    if (committed && _o._engine?.Tracks.LastMoveKeptDeviceAutomation == true)   // explicit hint: only Volume/Pan followed across tracks (req 8.3.4)
                        _o.StatusMessage?.Invoke(Loc.T("arrangement.moved_across_tracks_device_automation"));
                }
                _groupMove = null; _drag = Drag.None; _moveRowDelta = 0;
                e.Pointer.Capture(null);
                if (moved)
                {
                    _o.Refresh();   // also restores the preview if the engine rejected the move
                    if (committed) _o.ReselectPlaced(move);   // a move can change clip indices; ⌥-picks stay alone
                    if (move is not null) _o.RaiseClipsMoved(move);   // so can open editors' clips
                    if (committed && rowDelta != 0) _o.AnnounceSelectedTrack();   // the destination track is now the active one
                }
                else InvalidateVisual();
                return;
            }

            if (_drag == Drag.None || _dragClip is null) { _drag = Drag.None; return; }
            var tracks = _o._engine?.Tracks;
            var draggedClips = tracks?.FindById(_dragTrackId)?.Clips;
            // Skip a resize that didn't change anything (a click on the edge) — no undo step.
            bool changed = Math.Abs(_dragClip.StartBeat - _origStart) > 1e-9
                        || Math.Abs(_dragClip.LengthBeats - _origLen) > 1e-9;
            if (_drag == Drag.Slip && _dragClip.ArrangementLoop is { } slip)
            {
                changed = Math.Abs(slip.Offset - _originalLoopOffset) > 1e-9;
                if (draggedClips is not null && changed)
                    draggedClips.SetArrangementLoop(_dragClipIndex, slip.Begin, slip.End, slip.Offset,
                        _dragClip.LengthBeats, checkpoint: true);
            }
            else if (draggedClips is not null && changed && _drag == Drag.Loop)
            {
                var region = _dragClip.ArrangementLoop ?? (0.0, _origLen, 0.0);
                bool hasTiming = !_dragClip.IsMidi && draggedClips.GetAudioLoopTiming(_dragClipIndex) is not null;
                if (ShouldClearLoopAfterResize(region, hasTiming, _origLen, _dragClip.LengthBeats))
                {
                    _o.ClipSourcesChanging?.Invoke();
                    _o.OneUndoStep(() =>
                    {
                        if (_dragClip.ArrangementLoop is not null)
                            draggedClips.ClearArrangementLoop(_dragClipIndex, checkpoint: true);
                        if (_dragClip.IsMidi) draggedClips.Trim(_dragClipIndex, _dragClip.StartBeat, _dragClip.LengthBeats);
                        else draggedClips.ResizeAudio(_dragClipIndex, _dragClip.StartBeat, _dragClip.LengthBeats);
                    });
                }
                else
                {
                    draggedClips.SetArrangementLoop(_dragClipIndex, region.Item1, region.Item2, region.Item3,
                        _dragClip.LengthBeats, checkpoint: true);
                }
                _o.RaiseClipGeometryChanged(_dragTrackId, _dragClipIndex);
            }
            else if (draggedClips is not null && changed && IsStretching)
            {
                _o.ClipSourcesChanging?.Invoke();
                bool stretched = draggedClips.TryStretchMidi(_dragClipIndex, _dragClip.StartBeat, _dragClip.LengthBeats);
                if (stretched) _o.RaiseClipGeometryChanged(_dragTrackId, _dragClipIndex);
                else _o.StatusMessage?.Invoke(Loc.T("arrangement.lane_control.stretch_midi_failed"));
            }
            else if (tracks is not null && changed)
            {
                // Audio clips resize the grid-relative way: warped clips (or unwarped clips
                // dragged past their source) stretch, otherwise trim — the engine picks.
                // MIDI clips trim as before. A linked clip's partners get the same edges, all
                // in one undo step (specs/076).
                var targets = new List<(int track, int clip, bool midi, double start, double len, double origLen)>
                    { (_dragTrackId, _dragClipIndex, _dragClip.IsMidi, _dragClip.StartBeat, _dragClip.LengthBeats, _origLen) };
                foreach (var p in _trimPartners) targets.Add((p.Track, p.Clip, p.Midi, p.Start, p.Len, p.OrigLen));
                // Several clips of one track: a grown edge may reach the next selected clip, so
                // the clip whose grown edge leads goes first and nothing is carved before it
                // is resized (ends: latest first; starts: earliest first).
                bool growsRight = _drag == Drag.TrimR;
                targets.Sort((a, b) => growsRight ? b.start.CompareTo(a.start) : a.start.CompareTo(b.start));
                _o.ClipSourcesChanging?.Invoke();
                _o.OneUndoStep(() =>
                {
                    foreach (var (track, clip, midi, start, len, origLen) in targets)
                    {
                        if (tracks.FindById(track)?.Clips is not { } targetClips) continue;
                        bool hasTiming = !midi && targetClips.GetAudioLoopTiming(clip) is not null;
                        if (growsRight && ShouldClearLoopAfterResize(targetClips.GetArrangementLoop(clip), hasTiming, origLen, len))
                            targetClips.ClearArrangementLoop(clip, checkpoint: true);
                        if (midi) targetClips.Trim(clip, start, len);
                        else targetClips.ResizeAudio(clip, start, len);
                    }
                });
                // An editor open on these clips still holds the pre-drag geometry.
                foreach (var t in targets) _o.RaiseClipGeometryChanged(t.track, t.clip);
            }
            _trimPartners = new();
            _drag = Drag.None;
            _dragClip = null;
            _rpPeaks = null;   // drop the resize-preview peaks
            e.Pointer.Capture(null);
            if (changed) _o.Refresh(); else InvalidateVisual();
        }

        // Esc / lost pointer capture / lost window focus: abandon any in-progress gesture with
        // NO model change (the model is only touched on release), restoring the live preview
        // from the engine snapshot (req 1.2.6 / 2.11 / 7.9).
        internal bool CancelGesture()
        {
            // Only a *committed* gesture (drag/resize/range/point edit) is cancellable. A mere
            // press-pending or armed rubber-band is a click-in-progress: leave it untouched so
            // that a PointerCaptureLost fired around button-up doesn't wipe the latch before
            // OnPointerReleased turns it into a selection.
            bool active = _drag != Drag.None || _groupMove is not null || _rangeActive
                          || _auto.IsActive
                          || _adsrDrag != AdsrHandle.None
                          || _takeSwipe is not null;
            if (!active) return false;
            _copyDrag = false;
            _pending = false; _drag = Drag.None; _groupMove = null; _moveRowDelta = 0; _dragClip = null; _rpPeaks = null;
            _trimPartners = new(); _groupPartners.Clear(); _groupHidden = new();
            _takeSwipe = null; _takeMoved = false;   // an abandoned take swipe never comps
            _marqueeArmed = false; _rangeActive = false; _marquee = null; _shiftClipTrack = -1; _shiftClipIndex = -1;
            _auto.Cancel();
            _adsrDrag = AdsrHandle.None; _adsrClip = null;
            SetLoadRow(-1);
            SetNewTrackRows(false);
            _autoScroll?.Stop();
            SetResizeCursor(false);
            _o.Refresh();   // reload authoritative clip/automation positions, discarding the preview
            return true;
        }

        private void SetLoadRow(int row)
        {
            if (row == _loadRow) return;
            _loadRow = row;
            _o.SetDropTrack(row);
            _o.DwellOverTrack(row >= 0 ? _o._tracks[row].Id : -1);
            if (row >= 0) _o.StatusMessage?.Invoke(Loc.F("arrangement.lane_control.release_to_load_the_clip", _o._tracks[row].Name));
        }

        // The grabbed clip's audio as a sample file (null + a status line when it can't be).
        private BrowserItem? ClipSample(ClipVM clip)
        {
            string name = clip.Name.Length > 0 ? clip.Name : _o._tracks.Find(t => t.Id == _grabTrackId)?.Name ?? "";
            try
            {
                return _o._engine is { } engine && engine.Tracks.FindById(_grabTrackId) is { } track
                    ? ClipAudioExport.AsSample(engine.Audio, track.Clips, clip.ClipIndex, name) : null;
            }
            catch (Exception ex) { _o.StatusMessage?.Invoke(Loc.F("arrangement.lane_control.couldnt_take_the_clips_audio", ex.Message)); return null; }
        }

        // Hands the move over to a sample drag: the clip snaps back home and its audio rides
        // the browser payload, so any sample drop target takes it.
        private async System.Threading.Tasks.Task DragOutAsync()
        {
            _dragOutTried = true;
            if (_pressArgs is not { } press || _grabClip is not { } clip) return;
            if (ClipSample(clip) is not { } item) return;
            CancelGesture();
            press.Pointer.Capture(null);
            try { await BrowserView.DragItemAsync(press, item, fromClip: true); }
            finally
            {
                _pressArgs = null;
                _o.SetDropTrack(-1);
                _o.DwellOverTrack(-1);
            }
        }

        // NB: we deliberately do NOT cancel on OnPointerCaptureLost. On macOS that event fires
        // *before* OnPointerReleased on a normal button-up, so cancelling there would abort every
        // drag/resize/marquee right before it commits. External loss (alt-tab) is handled via the
        // window's Deactivated event instead (see MainWindow), and Esc cancels explicitly.

        // Select every clip whose rect intersects the marquee (across all tracks), replacing
        // the current selection.
        private void SelectInMarquee(Rect r)
        {
            var hits = new List<(int, int)>();
            for (int i = 0; i < _o._tracks.Count; i++)
            {
                double y = RowTop(i);
                if (!r.Intersects(new Rect(0, y, double.MaxValue, RowH(i)))) continue;
                foreach (var c in _o._tracks[i].Clips)
                {
                    double cx0 = _o.BeatToX(c.StartBeat);
                    double cx1 = _o.BeatToX(c.StartBeat + c.LengthBeats);
                    var clipRect = new Rect(cx0, y, Math.Max(1, cx1 - cx0), RowH(i));
                    if (r.Intersects(clipRect)) hits.Add((_o._tracks[i].Id, c.ClipIndex));
                }
            }
            _o.SetSelection(hits);
        }

        protected override void OnPointerExited(PointerEventArgs e) { _auto.ClearHover(); ClearEdgeHover(); ClearAdsrHover(); base.OnPointerExited(e); }

        // One engine edit (one undo step); an open clip editor re-reads it, the lane reloads.
        private void CommitAdsr(int trackId, ClipVM clip, ClipAdsrSettings adsr)
        {
            if (_o._engine?.Tracks is not { } tracks || tracks.FindById(trackId)?.Clips is not { } clips) return;
            // A linked clip's selected audio partners take the same shape, as one step (specs/076).
            var partners = _o.SelectedPartnersOf(trackId, clip.ClipIndex)
                .Where(p => tracks.TryGetClipSnapshot(p.track, p.clip, out var ci) && ci.Kind == ClipKind.Audio).ToList();
            _o.OneUndoStep(() =>
            {
                clips.SetAdsr(clip.ClipIndex, adsr);
                foreach (var p in partners) tracks.FindById(p.track)?.Clips.SetAdsr(p.clip, adsr);
            });
            _o.RaiseClipGeometryChanged(trackId, clip.ClipIndex);
            foreach (var p in partners) _o.RaiseClipGeometryChanged(p.track, p.clip);
            _o.Refresh();
        }

        // Hover over audio clips: which clip shows its ADSR handles, and which handle is hot.
        // Returns true while a handle is under the pointer (it then owns the cursor).
        private bool UpdateAdsrHover(Point pos)
        {
            int ht = -1, hc = -1; var hh = AdsrHandle.None;
            if (HitAdsr(pos) is { } a) { ht = a.track.Id; hc = a.clip.ClipIndex; hh = a.handle; }
            else if (HitTest(pos, out _) is { } c && !c.clip.IsMidi) { ht = c.track.Id; hc = c.clip.ClipIndex; }
            if (ht != _adsrHoverTrack || hc != _adsrHoverClip || hh != _adsrHoverHandle)
            {
                _adsrHoverTrack = ht; _adsrHoverClip = hc; _adsrHoverHandle = hh;
                InvalidateVisual();
            }
            if (hh == AdsrHandle.None)
            {
                if (ReferenceEquals(Cursor, HandCursor)) Cursor = ArrowCursor;
                return false;
            }
            ClearEdgeHover();
            Cursor = HandCursor;
            return true;
        }

        private void ClearAdsrHover()
        {
            if (ReferenceEquals(Cursor, HandCursor)) Cursor = ArrowCursor;
            if (_adsrHoverTrack == -1 && _adsrHoverHandle == AdsrHandle.None) return;
            _adsrHoverTrack = -1; _adsrHoverClip = -1; _adsrHoverHandle = AdsrHandle.None;
            InvalidateVisual();
        }

        // Which edge (if any) a resize would grab at `pos` — mirrors the press logic so
        // the highlight matches what a drag would do. Updates the resize cursor.
        private Drag ClipEdgeAt(TrackVM track, ClipVM clip, Point pos, KeyModifiers mods)
        {
            double x0 = _o.BeatToX(clip.StartBeat);
            double x1 = _o.BeatToX(clip.StartBeat + clip.LengthBeats);
            bool stretch = clip.IsMidi && (mods & KeyModifiers.Alt) != 0
                && (mods & KeyModifiers.Shift) == 0 && !ArrangementView.IsPrimaryDown(mods);
            if (stretch)
            {
                double left = pos.X - x0, right = x1 - pos.X;
                if (Math.Min(left, right) <= EdgePx) return left <= right ? Drag.StretchL : Drag.StretchR;
            }
            if (x1 - pos.X <= EdgePx)
            {
                int row = _o.RowAtY(pos.Y);
                if (row >= 0 && _o._tracks[row] == track && LoopCornerOf(x1, row).Contains(pos))
                    return Drag.Loop;
            }
            if (pos.X - x0 <= EdgePx) return Drag.TrimL;
            return x1 - pos.X <= EdgePx ? Drag.TrimR : Drag.None;
        }

        private void UpdateEdgeHover(Point pos, KeyModifiers mods)
        {
            var hit = HitTest(pos, out _);
            var edge = Drag.None; int et = -1, ec = -1;
            if (hit is { } h)
            {
                edge = ClipEdgeAt(h.track, h.clip, pos, mods);
                if (edge != Drag.None) { et = h.track.Id; ec = h.clip.ClipIndex; }
            }
            SetResizeCursor(edge != Drag.None);
            if (edge == _hoverEdge && et == _hoverEdgeTrack && ec == _hoverEdgeClip) return;
            _hoverEdge = edge; _hoverEdgeTrack = et; _hoverEdgeClip = ec;
            InvalidateVisual();
        }

        private void ClearEdgeHover()
        {
            SetResizeCursor(false);
            if (_hoverEdge == Drag.None && _hoverEdgeTrack == -1) return;
            _hoverEdge = Drag.None; _hoverEdgeTrack = -1; _hoverEdgeClip = -1;
            InvalidateVisual();
        }

        private void SetResizeCursor(bool on)
        {
            if (on == _resizeCursorOn) return;
            _resizeCursorOn = on;
            Cursor = on ? ResizeCursor : ArrowCursor;
        }

        // A small inline rename popup (Enter commits, Esc cancels) anchored at the pointer.
        private void PromptRename(string current, Action<string> commit)
        {
            var box = new TextBox { Text = current, Width = 170, FontSize = 11 };
            var flyout = new Flyout { Content = box, Placement = PlacementMode.Pointer };
            box.KeyDown += (_, ke) =>
            {
                if (ke.Key == Key.Enter) { commit(box.Text ?? ""); flyout.Hide(); ke.Handled = true; }
                else if (ke.Key == Key.Escape) { flyout.Hide(); ke.Handled = true; }
            };
            flyout.ShowAt(this);
            Dispatcher.UIThread.Post(() => { box.SelectAll(); box.Focus(); }, DispatcherPriority.Input);
        }

        private void EditLinkedGroup(int trackId, int clipIndex, bool makeUnique)
        {
            if (_o._engine?.Tracks is not { } tracks || tracks.FindById(trackId)?.Clips is not { } clips) return;
            ulong sourceId = clips.GetSourceId(clipIndex);
            if (sourceId == 0) return;

            var members = new List<(int track, int clip)>();
            for (int i = 0; i < tracks.Count; ++i)
            {
                if (!tracks.TryGetSnapshot(i, out var track) || tracks.At(i)?.Clips is not { } trackClips) continue;
                for (int clip = 0; clip < track.ClipCount; ++clip)
                    if (trackClips.GetSourceId(clip) == sourceId)
                        members.Add((track.Id, clip));
            }

            if (makeUnique)
                _o.MakeClipsUnique(members);
            else
                _o.SetSelection(members);
        }

        private bool ApplyLoopSettings(int trackId, int clipIndex, double begin, double end, double offset, double duration)
        {
            if (_o._engine?.Tracks.FindById(trackId)?.Clips.SetArrangementLoop(clipIndex, begin, end, offset, duration, checkpoint: true)
                != true) return false;
            _o.Refresh();
            _o.RaiseClipGeometryChanged(trackId, clipIndex);
            return true;
        }

        private void ShowLoopSettings(int trackId, ClipVM clip)
        {
            var loop = clip.ArrangementLoop ?? (0.0, clip.LengthBeats, 0.0);
            var form = new StackPanel { Spacing = 6, MinWidth = 220 };
            TextBox AddField(string label, double? value)
            {
                var box = new TextBox { Text = value?.ToString("G", CultureInfo.CurrentCulture) };
                Avalonia.Automation.AutomationProperties.SetName(box, label);
                form.Children.Add(new TextBlock { Text = label });
                form.Children.Add(box);
                return box;
            }

            var begin = AddField(Loc.T("arrangement.loop_source_start"), loop.Item1);
            var end = AddField(Loc.T("arrangement.loop_source_end"), loop.Item2);
            var offset = AddField(Loc.T("arrangement.loop_offset_beats"), loop.Item3);
            var repeats = AddField(Loc.T("arrangement.loop_repeat_count"), null);
            repeats.PlaceholderText = Loc.T("arrangement.loop_keep_length");
            var error = new TextBlock { IsVisible = false, TextWrapping = TextWrapping.Wrap, MaxWidth = 260 };
            form.Children.Add(error);
            var apply = new Button { Content = Loc.T("arrangement.loop_apply"), HorizontalAlignment = HorizontalAlignment.Right };
            form.Children.Add(apply);
            var flyout = new Flyout { Content = form, Placement = PlacementMode.Pointer };
            bool Read(TextBox field, out double value) =>
                double.TryParse(field.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
                && double.IsFinite(value);

            void Apply()
            {
                bool keepLength = string.IsNullOrWhiteSpace(repeats.Text);
                int count = 0;
                if (!Read(begin, out double lo) || !Read(end, out double hi) || !Read(offset, out double shift)
                    || lo < 0 || hi <= lo || (!keepLength && (!int.TryParse(repeats.Text, out count) || count <= 0)))
                {
                    error.Text = Loc.T("arrangement.loop_invalid_values");
                    error.IsVisible = true;
                    return;
                }
                double duration = keepLength ? clip.LengthBeats : (hi - lo) * count;
                if (ApplyLoopSettings(trackId, clip.ClipIndex, lo, hi, shift, duration))
                    flyout.Hide();
                else
                {
                    error.Text = Loc.T("arrangement.loop_edit_rejected");
                    error.IsVisible = true;
                }
            }

            apply.Click += (_, _) => Apply();
            form.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { Apply(); e.Handled = true; }
            };
            flyout.ShowAt(this);
            Dispatcher.UIThread.Post(() => { begin.Focus(); begin.SelectAll(); }, DispatcherPriority.Input);
        }

        // "Paste bounced audio" onto this track at `at`, or null when there's nothing to paste
        // or the track can't take it (only audio tracks can).
        private MenuItem? PasteBouncedItem(int trackId, double at)
        {
            if (!_o.CanPasteBouncedOnto(trackId)) return null;
            var mi = new MenuItem { Header = Loc.T("common.paste_bounced_audio"), Icon = MenuKit.Icon(GlyphKind.Paste), InputGesture = MenuKit.PasteBouncedKey };
            mi.Click += (_, _) => _o.RequestPasteBounced(trackId, at);
            return mi;
        }

        // Right-click on empty lane space: paste the clipboard clip (or the bounced range) here,
        // insert a MIDI clip on an instrument track, and — when the click lands inside the time
        // selection — copy / cut / duplicate / consolidate it. Always opens, so the menu never
        // silently fails to appear.
        private void ShowLaneMenu(Point pos, double beat)
        {
            int ti = _o.RowAtY(pos.Y);
            if (ti < 0) return;
            var track = _o._tracks[ti];
            int trackId = track.Id;
            bool inRange = _o.TimeSelectionCovers(trackId, beat);
            double at = _o.Snap(beat);
            var flyout = new MenuFlyout();
            var clipboard = MenuKit.ClipboardGroup(
                inRange ? () => _o.CopyTimeSelection() : null,
                inRange ? () => _o.CutTimeSelection() : null,
                () => _o.PasteClipboardAt(trackId, at),
                inRange ? () => _o.DuplicateTimeSelection() : null,
                _o.HasClipClipboard).ToList();
            if (PasteBouncedItem(trackId, at) is { } bounced) clipboard.Insert(inRange ? 3 : 1, bounced);   // right after Paste
            foreach (var mi in clipboard) flyout.Items.Add(mi);
            if (track.IsInstrument)
            {
                var insert = new MenuItem { Header = Loc.T("arrangement.lane_control.insert_midi_clip"), Icon = MenuKit.Icon(GlyphKind.Plus) };
                insert.Click += (_, _) => _o.AddMidiClipAt(trackId, beat);
                flyout.Items.Add(new Separator());
                flyout.Items.Add(insert);
            }
            if (inRange)
            {
                var consolidate = new MenuItem { Header = Loc.T("arrangement.lane_control.consolidate_selection"), Icon = MenuKit.Icon(GlyphKind.Consolidate), InputGesture = MenuKit.ConsolidateKey };
                consolidate.Click += (_, _) => _o.ConsolidateSelection();
                var dupTime = new MenuItem { Header = Loc.T("common.duplicate_time"), Icon = MenuKit.Icon(GlyphKind.Duplicate), InputGesture = MenuKit.DuplicateTimeKey };
                dupTime.Click += (_, _) => _o.DuplicateTimeInsert();
                var silence = new MenuItem { Header = Loc.T("common.insert_silence"), Icon = MenuKit.Icon(GlyphKind.Plus), InputGesture = MenuKit.InsertSilenceKey };
                silence.Click += (_, _) => _o.InsertSilenceAtTimeSelection();
                flyout.Items.Add(new Separator());
                flyout.Items.Add(consolidate);
                flyout.Items.Add(dupTime);
                flyout.Items.Add(silence);
            }
            flyout.ShowAt(this, showAtPointer: true);
        }

        private void ShowClipMenu(int trackId, ClipVM clip, double beat)
            => BuildClipMenu(trackId, clip, beat).ShowAt(this, showAtPointer: true);

        // The clip menu (spec 034): header (the clip, or the count of a multi-selection) →
        // rename → edits → audio conversions → Session → clipboard → delete.
        internal MenuFlyout BuildClipMenu(int trackId, ClipVM clip, double beat)
        {
            double at = _o.Snap(beat);
            int idx = clip.ClipIndex;
            // Copy/Cut/Duplicate/Delete act on the whole selection when the clicked clip is
            // part of a multi-selection; otherwise they collapse to just this clip.
            void EnsureSelected() { if (!_o.IsSelected(trackId, idx)) _o.Select(trackId, idx); }
            bool inGroup = _o.IsSelected(trackId, idx) && _o.Selection.Count > 1;
            var flyout = new MenuFlyout();

            var track = _o._tracks.FirstOrDefault(v => v.Id == trackId);
            var header = inGroup
                ? MenuKit.Header(Loc.Plural("arrangement.lane_control.clips", _o.Selection.Count), null, "")
                : MenuKit.Header(clip.Name.Length > 0 ? clip.Name : Loc.T("common.clip"),
                                 track is null ? null : TrackBrush(track.ColorIndex), clip.IsMidi ? Loc.T("arrangement.lane_control.midi_clip") : Loc.T("arrangement.lane_control.audio_clip"));

            var rename = MenuKit.Item(Loc.T("common.rename"), GlyphKind.Edit,
                () => PromptRename(clip.Name, s => { _o._engine?.Tracks.FindById(trackId)?.Clips.SetName(idx, s); _o.Refresh(); }));

            var edits = new List<Control>
            {
                MenuKit.Item(Loc.T("arrangement.lane_control.split_here"), GlyphKind.Split, () => { if (_o.SplitLinkedAt(new[] { (trackId, idx) }, at)) { _o.Refresh(); _o.ClipsSplit?.Invoke(); } }, MenuKit.SplitKey),
            };
            edits.Add(MenuKit.Item(Loc.T("arrangement.loop_settings"), GlyphKind.Cycle,
                () => ShowLoopSettings(trackId, clip)));
            if (clip.ArrangementLoop is { } loop && loop.Offset != 0)
                edits.Add(MenuKit.Item(Loc.T("arrangement.loop_reset_offset"), GlyphKind.Cycle,
                    () => ApplyLoopSettings(trackId, idx, loop.Begin, loop.End, 0, clip.LengthBeats)));
            if (clip.ArrangementLoop is null && _o.TimeSelectionCovers(trackId, beat))
            {
                double begin = Math.Max(0, _o._timeSelStart - clip.StartBeat);
                double end = Math.Min(clip.LengthBeats, _o._timeSelEnd - clip.StartBeat);
                if (end > begin)
                    edits.Add(MenuKit.Item(Loc.T("arrangement.loop_from_range"), GlyphKind.Cycle,
                        () => ApplyLoopSettings(trackId, idx, begin, end, 0, clip.LengthBeats)));
            }

            if (HasMultipleLoopOccurrences(clip))
                edits.Add(MenuKit.Item(Loc.T("arrangement.lane_control.make_repeat_unique"), GlyphKind.ChainLink, () =>
                {
                    _o.ClipSourcesChanging?.Invoke();
                    if (_o._engine?.Tracks.FindById(trackId)?.Clips.MakeLoopOccurrenceUnique(idx, beat) is int occurrence && occurrence >= 0)
                    {
                        _o.Refresh();
                        _o.Select(trackId, occurrence, linked: false);
                    }
                }));
            if (clip.SharesSource)
            {
                edits.Add(MenuKit.Item(Loc.T("arrangement.select_linked_clips"), GlyphKind.ChainLink,
                    () => EditLinkedGroup(trackId, idx, makeUnique: false)));
                edits.Add(MenuKit.Item(Loc.T("arrangement.make_linked_clips_unique"), GlyphKind.ChainLink,
                    () => EditLinkedGroup(trackId, idx, makeUnique: true)));
            }
            if (clip.SharesSource)
                edits.Add(MenuKit.Item(Loc.T("arrangement.lane_control.make_unique"), GlyphKind.ChainLink, () =>
                {
                    _o.MakeClipsUnique([(trackId, idx)]);
                }));
            if (!clip.IsMidi)
                edits.Add(MenuKit.Item(Loc.T("arrangement.lane_control.fade_at_splits"), GlyphKind.Split, () =>
                {
                    EnsureSelected();
                    _o.StatusMessage?.Invoke(_o.FadeSelectedSplits()
                        ? Loc.T("arrangement.lane_control.faded_the_splits")
                        : Loc.T("arrangement.lane_control.select_audio_clips_that"));
                }));
            // Reverse (audio only): non-destructive, so the label reflects the clicked clip.
            if (!clip.IsMidi && _o._engine?.Tracks.FindById(trackId)?.Clips is { } trackClips
                && trackClips.TryGetAudioClipInfo(idx, out var rai))
                edits.Add(MenuKit.Item(rai.Reversed ? "Un-reverse" : Loc.T("common.reverse"), GlyphKind.Reverse,
                    () => { EnsureSelected(); _o.ToggleSelectedClipsReverse(); }));
            // Consolidate: a right-click inside the time selection acts on that range; otherwise
            // on the multi-selection's span, or just this clip (bakes its edits into one clip).
            bool inRange = _o.TimeSelectionCovers(trackId, beat);
            string consolidateLabel = inRange ? Loc.T("arrangement.lane_control.consolidate_selection")
                : clip.ArrangementLoop is not null ? Loc.T("arrangement.consolidate_loops") : Loc.T("common.consolidate");
            edits.Add(MenuKit.Item(consolidateLabel, GlyphKind.Consolidate,
                () => { if (!inRange) EnsureSelected(); _o.ConsolidateSelection(); }, MenuKit.ConsolidateKey));
            // Clip deactivate (key 0): the label reflects the clicked clip's current state.
            edits.Add(MenuKit.Item(clip.Active ? Loc.T("arrangement.lane_control.deactivate") : Loc.T("arrangement.lane_control.activate"), GlyphKind.Bypass,
                () => { EnsureSelected(); _o.ToggleSelectedClipsActive(); }, MenuKit.ActivateKey));
            // Loop the current selection (or just this clip if nothing is selected).
            edits.Add(MenuKit.Item(Loc.T("arrangement.loop_selection"), GlyphKind.Cycle, () =>
            {
                if (!_o.LoopSelection())
                    _o.SetLoopRegion(clip.StartBeat, clip.StartBeat + clip.LengthBeats);
            }, MenuKit.LoopKey));
            // Several MIDI clips selected: open them together in the Clip editor (specs/029).
            if (clip.IsMidi && inGroup && _o.SelectedMidiClips().Count >= 2)
                edits.Add(MenuKit.Item(Loc.T("arrangement.lane_control.edit_selected_clips_together"), GlyphKind.Edit, () => _o.EditSelectedClipsRequested?.Invoke()));

            // Audio clip → stems (AI model) and → MIDI: Convert / Slice to a new MIDI track.
            var audio = new List<Control>();
            if (!clip.IsMidi)
            {
                audio.Add(MenuKit.Item(Loc.T("arrangement.lane_control.separate_stems"), GlyphKind.Stems, () => _o.SeparateStemsRequested?.Invoke(trackId, idx)));
                var convert = MenuKit.Item(Loc.T("arrangement.lane_control.convert"), GlyphKind.Arrow);
                MenuItem ConvItem(string header, ClipConvertMode mode)
                    => MenuKit.Item(header, null, () => _o.ConvertClipRequested?.Invoke(trackId, idx, mode));
                // Melody / Harmony are only offered on the AI model: the DSP fallback's results
                // are much worse and the user couldn't tell which one ran. Without the model the
                // menu offers to download it instead (the menu is built on open, so installing
                // it brings the items back without a restart).
                bool canTranscribe = _o.CanTranscribe?.Invoke() != false;
                if (canTranscribe)
                {
                    convert.Items.Add(ConvItem(Loc.T("arrangement.lane_control.melody_to_new_midi_track"), ClipConvertMode.Melody));
                    convert.Items.Add(ConvItem(Loc.T("arrangement.lane_control.harmony_to_new_midi_track"), ClipConvertMode.Harmony));
                }
                convert.Items.Add(ConvItem(Loc.T("arrangement.lane_control.drums_to_new_midi_track"), ClipConvertMode.Drums));
                convert.Items.Add(ConvItem(Loc.T("arrangement.lane_control.slice_to_new_midi_track"), ClipConvertMode.Slice));
                if (!canTranscribe)
                {
                    convert.Items.Add(new Separator());
                    convert.Items.Add(MenuKit.Item(Loc.T("arrangement.lane_control.get_the_ai_model_for"), null, () => _o.TranscriptionModelRequested?.Invoke()));
                }
                audio.Add(convert);
            }

            // M5-6: copy the clip selection into session slots — the first scene row where it
            // fits (⌘⇧C), or from a chosen scene down.
            var session = new List<Control>();
            if (_o._engine?.Session is { } clipSession)
            {
                session.Add(MenuKit.Item(Loc.T("arrangement.lane_control.copy_to_session"), GlyphKind.Grid, () => { EnsureSelected(); _o.CopySelectionToSession(); }, MenuKit.CopyToOtherViewKey));
                var toScene = MenuKit.Item(Loc.T("arrangement.lane_control.copy_to_scene"), GlyphKind.Grid);
                for (int s = 0; s < clipSession.SceneCount; s++)
                {
                    int sc = s;
                    string name = clipSession.GetSceneName(sc);
                    toScene.Items.Add(MenuKit.Item(name.Length > 0 ? $"{sc + 1} · {name}" : Loc.F("arrangement.lane_control.scene", sc + 1), null,
                        () => { EnsureSelected(); _o.CopySelectionToSession(sc); }));
                }
                session.Add(toScene);
            }

            // Inside the time selection, Copy / Cut / Duplicate act on the range (like ⌘C / ⌘X / ⌘D).
            var clipboard = MenuKit.ClipboardGroup(
                inRange ? () => _o.CopyTimeSelection() : () => { EnsureSelected(); _o.CopySelectedClip(); },
                inRange ? () => _o.CutTimeSelection() : () => { EnsureSelected(); _o.CutSelectedClip(); },
                () => _o.PasteClipboardAt(trackId, at),
                inRange ? () => _o.DuplicateTimeSelection() : () => { EnsureSelected(); _o.DuplicateSelectedClip(); },
                _o.HasClipClipboard).Cast<Control>().ToList();
            if (PasteBouncedItem(trackId, at) is { } bounced) clipboard.Insert(3, bounced);

            var del = MenuKit.Danger(Loc.T("common.delete"), GlyphKind.Trash, () =>
            {
                if (inGroup) _o.DeleteSelectedClips();
                else
                {
                    _o.RemovingClips([trackId], () => _o._engine?.Tracks.FindById(trackId)?.Clips.Remove(idx));
                    _o.Select(-1, -1);
                    _o.Refresh();
                }
            }, MenuKit.DeleteKey);

            // Locate ▸ In browser / In Finder: the file the audio came from (spec 092, #581).
            var locate = new List<Control>();
            if (!inGroup && !clip.IsMidi && _o.Locate is { } hooks
                && _o._engine?.Tracks.FindById(trackId)?.Clips is { } locateClips
                && locateClips.TryGetAudioClipInfo(idx, out var lai))
                locate.Add(LocateMenu.Build(hooks, lai.SampleId));

            MenuKit.AddGroups(flyout.Items, new Control[] { header }, new Control[] { rename }, locate, edits, audio, session,
                              clipboard, new Control[] { del });
            return flyout;
        }

        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;

            // Only paint the rows the viewport actually shows (vertical culling) — the render
            // re-runs on scroll, so off-screen tracks skip their fill/clip/waveform work.
            var (rLo, rHi) = _o.VisibleRowRange();

            // Lane backgrounds + separators.
            for (int i = rLo; i <= rHi; i++)
            {
                double y = RowTop(i), rh = RowH(i);
                // A group row reads as chrome between its children, not as another lane.
                ctx.FillRectangle(_o.IsSlimRowAt(i) ? GroupLaneBg : (i & 1) == 0 ? LaneBgA : LaneBgB,
                    new Rect(0, y, w, rh));
                // A group's lane carries the same 16% tint of its colour as its header (new look;
                // 0.59.2's classic lanes have none — specs/094).
                if (_o._tracks[i].IsGroup && !_o.ClassicHeaders) ctx.FillRectangle(TrackTint(_o._tracks[i].ColorIndex, 0.16), new Rect(0, y, w, rh));
                ctx.DrawLine(BeatPen, new Point(0, y + rh), new Point(w, y + rh));
            }
            if (_o._tracks.Count == 0)
                ctx.FillRectangle(LaneBgA, new Rect(0, 0, w, h));

            // Selected-track highlight: a soft brass wash + bright top/bottom edges
            // so the selection reads across the whole grid, not just the header.
            for (int i = rLo; i <= rHi; i++)
            {
                if (_o._tracks[i].Id != _o.SelTrackId) continue;
                double sy = RowTop(i);
                ctx.FillRectangle(SelWash, new Rect(0, sy, w, RowH(i)));
            }

            // Browser drag-over: wash the lane the drop would land on (its edge is drawn
            // last, over the clips, so a full lane still reads as the target).
            if (_o.DropTrackIndex >= 0 && _o.DropTrackIndex < _o._tracks.Count)
                ctx.FillRectangle(DropWash, new Rect(0, RowTop(_o.DropTrackIndex), w, RowH(_o.DropTrackIndex)));

            // Vertical grid: the snap grid's lines at this zoom — what you see is what you snap to.
            _o.DrawGrid(ctx, w, h);

            // Clips: a tinted body under a 2px colour band, with the name drawn only where a
            // run of clips starts (design 1a) so a repeating pattern reads as one block instead
            // of the same word printed twenty times. A clip being dragged to another track is
            // hidden here and shown as a translucent preview on the destination lane (below).
            for (int i = rLo; i <= rHi; i++)
            {
                double y = RowTop(i), rh = RowH(i);
                int tid = _o._tracks[i].Id;
                // Group rows carry no clips of their own: preview their descendants instead
                // (stacked mini-clips collapsed, a thin colour strip expanded).
                if (_o._tracks[i].IsGroup)
                {
                    DrawGroupLane(ctx, _o._tracks[i], y, rh, w, _o.IsGroupCollapsed(tid));
                    continue;
                }
                // One pitch scale for the whole track, so a clip an octave up reads higher
                // than its neighbour instead of every clip auto-fitting to its own notes.
                var pitches = TrackPitchRange(_o._tracks[i].Clips);
                // The recording take's row (#56): the scale includes the keys being held, so a
                // stored note doesn't jump when the held one lands; new notes animate in.
                var rp = _o.RecordPreview;
                bool take = rp is { Active: true, SessionScene: < 0 } && rp.TrackId == tid;
                if (take) pitches = WithHeld(pitches, rp!.Held);
                // A track still being filled by a background import reads as translucent.
                using (ctx.PushOpacity(_o.IsProcessingTrack(tid) ? 0.5 : 1.0))
                    foreach (var c in _o._tracks[i].Clips)
                    {
                        if (IsDraggingCrossTrack(tid, c.ClipIndex)) continue;
                        // Highlight the edge a resize would grab (hover), or the edge actively being trimmed.
                        var edgeHi = Drag.None;
                        if (_hoverEdge != Drag.None && _hoverEdgeTrack == tid && _hoverEdgeClip == c.ClipIndex) edgeHi = _hoverEdge;
                        else if ((_drag is Drag.TrimL or Drag.TrimR or Drag.Loop || IsStretching)
                                 && _dragTrackId == tid && _dragClipIndex == c.ClipIndex) edgeHi = _drag;
                        DrawClipBody(ctx, _o._tracks[i].ColorIndex, _o._tracks[i].Name, c, y, rh, _o.IsSelected(tid, c.ClipIndex), edgeHi, pitches, tid, i,
                                     take ? rp : null);
                    }
                if (take) DrawHeldNotes(ctx, rp!, _o._tracks[i].ColorIndex, y, rh, w, pitches);
                if (_o.TakesOpen(_o._tracks[i])) DrawTakeLanes(ctx, _o._tracks[i], y + rh, w);
                // Imports still decoding: a translucent placeholder whose waveform fills in.
                using (ctx.PushOpacity(0.5))
                    foreach (var c in _o.PendingClipsFor(tid))
                        DrawClipBody(ctx, _o._tracks[i].ColorIndex, _o._tracks[i].Name, c, y, rh, false, pitches: pitches);
            }

            // In-progress audio take (M-fix): audio clips only materialise on stop,
            // so draw a growing red region on every track the take records (specs/086) from
            // the take start to the playhead — otherwise recording gives no feedback.
            if (_o._engine is { } engine && engine.Recorder.AudioRecordTrackId > 0)
            {
                var recorder = engine.Recorder;
                var transport = engine.Transport;
                var recording = recorder.GetRecordingTrackIds();
                for (int i = rLo; i <= rHi; i++)
                    {
                        int rt = _o._tracks[i].Id;
                        if (Array.IndexOf(recording, rt) < 0 || engine.Tracks.FindById(rt) is not { } track) continue;
                        double ry = RowTop(i), rh = RowH(i);
                        // Loop recording punches the loop region → draw a stable box over it.
                        // Otherwise the box grows by the actual captured length (monotonic),
                        // not the playhead.
                        double rx0, rx1;
                        if (transport.LoopEnabled)
                        {
                            rx0 = _o.BeatToX(transport.LoopStart);
                            rx1 = _o.BeatToX(transport.LoopEnd);
                        }
                        else
                        {
                            rx0 = _o.BeatToX(recorder.AudioRecordStartBeat);
                            rx1 = Math.Max(rx0, _o.BeatToX(recorder.AudioRecordStartBeat + recorder.GetAudioRecordLengthBeats(track)));
                        }
                        var rr = new Rect(rx0, ry + 2, Math.Max(2, rx1 - rx0), rh - 4);
                        ctx.DrawRectangle(RecFill, RecBorder, rr, NotaRadius.ValueBarValue, NotaRadius.ValueBarValue);
                        // Live waveform of what's being captured, so the take shows real
                        // signal rather than an empty box (clips only materialise on stop).
                        DrawRecPeaks(ctx, recorder, rr, track);
                        if (rr.Width > 34)
                        {
                            var ft = new NotaFormattedText(Loc.T("arrangement.lane_control.rec"), CultureInfo.InvariantCulture,
                                FlowDirection.LeftToRight, NotaFonts.SansBold, 9, RecText);
                            Glyph.Draw(ctx, GlyphKind.Record, new Rect(rr.X + 5, rr.Y + 3 + (ft.Height - 7) / 2, 7, 7), RecText);
                            ctx.DrawText(ft, new Point(rr.X + 16, rr.Y + 3));
                        }
                    }
            }

            // The Session performance the take records (#971): its clips are written when the take
            // stops, so draw what has played so far, growing with the playhead, over what it replaces.
            if (_o._engine is { } live) DrawPassSpans(ctx, live.Session, live.Recorder, live.Tracks, rLo, rHi, w);

            // Automation overlay (M9-A3): scrim + envelope + target pill per row.
            if (_o._automationMode) _auto.DrawAutomation(ctx, w);
            _o.DrawTimeMappingGuide(ctx, w, h);

            // Cross-track drag: the dragged clips are hidden on their source lanes
            // (above) and previewed translucently on the destination lane here.
            if (_groupMove is not null && (_copyDrag ? _copyDestinationValid : _moveRowDelta != 0))
                using (ctx.PushOpacity(0.5))
                    foreach (var m in _groupMove)
                    {
                        if (!_copyDrag && IsPartner(m)) continue;   // drawn in place on its own lane
                        int destRow = m.origRow + _moveRowDelta;
                        if (destRow < 0 || destRow >= _o._tracks.Count) continue;
                        var dest = _o._tracks[destRow];
                        var pitches = TrackPitchRange(dest.Clips.Append(m.vm));
                        DrawClipBody(ctx, dest.ColorIndex, dest.Name, m.vm, RowTop(destRow), RowH(destRow), true, pitches: pitches);
                    }

            if (_groupMove is not null && _newTrackSources is { } srcs) DrawNewTrackGhosts(ctx, w, srcs);

            // Clip marquee (plain drag on empty space).
            if (_marquee is { } mq) ctx.DrawRectangle(MarqueeFill, MarqueePen, mq);

            // Time-range selection: a band across its covered rows (req 1.2).
            if (_o.HasTimeSelection)
            {
                double sx = _o.BeatToX(_o._timeSelStart), ex = _o.BeatToX(_o._timeSelEnd);
                double ty = RowTop(_o._timeSelRowLo);
                double th = RowTop(_o._timeSelRowHi + 1) - ty;
                double cx0 = Math.Max(0, sx), cx1 = Math.Min(w, ex);
                if (cx1 > cx0) ctx.FillRectangle(MarqueeFill, new Rect(cx0, ty, cx1 - cx0, th));
                if (sx >= 0 && sx <= w) ctx.DrawLine(MarqueePen, new Point(sx, ty), new Point(sx, ty + th));
                if (ex >= 0 && ex <= w) ctx.DrawLine(MarqueePen, new Point(ex, ty), new Point(ex, ty + th));
            }

            if (_o.DropTrackIndex >= 0 && _o.DropTrackIndex < _o._tracks.Count)
                ctx.DrawRectangle(null, DropEdgePen, new Rect(1, RowTop(_o.DropTrackIndex) + 1, w - 2, RowH(_o.DropTrackIndex) - 2));

            // Drag position tooltip (req 2.9): bar.beat of the grabbed clip's start, or the
            // edge being trimmed, in a small pill near the cursor.
            if (_drag != Drag.None)
            {
                double tb = _drag switch
                {
                    Drag.TrimR or Drag.Loop => (_dragClip?.StartBeat ?? 0) + (_dragClip?.LengthBeats ?? 0),
                    Drag.TrimL => _dragClip?.StartBeat ?? 0,
                    _          => _pendingClip?.StartBeat ?? 0,
                };
                string dragText = _drag == Drag.Slip && _dragClip?.ArrangementLoop is { } slip
                    ? Loc.F("arrangement.loop_offset_value", NotaNum.Str(slip.Offset, "0.###")) : _o.FormatBarBeat(tb);
                var ft = new NotaFormattedText(dragText, CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Typeface.Default, 10, TooltipText);
                double tx = Math.Clamp(_lastPos.X + 12, 6, Math.Max(6, w - ft.Width - 10));
                double ty = Math.Max(4, _lastPos.Y - 24);
                ctx.DrawRectangle(TooltipBg, null, new Rect(tx - 5, ty - 3, ft.Width + 10, ft.Height + 6), NotaRadius.SwitchValue, NotaRadius.SwitchValue);
                ctx.DrawText(ft, new Point(tx, ty));
            }

            // ADSR drag readout: the stage being edited, in time and dB.
            if (_adsrDrag is not (AdsrHandle.None or AdsrHandle.AttackOrSustain) && _adsrClip is { } adc)
            {
                var ft = new NotaFormattedText(ClipAdsrKit.Readout(_adsrDrag, adc.Adsr, _o._engine?.Transport.Bpm ?? 120), CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Typeface.Default, 10, TooltipText);
                double tx = Math.Clamp(_lastPos.X + 12, 6, Math.Max(6, w - ft.Width - 10));
                double ty = Math.Max(4, _lastPos.Y - 24);
                ctx.DrawRectangle(TooltipBg, null, new Rect(tx - 5, ty - 3, ft.Width + 10, ft.Height + 6), NotaRadius.SwitchValue, NotaRadius.SwitchValue);
                ctx.DrawText(ft, new Point(tx, ty));
            }

            // NB: the loop band + playhead are drawn on LaneOverlayControl (a hit-transparent
            // layer above the lanes) so the 30 Hz transport tick doesn't repaint this whole
            // clip/waveform surface — only the overlay's few strokes.

            // Empty-state hint.
            if (_o._tracks.Count == 0)
            {
                var ft = new NotaFormattedText(Loc.T("arrangement.lane_control.add_an_instrument_from_the"),
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 12, RulerText);
                ctx.DrawText(ft, new Point(Math.Max(12, (w - ft.Width) / 2), h / 2 - 10));
            }
        }

        // Adds one axis-aligned rectangle as its own closed figure. Batching a clip's many
        // columns/notes into a single StreamGeometry drawn once cuts thousands of per-rect
        // draw commands per clip down to one DrawGeometry call.
        private static void AddRect(StreamGeometryContext g, double x, double y, double w, double h)
        {
            g.BeginFigure(new Point(x, y), true);
            g.LineTo(new Point(x + w, y));
            g.LineTo(new Point(x + w, y + h));
            g.LineTo(new Point(x, y + h));
            g.EndFigure(true);
        }

        // Lowest/highest pitch across a track's MIDI clips, or null when there are no notes.
        private static (int lo, int hi)? TrackPitchRange(IEnumerable<ClipVM> clips)
        {
            int lo = int.MaxValue, hi = int.MinValue;
            foreach (var c in clips)
                if (c.IsMidi && c.Notes is { } notes)
                    foreach (var n in notes) { lo = Math.Min(lo, n.Pitch); hi = Math.Max(hi, n.Pitch); }
            return lo <= hi ? (lo, hi) : null;
        }

        // A track's pitch range widened to the keys held into its recording take.
        private static (int lo, int hi)? WithHeld((int lo, int hi)? range, ReadOnlySpan<RecordHeldNote> held)
        {
            if (held.IsEmpty) return range;
            int lo = range?.lo ?? int.MaxValue, hi = range?.hi ?? int.MinValue;
            foreach (var h in held) { lo = Math.Min(lo, h.Pitch); hi = Math.Max(hi, h.Pitch); }
            return (lo, hi);
        }

        // A note settling in (#56): the accent fading into the note's own ink, ease-out.
        private static IBrush AppearBrush(IBrush ink, double p)
            => RecordPreview.AppearBrush((ink as ISolidColorBrush)?.Color ?? NotaPalette.Accent.Color, p);

        // Notes still animating in, drawn one by one after the clip's batched geometry.
        private readonly List<(Rect r, double p)> _appearing = new();

        // The recording take's held notes (#56): from where each key went down to the capture
        // clock, on the take row's content area and pitch scale. Keys held since before the
        // take's clip (the count-in) sit on a faint extension of the take, not on bare lane.
        private void DrawHeldNotes(DrawingContext ctx, RecordPreview rp, int colorIndex, double y, double rowH,
                                   double w, (int lo, int hi)? pitches)
        {
            var held = rp.Held;
            if (held.IsEmpty || pitches is not { } pr) return;
            var content = new Rect(0, y + 2 + BandH, w, Math.Max(0, rowH - 4 - BandH));
            if (content.Height <= 0) return;
            double first = double.MaxValue;
            foreach (var h in held) first = Math.Min(first, h.StartBeat);
            double clipStart = rp.TakeClipIndex >= 0 ? rp.TakeClipStart : rp.NowBeat;
            if (first < clipStart)
            {
                double ex0 = _o.BeatToX(first), ex1 = _o.BeatToX(clipStart);
                var (_, _, tint, _) = ClipColors(colorIndex);
                using (ctx.PushClip(new Rect(0, y + 2, w, Math.Max(0, rowH - 4))))
                    ctx.DrawRectangle(tint, null, new Rect(ex0, y + 2, Math.Max(2, ex1 - ex0), rowH - 4), ClipRadius, ClipRadius);
            }
            // Under the take's name, as the stored notes are.
            double top = y + 2 + (rowH - 4 > NameMinClipH ? LabelH : BandH);
            using var _ = ctx.PushClip(new Rect(0, top, w, Math.Max(0, y + rowH - 2 - top)));
            int span = Math.Max(1, pr.hi - pr.lo + 1);
            double step = Math.Min(content.Height / span, 4), noteH = Math.Max(1, step);
            var ink = ClipColors(colorIndex).content;   // as the stored notes are drawn
            foreach (var h in held)
            {
                double x0 = _o.BeatToX(h.StartBeat), x1 = _o.BeatToX(Math.Max(h.StartBeat, rp.NowBeat));
                if (x1 < 0 || x0 > w) continue;
                double ny = Math.Max(content.Y, content.Bottom - (h.Pitch - pr.lo + 1) * step);
                var nr = new Rect(x0, ny, Math.Max(2, x1 - x0), noteH);
                double p = rp.Progress(h.Pitch, h.StartBeat);
                ctx.FillRectangle(p < 1 ? AppearBrush(ink, p) : ink, nr);
            }
        }

        private void DrawNotes(DrawingContext ctx, ClipVM c, Rect r, IBrush brush, (int lo, int hi)? pitches = null,
                               RecordPreview? appear = null)
        {
            if (c.Notes is null || c.Notes.Length == 0 || c.LengthBeats <= 0 || r.Height <= 0) return;
            // Auto-range to the pitches actually present on the track (all its clips share
            // one scale, so relative register reads across clips): a fixed 5-octave range
            // needs far more height than one lane row, so mapping it with a min
            // bar height pushes high notes above the clip and into the row above.
            var (lo, hi) = pitches ?? TrackPitchRange(new[] { c })!.Value;
            // While a left edge is dragged the clip's start moves but its notes keep their
            // place in the song (the engine re-bases them on release), so they draw shifted
            // by how far the start moved instead of riding along with the edge (#565).
            double shift = TrimNoteShift(c);
            double scale = IsStretching && ReferenceEquals(c, _dragClip) ? c.LengthBeats / _origLen : 1;
            var loop = ClipLoopForDrawing(c);
            int span = Math.Max(1, hi - lo + 1);
            // Row step may drop below a pixel on a wide track range; the bar keeps 1px so
            // it stays visible, and the top note still lands inside the clip.
            double step = Math.Min(r.Height / span, 4), noteH = Math.Max(1, step);
            using var _ = ctx.PushClip(r);   // never bleed into adjacent lanes
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                void AddNote(MidiNote note, double begin, double end)
                {
                    double nx = _o.BeatToX(c.StartBeat + begin);
                    double nw = Math.Max(2, _o.BeatToX(c.StartBeat + end) - nx);
                    double ny = Math.Max(r.Y, r.Bottom - (note.Pitch - lo + 1) * step);
                    double ww = Math.Min(nw, r.Right - nx);
                    if (ww <= 0) return;
                    double p = appear?.Progress(note.Pitch, c.StartBeat + note.StartBeat) ?? 1;
                    if (p < 1) _appearing.Add((new Rect(nx, ny, ww, noteH), p));
                    else AddRect(g, nx, ny, ww, noteH);
                }

                if (loop is { } region && region.End > region.Begin)
                {
                    double period = region.End - region.Begin;
                    double phase = region.Offset % period;
                    if (phase < 0) phase += period;
                    double visibleFrom = Math.Max(0, _o.XToBeat(Math.Max(0, r.X)) - c.StartBeat);
                    double visibleTo = Math.Min(c.LengthBeats, _o.XToBeat(Math.Min(Bounds.Width, r.Right)) - c.StartBeat);
                    double origin = Math.Floor((visibleFrom + phase) / period) * period - phase;
                    for (int occurrence = 0; occurrence < 1024 && origin < visibleTo; ++occurrence, origin += period)
                    {
                        double begin = Math.Max(0, origin);
                        double end = Math.Min(c.LengthBeats, origin + period);
                        foreach (var note in c.Notes)
                        {
                            double noteBegin = Math.Max(begin, origin + note.StartBeat - region.Begin);
                            double noteEnd = Math.Min(end, origin + note.StartBeat + note.LengthBeats - region.Begin);
                            if (noteBegin < noteEnd) AddNote(note, noteBegin, noteEnd);
                        }
                    }
                }
                else
                {
                    foreach (var note in c.Notes)
                    {
                        double begin = shift + note.StartBeat * scale;
                        AddNote(note, begin, begin + note.LengthBeats * scale);
                    }
                }
            }
            ctx.DrawGeometry(brush, null, geo);
            foreach (var (ar, p) in _appearing) ctx.FillRectangle(AppearBrush(brush, p), ar);
            _appearing.Clear();
        }

        // How far a clip's notes sit from its previewed start during a left-edge trim (0 otherwise).
        private double TrimNoteShift(ClipVM c)
        {
            if (_drag != Drag.TrimL) return 0;
            if (ReferenceEquals(c, _dragClip)) return _origStart - c.StartBeat;
            foreach (var p in _trimPartners)
                if (ReferenceEquals(p.Vm, c)) return p.OrigStart - c.StartBeat;
            return 0;
        }

        // Scratch buffer for live capture peaks — reused each frame (no per-render alloc).
        private readonly float[] _recPeaks = new float[512 * 2];

        // Live waveform for the in-progress take: fetch min/max peaks over the capture
        // buffer sized to the region width, and draw them like a normal clip waveform.
        private void DrawRecPeaks(DrawingContext ctx, Recorder recorder, Rect r, Track track)
        {
            if (r.Width < 2 || r.Height <= 4) return;
            int want = Math.Clamp((int)r.Width, 1, 512);
            int n = recorder.ReadAudioRecordPeaks(track, _recPeaks, want);
            if (n <= 0) return;
            double mid = r.Y + r.Height / 2;
            double amp = r.Height / 2 - 2;
            var geo = new StreamGeometry();
            using (var g = geo.Open())
                for (int i = 0; i < n; i++)
                {
                    double fx = r.X + (i / (double)n) * r.Width;
                    if (fx < 0 || fx > Bounds.Width) continue;
                    // Input over 0 dBFS reads past ±1: pin it to the box's edges, as the take's
                    // own waveform is once it lands (#208).
                    float min = Math.Clamp(_recPeaks[i * 2], -1f, 1f);
                    float max = Math.Clamp(_recPeaks[i * 2 + 1], -1f, 1f);
                    AddRect(g, fx, mid - max * amp, 1, Math.Max(1, (max - min) * amp));
                }
            using (ctx.PushClip(r))   // and never paint over the tracks around it
                ctx.DrawGeometry(RecWave, null, geo);
        }

        private bool IsDraggingCrossTrack(int track, int clip)
            => !_copyDrag && _groupMove is not null && (_moveRowDelta != 0 || _newTrackSources is not null)
               && !_groupPartners.Contains((track, clip))
               && _groupMove.Any(m => m.track == track && m.clip == clip);

        // Shows or drops the new-track ghost rows below the lanes (#301), growing the lanes
        // so the rows can be scrolled to and drawn.
        private void SetNewTrackRows(bool on)
        {
            List<int>? sources = on && _groupMove is not null
                ? _groupMove.Where(m => !IsPartner(m)).OrderBy(m => m.origRow).Select(m => m.track).Distinct().ToList()
                : null;
            if (sources is { Count: 0 }) sources = null;
            if ((sources?.Count ?? 0) == (_newTrackSources?.Count ?? 0)) { _newTrackSources = sources; return; }
            _newTrackSources = sources;
            Height = Math.Max(DefaultRowHeight, _o.RowsHeight) + (sources?.Count ?? 0) * DefaultRowHeight;
            _o._overlay.Height = Height;
        }

        // The rows a drop below the last track creates: a drop ring per new track, with the
        // dragged clips previewed in it at their new beats.
        private void DrawNewTrackGhosts(DrawingContext ctx, double w, List<int> sources)
        {
            double top = _o.RowsHeight;
            for (int k = 0; k < sources.Count; k++)
            {
                var r = new Rect(0, top + k * DefaultRowHeight, w, DefaultRowHeight);
                ctx.FillRectangle(DropWash, r);
                ctx.DrawRectangle(null, DropEdgePen, r.Deflate(1));
                var ft = new NotaFormattedText(Loc.T("arrangement.lane_control.new_track"), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    NotaFonts.Sans, NotaType.Body, RulerText);
                ctx.DrawText(ft, new Point(Math.Max(8, w - ft.Width - 12), r.Y + 4));   // clear of clips at the song start
            }
            using (ctx.PushOpacity(0.5))
                foreach (var m in _groupMove!)
                {
                    if (IsPartner(m)) continue;
                    int k = sources.IndexOf(m.track);
                    var src = _o._tracks.FirstOrDefault(t => t.Id == m.track);
                    if (k < 0 || src is null) continue;
                    DrawClipBody(ctx, src.ColorIndex, src.Name, m.vm, top + k * DefaultRowHeight, DefaultRowHeight, true,
                                 pitches: TrackPitchRange(new[] { m.vm }));
                }
        }

        // Draws one clip (fill + border + name strip + notes/waveform) at row-y with
        // the given track colour. Reused for the live cross-track drag preview.
        // Group lane preview: collapsed → each descendant clip as a mini-clip stacked into its
        // own sub-lane (child colour), so starts/ends read at a glance; expanded → nothing (the
        // children are right below and show their own clips).
        private void DrawGroupLane(DrawingContext ctx, ArrangementView.TrackVM g, double y, double rowH, double w, bool collapsed)
        {
            if (!collapsed || g.GroupMini.Count == 0) return;
            // Collapsed: the hidden children still have to read, so each takes a sub-lane
            // of the (slim) row. Below ~3px a sub-lane stops being legible — past that the
            // stack degrades to one merged span strip.
            int slots = Math.Max(1, g.GroupSlotCount);
            const double padTop = 5, padBot = 5;
            double innerH = rowH - padTop - padBot;
            double laneH = innerH / slots;
            if (laneH >= 2.5)
            {
                double barH = Math.Max(2, laneH - 1);
                foreach (var m in g.GroupMini)
                {
                    double x0 = _o.BeatToX(m.Start), x1 = _o.BeatToX(m.Start + m.Length);
                    if (x1 < 0 || x0 > w || m.Length <= 0) continue;
                    var (fill, border, _, _) = ClipColors(m.ColorIndex);
                    var r = new Rect(x0, y + padTop + m.Slot * laneH, Math.Max(2, x1 - x0), barH);
                    ctx.DrawRectangle(fill, border, r, NotaSkin.MapRadius(1.5), NotaSkin.MapRadius(1.5));
                }
                return;
            }
            foreach (var m in g.GroupMini)
            {
                double x0 = _o.BeatToX(m.Start), x1 = _o.BeatToX(m.Start + m.Length);
                if (x1 < 0 || x0 > w || m.Length <= 0) continue;
                var (fill, border, _, _) = ClipColors(m.ColorIndex);
                ctx.DrawRectangle(fill, border, new Rect(x0, y + padTop, Math.Max(2, x1 - x0), innerH), NotaSkin.MapRadius(1.5), NotaSkin.MapRadius(1.5));
            }
        }

        private SessionPassSpan[] _passSpans = new SessionPassSpan[256];

        // A slot a running take has played, as last read: notes, loop length, loop, name, peaks.
        private sealed class PassSlot
        {
            public MidiNote[] Notes = Array.Empty<MidiNote>();
            public double Len, MaxNoteLen;
            public (int lo, int hi)? Pitches; // from every note, so scrolling doesn't rescale the visible ones
            public bool Loop;
            public string Name = "";
            public float[]? Peaks;
            public int PeakCount;
            public float Gain = 1f;
            public long ReadAt;
        }
        private readonly Dictionary<(int track, int slot), PassSlot> _passSlots = new();
        // A slot edited while the take runs is what the take writes when it stops: read it again
        // this often, so the preview follows the edit.
        private const long PassSlotRefreshMs = 500;

        // #971: each Session clip the running take has heard, drawn as the clip it will write — the
        // slot's name, colour and notes repeated over the span — on a lane-coloured base, so the
        // Arrangement clips it replaces don't show through. Nothing here is in the project yet.
        private void DrawPassSpans(DrawingContext ctx, Session session, Recorder recorder, TrackCollection tracks, int rLo, int rHi, double w)
        {
            int n = recorder.IsRecording ? session.ReadPassSpans(_passSpans) : 0;
            if (n > _passSpans.Length) // a long take: every span, not the first few hundred
            {
                _passSpans = new SessionPassSpan[Math.Max(n + 64, _passSpans.Length * 2)];
                n = Math.Min(session.ReadPassSpans(_passSpans), _passSpans.Length);
            }
            if (n == 0) { _passSlots.Clear(); return; }
            long now = Environment.TickCount64;
            double visLo = _o.XToBeat(0), visHi = _o.XToBeat(w);
            for (int k = 0; k < n; k++)
            {
                var s = _passSpans[k];
                if (s.EndBeat <= s.StartBeat) continue;
                double sx0 = _o.BeatToX(s.StartBeat), sx1 = _o.BeatToX(s.EndBeat);
                if (sx1 < 0 || sx0 > w) continue; // off screen: nothing read, nothing built
                int row = -1;
                for (int i = rLo; i <= rHi; i++)
                    if (_o._tracks[i].Id == s.TrackId) { row = i; break; }
                if (row < 0 || tracks.FindById(s.TrackId) is not { } track) continue;
                var t = _o._tracks[row];
                var slot = PassSlotOf(session, track, t.IsInstrument, s.Slot, now);
                double y = RowTop(row), rh = RowH(row);
                ctx.FillRectangle(_o.IsSlimRowAt(row) ? GroupLaneBg : (row & 1) == 0 ? LaneBgA : LaneBgB,
                    new Rect(sx0, y + 1, Math.Max(1, sx1 - sx0), Math.Max(0, rh - 2)));
                if (t.IsInstrument)
                {
                    var c = new ClipVM
                    {
                        ClipIndex = -1, StartBeat = s.StartBeat, LengthBeats = s.EndBeat - s.StartBeat,
                        IsMidi = true, Name = slot.Name,
                        Notes = UnrollPassNotes(slot.Notes, slot.Len, slot.Loop, slot.MaxNoteLen, s, visLo, visHi),
                    };
                    DrawClipBody(ctx, t.ColorIndex, t.Name, c, y, rh, false, pitches: slot.Pitches);
                    continue;
                }
                // Audio: one clip per repetition, as the take will write it, each with the slot's
                // waveform cut to the part of the loop it plays.
                foreach (var piece in PassAudioPieces(slot.Peaks, slot.PeakCount, slot.Len, slot.Loop, s, visLo, visHi))
                {
                    piece.Name = slot.Name;
                    piece.Gain = slot.Gain;
                    piece.Warped = s.IsWarped;
                    DrawClipBody(ctx, t.ColorIndex, t.Name, piece, y, rh, false);
                }
            }
        }

        private PassSlot PassSlotOf(Session session, Track track, bool isInstrument, int scene, long now)
        {
            var key = (track.Id, scene);
            if (_passSlots.TryGetValue(key, out var slot) && now - slot.ReadAt < PassSlotRefreshMs)
                return slot;
            slot ??= new PassSlot();
            double len = session.GetSlotLength(track, scene);
            slot.Len = len > 0 ? len : 4.0;
            slot.Loop = !session.TryGetClipProps(track, scene, out var props) || props.Loop;
            slot.Name = session.GetClipName(track, scene);
            if (isInstrument)
            {
                slot.Notes = session.GetNotes(track, scene);
                slot.MaxNoteLen = 0;
                foreach (var nn in slot.Notes) slot.MaxNoteLen = Math.Max(slot.MaxNoteLen, nn.LengthBeats);
                slot.Pitches = TrackPitchRange(new[] { new ClipVM { ClipIndex = -1, IsMidi = true, LengthBeats = slot.Len, Notes = slot.Notes } });
            }
            else
            {
                slot.Peaks ??= new float[PassPeakBuckets * 2];
                slot.PeakCount = Math.Max(0, session.ReadSlotPeaks(track, scene, slot.Peaks, PassPeakBuckets));
                slot.Gain = session.GetSlotGain(track, scene);
            }
            slot.ReadAt = now;
            _passSlots[key] = slot;
            return slot;
        }

        private const int PassPeakBuckets = 1024;

        // The repetitions of an audio slot over a span that reach the visible beats [visLo, visHi],
        // as clips carrying the matching slice of the slot's peaks (buckets spread evenly over the
        // loop, as ReadSlotPeaks returns them).
        private static IEnumerable<ClipVM> PassAudioPieces(float[]? peaks, int count, double len, bool loop, SessionPassSpan s,
            double visLo, double visHi)
        {
            if (len <= 0) yield break;
            double origin = s.StartBeat - s.SlotPosition;
            long k0 = loop ? (long)Math.Floor(s.SlotPosition / len + 1e-9) : 0;
            if (loop) k0 = Math.Max(k0, (long)Math.Floor((visLo - origin) / len));
            for (long k = k0; origin + k * len < Math.Min(s.EndBeat, visHi) - 1e-9 && (loop || k == 0); k++)
            {
                double r = origin + k * len, a = Math.Max(r, s.StartBeat), b = Math.Min(r + len, s.EndBeat);
                if (b <= a + 1e-9) continue;
                var c = new ClipVM { ClipIndex = -1, StartBeat = a, LengthBeats = b - a, IsMidi = false };
                if (peaks is not null && count > 0)
                {
                    int i0 = Math.Clamp((int)Math.Floor((a - r) / len * count), 0, count - 1);
                    int i1 = Math.Clamp((int)Math.Ceiling((b - r) / len * count), i0 + 1, count);
                    var slice = new float[(i1 - i0) * 2];
                    Array.Copy(peaks, i0 * 2, slice, 0, slice.Length);
                    c.Peaks = slice;
                    c.PeakCount = i1 - i0;
                }
                yield return c;
            }
        }

        // The slot's notes as they sounded over the span (clip-relative), only those reaching the
        // visible beats [visLo, visHi]: repeated every loop length from the slot position at the span
        // start, a note still sounding at the span start kept from there, cut at the span end — the
        // engine writes the same (unrollSlotMidi).
        private static MidiNote[] UnrollPassNotes(MidiNote[] notes, double len, bool loop, double maxNoteLen,
            in SessionPassSpan s, double visLo, double visHi)
        {
            if (notes.Length == 0 || len <= 0) return notes;
            var outp = new List<MidiNote>();
            double origin = s.StartBeat - s.SlotPosition, span = s.EndBeat - s.StartBeat;
            double lo = Math.Max(s.StartBeat, visLo), hi = Math.Min(s.EndBeat, visHi);
            long kFirst = loop ? Math.Max(0, (long)Math.Floor((lo - maxNoteLen - origin) / len) - 1) : 0;
            for (long k = kFirst; (loop || k == 0) && origin + k * len < hi - 1e-9; k++)
                foreach (var n in notes)
                {
                    if (n.StartBeat < 0 || n.StartBeat >= len) continue;
                    double on = origin + k * len + n.StartBeat; // timeline beat
                    if (on >= s.EndBeat - 1e-9 || on + n.LengthBeats <= s.StartBeat + 1e-9) continue;
                    if (on >= hi || on + n.LengthBeats <= lo) continue;
                    double rel = on - s.StartBeat;
                    if (rel < -1e-9) // held over the span start: the part still to sound
                        outp.Add(n with { StartBeat = 0, LengthBeats = Math.Min(n.LengthBeats + rel, span) });
                    else
                        outp.Add(n with { StartBeat = rel, LengthBeats = Math.Min(n.LengthBeats, span - rel) });
                }
            return outp.ToArray();
        }

        private void DrawClipBody(DrawingContext ctx, int colorIndex, string label, ClipVM c, double y,
                                  double rowH, bool selected, Drag edgeHi = Drag.None, (int lo, int hi)? pitches = null,
                                  int trackId = -1, int row = -1, RecordPreview? appear = null)
        {
            double w = Bounds.Width;
            var (x0, x1) = _o.ClipScreenEdges(c);
            if (x1 < 0 || x0 > w || c.LengthBeats <= 0) return;
            if (_o.ClipStyle == ClipStyle.Solid)
            {
                DrawSolidClipBody(ctx, colorIndex, label, c, x0, x1, y, rowH, selected, edgeHi, pitches, trackId, row, appear);
                return;
            }
            var (_, edge, tint, content) = ClipColors(colorIndex);
            // The clip (style guide): a 20% tint of the track colour over the lane, corner 6, a
            // thin edge in the track colour; its notes, waveform and name in the full colour.
            // Selection is an outline in the text colour, never orange.
            var rect = new Rect(x0, y + 2, Math.Max(2, x1 - x0), rowH - 4);
            using var notchClip = DrawClipOutline(ctx, c, rect.Deflate(selected ? 0.75 : 0.5),
                tint, selected ? ClipSelBorder : edge, content);

            // Resize-edge affordance: a bright bar on the edge a drag would trim.
            if (edgeHi != Drag.None)
            {
                double ex = edgeHi is Drag.TrimL or Drag.StretchL ? rect.X : rect.Right - 2.5;
                ctx.FillRectangle(EdgeHighlight, new Rect(ex, rect.Y, 2.5, rect.Height));
            }

            // The name sits on the clip's top-left; a row tall enough for it gives the notes and
            // waveform the rest of the height under it (a short row keeps them full height and
            // drops the name). Both DrawNotes and DrawWaveform clip themselves to their rect.
            bool tall = rect.Height > NameMinClipH;
            double top = tall ? LabelH : BandH;
            var contentRect = new Rect(rect.X + 1, rect.Y + top, Math.Max(0, rect.Width - 2), Math.Max(0, rect.Height - top - 3));
            if (c.IsMidi) DrawNotes(ctx, c, contentRect, content, pitches, appear);
            else DrawWaveform(ctx, c, contentRect, content, trackId);

            if (tall && rect.Width > 24 && ShowsLabel(c))
            {
                // The clip's own name (set via its menu) wins; otherwise the track name.
                string text = c.DisplayName(label);
                var ft = new NotaFormattedText(text, CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, NotaFonts.SansSemiBold, NotaType.ClipName, content)
                { MaxTextWidth = Math.Max(8, rect.Width - 14), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
                using var _ = ctx.PushClip(rect);
                ctx.DrawText(ft, new Point(rect.X + 7, rect.Y + (LabelH - ft.Height) / 2 + 1));
            }

            if (!c.IsMidi && row >= 0) DrawAdsr(ctx, c, trackId, row, selected, content, NotaPalette.BgSunken);
            DrawSourceLink(ctx, c, rect, content);

            // Deactivated clip (key 0): grey it out with a dark scrim so it reads as "off"
            // while still showing its content/geometry. Inset so the (selection) border stays.
            if (!c.Active)
                ctx.DrawRectangle(InactiveVeil, null, rect.Deflate(1), ClipRadius, ClipRadius);
        }

        private static bool ShouldClearLoopAfterResize(
            (double Begin, double End, double Offset)? loop, bool hasSavedTiming, double origLen, double newLen)
        {
            if (hasSavedTiming || loop is not { } r || newLen >= origLen - 1e-9) return false;
            double period = r.End - r.Begin;
            if (period <= 0) return false;
            double phase = ((r.Offset % period) + period) % period;
            bool zeroPhase = phase <= 1e-9 || Math.Abs(phase - period) <= 1e-9;
            return Math.Abs(r.Begin) <= 1e-9
                && zeroPhase
                && newLen <= period + 1e-9;
        }

        private static bool HasMultipleLoopOccurrences(ClipVM clip)
        {
            if (clip.ArrangementLoop is not { } loop) return false;
            double period = loop.End - loop.Begin;
            if (period <= 0) return false;
            double phase = loop.Offset % period;
            if (phase < 0) phase += period;
            return clip.LengthBeats > period - phase;
        }

        private (double Begin, double End, double Offset)? ClipLoopForDrawing(ClipVM clip)
            => clip.ArrangementLoop ?? (_drag == Drag.Loop && ReferenceEquals(clip, _dragClip)
                ? (0.0, _origLen, 0.0) : null);

        private DrawingContext.PushedState DrawClipOutline(DrawingContext ctx, ClipVM clip, Rect rect,
            IBrush fill, IPen? border, IBrush seamInk)
        {
            double radius = ClipRadius;
            var joints = VisibleLoopJoints(clip, rect, radius);
            var outline = joints is null ? null : BuildLoopOutline(rect, radius, joints);
            if (outline is null)
            {
                ctx.DrawRectangle(fill, border, rect, radius, radius);
                return default;
            }

            ctx.DrawGeometry(fill, border, outline);
            using (ctx.PushOpacity(0.3))
            {
                var seam = border ?? new Pen(seamInk);
                foreach (var (x, r) in joints!)
                    ctx.DrawLine(seam, new Point(x, rect.Top + r), new Point(x, rect.Bottom - r));
            }
            return ctx.PushGeometryClip(outline);
        }

        private List<(double X, double Radius)>? VisibleLoopJoints(ClipVM clip, Rect rect, double radius)
        {
            if (ClipLoopForDrawing(clip) is not { } loop || rect.Height <= 0 || rect.Width <= 0) return null;
            double period = loop.End - loop.Begin;
            if (period <= 0 || radius <= 0) return null;

            double phase = loop.Offset % period;
            if (phase < 0) phase += period;
            double first = clip.StartBeat + period - phase;
            double clipEnd = clip.StartBeat + clip.LengthBeats;
            double corner = Math.Min(radius, Math.Min(rect.Height, rect.Width) / 2);
            double visibleStart = _o.XToBeat(-2 * corner);
            double visibleEnd = _o.XToBeat(Bounds.Width + 2 * corner);
            double beat = first + Math.Max(0, Math.Ceiling((visibleStart - first) / period)) * period;
            double end = Math.Min(clipEnd, visibleEnd);
            if (beat >= end || (end - beat) / period > Bounds.Width / 2) return null;

            List<(double X, double Radius)>? joints = null;
            for (; beat < end; beat += period)
            {
                double x = _o.BeatToX(beat);
                double halfSpacing = Math.Min(x - _o.BeatToX(beat - period),
                    _o.BeatToX(beat + period) - x) / 2;
                double edgeSpace = Math.Min(x - (rect.Left + corner), rect.Right - corner - x);
                double r = Math.Min(corner, Math.Min(halfSpacing, edgeSpace));
                if (r >= 0.75) (joints ??= new()).Add((x, r));
                if (beat + period <= beat) break;
            }
            return joints;
        }

        private static StreamGeometry BuildLoopOutline(Rect rect, double radius,
            List<(double X, double Radius)> joints)
        {
            double corner = Math.Min(radius, Math.Min(rect.Height, rect.Width) / 2);
            var outer = new Size(corner, corner);
            var turn = SweepDirection.CounterClockwise;
            var shape = new StreamGeometry();
            using var path = shape.Open();
            path.BeginFigure(new Point(rect.Left + corner, rect.Top), isFilled: true);
            path.ArcTo(new Point(rect.Left, rect.Top + corner), outer, 0, false, turn);
            path.LineTo(new Point(rect.Left, rect.Bottom - corner));
            path.ArcTo(new Point(rect.Left + corner, rect.Bottom), outer, 0, false, turn);
            foreach (var (x, r) in joints)
            {
                var arc = new Size(r, r);
                path.LineTo(new Point(x - r, rect.Bottom));
                path.ArcTo(new Point(x, rect.Bottom - r), arc, 0, false, turn);
                path.ArcTo(new Point(x + r, rect.Bottom), arc, 0, false, turn);
            }
            path.LineTo(new Point(rect.Right - corner, rect.Bottom));
            path.ArcTo(new Point(rect.Right, rect.Bottom - corner), outer, 0, false, turn);
            path.LineTo(new Point(rect.Right, rect.Top + corner));
            path.ArcTo(new Point(rect.Right - corner, rect.Top), outer, 0, false, turn);
            for (int i = joints.Count - 1; i >= 0; i--)
            {
                var (x, r) = joints[i];
                var arc = new Size(r, r);
                path.LineTo(new Point(x + r, rect.Top));
                path.ArcTo(new Point(x, rect.Top + r), arc, 0, false, turn);
                path.ArcTo(new Point(x - r, rect.Top), arc, 0, false, turn);
            }
            path.EndFigure(isClosed: true);
            return shape;
        }

        private static void DrawSourceLink(DrawingContext ctx, ClipVM clip, Rect rect, IBrush ink)
        {
            if (!clip.SharesSource || rect.Width < 22 || rect.Height < 16) return;
            Glyph.Draw(ctx, GlyphKind.ChainLink, new Rect(rect.X + 5, rect.Bottom - 12, 8, 8), ink);
        }

        // The Solid clip style (0.59, spec 091): a flat body in the track colour with no outline,
        // its notes and waveform in a deeper shade of it, and a title band across the top — the
        // colour mixed 30 % toward black, the accent when selected — with the name in readable
        // ink. A row too short for the band keeps a 2 px band. Corners follow the clip step.
        private void DrawSolidClipBody(DrawingContext ctx, int colorIndex, string label, ClipVM c, double x0, double x1,
                                       double y, double rowH, bool selected, Drag edgeHi, (int lo, int hi)? pitches,
                                       int trackId, int row, RecordPreview? appear)
        {
            var body = TrackBrush(colorIndex);
            var content = ClipInk(colorIndex);
            var rect = new Rect(x0, y + 2, Math.Max(2, x1 - x0), rowH - 4);
            using var notchClip = DrawClipOutline(ctx, c, rect, body, selected ? ClipSelBorder : null, content);

            if (edgeHi != Drag.None)
            {
                double ex = edgeHi is Drag.TrimL or Drag.StretchL ? rect.X : rect.Right - 2.5;
                ctx.FillRectangle(EdgeHighlight, new Rect(ex, rect.Y, 2.5, rect.Height));
            }

            var contentRect = new Rect(rect.X, rect.Y + BandH, rect.Width, Math.Max(0, rect.Height - BandH));
            if (c.IsMidi) DrawNotes(ctx, c, contentRect, content, pitches, appear);
            else DrawWaveform(ctx, c, contentRect, content, trackId);

            bool tall = rect.Height > TitleBandH * 2.5;
            var band = selected ? NotaPalette.Accent : ClipBand(colorIndex);
            if (rect.Width > 3)
            {
                using var bc = ctx.PushClip(new RoundedRect(rect, ClipRadius));
                ctx.FillRectangle(band, new Rect(rect.X, rect.Y, rect.Width, tall ? TitleBandH : BandH + 1));
            }

            if (tall && rect.Width > 24 && ShowsLabel(c))
            {
                string text = c.DisplayName(label);
                var ft = new NotaFormattedText(text, CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, NotaFonts.SansSemiBold, NotaType.Eyebrow, NotaPalette.InkOn(band))
                { MaxTextWidth = Math.Max(8, rect.Width - 10), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
                using var _ = ctx.PushClip(rect);
                ctx.DrawText(ft, new Point(rect.X + 5, rect.Y + (TitleBandH - ft.Height) / 2));
            }

            if (!c.IsMidi && row >= 0) DrawAdsr(ctx, c, trackId, row, selected, content, NotaPalette.BgSunken);
            DrawSourceLink(ctx, c, rect, content);
            if (!c.Active)
                ctx.DrawRectangle(InactiveVeil, null, rect.Deflate(1), ClipRadius, ClipRadius);
        }

        private const double TitleBandH = 12;   // the Solid style's title band over the top of the content
        private const double BandH = 2;         // the content area starts under this (ADSR frame, notes)
        private const double LabelH = 18;       // the clip name's line over the notes and waveform
        private const double NameMinClipH = 30; // a clip taller than this (a row over 34 px) shows its name
        private static double ClipRadius => NotaRadius.FieldValue;   // 6, as the skin draws it

        // The clip's ADSR: the curve whenever it shapes the clip, the handles while the clip is
        // hovered, selected or being edited. Drawn in the clip's own colour; the hot handle is brass.
        private void DrawAdsr(DrawingContext ctx, ClipVM c, int trackId, int row, bool selected, IBrush ink, IBrush body)
        {
            bool editing = _adsrDrag != AdsrHandle.None && ReferenceEquals(c, _adsrClip);
            bool hovered = _adsrHoverTrack == trackId && _adsrHoverClip == c.ClipIndex;
            bool handles = editing || hovered || selected;
            if (c.Adsr.IsIdentity && !handles) return;
            var f = AdsrFrameOf(c, row);
            if (f.Right - f.Left < 12) return;
            using var _ = ctx.PushClip(new Rect(f.Left, RowTop(row) + 2, f.Right - f.Left, RowH(row) - 4));
            var a = c.Adsr.Fit(c.LengthBeats);
            if (!a.IsIdentity) ClipAdsrKit.DrawCurve(ctx, f, a, new Pen(ink, 1.2));
            if (!handles) return;
            var hot = editing ? _adsrDrag : hovered ? _adsrHoverHandle : AdsrHandle.None;
            ClipAdsrKit.DrawHandles(ctx, f, a, hot, ink, NotaPalette.Accent, new Pen(body, 1));
        }

        // Which clips carry their name (design 1a's "labels" choice). A clip that was named by
        // hand always shows it — that name was authored to be read.
        private bool ShowsLabel(ClipVM c) => _o.ClipLabels switch
        {
            ClipLabelMode.Every => true,
            ClipLabelMode.None => !string.IsNullOrEmpty(c.Name),
            _ => c.RunStart || !string.IsNullOrEmpty(c.Name),
        };

        // Capture full-material peaks + the committed play window for a live resize preview
        // (point 2). Unwarped: peaks over the whole sample, window = source frames. Warped:
        // peaks over the whole warp, window = played beats. Cleared on release/cancel.
        private void CaptureResizePreview(int trackId, int clipIndex)
        {
            _rpPeaks = null; _rpCount = 0; _rpDetail = null;
            (_rpTrack, _rpClip) = (trackId, clipIndex);
            if (_o._engine is not { } engine || engine.Tracks.FindById(trackId)?.Clips is not { } clips
                || !clips.TryGetAudioClipInfo(clipIndex, out var ai)) return;
            const int buckets = 2048;
            var peaks = new float[buckets * 2];
            var rms = new float[buckets];
            if (ai.WarpEnabled && ai.WarpBeats > 0)
            {
                int n = clips.ReadWarpFullPeaks(clipIndex, peaks, buckets, rms, useOverview: true);
                if (n <= 0) return;
                _rpCount = n; _rpPeaks = peaks; _rpRms = rms; _rpWarped = true;
                _rpMTotal = ai.WarpBeats;
                _rpS0 = ai.WarpPlayStart;
                _rpS1 = ai.WarpPlayEnd > 0 ? ai.WarpPlayEnd : ai.WarpBeats;
            }
            else
            {
                if (ai.SampleId == 0 || !engine.Audio.TryGetSampleInfo(ai.SampleId, out var si) || si.Frames <= 0) return;
                int n = clips.ReadSourcePeaks(clipIndex, peaks, buckets, rms, useOverview: true);
                if (n <= 0) return;
                _rpCount = n; _rpPeaks = peaks; _rpRms = rms; _rpWarped = false;
                _rpMTotal = si.Frames;
                _rpS0 = ai.SourceOffsetFrames;
                double len = ai.LengthFrames > 0 ? ai.LengthFrames : si.Frames - ai.SourceOffsetFrames;
                _rpS1 = ai.SourceOffsetFrames + len;
            }
        }

        // Draw the clip being resized from its full-material peaks, mapping each timeline
        // beat through the committed window so the SAME audio stays anchored and dragging
        // reveals/hides real content (point 2) rather than squashing the window peaks.
        private void DrawResizeWaveform(DrawingContext ctx, Rect r, IBrush brush, float gain)
        {
            double mid = r.Y + r.Height / 2, amp = r.Height / 2 - 1;
            double rate = (_rpS1 - _rpS0) / _origLen;   // material units per timeline beat (committed)
            double vx0 = Math.Max(r.X, 0), vx1 = Math.Min(r.Right, Bounds.Width);
            double MaterialAt(double px) => _rpS0 + (_o.XToBeat(px) - _origStart) * rate;
            // The whole-material overview, or — when the lane shows it wider than it has buckets —
            // the material under the whole lane at one bucket per pixel, fetched once per drag (#299).
            float[] pk = _rpPeaks!;
            float[]? rms = _rpRms;
            int count = _rpCount;
            double m0 = 0, m1 = _rpMTotal;
            double lm0 = Math.Clamp(MaterialAt(0), 0, _rpMTotal), lm1 = Math.Clamp(MaterialAt(Bounds.Width), 0, _rpMTotal);
            bool smooth = _o.Waveform == WaveformStyle.Smooth;
            double scale = smooth ? WaveformPainter.Scale(this) : 1;
            if (lm1 > lm0 && (lm1 - lm0) / _rpMTotal * _rpCount * 1.5 < Bounds.Width * scale
                && _o._engine?.Tracks.FindById(_rpTrack)?.Clips is { } clips)
            {
                int n = Math.Clamp((int)Math.Ceiling(Bounds.Width * scale), 1, 8192);
                if (_rpDetail is null || _rpDetailCount <= 0 || _rpDetailM0 != lm0 || _rpDetailM1 != lm1)
                {
                    _rpDetail ??= new float[8192 * 2];
                    _rpDetailRms ??= new float[8192];
                    _rpDetailCount = _rpWarped
                        ? clips.ReadWarpPeaksRange(_rpClip, lm0, lm1, _rpDetail, n, _rpDetailRms, useOverview: true)
                        : clips.ReadSourcePeaksRange(_rpClip, lm0, lm1, _rpDetail, n, _rpDetailRms, useOverview: true);
                    (_rpDetailM0, _rpDetailM1) = (lm0, lm1);
                }
                if (_rpDetailCount > 0) (pk, rms, count, m0, m1) = (_rpDetail, _rpDetailRms, _rpDetailCount, lm0, lm1);
            }
            if (smooth)
            {
                // Material → screen is linear while the drag holds the committed window.
                double XAt(double m) => _o.BeatToX((m - _rpS0) / rate + _origStart);
                double bm = (m1 - m0) / count;
                int i0 = Math.Max(0, (int)Math.Floor((MaterialAt(vx0) - m0) / bm) - 1);
                int i1 = Math.Min(count, (int)Math.Ceiling((MaterialAt(vx1) - m0) / bm) + 1);
                _painter.Begin(scale);
                for (int i = i0; i < i1; i++)
                {
                    double ma = m0 + i * bm, mb = ma + bm;
                    if (mb <= 0 || ma >= _rpMTotal) continue;   // past the material's ends: nothing to draw
                    _painter.Add(XAt(ma), XAt(mb), Math.Clamp(pk[i * 2] * gain, -1f, 1f), Math.Clamp(pk[i * 2 + 1] * gain, -1f, 1f),
                                 rms is null ? -1f : Math.Min(1f, rms[i] * gain));
                }
                using (ctx.PushClip(new Rect(vx0, r.Y, Math.Max(0, vx1 - vx0), r.Height)))
                    _painter.Fill(ctx, mid, amp, WaveformPainter.PeakInk(brush), brush);
                return;
            }
            var geo = new StreamGeometry();
            using (var g = geo.Open())
                ForEachWaveColumn(r.X, vx0, vx1, (cx0, cx1, x) =>
                {
                    // Material span under this column, anchored to the committed window.
                    double s0 = MaterialAt(cx0), s1 = MaterialAt(cx1);
                    double f0 = Math.Clamp((s0 - m0) / (m1 - m0), 0, 1), f1 = Math.Clamp((s1 - m0) / (m1 - m0), 0, 1);
                    if (s1 <= 0 || s0 >= _rpMTotal) return;   // past the material's ends: nothing to draw
                    int b0 = Math.Clamp((int)(f0 * count), 0, count - 1);
                    int b1 = Math.Clamp((int)Math.Ceiling(f1 * count), b0 + 1, count);
                    float min = 1f, max = -1f;
                    for (int b = b0; b < b1; b++) { min = Math.Min(min, pk[b * 2]); max = Math.Max(max, pk[b * 2 + 1]); }
                    if (min > max) return;
                    min = Math.Clamp(min * gain, -1f, 1f); max = Math.Clamp(max * gain, -1f, 1f);
                    AddWaveColumn(g, x, mid, amp, min, max);
                });
            ctx.DrawGeometry(brush, null, geo);
        }

        // Bars: one 1px stroke every BarPitch px, laid on a grid anchored to the clip's left
        // edge (so the strokes travel with the clip instead of shimmering while it scrolls),
        // each summarising the whole pitch it stands for. Solid: one column per pixel.
        private const double BarPitch = 3;

        private void ForEachWaveColumn(double clipX, double vx0, double vx1, Action<double, double, double> column)
        {
            if (_o.Waveform == WaveformStyle.Solid)
            {
                for (double px = vx0; px < vx1; px += 1) column(px, px + 1, px);
                return;
            }
            double k0 = Math.Floor((vx0 - clipX) / BarPitch);
            for (double cx = clipX + k0 * BarPitch; cx < vx1; cx += BarPitch)
            {
                double c0 = Math.Max(cx, clipX), c1 = cx + BarPitch;
                double x = cx + 1;   // the stroke sits in the middle pixel of its pitch
                if (x < vx0 || x >= vx1) continue;
                column(c0, c1, x);
            }
        }

        // Solid keeps the true min/max outline; Bars mirror the larger excursion about the
        // centre line, so each stroke reads as one level.
        private void AddWaveColumn(StreamGeometryContext g, double x, double mid, double amp, float min, float max)
        {
            if (_o.Waveform == WaveformStyle.Solid)
            {
                AddRect(g, x, mid - max * amp, 1, Math.Max(1, (max - min) * amp));
                return;
            }
            double a = Math.Max(Math.Abs(min), Math.Abs(max)) * amp;
            AddRect(g, x, mid - a, 1, Math.Max(1, 2 * a));
        }

        private void DrawWaveform(DrawingContext ctx, ClipVM c, Rect r, IBrush brush, int trackId = -1)
        {
            // While resizing THIS clip, show the real audio revealed/hidden by the drag.
            if ((_drag == Drag.TrimL || _drag == Drag.TrimR) && ReferenceEquals(c, _dragClip)
                && _rpPeaks is not null && _rpCount > 0 && _rpMTotal > 0 && _origLen > 0 && r.Height > 0 && r.Width > 0)
            {
                DrawResizeWaveform(ctx, r, brush, c.Gain);
                return;
            }
            if (c.Peaks is null || c.PeakCount <= 0 || r.Height <= 0 || r.Width <= 0) return;
            double mid = r.Y + r.Height / 2;
            double amp = r.Height / 2 - 1;
            if (ClipLoopForDrawing(c) is { } loop && loop.End > loop.Begin)
            {
                double sourceSpan = c.PeakSourceSpan;
                if (sourceSpan <= 0) return;
                double envelopeOffset = c.AudioLoopTiming?.Offset ?? 0;
                double envelopeDuration = c.AudioLoopTiming?.Duration ?? c.LengthBeats;
                double anchor = c.StartBeat - envelopeOffset;
                double anchorSeconds = c.Warped ? 0 : _o.AudioPeakSeconds(anchor);
                var loopGeometry = new StreamGeometry();
                using (var columns = loopGeometry.Open())
                {
                    double period = loop.End - loop.Begin;
                    double left = Math.Max(r.X, 0);
                    double right = Math.Min(r.Right, Bounds.Width);
                    var envelope = c.Adsr;
                    ForEachWaveColumn(r.X, left, right, (_, _, x) =>
                    {
                        double local = Math.Max(0, _o.XToBeat(x + 0.5) - c.StartBeat);
                        double phase = (local + loop.Offset) % period;
                        if (phase < 0) phase += period;
                        double sourceBeat = loop.Begin + phase;
                        double sourcePosition = c.Warped ? sourceBeat : _o.AudioPeakSeconds(anchor + sourceBeat) - anchorSeconds;
                        if (sourcePosition < 0 || sourcePosition >= sourceSpan) return;
                        int bucket = Math.Min(c.PeakCount - 1, (int)(sourcePosition / sourceSpan * c.PeakCount));
                        float gain = c.Gain * (float)envelope.GainAt(local + envelopeOffset, envelopeDuration);
                        AddWaveColumn(columns, x, mid, amp, Math.Clamp(c.Peaks[bucket * 2] * gain, -1f, 1f),
                            Math.Clamp(c.Peaks[bucket * 2 + 1] * gain, -1f, 1f));
                    });
                }
                using (ctx.PushClip(r)) ctx.DrawGeometry(brush, null, loopGeometry);
                return;
            }
            // One column per stroke (see ForEachWaveColumn), aggregating every peak bucket that
            // falls in the span it stands for, so nothing between strokes is skipped.
            double vx0 = Math.Max(r.X, 0), vx1 = Math.Min(r.Right, Bounds.Width);
            if (vx1 <= vx0) return;
            bool mapped = c.Warped && !c.RetainedWarpTiming && _o.TempoAxis && c.LengthBeats > 0;
            double startSeconds = mapped ? _o.AudioPeakSeconds(c.StartBeat) : 0;
            double secondsSpan = mapped ? _o.AudioPeakSeconds(c.StartBeat + c.LengthBeats) - startSeconds : 1;
            double FractionAt(double x) => mapped
                ? (_o.AudioPeakBeat(startSeconds + (x - r.X) / r.Width * secondsSpan) - c.StartBeat) / c.LengthBeats
                : (x - r.X) / r.Width;
            double XAt(double f) => mapped
                ? r.X + (_o.AudioPeakSeconds(c.StartBeat + f * c.LengthBeats) - startSeconds) / secondsSpan * r.Width
                : r.X + f * r.Width;
            // The whole-clip overview, or — when the clip is drawn wider than it has buckets —
            // peaks for just the visible slice at one bucket per pixel (#299).
            float[] pk = c.Peaks;
            float[]? rms = c.Rms;
            int count = c.PeakCount;
            double fa = 0, fb = 1;
            // Smooth resolves to device pixels, so a HiDPI screen gets twice the detail.
            bool smooth = _o.Waveform == WaveformStyle.Smooth;
            double scale = smooth ? WaveformPainter.Scale(this) : 1;
            if (r.Width * scale > c.PeakCount * 1.5 && EnsureDetailPeaks(c, trackId, FractionAt(vx0), FractionAt(vx1),
                    (int)Math.Ceiling((vx1 - vx0) * scale), r.Width))
            {
                (pk, rms, count, fa, fb) = (c.DetailPeaks!, c.DetailRms, c.DetailCount, c.DetailF0, c.DetailF1);
            }
            double span = fb - fa;
            var adsr = c.Adsr.Fit(c.LengthBeats);
            bool shaped = !adsr.IsIdentity;
            if (smooth)
            {
                double bf = span / count;
                int i0 = Math.Max(0, (int)Math.Floor((FractionAt(vx0) - fa) / bf) - 1);
                int i1 = Math.Min(count, (int)Math.Ceiling((FractionAt(vx1) - fa) / bf) + 1);
                _painter.Begin(scale);
                for (int i = i0; i < i1; i++)
                {
                    double fraction = fa + i * bf;
                    double x0 = XAt(fraction), x1 = XAt(fraction + bf);
                    float g = c.Gain;
                    if (shaped) g *= (float)adsr.GainAt((fraction + bf / 2) * c.LengthBeats, c.LengthBeats);
                    _painter.Add(x0, x1, Math.Clamp(pk[i * 2] * g, -1f, 1f), Math.Clamp(pk[i * 2 + 1] * g, -1f, 1f),
                                 rms is null ? -1f : Math.Min(1f, rms[i] * g));
                }
                using (ctx.PushClip(new Rect(vx0, r.Y, vx1 - vx0, r.Height)))
                    _painter.Fill(ctx, mid, amp, WaveformPainter.PeakInk(brush), brush);
                return;
            }
            var geo = new StreamGeometry();
            using (var gc = geo.Open())
                ForEachWaveColumn(r.X, vx0, vx1, (cx0, cx1, x) =>
                {
                    int b0 = Math.Clamp((int)((FractionAt(cx0) - fa) / span * count), 0, count - 1);
                    int b1 = Math.Clamp((int)Math.Ceiling((FractionAt(cx1) - fa) / span * count), b0 + 1, count);
                    float min = 1f, max = -1f;
                    for (int b = b0; b < b1; b++) { min = Math.Min(min, pk[b * 2]); max = Math.Max(max, pk[b * 2 + 1]); }
                    if (min > max) return;
                    // Clip gain (and the ADSR shape) scales the drawn waveform, matching the clip editor.
                    float g = c.Gain;
                    if (shaped) g *= (float)adsr.GainAt(FractionAt(x + 0.5) * c.LengthBeats, c.LengthBeats);
                    min = Math.Clamp(min * g, -1f, 1f); max = Math.Clamp(max * g, -1f, 1f);
                    AddWaveColumn(gc, x, mid, amp, min, max);
                });
            ctx.DrawGeometry(brush, null, geo);
        }

        // Fill c.DetailPeaks for the played-length fractions [f0, f1] at n buckets, unless what
        // it holds already matches to within half a pixel. Played order, like Peaks: a reversed
        // clip reads its window back to front. False when the engine has nothing for it.
        private bool EnsureDetailPeaks(ClipVM c, int trackId, double f0, double f1, int n, double widthPx)
        {
            n = Math.Clamp(n, 1, 8192);
            double PixelDistance(double a, double b)
            {
                if (!c.Warped || c.RetainedWarpTiming || !_o.TempoAxis) return Math.Abs(a - b) * widthPx;
                double start = _o.AudioPeakSeconds(c.StartBeat), end = _o.AudioPeakSeconds(c.StartBeat + c.LengthBeats);
                return Math.Abs(_o.AudioPeakSeconds(c.StartBeat + a * c.LengthBeats)
                    - _o.AudioPeakSeconds(c.StartBeat + b * c.LengthBeats)) / (end - start) * widthPx;
            }
            if (c.DetailPeaks is not null && c.DetailCount == n
                && PixelDistance(c.DetailF0, f0) < 0.5 && PixelDistance(c.DetailF1, f1) < 0.5)
                return true;
            if (trackId <= 0 || _o._engine is not { } engine || engine.Tracks.FindById(trackId)?.Clips is not { } clips
                || !clips.TryGetAudioClipInfo(c.ClipIndex, out var ai)) return false;
            bool rev = ai.Reversed;
            double a = rev ? 1 - f1 : f0, b = rev ? 1 - f0 : f1;   // file-order fractions of the window
            var buf = c.DetailPeaks is { } old && old.Length >= n * 2 ? old : new float[n * 2];
            var rms = c.DetailRms is { } oldRms && oldRms.Length >= n ? oldRms : new float[n];
            int got;
            if (c.RetainedWarpTiming)
            {
                got = clips.ReadRetainedWarpPeaks(c.ClipIndex, f0, f1, buf, n, rms);
                rev = false; // retained peaks are already in playback order
            }
            else if (ai.WarpEnabled && ai.WarpBeats > 0)
            {
                double ps = ai.WarpPlayStart, pe = ai.WarpPlayEnd > 0 ? ai.WarpPlayEnd : ai.WarpBeats;
                got = clips.ReadWarpPeaksRange(c.ClipIndex, ps + a * (pe - ps), ps + b * (pe - ps), buf, n, rms, useOverview: true);
            }
            else
            {
                double len = ai.LengthFrames;
                if (len <= 0 && engine.Audio.TryGetSampleInfo(ai.SampleId, out var si)) len = si.Frames - ai.SourceOffsetFrames;
                if (len <= 0) return false;
                got = clips.ReadSourcePeaksRange(c.ClipIndex, ai.SourceOffsetFrames + a * len, ai.SourceOffsetFrames + b * len, buf, n, rms, useOverview: true);
            }
            if (got <= 0) return false;
            if (rev)
                for (int i = 0, j = got - 1; i < j; i++, j--)
                {
                    (buf[i * 2], buf[j * 2]) = (buf[j * 2], buf[i * 2]);
                    (buf[i * 2 + 1], buf[j * 2 + 1]) = (buf[j * 2 + 1], buf[i * 2 + 1]);
                    (rms[i], rms[j]) = (rms[j], rms[i]);
                }
            (c.DetailPeaks, c.DetailRms, c.DetailCount, c.DetailF0, c.DetailF1) = (buf, rms, got, f0, f1);
            return true;
        }

    }

    // ---- playhead + loop overlay -----------------------------------------
    // A hit-transparent layer stacked over LaneControl. Only the moving/transport-driven
    // decorations live here so the 30 Hz tick repaints these few strokes instead of the
    // whole clip/waveform surface. It shares the lanes' width/height and scroll/zoom mapping.
    private sealed class LaneOverlayControl : Control
    {
        private readonly ArrangementView _o;
        public LaneOverlayControl(ArrangementView o) { _o = o; }

        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;

            // Loop region: a faint wash + edge lines spanning all lanes.
            if (_o._loopActive && _o._loopE > _o._loopS)
            {
                double lx0 = _o.BeatToX(_o._loopS), lx1 = _o.BeatToX(_o._loopE);
                if (lx1 > 0 && lx0 < w)
                {
                    double cx0 = Math.Max(0, lx0), cx1 = Math.Min(w, lx1);
                    ctx.FillRectangle(LoopBand, new Rect(cx0, 0, cx1 - cx0, h));
                    if (lx0 >= 0) ctx.DrawLine(LoopEdge, new Point(lx0, 0), new Point(lx0, h));
                    if (lx1 <= w) ctx.DrawLine(LoopEdge, new Point(lx1, 0), new Point(lx1, h));
                }
            }

            // Playhead across all lanes: brass line with a soft glow.
            double px = _o.BeatToX(_o._displayPlayheadBeats);
            if (px >= 0 && px <= w)
            {
                ctx.DrawLine(PlayheadPen, new Point(px, 0), new Point(px, h));
            }
        }
    }
}
