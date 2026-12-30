// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Arp window (mockup 1a / 1b) — one custom-drawn well with two faces:
//   • Pattern: rows = the chord over every octave (root rows striped, note names in a left
//     gutter), one cell per step = the note that step plays. Cell width = Gate × Length,
//     odd steps pushed right by Swing, a ratchet splits the cell, a muted step is an empty
//     outline. Steps rest in neutral ink, the ones already played this pass a darker grey, the
//     sounding one accent; a muted step is ink 4.
//   • Groove: the selected lane's per-step bars (Velocity / Length / Chance / Ratchet as
//     stacked quarters / Transpose bipolar from the centre); drag across the well to draw
//     (⌥ draws a ramp); the step-number strip under it mutes a step.
// An accent head band marks the sounding step; it moves with the engine's telemetry.
// ArpPattern mirrors Arpeggiator.h so the picture is exactly what will play.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.App;

/// <summary>A C# mirror of the Nota Arp note order (Arpeggiator.h buildSequence / emitStep).</summary>
internal static class ArpPattern
{
    public const int OrdUp = 0, OrdDown = 1, OrdUpDown = 2, OrdConverge = 3, OrdAsPlayed = 4, OrdChord = 5, OrdRandom = 6, OrdDownUp = 7, OrdDiverge = 8;
    public const int OctUp = 0, OctDown = 1, OctUpDown = 2, OctRandom = 3;
    public const int LoopFwd = 0, LoopBack = 1, LoopPing = 2, LoopRandom = 3;

    /// <summary>The walked note order: the chord expanded over the octaves, then ordered.</summary>
    public static List<int> Sequence(IReadOnlyList<int> held, int order, int octaves, int octMode)
    {
        var res = new List<int>();
        if (held.Count == 0) return res;
        var baseNotes = order == OrdAsPlayed ? held.ToList() : held.OrderBy(p => p).ToList();
        octaves = Math.Clamp(octaves, 1, 8);
        var oo = new List<int>();
        switch (octMode)
        {
            case OctDown: for (int o = octaves - 1; o >= 0; o--) oo.Add(o); break;
            case OctUpDown: for (int o = 0; o < octaves; o++) oo.Add(o); for (int o = octaves - 2; o >= 1; o--) oo.Add(o); break;
            case OctRandom: oo.Add(0); break;
            default: for (int o = 0; o < octaves; o++) oo.Add(o); break;
        }
        var a = new List<int>();
        foreach (int o in oo) foreach (int p in baseNotes) a.Add(p + 12 * o);
        int n = a.Count;
        switch (order)
        {
            case OrdDown: for (int i = n - 1; i >= 0; i--) res.Add(a[i]); break;
            case OrdUpDown: res.AddRange(a); for (int i = n - 2; i >= 1; i--) res.Add(a[i]); break;
            case OrdDownUp: for (int i = n - 1; i >= 0; i--) res.Add(a[i]); for (int i = 1; i <= n - 2; i++) res.Add(a[i]); break;
            case OrdConverge: case OrdDiverge:
            {
                var c = new List<int>(); int lo = 0, hi = n - 1;
                while (lo <= hi) { c.Add(a[lo]); if (lo != hi) c.Add(a[hi]); lo++; hi--; }
                if (order == OrdDiverge) c.Reverse();
                res.AddRange(c); break;
            }
            default: res.AddRange(a); break;
        }
        return res.Take(256).ToList();
    }

    /// <summary>The pitches pattern step <paramref name="kp"/> plays (all of them for Chord).</summary>
    public static IEnumerable<int> NotesAt(List<int> seq, int order, long kp, int octaves, int octMode)
    {
        if (seq.Count == 0) yield break;
        int oc = octMode == OctRandom ? 12 * (int)(Rnd01(kp, 5) * Math.Clamp(octaves, 1, 8)) : 0;
        if (order == OrdChord) { foreach (int p in seq) yield return p + oc; yield break; }
        long idx = order == OrdRandom ? (long)(Rnd01(kp, 7) * seq.Count) : kp % seq.Count;
        idx = ((idx % seq.Count) + seq.Count) % seq.Count;
        yield return seq[(int)idx] + oc;
    }

