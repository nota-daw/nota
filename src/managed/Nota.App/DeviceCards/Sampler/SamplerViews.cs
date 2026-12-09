// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Sampler's windows — one per tab, each a control, not a picture:
//
//   SamplerWaveView    the sample: neutral-ink peaks (the lower half a fainter ink), the played
//                      window washed, Start / End as neutral lines (accent while dragged), the
//                      loop and its crossfade in accent when looping, the live playhead. Drag a
//                      line to move it.
//   SamplerKeysView    the keyboard C2 … C6 (it follows the root): the chosen root key in accent,
//                      the key that plays the sample at its own pitch outlined, the note
//                      sounding now in teal. Click a key to make it the root.
//   SamplerEnvView     the amp envelope: drag Attack / Decay (and Sustain vertically) /
//                      Release; the loudest voice rides it as a teal node.
//   SamplerFilterView  the filter's real response (the engine's SVF): drag for cutoff (x)
//                      and resonance (y); the cutoff the loudest voice hears after key
//                      tracking and the envelope shows as a teal line.
//
// ⌥-click a marker, a node or the filter window to type its values (the card attaches the
// fields, specs/035). All in the NotaGraph window (well, hairline, radius 4, corner labels in mono 7).

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

internal static class SamplerInk
{
    public static FormattedText Mono(string t, IBrush ink, double size = 7)
        => new NotaFormattedText(t, NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Measure, size, ink, NotaTextSize.InCard);

    public static void Corner(DrawingContext ctx, Rect r, NotaGraph.Corner c, string text, IBrush ink)
    {
        if (text.Length == 0) return;
        var ft = Mono(text, ink);
        const double padX = 6, padY = 3;
        double x = c is NotaGraph.Corner.TopLeft or NotaGraph.Corner.BottomLeft ? r.X + padX : r.Right - padX - ft.Width;
        double y = c is NotaGraph.Corner.TopLeft or NotaGraph.Corner.TopRight ? r.Y + padY : r.Bottom - padY - ft.Height + 1;
        ctx.DrawText(ft, new Point(x, y));
    }
}

/// <summary>Shared waveform zoom/pan state: wheel zoom, Shift/horizontal wheel pan,
/// middle-mouse drag (pan horizontally + zoom vertically), and an interactive bottom scrollbar.</summary>
internal struct WaveNav
{
    private enum Mode { None, CanvasPan, Scrollbar }

    public double Left;
    public double Span;
    public bool HoverBar { get; private set; }
    public bool Zoomed => Span < 0.999;
    public bool Dragging => _mode != Mode.None;

    private Mode _mode;
    private double _anchorX, _anchorY, _anchorFrac, _startLeft, _startSpan;

    public WaveNav() { Left = 0; Span = 1; }

    public void Reset() { Left = 0; Span = 1; _mode = Mode.None; }

    public void FocusRange(double startFrac, double endFrac)
    {
        double lo = Math.Clamp(startFrac, 0, 1);
        double hi = Math.Clamp(endFrac, lo, 1);
        double sel = hi - lo;
        if (sel <= 1e-4 || sel >= 0.86) { Reset(); return; }
        double span = Math.Clamp(sel / 0.86, 1.0 / 128, 1);
        double pad = (span - sel) * 0.5;
        Left = Math.Clamp(lo - pad, 0, 1 - span);
        Span = span;
        _mode = Mode.None;
    }

    public double X(double frac, double w) => (frac - Left) * w / Span;
    public double Frac(double x, double w) => Math.Clamp(Left + Math.Clamp(x / Math.Max(1, w), 0, 1) * Span, 0, 1);

    private static Rect TrackRect(double w, double h) => new(6, h - 7, Math.Max(12, w - 12), 5);

    private (double X0, double W) ThumbBounds(double trackX, double trackW)
    {
        double tw = Math.Clamp(trackW * Span, Math.Min(20, trackW), trackW);
        double avail = Math.Max(1, trackW - tw);
        double frac = Span >= 1 ? 0 : Math.Clamp(Left / (1 - Span), 0, 1);
        return (trackX + frac * avail, tw);
    }

    public bool InBar(Point p, double w, double h) => Zoomed && w > 40 && p.Y >= h - 10;

