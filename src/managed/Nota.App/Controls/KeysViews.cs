// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — the Nota Keys graphs (instrument kind 16):
//
//   KeysPickupView  the Pickup transfer curve — the exact function the engine runs
//                   (KeysModel.PickupRaw) — with the tine's travel drawn over it, a dashed
//                   linear reference and the handle: drag X = Symmetry, Y = Distance (⌥-click
//                   types them, specs/035). L adds
//                   the H1–H8 bars of what the curve does to a sine. For Clav it draws the
//                   string instead, with its two pickups lit by Pickup Position.
//   KeysTremView    the tremolo: the left (graph ink) and right (ink 3) gains scrolling with the
//                   engine's LFO, a playhead and the pan dot it puts the sound at.
//   KeysVoiceGrid   the voice pool: sounding notes in accent, pedal / release tails dim, free
//                   slots dark, the cells past the voice limit darker still.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;

using Nota.Engine;

namespace Nota.App;

internal sealed class KeysPickupView : Control, IMidiLearnRegions, IValueEntryHost
{
    private readonly InstrumentCardEditing _edit;
    private readonly DrawnFrom<int> _drawn;
    private readonly Dictionary<string, int> _idx;
    private readonly ValueGrab _grab;
    private readonly ValueHold _hold = new();

    /// <summary>The mini (S) card's window: no harmonics inset, the readout top-right.</summary>
    public bool Mini { get; init; }

    public event Action? Changed;

    public KeysPickupView(InstrumentCardEditing edit, Dictionary<string, int> idx)
    {
        _edit = edit; _idx = idx; _drawn = new DrawnFrom<int>(edit.Get);
        MinWidth = 120; MinHeight = 60;
        _grab = new ValueGrab(this, () => { InvalidateVisual(); _hold.Close(); });
        Cursor = new Cursor(StandardCursorType.Hand);
        ValueEntry.AttachHost(this);
    }

    // ---- typed entry: the whole plot is the handle (Clav has none) ----
    private ValueField[]? _fields;
    public IReadOnlyList<ValueField> AllFields => Model == 3 ? [] : _fields ??= new[]
    {
        I("sym") is var s and >= 0 ? ValueEntry.InstrumentParam(_edit, s, "sym", "Pickup symmetry", v => NotaNum.F($"{(v - 0.5) * 200:+0;−0;0}\u2009%"), After) : null,
        I("dist") is var d and >= 0 ? ValueEntry.InstrumentParam(_edit, d, "dist", "Pickup distance", NotaNum.Pct, After) : null,
    }.OfType<ValueField>().ToArray();
    private void After() { InvalidateVisual(); Changed?.Invoke(); }
    public IReadOnlyList<ValueField>? FieldsAt(Point p) => AllFields.Count > 0 ? AllFields : null;
    public Rect AnchorOf(ValueField field) => ValueEntry.Near(new Point(Bounds.Width / 2, 0), Bounds.Size);

    public void Refresh() { if (_drawn.Changed()) InvalidateVisual(); }

    private int I(string id) => _idx.TryGetValue(id, out var i) ? i : -1;
    private float G(string id) { int i = I(id); return i >= 0 ? _drawn.Get(i) : 0f; }
    private void Set(string id, double v) { int i = I(id); if (i >= 0) _edit.Set(i, (float)Math.Clamp(v, 0, 1)); }
    private int Model => KeysModel.Index(G("model"), 4);

    // The plot box: X spans −1..1 of displacement, the handle's Y spans Distance 0..1.
    private Rect Plot() => new(8, 8, Math.Max(10, Bounds.Width - 16), Math.Max(10, Bounds.Height - 16));

    public IReadOnlyList<(Rect rect, MidiTarget target, string name)> GetMidiLearnRegions()
    {
        var list = new List<(Rect, MidiTarget, string)>(2);
        var r = Plot();
        if (Model == 3) return list;
        if (_edit.LearnTarget(I("sym")) is { } s) list.Add((new Rect(r.X, r.Y, r.Width / 2, r.Height), s, "Pickup Symmetry"));
        if (_edit.LearnTarget(I("dist")) is { } d) list.Add((new Rect(r.X + r.Width / 2, r.Y, r.Width / 2, r.Height), d, "Pickup Distance"));
        return list;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (Model == 3 || !_grab.Take(e, () => { _hold.PutBack(); After(); })) return;
        _hold.Add(_edit, (I("sym"), "sym"), (I("dist"), "dist"));
        Apply(e.GetPosition(this));
    }
    protected override void OnPointerMoved(PointerEventArgs e) { if (_grab.Held) Apply(e.GetPosition(this)); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _grab.LetGo();

    private void Apply(Point p)
    {
        var r = Plot();
        double sym = Math.Clamp((p.X - (r.X + r.Width / 2)) / (r.Width / 2), -1, 1);
        double dist = Math.Clamp((p.Y - r.Y) / r.Height, 0, 1);
        Set("sym", (sym + 1) / 2);
        Set("dist", dist);
        InvalidateVisual();
        Changed?.Invoke();
    }

    private static FormattedText Mono(string t, IBrush ink, double size = 8)
        => new NotaFormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NotaFonts.Measure, size, ink, NotaTextSize.InCard);

