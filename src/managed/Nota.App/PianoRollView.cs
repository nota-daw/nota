// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Piano roll (mockup 1e). Composed of a pinned beat ruler, a vertically
// scrollable keys column + note grid (full 0–127 MIDI range, black keys tinted, white
// keys light), and a pinned velocity lane. The grid auto-fits the clip length
// horizontally (no horizontal scroll), so the ruler / grid / velocity always
// share one time axis. Notes render in the track colour with opacity encoding
// velocity; the selected note fills accent-bright. The control owns the note
// list; every edit invokes Commit so the window pushes the set to the engine.
// Rows zoom vertically (⌘⌥+wheel, drag on the keys, ⌥+pinch, ⇧F = Fit to notes);
// the row height is per-clip view state like the horizontal zoom.
// With note audition on (the clip editor's speaker chip, #46) a note sounds on the track's
// instrument while it is placed, pressed or dragged; the keys column plays its keys (#47).
// Rows come from a PianoRowMap (specs/045 Fold): every pitch ↔ y goes through it, so a
// folded keyboard (scale rows, or a Drum Rack's pads) uses the same drawing and editing code.

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Nota.App.Input;
using Nota.Presentation.Piano;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Application.Midi;
using Nota.Presentation;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class PianoRollView : UserControl
{
    public Action<IReadOnlyList<MidiNote>>? Commit { get; set; }
    /// <summary>Live, no-undo push during a note drag so playback follows instantly. The grid
    /// seeds one undo entry (via <see cref="Commit"/>) at the gesture start, then streams here.</summary>
    public Action<IReadOnlyList<MidiNote>>? CommitLive { get; set; }
    /// <summary>Polls the engine for currently-pressed live-input pitches (keyboard + MIDI) into
    /// the buffer, returning the count — used to light up the played key. Set by the host.</summary>
    public Func<int[], int>? PollHeldNotes { get; set; }
    /// <summary>Moves the transport to a clip-local beat (#50): a click or drag on the ruler.
    /// Null (a session slot, which runs its own clock) leaves the ruler inert.</summary>
    public Action<double>? Seek { get; set; }
    /// <summary>The roll edits a Session slot: its ruler says why it can't move the transport.</summary>
    public bool IsSessionSlot { get; set; }
    /// <summary>Starts / ends a note on the clip's own track (note audition, #46; the playable
    /// keys, #47): pitch and velocity 0..1. Null leaves the roll silent. Set by the host.</summary>
    public Action<int, float>? AuditionOn { get; set; }
    public Action<int>? AuditionOff { get; set; }

    /// <summary>Note audition (#46): placing, clicking or dragging a note plays it on the
    /// track's instrument. App-wide like FL Studio's speaker toggle; on by default, seeded
    /// from and saved to Settings by the host. The keys column plays whatever this says.</summary>
    public static bool AuditionEnabled { get; set; } = true;
    /// <summary>Fired when a clip editor's speaker chip flips <see cref="AuditionEnabled"/>.</summary>
    public static event Action? AuditionToggled;
    public static void SetAuditionEnabled(bool on)
    {
        if (AuditionEnabled == on) return;
        AuditionEnabled = on;
        AuditionToggled?.Invoke();
    }

    /// <summary>Label every note of the keys column, not just C: a beginner aid
    /// seeded from and saved to Settings by the host (cf. <see cref="AuditionEnabled"/>).
    /// Off by default; folded rows and Drum Rack pads are always labelled either way.</summary>
    public static bool LabelAllNotes { get; set; }
    /// <summary>Fired when <see cref="LabelAllNotes"/> changes; the keys column repaints.</summary>
    public static event Action? LabelModeChanged;
    public static void SetLabelAllNotes(bool on)
    {
        if (LabelAllNotes == on) return;
        LabelAllNotes = on;
        LabelModeChanged?.Invoke();
    }

    // The one pitch sounding from the roll (−1 = none): a new audition ends the previous one,
    // so a drag across pitches re-triggers instead of stacking notes.
    private int _auditionPitch = -1;
    /// <summary>Sound <paramref name="pitch"/> until <see cref="StopAudition"/>. The note grid
    /// asks only while audition is on; the keys column always plays (force).</summary>
    internal void Audition(int pitch, float velocity, bool force = false, int slot = -1)
    {
        int track = TrackOfSlot(slot >= 0 ? slot : _set.Active);
        if (AuditionOn is null || (!force && !AuditionEnabled) || (pitch == _auditionPitch && track == _auditionTrack)) return;
        StopAudition();
        if (pitch < MinPitch || pitch > MaxPitch) return;
        _auditionPitch = pitch;
        _auditionTrack = track;
        AuditionOn(pitch, Math.Clamp(velocity, 0.05f, 1f));
        _keys.InvalidateVisual();
    }
    internal void StopAudition()
    {
        if (_auditionPitch < 0) return;
        int p = _auditionPitch;
        _auditionPitch = -1;
        AuditionOff?.Invoke(p);
        _auditionTrack = -1;
        _keys.InvalidateVisual();
    }

    /// <summary>Selects every note of <paramref name="pitch"/> (⌘/Ctrl-click on a key, #47);
    /// <paramref name="add"/> keeps the current selection.</summary>
    internal void SelectPitch(int pitch, bool add)
    {
        SettlePlacement();   // a pending placement lands first: it can cut or remove notes
        if (!add) _selection.Clear();
        for (int i = 0; i < _notes.Count; i++)
            if (_notes[i].Pitch == pitch && !IsLocked(i) && !IsHiddenGhost(i)) _selection.Add(i);
        Invalidate();
        Changed?.Invoke();
    }

    // The recording take shown in this roll (#56): its held notes grow on the grid and new
    // notes settle in. Null when the roll shows any other clip.
    private RecordPreview? _recPreview;
    private double _recClipStart;
    /// <summary>Show (or, with null, hide) the recording take's held notes; clipStart is the
    /// take clip's timeline start — it moves left while early notes land.</summary>
    internal void SetRecordTake(RecordPreview? preview, double clipStart)
    {
        if (preview is null && _recPreview is null) return;
        _recPreview = preview;
        _recClipStart = clipStart;
        if (_fold) RebuildRows();   // a held key on a pitch with no folded row gets one
        _gridControl.InvalidateVisual();
    }
    /// <summary>A note's recorded MPE by <see cref="MidiNote.ExpressionId"/>, drawn over the note.
    /// Curves never change under an id, so they are fetched once. Set by the host.</summary>
    public Func<int, ExpressionPoint[]>? ExpressionOf { get; set; }
    public event Action? Changed;

    private readonly Dictionary<int, ExpressionPoint[]> _exprCache = new();
    private ExpressionPoint[] ExprOf(int id)
    {
        if (id <= 0 || ExpressionOf is null) return Array.Empty<ExpressionPoint>();
        if (!_exprCache.TryGetValue(id, out var pts)) _exprCache[id] = pts = ExpressionOf(id);
        return pts;
    }

    // Currently-pressed keys (from PollHeldNotes), for the played-key highlight.
    private readonly HashSet<int> _held = new();
    private readonly int[] _heldBuf = new int[16];
    private DispatcherTimer? _heldTimer;

    // --- per-clip view persistence (scroll/zoom don't reset when you re-enter a clip) ------
    // RowH is the keyboard's row height; PadRowH a folded kit's, when zoomed by hand (null: fitted).
    private readonly record struct ViewState(double Ppb, double Scroll, double TopRow, bool HasV, double RowH, double? PadRowH = null);
    private static readonly Dictionary<(int, int), ViewState> s_view = new();
    private (int, int) _clipKey = (int.MinValue, int.MinValue);
    private (int, int) _loadedKey = (int.MinValue, int.MinValue);   // the clip Load last showed
    // The active clip the controller lane last loaded. Separate from _clipKey: a multi-clip
    // editor clears that key (view state is not per clip), and recording still reloads the
    // same active clip.
    private (int Track, int Clip) _ctlClip = (int.MinValue, int.MinValue);
    private double? _pendingVOffset;   // absolute vertical offset to apply once the body is laid out
    private bool _pendingCenter;       // instead: centre on the clip's notes once laid out
    private bool _restoringView;       // suppress view-saves while we programmatically restore
    private bool _saveAfterApply;      // a zoom/fit queued the offset: save it once applied

    /// <summary>Identifies the edited clip so its scroll/zoom/vertical position persist across
    /// re-opens. Call before <see cref="SetNotes"/>.</summary>
    public void SetClipIdentity(int a, int b) => _clipKey = (a, b);

    private const int MinPitch = 0, MaxPitch = 127;    // C-1..G9 (full MIDI range)
    private const double KeysW = 48, RulerH = 24, VelH = 72;

    // Vertical zoom (specs/019-piano-roll-vertical-zoom): the row height is per-clip view
    // state, driven by ⌘⌥+wheel, a drag on the keys, ⌥+pinch and Fit to notes.
    private const double MinRowH = 6, DefaultRowH = 12, MaxRowH = 36;
    // Full note labels need room for the 8pt mono name: below this height the
    // keys column falls back to C-only labels so zoomed-out rows stay legible.
    private const double MinLabelRowH = 10;
    private double _rowH = DefaultRowH;   // chosen height, or 0 to fit the pitch range
    private double _pitchViewportHeight;
    private double MinimumRowH => _pitchViewportHeight > 0 ? _pitchViewportHeight / _rows.Count : MinRowH;
    // Small folded racks can start above the normal zoom ceiling when fitted.
    private double MaximumRowH => Math.Max(MaxRowH, MinimumRowH * (MaxRowH / DefaultRowH));
    internal double RowH => Math.Max(_rowH, MinimumRowH);

    // The notes on screen, in editor beats (specs/029): beats from the open clip set's origin —
    // the clip's own beats when one clip is open. _owner[i] is note i's clip (its ClipSet slot);
    // the two lists change together, only through AddNote / RemoveNoteAt / ReplaceAll.
    private readonly List<MidiNote> _notes = new();
    private readonly List<int> _owner = new();
    private ClipSet _set = ClipSet.Single(-1, -1, 0, 4);
    private readonly List<ISolidColorBrush> _slotBrushes = new();
    private double _lengthBeats = 4;   // the set's span: the scrollable range
    private readonly HashSet<int> _selection = new();   // indices into _notes
    private ISolidColorBrush _trackBrush = NotaPalette.TrackBrushes[3];   // read .Color at draw time: it follows the theme
    private Color _trackColor => _trackBrush.Color;

    // --- musical scale overlay ("Set Scale") ----------------
    // Session-global (static seed) so the chosen key/scale persists as you move
    // between clips, like a global scale setting. Off by default → chromatic, no
    // dimming. The key/scale tables are shared with the clip tools and the engine's
    // Nota Scale device (src/MidiScale.h) — see MidiScales.
    public static string[] KeyNames => MidiScales.KeyNames;
    public static string[] ScaleNames => MidiScales.Names;
    private static ushort[] ScaleMasks => MidiScales.Masks;

    private static bool s_scaleOn;
    private static int  s_root;
    private static int  s_scaleIndex;
    private bool _scaleOn = s_scaleOn;
    private int  _scaleRoot = s_root;
    private int  _scaleIndex = s_scaleIndex;

    public bool ScaleOn => _scaleOn;
    public int  ScaleRoot => _scaleRoot;
    public int  ScaleIndex => _scaleIndex;

    /// <summary>Sets the piano-roll scale overlay (key + mode). Persists across clips.</summary>
    public void SetScale(bool on, int root, int scaleIndex)
    {
        _scaleOn = s_scaleOn = on;
        _scaleRoot = s_root = ((root % 12) + 12) % 12;
        _scaleIndex = s_scaleIndex = Math.Clamp(scaleIndex, 0, ScaleMasks.Length - 1);
        Invalidate();
    }

    // In-scale when disabled → everything reads normally. Root = tonic of the key.
    private bool InScale(int pitch)
    {
        if (!_scaleOn) return true;
        int pc = (((pitch - _scaleRoot) % 12) + 12) % 12;
        return (ScaleMasks[_scaleIndex] & (1 << pc)) != 0;
    }
    private bool IsRoot(int pitch) => _scaleOn && ((((pitch - _scaleRoot) % 12) + 12) % 12) == 0;

    // Live display cursor in clip-local beats; < 0 = hidden. Updated on display frames.
    private double _playheadBeat = -1;
    private double? _referencePlayheadBeat;

    // Note clipboard, shared across clips (copy here, paste into another clip): each note at
    // its beat in the clip it was copied from, with that clip (specs/029 pastes it back there).
    private readonly record struct ClipboardNote(MidiNote Note, int TrackId, int ClipIndex);
    private static readonly List<ClipboardNote> s_clipboard = new();
    private static bool s_cutPending;

    // The last note touched — clicked, moved, resized or its velocity drawn — in any clip (#44):
    // a new note takes its length and velocity. Before any is touched, a new note is one grid
    // step at VelocityReset.Default (0.8).
    private static double s_lastLen = double.NaN;
    private static float s_lastVel = VelocityReset.Default;
    private void Remember(int i)
    {
        if (i < 0 || i >= _notes.Count) return;
        s_lastLen = _notes[i].LengthBeats;
        s_lastVel = _notes[i].Velocity;
    }
    private double NewNoteLen(double start, int slot)
    {
        double len = double.IsNaN(s_lastLen) ? MinNoteLen : Math.Max(MinNoteLen, s_lastLen);
        return AutoExpand ? len : Math.Max(MinNoteLen, Math.Min(len, _set.EditorEnd(slot) - start));
    }

    /// <summary>The clip a note drawn at <paramref name="beat"/> goes into (specs/029 FR-007):
    /// the active clip when it holds the beat, else another open, editable clip of the active
    /// clip's track that does; −1 when none does (nothing is drawn).</summary>
    private int DrawTarget(double beat)
    {
        if (AutoExpand && _set.IsEditable(_set.Active) && beat >= -_set.Origin) return _set.Active;
        if (_set.Contains(_set.Active, beat)) return _set.Active;
        int track = _set.ActiveClip.TrackId;
        for (int k = 0; k < _set.Count; k++)
            if (k != _set.Active && _set.Clips[k].TrackId == track && _set.IsEditable(k) && _set.Contains(k, beat)) return k;
        return -1;
    }

    private readonly RulerLane _ruler;
    private readonly ClipStrip _strip;
    /// <summary>A clip's name for the clip strip (null → "Track N"). Set by the host.</summary>
    public Func<int, int, string?>? ClipNameOf { get; set; }
    private readonly KeysColumn _keys;
    private readonly NoteGrid _gridControl;
    private readonly PlayheadLayer _gridPlayhead;
    private readonly PlayheadLayer _rulerPlayhead;
    private readonly VelocityLane _vel;
    private readonly Border _velHost;
    private readonly Border _overlayHost = new() { IsVisible = false, ClipToBounds = true };
    private readonly Grid _pitchBody;
    private readonly ScrollViewer _bodyScroll;
    private readonly ScrollBar _hScroll;

    // Horizontal zoom/scroll (mirrors ArrangementView). _pixelsPerBeat <= 0 means
    // "auto-fit to the viewport" until the first layout resolves it; after that the
    // user drives it with ⌘/Ctrl+wheel (zoom) and the scrollbar / Shift+wheel (scroll).
    private double _pixelsPerBeat;   // 0 = not yet fitted
    private double _scrollBeats;
    private const double MinPpb = 6, MaxPpb = 524_288;

    internal double PixelsPerBeat => _pixelsPerBeat;
    internal double ScrollBeats => _scrollBeats;
    internal double BeatToX(double b) => (b - _scrollBeats) * _pixelsPerBeat;
    internal double XToBeat(double x) => x / Math.Max(1e-6, _pixelsPerBeat) + _scrollBeats;
    internal void EnsurePpb(double viewportW)
    {
        if (_pixelsPerBeat <= 0 && viewportW > 0)
        {
            _pixelsPerBeat = Math.Clamp(viewportW / _lengthBeats, MinPpb, MaxPpb);
            // The fit happens mid-render: tell the snap chip after it, not during.
            Dispatcher.UIThread.Post(NotifyGrid);
            Dispatcher.UIThread.Post(SyncScroll);
        }
        // A newly opened multi-clip set too long to fit: start at the active clip.
        if (_pendingScrollTo is { } to && _pixelsPerBeat > 0 && viewportW > 0)
        {
            _pendingScrollTo = null;
            double vpBeats = viewportW / _pixelsPerBeat;
            _scrollBeats = Math.Clamp(to, TimelineStartBeat, Math.Max(0, _lengthBeats - vpBeats));
            Dispatcher.UIThread.Post(SyncScroll);
        }
    }

    private double TimelineStartBeat => AutoExpand ? -_set.Origin : 0;
    private double ViewportBeats => _pixelsPerBeat > 0 ? _gridControl.Bounds.Width / _pixelsPerBeat : 0;

    // A viewport of space at either edge lets any point inside the clip stay under
    // the pointer at every zoom level, even when the entire clip fits on screen.
    private double MinScrollBeats => Math.Min(VisibleRulerStart, -ViewportBeats);
    private double MaxScrollBeats => VisibleRulerEnd;

    internal void SetScrollBeats(double b)
    {
        _scrollBeats = Math.Clamp(b, MinScrollBeats, MaxScrollBeats);
        SyncScroll(); Invalidate(); SaveView();
    }

    /// <summary>Scrolls clip <paramref name="slot"/>'s start into view when it is off screen.</summary>
    public void RevealClip(int slot)
    {
        if (slot < 0 || slot >= _set.Count) return;
        double start = _set.EditorStart(slot);
        if (_pixelsPerBeat <= 0) { _pendingScrollTo = start; return; }
        double vpBeats = _gridControl.Bounds.Width / _pixelsPerBeat;
        if (start >= _scrollBeats && start < _scrollBeats + vpBeats) return;
        SetScrollBeats(start);
    }

    internal void ScrollByBeats(double delta)
    {
        FollowTimeline?.NoteManualScroll();
        SetScrollBeats(_scrollBeats + delta);
    }

    internal void ZoomAt(double factor, double beatAnchor)
    {
        EnsurePpb(_gridControl.Bounds.Width);
        double old = _pixelsPerBeat;
        _pixelsPerBeat = Math.Clamp(_pixelsPerBeat * factor, MinPpb, MaxPpb);
        if (Math.Abs(_pixelsPerBeat - old) < 1e-9) return;
        FollowTimeline?.NoteManualScroll();
        _scrollBeats = Math.Clamp(beatAnchor - (beatAnchor - _scrollBeats) * (old / _pixelsPerBeat), MinScrollBeats, MaxScrollBeats);
        SyncScroll(); Invalidate(); SaveView();
    }

    private void SyncScroll()
    {
        double vpBeats = ViewportBeats;
        if (vpBeats <= 0) return;
        double scroll = Math.Clamp(_scrollBeats, MinScrollBeats, MaxScrollBeats);
        if (scroll != _scrollBeats)
        {
            _scrollBeats = scroll;
            Invalidate();
        }
        _hScroll.ViewportSize = vpBeats;
        _hScroll.Minimum = MinScrollBeats;
        _hScroll.Maximum = MaxScrollBeats;
        _hScroll.Value = _scrollBeats;
        _hScroll.IsVisible = true;
    }

    // The keyboard is dark (nota-design "Nota Clip Editor"): white keys sit one step above
    // the panel, black keys below the well, and the lanes echo them — so the notes, not the
    // keys, are the brightest thing in the editor.
    private static readonly IBrush Bg = NotaPalette.BgSunken;
    private static readonly IBrush KeysBg = NotaPalette.Panel;
    private static readonly IBrush VelBg = NotaPalette.BgSunken;
    private static readonly IBrush KeyWhite = NotaPalette.KeyWhite;
    private static readonly IBrush KeyBlack = NotaPalette.KeyBlack;
    private static readonly IBrush LaneWhite = NotaPalette.CanvasBg;
    private static readonly IBrush LaneBlack = NotaPalette.KeyBlack;
    private static readonly IBrush LoopStrip = NotaPalette.Accent;
    private static readonly IBrush NoteSel = NotaPalette.Accent;
    private static readonly IPen NoteSelEdge = new Pen(NotaPalette.AccentBright, 1);
    private static readonly IBrush GhostFill = NotaPalette.AccentSubtle;
    private static readonly IPen GhostEdge = new Pen(NotaPalette.AccentBright, 1);
    private static readonly IBrush GhostStem = NotaPalette.AccentDim;
    private static readonly IBrush RulerBarText = NotaPalette.TextStrong;
    // Past the clip's end (seen once you zoom out): a dark wash and an Ink 2 end line, so the
    // clip's edge reads at a glance.
    private static readonly IBrush OutsideClip = NotaPalette.Wash(NotaPalette.SurfaceAbyss, 0xC8);
    // Several clips open (specs/029): the active clip's notes at full strength, the other
    // clips' quieter, and reference (locked) clips' quieter still — present, but out of the way.
    private static readonly IPen ClipEndPen = new Pen(NotaPalette.TextStrong, 1);
    // Scale overlay (specs/125, FR-010): three shades that read apart at a glance — out-of-scale
    // rows/keys under a translucent dark wash, in-scale rows a clear neutral lift, the root's
    // row the brightest. Neutral, not the accent: a key at rest is neither live nor chosen.
    private static readonly IBrush OutScaleWash = NotaPalette.Wash(NotaPalette.BgSunken, 0xB4);
    private static readonly IBrush InScaleTint = NotaPalette.Wash(NotaPalette.VizInk, 0x18);
    private static readonly IBrush RootTint = NotaPalette.Wash(NotaPalette.VizInk, 0x34);
    // The root key's edge on the grid side, and the hatch over a note outside the scale (no red
    // edge: an out-of-scale note can be meant, and red means an error elsewhere).
    private static readonly IBrush RootEdge = NotaPalette.TextPrimary;
    private static readonly IPen OutScaleHatch = new Pen(NotaPalette.Wash(NotaPalette.BgSunken, 0x8C), 1.2);
    private static readonly IPen PlayheadPen = new Pen(NotaPalette.Accent, 1);   // the playhead: 1px live cursor
    private static readonly IBrush KeyHover = NotaPalette.Wash(NotaPalette.AccentBright, 0x66);
    // Played-key highlight (currently-pressed keyboard / MIDI note): a solid key tint + a faint row wash.
    private static readonly IBrush HeldKeyFill = NotaPalette.Accent;
    private static readonly IBrush HeldRowTint = NotaPalette.Wash(NotaPalette.AccentBright, 0x30);
    private static readonly IPen KeyLine = new Pen(NotaPalette.GraphBorder, 1);
    private static readonly IPen KeyOctaveLine = new Pen(NotaPalette.BorderStrong, 1);
    private static readonly IPen RowLine = new Pen(NotaPalette.GridSubBeat, 1);
    private static readonly IPen RowOctaveLine = new Pen(NotaPalette.BorderDefault, 1);
    private static readonly IPen BeatPen = new Pen(NotaPalette.GraphBorder, 1);
    private static readonly IPen GridAccentPen = new Pen(NotaPalette.BorderStrong, 2);
    private static readonly IPen BarPen = new Pen(NotaPalette.BorderStrong, 1);
    private static readonly IPen SubBeatPen = new Pen(NotaPalette.GridSubBeat, 1);   // sub-beat grid (finer than a beat)
    private static readonly IBrush AccentBright = NotaPalette.AccentBright;
    private static readonly IBrush EdgeHighlight = NotaPalette.AccentPale;
    private static readonly IBrush MarqueeFill = NotaPalette.Wash(NotaPalette.AccentBright, 0x28);
    private static readonly IPen MarqueePen = new Pen(NotaPalette.Wash(NotaPalette.AccentBright, 0xA0), 1);
    private static readonly IBrush LabelText = NotaPalette.TextTertiary;
    private static readonly IBrush KeyLabel = NotaPalette.TextMuted;
    private static readonly IBrush KeyLabelHot = NotaPalette.TextPrimary;
    private static readonly IBrush KeyLabelOnAccent = NotaPalette.TextOnAccent;
    private static readonly IBrush Divider = NotaPalette.BorderDefault;
    // Recorded MPE over a note: the bend as the pitch line it played, pressure as a shade
    // rising from the note's floor.
    private static readonly IPen BendPen = new Pen(NotaPalette.TextPrimary, 1.25, lineCap: PenLineCap.Round);
    private static readonly IPen BendPenOnSel = new Pen(NotaPalette.TextOnAccent, 1.25, lineCap: PenLineCap.Round);
    private static readonly IBrush PressureShade = NotaPalette.Wash(NotaPalette.SurfaceAbyss, 0x66);
    private static Typeface NumFace => NotaFonts.Measure;   // values role (spec 091): read live

    // Division followed by multiplication can round down at the zoom floor.
    private double RangeH => RowH == MinimumRowH && _pitchViewportHeight > 0
        ? _pitchViewportHeight : _rows.Count * RowH;

    private void UpdatePitchExtent() => _pitchBody.Height = RangeH;

    public PianoRollView()
    {
        AddHandler(PointerPressedEvent, (_, e) => _navigationPointer = e.Pointer,
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // Clip the horizontally-scrolling lanes to their own column so notes / beat marks
        // scrolled past the left edge don't bleed over the fixed keyboard + label gutter.
        _ruler = new RulerLane(this) { ClipToBounds = true };
        _strip = new ClipStrip(this) { ClipToBounds = true, IsVisible = false, Height = ClipStrip.RowH };
        _keys = new KeysColumn(this) { ClipToBounds = true };
        _gridControl = new NoteGrid(this) { ClipToBounds = true };
        _gridPlayhead = new PlayheadLayer(this);
        _rulerPlayhead = new PlayheadLayer(this);
        _vel = new VelocityLane(this) { ClipToBounds = true };
        _expr = new ExpressionLane(this) { ClipToBounds = true };
        _ctlLane = new ControllerLane(this) { ClipToBounds = true, Focusable = true };
        TrackLaneHover(_vel); TrackLaneHover(_expr); TrackLaneHover(_ctlLane);
        _primaryControllerBody = ControllerLaneBody(_ctlLane, SelectController,
            () => SetLaneMode(LaneMode.Velocity), () => _laneMode == LaneMode.Controller,
            out _primaryControllerPicker);
        _primaryControllerScale = new ControllerValueScale(_ctlLane) { Width = 18, IsVisible = false };
        _velHost = new Border { BorderBrush = Divider, BorderThickness = new Thickness(0, 1, 0, 0), Child = _vel };

        // Body: keys pinned left, grid fills; both scroll vertically together.
        // Keep the shared extent in the same coordinates as pitch drawing and hit-testing.
        var body = _pitchBody = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions($"{KeysW},*"),
            VerticalAlignment = VerticalAlignment.Top,
            UseLayoutRounding = false,
            Height = RangeH,
        };
        _keyColumns.Add(body.ColumnDefinitions[0]);
        body.Children.Add(_keys);
        Avalonia.Controls.Grid.SetColumn(_gridControl, 1);
        body.Children.Add(_gridControl);
        Avalonia.Controls.Grid.SetColumn(_gridPlayhead, 1);
        body.Children.Add(_gridPlayhead);
        _bodyScroll = new ScrollViewer
        {
            Content = body,
            Background = Bg,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            // A press focuses the note grid (it takes the keys); the grid is taller than the
            // view, so bringing it into view on focus scrolled the rows away under the pointer
            // just as a selection started (#445).
            BringIntoViewOnFocusChange = false,
        };

        // Ruler row (corner + ruler) pinned above; velocity row pinned below.
        var rulerRow = new Grid { ColumnDefinitions = new ColumnDefinitions($"{KeysW},*"), Height = RulerH };
        _keyColumns.Add(rulerRow.ColumnDefinitions[0]);
        var corner = new Border { Background = KeysBg, BorderBrush = Divider, BorderThickness = new Thickness(0, 0, 1, 1) };
        rulerRow.Children.Add(corner);
        Avalonia.Controls.Grid.SetColumn(_ruler, 1);
        rulerRow.Children.Add(_ruler);
        Avalonia.Controls.Grid.SetColumn(_rulerPlayhead, 1);
        rulerRow.Children.Add(_rulerPlayhead);

        // The clip strip (several clips open): corner + strip, under the ruler.
        var stripRow = new Grid { ColumnDefinitions = new ColumnDefinitions($"{KeysW},*") };
        _keyColumns.Add(stripRow.ColumnDefinitions[0]);
        var stripGutter = _strip.Gutter;
        stripRow.Children.Add(stripGutter);
        _clipStripScroll.Content = stripRow;
        Avalonia.Controls.Grid.SetColumn(_strip, 1);
        stripRow.Children.Add(_strip);
        _clipStripScroll.Bind(IsVisibleProperty, _strip.GetObservable(IsVisibleProperty));

        var velRow = new Grid { ColumnDefinitions = new ColumnDefinitions($"{KeysW},*"), Height = VelH };
        _keyColumns.Add(velRow.ColumnDefinitions[0]);
        _laneRow = velRow;
        // The lane's gutter picks what it edits: velocity, or a recorded-MPE dimension.
        var velLabelHost = new Border { Background = KeysBg, BorderBrush = Divider, BorderThickness = new Thickness(0, 1, 1, 0) };
        var sidebar = new Grid { RowDefinitions = new RowDefinitions($"*,{AddLaneH}"),
            ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        sidebar.Children.Add(_laneTabs = new LaneTabs(this));
        var addLane = AddControllerLaneButton();
        Avalonia.Controls.Grid.SetRow(addLane, 1); sidebar.Children.Add(addLane);
        Avalonia.Controls.Grid.SetColumn(_primaryControllerScale, 1);
        Avalonia.Controls.Grid.SetRowSpan(_primaryControllerScale, 2);
        sidebar.Children.Add(_primaryControllerScale);
        velLabelHost.Child = sidebar;
        velRow.Children.Add(velLabelHost);
        Avalonia.Controls.Grid.SetColumn(_velHost, 1);
        velRow.Children.Add(_velHost);

        // Horizontal zoom scrollbar pinned below the velocity lane, aligned under the
        // grid (56px keys gutter on the left).
        var scrollRow = new Grid { ColumnDefinitions = new ColumnDefinitions($"{KeysW},*") };
        _keyColumns.Add(scrollRow.ColumnDefinitions[0]);
        _hScroll = new ScrollBar { Orientation = Orientation.Horizontal, Height = 10, IsVisible = false, Minimum = 0 };
        _hScroll.Scroll += (_, _) =>
        {
            FollowTimeline?.NoteManualScroll();
            SetScrollBeats(_hScroll.Value);
        };
        _gridControl.SizeChanged += (_, _) => SyncScroll();
        Avalonia.Controls.Grid.SetColumn(_hScroll, 1);
        scrollRow.Children.Add(_hScroll);

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto,Auto") };
        root.Children.Add(rulerRow);
        Avalonia.Controls.Grid.SetRow(_clipStripScroll, 1);
        root.Children.Add(_clipStripScroll);
        Avalonia.Controls.Grid.SetRow(_bodyScroll, 2);
        root.Children.Add(_bodyScroll);
        // Overlay slot over the note grid (the clip editor's Envelopes mode draws there).
        Avalonia.Controls.Grid.SetRow(_overlayHost, 2);
        _overlayHost.Margin = new Thickness(KeysW, 0, 0, 0);
        root.Children.Add(_overlayHost);
        var primaryLane = ResizableLane(velRow, () => PrimaryLaneKey, collapsible: true);
        Avalonia.Controls.Grid.SetRow(primaryLane, 3);
        root.Children.Add(primaryLane);
        var controllerRows = ControllerLaneRows();
        Avalonia.Controls.Grid.SetRow(controllerRows, 4);
        root.Children.Add(controllerRows);
        Avalonia.Controls.Grid.SetRow(scrollRow, 5);
        root.Children.Add(scrollRow);
        Content = root;

        // Persist vertical scroll per clip; apply a pending restore once the body is laid out.
        _bodyScroll.ScrollChanged += (_, _) =>
        {
            if (!_restoringView) SaveView();
            if (_referenceClips.Count > 0) _gridControl.InvalidateVisual();
        };
        _bodyScroll.LayoutUpdated += (_, _) =>
        {
            UpdatePitchViewport();
            ApplyPendingVOffset();
        };

        // Poll the pressed key(s) ~40 Hz while the editor is on screen.
        AttachedToVisualTree += (_, _) =>
        {
            if (_heldTimer is null)
            {
                _heldTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
                _heldTimer.Tick += (_, _) => PollHeld();
            }
            _heldTimer.Start();
        };
        DetachedFromVisualTree += (_, _) => { StopAudition(); _heldTimer?.Stop(); if (_held.Count > 0) { _held.Clear(); _keys.InvalidateVisual(); _gridControl.InvalidateVisual(); } };

        // The grid setting (and Quantize step) is app-wide: follow it while on screen only —
        // a roll is rebuilt for every clip, so a lasting subscription would leak.
        void OnGrid(EditorKind k) { if (k == EditorKind.PianoRoll) Invalidate(); }
        AttachedToVisualTree += (_, _) => Grids.Changed += OnGrid;
        DetachedFromVisualTree += (_, _) => Grids.Changed -= OnGrid;
    }

    private void PollHeld()
    {
        if (PollHeldNotes is null) return;
        int n = PollHeldNotes(_heldBuf);
        bool changed = n != _held.Count;
        if (!changed) { for (int i = 0; i < n; i++) if (!_held.Contains(_heldBuf[i])) { changed = true; break; } }
        if (!changed) return;
        _held.Clear();
        for (int i = 0; i < n; i++) _held.Add(_heldBuf[i]);
        _keys.InvalidateVisual();
        _gridControl.InvalidateVisual();
    }

    private void SaveView()
    {
        if (_clipKey.Item1 == int.MinValue || _pixelsPerBeat <= 0) return;
        // A fitted kit's height is refit on reopening; keep the keyboard's own for unfolding.
        double? padRowH = _fold && _rowsArePads && !_padFit ? _rowH : null;
        double topRow = Math.Max(0, _pendingVOffset ?? _bodyScroll.Offset.Y) / RowH;
        s_view[_clipKey] = new ViewState(_pixelsPerBeat, _scrollBeats, topRow, true, _rowHBeforePadFit ?? _rowH, padRowH);
    }

    private void UpdatePitchViewport()
    {
        double height = _bodyScroll.Viewport.Height;
        if (height <= 0 || height == _pitchViewportHeight) return;

        double previousRowH = RowH;
        bool hadViewport = _pitchViewportHeight > 0;
        double oldFocus = _pitchViewportHeight / 2;
        double top = _pendingVOffset ?? _bodyScroll.Offset.Y;
        _pitchViewportHeight = height;
        UpdatePitchExtent();
        if (!_pendingCenter && (hadViewport || RowH != previousRowH))
            _pendingVOffset = (top + oldFocus) * RowH / previousRowH - (hadViewport ? height / 2 : 0);
        Invalidate();
    }

    private void ApplyPendingVOffset()
    {
        if (_pendingVOffset is null && !_pendingCenter) return;
        if (_bodyScroll.Viewport.Height <= 0) return;   // not laid out yet; LayoutUpdated retries
        // Wait for the viewer to arrange the new extent before setting the offset.
        if (Math.Abs(_bodyScroll.Extent.Height - RangeH) > 1e-6) return;
        double vy = _pendingCenter ? CenterOffsetForNotes() : _pendingVOffset!.Value;
        _pendingVOffset = null; _pendingCenter = false;
        double maxY = Math.Max(0, RangeH - _bodyScroll.Viewport.Height);
        _restoringView = true;
        _bodyScroll.Offset = new Vector(_bodyScroll.Offset.X, Math.Clamp(vy, 0, maxY));
        _restoringView = false;
        if (_saveAfterApply) { _saveAfterApply = false; SaveView(); }
    }

    /// <summary>Sets the row height, keeping the pitch at <paramref name="viewportY"/> (in
    /// the body viewport) where it is, within the zoom bounds. Ignored mid note-gesture so a
    /// drag never lands on a pitch the user didn't point at. View state only — no undo.</summary>
    internal void SetRowHeightAt(double h, double viewportY)
    {
        if (_gridControl.Dragging) return;
        double h0 = RowH;
        double minimum = MinimumRowH;
        // A resize can lower the ceiling below the current zoom. Let the user step down from it.
        double maximum = Math.Max(h0, MaximumRowH);
        double chosen = h <= minimum ? 0 : Math.Min(h, maximum);
        double h1 = Math.Max(chosen, minimum);
        if (chosen == _rowH) return;
        if (h1 == h0 && chosen != 0 && _rowH == 0) return;
        _rowH = chosen;
        if (h1 == h0) { SaveView(); return; }
        PadRowsZoomed();   // a fitted kit keeps the height the user chose (a clamped no-op doesn't count)
        double c = (_pendingVOffset ?? _bodyScroll.Offset.Y) + viewportY;
        UpdatePitchExtent();
        _pendingCenter = false;
        _pendingVOffset = c * h1 / h0 - viewportY;
        _saveAfterApply = true;
        ApplyPendingVOffset();   // now if the extent already fits; LayoutUpdated otherwise
        Invalidate();
        SaveView();
    }

    private double FilledRowHeight => RowH - Math.Min(1, RowH / 3);

    internal void ZoomRowsAt(double factor, double viewportY) => SetRowHeightAt(RowH * factor, viewportY);

    /// <summary>⌘⌥ (Ctrl+Alt) + wheel: the vertical-zoom wheel, checked before ⌘ + wheel.</summary>
    private static bool IsRowZoomWheel(KeyModifiers m)
        => (m & (KeyModifiers.Control | KeyModifiers.Meta)) != 0 && (m & KeyModifiers.Alt) != 0;

    /// <summary>Fit to notes (⇧F): every note of the clip in view, one row of margin above
    /// and below, centred; an empty clip goes back to the default height around C5. Folded to a
    /// Drum Rack's pads, it fits every pad row instead, so the kit fills the editor.</summary>
    public void FitToNotes()
    {
        if (_gridControl.Dragging) return;
        double vh = _bodyScroll.Viewport.Height;
        double h = DefaultRowH;
        if (_rowsArePads) h = 0;
        else if (_notes.Count > 0 && vh > 0)
        {
            int minP = int.MaxValue, maxP = int.MinValue;
            foreach (var n in _notes) { if (n.Pitch < minP) minP = n.Pitch; if (n.Pitch > maxP) maxP = n.Pitch; }
            h = vh / (_rows.NearestRow(minP) - _rows.NearestRow(maxP) + 1 + 2);
        }
        _rowH = h <= MinimumRowH ? 0 : Math.Min(h, MaximumRowH);
        UpdatePitchExtent();
        _pendingVOffset = null; _pendingCenter = true;
        _saveAfterApply = true;
        ApplyPendingVOffset();
        Invalidate();
        SaveView();
    }

    public double LengthBeats => _lengthBeats;

    /// <summary>Beats per bar from the transport: bar lines, bar-based grid steps and ruler
    /// numbers follow the time signature.</summary>
    public int BeatsPerBar { get => _beatsPerBar; set { if (value > 0 && value != _beatsPerBar) { _beatsPerBar = value; Invalidate(); } } }
    private int _beatsPerBar = 4;
    private MeterGrid? _projectMeterGrid;
    internal MeterGrid? ProjectMeterGrid
    {
        get => _projectMeterGrid;
        set { _projectMeterGrid = value; Invalidate(); }
    }

    /// <summary>The app-wide grid state this roll reads (its setting and the Quantize step).</summary>
    internal EditorGrids Grids => EditorGrids.Shared;

    /// <summary>The snap grid at the current zoom (specs/003-adaptive-snap-grid): the step
    /// note edits snap to and the finest line drawn. Resolved on demand (allocation-free), so
    /// zoom and setting changes never leave it stale.</summary>
    internal ResolvedGrid SnapGridState => SnapGrid.Resolve(Grids.Get(EditorKind.PianoRoll), _pixelsPerBeat, _beatsPerBar);

    /// <summary>The step in effect, in beats: nudges, minimum note length, duplicate shift.</summary>
    internal double SnapStep => SnapGridState.Snap.Beats(_beatsPerBar);

    /// <summary>The shortest note an edit leaves: one step, or a 1/32 while snap is off.</summary>
    private double MinNoteLen => SnapGridState.SnapOn ? SnapStep : Math.Min(0.125, SnapStep);

    /// <summary>A beat on the grid (unchanged while snap is off).</summary>
    internal double SnapBeat(double b)
    {
        var g = SnapGridState;
        if (!g.SnapOn) return b;
        if (_projectMeterGrid is { } meter && b + RulerOrigin >= 0)
            return meter.Snap(b + RulerOrigin, g.Snap) - RulerOrigin;
        double step = g.Snap.Beats(_beatsPerBar);
        double offset = AutoExpand ? GridOffset(b, step) : 0;
        return SnapGrid.SnapBeat(b + offset, step, _beatsPerBar) - offset;
    }

    // Shift by whole grid periods so the same grid continues before editor beat zero.
    private double GridOffset(double beat, double step)
    {
        double period = Math.Max(_beatsPerBar, step);
        return Math.Ceiling(Math.Max(0, -beat) / period) * period;
    }

    // The snap grid a note stretch reads on each move: the current zoom's step, across meter changes.
    private sealed class StretchGrid(PianoRollView o) : IStretchGrid
    {
        public double Snap(double beat) => o.SnapBeat(beat);

        public double Step
        {
            get
            {
                var gridStep = o.SnapGridState.Snap;
                return o._projectMeterGrid?.Regions.Max(region => gridStep.Beats(region.BarLength)) ?? o.SnapStep;
            }
        }

        public IEnumerable<double> Lines(double from, double to) => o.EditorGridLines(from, to, o.SnapGridState.Snap);
    }

    private IEnumerable<double> EditorGridLines(double from, double to, GridStep gridStep)
    {
        if (_projectMeterGrid is { } meter)
        {
            foreach (double beat in meter.Lines(from + RulerOrigin, to + RulerOrigin, region => gridStep.Beats(region.BarLength)))
                yield return beat - RulerOrigin;
            yield break;
        }
        double step = gridStep.Beats(_beatsPerBar);
        double offset = GridOffset(from, step);
        foreach (double beat in SnapGrid.GridLines(from + offset, to + offset, step, _beatsPerBar))
            yield return beat - offset;
    }

    /// <summary>The step in effect changed (zoom, time signature, the setting) — the header
    /// snap chip relabels.</summary>
    public event Action? GridChanged;
    private ResolvedGrid _lastGrid;

    public void SetTrackColor(ISolidColorBrush b) { _trackBrush = b; Invalidate(); }
    public ISolidColorBrush TrackBrush => _trackBrush;

    // ---- the open clip set (specs/029-multi-clip-editing) ------------------------
    /// <summary>The clips this roll edits; a set of one for the single-clip editor.</summary>
    public ClipSet Clips => _set;
    public OpenClip ActiveClip => _set.ActiveClip;
    public Action<OpenClip, double, double>? CommitBoundaryTrim { get; set; }
    /// <summary>For a clip with no start to move (a Session slot, specs/144): the ruler offers
    /// only the clip's end, and a drag of it ends here with the new length. Unused while
    /// <see cref="CommitBoundaryTrim"/> is set.</summary>
    public Func<double, bool>? CommitEndTrim { get; set; }
    internal bool CanAutoExpand => CommitBoundaryTrim is not null && LaneSettings is not null;
    internal bool AutoExpand => CanAutoExpand && LaneSettings!.Current.AutoExpandMidiClip;
    internal void SetAutoExpand(bool enabled)
    {
        if (!CanAutoExpand) return;
        LaneSettings!.Current.AutoExpandMidiClip = enabled;
        LaneSettings.Save();
        SetScrollBeats(_scrollBeats);
    }
    /// <summary>Raised when another clip becomes active (strip click, a note of it clicked or
    /// drawn into) or a clip is locked / unlocked; the header, inspector and envelopes follow.</summary>
    public event Action? ActiveClipChanged;
    /// <summary>Arrangement beat of editor beat 0 — the host converts playhead and seek with it.</summary>
    public double Origin => _set.Origin;
    /// <summary>Length of the active clip (the inspector's LENGTH / LOOP).</summary>
    public double ActiveLengthBeats => _set.ActiveClip.LengthBeats;

    /// <summary>Note i's colour: its articulation's when notes are coloured by articulation and it
    /// has one to show (specs/085, FR-015), else the track colour of its clip (the active colour for
    /// a one-clip set). Selected, ghost and locked notes are drawn by their own branches.</summary>
    private Color ColorOf(int i)
    {
        if (NoteColorByArticulation && ArticulationColourOf(i) is Color art) return art;
        int s = i >= 0 && i < _owner.Count ? _owner[i] : 0;
        return s < _slotBrushes.Count && _set.IsMulti ? _slotBrushes[s].Color : _trackColor;
    }
    internal Color SlotColor(int slot) => slot < _slotBrushes.Count && _set.IsMulti ? _slotBrushes[slot].Color : _trackColor;
    /// <summary>Whether note i belongs to a reference (read-only) clip.</summary>
    internal bool IsLocked(int i) => i >= 0 && i < _owner.Count && !_set.IsEditable(_owner[i]);

    private void AddNote(MidiNote n, int owner) { _notes.Add(n); _owner.Add(owner); }
    private void RemoveNoteAt(int i) { _notes.RemoveAt(i); _owner.RemoveAt(i); _expr?.ForgetStalePoints(); }
    private void ReplaceAll(IEnumerable<MidiNote> notes, IEnumerable<int> owners)
    {
        var n = notes.ToList(); var o = owners.ToList();   // either may alias the lists being replaced
        _notes.Clear(); _notes.AddRange(n);
        _owner.Clear(); _owner.AddRange(o);
        System.Diagnostics.Debug.Assert(_notes.Count == _owner.Count);
        _expr?.ForgetStalePoints();
    }
    private void RemoveWhere(Func<int, bool> drop)
    {
        for (int i = _notes.Count - 1; i >= 0; i--) if (drop(i)) RemoveNoteAt(i);
    }

    /// <summary>Loads one clip's notes (clip-local beats); the Session slot editor and anything
    /// that edits a single clip without a <see cref="ClipSet"/>.</summary>
    public void SetNotes(IEnumerable<MidiNote> notes, double lengthBeats, bool recordingRefresh = false)
    {
        _gridControl.CancelDuplicateBeforeReload();
        var list = notes.ToList();
        // The clip keeps its real length (a Session loop can be a quarter beat); only the span shown is at least a beat.
        _set = ClipSet.Single(-1, -1, 0, lengthBeats > 0 ? lengthBeats : 1);
        _slotBrushes.Clear();
        Load(list, Enumerable.Repeat(0, list.Count), Math.Max(1, lengthBeats), recordingRefresh);
    }

    /// <summary>Loads a set of clips (specs/029): <paramref name="perClip"/> holds each clip's
    /// notes in its own beats; <paramref name="brushOf"/> gives a track's colour. A set of one is
    /// exactly the single-clip editor.</summary>
    public void SetClips(ClipSet set, IReadOnlyList<ClipNotes> perClip, Func<int, ISolidColorBrush> brushOf,
        bool keepSelection = false, bool recordingRefresh = false, bool keepPlacement = false, bool preserveView = false)
    {
        _gridControl.CancelDuplicateBeforeReload();
        // A track-mode set refreshed for the same track (a clip drawn, split, pasted; undo)
        // keeps the zoom, scroll and note selection the user is working with (specs/059).
        bool sameSet = ReferenceEquals(set, _set);
        bool sameTrack = _set.TrackMode && set.TrackMode && _set.ActiveClip.TrackId == set.ActiveClip.TrackId;
        bool preserveRecordingView = sameSet && (recordingRefresh || preserveView);
        bool keepView = _pixelsPerBeat > 0 && (sameTrack || preserveRecordingView || sameSet && keepSelection);
        var kept = keepSelection || (keepView && sameTrack) ? SelectedNotesAbsolute() : null;
        bool rescroll = !keepView && !sameSet && set.IsMulti;
        // The clip set can be updated in place before a reload. Keep the same Arrangement
        // beat at the left edge if a recording changed the clip's local origin.
        if (keepView && preserveRecordingView) _scrollBeats += _loadedOrigin - set.Origin;
        _set = set;
        _slotBrushes.Clear();
        foreach (var c in set.Clips) _slotBrushes.Add(brushOf(c.TrackId));
        _trackBrush = _slotBrushes[set.Active];
        var notes = new List<MidiNote>(); var owners = new List<int>();
        set.Merge(perClip, notes, owners);
        // Multi-clip view state is not remembered per clip: fit the span, then show the active clip.
        if (set.IsMulti) _clipKey = (int.MinValue, int.MinValue);
        _keepViewOnLoad = keepView;
        try { Load(notes, owners, Math.Max(1, set.SpanBeats), recordingRefresh, keepPlacement); }
        finally { _keepViewOnLoad = false; }
        if (kept is not null && !_gridControl.HasValueDrag) RestoreSelection(kept, keepPlacement);
        if (rescroll) _pendingScrollTo = set.EditorStart(set.Active);
        ActiveClipChanged?.Invoke();
    }

    private double? _pendingScrollTo;   // editor beat to bring into view once the zoom is fitted
    private double _loadedOrigin;      // last origin before the host updates the clip set in place
    private bool _keepViewOnLoad;       // Load keeps the current zoom, scroll and rows (SetClips)

    // The selected notes as (clip, arrangement start, pitch, length): they survive a reload that
    // renumbers the notes, as long as the clip they sit in keeps its index.
    private List<((int Track, int Clip) Clip, double Start, MidiNote Note)> SelectedNotesAbsolute()
    {
        var list = new List<((int Track, int Clip) Clip, double Start, MidiNote Note)>();
        foreach (int i in _selection)
        {
            if (i < 0 || i >= _notes.Count || _owner[i] >= _set.Count) continue;
            var c = _set.Clips[_owner[i]];
            var note = _notes[i];
            double start = _set.Origin + note.StartBeat;
            note = note with { StartBeat = 0 };
            list.Add(((c.TrackId, c.ClipIndex), start, note));
        }
        return list;
    }

    private void RestoreSelection(List<((int Track, int Clip) Clip, double Start, MidiNote Note)> kept, bool keepPlacement)
    {
        if (kept.Count == 0) return;
        for (int i = 0; i < _notes.Count; i++)
        {
            if (IsLocked(i) || IsHiddenGhost(i)) continue;
            var c = _set.Clips[_owner[i]];
            var note = _notes[i];
            double start = _set.Origin + note.StartBeat;
            note = note with { StartBeat = 0 };
            int match = kept.FindIndex(k => k.Clip == (c.TrackId, c.ClipIndex)
                && Math.Abs(k.Start - start) < 1e-9
                && (keepPlacement ? (k.Note == note)
                    : k.Note.Pitch == note.Pitch && Math.Abs(k.Note.LengthBeats - note.LengthBeats) < 1e-9));
            if (match < 0) continue;
            _selection.Add(i);
            // A pasted note can sit exactly on its original. Keep only one occurrence selected.
            if (keepPlacement) kept.RemoveAt(match);
        }
        Invalidate();
        Changed?.Invoke();   // Load announced an empty selection: the inspector shows these notes again
    }

    /// <summary>Makes clip <paramref name="slot"/> the active one (a locked clip is unlocked).
    /// A pending placement lands first.</summary>
    public void SetActiveClip(int slot)
    {
        if (slot == _set.Active && _set.IsEditable(slot)) return;
        SettlePlacement();
        if (!_set.SetActive(slot)) return;
        _selection.RemoveWhere(IsHiddenGhost);
        _trackBrush = slot < _slotBrushes.Count ? _slotBrushes[slot] : _trackBrush;
        DropControllerCache();
        _ctlClip = (_set.ActiveClip.TrackId, _set.ActiveClip.ClipIndex);
        _ctlLane.ResetGesture();
        Invalidate();
        ActiveClipChanged?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>Locks (<paramref name="on"/>) or unlocks clip <paramref name="slot"/> as a
    /// read-only reference. Refused for the active clip. Its notes leave the selection.</summary>
    public bool SetReference(int slot, bool on)
    {
        SettlePlacement();
        if (!_set.SetReference(slot, on)) return false;
        if (on) _selection.RemoveWhere(i => i < _owner.Count && _owner[i] == slot);
        Invalidate();
        ActiveClipChanged?.Invoke();
        Changed?.Invoke();
        return true;
    }

    /// <summary>The track a note being heard plays on (its own clip's track); −1 for the host's
    /// own track. Read by the host's <see cref="AuditionOn"/> / <see cref="AuditionOff"/>.</summary>
    public int AuditionTrackId => _auditionTrack;
    private int _auditionTrack = -1;
    private int TrackOfSlot(int slot) => slot >= 0 && slot < _set.Count ? _set.Clips[slot].TrackId : -1;

    private void Load(IEnumerable<MidiNote> notes, IEnumerable<int> owners, double lengthBeats, bool recordingRefresh,
        bool keepPlacement = false)
    {
        // A reload ends any preview in flight; the backup and its owners go together, or the
        // next preview would pair a fresh backup with the old owners and index past it (#648).
        _previewBackup = null;
        _previewOwners = null;
        _ghosts.Clear();
        ForgetLinkedPreview?.Invoke();
        if (!keepPlacement) _placementPending = false;
        // A Session slot has no live path, so a velocity-wheel burst lives only in _notes until
        // the idle timer commits it. Recording reloads this roll ~60 Hz; dropping the burst
        // here would throw those edits away. Keep them across that reload of the same clip.
        // Undo and redo close the burst first (EndVelocityWheel), so this reload is the
        // engine's notes and the next wheel opens its own undo step. A different clip
        // commits first, then loads.
        List<(int Pitch, double Start, float Velocity)>? burstVel = null;
        bool sameClip = _clipKey.Item1 != int.MinValue && _clipKey == _loadedKey;
        // _clipKey is cleared for every multi-clip reload, so it cannot say whether the
        // controller's clip is the same one. The lane edits the active clip; match that.
        bool sameController = _set.IsMulti
            ? _ctlClip.Track != int.MinValue
              && _set.ActiveClip.TrackId == _ctlClip.Track
              && _set.ActiveClip.ClipIndex == _ctlClip.Clip
            : sameClip;
        if (!_velWheelBurst || !sameClip)
        {
            EndVelocityWheel();   // a Session slot commits it before the notes are replaced
        }
        else if (VelBurstHolds)
        {
            burstVel = new(_notes.Count);
            for (int i = 0; i < _notes.Count; i++)
                burstVel.Add((_notes[i].Pitch, _notes[i].StartBeat, _notes[i].Velocity));
        }
        // A reload of the same clip (recording reloads ~60 Hz) keeps a lane's drag going on
        // the fresh curve; another clip cancels every lane's gesture.
        DropControllerCache(cancelGestures: !sameController);
        _ctlLane.OnClipReloaded(sameController);
        foreach (var item in _controllerLanes) item.Lane.OnClipReloaded(sameController);
        _ctlClip = (_set.ActiveClip.TrackId, _set.ActiveClip.ClipIndex);
        var dragPreview = _gridControl.NotePreviewBeforeReload(recordingRefresh);
        ReplaceAll(notes, owners);
        if (dragPreview is null) _gridControl.MarkNoteDragAfterReload();
        // What the engine holds is what was just loaded, before a held burst's velocities go
        // back on top: they were never pushed, so closing the burst must still find them new.
        if (burstVel is not null) RememberCommitted();
        if (burstVel is not null)
        {
            var used = new bool[burstVel.Count];
            for (int i = 0; i < _notes.Count; i++)
            {
                var n = _notes[i];
                for (int k = 0; k < burstVel.Count; k++)
                {
                    if (used[k]) continue;
                    var (pitch, start, vel) = burstVel[k];
                    if (pitch != n.Pitch || Math.Abs(start - n.StartBeat) > 1e-4) continue;
                    used[k] = true;
                    if (vel != n.Velocity) { n = n with { Velocity = vel }; _notes[i] = n; }
                    break;
                }
            }
            if (_velBurstHeld) KeepHeldBurst();
        }
        _lengthBeats = lengthBeats;
        _selection.Clear();
        _strip.Relayout();
        if (burstVel is null) RememberCommitted();
        if (dragPreview is not null) _gridControl.RestoreNotePreview(dragPreview);
        _loadedOrigin = _set.Origin;

        // Restore this clip's saved scroll/zoom if we've edited it before; otherwise fit the
        // length horizontally and centre vertically on the clip's own notes at the default
        // row height. Row heights are per clip: zooming one never changes another.
        bool saved = s_view.TryGetValue(_clipKey, out var vs) && vs.HasV;
        // The same clip reloaded (undo, a recording pass): a folded kit keeps the rows it has,
        // fitted or zoomed by hand. The saved height is the keyboard's, for unfolding.
        bool reload = _clipKey.Item1 != int.MinValue && _clipKey == _loadedKey;
        _loadedKey = _clipKey;
        bool keepView = _keepViewOnLoad || _gridControl.HasValueDrag;
        if (!keepView) _saveAfterApply = false;   // a zoom queued on the previous clip must not save onto this one
        bool keepKitRows = (reload && _fold && _rowsArePads) || keepView;
        if (!keepKitRows) _rowH = saved ? vs.RowH : DefaultRowH;
        UpdatePitchExtent();
        if (keepView)
        {
            // The same track's clips refreshed: stay where the user is (the span may have changed).
            _scrollBeats = Math.Clamp(_scrollBeats, MinScrollBeats, MaxScrollBeats);
            _pendingVOffset ??= _bodyScroll.Offset.Y;
            _pendingCenter = false;
            SyncScroll();
        }
        else if (saved)
        {
            _pixelsPerBeat = Math.Clamp(vs.Ppb, MinPpb, MaxPpb);
            _scrollBeats = vs.Scroll;
            SyncScroll();
            _pendingVOffset = vs.TopRow * RowH; _pendingCenter = false;
        }
        else
        {
            _pixelsPerBeat = 0;   // auto-fit to length on next layout
            _scrollBeats = 0;
            _pendingVOffset = null; _pendingCenter = true;
        }
        Invalidate();
        if (!keepKitRows) RefitPadsOnClipLoad(saved ? vs.PadRowH : null);   // another clip: a folded kit fits (or takes its zoom) again
        Changed?.Invoke();
        ApplyPendingVOffset();   // apply now if laid out; LayoutUpdated retries otherwise
    }

    // Vertical offset that centres the clip's note range (falls back to ~C5 for an empty clip).
    private double CenterOffsetForNotes()
    {
        double vh = _bodyScroll.Viewport.Height;
        if (vh <= 0) vh = 12 * RowH;
        if (_notes.Count > 0)
        {
            int minP = int.MaxValue, maxP = int.MinValue;
            foreach (var n in _notes) { if (n.Pitch < minP) minP = n.Pitch; if (n.Pitch > maxP) maxP = n.Pitch; }
            double mid = (_rows.NearestRow(minP) + _rows.NearestRow(maxP) + 1) * 0.5;
            return Math.Max(0, mid * RowH - vh * 0.5);
        }
        return Math.Max(0, _rows.NearestRow(72) * RowH);   // C5 near the top
    }

    public string SelectionInfo
    {
        get
        {
            if (_selection.Count == 0) return Loc.T("piano_roll.no_selection");
            if (_selection.Count == 1)
            {
                int i = _selection.First();
                if (i >= 0 && i < _notes.Count)
                {
                    var n = _notes[i];
                    return Loc.F("piano_roll.1_note_vel", NoteName(n.Pitch), (int)Math.Round(n.Velocity * 127));
                }
            }
            return Loc.F("piano_roll.notes", _selection.Count);
        }
    }

    /// <summary>True when the interactive note grid holds keyboard focus (so Cmd+D
    /// duplicates notes rather than the arrangement clip).</summary>
    public bool GridFocused => _gridControl.IsFocused;

    /// <summary>Duplicates the selected notes, shifted right by the selection span, and
    /// selects the copies. Returns false if nothing was selected (or nothing fits). Undoable
    /// (one Commit). Copies follow the same reach as moved notes (specs/029).</summary>
    public bool DuplicateSelection()
    {
        SettlePlacement();
        var sel = _selection.Where(i => i >= 0 && i < _notes.Count).ToList();
        if (sel.Count == 0) return false;
        double minStart = double.MaxValue, maxEnd = double.MinValue;
        foreach (int i in sel) { var n = _notes[i]; minStart = Math.Min(minStart, n.StartBeat); maxEnd = Math.Max(maxEnd, n.StartBeat + n.LengthBeats); }
        double shift = Math.Max(SnapStep, maxEnd - minStart);
        var copies = new List<MidiNote>(sel.Count);
        var lengths = new List<(int, double)>();
        var copyOwners = new List<int>(sel.Count);
        foreach (int i in sel)
        {
            // Each copy lands where the shift puts it: in its own clip, or — past the seam — in
            // the next open clip of its track (as a moved note would). Past every open clip it is
            // dropped, as a paste past the clip's end is, instead of piling up at the edge.
            var n = _notes[i];
            n = n with { StartBeat = n.StartBeat + (shift) };
            int slot = AutoExpand ? _owner[i] : _set.ShiftTarget(_owner[i], n.StartBeat);
            if (slot < 0) continue;
            double end = _set.EditorEnd(slot);
            if (!AutoExpand && n.StartBeat + n.LengthBeats > end)
                n = n with { LengthBeats = Math.Max(MinNoteLen, end - n.StartBeat) };
            lengths.Add((copies.Count, _notes[i].LengthBeats));
            copies.Add(n);
            copyOwners.Add(slot);
        }
        if (copies.Count == 0) return false;
        RetimePitches(copies, lengths, duplicate: true);
        // Like a duplicated clip in the arrangement, the copies overwrite what they land on
        // straight away, with the same rule a settled placement uses (NoteOverwrite).
        int baseIdx = _notes.Count;
        for (int k = 0; k < copies.Count; k++) AddNote(copies[k], copyOwners[k]);
        var placed = Enumerable.Range(baseIdx, copies.Count).ToList();
        var settled = new List<MidiNote>(_notes.Count);
        var placedOut = new List<int>(copies.Count);
        var ownersOut = new List<int>(_notes.Count);
        NoteOverwrite.Settle(_notes, placed, settled, placedOut, _owner, ownersOut);
        ReplaceAll(settled, ownersOut);
        _selection.Clear();
        _selection.UnionWith(placedOut);
        Invalidate();
        CommitNotes();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Removes the selected notes. Undoable (one Commit).</summary>
    public bool DeleteSelection()
    {
        if (_selection.Count == 0) return false;
        _placementPending = false;   // the placed notes are what goes
        foreach (int i in _selection.OrderByDescending(x => x))
            if (i >= 0 && i < _notes.Count) RemoveNoteAt(i);
        _selection.Clear();
        Invalidate();
        CommitNotes();
        Changed?.Invoke();
        return true;
    }

    /// <summary>True when the scale overlay is on and some editable note falls outside it.</summary>
    public bool HasOutOfScaleNotes
    {
        get
        {
            if (!_scaleOn) return false;
            for (int i = 0; i < _notes.Count; i++) if (!IsLocked(i) && !InScale(_notes[i].Pitch)) return true;
            return false;
        }
    }

    /// <summary>Removes every editable note outside the scale overlay. No-op with the scale off.
    /// Undoable (one Commit).</summary>
    public bool RemoveOutOfScaleNotes()
    {
        if (!HasOutOfScaleNotes) return false;
        SettlePlacement();
        RemoveWhere(i => !IsLocked(i) && !InScale(_notes[i].Pitch));
        _selection.Clear();
        Invalidate();
        CommitNotes();
        Changed?.Invoke();
        return true;
    }

    // --- clip-tool preview -------------------------------------------------------
    // A tool's result is shown in the roll and streamed to the engine with no undo
    // checkpoint, exactly like a note drag, so the knobs are audible while they move.
    // The clips' own notes are held here until the preview is applied or dropped.
    private List<MidiNote>? _previewBackup;
    private List<int>? _previewOwners;

    public bool Previewing => _previewBackup is not null;

    // Indices into _notes that a running preview added; empty when nothing is previewing.
    private readonly HashSet<int> _ghosts = new();
    private bool IsGhost(int i) => _previewBackup is not null && _ghosts.Contains(i);
    private static (int, long, long, int) NoteKey(MidiNote n)
        => (n.Pitch, (long)Math.Round(n.StartBeat * 1e4), (long)Math.Round(n.LengthBeats * 1e4), (int)Math.Round(n.Velocity * 127));

    /// <summary>The clip's notes ignoring any preview in flight — what a tool reads.</summary>
    public IReadOnlyList<MidiNote> SourceNotes => _previewBackup ?? _notes;

    /// <summary>Indices into <see cref="SourceNotes"/> that are selected. Only meaningful
    /// while no preview is running, which is when a tool captures its working set.</summary>
    public IReadOnlyCollection<int> SelectionIndices => _selection;

    /// <summary>Every open clip's notes (clip-local beats) ignoring a preview in flight, and
    /// each clip's selected notes as indices into its own list — a tool's per-clip working set
    /// (specs/029: a tool runs once per clip, so what it adds stays in that clip).</summary>
    public (List<ClipNotes> Clips, List<HashSet<int>> Selected) SourceByClip()
    {
        var notes = _previewBackup ?? _notes;
        var owners = _previewOwners ?? _owner;
        var clips = _set.Split(notes, owners);
        var selected = new List<HashSet<int>>(clips.Count);
        var local = new int[clips.Count];
        for (int k = 0; k < clips.Count; k++) selected.Add(new HashSet<int>());
        for (int i = 0; i < notes.Count; i++)
        {
            int o = owners[i];
            if (o < 0 || o >= clips.Count) continue;
            if (_previewBackup is null && _selection.Contains(i)) selected[o].Add(local[o]);
            local[o]++;
        }
        return (clips, selected);
    }

    /// <summary>Puts a tool's result on screen and in the engine without touching undo.</summary>
    public void ShowPreview(IReadOnlyList<MidiNote> notes)
        => ShowPreview(new[] { new ClipNotes(_set.ActiveClip.TrackId, _set.ActiveClip.ClipIndex, notes) });

    /// <summary>As <see cref="ShowPreview(IReadOnlyList{MidiNote})"/> for several clips: each
    /// entry replaces its clip's notes (clip-local beats); clips without an entry keep theirs.</summary>
    public void ShowPreview(IReadOnlyList<ClipNotes> perClip)
    {
        // The tool computed its result from the notes as they stand, so a pending placement
        // is part of what it replaces; settling now would only reshuffle stale indices.
        _placementPending = false;
        _previewBackup ??= new List<MidiNote>(_notes);
        _previewOwners ??= new List<int>(_owner);
        var merged = _set.Split(_previewBackup, _previewOwners);
        foreach (var cn in perClip)
        {
            int slot = _set.IndexOf(cn.TrackId, cn.ClipIndex);
            if (_set.Count == 1) slot = 0;   // a one-clip set: whatever its ids, the result is its
            if (slot >= 0) merged[slot] = new ClipNotes(merged[slot].TrackId, merged[slot].ClipIndex, cn.Notes);
        }
        var notes = new List<MidiNote>(); var owners = new List<int>();
        _set.Merge(merged, notes, owners);
        ReplaceAll(notes, owners);
        // What the tool added (not in the clip before) draws as a brass outline over the notes.
        var before = new HashSet<(int, int, long, long, int)>(Enumerable.Range(0, _previewBackup.Count)
            .Select(i => Keyed(_previewBackup[i], _previewOwners[i])));
        _ghosts.Clear();
        for (int i = 0; i < _notes.Count; i++) if (!before.Contains(Keyed(_notes[i], _owner[i]))) _ghosts.Add(i);
        _selection.Clear();
        EnsureNotesVisible();
        Invalidate();
        if (HasOpenLinkedCopies?.Invoke() == true && PreviewLinkedClips is not null)
        {
            var baseline = _set.Split(_previewBackup, _previewOwners);
            var preview = _set.Split(_notes, _owner);
            var changed = preview.Where((clip, slot) => !SameNotes(clip.Notes, baseline[slot].Notes)).ToList();
            PreviewLinkedClips(changed, baseline);
        }
        else PushLive(_notes, _owner);
        Changed?.Invoke();

        static (int, int, long, long, int) Keyed(MidiNote n, int o) { var k = NoteKey(n); return (o, k.Item1, k.Item2, k.Item3, k.Item4); }
    }

    /// <summary>Centres the pitch range when not one note is on screen — which is what a
    /// generator writing into a different register leaves behind. A preview you cannot see
    /// is worse than no preview; scrolling only when nothing is visible keeps the view put
    /// for every ordinary edit.</summary>
    public void EnsureNotesVisible()
    {
        if (_notes.Count == 0) return;
        double vh = _bodyScroll.Viewport.Height;
        if (vh <= 0) { _pendingCenter = true; return; }
        double top = _bodyScroll.Offset.Y, bottom = top + vh;
        foreach (var n in _notes)
        {
            double y = PitchY(n.Pitch);
            if (y >= top && y + RowH <= bottom) return;
        }
        _pendingVOffset = CenterOffsetForNotes();
        ApplyPendingVOffset();
    }

    /// <summary>Drops the preview and puts the clip back, again without an undo entry —
    /// so a tool the user backed out of leaves no trace in the history.</summary>
    public void CancelPreview()
    {
        if (_previewBackup is null) return;
        ReplaceAll(_previewBackup, _previewOwners!);
        _previewBackup = null;
        _previewOwners = null;
        _selection.Clear();
        Invalidate();
        RestoreLinkedPreview?.Invoke();
        PushLive(_notes, _owner);
        Changed?.Invoke();
    }

    /// <summary>Keeps the previewed notes as one undoable edit.</summary>
    public void ApplyPreview()
    {
        if (_previewBackup is null) return;
        _placementPending = false;
        var original = _previewBackup;
        var originalOwners = _previewOwners!;
        _selection.Clear();
        Invalidate();
        // A commit checkpoints whatever the engine currently holds — and the live stream
        // has already put the preview there, so committing straight away would make undo
        // land on the preview. Rewind the engine to the clip's own notes first (no undo
        // step of its own), then commit, so the one entry points at the original.
        PushLive(original, originalOwners);
        CommitNotes();
        Changed?.Invoke();
    }

    // ---- pushing notes to the engine -------------------------------------------------
    /// <summary>Several-clip commit (specs/029): the clips whose notes changed, each in its own
    /// beats. The host makes one undo step of the whole list. When set, it replaces
    /// <see cref="Commit"/>.</summary>
    public Action<IReadOnlyList<ClipNotes>, IReadOnlyList<ClipNotes>?>? CommitClips { get; set; }
    /// <summary>Live, no-undo variant of <see cref="CommitClips"/> (drags, tool previews).</summary>
    public Action<IReadOnlyList<ClipNotes>>? CommitClipsLive { get; set; }

    internal Func<bool>? HasOpenLinkedCopies { get; set; }
    internal Action<List<ClipNotes>, IReadOnlyList<ClipNotes>>? PreviewLinkedClips { get; set; }
    internal Action? RestoreLinkedPreview { get; set; }
    internal Action? ForgetLinkedPreview { get; set; }

    // Commit linked copies together at the end of the gesture, from a common baseline.
    private bool HasLivePath => (CommitClipsLive is not null || CommitLive is not null)
        && HasOpenLinkedCopies?.Invoke() != true;

    // What each clip holds in the engine as far as this roll knows: what it loaded or last pushed.
    private MidiNote[][] _pushed = Array.Empty<MidiNote[]>();

    private void RememberCommitted()
        => _pushed = _set.Split(_notes, _owner).Select(c => c.Notes.ToArray()).ToArray();

    private static bool SameNotes(IReadOnlyList<MidiNote> a, IReadOnlyList<MidiNote> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < b.Count; i++)
        {
            // Every field, the articulation included (specs/085): an edit to any of them must reach the engine.
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    // The clips whose notes differ from what was last pushed — or, for the undo seed of a
    // drag, every editable clip (a drag may carry notes into any of them).
    private List<ClipNotes> DirtyClips(IReadOnlyList<MidiNote> notes, IReadOnlyList<int> owners, bool all)
    {
        var split = _set.Split(notes, owners);
        if (_pushed.Length != split.Count) _pushed = new MidiNote[split.Count][];
        var dirty = new List<ClipNotes>();
        for (int k = 0; k < split.Count; k++)
        {
            bool changed = _pushed[k] is null || !SameNotes(split[k].Notes, _pushed[k]);
            if (!changed && !(all && _set.IsEditable(k))) continue;
            _pushed[k] = split[k].Notes.ToArray();
            dirty.Add(split[k]);
        }
        return dirty;
    }

    /// <summary>Pushes a note set as one undoable edit. Any clip-tool preview in flight is
    /// superseded — the notes on screen become the clip's own and the tools rail re-reads
    /// them on the next <see cref="Changed"/>. Without this, quantizing (or drawing a note)
    /// while a generator previewed would leave the rail holding a baseline it could later
    /// revert the clip to. <paramref name="seed"/>: the pre-drag state that seeds a drag's
    /// undo step — every editable clip goes.</summary>
    private void CommitNotes(IReadOnlyList<MidiNote>? notes = null, IReadOnlyList<int>? owners = null, bool seed = false)
    {
        bool pendingDraw = _gridControl.ClearPendingDraw();
        // Backstop: an edit that did not close the velocity burst first must not leave the
        // timer to commit it again later, nor fold it silently into this edit unannounced.
        if (_velWheelBurst && VelBurstHolds) EndVelocityWheel();
        RestoreLinkedPreview?.Invoke();
        _previewBackup = null;
        _previewOwners = null;
        notes ??= _notes;
        owners ??= _owner;
        if (CommitClips is not null)
        {
            // A recording refresh may have been deferred. Pass the last loaded notes
            // so the host can apply just this edit to the current engine clip.
            var baseline = pendingDraw || HasOpenLinkedCopies?.Invoke() == true ? _set.Clips.Select((clip, slot) =>
                new ClipNotes(clip.TrackId, clip.ClipIndex, _pushed[slot])).ToArray() : null;
            var dirty = DirtyClips(notes, owners, seed);
            if (dirty.Count > 0) CommitClips(dirty, baseline);
        }
        else Commit?.Invoke(notes);
    }

    internal void FlushPendingDraw() => _gridControl.FlushPendingDraw();
    internal bool HasPendingDraw => _gridControl.HasPendingDraw;

    /// <summary>Streams notes to the engine with no undo checkpoint.</summary>
    private void PushLive(IReadOnlyList<MidiNote> notes, IReadOnlyList<int> owners)
    {
        if (HasOpenLinkedCopies?.Invoke() == true) return;
        if (CommitClipsLive is not null)
        {
            var dirty = DirtyClips(notes, owners, false);
            if (dirty.Count > 0) CommitClipsLive(dirty);
        }
        else CommitLive?.Invoke(notes);
    }

    /// <summary>Moves note starts toward the Quantize step (its own value, never the zoom's).
    /// Notes of reference clips stay put.</summary>
    internal double QuantizeStrength { get; set; } = 0.8;

    public void Quantize() => Quantize(QuantizeStrength, selectedOnly: false);

    public void QuantizeSelection() => Quantize(1, selectedOnly: true);

    private void Quantize(double strength, bool selectedOnly)
    {
        if (selectedOnly && _selection.Count == 0) return;
        SettlePlacement();
        if (selectedOnly && _selection.Count == 0) return;
        double qStep = Grids.Quantize.Beats(_beatsPerBar);
        bool selected = _selection.Count > 0;
        bool changed = false;
        for (int i = 0; i < _notes.Count; i++)
        {
            if (IsLocked(i)) continue;
            var n = _notes[i];
            int owner = _owner[i];
            if (selected ? !_selection.Contains(i) : owner != _set.Active) continue;
            double q = SnapGrid.SnapBeat(n.StartBeat, qStep, _beatsPerBar);
            double lo = _set.EditorStart(owner);
            double hi = _set.EditorEnd(owner) - n.LengthBeats;
            // A trim can retain notes that cross either edge. Keep their timing intact.
            if (n.StartBeat < lo || n.StartBeat > hi) continue;
            if (selectedOnly && (q < lo || q > hi))
            {
                double limit = Math.Clamp(q, lo, hi);
                q = SnapGrid.GridLines(Math.Max(lo, limit - qStep), Math.Min(hi, limit + qStep), qStep, _beatsPerBar)
                    .Where(beat => beat >= lo && beat <= hi)
                    .OrderBy(beat => Math.Abs(beat - n.StartBeat))
                    .DefaultIfEmpty(n.StartBeat).First();
            }
            double start = Math.Clamp(n.StartBeat + (q - n.StartBeat) * strength, lo, hi);
            if (Math.Abs(start - n.StartBeat) < 1e-9) continue;
            n = n with { StartBeat = start };
            _notes[i] = n;
            changed = true;
        }
        if (!changed) return;
        Invalidate();
        CommitNotes();
        Changed?.Invoke();
    }

    public void TransposeBy(int semis)
    {
        SettlePlacement();
        for (int i = 0; i < _notes.Count; i++)
        {
            if (IsLocked(i)) continue;
            var n = _notes[i];
            n = n with { Pitch = Math.Clamp(n.Pitch + semis, 0, 127) };
            _notes[i] = n;
        }
        Invalidate();
        CommitNotes();
        Changed?.Invoke();
    }

    /// <summary>Updates the cursor overlays in editor beats, clip-local for a single clip.</summary>
    public void SetPlayhead(double clipLocalBeat, bool playing)
        => SetPlayhead(clipLocalBeat, playing, _showArrangementPlayhead);

    private void SetPlayhead(double clipLocalBeat, bool show, bool showArrangement)
    {
        double? before = DisplayPlayheadBeat;
        _showArrangementPlayhead = showArrangement;
        _referencePlayheadBeat = show && clipLocalBeat + Origin >= 0 ? clipLocalBeat : null;
        _playheadBeat = show && clipLocalBeat >= 0 && clipLocalBeat <= _lengthBeats ? clipLocalBeat : -1;
        if (DisplayPlayheadBeat != before) InvalidatePlayhead();
    }

    private void InvalidatePlayhead()
    {
        _gridPlayhead.InvalidateVisual();
        _rulerPlayhead.InvalidateVisual();
    }

    // Separate render nodes retain the grid's notes and ruler labels between cursor frames.
    // Being siblings in their existing cells keeps clipping, scroll and pointer routing intact.
    private sealed class PlayheadLayer : Control
    {
        private readonly PianoRollView _o;
        public PlayheadLayer(PianoRollView o)
        {
            _o = o;
            IsHitTestVisible = false;
            ClipToBounds = true;
        }
        public override void Render(DrawingContext ctx)
        {
            if (_o.DisplayPlayheadBeat is not { } beat) return;
            double x = _o.BeatToX(beat);
            if (x >= 0 && x <= Bounds.Width)
                ctx.DrawLine(PlayheadPen, new Point(x, 0), new Point(x, Bounds.Height));
        }
    }

    /// <summary>Copies the selected notes to the shared clipboard, each with the clip it came
    /// from and its beat in that clip (specs/029).</summary>
    public bool CopySelection()
    {
        var sel = _selection.Where(i => i >= 0 && i < _notes.Count).OrderBy(i => i).ToList();
        if (sel.Count == 0) return false;
        s_clipboard.Clear();
        s_cutPending = false;
        foreach (int i in sel)
        {
            var c = _notes[i];
            var clip = _set.Clips[_owner[i]];
            c = c with { StartBeat = _set.ToLocal(_owner[i], c.StartBeat) };
            s_clipboard.Add(new ClipboardNote(c, clip.TrackId, clip.ClipIndex));
        }
        return true;
    }

    /// <summary>Copies then deletes the selection. Undoable.</summary>
    public bool CutSelection()
    {
        if (!CopySelection() || !DeleteSelection()) return false;
        s_cutPending = true;
        return true;
    }

    /// <summary>Pastes the clipboard on top of the copied notes' original position (whatever
    /// the transport is doing) and selects the copies, ready to be moved off with the arrows or
    /// the mouse: back into the clip they came from when it is open, else into the active clip
    /// at the same clip-relative beats. The copies overwrite nothing until they are let go
    /// (SettlePlacement). Undoable.</summary>
    public bool PasteClipboard()
    {
        if (s_clipboard.Count == 0) return false;
        SettlePlacement();
        int baseIdx = _notes.Count;
        var lengths = new List<(int, double)>();
        foreach (var c in s_clipboard)
        {
            var n = c.Note;
            var (slot, at) = _set.PasteTarget(c.TrackId, c.ClipIndex, c.Note.StartBeat);
            double end = _set.EditorEnd(slot);
            n = n with { StartBeat = at };
            if (!AutoExpand && n.StartBeat >= end - 1e-9) continue;                     // past the clip end → skip
            if (!AutoExpand && n.StartBeat + n.LengthBeats > end)          // trim a note that overruns
                n = n with { LengthBeats = Math.Max(MinNoteLen, end - n.StartBeat) };
            lengths.Add((_notes.Count, c.Note.LengthBeats));
            AddNote(n, slot);
        }
        if (_notes.Count == baseIdx) return false;
        RetimePitches(_notes, lengths, duplicate: !s_cutPending);
        s_cutPending = false;
        _selection.Clear();
        for (int k = baseIdx; k < _notes.Count; k++) _selection.Add(k);
        _placementPending = true;
        Invalidate(); CommitNotes(); Changed?.Invoke();
        return true;
    }

    /// <summary>The allowed shift of the selected notes, in beats, so that every note still
    /// starts within its reach (its clip, joined with neighbouring open clips of its track) and
    /// — for a nudge — still ends within it; the selection moves as a block.</summary>
    private (double Lo, double Hi) ShiftRange(IEnumerable<int> sel, Func<int, (double start, double len, int owner)> at, bool endsInside)
    {
        double lo = double.MinValue, hi = double.MaxValue;
        foreach (int i in sel)
        {
            var (start, len, owner) = at(i);
            var (rs, re) = AutoExpand ? (-_set.Origin, double.MaxValue) : _set.Reach(owner);
            lo = Math.Max(lo, rs - start);
            hi = Math.Min(hi, endsInside ? re - (start + len) : Math.Max(0, re - MinNoteLen - start));
        }
        return (Math.Min(lo, 0), Math.Max(hi, 0));
    }

    /// <summary>Nudges the selection by dPitch and/or dBeat beats, clamped to the pitch range
    /// and clip bounds (moves as a block, stopping at the edge). ±12 is an octave in semitones;
    /// any other dPitch counts rows, which is semitones unfolded and the next visible row when
    /// folded (specs/045). A note whose start crosses into a neighbouring open clip of its
    /// track moves into that clip. Undoable. Scrolls vertically to keep pitch-moved notes in view.</summary>
    public bool MoveSelection(int dPitch, double dBeat)
    {
        var sel = _selection.Where(i => i >= 0 && i < _notes.Count).ToList();
        if (sel.Count == 0) return false;
        int minP = 128, maxP = -1;
        foreach (int i in sel)
        {
            minP = Math.Min(minP, _notes[i].Pitch);
            maxP = Math.Max(maxP, _notes[i].Pitch);
        }
        var (lo, hi) = ShiftRange(sel, i => (_notes[i].StartBeat, _notes[i].LengthBeats, _owner[i]), endsInside: true);
        double db = Math.Clamp(dBeat, lo, hi);
        bool octave = Math.Abs(dPitch) == 12;
        int dp = dPitch;
        if (octave)
        {
            if (minP + dp < MinPitch) dp = MinPitch - minP;
            if (maxP + dp > MaxPitch) dp = MaxPitch - maxP;
        }
        else dp = ClampRows(sel.Select(i => _notes[i].Pitch), dp);
        if (Math.Abs(db) < 1e-9 && dp == 0) return false;
        int edge = -1;
        foreach (int i in sel)
        {
            var n = _notes[i]; n = n with { StartBeat = n.StartBeat + (db) }; n = n with { Pitch = octave ? n.Pitch + dp : _rows.Step(n.Pitch, dp) }; _notes[i] = n;
            if (!AutoExpand) _owner[i] = _set.OwnerAfterMove(_owner[i], n.StartBeat);
            if (edge < 0 || (dp > 0 ? n.Pitch > edge : n.Pitch < edge)) edge = n.Pitch;
        }
        _placementPending = true;
        Invalidate(); CommitNotes(); Changed?.Invoke();
        if (dp != 0) EnsurePitchVisible(edge);
        return true;
    }

    /// <summary>A row delta clamped so every one of <paramref name="pitches"/> stays on the map:
    /// the group moves as a block and keeps its shape (in scale degrees when folded).</summary>
    internal int ClampRows(IEnumerable<int> pitches, int rows)
    {
        int lo = int.MinValue, hi = int.MaxValue;
        foreach (int p in pitches)
        {
            var (down, up) = _rows.Reach(p);
            lo = Math.Max(lo, down); hi = Math.Min(hi, up);
        }
        return lo > hi ? 0 : Math.Clamp(rows, lo, hi);
    }

    /// <summary>Lengthens (dir +1) or shortens (dir −1) every selected note by one grid step,
    /// keeping starts; never below the minimum length or past its clip's end. Undoable.</summary>
    public bool ResizeSelection(int dir)
    {
        if (_selection.Count == 0) return false;
        double step = SnapGridState.SnapOn ? SnapStep : MinNoteLen;
        var lengths = _selection.Where(i => i >= 0 && i < _notes.Count && _notes[i].ExpressionId > 0)
            .ToDictionary(i => i, i => _notes[i].LengthBeats);
        if (!NoteOverwrite.ResizeBy(_notes, _selection, dir * step, MinNoteLen, i => AutoExpand ? double.MaxValue : _set.EditorEnd(_owner[i]))) return false;
        RetimePitches(_notes, lengths.Select(pair => (pair.Key, pair.Value)));
        _placementPending = true;
        Invalidate(); CommitNotes(); Changed?.Invoke();
        return true;
    }

    /// <summary>Moves every selected note's velocity by <paramref name="steps127"/> MIDI steps
    /// (clamped to 1–127). Not a placement: nothing gets overwritten. Undoable.</summary>
    public bool NudgeVelocity(int steps127)
    {
        bool changed = false;
        foreach (int i in _selection)
        {
            if (i < 0 || i >= _notes.Count) continue;
            var n = _notes[i];
            float v = NoteOverwrite.VelocityBy(n.Velocity, steps127);
            if (v == n.Velocity) continue;
            n = n with { Velocity = v };
            _notes[i] = n;
            changed = true;
        }
        if (!changed) return false;
        Invalidate(); CommitNotes(); Changed?.Invoke();
        return true;
    }

    // ---- Shift + wheel velocity (specs/063) ---------------------------------------
    /// <summary>The wheel's direction and steps-per-notch multiplier (0–2, 0 = off). App-wide,
    /// seeded from and saved to Settings by the host, like <see cref="AuditionEnabled"/>.</summary>
    public static bool VelocityWheelReversed { get; set; }
    /// <summary>Settings → Editing: a single click on empty grid adds a note (Select tool); off,
    /// it takes a double-click.</summary>
    public static bool SingleClickAddsNote
    {
        get => s_singleClickAddsNote;
        set { if (s_singleClickAddsNote == value) return; s_singleClickAddsNote = value; SingleClickAddsNoteChanged?.Invoke(); }
    }
    private static bool s_singleClickAddsNote;
    /// <summary>Raised when <see cref="SingleClickAddsNote"/> changes (open editors repaint their hint).</summary>
    public static event Action? SingleClickAddsNoteChanged;
    public static double VelocityWheelMultiplier { get; set; } = 1.0;

    // Wheel moves closer together than this are one edit, one undo step.
    private static readonly TimeSpan VelocityWheelIdle = TimeSpan.FromMilliseconds(600);
    private readonly VelocityWheel _velWheel = new();
    private readonly VelocityWheel _selectionVelWheel = new();
    private DispatcherTimer? _velWheelTimer;
    private bool _velWheelBurst;
    private int _velWheelNote = -1;
    // The notes as the open burst found them: closing a held burst that ended where it began
    // pushes nothing, so it adds no undo step (a wheel up then down, a click then a reset).
    private MidiNote[]? _velBurstPre;
    // An arrangement burst that has not seeded its undo step yet: like a Session slot's, it holds
    // its change and commits it, if any is left, when it closes (the velocity lane's click on a
    // note at the default, which the double-click's reset may undo again, specs/069).
    private bool _velBurstHeld;
    private bool VelBurstHolds => !HasLivePath || _velBurstHeld;
    // The notes as the held burst left them. An edit that closes the burst from inside its own
    // commit (an arrow-key move, say) has already changed _notes; the held change commits from
    // this, as its own step, and the edit then commits on top of it.
    private MidiNote[]? _velBurstHeldNotes;
    private int[]? _velBurstHeldOwners;
    private void KeepHeldBurst() { _velBurstHeldNotes = _notes.ToArray(); _velBurstHeldOwners = _owner.ToArray(); }

    /// <summary>Steps the velocity of note <paramref name="hit"/> — or of the whole selection
    /// when it is selected — for a wheel move of <paramref name="notches"/>. False when there
    /// is no editable note there or the gesture is off: the wheel scrolls instead.</summary>
    internal bool WheelVelocity(int hit, double notches)
    {
        if (hit < 0 || hit >= _notes.Count || IsLocked(hit) || !VelocityWheel.Enabled(VelocityWheelMultiplier)) return false;
        if (HasPendingDraw)
        {
            // A draw commit can reload the roll, reorder notes and change the clip origin.
            var clip = _set.Clips[_owner[hit]];
            var note = _notes[hit];
            double start = _set.Origin + note.StartBeat;
            FlushPendingDraw();
            hit = -1;
            for (int i = _notes.Count - 1; i >= 0; i--)
            {
                var owner = _set.Clips[_owner[i]];
                if (owner.TrackId != clip.TrackId || owner.ClipIndex != clip.ClipIndex || IsLocked(i)) continue;
                var candidate = _notes[i];
                if (candidate.Pitch != note.Pitch || Math.Abs(_set.Origin + candidate.StartBeat - start) >= 1e-9 ||
                    Math.Abs(candidate.LengthBeats - note.LengthBeats) >= 1e-9) continue;
                hit = i;
                break;
            }
            if (hit < 0) return true;
        }
        ApplyVelocityWheel(hit, _velWheel.Steps(notches, VelocityWheelReversed, VelocityWheelMultiplier));
        return true;
    }

    internal void WheelSelectionVelocity(double notches, bool coarse)
    {
        if (_gridControl.IsEditingNotes) return;
        _gridControl.FlushPendingDraw();
        int hit = _selection.FirstOrDefault(i => i >= 0 && i < _notes.Count && !IsLocked(i), -1);
        if (hit < 0) return;
        int steps = _selectionVelWheel.Steps(notches, reversed: false, multiplier: 1);
        ApplyVelocityWheel(hit, coarse ? steps * 10 : steps, preserveDifferences: true);
    }

    private void ApplyVelocityWheel(int hit, int steps, bool preserveDifferences = false)
    {
        if (steps != 0)
        {
            var targets = _selection.Contains(hit)
                ? _selection.Where(i => i >= 0 && i < _notes.Count && !IsLocked(i)).ToList()
                : new List<int> { hit };
            if (preserveDifferences)
            {
                int min = targets.Min(i => (int)Math.Round(_notes[i].Velocity * 127));
                int max = targets.Max(i => (int)Math.Round(_notes[i].Velocity * 127));
                steps = Math.Clamp(steps, Math.Min(0, 1 - min), Math.Max(0, 127 - max));
                if (steps == 0) { RestartVelocityBurstTimer(); return; }
            }
            // Notes already at 1 or 127 do not move: nothing to edit, so no empty undo step.
            bool changed = targets.Any(i => NoteOverwrite.VelocityBy(_notes[i].Velocity, steps) != _notes[i].Velocity);
            if (changed && !_velWheelBurst)
            {
                // The burst's undo step: seeded with the notes before it, like a note drag.
                _velWheelBurst = true;
                _velBurstPre = _notes.ToArray();
                if (HasLivePath) CommitNotes(_notes.ToList(), _owner.ToList(), seed: true);
            }
            if (changed)
            {
                foreach (int i in targets)
                {
                    var n = _notes[i];
                    n = n with { Velocity = NoteOverwrite.VelocityBy(n.Velocity, steps) };
                    _notes[i] = n;
                }
                _velWheelNote = hit;
                if (_velBurstHeld) KeepHeldBurst();   // a held burst keeps the wheel's steps too
                else if (HasLivePath) PushLive(_notes, _owner);
                Invalidate(); Changed?.Invoke();
            }
        }
        RestartVelocityBurstTimer();
    }

    // The burst closes after this much quiet: the wheel's, and the velocity lane's (a double-click
    // on a stem is one burst, so one undo step, specs/069).
    private void RestartVelocityBurstTimer()
    {
        if (_velWheelTimer is null)
        {
            _velWheelTimer = new DispatcherTimer { Interval = VelocityWheelIdle };
            _velWheelTimer.Tick += (_, _) => EndVelocityWheel();
        }
        _velWheelTimer.Stop();
        _velWheelTimer.Start();
    }

    /// <summary>Closes the open velocity burst. A Session slot commits it (one undo step);
    /// an arrangement clip already seeded that step. Call before Undo or Redo so the reload
    /// does not keep the burst open — the next wheel must checkpoint on its own.</summary>
    internal void EndVelocityWheel()
    {
        _velWheelTimer?.Stop();
        _velWheel.Reset();
        _selectionVelWheel.Reset();
        if (!_velWheelBurst) return;
        _velWheelBurst = false;
        bool held = _velBurstHeld;
        var heldNotes = _velBurstHeldNotes;
        var heldOwners = _velBurstHeldOwners;
        _velBurstHeld = false;
        _velBurstHeldNotes = null;
        _velBurstHeldOwners = null;
        var pre = _velBurstPre;
        _velBurstPre = null;
        // A held burst or a Session slot's: it lands as one push, unless nothing changed.
        if (held)
        {
            if (heldNotes is not null && heldOwners is not null && (pre is null || !SameNotes(heldNotes, pre)))
                CommitNotes(heldNotes, heldOwners);
        }
        else if (!HasLivePath && (pre is null || !SameNotes(_notes, pre))) CommitNotes();
        Remember(_velWheelNote);
    }

    // ---- pending placement (specs/007-midi-note-editing) -------------------------
    // Notes moved, stretched, drawn or pasted overwrite same-pitch notes they land on, but
    // only once the selection is let go: until then the notes underneath stay whole and are
    // drawn marked, so a pasted copy can be walked off its original with the arrows. Only
    // notes of the same clip overwrite each other (specs/029).
    private bool _placementPending;

    // The selection as a list for the per-frame overwrite marks (Fate is allocation-free over a
    // list); rebuilt only when the selection changed since the last frame.
    private readonly List<int> _placedForRender = new();
    private IReadOnlyList<int> PlacedForRender()
    {
        if (_placedForRender.Count != _selection.Count || !_placedForRender.TrueForAll(_selection.Contains))
        {
            _placedForRender.Clear();
            _placedForRender.AddRange(_selection);
        }
        return _placedForRender;
    }

    /// <summary>Applies a pending placement: the selected notes overwrite the same-pitch notes
    /// of their own clip they cover (NoteOverwrite). Its own undo step. Called whenever the
    /// selection is let go — selection change, focus loss, whole-clip edits, and by the host
    /// before save/export. Returns true when notes were cut or removed (indices may have shifted).</summary>
    public bool SettlePlacement()
    {
        _gridControl.FlushPendingDraw();
        EndVelocityWheel();   // every edit starts here: the wheel's burst is its own undo step
        if (!_placementPending) return false;
        _placementPending = false;
        if (_selection.Count == 0) return false;
        var placed = _selection.Where(i => i >= 0 && i < _notes.Count).ToList();
        var settled = new List<MidiNote>(_notes.Count);
        var placedOut = new List<int>(placed.Count);
        var ownersOut = new List<int>(_notes.Count);
        NoteOverwrite.Settle(_notes, placed, settled, placedOut, _owner, ownersOut);
        bool changed = settled.Count != _notes.Count;
        for (int i = 0; !changed && i < settled.Count; i++)
            changed = settled[i].LengthBeats != _notes[i].LengthBeats;
        if (!changed) return false;
        ReplaceAll(settled, ownersOut);
        _selection.Clear();
        _selection.UnionWith(placedOut);
        Invalidate(); CommitNotes(); Changed?.Invoke();
        return true;
    }

    // Scroll the body so `pitch`'s row is within the viewport (keeps arrow-moved notes visible).
    private void EnsurePitchVisible(int pitch)
    {
        var sv = _bodyScroll;
        double viewH = sv.Viewport.Height;
        if (viewH <= 0) return;
        double y = PitchY(pitch), top = sv.Offset.Y, margin = RowH;
        if (y < top + margin) sv.Offset = new Vector(sv.Offset.X, Math.Max(0, y - margin));
        else if (y + RowH > top + viewH - margin) sv.Offset = new Vector(sv.Offset.X, y + RowH - viewH + margin);
    }

    /// <summary>Puts a control over the note grid (below the ruler, right of the keys) —
    /// or removes it with null. It is repainted with the roll, so it can map beats through
    /// <see cref="BeatToX"/> and follow zoom and scroll.</summary>
    public void SetOverlay(Control? overlay)
    {
        _overlayHost.Child = overlay;
        _overlayHost.IsVisible = overlay is not null;
    }

    /// <summary>The selected notes, in list order, each at its beat in its own clip.</summary>
    internal enum NoteField { Pitch, Start, Length, Velocity }

    internal void EditSelectedNoteField(NoteField field, double value)
    {
        if (!double.IsFinite(value) || _selection.Count == 0) return;
        if (field is NoteField.Pitch or NoteField.Velocity && value != Math.Truncate(value)) return;
        if (field == NoteField.Pitch && (value < 0 || value > 127)
            || field == NoteField.Velocity && (value < 1 || value > 127)
            || field == NoteField.Start && value < 0
            || field == NoteField.Length && value < 1.0 / 1024) return;
        var changes = new List<(int Index, MidiNote Note)>();
        foreach (int index in _selection)
        {
            if (index < 0 || index >= _notes.Count || IsLocked(index)) return;
            var original = _notes[index];
            var note = original;
            int owner = _owner[index];
            switch (field)
            {
                case NoteField.Pitch: note = note with { Pitch = (int)value }; break;
                case NoteField.Start: note = note with { StartBeat = _set.ToEditor(owner, value) }; break;
                case NoteField.Length: note = note with { LengthBeats = value }; break;
                case NoteField.Velocity: note = note with { Velocity = (float)(value / 127) }; break;
            }
            if (field is NoteField.Start or NoteField.Length &&
                (note.StartBeat < _set.EditorStart(owner) || note.StartBeat + note.LengthBeats > _set.EditorEnd(owner) + 1e-9))
                return;
            if (original != note) changes.Add((index, note));
        }
        if (changes.Count == 0) return;
        var lengths = changes.Select(change => (change.Index, _notes[change.Index].LengthBeats)).ToArray();
        foreach (var (index, note) in changes) _notes[index] = note;
        if (field == NoteField.Length) RetimePitches(_notes, lengths);
        if (field != NoteField.Velocity) _placementPending = true;
        CommitNotes();
        Invalidate();
        Changed?.Invoke();
    }

    public IReadOnlyList<MidiNote> SelectedNotes()
        => _selection.Where(i => i >= 0 && i < _notes.Count).OrderBy(i => i).Select(i =>
        {
            var n = _notes[i];
            n = n with { StartBeat = _set.ToLocal(_owner[i], n.StartBeat) };
            return n;
        }).ToList();

    /// <summary>The ⌘/Ctrl-wheel zoom and Shift/horizontal-wheel scroll of the note grid, for an
    /// overlay that sits on top of it.</summary>
    internal void RouteWheel(PointerWheelEventArgs e, double x)
    {
        var mods = e.KeyModifiers;
        if ((mods & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
            ZoomAt(WheelInput.ZoomFactor(e.Delta.Y, 1.2), XToBeat(x));
        else if ((mods & KeyModifiers.Shift) != 0)
            ScrollByBeats(-WheelInput.Pixels(e.Delta.Y) / Math.Max(1e-6, PixelsPerBeat));
        else if (Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y))
            ScrollByBeats(-WheelInput.Pixels(e.Delta.X) / Math.Max(1e-6, PixelsPerBeat));
        else return;
        e.Handled = true;
    }

    /// <summary>Darkens everything outside the open clips and marks each covered stretch's
    /// edges with a line.</summary>
    private void DrawOutsideClip(DrawingContext ctx, double w, double h)
    {
        double from = Math.Min(0, ScrollBeats);
        foreach (var (s, e) in CoveredSpans())
        {
            Wash(from, s, edgeAtEnd: true);
            from = e;
        }
        Wash(from, double.PositiveInfinity, edgeAtEnd: false);

        void Wash(double b0, double b1, bool edgeAtEnd)
        {
            double x0 = Math.Max(0, BeatToX(b0)), x1 = double.IsPositiveInfinity(b1) ? w : Math.Min(w, BeatToX(b1));
            if (x1 > x0) ctx.FillRectangle(OutsideClip, new Rect(x0, 0, x1 - x0, h));
            // The edge line where a clip ends (b0) and, between clips, where the next begins.
            double xe = BeatToX(b0);
            if (b0 > 0 && xe >= 0 && xe < w) ctx.DrawLine(ClipEndPen, new Point(xe + 0.5, 0), new Point(xe + 0.5, h));
            double xs = BeatToX(b1);
            if (edgeAtEnd && b1 > b0 && xs >= 0 && xs < w) ctx.DrawLine(ClipEndPen, new Point(xs + 0.5, 0), new Point(xs + 0.5, h));
        }
    }

    // The editor-beat stretches covered by at least one open clip, merged, in order.
    private List<(double Start, double End)> CoveredSpans()
    {
        var spans = new List<(double, double)>();
        foreach (var (s, e) in Enumerable.Range(0, _set.Count).Select(k => (_set.EditorStart(k), _set.EditorEnd(k))).OrderBy(t => t.Item1))
        {
            if (spans.Count > 0 && s <= spans[^1].Item2 + 1e-9) spans[^1] = (spans[^1].Item1, Math.Max(spans[^1].Item2, e));
            else spans.Add((s, e));
        }
        return spans;
    }

    private void Invalidate()
    {
        if (_fold) RebuildRows();   // notes, scale or pads may have moved the folded rows
        InvalidateTimeAxis();
        _keys.InvalidateVisual();
        NotifyGrid();
    }

    private void InvalidateTimeAxis()
    {
        InvalidatePlayhead();
        _overlayHost.Child?.InvalidateVisual();
        _ruler.InvalidateVisual();
        _strip.InvalidateVisual();
        _gridControl.InvalidateVisual();
        _vel.InvalidateVisual();
        _expr.InvalidateVisual();
        InvalidateControllerLanes();
    }

    private void NotifyGrid()
    {
        var g = SnapGridState;
        if (g != _lastGrid) { _lastGrid = g; GridChanged?.Invoke(); }
    }

    private static bool IsBlack(int pitch) { int n = ((pitch % 12) + 12) % 12; return n is 1 or 3 or 6 or 8 or 10; }
    internal static string NoteName(int pitch)
    {
        string[] names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        return names[((pitch % 12) + 12) % 12] + (pitch / 12 - 1);
    }

    // --- snap grid lines (the same positions SnapBeat lands on) -----------

    /// <summary>The vertical grid of a lane: one line per snap position at the drawn step, in
    /// the visible part of the clip. Shared by the note grid, the velocity and MPE lanes.</summary>
    internal void DrawGridLines(DrawingContext ctx, double w, double h)
    {
        double ppb = _pixelsPerBeat;
        if (ppb <= 0) return;
        double viewEnd = Math.Min(VisibleRulerEnd, ScrollBeats + w / ppb);
        var draw = SnapGridState.Draw;
        var lines = _projectMeterGrid?.Lines(ScrollBeats + RulerOrigin, viewEnd + RulerOrigin,
            region => draw.Beats(region.BarLength)).Select(beat => beat - RulerOrigin)
            ?? EditorGridLines(ScrollBeats, viewEnd, draw);
        foreach (double b in lines)
        {
            double x = BeatToX(b) + 0.5;
            ctx.DrawLine(GridPen(b), new Point(x, 0), new Point(x, h));
        }
        if (_projectMeterGrid is { } accents)
            foreach (double beat in accents.AccentLines(ScrollBeats + RulerOrigin, viewEnd + RulerOrigin, ppb))
            {
                double x = BeatToX(beat - RulerOrigin) + 0.5;
                ctx.DrawLine(GridAccentPen, new Point(x, 0), new Point(x, h));
            }
    }

    // Coarser step for ruler labels (needs room for text); never finer than a 1/16.
    internal double LabelStepBeats()
    {
        double ppb = _pixelsPerBeat;
        if (ppb <= 0) return 1.0;
        double[] steps = { 0.25, 0.5, 1, 2, 4 };
        foreach (var s in steps) if (s * ppb >= 36) return s;
        return 4.0;
    }

    // Line weight for a vertical grid line at beat b: bar > beat > sub-beat.
    internal IPen GridPen(double b)
    {
        if (_projectMeterGrid is { } meter)
        {
            double beat = b + RulerOrigin;
            var region = meter.AtBeat(beat);
            double offset = beat - region.StartBeat;
            double bar = offset / region.BarLength, pulse = offset / region.BeatLength;
            if (Math.Abs(bar - Math.Round(bar)) < 1e-6) return BarPen;
            return Math.Abs(pulse - Math.Round(pulse)) < 1e-6 ? BeatPen : SubBeatPen;
        }
        if (Math.Abs(b / _beatsPerBar - Math.Round(b / _beatsPerBar)) < 1e-6) return BarPen;
        if (Math.Abs(b - Math.Round(b)) < 1e-6) return BeatPen;
        return SubBeatPen;
    }

    // Ruler label at beat b: "bar.beat", plus a 1/16 index when mid-beat (e.g. 3.2.3).
    internal string GridLabel(double b)
    {
        b += RulerOrigin;
        if (_projectMeterGrid is { } meter)
        {
            int barIndex = meter.BarAtBeat(b);
            var region = meter.AtBeat(b);
            double pulse = (b - meter.BeatAtBar(barIndex)) / region.BeatLength;
            return string.Create(NotaNum.Culture, $"{barIndex + 1}.{(int)Math.Floor(pulse + 1e-9) + 1}");
        }
        int bar = (int)Math.Floor(b / _beatsPerBar) + 1;
        double inBar = b - Math.Floor(b / _beatsPerBar) * _beatsPerBar;
        int beat = (int)Math.Floor(inBar) + 1;
        double frac = inBar - Math.Floor(inBar);
        if (frac < 1e-6) return $"{bar}.{beat}";
        return $"{bar}.{beat}.{(int)Math.Round(frac * 4) + 1}";
    }

    // The ruler reads arrangement positions (#275): editor beat 0 is the open clips' origin —
    // the clip's start for one clip, a bar line for several (see ClipSet). A Session slot has
    // no arrangement position, so it counts from its own start.
    private double RulerOrigin => IsSessionSlot ? 0 : _set.Origin;
    /// <summary>The project tempo, for the ruler's time display. Set by the host.</summary>
    public Func<double>? Bpm { get; set; }

    // The playhead line can be grabbed and dragged like the ruler (#278).
    private bool OnPlayheadLine(double x, double px)
        => Seek is not null && DisplayPlayheadBeat is { } beat && Math.Abs(x - BeatToX(beat)) <= px;

    // A ruler click or drag, or a playhead-line drag: seek to the (snapped; Alt free) beat.
    private void SeekAtX(double x, bool free)
    {
        double raw = XToBeat(x);
        double b = Math.Clamp(free ? raw : SnapBeat(raw), HasReferenceTimeline ? -Origin : 0, ReferenceRulerEnd);
        if (DisplayPlayheadBeat is { } beat && Math.Abs(b - beat) < 1e-9) return;
        Seek?.Invoke(b);
        SetPlayhead(b, true);   // immediate feedback; the transport tick keeps it in sync
    }

    private static readonly string SlotSeekTip = Loc.T("piano_roll.a_session_slot_plays_on");
    private static readonly Cursor HandCursorShared = new(StandardCursorType.Hand);
    private static readonly Cursor LineCursor = new(StandardCursorType.SizeWestEast);
    private static readonly Cursor NoCursor = new(StandardCursorType.No);

    // ---- ruler -----------------------------------------------------------
    private sealed class RulerLane : Control
    {
        private readonly PianoRollView _o;
        private bool _scrub;
        private OpenClip? _trimClip;
        private IPointer? _trimPointer;
        private int _trimEdge;
        private double _trimGrab, _trimStart, _trimEnd;

        public RulerLane(PianoRollView o) { _o = o; Focusable = true; }

        // Which edges of the active clip can be dragged: both with a boundary trim, the end
        // alone with an end trim (a Session slot, #315).
        private bool CanTrimEnd => _o.CommitBoundaryTrim is not null || _o.CommitEndTrim is not null;
        private bool CanTrimStart => _o.CommitBoundaryTrim is not null;

        private double BoundaryX(double projectBeat)
            => Math.Clamp(_o.BeatToX(projectBeat - _o.RulerOrigin), 0, Math.Max(0, Bounds.Width - 1));

        private int BoundaryHit(Point p)
        {
            var clip = _o.ActiveClip;
            if (!CanTrimEnd || clip.IsReference || p.Y > 7) return 0;
            double x1 = _o.BeatToX(clip.StartBeat - _o.RulerOrigin);
            double x2 = _o.BeatToX(clip.StartBeat + clip.LengthBeats - _o.RulerOrigin);
            double left = CanTrimStart && x1 >= -1 && x1 <= Bounds.Width + 1 ? Math.Abs(p.X - BoundaryX(clip.StartBeat)) : double.PositiveInfinity;
            double right = x2 >= -1 && x2 <= Bounds.Width + 1 ? Math.Abs(p.X - BoundaryX(clip.StartBeat + clip.LengthBeats)) : double.PositiveInfinity;
            return Math.Min(left, right) > 7 ? 0 : left <= right ? -1 : 1;
        }

        private void CancelTrim()
        {
            var pointer = _trimPointer;
            _trimClip = null;
            _trimPointer = null;
            pointer?.Capture(null);
            InvalidateVisual();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_trimClip is not null && Keys.Owns(e, "edit.cancel"))
            {
                CancelTrim();
                e.Handled = true;
            }
            else base.OnKeyDown(e);
        }

        // Click places the playhead, a drag scrubs it (snapped to the grid), as on the
        // arrangement ruler (#50).
        protected override void OnPointerEntered(PointerEventArgs e)
        {
            base.OnPointerEntered(e);
            UpdateCursor(e.GetPosition(this));
        }
        // A hand over the ruler, ↔ on the playhead line; a Session slot can't seek, and says why.
        private void UpdateCursor(Point p)
        {
            if (BoundaryHit(p) != 0) { Cursor = LineCursor; return; }
            Cursor = _o.Seek is not null ? (_o.OnPlayheadLine(p.X, PlayheadGrabPx) ? LineCursor : HandCursorShared)
                   : _o.IsSessionSlot ? NoCursor : Cursor.Default;
            object? tip = _o.Seek is null && _o.IsSessionSlot ? SlotSeekTip : null;
            if (!Equals(ToolTip.GetTip(this), tip)) ToolTip.SetTip(this, tip);
        }
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            var p = e.GetPosition(this);
            int edge = BoundaryHit(p);
            if (edge != 0)
            {
                _o.SettlePlacement();
                var clip = _o.ActiveClip;
                _trimClip = clip;
                _trimEdge = edge;
                _trimStart = clip.StartBeat;
                _trimEnd = clip.StartBeat + clip.LengthBeats;
                _trimGrab = _o.XToBeat(p.X) + _o.RulerOrigin - (edge < 0 ? _trimStart : _trimEnd);
                _trimPointer = e.Pointer;
                Focus();
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }
            if (_o.Seek is null) return;
            _scrub = true;
            e.Pointer.Capture(this);
            SeekAt(e);
            e.Handled = true;
        }
        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (_trimClip is { } clip)
            {
                if (_o.ActiveClip != clip) { CancelTrim(); return; }
                double beat = _o.XToBeat(e.GetPosition(this).X) + _o.RulerOrigin - _trimGrab;
                bool snap = (e.KeyModifiers & KeyModifiers.Alt) == 0 && _o.SnapGridState.SnapOn;
                if (snap) beat = SnapGrid.SnapBeat(beat, _o.SnapStep, _o._beatsPerBar);
                double minLen = Nota.Presentation.Arrangement.LoopResize.MinTrimLength(clip.LengthBeats, _o.SnapStep, snap);
                if (_trimEdge < 0) _trimStart = Math.Clamp(beat, 0, Math.Max(0, _trimEnd - minLen));
                else _trimEnd = Math.Max(_trimStart + minLen, CanTrimStart ? beat : _trimStart + SessionClipLength.Clamp(beat - _trimStart, _o._beatsPerBar));
                InvalidateVisual();
                e.Handled = true;
                return;
            }
            if (_scrub) SeekAt(e);
            else UpdateCursor(e.GetPosition(this));
        }
        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (_trimClip is { } clip)
            {
                double start = _trimStart, length = _trimEnd - start;
                CancelTrim();
                if (_o.ActiveClip == clip && (Math.Abs(start - clip.StartBeat) > 1e-8 || Math.Abs(length - clip.LengthBeats) > 1e-8))
                {
                    if (_o.CommitBoundaryTrim is { } trim) trim(clip, start, length);
                    else _o.CommitEndTrim?.Invoke(length);
                }
                e.Handled = true;
                return;
            }
            if (!_scrub) return;
            _scrub = false;
            e.Pointer.Capture(null);
        }
        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            _scrub = false;
            _trimClip = null;
            _trimPointer = null;
            InvalidateVisual();
            base.OnPointerCaptureLost(e);
        }
        // Time display (#275): ticks at whole time steps of the arrangement, wide enough for
        // their own label, read as m:ss[.fff] like the transport.
        private void RenderTime(DrawingContext ctx, double h, double ppb, double viewEnd, double origin, double bpm)
        {
            double pxPerSec = ppb * bpm / 60.0;
            if (_charW <= 0 || _charWKey != (NotaTextSize.Step, NotaFonts.FaceStamp))   // re-measure when Text size or the face changes
            {
                _charWKey = (NotaTextSize.Step, NotaFonts.FaceStamp);
                _charW = new NotaFormattedText("0000000000", NotaNum.Culture, FlowDirection.LeftToRight, NumFace, 9, LabelText).Width / 10;
            }
            double charW = _charW;
            double stepS = RulerLabels.TimeSteps[^1];
            foreach (var st in RulerLabels.TimeSteps)
            {
                int chars = st >= 1 ? 5 : st >= 0.1 ? 7 : st >= 0.01 ? 8 : 9;
                if (st * pxPerSec >= chars * charW + 16) { stepS = st; break; }
            }
            double t0 = RulerLabels.Seconds(origin + _o.ScrollBeats, bpm), t1 = RulerLabels.Seconds(origin + viewEnd, bpm);
            for (long k = Math.Max(0, (long)Math.Floor(t0 / stepS)); k * stepS <= t1 + 1e-9; k++)
            {
                double t = k * stepS;
                double b = RulerLabels.BeatsAt(t, bpm) - origin;
                if (b < _o.ReferenceRulerStart - 1e-9) continue;
                double x = _o.BeatToX(b);
                ctx.DrawLine(BeatPen, new Point(x + 0.5, 0), new Point(x + 0.5, h));
                if (b >= _o.ReferenceRulerEnd - 1e-9) continue;
                var ft = new NotaFormattedText(RulerLabels.Time(t, stepS, NotaNum.Culture), NotaNum.Culture, FlowDirection.LeftToRight, NumFace, 9, LabelText);
                ctx.DrawText(ft, new Point(x + 4, h - 5 - ft.Height));
            }
        }
        private double _charW;
        private (int Step, int Face) _charWKey;   // the Text size step and face _charW was measured at

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            RulerDisplay.Changed += InvalidateVisual;
        }
        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            RulerDisplay.Changed -= InvalidateVisual;
        }

        private const double PlayheadGrabPx = 4;
        private void SeekAt(PointerEventArgs e)
            => _o.SeekAtX(e.GetPosition(this).X, (e.KeyModifiers & KeyModifiers.Alt) != 0);
        // The active clip's draggable edges on the ruler. True while a drag is under way: the
        // ruler then shows the length being set instead of its bars.
        private bool DrawTrimBoundaries(DrawingContext ctx, double w, double h)
        {
            if (!CanTrimEnd || _o.ActiveClip.IsReference) return false;
            var clip = _o.ActiveClip;
            double start = _trimClip is null ? clip.StartBeat : _trimStart;
            double end = _trimClip is null ? clip.StartBeat + clip.LengthBeats : _trimEnd;
            if (CanTrimStart) DrawBoundary(start);
            DrawBoundary(end);
            void DrawBoundary(double beat)
            {
                double x = _o.BeatToX(beat - _o.RulerOrigin);
                if (_trimClip is null && (x < -1 || x > w + 1)) return;
                ctx.FillRectangle(NotaPalette.TextSecondary, new Rect(Math.Clamp(x - 2, 0, Math.Max(0, w - 5)), 0, 5, 7));
            }
            if (_trimClip is null) return false;
            var text = new NotaFormattedText(ClipEditorKit.Duration(end - start), NotaNum.Culture,
                FlowDirection.LeftToRight, NumFace, 9, RulerBarText);
            ctx.DrawText(text, new Point(8, Math.Max(7, h - 5 - text.Height)));
            return true;
        }
        // Beats only: a bar reads "3" in Ink 2, a beat "3.2" in Ink 5, set on the baseline in
        // mono 9 just right of its tick. The loop is a 3px brass strip along the top.
        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 0) return;
            ctx.FillRectangle(KeysBg, new Rect(0, 0, w, h));
            _o.EnsurePpb(w);
            double ppb = _o.PixelsPerBeat;
            double viewEnd = Math.Min(_o.VisibleRulerEnd, _o.ScrollBeats + w / Math.Max(1e-6, ppb));
            foreach (var (cs, ce) in _o.CoveredSpans())
            {
                double loopEnd = Math.Min(w, _o.BeatToX(ce));
                double loopStart = Math.Max(0, _o.BeatToX(cs));
                if (loopEnd > loopStart) ctx.FillRectangle(LoopStrip, new Rect(loopStart, 0, loopEnd - loopStart, 3));
            }
            if (DrawTrimBoundaries(ctx, w, h)) return;
            double origin = _o.RulerOrigin;
            double bpm = _o.Bpm?.Invoke() ?? 0;
            if (RulerDisplay.ShowTime && bpm > 0) RenderTime(ctx, h, ppb, viewEnd, origin, bpm);
            else if (_o._projectMeterGrid is { } meter)
            {
                foreach (double beat in meter.Lines(_o.ScrollBeats + origin, viewEnd + origin,
                    region => ppb * region.BeatLength >= 30 ? region.BeatLength : region.BarLength))
                {
                    double b = beat - origin;
                    double x = _o.BeatToX(b);
                    var pen = _o.GridPen(b);
                    ctx.DrawLine(pen, new Point(x + 0.5, 0), new Point(x + 0.5, h));
                    if (b >= _o.VisibleRulerEnd - 1e-9) continue;
                    var ft = new NotaFormattedText(_o.GridLabel(b), NotaNum.Culture, FlowDirection.LeftToRight,
                        NumFace, 9, pen == BarPen ? RulerBarText : LabelText);
                    ctx.DrawText(ft, new Point(x + 4, h - 5 - ft.Height));
                }
            }
            else
            {
                // Label every 1/16, beat, or bar while there is room for its text. Ticks stay on
                // the editor's own grid; the labels read where each sits in the arrangement.
                double step = RulerLabels.PianoRollStep(ppb, _o._beatsPerBar);
                double firstGridBeat = Math.Ceiling(_o.VisibleRulerStart / step) * step;
                double startB = Math.Max(firstGridBeat, Math.Floor(_o.ScrollBeats / step) * step);
                for (int k = 0; ; k++)
                {
                    double b = startB + k * step;
                    if (b > viewEnd + 1e-9) break;
                    double x = _o.BeatToX(b);
                    int bpb = _o._beatsPerBar;
                    bool bar = Math.Abs(b / bpb - Math.Round(b / bpb)) < 1e-6;
                    ctx.DrawLine(bar ? BarPen : BeatPen, new Point(x + 0.5, 0), new Point(x + 0.5, h));
                    if (b >= _o.VisibleRulerEnd - 1e-9) continue;
                    string label = RulerLabels.Bars(origin + b, step, bpb, NotaNum.Culture);
                    var ft = new NotaFormattedText(label, NotaNum.Culture, FlowDirection.LeftToRight, NumFace, 9, bar ? RulerBarText : LabelText);
                    ctx.DrawText(ft, new Point(x + 4, h - 5 - ft.Height));
                }
            }
            _o.DrawOutsideClip(ctx, w, h);
        }
    }

    // ---- keys column -----------------------------------------------------
    private sealed class KeysColumn : Control
    {
        private readonly PianoRollView _o;
        private int _hover = -1;
        public KeysColumn(PianoRollView o) { _o = o; }
        private double RowH => _o.RowH;

        // A press plays the key on the track's instrument (#47) until release. Dragging
        // vertically past a few pixels turns the press into the row zoom of specs/019 — down
        // taller, up shorter, the pressed key held at the press height — and lets the note
        // go; with Shift held the drag glides through the keys instead. ⌘/Ctrl-click
        // selects every note of that pitch (⇧ adds to the selection) and plays nothing.
        private static readonly Cursor ZoomCursor = new(StandardCursorType.SizeNorthSouth);
        private const double ZoomSlop = 4;
        private enum Press { None, Key, Glide, Zoom }
        private Press _press;
        private double _pressY, _pressRowH;

        private int PitchAt(double y) => _o.PitchAtY(y);
        private const float KeyVelocity = VelocityReset.Default;

        // The label mode (C-only vs. every note) is app-wide: follow it while on
        // screen only — a roll is rebuilt for every clip, so a lasting subscription would leak.
        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            LabelModeChanged += InvalidateVisual;
        }
        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            LabelModeChanged -= InvalidateVisual;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _o._gridControl.Dragging) return;
            int pitch = PitchAt(e.GetPosition(this).Y);
            e.Handled = true;
            if (ArrangementView.IsPrimaryDown(e.KeyModifiers))
            {
                _o.SelectPitch(pitch, (e.KeyModifiers & KeyModifiers.Shift) != 0);
                return;
            }
            _press = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? Press.Glide : Press.Key;
            _pressY = e.GetPosition(_o._bodyScroll).Y;
            _pressRowH = RowH;
            _o.Audition(pitch, KeyVelocity, force: true);
            e.Pointer.Capture(this);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            if (_press == Press.None) return;
            e.Pointer.Capture(null);
            EndPress();
            e.Handled = true;
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => EndPress();

        private void EndPress()
        {
            if (_press == Press.None) return;
            _press = Press.None;
            _o.StopAudition();
            Cursor = null;
        }

        // ⌘⌥+wheel zooms rows here too; any other wheel is left to the body ScrollViewer.
        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            if (IsRowZoomWheel(e.KeyModifiers))
            {
                _o.ZoomRowsAt(WheelInput.ZoomFactor(e.Delta.Y, 1.2), e.GetPosition(_o._bodyScroll).Y);
                e.Handled = true;
            }
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            if (_press == Press.Key && Math.Abs(e.GetPosition(_o._bodyScroll).Y - _pressY) > ZoomSlop)
            {
                _press = Press.Zoom;   // a drag, not a key press: zoom, and let the note go
                _o.StopAudition();
                Cursor = ZoomCursor;
            }
            if (_press == Press.Zoom)
            {
                double dy = e.GetPosition(_o._bodyScroll).Y - _pressY;
                _o.SetRowHeightAt(_pressRowH * Math.Exp(dy * 0.01), _pressY);
                return;
            }
            int p = PitchAt(e.GetPosition(this).Y);
            if (_press == Press.Glide) _o.Audition(p, KeyVelocity, force: true);
            if (p != _hover) { _hover = p; InvalidateVisual(); }
        }
        protected override void OnPointerExited(PointerEventArgs e)
        {
            if (_hover != -1) { _hover = -1; InvalidateVisual(); }
        }

        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width;
            ctx.FillRectangle(KeysBg, new Rect(0, 0, w, Bounds.Height));
            var rows = _o._rows;
            // Folded, every row is labelled (there are few, and they aren't a keyboard any more).
            // Chromatic too when the user asked for every note, provided the rows
            // are tall enough to fit the names.
            bool labelAll = !rows.IsChromatic || (LabelAllNotes && RowH >= MinLabelRowH);
            // With the scale on, the keyboard names the scale's notes (when the rows have room),
            // the root in ink 1 at 600 with a 3 px edge on the grid side (specs/125, FR-010).
            bool scale = _o._scaleOn && !_o._rowsArePads;
            bool labelScale = scale && RowH >= MinLabelRowH;
            for (int r = 0; r < rows.Count; r++)
            {
                int p = rows.PitchAt(r);
                double y = r * RowH;
                ctx.FillRectangle(IsBlack(p) && rows.IsChromatic ? KeyBlack : KeyWhite, new Rect(0, y, w, RowH));
                bool root = false;
                if (rows.Mark(r) == PianoRowMark.NoPad) ctx.FillRectangle(OutScaleWash, new Rect(0, y, w, RowH));
                else if (scale)
                {
                    root = _o.IsRoot(p);
                    if (root)
                    {
                        ctx.FillRectangle(RootTint, new Rect(0, y, w, RowH));
                        ctx.FillRectangle(RootEdge, new Rect(w - 3, y, 3, RowH));
                    }
                    else if (!_o.InScale(p)) ctx.FillRectangle(OutScaleWash, new Rect(0, y, w, RowH));
                }
                bool octave = rows.IsChromatic ? p % 12 == 0 : r == rows.Count - 1 || rows.PitchAt(r + 1) / 12 != p / 12;
                double boundary = y + RowH - Math.Min(0.5, RowH / 2);
                ctx.DrawLine(octave ? KeyOctaveLine : KeyLine, new Point(0, boundary), new Point(w, boundary));
                if (root) DrawKeyLabel(ctx, p, y, w, KeyLabelHot, strong: true);
                else if (labelScale ? _o.InScale(p) : labelAll || p % 12 == 0) DrawKeyLabel(ctx, p, y, w, KeyLabel);
            }
            // Currently-pressed keys (computer keyboard / MIDI): light the key solid + label it.
            if (_o._held.Count > 0)
                foreach (int hp in _o._held)
                {
                    if (!_o.HasRow(hp)) continue;
                    double y = _o.PitchY(hp);
                    ctx.FillRectangle(HeldKeyFill, new Rect(0, y, w, _o.FilledRowHeight));
                    DrawKeyLabel(ctx, hp, y, w, KeyLabelOnAccent);
                }
            // The key the roll itself is sounding (a pressed key, an auditioned note).
            if (_o._auditionPitch >= MinPitch && !_o._held.Contains(_o._auditionPitch) && _o.HasRow(_o._auditionPitch))
            {
                double y = _o.PitchY(_o._auditionPitch);
                ctx.FillRectangle(HeldKeyFill, new Rect(0, y, w, _o.FilledRowHeight));
                DrawKeyLabel(ctx, _o._auditionPitch, y, w, KeyLabelOnAccent);
            }
            // Hovered key: highlight it and label its note name (works for black keys too,
            // where the octave-C label wouldn't otherwise show).
            if (_hover >= MinPitch && _hover != _o._auditionPitch && _o.HasRow(_hover))
            {
                double hy = _o.PitchY(_hover);
                ctx.FillRectangle(KeyHover, new Rect(0, hy, w, _o.FilledRowHeight));
                DrawKeyLabel(ctx, _hover, hy, w, KeyLabelHot);
            }
        }

        // The note name, right-aligned; on a folded Drum Rack the pad's name instead, left-aligned
        // and cut to the column.
        private void DrawKeyLabel(DrawingContext ctx, int pitch, double y, double w, IBrush ink, bool strong = false)
        {
            // The axis size once a row has room for it (the default 12px row does); down to the
            // type floor on squeezed rows.
            if (RowH < NotaType.Floor / 2) return;
            double size = Math.Clamp(RowH - 2, NotaType.Floor, NotaType.Axis);
            string? pad = _o._rows.Label(_o._rows.NearestRow(pitch));
            if (pad is not null)
            {
                var name = new NotaFormattedText(pad, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NotaFonts.Sans, size, ink)
                    { MaxTextWidth = Math.Max(1, w - 8), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
                ctx.DrawText(name, new Point(4, y + (RowH - name.Height) / 2));
                return;
            }
            var face = strong ? new Typeface(NumFace.FontFamily, NumFace.Style, FontWeight.SemiBold) : NumFace;
            var ft = new NotaFormattedText(NoteName(pitch), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, ink);
            ctx.DrawText(ft, new Point(w - ft.Width - (strong ? 7 : 5), y + (RowH - ft.Height) / 2));
        }
    }

    // ---- note grid (interactive) -----------------------------------------
    private sealed partial class NoteGrid : Control
    {
        private readonly PianoRollView _o;
        // PlayheadPending: pressed on the playhead line over empty space — a drag scrubs the
        // transport (Scrub), a click without movement stays an ordinary empty-space click.
        // Place: the button is still down after the double-click that added a note (#45).
        private const double ClickSlop = 4;
        private bool _emptyClickMoved;
        private bool _createdOnFirstClick;
        private EditTool _pressTool;   // the tool the last press used
        private Point _emptyPress;
        private StretchPolicy? _stretch;
        private IStretchGrid? _stretchGrid;
        private bool _duplicateStarted;
        private Point _panPointer;
        private double _panBeat, _panY;
        private enum Mode { None, Move, Duplicate, Velocity, Resize, ResizeLeft, Stretch, Pan, Marquee, PlayheadPending, Scrub, Place, Erase, Stroke, MuteSweep, InlineBend }
        private MidiNote _inlineNote;
        private double _pressX;
        private const double PlayheadGrabPx = 3, ScrubSlop = 3;
        private Mode _drag = Mode.None;
        /// <summary>A note move / resize / box selection is in progress.</summary>
        internal bool Dragging => _drag != Mode.None;
        private bool _dragMoved;

        // Move/resize: each selected note's state at grab time + the primary grabbed.
        private readonly Dictionary<int, (double start, int pitch, double len, int owner)> _orig = new();
        private int _primary = -1;
        private double _grabBeat;       // pointer-beat minus primary start, at grab (Move)
        private double _edgeGrab;       // pointer beat minus the grabbed edge at press (Resize / ResizeLeft)
        private int _rowGrab;           // pointer row minus the primary's row at grab (Move)

        // Place: what the held drag does now (re-anchored when the modifiers change it) and
        // where a velocity drag started.
        private PlaceDragKind _placeKind;
        private double _velY;
        private float _velAnchor;

        // Marquee (grid coords) + the selection to union with when additive.
        private Point _marqueeA, _marqueeB;
        private bool _marqueeAdd;
        private readonly HashSet<int> _selBase = new();

        // Hover affordance (mirrors the arrangement grid): resize cursor on the trim edge, a
        // move/four-arrows cursor over a note body, plain arrow on empty space.
        private int _hoverNote = -1;
        private bool _hoverLeft;   // the hovered trim edge is the note's start
        private int _cursorKind;   // 0 arrow, 1 resize, 2 move
        private static readonly Cursor ArrowCursor = new(StandardCursorType.Arrow);
        private static readonly Cursor ResizeCursor = new(StandardCursorType.SizeWestEast);
        private static readonly Cursor MoveCursor = new(StandardCursorType.SizeAll);
        private static readonly Cursor VelocityCursor = new(StandardCursorType.SizeNorthSouth);
        private const double EdgePx = 6;

        // Live drag (feature): the pre-drag note list (to seed one undo entry) + whether the
        // live stream has started this gesture.
        private readonly List<MidiNote> _preDrag = new();
        private readonly List<int> _preDragOwners = new();
        private bool _liveStarted;

        // Vertical auto-scroll while a drag runs past the viewport edges.
        private DispatcherTimer? _autoScroll;
        private double _autoVelY;
        // The drag's lowest / highest view-y so far: an edge scrolls once the pointer moved toward it (#445).
        private double _autoMinViewY = double.NaN, _autoMaxViewY = double.NaN;
        private Point _lastGrid;

        private readonly List<(Rect Bounds, Color Color)> _doomed = new();   // per-frame scratch for the overwrite marks

        public NoteGrid(PianoRollView o)
        {
            _o = o;
            Focusable = true;
            // Leaving the grid (another panel, another clip, a dialog) lets the placement go.
            LostFocus += (_, _) =>
            {
                CancelActiveDrag();
                _o.StopAudition();
                _o.SettlePlacement();
            };
            // ⌥+pinch on a trackpad zooms rows (raised by the macOS backend; elsewhere never).
            AddHandler(PointerTouchPadGestureMagnifyEvent, (_, e) =>
            {
                if ((e.KeyModifiers & KeyModifiers.Alt) == 0) return;
                _o.ZoomRowsAt(1 + e.Delta.X, e.GetPosition(_o._bodyScroll).Y);
                e.Handled = true;
            });
        }

        private double Ppb => _o.PixelsPerBeat;
        private double BeatToX(double b) => _o.BeatToX(b);
        private double XToBeat(double x) => _o.XToBeat(x);
        private double RowH => _o.RowH;
        private double PitchToY(int p) => _o.PitchY(p);
        private int YToPitch(double y) => _o.PitchAtY(y);
        // Alt held during the gesture positions freely, as in the arrangement (FR-009).
        private bool _free;
        private double Snap(double b) => _free ? b : _o.SnapBeat(b);

        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 0) return;
            _o.EnsurePpb(w);
            ctx.FillRectangle(Bg, new Rect(0, 0, w, h));
            var rows = _o._rows;
            for (int r = 0; r < rows.Count; r++)
            {
                int p = rows.PitchAt(r);
                double y = r * RowH;
                ctx.FillRectangle(IsBlack(p) && rows.IsChromatic ? LaneBlack : LaneWhite, new Rect(0, y, w, RowH));
                if (rows.Mark(r) == PianoRowMark.NoPad) ctx.FillRectangle(OutScaleWash, new Rect(0, y, w, RowH));
                else if (_o._scaleOn && !_o._rowsArePads)
                {
                    if (_o.IsRoot(p)) ctx.FillRectangle(RootTint, new Rect(0, y, w, RowH));
                    else if (_o.InScale(p)) ctx.FillRectangle(InScaleTint, new Rect(0, y, w, RowH));
                    else ctx.FillRectangle(OutScaleWash, new Rect(0, y, w, RowH));
                }
                bool octave = rows.IsChromatic ? p % 12 == 0 : r == rows.Count - 1 || rows.PitchAt(r + 1) / 12 != p / 12;
                double boundary = y + RowH - Math.Min(0.5, RowH / 2);
                ctx.DrawLine(octave ? RowOctaveLine : RowLine, new Point(0, boundary), new Point(w, boundary));
            }
            // Played-key rows: a faint wash across the grid so you see where the pressed note sits.
            if (_o._held.Count > 0)
                foreach (int hp in _o._held)
                    if (_o.HasRow(hp))
                        ctx.FillRectangle(HeldRowTint, new Rect(0, PitchToY(hp), w, RowH));
            double ppb = Ppb;
            _o.DrawGridLines(ctx, w, h);
            _o.DrawReferenceNotes(ctx, w, h, outside: false);
            var notes = _o._notes;
            // Other clips' notes first, so the active clip's draw on top where they overlap.
            bool multi = _o._set.IsMulti;
            for (int pass = multi ? 0 : 1; pass < 2; pass++)
            {
                using var opacity = pass == 0 ? ctx.PushOpacity(GhostNoteOpacity) : default;
                for (int i = 0; i < notes.Count; i++)
                {
                    var n = notes[i];
                    if (_o.IsHiddenGhost(i)) continue;
                    if (!_o.HasRow(n.Pitch)) continue;
                    bool inactive = multi && _o._owner[i] != _o._set.Active;
                    if (inactive != (pass == 0)) continue;
                    using var erasing = _erasing.Contains(i) ? ctx.PushOpacity(ErasingOpacity) : default;   // Erase's preview
                    double x = BeatToX(n.StartBeat), y = PitchToY(n.Pitch);
                    double nw = Math.Max(3, n.LengthBeats * ppb);
                    bool sel = _o._selection.Contains(i);
                    var r = new Rect(x, y, Math.Max(2, nw - 1), _o.FilledRowHeight); var dr = SnapChip.ClampHorizontal(r, w, 8);
                    bool muted = n.IsMuted;
                    if (_o.IsGhost(i))   // a tool's preview: brass outline over the clip's own notes
                    {
                        var outline = dr.Deflate(Math.Min(0.5, dr.Height / 4));
                        ctx.DrawRectangle(muted ? MutedNoteFill() : GhostFill, GhostEdge, outline, NotaRadius.FineValue, NotaRadius.FineValue);
                        continue;
                    }
                    if (sel)
                    {
                        var outline = dr.Deflate(Math.Min(0.5, dr.Height / 4));
                        ctx.DrawRectangle(muted ? MutedNoteFill() : NoteSel, NoteSelEdge, outline, NotaRadius.FineValue, NotaRadius.FineValue);
                    }
                    else
                    {
                        // Inactive clips keep their track colour, even in articulation colour mode.
                        var c = muted && !inactive ? MutedNoteColor() : inactive ? _o.SlotColor(_o._owner[i]) : _o.ColorOf(i);
                        double a = 0.45 + 0.55 * Math.Clamp(n.Velocity, 0, 1);
                        if (muted) a = 1;
                        bool outOfScale = !muted && !_o.InScale(n.Pitch);   // hatched below, over the track colour
                        // A pending placement covers part of this note: the part settling will cut
                        // (or all of it, when it goes) reads faint behind a dashed track-colour edge.
                        var fate = _o._placementPending && _o._selection.Count > 0
                            ? NoteOverwrite.Fate(i, notes, _o.PlacedForRender(), _o._owner) : default;
                        double appear = _o._recPreview?.Progress(n.Pitch, _o._recClipStart + n.StartBeat) ?? 1;
                        if (fate.Kind == NoteFateKind.Kept && appear < 1)
                            ctx.FillRectangle(RecordPreview.AppearBrush(c, appear), dr, (float)NotaRadius.FineValue);
                        else if (fate.Kind == NoteFateKind.Kept)
                            ctx.FillRectangle(new SolidColorBrush(Color.FromArgb((byte)(255 * a), c.R, c.G, c.B)), dr, (float)NotaRadius.FineValue);
                        else
                        {
                            double keepW = fate.Kind == NoteFateKind.Cut ? Math.Min(r.Width, fate.CutLength * ppb) : 0;
                            if (keepW > 0)
                                ctx.FillRectangle(new SolidColorBrush(Color.FromArgb((byte)(255 * a), c.R, c.G, c.B)), r.WithWidth(keepW), (float)NotaRadius.FineValue);
                            var doomed = new Rect(r.X + keepW, r.Y, Math.Max(1, r.Width - keepW), r.Height);
                            ctx.FillRectangle(new SolidColorBrush(Color.FromArgb((byte)(255 * a * 0.25), c.R, c.G, c.B)), doomed, (float)NotaRadius.FineValue);
                            _doomed.Add((doomed, c));
                        }
                        if (outOfScale && appear >= 1) DrawOutOfScaleHatch(ctx, dr);
                    }
                    if (n.ExpressionId > 0 || _o._expr.Editing(i)) DrawExpression(ctx, i, n, r, sel, ppb);
                    // FR-014: an articulation the map no longer holds — a warning notch at the note's start.
                    if (n.ArticulationId > 0 && _o.HasMissingArticulation(i))
                        ctx.FillRectangle(NotaPalette.Warning, new Rect(r.X, r.Y, Math.Min(3, r.Width), r.Height), (float)NotaSkin.MapRadius(1));
                    // Resize-edge affordance: a bright bar on the edge a drag would trim.
                    bool edgeHi = ((_drag == Mode.Resize || _drag == Mode.ResizeLeft || (_drag == Mode.Place && _placeKind == PlaceDragKind.Length)) && sel)
                                  || (_drag == Mode.None && _hoverNote == i && !_o.IsLocked(i));
                    if (edgeHi && RowH > 3)
                    {
                        bool left = _drag == Mode.ResizeLeft || (_drag == Mode.None && _hoverLeft);
                        ctx.FillRectangle(EdgeHighlight, new Rect(left ? x : x + r.Width - 2.5, y + 1, 2.5, RowH - 3));
                    }
                }
                // Overwrite outlines belong above the notes in the current paint layer.
                foreach (var (d, dc) in _doomed)
                    ctx.DrawRectangle(null, new Pen(new SolidColorBrush(dc), 1, DashStyle.Dash), d.Deflate(Math.Min(0.5, d.Height / 4)), NotaRadius.FineValue, NotaRadius.FineValue);
                _doomed.Clear();
            }
            // Keys held into the recording take (#56): from the key-down to the capture clock,
            // not editable — they become ordinary notes when released.
            if (_o._recPreview is { } rp)
                foreach (var hn in rp.Held)
                {
                    if (!_o.HasRow(hn.Pitch)) continue;
                    double s = hn.StartBeat - _o._recClipStart, e = Math.Max(hn.StartBeat, rp.NowBeat) - _o._recClipStart;
                    double hx = BeatToX(s), hw = Math.Max(3, (e - s) * ppb);
                    if (hx + hw < 0 || hx > w) continue;
                    var c = _o._trackColor;
                    double p = rp.Progress(hn.Pitch, hn.StartBeat);
                    var hr = new Rect(hx, PitchToY(hn.Pitch), Math.Max(2, hw - 1), _o.FilledRowHeight);
                    ctx.FillRectangle(p < 1 ? RecordPreview.AppearBrush(c, p)
                        : new SolidColorBrush(Color.FromArgb((byte)(255 * (0.45 + 0.55 * Math.Clamp(hn.Velocity, 0, 1))), c.R, c.G, c.B)), hr, (float)NotaRadius.FineValue);
                }
            _o.DrawOutsideClip(ctx, w, h);
            _o.DrawReferenceNotes(ctx, w, h, outside: true);
            if (_drag == Mode.Marquee && _lasso) DrawLasso(ctx);
            else if (_drag == Mode.Marquee)
            {
                var r = RectOf(_marqueeA, _marqueeB);
                ctx.FillRectangle(MarqueeFill, r);
                ctx.DrawRectangle(null, MarqueePen, r);
            }
        }

        // FR-012: a note outside the scale keeps its track colour under thin diagonal lines, so it
        // reads apart without a red edge (an out-of-scale note can be meant).
        private static void DrawOutOfScaleHatch(DrawingContext ctx, Rect r)
        {
            if (r.Width < 4 || r.Height < 3) return;
            const double step = 4;
            using (ctx.PushClip(new RoundedRect(r, NotaRadius.FineValue)))
                for (double x0 = r.X - r.Height; x0 < r.Right; x0 += step)
                    ctx.DrawLine(OutScaleHatch, new Point(x0, r.Bottom), new Point(x0 + r.Height, r.Y));
        }

        // The note's recorded MPE: pressure shades up from its floor, the bend is drawn as the
        // pitch it played (a semitone per row), both held flat before the first point and after
        // the last, and both kept within the note's length.
        private void DrawExpression(DrawingContext ctx, int index, MidiNote n, Rect r, bool sel, double ppb)
        {
            double x0 = r.X, x1 = r.Right, mid = r.Y + RowH * 0.5;
            List<Point> Curve(ExpressionDimension d, Func<float, double> y)
            {
                var line = new List<Point>();
                // A curve being edited in the lane shows here live.
                foreach (var (b, v) in _o._expr.EditingCurve(index, d) ?? _o.CurveOf(n, d))
                {
                    double x = Math.Clamp(x0 + b * ppb, x0, x1);
                    if (line.Count == 0 && x > x0) line.Add(new Point(x0, y(v)));
                    line.Add(new Point(x, y(v)));
                }
                if (line.Count > 0 && line[^1].X < x1) line.Add(new Point(x1, line[^1].Y));
                return line;
            }
            var pressure = Curve(ExpressionDimension.Pressure, v => r.Bottom - Math.Clamp(v, 0, 1) * (r.Height - 1));
            if (pressure.Count > 1)
            {
                var g = new StreamGeometry();
                using (var gc = g.Open())
                {
                    gc.BeginFigure(new Point(pressure[0].X, r.Bottom), true);
                    foreach (var p in pressure) gc.LineTo(p);
                    gc.LineTo(new Point(pressure[^1].X, r.Bottom));
                    gc.EndFigure(true);
                }
                using (ctx.PushClip(r)) ctx.DrawGeometry(PressureShade, null, g);
            }
            var bend = Curve(ExpressionDimension.Bend, v => mid - v * RowH);
            if (bend.Count > 1)
            {
                var g = new StreamGeometry();
                using (var gc = g.Open())
                {
                    gc.BeginFigure(bend[0], false);
                    for (int i = 1; i < bend.Count; i++) gc.LineTo(bend[i]);
                    gc.EndFigure(false);
                }
                if (!sel) ctx.DrawGeometry(null, BendPen, g);
                else
                {
                    // Brass where it leaves the (brass) note, dark ink across the note itself.
                    ctx.DrawGeometry(null, CurvePen, g);
                    using (ctx.PushClip(r)) ctx.DrawGeometry(null, BendPenOnSel, g);
                }
            }
        }

        private static Color MutedNoteColor()
        {
            var ink = NotaPalette.TextMuted.Color;
            byte gray = (byte)Math.Round(0.2126 * ink.R + 0.7152 * ink.G + 0.0722 * ink.B);
            return Color.FromRgb(gray, gray, gray);
        }

        private static IBrush MutedNoteFill() => new SolidColorBrush(MutedNoteColor());

        private static Rect RectOf(Point a, Point b)
            => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

        // The note under p, and which trim edge (if any) p is on: +1 end, −1 start, 0 body.
        // On a short note each edge zone shrinks to a third, so the body stays grabbable.
        private int HitTest(Point p, out int edge)
        {
            edge = 0;
            var notes = _o._notes;
            // The active clip's notes are on top, so they win a click where clips overlap.
            int best = -1, bestEdge = 0;
            for (int i = notes.Count - 1; i >= 0; i--)
            {
                var n = notes[i];
                if (!_o.HasRow(n.Pitch) || _o.IsLocked(i) || _o.IsHiddenGhost(i)) continue;
                double x = BeatToX(n.StartBeat), y = PitchToY(n.Pitch), nw = Math.Max(3, n.LengthBeats * Ppb);
                if (!new Rect(x, y, nw, RowH).Contains(p)) continue;
                if (_o._owner[i] != _o._set.Active)
                {
                    if (best < 0) { best = i; double z = Math.Min(EdgePx, nw / 3); bestEdge = p.X >= x + nw - z ? 1 : p.X <= x + z ? -1 : 0; }
                    continue;
                }
                double zone = Math.Min(EdgePx, nw / 3);
                edge = p.X >= x + nw - zone ? 1 : p.X <= x + zone ? -1 : 0;
                return i;
            }
            edge = bestEdge;
            return best;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (_drag == Mode.None && e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed)
            {
                _drag = Mode.Pan;
                _panPointer = e.GetPosition(_o._bodyScroll);
                _panBeat = _o.ScrollBeats;
                _panY = _o._bodyScroll.Offset.Y;
                Cursor = MoveCursor;
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }
            if (_drag == Mode.Pan) return;
            Focus();
            // Right-click a note: its articulation (specs/085). The selection stays when the note is
            // in it (a chord, a phrase), else the note alone is selected first.
            if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed && _drag == Mode.None)
            {
                if (ToolRightPress(e)) return;
                int rhit = HitTest(e.GetPosition(this), out _);
                if (rhit < 0) return;
                // A pending paste / drawn note lands first (settling can cut or remove notes): hit again.
                if (!_o._selection.Contains(rhit) && _o.SettlePlacement()) rhit = HitTest(e.GetPosition(this), out _);
                if (rhit < 0) return;
                if (!_o._selection.Contains(rhit)) { _o._selection.Clear(); _o._selection.Add(rhit); _o.Invalidate(); _o.Changed?.Invoke(); }
                double beat = XToBeat(e.GetPosition(this).X);
                _o.ShowArticulationMenu(this, rhit, (e.KeyModifiers & KeyModifiers.Alt) != 0 ? beat : _o.SnapBeat(beat));
                e.Handled = true;
                return;
            }
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            // The tool decides at the press (a hold that starts mid-drag changes nothing). Draw and
            // Erase take every click on its own, so quick clicks never read as a double-click.
            var tool = ActiveTool;
            _pressTool = tool;
            ClipToolKeys.GestureStarted();
            int clicks = tool == EditTool.Select ? e.ClickCount : 1;
            if (clicks == 1) FlushPendingDraw();
            _o.EndVelocityWheel();   // a press starts a new edit: close the wheel's burst first
            var p = e.GetPosition(this);
            _free = (e.KeyModifiers & KeyModifiers.Alt) != 0;
            bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            int hit = HitTest(p, out int edge);
            // Any press that changes the selection lets a pending placement go first; settling
            // can cut or remove notes, so hit-test again on the settled notes.
            bool keepsSelection = (clicks >= 2 && _createdOnFirstClick) ||
                (clicks == 1 && !shift && hit >= 0 && _o._selection.Contains(hit));
            if (!keepsSelection && _o.SettlePlacement()) hit = HitTest(p, out edge);
            if (tool == EditTool.Erase) { BeginErase(e, p); return; }
            if (tool is EditTool.Paint or EditTool.Line) { BeginStroke(e, p, tool); return; }
            if (tool == EditTool.Split) { SplitAt(e, p, hit); return; }
            if (tool == EditTool.Mute) { BeginMute(e, p); return; }
            if (tool == EditTool.Draw && hit >= 0 && _o.Lane == LaneMode.Bend && _o.CreateExpression is not null && Touchable(hit))
            {
                if (!_o._selection.Contains(hit)) { _o._selection.Clear(); _o._selection.Add(hit); }
                _primary = hit;
                _inlineNote = _o._notes[hit];
                _drag = Mode.InlineBend;
                _o._expr.BeginInline(hit, _free);
                UpdateInlineBend(p);
                e.Pointer.Capture(this);
                e.Handled = true;
                _o.Invalidate(); _o.Changed?.Invoke();
                return;
            }
            if (tool == EditTool.Draw && hit < 0 && !(_o.OnPlayheadLine(p.X, PlayheadGrabPx) && !shift)) { BeginDraw(e, p); return; }

            // A double-click on empty grid adds the note when a single click doesn't (Settings →
            // Editing); then it takes the same hold-and-drag placement as a note the first click drew.
            if (!SingleClickAddsNote && clicks == 2 && hit < 0 && !shift && !_createdOnFirstClick)
                DrawNote(p, _free, e.Pointer.Type);

            if (clicks >= 2)
            {
                // The first click may have drawn the note now under the cursor.
                // Keep it, and allow the existing hold-and-drag placement gestures.
                if (_createdOnFirstClick)
                {
                    if (clicks == 2 && _o._selection.Count == 1 &&
                        (hit < 0 || _o._selection.Contains(hit)))
                    {
                        _primary = _o._selection.First();
                        _preDrag.Clear(); _preDrag.AddRange(_o._notes);
                        _preDragOwners.Clear(); _preDragOwners.AddRange(_o._owner);
                        _dragMoved = false;
                        _liveStarted = !_o.AutoExpand;
                        _pendingDraw?.Stop();
                        _drag = Mode.Place;
                        AnchorPlace(p, PlaceKind(e.KeyModifiers));
                        _lastGrid = p;
                        var n = _o._notes[_primary];
                        _o.Audition(n.Pitch, n.Velocity, slot: _o._owner[_primary]);
                        e.Pointer.Capture(this);
                    }
                }
                else if (clicks == 2 && hit >= 0 && !shift)
                {
                    _o.RemoveNoteAt(hit);
                    _o._selection.Clear();
                    _o.Invalidate(); _o.CommitNotes(); _o.Changed?.Invoke();
                }
                e.Handled = true;
                return;
            }

            _createdOnFirstClick = false;
            _emptyPress = p;
            _emptyClickMoved = false;

            // The playhead line over empty space can be dragged to scrub (#278); notes under it
            // stay editable, and a plain click there is still an empty-space click.
            if (hit < 0 && !shift && _o.OnPlayheadLine(p.X, PlayheadGrabPx))
            {
                _drag = Mode.PlayheadPending;
                _pressX = p.X;
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }

            if (hit >= 0)
            {
                if (shift)   // toggle membership, no drag
                {
                    if (!_o._selection.Add(hit)) _o._selection.Remove(hit);
                    _o.Invalidate(); _o.Changed?.Invoke();
                    e.Handled = true;
                    return;
                }
                if (!_o._selection.Contains(hit)) { _o._selection.Clear(); _o._selection.Add(hit); }
                // A note of another clip makes that clip active (header, inspector, envelopes).
                if (_o._selection.Count == 1 && _o._owner[hit] != _o._set.Active) _o.SetActiveClip(_o._owner[hit]);
                e.Pointer.Capture(this);
                _o.Audition(_o._notes[hit].Pitch, _o._notes[hit].Velocity, slot: _o._owner[hit]);
                _primary = hit;
                _o.Remember(hit);
                _dragMoved = false;
                _orig.Clear();
                foreach (int i in _o._selection)
                    if (i >= 0 && i < _o._notes.Count) { var nn = _o._notes[i]; _orig[i] = (nn.StartBeat, nn.Pitch, nn.LengthBeats, _o._owner[i]); }
                _preDrag.Clear(); _preDrag.AddRange(_o._notes);
                _preDragOwners.Clear(); _preDragOwners.AddRange(_o._owner);
                _liveStarted = false;
                if (edge != 0)
                {
                    _drag = edge > 0 ? Mode.Resize : Mode.ResizeLeft;
                    var g = _orig[hit];
                    _edgeGrab = XToBeat(p.X) - (edge > 0 ? g.start + g.len : g.start);
                    if (_free) BeginStretch(edge, XToBeat(p.X));
                    Cursor = ResizeCursor; _cursorKind = 1;
                }
                else if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0 && IsVelocityZone(hit, p))
                {
                    _drag = Mode.Velocity;
                    _velY = p.Y;
                    Cursor = VelocityCursor; _cursorKind = 3;
                }
                else { _drag = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0 ? Mode.Duplicate : Mode.Move; _duplicateStarted = false; _grabBeat = XToBeat(p.X) - _o._notes[hit].StartBeat; _rowGrab = 0; Cursor = MoveCursor; _cursorKind = 2; }
                if (HasValueDrag)
                {
                    _dragClips = _o._set.Clips.ToArray();
                    _dragOrigin = _o._set.Origin;
                }
                _lastGrid = p;
                _o.Invalidate(); _o.Changed?.Invoke();
            }
            else   // marquee on empty space
            {
                _selBase.Clear();
                if (shift) _selBase.UnionWith(_o._selection); else _o._selection.Clear();
                _marqueeAdd = shift;
                _drag = Mode.Marquee; _marqueeA = _marqueeB = p; _lastGrid = p;
                BeginLasso(tool, p);
                e.Pointer.Capture(this);
                _o.Invalidate(); _o.Changed?.Invoke();
            }
            e.Handled = true;
        }

        private bool InlineTargetValid() => _o.Lane == LaneMode.Bend && Touchable(_primary)
            && _inlineNote == _o._notes[_primary];

        private void UpdateInlineBend(Point p)
        {
            if (!InlineTargetValid()) { EndInlineBend(false); return; }
            double center = PitchToY(_inlineNote.Pitch) + RowH * 0.5;
            double beat = Math.Clamp(XToBeat(p.X), _inlineNote.StartBeat, _inlineNote.StartBeat + _inlineNote.LengthBeats);
            _o._expr.DrawInline(beat, (float)Math.Clamp((center - p.Y) / RowH, -96, 96));
        }

        private void EndInlineBend(bool commit)
        {
            _drag = Mode.None;
            _o._expr.EndInline(_primary, commit && InlineTargetValid());
            Avalonia.Threading.Dispatcher.UIThread.Post(_o.ApplyDeferredFold);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            var p = e.GetPosition(this);
            if (_drag == Mode.InlineBend) { UpdateInlineBend(p); return; }
            _free = (e.KeyModifiers & KeyModifiers.Alt) != 0;   // live, so Alt can toggle mid-drag
            if (_drag == Mode.Pan)
            {
                var scroll = _o._bodyScroll;
                var delta = e.GetPosition(scroll) - _panPointer;
                if (delta.X != 0) _o.FollowTimeline?.NoteManualScroll();
                _o.SetScrollBeats(_panBeat - delta.X / Ppb);
                scroll.Offset = new Vector(scroll.Offset.X,
                    Math.Clamp(_panY - delta.Y, 0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height)));
                e.Handled = true;
                return;
            }
            if (_drag == Mode.None) { UpdateHover(p); return; }
            if (_drag == Mode.Erase) { EraseMove(p); return; }
            if (_drag == Mode.Stroke) { StrokeMove(p); return; }
            if (_drag == Mode.MuteSweep) { MuteMove(p); return; }
            if (_drag is Mode.Marquee or Mode.PlayheadPending)
            {
                _emptyClickMoved |= BeyondClickSlop(p);
                if (_drag == Mode.Marquee && !_emptyClickMoved) return;
            }
            if (_drag == Mode.PlayheadPending && Math.Abs(p.X - _pressX) >= ScrubSlop) _drag = Mode.Scrub;
            if (_drag == Mode.Scrub) _o.SeekAtX(p.X, _free);
            if (_drag is Mode.PlayheadPending or Mode.Scrub) return;
            if (DropStaleNoteDrag()) return;
            // Capture can already be gone (released outside the window): a later hover must not
            // keep shaping the note.
            if (_drag == Mode.Place && !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                EndDrag();
                return;
            }
            if (_drag == Mode.Place)
            {
                var kind = _drawPlaced ? DrawPlaceKind(e.KeyModifiers) : PlaceKind(e.KeyModifiers);
                if (kind != _placeKind) AnchorPlace(p, kind);
            }
            _lastGrid = p;
            _stretchFree = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            DragUpdate(p);
            if (_drag == Mode.Place) SyncChordTones();
            if (_drag == Mode.Velocity || (_drag == Mode.Place && _placeKind == PlaceDragKind.Velocity)) StopAutoScroll();
            else EvaluateAutoScroll(p);
        }

        private static PlaceDragKind PlaceKind(KeyModifiers m)
            => NotePlacementDrag.KindFor((m & KeyModifiers.Shift) != 0, (m & (KeyModifiers.Control | KeyModifiers.Meta)) != 0);

        // Start (or restart, when the modifiers switch what the drag does) shaping the placed
        // note from where it is now, so switching mid-drag never makes it jump.
        private void AnchorPlace(Point p, PlaceDragKind kind)
        {
            var n = _o._notes[_primary];
            _orig.Clear();
            _orig[_primary] = (n.StartBeat, n.Pitch, n.LengthBeats, _o._owner[_primary]);
            _placeKind = kind;
            _grabBeat = XToBeat(p.X) - n.StartBeat;
            _rowGrab = (int)Math.Floor(p.Y / RowH) - _o._rows.NearestRow(n.Pitch);
            _edgeGrab = XToBeat(p.X) - (n.StartBeat + n.LengthBeats);
            _velY = p.Y; _velAnchor = n.Velocity;
            (Cursor, _cursorKind) = kind switch
            {
                PlaceDragKind.Length => (ResizeCursor, 1),
                PlaceDragKind.Velocity => (VelocityCursor, 3),
                _ => (MoveCursor, 2),
            };
        }

        // Apply the current drag using a grid-space point (also re-used by auto-scroll).
        private void DragUpdate(Point p)
        {
            if (DropStaleNoteDrag()) return;
            if (_drag == Mode.Velocity)
            {
                int steps = (int)Math.Round((_velY - p.Y) / NotePlacementDrag.PxPerVelocityStep);
                float lo = 1f / 127 - _orig.Keys.Min(i => _preDrag[i].Velocity);
                float hi = 1 - _orig.Keys.Max(i => _preDrag[i].Velocity);
                float delta = Math.Clamp(steps / 127f, Math.Min(0, lo), hi);
                foreach (int index in _orig.Keys)
                {
                    var note = _preDrag[index];
                    if (delta != 0) note = note with { Velocity = Math.Clamp(note.Velocity + delta, 1f / 127, 1) };
                    _o._notes[index] = note;
                }
                _dragMoved = delta != 0;
                _o.Invalidate();
                _o.Changed?.Invoke();
                return;
            }
            if (_drag == Mode.Stretch)
            {
                UpdateStretch(p);
                return;
            }
            var place = _drag == Mode.Place ? _placeKind : (PlaceDragKind?)null;
            if (_drag == Mode.Duplicate && !_duplicateStarted)
            {
                if (!BeyondClickSlop(p)) return;
                var originals = _orig.Keys.OrderBy(i => i).ToArray();
                int primary = _primary;
                _selBase.Clear();
                _selBase.UnionWith(originals);
                _o._selection.Clear();
                _orig.Clear();
                foreach (int source in originals)
                {
                    var note = _preDrag[source];
                    int owner = _preDragOwners[source];
                    int destination = _o._notes.Count;
                    _o.AddNote(note, owner);
                    _o._selection.Add(destination);
                    _orig.Add(destination, (note.StartBeat, note.Pitch, note.LengthBeats, owner));
                    if (source == primary) _primary = destination;
                }
                _duplicateStarted = true;
            }
            if (_drag is Mode.Move or Mode.Duplicate || place == PlaceDragKind.Move)
            {
                var pr = _orig[_primary];
                double rawStart = XToBeat(p.X) - _grabBeat;
                // A modifier switch re-anchors on the note as it is. Snapping that beat on the
                // same move would shove an off-grid note before the pointer has moved.
                double targetStart = place == PlaceDragKind.Move
                    ? NotePlacementDrag.BeatAfter(pr.start, rawStart - pr.start, Snap)
                    : Snap(rawStart);
                double dBeat = targetStart - pr.start;
                // Rows, not semitones: folded, the group moves between visible rows (specs/045).
                int dRows = _o._rows.NearestRow(pr.pitch) - ((int)Math.Floor(p.Y / RowH) - _rowGrab);
                // Clamp the shared delta so the whole group stays in-bounds (keeps shape): every
                // start within its reach — its clip and the open clips of its track it touches.
                var (lo, hi) = _o.ShiftRange(_orig.Keys, i => (_orig[i].start, _orig[i].len, _orig[i].owner), endsInside: _drag == Mode.Duplicate);
                dBeat = Math.Clamp(dBeat, lo, hi);
                dRows = _o.ClampRows(_orig.Values.Select(v => v.pitch), dRows);
                // A modifier switch lands on the note as it is: nothing to apply until the result
                // differs from the note now (not from the anchor, or dragging back would stick).
                var cur = _o._notes[_primary];
                int? scaleShift = _drag == Mode.Duplicate && _o._scaleOn && !_o.Folded
                    ? DuplicateScaleShift(pr.pitch, _o._rows.Step(pr.pitch, dRows)) : null;
                if (place != PlaceDragKind.Move || Math.Abs(pr.start + dBeat - cur.StartBeat) >= 1e-9
                    || _o._rows.Step(pr.pitch, dRows) != cur.Pitch)
                {
                    foreach (var kv in _orig)
                    {
                        var n = _o._notes[kv.Key];
                        n = n with
                        {
                            StartBeat = kv.Value.start + dBeat,
                            Pitch = scaleShift is int semitones
                                ? kv.Value.pitch + semitones : _o._rows.Step(kv.Value.pitch, dRows),
                        };
                        _o._notes[kv.Key] = n;
                        if (!_o.AutoExpand) _o._owner[kv.Key] = _o._set.OwnerAfterMove(kv.Value.owner, n.StartBeat);
                    }
                    _dragMoved = true;
                    PushLive();
                    // A drag to a new pitch re-triggers the grabbed note there (#46).
                    _o.Audition(_o._notes[_primary].Pitch, _o._notes[_primary].Velocity, slot: _o._owner[_primary]);
                }
            }
            else if (_drag == Mode.Resize || place == PlaceDragKind.Length)
            {
                // The grabbed note's end lands on the grid (not just the drag distance); the
                // rest of the selection changes by the same amount. A placement length-drag
                // keeps an off-grid end until the pointer actually moves horizontally.
                var pr = _orig[_primary];
                double anchoredEnd = pr.start + pr.len;
                double rawEnd = XToBeat(p.X) - _edgeGrab;
                double newEnd = place == PlaceDragKind.Length
                    ? NotePlacementDrag.BeatAfter(anchoredEnd, rawEnd - anchoredEnd, Snap)
                    : Snap(rawEnd);
                double dLen = newEnd - anchoredEnd;
                // Compared with the note now, not the anchor: dragging back must undo the extension.
                if (place != PlaceDragKind.Length
                    || Math.Abs(Math.Max(_o.MinNoteLen, pr.len + dLen) - _o._notes[_primary].LengthBeats) >= 1e-9)
                {
                    foreach (var kv in _orig)
                    {
                        var n = _o._notes[kv.Key];
                        n = n with { LengthBeats = Math.Max(_o.MinNoteLen, kv.Value.len + dLen) };
                        _o._notes[kv.Key] = n;
                    }
                    _dragMoved = true;
                    PushLive();
                }
            }
            else if (_drag == Mode.ResizeLeft)
            {
                // Move the start, keep the end: clamp so no note passes its own end (minus
                // one grid step) or the clip's start.
                var pr = _orig[_primary];
                double dStart = Snap(XToBeat(p.X) - _edgeGrab) - pr.start;
                foreach (var v in _orig.Values)
                {
                    double floor = (_o.AutoExpand ? -_o._set.Origin : _o._set.EditorStart(v.owner)) - v.start;
                    dStart = Math.Clamp(dStart, floor, Math.Max(floor, v.len - _o.MinNoteLen));
                }
                foreach (var kv in _orig)
                {
                    var n = _o._notes[kv.Key];
                    n = n with { StartBeat = kv.Value.start + dStart };
                    n = n with { LengthBeats = kv.Value.len - dStart };
                    _o._notes[kv.Key] = n;
                }
                _dragMoved = true;
                PushLive();
            }
            else if (place == PlaceDragKind.Velocity)
            {
                var n = _o._notes[_primary];
                float v = NotePlacementDrag.Velocity(_velAnchor, p.Y - _velY);
                if (v != n.Velocity)
                {
                    n = n with { Velocity = v };
                    _o._notes[_primary] = n;
                    _dragMoved = true;
                    PushLive();
                }
            }
            else if (_drag == Mode.Marquee)
            {
                _marqueeB = p;
                if (_lasso) _lassoPath.Add(p);
                RecomputeMarquee();
            }
            _o.Invalidate();
            _o.Changed?.Invoke();
        }

        private int DuplicateScaleShift(int pitch, int target)
        {
            int lo = pitch + MinPitch - _orig.Values.Min(n => n.pitch);
            int hi = pitch + MaxPitch - _orig.Values.Max(n => n.pitch);
            int closest = pitch;
            int distance = int.MaxValue;
            for (int candidate = lo; candidate <= hi; candidate++)
            {
                int gap = Math.Abs(candidate - target);
                if (gap >= distance || !_o.InScale(candidate)) continue;
                closest = candidate;
                distance = gap;
            }
            return closest - pitch;
        }

        private bool _stretchFree;

        private void BeginStretch(int edge, double pressBeat)
        {
            var notes = new List<StretchNote>(_orig.Count);
            foreach (var n in _orig.Values)
            {
                double floor = _o.AutoExpand ? -_o._set.Origin : _o._set.EditorStart(n.owner);
                double ceiling = _o.AutoExpand ? double.PositiveInfinity : _o._set.EditorEnd(n.owner);
                notes.Add(new StretchNote(n.start, n.len, floor, ceiling));
            }
            _stretch = StretchPolicy.Begin(notes, _orig[_primary].start, edge, pressBeat, _o.MinNoteLen);
            if (_stretch is null) return;
            _stretchGrid ??= new StretchGrid(_o);
            _drag = Mode.Stretch;
        }

        private void UpdateStretch(Point p)
        {
            var stretch = _stretch!;
            double scale = stretch.Scale(XToBeat(p.X), !_stretchFree && _o.SnapGridState.SnapOn ? _stretchGrid : null);
            foreach (var (index, original) in _orig)
            {
                _o._notes[index] = _preDrag[index] with
                {
                    StartBeat = stretch.StartOf(original.start, scale),
                    LengthBeats = StretchPolicy.LengthOf(original.len, scale),
                };
            }
            _dragMoved = Math.Abs(scale - 1) > 1e-9;
            _o.Invalidate();
            _o.Changed?.Invoke();
        }

        internal void CancelDuplicateBeforeReload()
        {
            if (_drag == Mode.Duplicate) CancelDuplicate();
        }

        private bool IsNoteIndexDrag => _drag is Mode.Move or Mode.Resize or Mode.ResizeLeft or Mode.Place
            or Mode.Velocity or Mode.Stretch or Mode.Duplicate;
        private bool _noteDragStale;

        // A Move, Resize or Place drag keeps the note indices it took at the press. A reload that
        // brings a different number of notes (the engine merged two, an edit landed meanwhile)
        // leaves them addressing other notes, or none (#617). The next pointer event drops it.
        internal void MarkNoteDragAfterReload()
        {
            if (_drag is Mode.Move or Mode.Resize or Mode.ResizeLeft or Mode.Place && (_o._notes.Count != _preDrag.Count))
                _noteDragStale = true;
        }

        // A note drag whose indices no longer fit the notes (a reload or a delete replaced them
        // mid-drag) ends as Esc would: the notes before the press come back, nothing is committed,
        // rather than indexing past the list (#617). True when it did.
        private bool DropStaleNoteDrag()
        {
            if (!IsNoteIndexDrag)
            {
                _noteDragStale = false;
                return false;
            }
            bool stale = _noteDragStale || NoteDragIndicesOutOfRange();
            _noteDragStale = false;
            if (!stale) return false;
            if (_drag == Mode.Duplicate) CancelDuplicate();
            else CancelNotePreview();
            return true;
        }

        private bool NoteDragIndicesOutOfRange()
        {
            int count = _o._notes.Count;
            if (_o._owner.Count != count || _primary < 0 || _primary >= count) return true;
            foreach (int i in _orig.Keys)
                if (i < 0 || i >= count || i >= _preDrag.Count) return true;
            return false;
        }

        private OpenClip[] _dragClips = Array.Empty<OpenClip>();
        private double _dragOrigin;
        internal bool HasValueDrag => _drag is Mode.Velocity or Mode.Stretch;

        internal Dictionary<int, MidiNote>? NotePreviewBeforeReload(bool recordingRefresh)
        {
            if (!HasValueDrag) return null;
            if (recordingRefresh && _dragOrigin == _o._set.Origin)
                return _orig.Keys.ToDictionary(index => index, index => _o._notes[index]);
            DiscardNotePreview();
            return null;
        }

        internal void RestoreNotePreview(Dictionary<int, MidiNote> preview)
        {
            // A take can insert notes before the selection or renumber owner slots. Match each
            // original once, so the preview and the next pointer move target the same notes.
            var targets = new Dictionary<(int Owner, MidiNote Note), Queue<int>>();
            foreach (int oldIndex in preview.Keys.OrderBy(index => index))
            {
                var clip = _dragClips[_preDragOwners[oldIndex]];
                int owner = _o._set.IndexOf(clip.TrackId, clip.ClipIndex);
                if (!_o._set.IsEditable(owner) || _o._set.Clips[owner].StartBeat != clip.StartBeat ||
                    (_drag == Mode.Stretch && _o._set.Clips[owner].LengthBeats < clip.LengthBeats))
                {
                    DiscardNotePreview();
                    return;
                }
                var key = (owner, _preDrag[oldIndex]);
                if (!targets.TryGetValue(key, out var indices)) targets[key] = indices = new();
                indices.Enqueue(oldIndex);
            }
            var remapped = new Dictionary<int, int>();
            for (int i = 0; i < _o._notes.Count && remapped.Count < preview.Count; i++)
            {
                if (targets.TryGetValue((_o._owner[i], _o._notes[i]), out var indices) &&
                    indices.TryDequeue(out int oldIndex)) remapped.Add(oldIndex, i);
            }
            if (remapped.Count != preview.Count)
            {
                DiscardNotePreview();
                return;
            }

            _preDrag.Clear(); _preDrag.AddRange(_o._notes);
            _preDragOwners.Clear(); _preDragOwners.AddRange(_o._owner);
            _dragClips = _o._set.Clips.ToArray();
            _orig.Clear();
            _primary = remapped[_primary];
            foreach (var (oldIndex, index) in remapped)
            {
                var note = _preDrag[index];
                _orig[index] = (note.StartBeat, note.Pitch, note.LengthBeats, _preDragOwners[index]);
                _o._selection.Add(index);
                _o._notes[index] = preview[oldIndex];
            }
        }

        private void DiscardNotePreview()
        {
            _dragMoved = false;
            _o.StopAudition();
            EndDrag();
        }

        private void CancelDuplicate()
        {
            if (_duplicateStarted)
            {
                _o.ReplaceAll(_preDrag, _preDragOwners);
                _o._selection.Clear();
                _o._selection.UnionWith(_selBase);
            }
            _dragMoved = false;
            _o.StopAudition();
            EndDrag();
        }

        private void CancelNotePreview()
        {
            _o.ReplaceAll(_preDrag, _preDragOwners);
            if (_liveStarted && _o.HasLivePath) _o.PushLive(_preDrag, _preDragOwners);
            _dragMoved = false;
            _o.StopAudition();
            EndDrag();
        }

        // Playback follows the preview. On release, restore the original engine state before committing.
        private void PushLive()
        {
            if (_drag == Mode.Duplicate || _o.AutoExpand || !_o.HasLivePath) return;   // commit on release
            _liveStarted = true;
            _o.PushLive(_o._notes, _o._owner);
        }

        private void RecomputeMarquee()
        {
            if (_lasso) { RecomputeLasso(); return; }
            var r = RectOf(_marqueeA, _marqueeB);
            _o._selection.Clear();
            if (_marqueeAdd) _o._selection.UnionWith(_selBase);
            for (int i = 0; i < _o._notes.Count; i++)
            {
                var n = _o._notes[i];
                double x = BeatToX(n.StartBeat), y = PitchToY(n.Pitch), nw = Math.Max(3, n.LengthBeats * Ppb);
                if (!_o.IsLocked(i) && !_o.IsHiddenGhost(i) && r.Intersects(new Rect(x, y, nw, RowH))) _o._selection.Add(i);
            }
        }

        internal bool IsEditingNotes => _drag != Mode.None;

        private bool IsVelocityZone(int hit, Point p)
            => hit >= 0 && RowH >= 10 && _o._notes[hit].LengthBeats * Ppb >= 12
                && p.Y - PitchToY(_o._notes[hit].Pitch) < RowH / 3;

        private void UpdateHover(Point p)
        {
            if (ToolHover(p)) return;
            int hit = HitTest(p, out int edge);
            // 0 arrow, 1 resize edge (also the draggable playhead line), 2 move body
            int kind = hit < 0 ? (_o.OnPlayheadLine(p.X, PlayheadGrabPx) ? 1 : 0) : edge != 0 ? 1 : IsVelocityZone(hit, p) ? 3 : 2;
            if (kind != _cursorKind) { _cursorKind = kind; Cursor = kind == 1 ? ResizeCursor : kind == 2 ? MoveCursor : kind == 3 ? VelocityCursor : ArrowCursor; }
            int hn = kind == 1 ? hit : -1;   // the bright trim-edge affordance shows only on the edge
            bool left = edge < 0;
            if (hn != _hoverNote || left != _hoverLeft) { _hoverNote = hn; _hoverLeft = left; _o.Invalidate(); }
            // FR-014: say why a note carries the warning notch.
            object? tip = hit >= 0 && _o.HasMissingArticulation(hit) ? MissingArticulationTip : null;
            if (!Equals(ToolTip.GetTip(this), tip)) ToolTip.SetTip(this, tip);
        }
        private static readonly string MissingArticulationTip = Loc.T("articulations.menu.missing_tip");

        // Whatever ends the press (release, a window losing the pointer) ends its note.
        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            _o.StopAudition();
            // A placement drag must not survive the capture: the button is up, and the next
            // hover would otherwise keep moving the note.
            CancelActiveDrag();
            base.OnPointerCaptureLost(e);
        }

        private bool CancelActiveDrag()
        {
            switch (_drag)
            {
                case Mode.None: return false;
                case Mode.InlineBend: EndInlineBend(false); break;
                case Mode.Erase: EndErase(commit: false); break;
                case Mode.Stroke: EndStroke(commit: false); break;
                case Mode.MuteSweep: EndMute(commit: false); break;
                case Mode.Pan: EndPan(); break;
                case Mode.Duplicate: CancelDuplicate(); break;
                case Mode.Move:
                case Mode.Resize:
                case Mode.ResizeLeft:
                case Mode.Place:
                case Mode.Stretch:
                case Mode.Velocity: CancelNotePreview(); break;
                default: EndDrag(); break;
            }
            return true;
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            if (_cursorKind != 0) { _cursorKind = 0; Cursor = ArrowCursor; }
            if (_hoverNote != -1) { _hoverNote = -1; _o.Invalidate(); }
            base.OnPointerExited(e);
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            if (_drag == Mode.Pan)
            {
                if (e.InitialPressMouseButton == MouseButton.Middle)
                {
                    EndPan();
                    e.Pointer.Capture(null);
                    e.Handled = true;
                }
                return;
            }
            _o.StopAudition();
            if (_drag == Mode.None) { e.Pointer.Capture(null); return; }
            if (_drag == Mode.InlineBend) { EndInlineBend(true); e.Pointer.Capture(null); return; }
            if (_drag == Mode.Erase) { EndErase(commit: true); e.Pointer.Capture(null); return; }
            if (_drag == Mode.Stroke) { EndStroke(commit: true); e.Pointer.Capture(null); return; }
            if (_drag == Mode.MuteSweep) { EndMute(commit: true); e.Pointer.Capture(null); return; }
            if (DropStaleNoteDrag()) { e.Pointer.Capture(null); return; }
            // The setting is the Select tool's: Draw adds with one click, on the playhead line too.
            bool canDraw = (SingleClickAddsNote || _pressTool != EditTool.Select) && (_drag == Mode.Marquee && !_marqueeAdd || _drag == Mode.PlayheadPending)
                && !_emptyClickMoved && !BeyondClickSlop(e.GetPosition(this));
            bool offGrid = (e.KeyModifiers & KeyModifiers.Alt) != 0;
            EndDrag();
            e.Pointer.Capture(null);
            if (canDraw) DrawNote(_emptyPress, offGrid, e.Pointer.Type);
        }

        private void EndPan()
        {
            _drag = Mode.None;
            _cursorKind = 0;
            Cursor = ArrowCursor;
        }

        private bool BeyondClickSlop(Point p)
            => Math.Abs(p.X - _emptyPress.X) >= ClickSlop || Math.Abs(p.Y - _emptyPress.Y) >= ClickSlop;

        private DispatcherTimer? _pendingDraw;
        internal bool HasPendingDraw => _pendingDraw is not null;

        internal bool ClearPendingDraw()
        {
            if (_pendingDraw is null) return false;
            _pendingDraw.Stop();
            _pendingDraw = null;
            return true;
        }

        internal void FlushPendingDraw()
        {
            if (HasPendingDraw) _o.CommitNotes();
        }

        private void DrawNote(Point p, bool offGrid, PointerType pointerType)
        {
            if (!new Rect(Bounds.Size).Contains(p)) return;
            double raw = XToBeat(p.X);
            double start = _o.TimelineStartBeat;
            if (raw < start - 1e-9) return;
            double at = Math.Max(start, offGrid ? raw : _o.SnapBeat(raw));
            int slot = _o.DrawTarget(at);
            if (slot < 0) return;
            if (slot != _o._set.Active) _o.SetActiveClip(slot);
            var note = new MidiNote(YToPitch(p.Y), at, _o.NewNoteLen(at, slot), s_lastVel);
            _o.AddNote(note, slot);
            _o._selection.Clear();
            _o._selection.Add(_o._notes.Count - 1);
            _o._placementPending = true;
            _createdOnFirstClick = true;
            if (_o.AutoExpand)
            {
                // Keep the first click as a preview while it can become a placement drag.
                var delay = Avalonia.Application.Current?.PlatformSettings?.GetDoubleTapTime(pointerType)
                    ?? TimeSpan.FromMilliseconds(500);
                _pendingDraw = new DispatcherTimer { Interval = delay };
                _pendingDraw.Tick += (_, _) => FlushPendingDraw();
                _pendingDraw.Start();
            }
            else _o.CommitNotes();
            _o.Invalidate(); _o.Changed?.Invoke();
        }

        // Release and capture-loss share this: a placement gesture must finish (and stop
        // auto-scroll) the moment the pointer is no longer ours.
        private void EndDrag()
        {
            StopAutoScroll();
            _autoMinViewY = _autoMaxViewY = double.NaN;
            if (_drag == Mode.None) return;
            var was = _drag;
            _drag = Mode.None;
            Avalonia.Threading.Dispatcher.UIThread.Post(_o.ApplyDeferredFold);   // after the edit lands
            if (was is Mode.PlayheadPending or Mode.Scrub)
            {
                // Clear the old selection before a click on the playhead draws a note.
                if (was == Mode.PlayheadPending && _o._selection.Count > 0) { _o._selection.Clear(); _o.Invalidate(); _o.Changed?.Invoke(); }
                return;
            }
            if (_dragMoved && was is Mode.Resize or Mode.ResizeLeft or Mode.Stretch or Mode.Duplicate)
                _o.RetimePitches(_o._notes, _orig.Select(pair => (pair.Key, pair.Value.len)), was == Mode.Duplicate);
            _orig.Clear();
            if (was is Mode.Resize or Mode.ResizeLeft or Mode.Place && _dragMoved) _o.Remember(_primary);
            if (was != Mode.Marquee && _dragMoved)
            {
                if (was != Mode.Velocity) _o._placementPending = true;   // overwrites once the selection is let go
                if (_o.HasLivePath && _liveStarted)
                {
                    if (was == Mode.Place && !_drawPlaced) _o.PushLive(_o._notes, _o._owner);   // a Draw drag: one step below
                    else
                    {
                        _o.PushLive(_preDrag, _preDragOwners);
                        _o.CommitNotes();
                    }
                }
                else _o.CommitNotes();
            }
            if (was == Mode.Place && _drawPlaced && !_dragMoved) _o.CommitNotes();   // a Draw click: one step
            if (was == Mode.Place) { FlushPendingDraw(); _drawPlaced = false; _chordTones.Clear(); }
            _liveStarted = false;
            _cursorKind = 0; Cursor = ArrowCursor;   // re-evaluated on the next hover
            _o.Invalidate();
            _o.Changed?.Invoke();
        }

        // ⌘⌥/Ctrl+Alt+wheel zooms rows around the pitch under the cursor; ⌘/Ctrl+wheel zooms
        // time toward the cursor; Shift+wheel changes velocity over a note and scrolls
        // horizontally elsewhere; plain wheel is left to the body ScrollViewer for vertical
        // key navigation.
        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            var mods = e.KeyModifiers;
            if (IsRowZoomWheel(mods))
            {
                _o.ZoomRowsAt(WheelInput.ZoomFactor(e.Delta.Y, 1.2), e.GetPosition(_o._bodyScroll).Y);
                e.Handled = true;
            }
            else if ((mods & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
            {
                _o.ZoomAt(WheelInput.ZoomFactor(e.Delta.Y, 1.2), XToBeat(e.GetPosition(this).X));
                e.Handled = true;
            }
            else if ((mods & KeyModifiers.Shift) != 0)
            {
                // Over a note, Shift+wheel steps its velocity (specs/063); elsewhere it scrolls.
                double d = Math.Abs(e.Delta.Y) >= Math.Abs(e.Delta.X) ? e.Delta.Y : e.Delta.X;
                if (!_o.WheelVelocity(HitTest(e.GetPosition(this), out _), WheelInput.Notches(d)))
                    _o.ScrollByBeats(-WheelInput.Pixels(e.Delta.Y) / _o.PixelsPerBeat);
                e.Handled = true;
            }
            else if (Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y))
            {
                // Horizontal trackpad swipe → scroll the grid; plain vertical is left to the
                // body ScrollViewer for key navigation.
                _o.ScrollByBeats(-WheelInput.Pixels(e.Delta.X) / _o.PixelsPerBeat);
                e.Handled = true;
            }
        }

        // --- vertical auto-scroll: keep dragging notes past the viewport edges ---
        private void EvaluateAutoScroll(Point gridP)
        {
            var sv = _o._bodyScroll;
            double top = sv.Offset.Y, vh = sv.Viewport.Height;
            if (vh <= 0) { StopAutoScroll(); return; }
            double yInView = gridP.Y - top;
            const double margin = 28, speed = 14, intent = 6;
            // Scroll only toward an edge the pointer has moved to: a drag that merely starts
            // near the top or bottom row (a selection there) must not pull the view (#445).
            // Measured in the view, from the point farthest from that edge so far — not from
            // the press's grid row, which a scroll moves away: after scrolling down, a move
            // back up to the top edge must scroll up again.
            if (double.IsNaN(_autoMinViewY)) _autoMinViewY = _autoMaxViewY = yInView;
            _autoMinViewY = Math.Min(_autoMinViewY, yInView);
            _autoMaxViewY = Math.Max(_autoMaxViewY, yInView);
            double vel = 0;
            if (yInView < margin && yInView < _autoMaxViewY - intent) vel = -speed * (1 - Math.Clamp(yInView, 0, margin) / margin);
            else if (yInView > vh - margin && yInView > _autoMinViewY + intent) vel = speed * (1 - Math.Clamp(vh - yInView, 0, margin) / margin);
            _autoVelY = vel;
            if (Math.Abs(vel) < 0.01) StopAutoScroll(); else StartAutoScroll();
        }

        private void StartAutoScroll()
        {
            if (_autoScroll != null) return;
            _autoScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _autoScroll.Tick += (_, _) =>
            {
                var sv = _o._bodyScroll;
                double maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                double newY = Math.Clamp(sv.Offset.Y + _autoVelY, 0, maxY);
                double dy = newY - sv.Offset.Y;
                if (Math.Abs(dy) < 0.01) { StopAutoScroll(); return; }
                sv.Offset = new Vector(sv.Offset.X, newY);
                _lastGrid = new Point(_lastGrid.X, _lastGrid.Y + dy);   // same screen point, new grid-y
                // The tool gestures carry on along the scroll too.
                if (_drag == Mode.Erase) { EraseMove(_lastGrid); return; }
                if (_drag == Mode.Stroke) { StrokeMove(_lastGrid); return; }
                if (_drag == Mode.MuteSweep) { MuteMove(_lastGrid); return; }
                DragUpdate(_lastGrid);
                EvaluateAutoScroll(_lastGrid);
            };
            _autoScroll.Start();
        }

        private void StopAutoScroll() { _autoScroll?.Stop(); _autoScroll = null; _autoVelY = 0; }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Keys.Capturing) return;
            if (_drag != Mode.None)
            {
                if (Keys.Owns(e, "edit.cancel")) CancelActiveDrag();
                e.Handled = true;
                return;
            }
            // Every key is a binding (specs/096): the piano roll's own (roll.*) and the shared
            // editing actions (edit.*), which mean "the notes" while this grid has focus.
            if (Keys.Owns(e, "edit.delete")) { if (_o.DeleteSelection()) e.Handled = true; return; }
            // Fit to notes. Handled here, the window's computer-keyboard note map never sees it,
            // so no note sounds.
            if (Keys.Owns(e, "roll.splitNotes")) { if (_drag == Mode.None) _o.SplitSelectionAtPlayhead(); e.Handled = true; return; }
            if (Keys.Owns(e, "roll.joinNotes")) { if (_drag == Mode.None) _o.JoinNotes(); e.Handled = true; return; }
            if (Keys.Owns(e, "roll.quantize")) { if (_drag == Mode.None) _o.QuantizeSelection(); e.Handled = true; return; }
            if (Keys.Owns(e, "roll.fitNotes")) { _o.FitToNotes(); e.Handled = true; return; }
            if (Keys.Owns(e, "roll.fold")) { _o.SetFold(!_o.Folded, user: true); e.Handled = true; return; }   // Fold (specs/045)
            if (Keys.Owns(e, "edit.cancel") && _o._selection.Count > 0)
            {
                _o.SettlePlacement();
                _o._selection.Clear(); _o.Invalidate(); _o.Changed?.Invoke(); e.Handled = true; return;
            }
            // Nudge the selection: in time by the grid, in pitch by a semitone or an octave (the
            // move auto-scrolls to keep pitch-shifted notes in view); shorten / lengthen by the
            // grid; velocity by 10 or by 1.
            // Asked first, so a move key with nothing selected is still the piano roll's and
            // never reaches the whole-clip command on the same key (roll.octaveUp).
            if (Keys.OwnedBy(e, NoteMoves) is { } move)
            {
                if (_o._selection.Count == 0) return;
                bool done = move switch
                {
                    "roll.moveLeft" => _o.MoveSelection(0, -_o.SnapStep),
                    "roll.moveRight" => _o.MoveSelection(0, +_o.SnapStep),
                    "roll.transposeUp" => _o.MoveSelection(1, 0),
                    "roll.transposeDown" => _o.MoveSelection(-1, 0),
                    "roll.octaveUp" => _o.MoveSelection(12, 0),
                    "roll.octaveDown" => _o.MoveSelection(-12, 0),
                    "roll.shorten" => _o.ResizeSelection(-1),
                    "roll.lengthen" => _o.ResizeSelection(+1),
                    "roll.velocityUp" => _o.NudgeVelocity(10),
                    "roll.velocityDown" => _o.NudgeVelocity(-10),
                    "roll.velocityUpFine" => _o.NudgeVelocity(1),
                    _ => _o.NudgeVelocity(-1),
                };
                if (done) e.Handled = true;
                return;
            }
            if (Keys.Owns(e, "edit.selectAll"))
            {
                _o.SettlePlacement();
                _o._selection.Clear();
                for (int i = 0; i < _o._notes.Count; i++) if (!_o.IsLocked(i) && !_o.IsHiddenGhost(i)) _o._selection.Add(i);
                _o.Invalidate(); _o.Changed?.Invoke(); e.Handled = true; return;
            }
            if (Keys.Owns(e, "edit.duplicate"))   // cross-platform fallback (macOS uses the native menu)
            {
                if (_o.DuplicateSelection()) e.Handled = true;
                return;
            }
            // Clipboard (the Edit-menu items carry no gesture, so these reach us here).
            switch (Keys.OwnedBy(e, "edit.copy", "edit.cut", "edit.paste"))
            {
                case "edit.copy": if (_o.CopySelection()) e.Handled = true; return;
                case "edit.cut": if (_o.CutSelection()) e.Handled = true; return;
                case "edit.paste": if (_o.PasteClipboard()) e.Handled = true; return;
            }
            base.OnKeyDown(e);
        }

        private static readonly string[] NoteMoves =
        {
            "roll.moveLeft", "roll.moveRight", "roll.transposeUp", "roll.transposeDown", "roll.octaveUp", "roll.octaveDown",
            "roll.shorten", "roll.lengthen", "roll.velocityUp", "roll.velocityDown", "roll.velocityUpFine", "roll.velocityDownFine",
        };
    }

    private static void DrawVelocityMarker(DrawingContext ctx, IBrush stem, IBrush cap, double x, double velocity, double height)
    {
        double stemHeight = Math.Clamp(velocity, 0, 1) * Math.Max(0, height - 8);
        ctx.FillRectangle(stem, new Rect(x, height - stemHeight, 2, stemHeight));
        ctx.FillRectangle(cap, new Rect(x - 2, height - stemHeight - 2, 6, 3), (float)NotaSkin.MapRadius(1));
    }

    // ---- velocity lane (interactive) -------------------------------------
    private sealed class VelocityLane : Control
    {
        private readonly PianoRollView _o;
        private bool _drag;
        private int _velNote = -1;
        private int _hover = -1;
        public VelocityLane(PianoRollView o) { _o = o; }

        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w <= 0) return;
            _o.EnsurePpb(w);
            ctx.FillRectangle(VelBg, new Rect(0, 0, w, h));
            _o.DrawGridLines(ctx, w, h);
            _o.DrawReferenceNotes(ctx, w, h, outside: false, velocityLane: true);
            // A 2px stem per note with a 6×3 cap — the cap is the drag handle.
            var notes = _o._notes;
            bool multi = _o._set.IsMulti;
            for (int pass = multi ? 0 : 1; pass < 2; pass++)
            {
                using var opacity = pass == 0 ? ctx.PushOpacity(GhostNoteOpacity) : default;
                for (int i = 0; i < notes.Count; i++)
                {
                    bool inactive = multi && _o._owner[i] != _o._set.Active;
                    if (inactive != (pass == 0) || _o.IsHiddenGhost(i)) continue;
                    var n = notes[i];
                    double x = _o.BeatToX(n.StartBeat) + 3;
                    if (x < -4 || x > w + 4) continue;
                    bool sel = _o._selection.Contains(i);
                    bool hov = i == _hover;
                    IBrush b;
                    if (_o.IsGhost(i)) b = GhostStem;
                    else if (sel) b = NoteSel;
                    else
                    {
                        var c = inactive ? _o.SlotColor(_o._owner[i]) : _o.ColorOf(i);
                        if (hov) c = Brighten(c);
                        double a = 0.45 + 0.55 * Math.Clamp(n.Velocity, 0, 1);
                        b = new SolidColorBrush(Color.FromArgb((byte)(255 * a), c.R, c.G, c.B));
                    }
                    DrawVelocityMarker(ctx, b, hov && !sel ? EdgeHighlight : b, x, n.Velocity, h);
                }
            }
            _o.DrawOutsideClip(ctx, w, h);
            _o.DrawReferenceNotes(ctx, w, h, outside: true, velocityLane: true);
        }

        private static Color Brighten(Color c)
            => Color.FromRgb((byte)Math.Min(255, c.R + 48), (byte)Math.Min(255, c.G + 48), (byte)Math.Min(255, c.B + 48));

        private double Usable => Math.Max(1, Bounds.Height - 8);
        private double CapY(int i) => Bounds.Height - Math.Clamp(_o._notes[i].Velocity, 0, 1) * Usable;

        // The stem under the pointer. Notes that start together (a chord, stacked pitches)
        // share one x, so among the stems within reach the one whose cap is nearest the
        // pointer's height wins — each stem stays reachable by grabbing it at its cap.
        private int Nearest(Point p)
        {
            int best = -1; double bx = 14, by = double.MaxValue;
            for (int i = 0; i < _o._notes.Count; i++)
            {
                if (_o.IsLocked(i) || _o.IsHiddenGhost(i)) continue;
                double dx = Math.Abs(_o.BeatToX(_o._notes[i].StartBeat) + 4 - p.X);
                if (dx > 14) continue;
                double dy = Math.Abs(CapY(i) - p.Y);
                // Nearer in x wins outright; stems at (about) the same x go by cap height.
                if (dx < bx - 2 || (Math.Abs(dx - bx) <= 2 && dy < by)) { best = i; bx = dx; by = dy; }
            }
            return best;
        }

        // Grab: the stem under the pointer, and — when it is part of the selection — every
        // selected note with it, each keeping its offset (so a stacked chord moves together).
        private readonly Dictionary<int, float> _grabbed = new();
        private double _grabY;
        // A press within a few pixels of the cap is a grab: the stem moves with the pointer from
        // where it is, it does not jump to the pixel clicked. A click on a note already at the
        // default therefore changes nothing, and the double-click that follows adds no undo step.
        private const double CapGrab = 6;
        private bool _grabCap;

        // A lane gesture is a velocity burst (the wheel's, specs/063): its first real change seeds
        // the undo step with the notes as they were, then streams live; the burst stays open for
        // the idle time after the release, so the second click of a double-click joins the same
        // step. A Session slot has no live path: it holds the change and commits when the burst
        // closes. A click that changes nothing opens nothing, so it adds no undo step.
        private List<MidiNote>? _pre;
        private List<int>? _preOwner;
        private int _burstStem = -1;

        // A reference clip's notes and a tool preview's ghost notes are not on offer to a reset.
        private bool NotOnOffer(int i) => _o.IsLocked(i) || _o.IsGhost(i) || _o.IsHiddenGhost(i);

        private void Snapshot() { _pre = _o._notes.ToList(); _preOwner = _o._owner.ToList(); }

        // Draw's sweep: every stem between the last pointer x and this one takes the height the
        // pointer's path has there.
        private bool _sweep, _lineRamp;
        private Point _sweepFrom, _lineFrom;

        // Line's ramp: every stem between the press and the pointer takes the line's height there
        // (shaped by Line's options); stems the ramp no longer covers go back to where they were.
        private void LineTo(Point p)
        {
            var o = ClipToolPrefs.Line;
            double x0 = Math.Min(_lineFrom.X, p.X), x1 = Math.Max(_lineFrom.X, p.X);
            var (from, to) = _lineFrom.X <= p.X ? (_lineFrom, p) : (p, _lineFrom);
            double span = Math.Max(1e-9, to.X - from.X);
            double step = Math.Max(1e-9, o.Step.Beats(_o._beatsPerBar) * _o.PixelsPerBeat);
            bool changed = false;
            for (int i = 0; i < _o._notes.Count && i < _pre.Count; i++)
            {
                if (NotOnOffer(i)) continue;
                double x = _o.BeatToX(_o._notes[i].StartBeat) + 1;
                float v = _pre[i].Velocity;
                if (x >= x0 - 3 && x <= x1 + 3)
                {
                    double t = Math.Clamp((x - from.X) / span, 0, 1);
                    if (o.Shape == LineShape.Steps) t = Math.Floor(t * span / step) * step / span;
                    double y = o.Shape == LineShape.Curve
                        ? AutomationCurve.Lerp(from.Y, to.Y, t, LineStroke.CurveAmount)
                        : from.Y + t * (to.Y - from.Y);
                    v = (float)Math.Clamp((Bounds.Height - y) / Usable, 0.02, 1.0);
                }
                var n = _o._notes[i];
                if (n.Velocity == v) continue;
                if (!changed) OpenBurst();
                changed = true;
                n = n with { Velocity = v };
                _o._notes[i] = n;
                _velNote = i;
            }
            if (changed) StreamLive();
        }

        private void SweepTo(Point p)
        {
            double x0 = Math.Min(_sweepFrom.X, p.X) - 3, x1 = Math.Max(_sweepFrom.X, p.X) + 3;
            bool changed = false;
            for (int i = 0; i < _o._notes.Count; i++)
            {
                if (NotOnOffer(i)) continue;
                double x = _o.BeatToX(_o._notes[i].StartBeat) + 1;
                if (x < x0 || x > x1) continue;
                double t = Math.Abs(p.X - _sweepFrom.X) < 1e-9 ? 1 : Math.Clamp((x - _sweepFrom.X) / (p.X - _sweepFrom.X), 0, 1);
                double y = _sweepFrom.Y + t * (p.Y - _sweepFrom.Y);
                float v = (float)Math.Clamp((Bounds.Height - y) / Usable, 0.02, 1.0);
                var n = _o._notes[i];
                if (n.Velocity == v) continue;
                if (!changed) OpenBurst();
                changed = true;
                n = n with { Velocity = v };
                _o._notes[i] = n;
                _velNote = i;
            }
            _sweepFrom = p;
            if (changed) StreamLive();
        }

        // hold: the click on a note at the default opens the burst without seeding it. The
        // double-click's reset may put the note right back, and a seeded step would stay behind
        // empty; the held change commits when the burst closes, if any of it is left. A drag
        // seeds the step there and then, and streams live from then on.
        private void OpenBurst(bool hold = false)
        {
            if (_o._velWheelBurst)
            {
                if (_o._velBurstHeld && !hold)
                {
                    _o._velBurstHeld = false;
                    _o._velBurstHeldNotes = null;
                    _o._velBurstHeldOwners = null;
                    _o.CommitNotes(_pre ?? _o._notes.ToList(), _preOwner ?? _o._owner.ToList(), seed: true);
                }
                return;
            }
            _o._velWheelBurst = true;
            _o._velBurstPre = (_pre ?? _o._notes).ToArray();
            if (!_o.HasLivePath) return;
            if (hold) _o._velBurstHeld = true;
            else _o.CommitNotes(_pre ?? _o._notes.ToList(), _preOwner ?? _o._owner.ToList(), seed: true);
        }

        private void StreamLive()
        {
            if (_o._velBurstHeld) _o.KeepHeldBurst();
            else if (_o.HasLivePath && _o._velWheelBurst) _o.PushLive(_o._notes, _o._owner);
        }

        private bool _pressHold;

        // The stem a press landed on, with the selection it makes: a stem outside the selection
        // becomes the selection (a pending placement lets go first, which can shift indices, so
        // the stem is found again); ⇧ adds it. -1 when nothing is within reach.
        private int Pick(Point p, bool shift)
        {
            int hit = Nearest(p);
            if (hit < 0) return -1;
            if ((shift || !_o._selection.Contains(hit)) && _o.SettlePlacement())
            {
                hit = Nearest(p);
                if (hit < 0) return -1;
            }
            if (shift) _o._selection.Add(hit);
            else if (!_o._selection.Contains(hit)) { _o._selection.Clear(); _o._selection.Add(hit); }
            return hit;
        }

        /// <summary>Puts the note under <paramref name="hit"/> — or the whole selection, when it
        /// is in it — back to the default velocity (specs/069). False when every target is
        /// already there: nothing changes, no undo step.</summary>
        private bool ResetVelocity(int hit)
        {
            var vels = new List<float>(_o._notes.Count);
            foreach (var n in _o._notes) vels.Add(n.Velocity);
            var targets = VelocityReset.Targets(_o._selection, hit, vels, NotOnOffer);
            if (targets.Count == 0) return false;
            OpenBurst(hold: _o._velBurstHeld);   // a held burst stays held: it may end where it began
            foreach (int i in targets)
            {
                var n = _o._notes[i];
                n = n with { Velocity = VelocityReset.Default };
                _o._notes[i] = n;
            }
            _o._velWheelNote = hit;
            StreamLive();
            _o.Remember(hit);
            _o.Invalidate(); _o.Changed?.Invoke();
            _o.RestartVelocityBurstTimer();
            return true;
        }

        /// <summary>Whether a reset on this stem would change anything (the menu item's state).</summary>
        private bool CanReset(int hit)
        {
            var vels = new List<float>(_o._notes.Count);
            foreach (var n in _o._notes) vels.Add(n.Velocity);
            return VelocityReset.Targets(_o._selection, hit, vels, NotOnOffer).Count > 0;
        }

        private void ShowResetMenu(int hit)
        {
            var flyout = new MenuFlyout();
            flyout.Items.Add(MenuKit.Item(Loc.T("piano_roll.reset_velocity"), click: () =>
            {
                _o.EndVelocityWheel();   // its own step, apart from anything just before it
                Snapshot();
                ResetVelocity(hit);
                _o.EndVelocityWheel();
            }, enabled: CanReset(hit)));
            flyout.ShowAt(this, showAtPointer: true);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            var props = e.GetCurrentPoint(this).Properties;
            bool left = props.IsLeftButtonPressed, right = props.IsRightButtonPressed;
            if (!left && !right) return;
            var p = e.GetPosition(this);
            bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            // Split and Mute act on notes only: nothing happens in the lane, as in the other lanes.
            if (left && ActiveTool is EditTool.Split or EditTool.Mute) { e.Handled = true; return; }
            // Draw (specs/125, FR-017): a drag sets each stem it passes to the height under the pointer.
            // Paint sets them the same way, one value per stem; Line ramps from the press to the pointer.
            if (left && ActiveTool is EditTool.Draw or EditTool.Paint or EditTool.Line)
            {
                ClipToolKeys.GestureStarted();
                _o.EndVelocityWheel();
                if (_o.SettlePlacement()) _o.Invalidate();
                Snapshot();
                _sweep = true; _drag = true; _velNote = -1;
                _sweepFrom = _lineFrom = p;
                _lineRamp = ActiveTool == EditTool.Line;
                if (_lineRamp) LineTo(p); else SweepTo(p);
                e.Pointer.Capture(this);
                _o.Invalidate(); _o.Changed?.Invoke();
                e.Handled = true;
                return;
            }

            // The second press of a double-click on the stem whose burst is still open continues
            // that burst; any other press starts a new edit, so the open burst closes first.
            int near = Nearest(p);
            bool again = left && e.ClickCount >= 2 && near >= 0 && near == _burstStem
                         && _o._velWheelBurst && _o._velWheelNote == near;
            if (!again) _o.EndVelocityWheel();
            if (near < 0) return;

            int hit = Pick(p, left && shift);
            if (hit < 0) return;
            if (!again) Snapshot();

            if (right)
            {
                _o.Invalidate(); _o.Changed?.Invoke();
                ShowResetMenu(hit);
                e.Handled = true;
                return;
            }

            _burstStem = hit;
            if (e.ClickCount >= 2)
            {
                // A double-click puts the note — or the selection — back to the default. The first
                // click already set the height it landed on; this overrides it in the same step.
                _drag = false; _grabbed.Clear();
                ResetVelocity(hit);
                _o.Invalidate(); _o.Changed?.Invoke();
                e.Handled = true;
                return;
            }

            _grabbed.Clear();
            foreach (int i in _o._selection)
                if (i >= 0 && i < _o._notes.Count) _grabbed[i] = _o._notes[i].Velocity;
            _velNote = hit; _drag = true;
            _grabCap = Math.Abs(CapY(hit) - p.Y) <= CapGrab;
            _grabY = p.Y;
            // A click on one stem away from its cap sets it where you clicked; a group, or a grab on
            // the cap, moves by the drag distance.
            if (_grabbed.Count == 1 && !_grabCap)
            {
                _pressHold = VelocityReset.IsDefault(_o._notes[hit].Velocity);
                Apply(p.Y);
                _pressHold = false;
            }
            e.Pointer.Capture(this);
            _o.Invalidate(); _o.Changed?.Invoke();
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            var p = e.GetPosition(this);
            if (_drag && _sweep) { if (_lineRamp) LineTo(p); else SweepTo(p); _o.Invalidate(); _o.Changed?.Invoke(); return; }
            if (_drag) { Apply(p.Y); _o.Invalidate(); _o.Changed?.Invoke(); return; }
            int hv = Nearest(p);           // hover highlight (no drag)
            if (hv != _hover) { _hover = hv; InvalidateVisual(); }
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            if (_hover != -1) { _hover = -1; InvalidateVisual(); }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            if (!_drag) return;
            _drag = false; _sweep = false; _grabbed.Clear(); e.Pointer.Capture(null);
            if (_velNote >= 0) _o.Remember(_velNote);
            // The burst (when the gesture changed anything) stays open for the double-click's
            // second click; the idle timer, an undo or the next edit closes it.
            if (_o._velWheelBurst) { _o._velWheelNote = _velNote; _o.RestartVelocityBurstTimer(); }
            _o.Changed?.Invoke();
        }

        private void Apply(double y)
        {
            if (_grabbed.Count == 1 && !_grabCap)
            {
                if (_velNote < 0 || _velNote >= _o._notes.Count) return;
                var n = _o._notes[_velNote];
                float v = (float)Math.Clamp((Bounds.Height - y) / Usable, 0.02, 1.0);
                if (v == n.Velocity) return;
                OpenBurst(hold: _pressHold);
                n = n with { Velocity = v };
                _o._notes[_velNote] = n;
                StreamLive();
                return;
            }
            float d = (float)((_grabY - y) / Usable);
            bool changed = false;
            foreach (var (i, v0) in _grabbed)
            {
                if (i < 0 || i >= _o._notes.Count) continue;
                if (Math.Clamp(v0 + d, 0.02f, 1f) != _o._notes[i].Velocity) { changed = true; break; }
            }
            if (!changed) return;
            OpenBurst();
            foreach (var (i, v0) in _grabbed)
            {
                if (i < 0 || i >= _o._notes.Count) continue;
                var n = _o._notes[i];
                n = n with { Velocity = Math.Clamp(v0 + d, 0.02f, 1f) };
                _o._notes[i] = n;
            }
            StreamLive();
        }
    }
}