    public bool OnPressed(Control host, PointerPressedEventArgs e, double w, double h)
    {
        var props = e.GetCurrentPoint(host).Properties;
        var pos = e.GetPosition(host);
        if (props.IsMiddleButtonPressed)
        {
            _mode = Mode.CanvasPan;
            _anchorX = pos.X;
            _anchorY = pos.Y;
            _startLeft = Left;
            _startSpan = Span;
            _anchorFrac = Left + Math.Clamp(pos.X / Math.Max(1, w), 0, 1) * Span;
            host.Cursor = new Cursor(StandardCursorType.SizeAll);
            e.Pointer.Capture(host);
            e.Handled = true;
            return true;
        }
        if (props.IsLeftButtonPressed && InBar(pos, w, h))
        {
            if (e.ClickCount == 2)
            {
                Reset();
                host.InvalidateVisual();
                e.Handled = true;
                return true;
            }
            var tr = TrackRect(w, h);
            var (tx0, tw) = ThumbBounds(tr.X, tr.Width);
            if (pos.X < tx0 - 3 || pos.X > tx0 + tw + 3)
            {
                double avail = Math.Max(1, tr.Width - tw);
                double jumpFrac = Math.Clamp((pos.X - tw / 2 - tr.X) / avail, 0, 1);
                Left = Math.Clamp(jumpFrac * (1 - Span), 0, 1 - Span);
            }
            _mode = Mode.Scrollbar;
            _anchorX = pos.X;
            _anchorY = pos.Y;
            _startLeft = Left;
            _startSpan = Span;
            host.Cursor = new Cursor(StandardCursorType.Hand);
            e.Pointer.Capture(host);
            host.InvalidateVisual();
            e.Handled = true;
            return true;
        }
        return false;
    }

    public bool OnMoved(Control host, PointerEventArgs e, double w, double h)
    {
        var pos = e.GetPosition(host);
        if (_mode == Mode.CanvasPan)
        {
            double nextSpan = Math.Clamp(_startSpan * Math.Exp((pos.Y - _anchorY) * 0.012), 1.0 / 128, 1);
            double cursorFrac = Math.Clamp(pos.X / Math.Max(1, w), 0, 1);
            Span = nextSpan;
            Left = Math.Clamp(_anchorFrac - cursorFrac * nextSpan, 0, 1 - nextSpan);
            host.InvalidateVisual();
            return true;
        }
        if (_mode == Mode.Scrollbar)
        {
            var tr = TrackRect(w, h);
            double nextSpan = Math.Clamp(_startSpan * Math.Exp((pos.Y - _anchorY) * 0.012), 1.0 / 128, 1);
            double center = _startLeft + _startSpan * 0.5;
            double tw = Math.Clamp(tr.Width * nextSpan, Math.Min(20, tr.Width), tr.Width);
            double avail = Math.Max(1, tr.Width - tw);
            double panDelta = (pos.X - _anchorX) / avail * Math.Max(0, 1 - nextSpan);
            double baseLeft = center - nextSpan * 0.5;
            Span = nextSpan;
            Left = Math.Clamp(baseLeft + panDelta, 0, 1 - nextSpan);
            host.InvalidateVisual();
            return true;
        }
        bool hover = InBar(pos, w, h);
        if (hover != HoverBar) { HoverBar = hover; host.InvalidateVisual(); }
        return false;
    }

    public bool OnReleased(Control host, PointerReleasedEventArgs e)
    {
        if (_mode == Mode.None) return false;
        _mode = Mode.None;
        e.Pointer.Capture(null);
        host.Cursor = Cursor.Default;
        host.InvalidateVisual();
        e.Handled = true;
        return true;
    }

    public bool OnCaptureLost(Control host)
    {
        if (_mode == Mode.None) return false;
        _mode = Mode.None;
        host.InvalidateVisual();
        return true;
    }

    public bool OnWheel(Control host, PointerWheelEventArgs e, double w)
    {
        if (w <= 0) return false;
        if ((Math.Abs(e.Delta.X) > 0.01 || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) && Zoomed)
        {
            double delta = Math.Abs(e.Delta.X) > 0.01 ? e.Delta.X : -e.Delta.Y;
            Left = Math.Clamp(Left - delta * Span * 0.12, 0, 1 - Span);
            host.InvalidateVisual();
            e.Handled = true;
            return true;
        }
        if (e.Delta.Y == 0) return false;
        double cursor = Math.Clamp(e.GetPosition(host).X / w, 0, 1);
        double anchor = Left + cursor * Span;
        Span = Math.Clamp(Span * Math.Pow(0.75, e.Delta.Y), 1.0 / 128, 1);
        Left = Math.Clamp(anchor - cursor * Span, 0, 1 - Span);
        host.InvalidateVisual();
        e.Handled = true;
        return true;
    }