    private static uint Hash32(uint x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; return x; }
    public static double Rnd01(long stepAbs, int salt)
        => (Hash32(unchecked((uint)(stepAbs * 2654435761u) + (uint)salt * 40503u)) & 0xffffff) / (double)0x1000000;
}

internal sealed class ArpGrid : Control
{
    // Param layout (mirrors Arpeggiator.h): 13 globals, 7 lanes × 16 steps, then VelAmt / View.
    internal const int GRate = 0, GSync = 1, GFreeRate = 2, GGate = 3, GOctaves = 4, GOctaveMode = 5,
                       GOrder = 6, GSwing = 7, GHold = 8, GRetrig = 9, GTranspose = 10, GLoop = 11, GLoopMode = 12;
    internal const int LVel = 13, LLen = 29, LChance = 45, LRatchet = 61, LTransp = 77, LOn = 93, LCC = 109;
    internal const int PVelAmt = 125, PView = 126;
    internal const int Steps = 16;

    /// <summary>A Groove lane: its first param, the engine range, and the range the editor draws.</summary>
    internal sealed record Lane(string Label, int Base, double Min, double Max, Func<double, double> ToDisp, Func<double, double> FromDisp, Func<double, string> Fmt, bool Bipolar = false);

    internal static readonly Lane[] Lanes =
    {
        new("Velocity", LVel, 1, 127, v => Math.Round(v * 127), d => d / 127.0, d => $"{d:0}"),
        new("Length", LLen, 5, 100, v => Math.Round(v * 100), d => d / 100.0, d => $"{d:0} %"),
        new("Chance", LChance, 0, 100, v => Math.Round(v * 100), d => d / 100.0, d => $"{d:0} %"),
        new("Ratchet", LRatchet, 1, 4, v => Math.Round(v), d => d, d => $"×{d:0}"),
        new("Transpose", LTransp, -12, 12, v => Math.Round(v), d => d, d => d == 0 ? "0\u2009st" : $"{(d > 0 ? "+" : "−")}{Math.Abs(d):0} st", Bipolar: true),
    };

    private static readonly IBrush Stripe = NotaPalette.Panel;
    private static readonly IBrush ColMinor = NotaPalette.GridSubBeat;
    private static readonly IBrush ColMajor = NotaPalette.GraphBorder;
    private static readonly IBrush Head = NotaPalette.Wash(NotaPalette.Accent, 0x14);
    private static readonly IBrush Zero = NotaPalette.BorderDefault;
    private static Typeface NumFace => NotaFonts.Measure;   // values role (spec 091): read live
    private const double GutterW = 24, NumsH = 14;

    private readonly Track _track; private readonly int _t, _mi;
    private readonly Mixer? _mixer;
    private readonly EditHistory? _history;
    private readonly float[] _scope = new float[40];
    private bool _groove;
    private int _lane;
    private readonly ValueGrab _grab;
    private readonly DrawnFrom<int> _drawn;
    private readonly Dictionary<int, float> _found = [];   // the steps the drag moved, as it found them
    private readonly float[] _laneWas = new float[Steps];   // every step of the lane, as the press found it
    private readonly List<int> _touches = [];   // an undo gesture for each step the drag moved
    private int _dragStep = -1, _dragBase, _dragGesture; private double _dragDisp;
    private int _pos = -1; private long _k = -1; private int _heldLive;
    private List<int> _chord = new();

    /// <summary>Mini (S) face: no key gutter and no step-number strip; the lowest note sits in the well.</summary>
    public bool Mini { get; init; }
    /// <summary>Last Groove edit (step, display value) for the header readout; cleared on lane/tab change.</summary>
    public (int Step, double Value)? LastEdit { get; private set; }
    public event Action? Edited;

    public ArpGrid(Track track, int mi, Mixer? mixer = null, EditHistory? history = null) { _track = track; _t = track.Id; _mi = mi; _mixer = mixer; _history = history; MinHeight = 60; ClipToBounds = true; _drawn = new(i => _track.Devices.GetMidiEffectParameter(_mi, i)); _grab = new ValueGrab(this, Ended); Poll(); }