    public override void Render(DrawingContext ctx) => _drawn.Draw(() => Paint(ctx));

    private void Paint(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var frame = new Rect(0, 0, w, h);
        NotaGraph.Window(ctx, frame);
        int model = Model;
        using (ctx.PushClip(new RoundedRect(frame.Deflate(1), NotaGraph.Radius)))
        {
            if (model == 3) RenderString(ctx, frame);
            else RenderCurve(ctx, frame, model);
        }
    }

    private void RenderCurve(DrawingContext ctx, Rect frame, int model)
    {
        var r = Plot();
        double sym = KeysModel.Bipolar(G("sym")), dist = G("dist");
        double norm = KeysModel.PickupNorm(sym, dist, model);
        double cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, sx = r.Width / 2, sy = r.Height / 2 * 0.8;
        Point Pt(double x) => new(cx + x * sx, cy - KeysModel.PickupRaw(x, sym, dist, model) / norm * sy);

        // Grid: quarters + the centre cross.
        for (int i = 1; i < 4; i++)
        {
            double x = r.X + r.Width * i / 4;
            ctx.DrawLine(NotaGraph.GridPen, new Point(x, frame.Y + 1), new Point(x, frame.Bottom - 1));
        }
        ctx.DrawLine(NotaGraph.GridPen, new Point(frame.X + 1, cy), new Point(frame.Right - 1, cy));
        // Linear reference.
        ctx.DrawLine(new Pen(NotaPalette.TextAxis, 1) { DashStyle = new DashStyle(new double[] { 3, 3 }, 0) },
            new Point(cx - sx, cy + sy), new Point(cx + sx, cy - sy));

        // The curve, and the tine's travel at a full-velocity note over it.
        var curve = new StreamGeometry();
        using (var g = curve.Open())
        {
            for (int i = 0; i <= 80; i++) { var p = Pt(-1 + i / 40.0); if (i == 0) g.BeginFigure(p, false); else g.LineTo(p); }
            g.EndFigure(false);
        }
        var travel = new StreamGeometry();
        using (var g = travel.Open())
        {
            for (int i = 0; i <= 40; i++) { var p = Pt(-0.72 + 1.44 * i / 40.0); if (i == 0) g.BeginFigure(p, false); else g.LineTo(p); }
            g.EndFigure(false);
        }
        ctx.DrawGeometry(null, new Pen(NotaPalette.VizInk, NotaGraph.PrimaryWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), curve);
        ctx.DrawGeometry(null, new Pen(NotaPalette.Wash(NotaPalette.VizInk, 0x38), 4.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), travel);

        // The handle: X = symmetry, Y = distance, with its crosshair.
        double hx = cx + sym * sx, hy = r.Y + dist * r.Height;
        var dash = new Pen(_grab.Held ? NotaPalette.Wash(NotaPalette.Accent, 0xA0) : NotaPalette.Wash(NotaPalette.VizInk, 0x60), 1) { DashStyle = new DashStyle(new double[] { 3, 3 }, 0) };
        ctx.DrawLine(dash, new Point(hx, frame.Y + 1), new Point(hx, frame.Bottom - 1));
        ctx.DrawLine(dash, new Point(frame.X + 1, hy), new Point(frame.Right - 1, hy));
        NotaGraph.Node(ctx, new Point(hx, hy), true, _grab.Held ? NotaPalette.AccentBright : null);   // the handle is the value: orange

        // Captions.
        string read = $"sym {(sym >= 0 ? "+" : "−")}{Math.Round(Math.Abs(sym) * 100)}\u2009% · dist {Math.Round(dist * 100)}\u2009%";
        var title = Mono($"Pickup · {KeysModel.ModelNames[model]}", NotaPalette.TextTertiary, NotaGraph.TitleSize);
        var readout = Mono(read, _grab.Held ? NotaPalette.AccentBright : NotaPalette.TextPrimary, NotaGraph.TitleSize);
        if (Mini)
        {
            ctx.DrawText(title, new Point(6, 4));
            ctx.DrawText(readout, new Point(frame.Right - 6 - readout.Width, 4));
            return;
        }
        ctx.DrawText(title, new Point(8, 6));
        ctx.DrawText(readout, new Point(8, 8 + title.Height));

        // H1–H8 of the curve driven by a sine (greys: odd brighter than even, the fundamental dim).
        var mags = KeysModel.Harmonics(sym, dist, model);
        double bw = 6, gap = 3, ih = 44, iw = 8 * bw + 7 * gap + 10;
        var inset = new Rect(frame.Right - iw - 8, frame.Bottom - ih - 6, iw, ih);
        ctx.DrawRectangle(NotaGraph.Ground, NotaGraph.FramePen, new RoundedRect(inset, NotaRadius.SwitchValue));
        ctx.DrawText(NotaGraph.AxisText("H1–H8"), new Point(inset.X + 4, inset.Y + 2));
        for (int k = 0; k < 8; k++)
        {
            double db = 20 * Math.Log10(mags[k] / Math.Max(1e-9, mags[0]) + 1e-9);
            double bh = Math.Max(1, (1 + db / 60) * (ih - 18));
            IBrush ink = k == 0 ? NotaPalette.TextTertiary : k % 2 == 1 ? NotaPalette.VizInk : NotaPalette.TextSecondary;
            double x = inset.X + 5 + k * (bw + gap);
            ctx.DrawRectangle(ink, null, new Rect(x, inset.Bottom - 3 - bh, bw, bh));
        }
    }