    public void RenderBar(DrawingContext ctx, double w, double h)
    {
        if (!Zoomed || w <= 40) return;
        var tr = TrackRect(w, h);
        double r = NotaRadius.FineValue;
        ctx.DrawRectangle(NotaPalette.Wash(NotaPalette.TextTertiary, 0x20), null, new RoundedRect(tr, r));
        var (tx0, tw) = ThumbBounds(tr.X, tr.Width);
        bool active = HoverBar || _mode == Mode.Scrollbar;
        var ink = active ? NotaPalette.AccentBright : NotaPalette.TextSecondary;
        ctx.DrawRectangle(NotaPalette.Wash(ink, active ? (byte)0xCC : (byte)0x80), null,
            new RoundedRect(new Rect(tx0, tr.Y, tw, tr.Height), r));
    }
}

// ---- the sample -------------------------------------------------------------------------
internal sealed class SamplerWaveView : Control, IValueHandles
{
    private float[] _peaks = Array.Empty<float>();
    private double _start, _end = 1, _ls, _le = 1, _xf, _dur, _play = -1;
    private WaveNav _nav = new();
    private int _loop;   // 0 Off, 1 Fwd, 2 Ping, 3 Rev
    private int _drag = -1;
    private string _info = "", _loopText = "", _empty = "";
    private bool _warpActive;
    private long _totalFrames;
    private double _bpm, _sampleRate;
    private SamplerWarpMarker[] _warps = Array.Empty<SamplerWarpMarker>();
    private int _warpDrag = -1, _warpHover = -1;

    /// <summary>A handle moved: 0 start, 1 end, 2 loop start, 3 loop end → the new position.</summary>
    public event Action<int, double>? Moved;
    public event Action<int>? DragBegin, DragEnd, ResetHandle;
    public event Action<IReadOnlyList<SamplerWarpMarker>>? WarpMarkersChanged;

    private static readonly string[] Ids = { "start", "end", "loopstart", "loopend" };
    public static string HandleId(int h) => Ids[h];

    public SamplerWaveView() { ClipToBounds = true; }

    public void SetPeaks(float[] p, double durationSec) { _peaks = p; _dur = durationSec; InvalidateVisual(); }
    public void FocusRange(double startFrac, double endFrac) { _nav.FocusRange(startFrac, endFrac); InvalidateVisual(); }
    public void SetEmpty(string text) { _empty = text; InvalidateVisual(); }
    public void SetPlayhead(double frac) { if (Math.Abs(frac - _play) > 1e-4) { _play = frac; InvalidateVisual(); } }
    public void Set(double s, double e, double ls, double le, int loop, double xfadeSec, string info, string loopText)
    {
        _start = s; _end = e; _ls = ls; _le = le; _loop = loop; _xf = xfadeSec; _info = info; _loopText = loopText;
        InvalidateVisual();
    }

    public void SetWarp(bool active, long totalFrames, double sampleRate, double bpm, IReadOnlyList<SamplerWarpMarker> markers)
    {
        if (_warpDrag >= 0) return;
        bool same = _warpActive == active && _totalFrames == totalFrames && Math.Abs(_sampleRate - sampleRate) < 1e-6
            && Math.Abs(_bpm - bpm) < 1e-6 && _warps.AsSpan().SequenceEqual(markers.ToArray());
        if (same) return;
        _warpActive = active;
        _totalFrames = totalFrames;
        _sampleRate = sampleRate;
        _bpm = bpm;
        _warps = markers.ToArray();
        InvalidateVisual();
    }

