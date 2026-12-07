// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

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

internal sealed class SamplerSliceWave : Control
{
    private readonly float[] _pcm;
    private readonly int _channels;
    private readonly long _frames;
    private readonly double _sampleRate;
    private readonly float[,] _peaks;
    private SamplerSlice[] _slices = [];
    private IReadOnlyList<SamplerCut> _cuts = [];
    private long _start, _end;
    private WaveNav _nav = new();
    private double _play = -1;
    private long _drag, _candidate, _selected, _hoverMarker;
    private int _edgeDrag, _edgeHover; // -1 Start, +1 End, 0 none
    private int _hoverNote = -1, _auditionNote = -1;
    private long _auditionUntilTick;
    private string _empty = "";

    public event Action<long>? Insert;
    public event Action<long, long>? Move;
    public event Action<long>? Remove;
    public event Action<int>? Audition;
    public event Action<long>? SelectMarker;
    public event Action<int>? EdgeDragBegin, EdgeDragEnd, EdgeReset;
    public event Action<int, double>? EdgeMoved;

    public SamplerSliceWave(float[] pcm, int channels, long frames, double sampleRate)
    {
        _pcm = pcm;
        _channels = Math.Max(1, channels);
        _frames = Math.Min(frames, pcm.LongLength / _channels);
        _sampleRate = sampleRate;
        int bins = (int)Math.Min(Math.Max(0, _frames), 8192);
        _peaks = new float[Math.Min(_channels, 2), bins * 2];
        for (int i = 0; i < bins; i++)
            for (int c = 0; c < _peaks.GetLength(0); c++)
            {
                var (min, max) = Peaks(i * _frames / bins, (i + 1L) * _frames / bins, c);
                _peaks[c, i * 2] = min;
                _peaks[c, i * 2 + 1] = max;
            }
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public void SetEmpty(string text)
    {
        _empty = text;
        InvalidateVisual();
    }

    public void FocusRange(double startFrac, double endFrac)
    {
        _nav.FocusRange(startFrac, endFrac);
        InvalidateVisual();
    }

    private (float Min, float Max) Peaks(long start, long end, int channel)
    {
        float min = 0, max = 0;
        for (long f = start; f < end; f++)
        {
            float v = _pcm[f * _channels + channel];
            min = Math.Min(v, min);
            max = Math.Max(v, max);
        }
        return (min, max);
    }

    public void Set(long start, long end, SamplerSlice[] slices, IReadOnlyList<SamplerCut> cuts, long selected)
    {
        _start = start;
        _end = end;
        _slices = slices;
        _cuts = cuts;
        _selected = selected;
        InvalidateVisual();
    }

    public void SetPlayhead(double value)
    {
        bool flashExpired = _auditionNote >= 0 && Environment.TickCount64 >= _auditionUntilTick;
        if (flashExpired) _auditionNote = -1;
        if (Math.Abs(value - _play) < 1e-5 && !flashExpired) return;
        _play = value;
        InvalidateVisual();
    }

    private double X(double frame) => _nav.X(frame / Math.Max(1, _frames), Bounds.Width);

    private long Frame(double x)
        => (long)Math.Round(_nav.Frac(x, Bounds.Width) * _frames);

    private int HitEdge(Point p)
    {
        if (_frames <= 1 || _start >= _end) return 0;
        double dStart = Math.Abs(X(_start) - p.X);
        double dEnd = Math.Abs(X(_end) - p.X);
        const double r = 8;
        if (dStart <= r && (dStart <= dEnd || dEnd > r)) return -1;
        if (dEnd <= r) return 1;
        return 0;
    }

    private long HitMarker(Point p)
    {
        if (_start >= _end) return 0;
        double radius = p.Y <= 14 ? 8 : 6;
        var marker = _cuts.Where(c => c.Frame > _start && c.Frame < _end)
            .OrderBy(c => Math.Abs(X(c.Frame) - p.X)).FirstOrDefault();
        return marker.Frame > 0 && Math.Abs(X(marker.Frame) - p.X) <= radius ? marker.Frame : 0;
    }

    private bool InZoomReset(Point p)
        => _nav.Zoomed && Bounds.Width > 80 && p.X >= Bounds.Width - 78
           && p.Y >= Bounds.Height - 22 && p.Y < Bounds.Height - 10;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (_frames <= 1 || _start >= _end) return;
        if (_nav.OnPressed(this, e, Bounds.Width, Bounds.Height)) return;
        var props = e.GetCurrentPoint(this).Properties;
        var pos = e.GetPosition(this);

        int edge = HitEdge(pos);
        long hit = HitMarker(pos);
        if (props.IsRightButtonPressed)
        {
            if (hit > 0)
            {
                Remove?.Invoke(hit);
                e.Handled = true;
            }
            return;
        }
        if (!props.IsLeftButtonPressed) return;

        if (InZoomReset(pos))
        {
            _nav.Reset();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (edge != 0 && (hit == 0 || Math.Abs(X(edge < 0 ? _start : _end) - pos.X) <= Math.Abs(X(hit) - pos.X)))
        {
            int idx = edge < 0 ? 0 : 1;
            if (e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0)
            {
                EdgeReset?.Invoke(idx);
                e.Handled = true;
                return;
            }
            _edgeDrag = edge;
            EdgeDragBegin?.Invoke(idx);
            e.Pointer.Capture(this);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (hit > 0)
        {
            if (e.ClickCount == 2)
            {
                _drag = 0;
                Remove?.Invoke(hit);
                e.Handled = true;
                return;
            }
            _drag = _candidate = hit;
            SelectMarker?.Invoke(hit);
            e.Pointer.Capture(this);
        }
        else
        {
            long frame = Frame(pos.X);
            if (e.ClickCount == 2 && frame > _start && frame < _end)
            {
                Insert?.Invoke(frame);
            }
            else
            {
                var slice = _slices.FirstOrDefault(r => frame >= r.Start && frame < r.End);
                if (slice.End > slice.Start)
                {
                    _auditionNote = slice.Note;
                    _auditionUntilTick = Environment.TickCount64 + 180;
                    Audition?.Invoke(slice.Note);
                    InvalidateVisual();
                }
            }
        }
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_nav.OnMoved(this, e, Bounds.Width, Bounds.Height)) return;
        var pos = e.GetPosition(this);
        if (_edgeDrag != 0 && _frames > 1)
        {
            double f = _nav.Frac(pos.X, Bounds.Width);
            double minGap = 1.0 / _frames;
            if (_edgeDrag < 0)
            {
                double maxStart = Math.Max(0, (double)_end / _frames - Math.Max(0.001, minGap));
                EdgeMoved?.Invoke(0, Math.Clamp(f, 0, maxStart));
            }
            else
            {
                double minEnd = Math.Min(1, (double)_start / _frames + Math.Max(0.001, minGap));
                EdgeMoved?.Invoke(1, Math.Clamp(f, minEnd, 1));
            }
            return;
        }
        if (_drag != 0)
        {
            long lo = _start + 1, hi = _end - 1;
            foreach (var cut in _cuts)
            {
                if (cut.Frame < _drag) lo = Math.Max(lo, cut.Frame + 1);
                if (cut.Frame > _drag) hi = Math.Min(hi, cut.Frame - 1);
            }
            _candidate = Math.Clamp(Frame(pos.X), lo, hi);
            InvalidateVisual();
            return;
        }

        int edge = _nav.HoverBar ? 0 : HitEdge(pos);
        long hit = _nav.HoverBar ? 0 : HitMarker(pos);
        if (edge != 0 && hit != 0 && Math.Abs(X(edge < 0 ? _start : _end) - pos.X) > Math.Abs(X(hit) - pos.X))
            edge = 0;
        else if (edge != 0)
            hit = 0;

        int hoverNote = -1;
        if (edge == 0 && hit == 0 && !_nav.HoverBar && !InZoomReset(pos) && _start < _end)
        {
            long frame = Frame(pos.X);
            var slice = _slices.FirstOrDefault(r => frame >= r.Start && frame < r.End);
            if (slice.End > slice.Start) hoverNote = slice.Note;
        }
        if (edge != _edgeHover || hit != _hoverMarker || hoverNote != _hoverNote)
        {
            _edgeHover = edge;
            _hoverMarker = hit;
            _hoverNote = hoverNote;
            InvalidateVisual();
        }
        Cursor = new Cursor(edge != 0 || hit > 0 ? StandardCursorType.SizeWestEast : StandardCursorType.Hand);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        if (_drag == 0 && _edgeDrag == 0 && (_edgeHover != 0 || _hoverMarker != 0 || _hoverNote >= 0))
        {
            _edgeHover = 0;
            _hoverMarker = 0;
            _hoverNote = -1;
            InvalidateVisual();
        }
        base.OnPointerExited(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_nav.OnReleased(this, e)) return;
        if (_edgeDrag != 0)
        {
            int idx = _edgeDrag < 0 ? 0 : 1;
            _edgeDrag = 0;
            e.Pointer.Capture(null);
            EdgeDragEnd?.Invoke(idx);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_drag == 0) return;
        long old = _drag;
        _drag = 0;
        e.Pointer.Capture(null);
        if (_candidate != old) Move?.Invoke(old, _candidate);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _nav.OnCaptureLost(this);
        if (_edgeDrag != 0)
        {
            int idx = _edgeDrag < 0 ? 0 : 1;
            _edgeDrag = 0;
            EdgeDragEnd?.Invoke(idx);
        }
        _drag = 0;
        InvalidateVisual();
        base.OnPointerCaptureLost(e);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (_frames <= 0) return;
        _nav.OnWheel(this, e, Bounds.Width);
    }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 1 || h < 1) return;
        var rect = new Rect(0, 0, w, h);
        int bins = _peaks.GetLength(1) / 2;
        if (bins == 0)
        {
            NotaGraph.Window(dc, rect);
            var empty = SamplerInk.Mono(_empty, NotaPalette.TextTertiary, 9);
            dc.DrawText(empty, new Point((w - empty.Width) / 2, (h - empty.Height) / 2));
            return;
        }