    private static readonly Cursor GrooveCursor = new(StandardCursorType.Cross);
    public bool Groove { get => _groove; set { if (_groove == value) return; _groove = value; LastEdit = null; Cursor = value ? GrooveCursor : Cursor.Default; InvalidateVisual(); } }
    public int LaneIndex { get => _lane; set { value = Math.Clamp(value, 0, Lanes.Length - 1); if (_lane == value) return; _lane = value; LastEdit = null; InvalidateVisual(); } }

    /// <summary>Loop position of the sounding step (-1 = idle).</summary>
    public int Position => _pos;
    /// <summary>The chord the Pattern shows (held, or the last one played; empty = none yet).</summary>
    public IReadOnlyList<int> Chord => _chord;
    /// <summary>True while notes are held (or latched by Hold) and the arp runs.</summary>
    public bool Running => _heldLive > 0;
    /// <summary>The preview chord drawn before anything has been played.</summary>
    internal static readonly int[] PreviewChord = { 48, 52, 55, 59 };

    private double G(int p) => _drawn.Get(p);
    private int GI(int p) => (int)Math.Round(G(p));
    public int StepCount => Math.Clamp(GI(GLoop), 1, Steps);

    /// <summary>Re-read the engine telemetry on the clock. Drawn again only when a step, the chord or a value
    /// it shows is another one.</summary>
    public void Poll()
    {
        int n = _track.Devices.ReadMidiEffectScope(_mi, _scope);
        var was = (_pos, Page);
        // No telemetry: nothing sounds, and there is no chord to show.
        (_pos, _k, _heldLive) = n >= 4 ? ((int)_scope[0], (long)_scope[1], (int)_scope[2]) : (-1, -1, 0);
        int held = n >= 4 ? Math.Min((int)_scope[3], n - 4) : 0;
        bool same = held == _chord.Count;
        for (int i = 0; same && i < held; i++) same = (int)_scope[4 + i] == _chord[i];
        if (!same) _chord = Enumerable.Range(0, held).Select(i => (int)_scope[4 + i]).ToList();
        if (!same || was != (_pos, Page) || _drawn.Changed()) InvalidateVisual();
    }

    /// <summary>The first step of the loop that is playing, counted from the start.</summary>
    private long Page => _k >= 0 ? _k / StepCount * StepCount : 0;

    public IReadOnlyList<int> ShownChord => _chord.Count > 0 ? _chord : PreviewChord;
    public List<int> CurrentSequence() => ArpPattern.Sequence(ShownChord, GI(GOrder), GI(GOctaves), GI(GOctaveMode));

    // ---- geometry ---------------------------------------------------------------
    private Rect Well()
    {
        double gx = !Groove && !Mini ? GutterW + 4 : 0;
        double nb = Groove && !Mini ? NumsH + 2 : 0;
        return new Rect(gx, 0, Math.Max(1, Bounds.Width - gx), Math.Max(1, Bounds.Height - nb));
    }