    private int HitWarp(double xPx, double w)
    {
        if (!_warpActive || _totalFrames <= 1 || _warps.Length == 0) return -1;
        int best = -1; double bestD = 7;
        for (int i = 0; i < _warps.Length; i++)
        {
            double x = X((double)_warps[i].Frame / _totalFrames, w);
            double d = Math.Abs(x - xPx);
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    private double BeatAtFrame(long frame)
    {
        if (_warps.Length >= 2)
        {
            if (frame <= _warps[0].Frame)
            {
                double s = (_warps[1].Beat - _warps[0].Beat) / Math.Max(1.0, _warps[1].Frame - _warps[0].Frame);
                return Math.Max(0, _warps[0].Beat + (frame - _warps[0].Frame) * s);
            }
            for (int i = 0; i < _warps.Length - 1; i++)
            {
                if (frame <= _warps[i + 1].Frame)
                {
                    double t = (double)(frame - _warps[i].Frame) / Math.Max(1.0, _warps[i + 1].Frame - _warps[i].Frame);
                    return _warps[i].Beat + t * (_warps[i + 1].Beat - _warps[i].Beat);
                }
            }
            var a = _warps[^2]; var b = _warps[^1];
            double slope = (b.Beat - a.Beat) / Math.Max(1.0, b.Frame - a.Frame);
            return b.Beat + (frame - b.Frame) * slope;
        }
        double sr = _sampleRate > 0 ? _sampleRate : 48000;
        double bpm = _bpm > 0 ? _bpm : 120;
        return frame * bpm / (60.0 * sr);
    }

    private double[] Handles() => _loop > 0 ? new[] { _start, _end, _ls, _le } : new[] { _start, _end };
    private double X(double frac, double w) => _nav.X(frac, w);
    private double Frac(double x, double w) => _nav.Frac(x, w);

    private bool InZoomReset(Point p)
        => _nav.Zoomed && Bounds.Width > 120 && Math.Abs(p.X - Bounds.Width / 2) <= 44
           && p.Y >= Bounds.Height - 22 && p.Y < Bounds.Height - 10;

    // Typed entry: the markers, in HandleId order (start · end · loop start · loop end).
    public int HandleAt(Point p) => Bounds.Width <= 0 || _peaks.Length == 0 ? -1 : Hit(p.X, Bounds.Width);
    public Rect HandleRect(int handle)
        => handle < Handles().Length ? ValueEntry.Near(new Point(X(Handles()[handle], Bounds.Width), 0), Bounds.Size) : default;

    private int Hit(double xPx, double w)
    {
        var hs = Handles();
        int best = -1; double bestD = 7;   // 7 px grab radius
        for (int i = 0; i < hs.Length; i++) { double d = Math.Abs(X(hs[i], w) - xPx); if (d < bestD) { bestD = d; best = i; } }
        return best;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        double w = Bounds.Width, hgt = Bounds.Height;
        if (w <= 0 || _peaks.Length == 0) return;
        if (_nav.OnPressed(this, e, w, hgt)) return;
        var props = e.GetCurrentPoint(this).Properties;
        var pos = e.GetPosition(this);
        if (props.IsRightButtonPressed && _warpActive)
        {
            int rw = HitWarp(pos.X, w);
            if (rw >= 0)
            {
                _warps = _warps.Where((_, i) => i != rw).ToArray();
                WarpMarkersChanged?.Invoke(_warps);
                InvalidateVisual();
                e.Handled = true;
            }
            return;
        }
        if (!props.IsLeftButtonPressed) return;
        if (InZoomReset(pos))
        {
            _nav.Reset(); InvalidateVisual(); e.Handled = true; return;
        }
        int wm = _warpActive && _totalFrames > 1 && pos.Y <= 18 ? HitWarp(pos.X, w) : -1;
        if (wm >= 0)
        {
            if (e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0)
            {
                _warps = _warps.Where((_, i) => i != wm).ToArray();
                WarpMarkersChanged?.Invoke(_warps);
                InvalidateVisual();
            }
            else
            {
                _warpDrag = wm;
                e.Pointer.Capture(this);
            }
            e.Handled = true;
            return;
        }
        int h = Hit(pos.X, w);
        if (h >= 0)
        {
            if (e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0) { ResetHandle?.Invoke(h); e.Handled = true; return; }
            _drag = h;
            DragBegin?.Invoke(h);
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        int wmLine = _warpActive && _totalFrames > 1 ? HitWarp(pos.X, w) : -1;
        if (wmLine >= 0)
        {
            if (e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0)
            {
                _warps = _warps.Where((_, i) => i != wmLine).ToArray();
                WarpMarkersChanged?.Invoke(_warps);
                InvalidateVisual();
            }
            else
            {
                _warpDrag = wmLine;
                e.Pointer.Capture(this);
            }
            e.Handled = true;
            return;
        }
        if (e.ClickCount == 2)
        {
            if (_warpActive && _totalFrames > 1)
            {
                long frame = Math.Clamp((long)Math.Round(Frac(pos.X, w) * _totalFrames), 0, _totalFrames);
                double beat = Math.Max(0, BeatAtFrame(frame));
                var updated = _warps.ToList();
                if (updated.Count == 0 && frame > 0) updated.Add(new SamplerWarpMarker(0, 0));
                updated.Add(new SamplerWarpMarker(frame, beat));
                _warps = SamplerSliceProgram.Default.WithWarpMarkers(updated).WarpMarkers.ToArray();
                WarpMarkersChanged?.Invoke(_warps);
                InvalidateVisual();
                e.Handled = true;
                return;
            }
            if (_nav.Zoomed) { _nav.Reset(); InvalidateVisual(); e.Handled = true; }
        }
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0) return;
        if (_nav.OnMoved(this, e, w, h)) return;
        var pos = e.GetPosition(this);
        if (_warpDrag >= 0 && _warpDrag < _warps.Length && _totalFrames > 1)
        {
            long minF = _warpDrag > 0 ? _warps[_warpDrag - 1].Frame + 1 : 0;
            long maxF = _warpDrag + 1 < _warps.Length ? _warps[_warpDrag + 1].Frame - 1 : _totalFrames;
            long nf = Math.Clamp((long)Math.Round(Frac(pos.X, w) * _totalFrames), minF, Math.Max(minF, maxF));
            if (nf != _warps[_warpDrag].Frame)
            {
                _warps[_warpDrag] = _warps[_warpDrag] with { Frame = nf };
                InvalidateVisual();
            }
            return;
        }
        if (_drag < 0)
        {
            int hv = _warpActive && _totalFrames > 1 ? HitWarp(pos.X, w) : -1;
            if (hv != _warpHover) { _warpHover = hv; InvalidateVisual(); }
            bool onHandle = _peaks.Length > 0 && (Hit(pos.X, w) >= 0 || hv >= 0) && !_nav.HoverBar;
            Cursor = onHandle ? new Cursor(StandardCursorType.SizeWestEast)
                : _nav.HoverBar || InZoomReset(pos) ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
            return;
        }
        double f = Frac(pos.X, w);
        f = _drag switch
        {
            0 => Math.Min(f, _end - 0.001),
            1 => Math.Max(f, _start + 0.001),
            2 => Math.Clamp(Math.Min(f, _le - 0.001), _start, _end),
            _ => Math.Clamp(Math.Max(f, _ls + 0.001), _start, _end),
        };
        Moved?.Invoke(_drag, f);
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_nav.OnReleased(this, e)) return;
        if (_warpDrag >= 0)
        {
            _warpDrag = -1;
            e.Pointer.Capture(null);
            WarpMarkersChanged?.Invoke(_warps);
            InvalidateVisual();
            return;
        }
        if (_drag < 0) return;
        int h = _drag; _drag = -1; InvalidateVisual();
        e.Pointer.Capture(null);
        DragEnd?.Invoke(h);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _nav.OnCaptureLost(this);
        if (_warpDrag >= 0) { _warpDrag = -1; WarpMarkersChanged?.Invoke(_warps); InvalidateVisual(); }
        // Capture taken away mid-drag (the window deactivates): end the gesture and drop the accent.
        if (_drag >= 0) { int h = _drag; _drag = -1; InvalidateVisual(); DragEnd?.Invoke(h); }
        base.OnPointerCaptureLost(e);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (_peaks.Length == 0 || Bounds.Width <= 0) return;
        _nav.OnWheel(this, e, Bounds.Width);
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var r = new Rect(0, 0, w, h);
        if (_peaks.Length == 0)
        {
            NotaGraph.Window(ctx, r);
            var ft = SamplerInk.Mono(_empty, NotaPalette.TextTertiary, 9);
            ctx.DrawText(ft, new Point((w - ft.Width) / 2, (h - ft.Height) / 2));
            return;
        }
        NotaGraph.Window(ctx, r, () =>
        {
            double top = 2, bot = h - (_nav.Zoomed ? 9 : 2), cy = (top + bot) / 2, amp = (bot - top) / 2 - 1;

            // The played window, washed; outside it the peaks go quiet.
            double sx0 = Math.Clamp(X(_start, w), 0, w), sx1 = Math.Clamp(X(_end, w), sx0, w);
            ctx.FillRectangle(NotaPalette.Wash(NotaPalette.VizInk, 0x14), new Rect(sx0, 0, sx1 - sx0, h));
            var grid = NotaGraph.GridPen;
            ctx.DrawLine(grid, new Point(0, cy), new Point(w, cy));
            for (int i = 1; i < 4; i++)
            {
                double gx = X(i / 4.0, w);
                if (gx > 0 && gx < w) ctx.DrawLine(grid, new Point(gx, 0), new Point(gx, h));
            }

            // Loop + its crossfade zone (the engine crossfades a forward loop only) — a deeper wash between the markers.
            if (_loop > 0)
            {
                double lx0 = Math.Clamp(X(_ls, w), 0, w), lx1 = Math.Clamp(X(_le, w), lx0, w);
                ctx.FillRectangle(NotaPalette.Wash(NotaPalette.Accent, 0x1C), new Rect(lx0, 0, Math.Max(0, lx1 - lx0), h));
                if (_loop == 1 && _xf > 0 && _dur > 0)
                {
                    double xEnd = X(_le, w);
                    double xw = Math.Min(_xf / _dur, (_le - _ls) / 2) * (w / _nav.Span);
                    double cx0 = Math.Clamp(xEnd - xw, 0, w), cx1 = Math.Clamp(xEnd, cx0, w);
                    if (cx1 > cx0) ctx.FillRectangle(NotaPalette.Wash(NotaPalette.Accent, 0x30), new Rect(cx0, 0, cx1 - cx0, h));
                }
            }

            int n = _peaks.Length / 2;
            var upIn = new Pen(NotaPalette.VizInk, 1.2); var downIn = new Pen(NotaPalette.Wash(NotaPalette.VizInk, 0xA0), 1.2);
            var outPen = new Pen(NotaPalette.Wash(NotaPalette.VizInk, 0x40), 1);
            for (int x = 0; x < (int)w; x++)
            {
                double f0 = _nav.Left + x / w * _nav.Span, f1 = _nav.Left + (x + 1) / w * _nav.Span;
                int a = Math.Clamp((int)Math.Floor(f0 * n), 0, n - 1);
                int b = Math.Clamp((int)(Math.Ceiling(f1 * n)), a + 1, n);
                float mn = 0, mx = 0;
                for (int j = a; j < b; j++) { mn = Math.Min(mn, _peaks[j * 2]); mx = Math.Max(mx, _peaks[j * 2 + 1]); }
                bool inWin = f0 >= _start && f0 <= _end;
                ctx.DrawLine(inWin ? upIn : outPen, new Point(x, cy), new Point(x, cy - mx * amp));
                ctx.DrawLine(inWin ? downIn : outPen, new Point(x, cy), new Point(x, cy - mn * amp));
            }

            if (_loop > 0)
            {
                var lp = new Pen(NotaPalette.Wash(NotaPalette.AccentBright, 0xB0), 1, new DashStyle(new double[] { 3, 2 }, 0));
                double lx0 = X(_ls, w), lx1 = X(_le, w);
                if (lx0 >= 0 && lx0 <= w) ctx.DrawLine(lp, new Point(lx0, 0), new Point(lx0, h));
                if (lx1 >= 0 && lx1 <= w) ctx.DrawLine(lp, new Point(lx1, 0), new Point(lx1, h));
            }
            if (_warpActive && _totalFrames > 1)
            {
                for (int i = 0; i < _warps.Length; i++)
                {
                    double wx = X((double)_warps[i].Frame / _totalFrames, w);
                    if (wx < -6 || wx > w + 6) continue;
                    bool hot = i == _warpDrag || i == _warpHover;
                    var lineBrush = hot ? NotaPalette.Teal : NotaPalette.Wash(NotaPalette.Teal, 0x90);
                    ctx.DrawLine(new Pen(lineBrush, hot ? 1.5 : 1), new Point(wx, 8), new Point(wx, h));
                    var pin = new StreamGeometry();
                    using (var gc = pin.Open())
                    {
                        gc.BeginFigure(new Point(wx, 11), true);
                        gc.LineTo(new Point(wx + 4.5, 6));
                        gc.LineTo(new Point(wx, 1));
                        gc.LineTo(new Point(wx - 4.5, 6));
                        gc.EndFigure(true);
                    }
                    ctx.DrawGeometry(hot ? NotaPalette.AccentBright : NotaPalette.Teal, null, pin);
                    if (i == _warpDrag || i == _warpHover || i % 2 == 0)
                    {
                        var bt = SamplerInk.Mono(NotaNum.Str(_warps[i].Beat + 1, "0.#"), hot ? NotaPalette.TextPrimary : NotaPalette.Teal, 7);
                        ctx.DrawText(bt, new Point(Math.Min(w - bt.Width - 2, wx + 5), 2));
                    }
                }
            }
            var edge = new Pen(NotaPalette.TextSecondary, 1.5); var edgeHot = new Pen(NotaPalette.AccentBright, 1.5);
            double ex0 = X(_start, w), ex1 = X(_end, w);
            if (ex0 >= 0 && ex0 <= w) ctx.DrawLine(_drag == 0 ? edgeHot : edge, new Point(ex0, 0), new Point(ex0, h));
            if (ex1 >= 0 && ex1 <= w) ctx.DrawLine(_drag == 1 ? edgeHot : edge, new Point(ex1, 0), new Point(ex1, h));
            if (_play >= 0 && _play <= 1)
            {
                double px = X(_play, w);
                if (px >= 0 && px <= w) ctx.DrawLine(new Pen(NotaPalette.TextPrimary, 1), new Point(px, 0), new Point(px, h));
            }

            var cornerR = _nav.Zoomed ? new Rect(0, 0, w, h - 7) : r;
            SamplerInk.Corner(ctx, cornerR, NotaGraph.Corner.TopLeft, _info, NotaPalette.TextTertiary);
            SamplerInk.Corner(ctx, cornerR, NotaGraph.Corner.TopRight, _loopText, _loop > 0 ? NotaPalette.AccentBright : NotaPalette.TextTertiary);
            SamplerInk.Corner(ctx, cornerR, NotaGraph.Corner.BottomLeft, "start " + NotaNum.Str(_start * _dur, "0.00"), _drag == 0 ? NotaPalette.AccentBright : NotaPalette.TextSecondary);
            SamplerInk.Corner(ctx, cornerR, NotaGraph.Corner.BottomRight, "end " + NotaNum.Str(_end * _dur, "0.00"), _drag == 1 ? NotaPalette.AccentBright : NotaPalette.TextSecondary);
            if (_nav.Zoomed)
            {
                var zt = SamplerInk.Mono($"{NotaNum.Str(1 / _nav.Span, "0.0")}× · {Loc.T("device.sampler.zoom_reset")}", NotaPalette.AccentBright);
                ctx.DrawText(zt, new Point((w - zt.Width) / 2, cornerR.Bottom - 3 - zt.Height + 1));
                _nav.RenderBar(ctx, w, h);
            }
        });
    }
}

// ---- the keyboard -----------------------------------------------------------------------
internal sealed class SamplerKeysView : Control
{
    private int _root = 60, _lo = 36, _natural = 60;
    private double _playing = -1, _track = 1;
    private string _hint = "";