        NotaGraph.Window(dc, rect, () =>
        {
            const double top = 14;
            double bot = Math.Max(top + 8, h - (_nav.Zoomed ? 20 : 13));
            double left = Math.Clamp(X(_start), 0, w), right = Math.Clamp(X(_end), left, w);
            dc.FillRectangle(NotaPalette.Wash(NotaPalette.VizInk, 0x0C), new Rect(left, 0, right - left, h));

            for (int i = 0; i < _slices.Length; i++)
            {
                var s = _slices[i];
                double sx0 = Math.Clamp(X(s.Start), 0, w), sx1 = Math.Clamp(X(s.End), sx0, w);
                if (sx1 <= sx0) continue;
                if (s.Note == _auditionNote)
                    dc.FillRectangle(NotaPalette.Wash(NotaPalette.Accent, 0x1E), new Rect(sx0, 0, sx1 - sx0, h));
                else if (s.Note == _hoverNote)
                    dc.FillRectangle(NotaPalette.Wash(NotaPalette.VizInk, 0x16), new Rect(sx0, 0, sx1 - sx0, h));
                else if ((i & 1) == 1)
                    dc.FillRectangle(NotaPalette.Wash(NotaPalette.VizInk, 0x06), new Rect(sx0, 0, sx1 - sx0, h));
            }

            for (int i = 1; i < 4; i++)
                dc.DrawLine(NotaGraph.GridPen, new Point(w * i / 4, 0), new Point(w * i / 4, h));

            int lanes = _peaks.GetLength(0);
            double laneHeight = (bot - top) / lanes;
            var upPen = new Pen(NotaPalette.VizInk, 1.1);
            var downPen = new Pen(NotaPalette.Wash(NotaPalette.VizInk, 0x98), 1.1);
            var outPen = new Pen(NotaPalette.Wash(NotaPalette.VizInk, 0x38), 1.0);
            for (int c = 0; c < lanes; c++)
            {
                double mid = top + laneHeight * (c + 0.5);
                double amp = Math.Max(2, laneHeight * 0.44);
                dc.DrawLine(NotaGraph.GridPen, new Point(0, mid), new Point(w, mid));
                for (int x = 0; x < (int)w; x++)
                {
                    long f0 = Frame(x), f1 = Frame(x + 1);
                    int a = Math.Clamp((int)(f0 * bins / _frames), 0, bins - 1);
                    int b = Math.Clamp((int)(f1 * bins / _frames), a + 1, bins);
                    float low = 0, high = 0;
                    for (int i = a; i < b; i++)
                    {
                        low = Math.Min(low, _peaks[c, i * 2]);
                        high = Math.Max(high, _peaks[c, i * 2 + 1]);
                    }
                    bool inWin = f0 >= _start && f0 <= _end;
                    dc.DrawLine(inWin ? upPen : outPen, new Point(x, mid), new Point(x, mid - Math.Clamp(high, 0, 1) * amp));
                    dc.DrawLine(inWin ? downPen : outPen, new Point(x, mid), new Point(x, mid - Math.Clamp(low, -1, 0) * amp));
                }
            }

            bool startHot = _edgeDrag < 0 || _edgeHover < 0;
            bool endHot = _edgeDrag > 0 || _edgeHover > 0;
            var startBrush = startHot ? NotaPalette.AccentBright : NotaPalette.TextSecondary;
            var endBrush = endHot ? NotaPalette.AccentBright : NotaPalette.TextSecondary;
            dc.DrawLine(new Pen(startBrush, startHot ? 1.8 : 1.3), new Point(left, 0), new Point(left, h));
            dc.DrawLine(new Pen(endBrush, endHot ? 1.8 : 1.3), new Point(right, 0), new Point(right, h));

            var startFlag = new StreamGeometry();
            using (var gc = startFlag.Open())
            {
                gc.BeginFigure(new Point(left, 1), true);
                gc.LineTo(new Point(left + 6, 5.5));
                gc.LineTo(new Point(left, 10));
                gc.EndFigure(true);
            }
            dc.DrawGeometry(startHot ? NotaPalette.AccentBright : NotaPalette.TextPrimary, null, startFlag);

            var endFlag = new StreamGeometry();
            using (var gc = endFlag.Open())
            {
                gc.BeginFigure(new Point(right, 1), true);
                gc.LineTo(new Point(right - 6, 5.5));
                gc.LineTo(new Point(right, 10));
                gc.EndFigure(true);
            }
            dc.DrawGeometry(endHot ? NotaPalette.AccentBright : NotaPalette.TextPrimary, null, endFlag);

            foreach (var cut in _cuts)
            {
                if (cut.Frame <= _start || cut.Frame >= _end) continue;
                bool selected = cut.Frame == _selected || cut.Frame == _drag;
                bool hovered = cut.Frame == _hoverMarker;
                double x = X(cut.Frame == _drag ? _candidate : cut.Frame);
                if (x < -8 || x > w + 8) continue;
                var brush = selected || hovered ? NotaPalette.AccentBright
                    : cut.Manual ? NotaPalette.TextPrimary : NotaPalette.TextTertiary;
                dc.DrawLine(new Pen(brush, selected ? 1.8 : hovered ? 1.5 : cut.Manual ? 1.2 : 1.0),
                    new Point(x, 0), new Point(x, h));
                var flag = new RoundedRect(new Rect(x - 3.5, 1, 7, 9), 1.5);
                dc.DrawRectangle(selected || hovered ? NotaPalette.AccentBright
                    : cut.Manual ? NotaPalette.TextPrimary : NotaPalette.TextSecondary, null, flag);
            }

            foreach (var slice in _slices)
            {
                double x0 = Math.Max(0, X(slice.Start)), x1 = Math.Min(w, X(slice.End));
                if (x1 - x0 < 22) continue;
                bool active = slice.Note == _hoverNote || slice.Note == _auditionNote;
                var ink = active ? NotaPalette.AccentBright : NotaPalette.TextPrimary;
                dc.DrawText(SamplerInk.Mono(SamplerModel.NoteName(slice.Note), ink, 7.5), new Point(x0 + (slice.Start > _start ? 6 : 8), 2));
            }

            if (_play >= 0 && _play <= 1)
            {
                double px = X(_play * _frames);
                if (px >= 0 && px <= w) dc.DrawLine(new Pen(NotaPalette.Accent, 1.2), new Point(px, 0), new Point(px, h));
            }

            string leftInfo = "";
            if (_hoverNote >= 0 && _sampleRate > 0)
            {
                var hs = _slices.FirstOrDefault(s => s.Note == _hoverNote);
                if (hs.End > hs.Start)
                    leftInfo = $"{SamplerModel.NoteName(hs.Note)} · {NotaNum.Str(hs.Start / _sampleRate, "0.00")}–{NotaNum.Unit(hs.End / _sampleRate, "0.00", "s")}";
            }
            else if (_slices.Length > 0)
            {
                leftInfo = $"{_slices.Length} · {SamplerModel.NoteName(_slices[0].Note)}–{SamplerModel.NoteName(_slices[^1].Note)}";
            }
            var cornerR = _nav.Zoomed ? new Rect(0, 0, w, h - 7) : rect;
            SamplerInk.Corner(dc, cornerR, NotaGraph.Corner.BottomLeft, leftInfo, NotaPalette.TextSecondary);

            string rightInfo = _nav.Zoomed
                ? $"{NotaNum.Str(1 / _nav.Span, "0.0")}× · {Loc.T("device.sampler.zoom_reset")}"
                : Loc.T("device.sampler.wave_hint");
            SamplerInk.Corner(dc, cornerR, NotaGraph.Corner.BottomRight, rightInfo,
                _nav.Zoomed ? NotaPalette.AccentBright : NotaPalette.TextTertiary);
            _nav.RenderBar(dc, w, h);
        });
    }
}