    // ---- input (Groove) -------------------------------------------------------------
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!Groove || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this); var w = Well();
        int n = StepCount;
        if (!Mini && p.Y > w.Bottom)
        {
            int s = Math.Clamp((int)((p.X - w.X) / w.Width * n), 0, n - 1);
            void Toggle() => _track.Devices.SetMidiEffectParameter(_mi, LOn + s, G(LOn + s) > 0.5 ? 0f : 1f);
            if (_mixer is { } mixer) MixEdit.Step(mixer, Toggle, MixGestureTarget.MidiDeviceParameter(_t, _mi, LOn + s));
            else Toggle();
            e.Handled = true; InvalidateVisual(); Edited?.Invoke(); return;
        }
        // A drag (Alt draws a line across steps) is one undo step over the lane's steps.
        var edit = LastEdit;
        if (!_grab.Take(e, () =>
        {
            foreach (var (p, value) in _found) _track.Devices.SetMidiEffectParameter(_mi, p, value);
            LastEdit = edit;
        })) return;
        _found.Clear();   // only now: a second press is refused, and the drag still needs them
        _dragStep = StepAt(p.X); _dragDisp = DispAt(p.Y);
        _dragBase = Lanes[_lane].Base;
        for (int i = 0; i < Steps; i++) _laneWas[i] = _track.Devices.GetMidiEffectParameter(_mi, _dragBase + i);
        _dragGesture = _mixer?.BeginMixGesture(Enumerable.Range(0, Steps).Select(i => MixGestureTarget.MidiDeviceParameter(_t, _mi, _dragBase + i)).ToArray()) ?? 0;
        Apply(_dragStep, _dragDisp);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_dragStep < 0)
        {
            if (Groove) Cursor = Lanes[_lane].Base == LRatchet && Well().Contains(e.GetPosition(this))
                ? this.EditCursor(EditIcon.Ratchet) : GrooveCursor;
            return;
        }
        var p = e.GetPosition(this); int s = StepAt(p.X); double d = DispAt(p.Y);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt) && s != _dragStep)
        {
            int lo = Math.Min(_dragStep, s), hi = Math.Max(_dragStep, s);
            for (int i = lo; i <= hi; i++) Apply(i, _dragDisp + (d - _dragDisp) * (i - _dragStep) / (double)(s - _dragStep));
        }
        else Apply(s, d);
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _grab.LetGo();

    private void Ended()
    {
        _dragStep = -1;
        if (_dragGesture != 0) EndGesture();
        _dragGesture = 0;
        InvalidateVisual();
        Edited?.Invoke();
    }

    // One gesture over the lane is one entry in the history. It also holds what a controller did to the lane meanwhile;
    // then the steps the drag moved are recorded instead, each from the value the drag found.
    private void EndGesture()
    {
        bool alone = _found.All(f => f.Key - _dragBase is >= 0 and < Steps && f.Value == _laneWas[f.Key - _dragBase])
            && Enumerable.Range(0, Steps).All(i => _found.ContainsKey(_dragBase + i) || _track.Devices.GetMidiEffectParameter(_mi, _dragBase + i) == _laneWas[i]);
        var (kept, dropped) = alone ? ([_dragGesture], _touches) : (_touches, (List<int>)[_dragGesture]);
        _history?.Suspend();
        try { foreach (int gesture in dropped) _mixer?.EndMixGesture(gesture); }
        finally { _history?.Resume(); }
        _history?.BeginGroup();
        try { foreach (int gesture in kept) _mixer?.EndMixGesture(gesture); }
        finally { _history?.EndGroup(); }
        _touches.Clear();
    }

    private int StepAt(double x) { var w = Well(); int n = StepCount; return Math.Clamp((int)((x - w.X) / w.Width * n), 0, n - 1); }
    private double DispAt(double y)
    {
        var w = Well(); var l = Lanes[_lane];
        double f = Math.Clamp(1 - (y - w.Y) / w.Height, 0, 1);
        return Math.Round(l.Min + f * (l.Max - l.Min));
    }
    private void Apply(int s, double disp)
    {
        var l = Lanes[_lane];
        disp = Math.Clamp(Math.Round(disp), l.Min, l.Max);
        if (_found.TryAdd(l.Base + s, _track.Devices.GetMidiEffectParameter(_mi, l.Base + s)) && _mixer is { } mixer)
            _touches.Add(mixer.BeginMixGesture(MixGestureTarget.MidiDeviceParameter(_t, _mi, l.Base + s)));
        _track.Devices.SetMidiEffectParameter(_mi, l.Base + s, (float)l.FromDisp(disp));
        LastEdit = (s, disp);
        InvalidateVisual(); Edited?.Invoke();
    }

    // ---- render ---------------------------------------------------------------------
    private static void Text(DrawingContext ctx, string t, double x, double y, IBrush b, double size = NotaType.Axis, bool right = false, bool centre = false)
    {
        var ft = new NotaFormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NumFace, size, b, NotaTextSize.InCard);
        double px = right ? x - ft.Width : centre ? x - ft.Width / 2 : x;
        ctx.DrawText(ft, new Point(px, y - ft.Height / 2));
    }

    private IBrush Tone(int c, bool muted, IBrush future)
        => muted ? NotaPalette.TextDisabled : c == _pos ? NotaPalette.Accent : _pos >= 0 && c < _pos ? NotaPalette.TextTertiary : future;

    public override void Render(DrawingContext ctx)
    {
        using var reading = _drawn.Drawing();
        if (Bounds.Width <= 2 || Bounds.Height <= 2) return;
        var w = Well();
        int n = StepCount; double cw = w.Width / n;
        var seq = CurrentSequence();
        var chord = ShownChord;
        int octs = Math.Clamp(GI(GOctaves), 1, 8);
        int rootPc = ((chord.Count > 0 ? chord.Min() : 48) % 12 + 12) % 12;
        // Rows: every pitch the order can reach, high → low.
        var rows = ArpPattern.Sequence(chord, ArpPattern.OrdUp, octs, ArpPattern.OctUp).Distinct().OrderByDescending(p => p).ToList();
        if (rows.Count == 0) rows.Add(60);
        double rh = w.Height / rows.Count;

        // Well.
        NotaGraph.Window(ctx, w);
        using (ctx.PushClip(new RoundedRect(w.Deflate(1), NotaGraph.Radius)))
        {
            if (!Groove)
                for (int r = 0; r < rows.Count; r++)
                    if (((rows[r] % 12) + 12) % 12 == rootPc) ctx.FillRectangle(Stripe, new Rect(w.X, w.Y + r * rh, w.Width, rh));
            for (int c = 1; c < n; c++)
                ctx.FillRectangle(c % 4 == 0 ? ColMajor : ColMinor, new Rect(w.X + Math.Round(c * cw), w.Y, 1, w.Height));
            var lane = Lanes[_lane];
            if (Groove && lane.Bipolar) ctx.FillRectangle(Zero, new Rect(w.X, w.Y + Math.Round(w.Height / 2), w.Width, 1));

            // Head band on the sounding step.
            if (_pos >= 0 && _pos < n)
            {
                var hr = new Rect(w.X + _pos * cw, w.Y, cw, w.Height);
                ctx.FillRectangle(Head, hr);
                ctx.FillRectangle(NotaPalette.Accent, new Rect(hr.X, hr.Y, 1, hr.Height));
            }

            if (!Groove) DrawPattern(ctx, w, n, cw, seq, rows, rh, octs);
            else DrawGroove(ctx, w, n, cw, lane);
            if (!Groove && Mini) MiniNoteLabel(ctx, w, seq, rows, octs);
        }

        // Key gutter (L Pattern): note names, root rows brighter; all names while it stays legible.
        if (!Groove && !Mini)
            for (int r = 0; r < rows.Count; r++)
            {
                bool root = ((rows[r] % 12) + 12) % 12 == rootPc;
                if (rows.Count > 8 && !root) continue;
                Text(ctx, DeviceCardKit.NoteName(rows[r]), GutterW, w.Y + (r + 0.5) * rh, root ? NotaPalette.TextSecondary : NotaPalette.TextTertiary, right: true);
            }

        // Step numbers (L Groove): click mutes.
        if (Groove && !Mini)
        {
            double y = w.Bottom + 2 + NumsH / 2;
            for (int c = 0; c < n; c++)
            {
                bool muted = G(LOn + c) < 0.5;
                var ink = muted ? NotaPalette.TextDisabled : c == _pos ? NotaPalette.AccentBright : NotaPalette.TextTertiary;
                double cx = w.X + (c + 0.5) * cw;
                Text(ctx, (c + 1).ToString(NotaNum.Culture), cx, y, ink, centre: true);
                if (muted) ctx.FillRectangle(ink, new Rect(cx - 4, y, 8, 1));
            }
        }
    }

    // Mini: one note name in the well (no key gutter). It names the bottom row in the
    // bottom-left corner, or the top row top-left when step 1 sits on the bottom row (Up);
    // when step 1 covers both, it goes bottom-left on a ground chip so it stays legible.
    private void MiniNoteLabel(DrawingContext ctx, Rect w, List<int> seq, List<int> rows, int octs)
    {
        if (rows.Count == 0) return;
        var first = new HashSet<int>();
        if (seq.Count > 0)
        {
            foreach (int p in ArpPattern.NotesAt(seq, GI(GOrder), Page, octs, GI(GOctaveMode))) first.Add(p);
        }
        bool bottomFree = !first.Contains(rows[^1]);
        bool topFree = rows.Count > 1 && !first.Contains(rows[0]);
        bool top = !bottomFree && topFree;
        var ft = new NotaFormattedText(DeviceCardKit.NoteName(top ? rows[0] : rows[^1]), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NumFace, NotaType.Axis, NotaPalette.TextTertiary, this);
        double x = w.X + 4, y = top ? w.Y + 3 : w.Bottom - 3 - ft.Height;
        if (!bottomFree && !topFree)
            ctx.DrawRectangle(NotaGraph.Ground, null, new RoundedRect(new Rect(x - 2, y, ft.Width + 4, ft.Height), NotaRadius.FineValue));
        ctx.DrawText(ft, new Point(x, y));
    }

    private void DrawPattern(DrawingContext ctx, Rect w, int n, double cw, List<int> seq, List<int> rows, double rh, int octs)
    {
        if (seq.Count == 0) return;
        int order = GI(GOrder), octMode = GI(GOctaveMode);
        double gate = Math.Clamp(G(GGate), 0, 2), swing = Math.Clamp(G(GSwing), 0, 1);
        long page = Page;
        var rowOf = new Dictionary<int, int>();
        for (int i = 0; i < rows.Count; i++) rowOf[rows[i]] = i;
        for (int c = 0; c < n; c++)
        {
            bool muted = G(LOn + c) < 0.5;
            double len = Math.Clamp(G(LLen + c), 0.05, 2);
            int rat = Math.Clamp(GI(LRatchet + c), 1, 8);
            double wFrac = Math.Clamp(gate * len, 0.12, 1.0);
            double off = c % 2 == 1 ? swing * 0.5 * cw : 0;
            double cellW = wFrac * cw;
            IBrush fill = muted ? Brushes.Transparent : c == _pos ? NotaPalette.Accent : _pos >= 0 && c < _pos ? NotaPalette.TextTertiary : NotaPalette.VizInk;
            IBrush border = muted ? NotaPalette.TextDisabled : fill;
            foreach (int p in ArpPattern.NotesAt(seq, order, page + c, octs, octMode))
            {
                if (!rowOf.TryGetValue(p, out int r)) continue;   // a random octave above the drawn range
                for (int k = 0; k < rat; k++)
                {
                    double x = w.X + c * cw + off + k * cellW / rat + 1;
                    var rc = new Rect(x, w.Y + r * rh + 1, Math.Max(1, cellW / rat - 2), Math.Max(1, rh - 2));
                    if (muted) ctx.DrawRectangle(null, new Pen(border, 1), rc.Deflate(0.5), NotaRadius.FineValue, NotaRadius.FineValue);
                    else ctx.DrawRectangle(fill, null, rc, NotaRadius.FineValue, NotaRadius.FineValue);
                }
            }
        }
    }

    private void DrawGroove(DrawingContext ctx, Rect w, int n, double cw, Lane lane)
    {
        for (int c = 0; c < n; c++)
        {
            bool muted = G(LOn + c) < 0.5;
            double d = Math.Clamp(lane.ToDisp(G(lane.Base + c)), lane.Min, lane.Max);
            double f = (d - lane.Min) / (lane.Max - lane.Min);
            var fill = Tone(c, muted, NotaPalette.TextSecondary);
            double x = w.X + c * cw + 2, bw = Math.Max(1, cw - 4);
            if (lane.Base == LRatchet)
            {
                double q = w.Height / 4;
                for (int k = 0; k < (int)d; k++) ctx.DrawRectangle(fill, null, new Rect(x, w.Bottom - (k + 1) * q + 2, bw, Math.Max(1, q - 3)), NotaSkin.MapRadius(1), NotaSkin.MapRadius(1));
            }
            else if (lane.Bipolar)
            {
                double h = Math.Abs(f - 0.5) * w.Height, mid = w.Y + w.Height / 2;
                ctx.DrawRectangle(fill, null, new Rect(x, f >= 0.5 ? mid - h : mid, bw, Math.Max(h, 1)), NotaSkin.MapRadius(1), NotaSkin.MapRadius(1));
            }
            else
            {
                double h = Math.Max(f, 0.02) * w.Height;
                ctx.DrawRectangle(fill, null, new Rect(x, w.Bottom - h, bw, h), NotaSkin.MapRadius(1), NotaSkin.MapRadius(1));
            }
        }
        if (!Mini)
        {
            Text(ctx, lane.Fmt(lane.Max), w.Right - 5, w.Y + 8, NotaPalette.TextTertiary, right: true);
            Text(ctx, lane.Fmt(lane.Min), w.Right - 5, w.Bottom - 8, NotaPalette.TextTertiary, right: true);
        }
    }
}