    public event Action<int>? RootPicked;

    public SamplerKeysView() { ClipToBounds = true; Cursor = new Cursor(StandardCursorType.Hand); }

    /// <param name="natural">The key that plays the sample at its own pitch (−1 none).</param>
    public void Set(int root, int natural, double playingNote, double keytrack, string hint)
    {
        _root = root; _natural = natural; _playing = playingNote; _track = keytrack; _hint = hint;
        // Four octaves from a C, C2 … C6 by default, shifted so the root stays in view.
        int lo = 36;
        while (_root < lo + 3 && lo > 0) lo -= 12;
        while (_root > lo + 45 && lo < 79) lo += 12;
        _lo = lo;
        InvalidateVisual();
    }

    private const double LabelH = 14;
    private int Keys => 49;

    private int KeyAt(Point p)
    {
        double pad = 4, kw = (Bounds.Width - pad * 2) / Keys;
        if (kw <= 0) return -1;
        int i = (int)Math.Floor((p.X - pad) / kw);
        return i < 0 || i >= Keys ? -1 : Math.Clamp(_lo + i, 0, 127);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        int k = KeyAt(e.GetPosition(this));
        if (k < 0) return;
        RootPicked?.Invoke(k);
        e.Handled = true;
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var r = new Rect(0, 0, w, h);
        NotaGraph.Window(ctx, r);
        double pad = 4, kw = (w - pad * 2) / Keys, top = LabelH + 4, bot = h - pad;
        double keyH = Math.Max(8, bot - top);
        int playing = _playing >= 0 ? (int)Math.Round(_playing) : -1;
        var hair = new Pen(NotaPalette.GraphBorder, 1);
        for (int i = 0; i < Keys; i++)
        {
            int note = _lo + i;
            int pc = ((note % 12) + 12) % 12;
            bool black = pc is 1 or 3 or 6 or 8 or 10;
            double kh = black ? keyH * 0.62 : keyH;
            var rect = new Rect(pad + i * kw + 1, bot - kh, Math.Max(1, kw - 2), kh);   // resting on the bottom edge
            IBrush fill = note == _root ? NotaPalette.Accent
                : note == playing ? DeviceCardKit.ModInk
                : black ? NotaPalette.SurfaceAbyss : NotaPalette.SurfaceRaised;
            ctx.DrawRectangle(fill, note == _root ? null : hair, new RoundedRect(rect, 0, 0, 2, 2));
            if (note == _natural && note != _root)
                ctx.DrawRectangle(null, new Pen(NotaPalette.TextSecondary, 1), new RoundedRect(rect.Deflate(0.5), 0, 0, 2, 2));
            if (pc == 0 && note != _root)
            {
                var c = SamplerInk.Mono(SamplerModel.NoteName(note), NotaPalette.TextAxis);
                if (!black && kh > c.Height + 4) ctx.DrawText(c, new Point(rect.X + (rect.Width - c.Width) / 2, rect.Bottom - c.Height - 2));
            }
            if (note == _root)
            {
                var t = SamplerInk.Mono(SamplerModel.NoteName(note), NotaPalette.TextOnAccent);
                ctx.DrawText(t, new Point(rect.X + (rect.Width - t.Width) / 2, rect.Bottom - t.Height - 2));
            }
        }
        string range = Loc.F("device.sampler.range_root_keytrack", SamplerModel.NoteName(_lo), SamplerModel.NoteName(_lo + 48), SamplerModel.NoteName(_root), NotaNum.Pct(_track));
        SamplerInk.Corner(ctx, r, NotaGraph.Corner.TopLeft, range, NotaPalette.TextTertiary);
        SamplerInk.Corner(ctx, r, NotaGraph.Corner.TopRight, _hint, NotaPalette.TextAxis);
    }
}

// ---- the filter -------------------------------------------------------------------------
internal sealed class SamplerFilterView : FilterGraphBase
{
    private int _type;
    private bool _slope24;
    private double _cut = 1, _reso, _liveHz = -1;
    private string _tl = "";
    private bool _drag;
    private Point _last;