    private void RenderString(DrawingContext ctx, Rect frame)
    {
        double x0 = frame.X + 24, x1 = frame.Right - 24, cy = frame.Y + frame.Height * 0.55;
        double amp = frame.Height * 0.2;
        double X(double t) => x0 + t * (x1 - x0);
        ctx.DrawLine(NotaGraph.GridPen, new Point(frame.X + 1, cy), new Point(frame.Right - 1, cy));
        StreamGeometry Shape(double sign)
        {
            var geo = new StreamGeometry();
            using var g = geo.Open();
            for (int i = 0; i <= 48; i++)
            {
                double t = i / 48.0, env = Math.Sin(Math.PI * t) * (1 - 0.65 * Math.Exp(-t * 6));
                var p = new Point(X(t), cy - sign * amp * env * (sign > 0 ? 1 : 0.7));
                if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
            }
            g.EndFigure(false);
            return geo;
        }
        ctx.DrawGeometry(null, new Pen(NotaPalette.VizInk, NotaGraph.PrimaryWidth, lineJoin: PenLineJoin.Round), Shape(1));
        ctx.DrawGeometry(null, new Pen(NotaPalette.TextTertiary, 1.2, lineJoin: PenLineJoin.Round), Shape(-1));
        // Bridge / nut.
        ctx.DrawRectangle(NotaPalette.TextSecondary, null, new Rect(x0 - 3, cy - 8, 3, 16));
        ctx.DrawRectangle(NotaPalette.TextSecondary, null, new Rect(x1, cy - 8, 3, 16));
        // The two pickups.
        int pos = KeysModel.Index(G("pupos"), 3);
        void Pickup(double t, string label, bool lit)
        {
            var rr = new Rect(X(t) - 8, cy + amp + 6, 16, 9);
            ctx.DrawRectangle(lit ? NotaPalette.Accent : NotaPalette.BorderStrong, null, new RoundedRect(rr, NotaRadius.FineValue));
            var ft = NotaGraph.AxisText(label, lit ? NotaPalette.AccentBright : NotaPalette.TextAxis);
            ctx.DrawText(ft, new Point(X(t) - ft.Width / 2, rr.Bottom + 2));
        }
        Pickup(0.2, "Up", pos != 2);
        Pickup(0.34, "Lo", pos != 0);
        var st = Mono(Loc.T("device.keys.string_2_pickups"), NotaPalette.TextTertiary, NotaGraph.TitleSize);
        ctx.DrawText(st, new Point(8, 6));
        var read = Mono(KeysModel.PickupPositions[pos], NotaPalette.TextPrimary, NotaGraph.TitleSize);
        if (Mini) ctx.DrawText(read, new Point(frame.Right - 8 - read.Width, 6));
        else ctx.DrawText(read, new Point(8, 8 + st.Height));
    }
}