    public event Action<string, double>? Changed;
    public event Action? DragBegin, DragEnd, Reset;

    private const double FLo = 30, FHi = 18000;

    public SamplerFilterView() { ClipToBounds = true; Cursor = new Cursor(StandardCursorType.SizeAll); }

    public void Set(int type, double cutNorm, double reso, double liveHz, string tl, bool slope24 = false)
    {
        _type = type; _slope24 = slope24; _cut = cutNorm; _reso = reso; _liveHz = liveHz; _tl = tl;
        InvalidateVisual();
    }

    // The shared filter graph (#531) over 30 Hz … 18 kHz; an Off filter lights no cutoff.
    protected override (double Lo, double Hi) Span => (FLo, FHi);
    protected override (double Top, double Bottom) DbSpan => (18.0, -42.0);
    protected override double CutoffHz => _type > 0 ? SamplerModel.CutoffHz((float)_cut) : double.NaN;
    protected override double ResponseDb(double hz) => MagDb(_type, hz, SamplerModel.CutoffHz((float)_cut), _reso, _slope24);

    // The engine's TPT SVF magnitude at f for cutoff fc (k = 2 − 1.9·reso).
    private static double MagDb(int type, double f, double fc, double reso, bool slope24)
    {
        double k = 2.0 - 1.9 * reso, x = f / fc, re = 1 - x * x, im = k * x;
        double den = Math.Sqrt(re * re + im * im);
        double mag = type switch { 1 => 1 / den, 2 => x * x / den, 3 => x / den, 4 => Math.Abs(re) / den, _ => 1 };
        double db = 20 * Math.Log10(Math.Max(mag, 1e-6));
        return slope24 ? db * 2.0 : db;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if ((e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0)) { Reset?.Invoke(); e.Handled = true; return; }
        _drag = Dragging = true; _last = e.GetPosition(this);
        DragBegin?.Invoke();
        e.Pointer.Capture(this);
        e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_drag) return;
        var p = e.GetPosition(this);
        double k = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.2 : 1;
        // x across the window spans 30 Hz … 18 kHz; the cutoff param spans 20 Hz … 20 kHz.
        double octPerPx = Math.Log2(FHi / FLo) / Math.Max(1, PlotRect.Width);
        _cut = Math.Clamp(_cut + (p.X - _last.X) * octPerPx / Math.Log2(1000) * k, 0, 1);
        _reso = Math.Clamp(_reso - (p.Y - _last.Y) / Math.Max(1, PlotRect.Height) * k, 0, 1);
        Changed?.Invoke("cutoff", _cut);
        Changed?.Invoke("resonance", _reso);
        _last = p;
        InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (!_drag) return;
        _drag = Dragging = false; InvalidateVisual();
        e.Pointer.Capture(null);
        DragEnd?.Invoke();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (_drag) { _drag = Dragging = false; InvalidateVisual(); DragEnd?.Invoke(); }
        base.OnPointerCaptureLost(e);
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width;
        if (w <= 0 || Bounds.Height <= 0) return;
        DrawBack(ctx);
        if (_type > 0) DrawCurve(ctx, ResponseDb);
        else DrawCurve(ctx, ResponseDb, NotaPalette.TextTertiary, fill: false, width: 1.2);
        var r = PlotRect;
        if (_type > 0 && _liveHz > 0 && Math.Abs(Math.Log2(_liveHz / CutoffHz)) > 0.05)
        {
            double lx = XOf(_liveHz);
            // The cutoff the loudest voice hears now: a solid line in the lighter grey, named
            // "live" at its top, against the set cutoff's dashed line.
            ctx.DrawLine(new Pen(DeviceCardKit.ModInkBright, 1.2), new Point(lx, r.Y + 1), new Point(lx, r.Bottom - 1));
            var lt = SamplerInk.Mono("live", DeviceCardKit.ModInkBright);
            ctx.DrawText(lt, new Point(lx + 3 + lt.Width <= w - 2 ? lx + 3 : lx - 3 - lt.Width, 3 + lt.Height));
        }
        if (_tl.Length > 0) SamplerInk.Corner(ctx, r, NotaGraph.Corner.TopRight, _tl, NotaPalette.TextTertiary);
        double fc = SamplerModel.CutoffHz((float)_cut);
        var at = new Point(XOf(fc), YOf(MagDb(_type, fc, fc, _reso, _slope24)));
        DrawFront(ctx, _type > 0 ? at.Y : double.NaN);
        if (_type > 0) DrawHandle(ctx, at);
    }
}