internal sealed class KeysTremView : Control
{
    private readonly DrawnFrom<string> _drawn;
    private readonly LivePreview _preview;

    public KeysTremView(Func<string, float> get, Func<float[], InstrumentLfoPreview> read)
    {
        _drawn = new DrawnFrom<string>(get);
        _preview = new LivePreview(read, 97);
        MinHeight = 40;
        MinWidth = 100;
    }

    /// <summary>Draws it again when the tremolo moved or its shape changed.</summary>
    public void Refresh() { if (_preview.Moved(this) || _drawn.Changed()) InvalidateVisual(); }

    public override void Render(DrawingContext ctx) => _drawn.Draw(() => Paint(ctx));

    private void Paint(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var preview = _preview.Read();
        var frame = new Rect(0, 0, w, h);
        NotaGraph.Window(ctx, frame);
        bool on = _drawn.Get("tremon") >= 0.5f, stereo = _drawn.Get("tremmode") >= 0.5f;
        double depth = _drawn.Get("tremdepth") * (on ? 1 : 0.15);
        double barH = 12, cy = (h - barH) / 2 + 2, a = (h - barH) / 2 - 8;
        using (ctx.PushClip(new RoundedRect(frame.Deflate(1), NotaGraph.Radius)))
        {
            ctx.DrawLine(NotaGraph.GridPen, new Point(1, cy), new Point(w - 1, cy));
            StreamGeometry Line(double sign)
            {
                var geo = new StreamGeometry();
                using var g = geo.Open();
                for (int i = 0; i < preview.Count; i++)
                {
                    double t = (double)i / (preview.Count - 1);
                    var pt = new Point(4 + t * (w - 8), cy - sign * _preview.Samples[i] * a * depth);
                    if (i == 0) g.BeginFigure(pt, false); else g.LineTo(pt);
                }
                g.EndFigure(false);
                return geo;
            }
            var ink = on ? NotaPalette.VizInk : NotaPalette.BorderStrong;
            if (preview.Count >= 2)
            {
                if (stereo) ctx.DrawGeometry(null, new Pen(on ? NotaPalette.TextTertiary : NotaPalette.BorderStrong, NotaGraph.SecondaryWidth, lineJoin: PenLineJoin.Round), Line(-1));
                ctx.DrawGeometry(null, new Pen(ink, NotaGraph.PrimaryWidth, lineJoin: PenLineJoin.Round), Line(1));
                double head = 4 + preview.Phase * (w - 8);
                ctx.DrawLine(new Pen(NotaPalette.TextAxis, 1), new Point(head, 2), new Point(head, h - barH - 2));
            }
            ctx.DrawText(NotaGraph.AxisText(stereo ? "L R" : "mono"), new Point(6, 3));

            // Where the sound sits: the pan dot (stereo) or the level (mono) at the playhead.
            double s = preview.Value * depth;
            var bar = new Rect(8, h - barH + 1, w - 16, 6);
            ctx.DrawRectangle(NotaPalette.BgSunken, NotaGraph.FramePen, new RoundedRect(bar, NotaRadius.SwitchValue));
            double pos = stereo && on ? 0.5 + s * 0.5 : 0.5;
            double px = bar.X + pos * bar.Width;
            ctx.DrawEllipse(on ? NotaPalette.VizInk : NotaPalette.TextAxis, null, new Point(px, bar.Y + bar.Height / 2), 3, 3);
        }
    }
}

internal sealed class KeysVoiceGrid : Control
{
    private int _limit = 32, _held, _tail;
    private const int Cols = 16, Rows = 4;

    public KeysVoiceGrid() { Height = Rows * 6 - 1; }

    public void Set(int limit, int held, int tail)
    {
        if (limit == _limit && held == _held && tail == _tail) return;
        _limit = limit; _held = held; _tail = tail;
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double cw = Math.Floor((Bounds.Width + 1) / Cols) - 1;
        if (cw <= 0) return;
        for (int i = 0; i < Cols * Rows; i++)
        {
            int c = i % Cols, r = i / Cols;
            IBrush ink = i >= _limit ? NotaPalette.BgSunken
                : i < _held ? NotaPalette.Accent
                : i < _held + _tail ? NotaPalette.TextTertiary
                : NotaPalette.BorderDefault;
            ctx.DrawRectangle(ink, null, new RoundedRect(new Rect(c * (cw + 1), r * 6, cw, 5), NotaSkin.MapRadius(1)));
        }
    }
}
