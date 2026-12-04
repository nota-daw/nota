// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota EQ-8 (device kind 0) layout constants and upgraded FabFilter-class response graph:
// 10 filter shapes, 6..96 dB/oct + Brickwall slopes, Stereo/M/S/L/R curves, selectable dB scale
// (±3..±30 dB), 256-pt tilted/frozen Pre/Post/Peak/External Sidechain collision analyzers,
// Piano Ruler with semitone snap, Spectrum Grab peak creation, multi-band selection + marquee,
// Shift-fine & Ctrl-Q drag, smart double-click, clickable labels/notes, and typed ValueEntry.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>The EQ-8 parameter layout (mirrors Eq.h) and thin facades into EqMath.</summary>
internal static class Eq8
{
    public const int Bands = 8, PerBand = 5;
    public const int On = 0, TypeF = 1, FreqF = 2, GainF = 3, QF = 4;
    public const int SlopeBase = 40, ChannelBase = 48, ScaleP = 56, OutputP = 57, AutoGainP = 58, AnalyzerP = 59,
        AnaRangeP = 60, AnaPeakP = 61, LabelsP = 62, ViewP = 63, PhaseModeP = 64, LinQualityP = 65,
        GraphRangeP = 66, AnaTiltP = 67, AnaSpeedP = 68, AnaFreezeP = 69, CollisionP = 70, PianoRulerP = 71,
        SoloBandP = 72, AdaptiveQP = 73, CharacterP = 74, ParamCount = 75;
    public const int LowCut = EqMath.LowCut, LowShelf = EqMath.LowShelf, Bell = EqMath.Bell,
        Notch = EqMath.Notch, HighShelf = EqMath.HighShelf, HighCut = EqMath.HighCut,
        BandPass = EqMath.BandPass, TiltShelf = EqMath.TiltShelf, FlatTilt = EqMath.FlatTilt, AllPass = EqMath.AllPass;
    public const int St = EqMath.St, Mid = EqMath.Mid, Side = EqMath.Side, Left = EqMath.Left, Right = EqMath.Right;
    public const int AnaPre = EqMath.AnaPre, AnaPost = EqMath.AnaPost, AnaOff = EqMath.AnaOff;

    // Telemetry (Eq::S_* / kTele / kSpec). `kScope` remains 784 for legacy callers, `kFullScope` reads external SC too.
    public const int S_InPeak = 0, S_OutPeak = 1, S_AutoGain = 2, S_SampleRate = 3, S_Cpu = 4, S_Analysed = 5,
        S_Latency = 6, S_Bands = 7, S_ScValid = 8, S_KeyLive = 9,
        kTele = 16, kSpec = 256, PreAt = kTele, PostAt = kTele + kSpec, PeakAt = kTele + 2 * kSpec,
        ScAt = kTele + 3 * kSpec, kScope = kTele + 3 * kSpec, kFullScope = kTele + 4 * kSpec;
    public const double Fmin = EqMath.Fmin, Fmax = EqMath.Fmax;

    public static readonly string[] RangeSeg = EqMath.RangeSeg;

    public static double RangeDb(int i) => EqMath.AnalyzerFloorDb(i);
    public static bool HasGain(int type) => EqMath.HasGain(type);
    public static bool IsCut(int type) => type is LowCut or HighCut;
    public static int P(int band, int field) => band * PerBand + field;
    public static int SlopeDb(int slope) => EqMath.SlopeDbPerOct(slope);
    public static double FreqToN(double f) => EqMath.FreqToN(f);
    public static double NToFreq(double n) => EqMath.NToFreq(n);
    public static double GainToN(double db, double graphRange = 18) => EqMath.GainToN(db, graphRange);
    public static double NToGain(double n, double graphRange = 18) => EqMath.NToGain(n, graphRange);
    public static string Hz(double f) => EqMath.Hz(f);
    public static string HzShort(double f) => EqMath.HzShort(f);
    public static string Db(double g) => EqMath.Db(g);
    public static IBrush? ChannelInk(int ch, bool bright = false) => EqMath.ChannelInk(ch, bright);
    public static DashStyle? ChannelDash(int ch) => EqMath.ChannelDash(ch);

    public static int Cascade(Span<EqMath.Bq> into, int type, int slope, double sr, double f0, double gDb, double q, bool adaptiveQ = false)
        => EqMath.Cascade(into, type, slope, sr, f0, gDb, q, adaptiveQ);

    public static double MagDb(ReadOnlySpan<EqMath.Bq> secs, int n, double w) => EqMath.BandMagDb(secs, n, w);
}

public sealed class Eq8Curve : Control, IValueEntryHost
{
    private const int Pts = 360;
    private const double NodeD = 13, HitR = 9.5, AxisH = FilterAxis.H;

    private static readonly IPen ZeroPen = new Pen(NotaPalette.TrackOff, 1);
    private static readonly IPen ScPen = new Pen(NotaPalette.Wash(NotaPalette.Rose, 0xA8), 1);
    private static readonly IPen MatchPen = new Pen(NotaPalette.Wash(NotaPalette.TextSecondary, 0x99), 1) { DashStyle = new DashStyle(new[] { 4.0, 3.0 }, 0) };
    private static readonly IPen SelPen = new Pen(NotaPalette.TextSecondary, 1.2) { DashStyle = new DashStyle(new[] { 4.0, 3.0 }, 0) };
    private static readonly IBrush SelFill = NotaPalette.Wash(NotaPalette.Accent, 0x1D);
    private static readonly IPen MainPen = new Pen(NotaPalette.AccentBright, NotaGraph.PrimaryWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IPen OffSelPen = new Pen(NotaPalette.Accent, 1.5);
    private static readonly IPen RingPen = new Pen(NotaPalette.BgSunken, 2);
    private static readonly IPen MarqueePen = new Pen(NotaPalette.Accent, 1) { DashStyle = new DashStyle(new[] { 3.0, 3.0 }, 0) };
    private static readonly IBrush MarqueeFill = NotaPalette.Wash(NotaPalette.Accent, 0x16);

    private readonly IAudioEngine _engine;
    private readonly int _track, _device;
    private int _selected, _drag = -1;
    private readonly HashSet<int> _multi = new();
    private readonly double[] _dragStartFreq = new double[Eq8.Bands];
    private readonly double[] _dragStartGain = new double[Eq8.Bands];
    private readonly double[] _dragStartQ = new double[Eq8.Bands];
    private Point _dragAnchor;
    private bool _dragFine, _dragCtrlQ, _marquee;
    private Point _marqueeStart, _marqueeNow;
    private readonly bool[] _gestFreqB = new bool[Eq8.Bands];
    private readonly bool[] _gestGainB = new bool[Eq8.Bands];
    private readonly bool[] _gestQB = new bool[Eq8.Bands];
    private bool _gestGainAny, _dragUndoOpen;

    private readonly float[] _pre = new float[Eq8.kSpec];
    private readonly float[] _post = new float[Eq8.kSpec];
    private readonly float[] _peak = new float[Eq8.kSpec];
    private readonly float[] _sc = new float[Eq8.kSpec];
    private readonly float[] _tiltBuf1 = new float[Eq8.kSpec];
    private readonly float[] _tiltBuf2 = new float[Eq8.kSpec];
    private readonly float[] _tiltPeak = new float[Eq8.kSpec];
    private readonly float[] _tiltSc = new float[Eq8.kSpec];
    private readonly float[] _tiltMatch = new float[Eq8.kSpec];
    private bool _specOk, _scOk;

    public float[]? MatchOverlaySpec { get; set; }

    private Point? _hoverPos;
    private bool _grabHot;
    private double _grabHz, _grabDb;

    public event Action? SelectionChanged;
    public event Action? Edited;
    public event Action<int>? LabelFocusRequested;
    public Rect Reserved { get; set; }
    public double TopRightReserved { get; set; }
    private readonly Rect[] _labelBox = new Rect[Eq8.Bands];

    public Eq8Curve(IAudioEngine engine, int track, int device)
    {
        ValueEntry.AttachHost(this, menu: false);
        _engine = engine;
        _track = track;
        _device = device;
        Focusable = true;
        ClipToBounds = true;
        MinHeight = 60;
        _selected = -1;
        int firstOn = -1;
        for (int b = 0; b < Eq8.Bands && _selected < 0; b++)
        {
            if (!BandOn(b)) continue;
            if (firstOn < 0) firstOn = b;
            if (!Eq8.HasGain(BandType(b)) || Math.Abs(P(b, Eq8.GainF)) > 0.05f) _selected = b;
        }
        if (_selected < 0) _selected = Math.Max(0, firstOn);
    }

    public int SelectedBand
    {
        get => _selected;
        set
        {
            int v = Math.Clamp(value, 0, Eq8.Bands - 1);
            if (v == _selected && _multi.Count == 0) return;
            _selected = v;
            _multi.Clear();
            SelectionChanged?.Invoke();
            InvalidateVisual();
        }
    }

    public bool IsMultiSelected(int band) => _multi.Contains(band);

    public void SelectBandWithModifier(int band, bool toggleMulti)
    {
        int v = Math.Clamp(band, 0, Eq8.Bands - 1);
        if (!toggleMulti) { SelectedBand = v; return; }
        _multi.Add(_selected);
        if (!_multi.Add(v)) _multi.Remove(v);
        _selected = v;
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public float[]? PreSpectrumSnapshot => _specOk ? _pre : null;
    public (bool Valid, float[] Spec) SidechainSpectrumSnapshot => (_scOk, _sc);

    public void Update(float[] scope, int n)
    {
        _specOk = n >= Eq8.kScope && scope[Eq8.S_Analysed] > 0.5f;
        _scOk = n >= Eq8.kFullScope && scope[Eq8.S_ScValid] > 0.5f;
        if (_specOk)
        {
            Array.Copy(scope, Eq8.PreAt, _pre, 0, Eq8.kSpec);
            Array.Copy(scope, Eq8.PostAt, _post, 0, Eq8.kSpec);
            Array.Copy(scope, Eq8.PeakAt, _peak, 0, Eq8.kSpec);
        }
        if (_scOk) Array.Copy(scope, Eq8.ScAt, _sc, 0, Eq8.kSpec);
        InvalidateVisual();
    }

    private float Pd(int p) => p < _engine.DeviceParamCount(_track, _device) ? _engine.DeviceGetParam(_track, _device, p) : 0f;
    private float P(int band, int field) => _engine.DeviceGetParam(_track, _device, Eq8.P(band, field));
    private void SetP(int band, int field, double v) => SetRaw(Eq8.P(band, field), v);
    private void SetRaw(int p, double v)
    {
        if (p >= _engine.DeviceParamCount(_track, _device)) return;
        float mn = _engine.DeviceParamMin(_track, _device, p), mx = _engine.DeviceParamMax(_track, _device, p);
        _engine.DeviceSetParam(_track, _device, p, (float)Math.Clamp(v, mn, mx));
    }
    private void Gesture(int p, Action edit)
    {
        _engine.BeginAutomationWrite(_track, AutomationTarget.DeviceParam, _device, p, "");
        edit();
        _engine.EndAutomationWrite(_track, AutomationTarget.DeviceParam, _device, p, "");
    }

    private bool BandOn(int b) => P(b, Eq8.On) > 0.5f;
    private int BandType(int b) => Math.Clamp((int)Math.Round(P(b, Eq8.TypeF)), 0, EqMath.NumTypes - 1);
    private int Slope(int b) => Math.Clamp((int)Math.Round(Pd(Eq8.SlopeBase + b)), 0, 8);
    private int Chan(int b) => Math.Clamp((int)Math.Round(Pd(Eq8.ChannelBase + b)), 0, EqMath.NumChannels - 1);
    private double ScaleK => _engine.DeviceParamCount(_track, _device) > Eq8.ScaleP ? Math.Clamp(Pd(Eq8.ScaleP), 0, 200) / 100.0 : 1.0;
    private int AnaMode => _engine.DeviceParamCount(_track, _device) > Eq8.AnalyzerP ? Math.Clamp((int)Math.Round(Pd(Eq8.AnalyzerP)), 0, 2) : Eq8.AnaPost;
    private double AnaRange => _engine.DeviceParamCount(_track, _device) > Eq8.AnaRangeP ? Eq8.RangeDb((int)Math.Round(Pd(Eq8.AnaRangeP))) : 90.0;
    private bool PeakOn => _engine.DeviceParamCount(_track, _device) > Eq8.AnaPeakP && Pd(Eq8.AnaPeakP) >= 0.5f;
    private bool LabelsOn => _engine.DeviceParamCount(_track, _device) <= Eq8.LabelsP || Pd(Eq8.LabelsP) >= 0.5f;
    private double GraphRange => _engine.DeviceParamCount(_track, _device) > Eq8.GraphRangeP ? EqMath.GraphRangeDb((int)Math.Round(Pd(Eq8.GraphRangeP))) : 18.0;
    private double AnaTilt => _engine.DeviceParamCount(_track, _device) > Eq8.AnaTiltP ? EqMath.TiltSlope((int)Math.Round(Pd(Eq8.AnaTiltP))) : 4.5;
    private bool CollisionOn => _engine.DeviceParamCount(_track, _device) <= Eq8.CollisionP || Pd(Eq8.CollisionP) >= 0.5f;
    private bool PianoOn => _engine.DeviceParamCount(_track, _device) > Eq8.PianoRulerP && Pd(Eq8.PianoRulerP) >= 0.5f;
    private int PhaseOf() => _engine.DeviceParamCount(_track, _device) > Eq8.PhaseModeP ? Math.Clamp((int)Math.Round(Pd(Eq8.PhaseModeP)), 0, 2) : 0;
    private int LinQuality => _engine.DeviceParamCount(_track, _device) > Eq8.LinQualityP ? Math.Clamp((int)Math.Round(Pd(Eq8.LinQualityP)), 0, 3) : 1;
    private int SoloIdx => _engine.DeviceParamCount(_track, _device) > Eq8.SoloBandP ? Math.Clamp((int)Math.Round(Pd(Eq8.SoloBandP)), 0, Eq8.Bands) - 1 : -1;
    private bool AdaptiveQOn => _engine.DeviceParamCount(_track, _device) > Eq8.AdaptiveQP && Pd(Eq8.AdaptiveQP) >= 0.5f;
    private string Label(int b) => _engine.EqBandText(_track, _device, b, 0);

    private readonly (bool gain, ValueField[] fields)?[] _bandFields = new (bool, ValueField[])?[Eq8.Bands];
    private ValueField[] BandFields(int b)
    {
        bool g = Eq8.HasGain(BandType(b));
        if (_bandFields[b] is { } c && c.gain == g) return c.fields;
        var fs = EqMath.BandFields(_engine, _track, _device, b, Eq8.P(b, Eq8.FreqF), Eq8.P(b, Eq8.GainF),
            Eq8.P(b, Eq8.QF), g, () => { Edited?.Invoke(); InvalidateVisual(); });
        _bandFields[b] = (g, fs);
        return fs;
    }
    IReadOnlyList<ValueField>? IValueEntryHost.FieldsAt(Point p) => Hit(p) is var b and >= 0 ? BandFields(b) : null;
    Rect IValueEntryHost.AnchorOf(ValueField field)
    {
        for (int b = 0; b < Eq8.Bands; b++)
            if (field.Name.StartsWith(Loc.F("device.eq.band_heading", b + 1) + " ", StringComparison.Ordinal)) return ValueEntry.Near(NodeAt(b), Bounds.Size);
        return default;
    }
    IReadOnlyList<ValueField> IValueEntryHost.AllFields
    {
        get
        {
            var list = new List<ValueField>();
            for (int b = 0; b < Eq8.Bands; b++) if (BandOn(b)) list.AddRange(BandFields(b));
            return list;
        }
    }

    private double PlotH => Math.Max(1, Bounds.Height - AxisH - (PianoOn ? EqGraphOverlay.PianoH : 0));
    private double YOf(double gainDb) => Eq8.GainToN(gainDb, GraphRange) * PlotH;
    private Point NodeAt(int b)
    {
        double w = Math.Max(1, Bounds.Width), g = Eq8.HasGain(BandType(b)) ? P(b, Eq8.GainF) * ScaleK : 0;
        return new(Eq8.FreqToN(P(b, Eq8.FreqF)) * w, YOf(g));
    }
    private double GainAtY(double y)
    {
        double g = Eq8.NToGain(y / PlotH, GraphRange), s = ScaleK;
        return s > 0.01 ? Math.Clamp(g / s, -30, 30) : 0;
    }

    private int Hit(Point p)
    {
        int best = -1; double dBest = HitR * HitR;
        for (int k = 0; k < Eq8.Bands; k++)
        {
            int b = (_selected + k) % Eq8.Bands;
            var n = NodeAt(b);
            double d = (p.X - n.X) * (p.X - n.X) + (p.Y - n.Y) * (p.Y - n.Y);
            if (d <= dBest) { dBest = d; best = b; }
        }
        return best;
    }

    private int HitLabel(Point p)
    {
        if (!LabelsOn) return -1;
        for (int b = 0; b < Eq8.Bands; b++) if (_labelBox[b].Contains(p)) return b;
        return -1;
    }

    private IEnumerable<int> ActiveDragGroup()
    {
        if (_drag < 0) yield break;
        if (_multi.Contains(_drag)) { foreach (var b in _multi) yield return b; yield break; }
        yield return _drag;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        _hoverPos = p;
        if (_drag >= 0)
        {
            double w = Math.Max(1, Bounds.Width);
            bool fine = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            bool ctrlQ = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            double sens = fine ? 0.15 : 1.0;

            if (ctrlQ && EqMath.HasQ(BandType(_drag)))
            {
                double dy = p.Y - _dragAnchor.Y;
                double mult = Math.Exp(-dy / 45.0 * sens);
                foreach (int b in ActiveDragGroup())
                {
                    if (EqMath.HasQ(BandType(b))) SetP(b, Eq8.QF, Math.Clamp(_dragStartQ[b] * mult, 0.025, 40));
                }
            }
            else
            {
                double dxNorm = (p.X - _dragAnchor.X) / w * sens;
                double newF = Eq8.NToFreq(Math.Clamp(Eq8.FreqToN(_dragStartFreq[_drag]) + dxNorm, 0, 1));
                if (PianoOn && !fine) newF = EqMath.SnapToSemitone(newF);
                double appliedDx = Eq8.FreqToN(newF) - Eq8.FreqToN(_dragStartFreq[_drag]);
                foreach (int b in ActiveDragGroup())
                {
                    double nextF = b == _drag
                        ? newF
                        : Eq8.NToFreq(Math.Clamp(Eq8.FreqToN(_dragStartFreq[b]) + appliedDx, 0, 1));
                    SetP(b, Eq8.FreqF, nextF);
                }

                if (_gestGainAny)
                {
                    double dGain = (GainAtY(p.Y) - GainAtY(_dragAnchor.Y)) * sens;
                    foreach (int b in ActiveDragGroup())
                    {
                        if (_gestGainB[b] && Eq8.HasGain(BandType(b))) SetP(b, Eq8.GainF, Math.Clamp(_dragStartGain[b] + dGain, -30, 30));
                    }
                }
            }
            _dragFine = fine;
            _dragCtrlQ = ctrlQ;
            Edited?.Invoke();
            InvalidateVisual();
            return;
        }
        if (_marquee)
        {
            _marqueeNow = p;
            var rect = new Rect(_marqueeStart, _marqueeNow).Normalize();
            _multi.Clear();
            for (int b = 0; b < Eq8.Bands; b++)
                if (BandOn(b) && rect.Contains(NodeAt(b))) _multi.Add(b);
            if (_multi.Count > 0) foreach (int first in _multi) { _selected = first; break; }
            SelectionChanged?.Invoke();
            InvalidateVisual();
            return;
        }

        int h = Hit(p);
        int lb = h < 0 ? HitLabel(p) : -1;
        _grabHot = false;
        if (h < 0 && lb < 0 && _specOk && AnaMode != Eq8.AnaOff && p.Y <= PlotH && FirstFreeBand() >= 0)
        {
            float[] raw = AnaMode == Eq8.AnaPre ? _pre : _post;
            EqGraphOverlay.ApplyTilt(raw, _tiltBuf1, AnaTilt);
            var pk = EqGraphOverlay.FindPeak(_tiltBuf1, p.X / Math.Max(1, Bounds.Width), AnaRange);
            if (pk.Found) { _grabHot = true; _grabHz = pk.Hz; _grabDb = pk.Db; }
        }
        bool onPiano = h < 0 && lb < 0 && PianoOn && p.Y >= PlotH && p.Y <= PlotH + EqGraphOverlay.PianoH;
        Cursor = h >= 0 || lb >= 0 || _grabHot || onPiano ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverPos = null;
        _grabHot = false;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (Nota.App.Input.Keys.Is(e, "edit.delete"))
        {
            var targets = _multi.Count > 0 ? (IEnumerable<int>)_multi : new[] { _selected };
            EqActions.DisableBands(_engine, _track, _device, targets, isDynamic: false);
            Edited?.Invoke();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var p = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;
        int hit = Hit(p);
        if (props.IsRightButtonPressed)
        {
            if (hit >= 0) { SelectedBand = hit; ShowBandMenu(hit); e.Handled = true; }
            return;
        }
        if (!props.IsLeftButtonPressed) return;

        if (hit < 0 && HitLabel(p) is var lb and >= 0)
        {
            if (e.ClickCount == 1) { SelectedBand = lb; LabelFocusRequested?.Invoke(lb); }
            e.Handled = true;
            return;
        }

        if (PianoOn && p.Y >= PlotH && p.Y <= PlotH + EqGraphOverlay.PianoH)
        {
            double clickedF = EqGraphOverlay.PianoHzAt(p, Math.Max(1, Bounds.Width), PlotH);
            Gesture(Eq8.P(_selected, Eq8.FreqF), () => SetP(_selected, Eq8.FreqF, clickedF));
            Edited?.Invoke();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (e.ClickCount == 2)
        {
            if (hit >= 0) Gesture(Eq8.P(hit, Eq8.On), () => SetP(hit, Eq8.On, BandOn(hit) ? 0 : 1));
            else AddBandAt(p);
            Edited?.Invoke(); InvalidateVisual(); e.Handled = true;
            return;
        }

        if (hit < 0)
        {
            if (_grabHot && FirstFreeBand() is var target and >= 0)
            {
                _engine.BeginUndoGroup();
                try
                {
                    Gesture(Eq8.P(target, Eq8.TypeF), () => SetP(target, Eq8.TypeF, Eq8.Bell));
                    Gesture(Eq8.P(target, Eq8.FreqF), () => SetP(target, Eq8.FreqF, _grabHz));
                    Gesture(Eq8.P(target, Eq8.GainF), () => SetP(target, Eq8.GainF, 0));
                    Gesture(Eq8.P(target, Eq8.QF), () => SetP(target, Eq8.QF, 3.5));
                    Gesture(Eq8.SlopeBase + target, () => SetRaw(Eq8.SlopeBase + target, 0));
                    Gesture(Eq8.ChannelBase + target, () => SetRaw(Eq8.ChannelBase + target, Eq8.St));
                    Gesture(Eq8.P(target, Eq8.On), () => SetP(target, Eq8.On, 1));
                }
                finally { _engine.EndUndoGroup(); }
                _grabHot = false;
                SelectedBand = target;
                hit = target;
            }
            else
            {
                _grabHot = false;
                if ((e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) == 0)
                {
                    _multi.Clear();
                    SelectionChanged?.Invoke();
                }
                _marquee = true;
                _marqueeStart = _marqueeNow = p;
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }
        }
        else
        {
            bool multiKey = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0 && _drag < 0;
            if (multiKey && (e.KeyModifiers & KeyModifiers.Shift) != 0)
                SelectBandWithModifier(hit, toggleMulti: true);
            else if (!_multi.Contains(hit))
                SelectedBand = hit;
        }

        _drag = hit;
        _dragAnchor = p;
        for (int b = 0; b < Eq8.Bands; b++)
        {
            _dragStartFreq[b] = P(b, Eq8.FreqF);
            _dragStartGain[b] = P(b, Eq8.GainF);
            _dragStartQ[b] = P(b, Eq8.QF);
        }
        e.Pointer.Capture(this);
        _engine.BeginUndoGroup();
        _dragUndoOpen = true;
        _gestGainAny = false;
        foreach (int b in ActiveDragGroup())
        {
            _gestFreqB[b] = true;
            _engine.BeginAutomationWrite(_track, AutomationTarget.DeviceParam, _device, Eq8.P(b, Eq8.FreqF), "");
            if (Eq8.HasGain(BandType(b)) && ScaleK > 0.01)
            {
                _gestGainB[b] = true;
                _gestGainAny = true;
                _engine.BeginAutomationWrite(_track, AutomationTarget.DeviceParam, _device, Eq8.P(b, Eq8.GainF), "");
            }
            if (EqMath.HasQ(BandType(b)))
            {
                _gestQB[b] = true;
                _engine.BeginAutomationWrite(_track, AutomationTarget.DeviceParam, _device, Eq8.P(b, Eq8.QF), "");
            }
        }
        e.Handled = true;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        EndDrag();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_marquee) { _marquee = false; InvalidateVisual(); }
        EndDrag();
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _marquee = false;
        EndDrag();
        base.OnPointerCaptureLost(e);
    }

    private void EndDrag()
    {
        for (int b = 0; b < Eq8.Bands; b++)
        {
            if (_gestFreqB[b]) { _engine.EndAutomationWrite(_track, AutomationTarget.DeviceParam, _device, Eq8.P(b, Eq8.FreqF), ""); _gestFreqB[b] = false; }
            if (_gestGainB[b]) { _engine.EndAutomationWrite(_track, AutomationTarget.DeviceParam, _device, Eq8.P(b, Eq8.GainF), ""); _gestGainB[b] = false; }
            if (_gestQB[b]) { _engine.EndAutomationWrite(_track, AutomationTarget.DeviceParam, _device, Eq8.P(b, Eq8.QF), ""); _gestQB[b] = false; }
        }
        if (_dragUndoOpen) { _dragUndoOpen = false; _engine.EndUndoGroup(); }
        _drag = -1; _gestGainAny = _dragFine = _dragCtrlQ = false;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        int b = Hit(e.GetPosition(this));
        if (b < 0 || !WheelInput.IsVertical(e)) return;
        if (!_multi.Contains(b)) SelectedBand = b;
        bool fine = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        double mult = WheelInput.ZoomFactor(e.Delta.Y, fine ? 1.03 : 1.15);
        var targets = _multi.Contains(b) ? (IEnumerable<int>)_multi : new[] { b };
        _engine.BeginUndoGroup();
        try
        {
            foreach (int t in targets)
            {
                if (!EqMath.HasQ(BandType(t))) continue;
                double q = Math.Clamp(P(t, Eq8.QF) * mult, 0.025, 40);
                Gesture(Eq8.P(t, Eq8.QF), () => SetP(t, Eq8.QF, q));
            }
        }
        finally { _engine.EndUndoGroup(); }
        Edited?.Invoke(); InvalidateVisual();
        e.Handled = true;
    }

    private int FirstFreeBand()
    {
        for (int b = 0; b < Eq8.Bands; b++) if (!BandOn(b)) return b;
        return -1;
    }

    private void AddBandAt(Point p)
    {
        int free = FirstFreeBand();
        if (free < 0) return;
        double xN = Math.Clamp(p.X / Math.Max(1, Bounds.Width), 0, 1);
        double f = Eq8.NToFreq(xN);
        if (PianoOn) f = EqMath.SnapToSemitone(f);
        double g = GainAtY(p.Y);
        int ty = EqGraphOverlay.SmartTypeAt(xN, g);
        _engine.BeginUndoGroup();
        try
        {
            Gesture(Eq8.P(free, Eq8.TypeF), () => SetP(free, Eq8.TypeF, ty));
            Gesture(Eq8.P(free, Eq8.FreqF), () => SetP(free, Eq8.FreqF, f));
            Gesture(Eq8.P(free, Eq8.GainF), () => SetP(free, Eq8.GainF, Eq8.HasGain(ty) ? g : 0));
            Gesture(Eq8.P(free, Eq8.QF), () => SetP(free, Eq8.QF, 0.71));
            Gesture(Eq8.SlopeBase + free, () => SetRaw(Eq8.SlopeBase + free, 0));
            Gesture(Eq8.ChannelBase + free, () => SetRaw(Eq8.ChannelBase + free, Eq8.St));
            Gesture(Eq8.P(free, Eq8.On), () => SetP(free, Eq8.On, 1));
        }
        finally { _engine.EndUndoGroup(); }
        SelectedBand = free;
    }

    private void ShowBandMenu(int b)
    {
        var fly = new MenuFlyout();
        int curT = BandType(b), curS = Slope(b), curC = Chan(b);
        var typeSub = new MenuItem { Header = Loc.T("device.eq.menu.type") };
        for (int i = 0; i < EqMath.NumTypes; i++)
        {
            int t = i;
            var mi = new MenuItem { Header = EqMath.TypeName(t), ToggleType = MenuItemToggleType.Radio, IsChecked = t == curT };
            mi.Click += (_, _) => { Gesture(Eq8.P(b, Eq8.TypeF), () => SetP(b, Eq8.TypeF, t)); Edited?.Invoke(); InvalidateVisual(); };
            typeSub.Items.Add(mi);
        }
        fly.Items.Add(typeSub);

        if (EqMath.HasSlope(curT))
        {
            var slSub = new MenuItem { Header = Loc.T("device.eq.menu.slope") };
            foreach (int sl in EqMath.SlopesForType(curT))
            {
                int s = sl;
                var mi = new MenuItem { Header = EqMath.SlopeLabel(s), ToggleType = MenuItemToggleType.Radio, IsChecked = s == curS };
                mi.Click += (_, _) => { Gesture(Eq8.SlopeBase + b, () => SetRaw(Eq8.SlopeBase + b, s)); Edited?.Invoke(); InvalidateVisual(); };
                slSub.Items.Add(mi);
            }
            fly.Items.Add(slSub);
        }

        var chSub = new MenuItem { Header = Loc.T("device.eq.menu.channel") };
        for (int i = 0; i < EqMath.NumChannels; i++)
        {
            int ch = i;
            var mi = new MenuItem { Header = EqMath.ChannelName(ch), ToggleType = MenuItemToggleType.Radio, IsChecked = ch == curC };
            mi.Click += (_, _) => { Gesture(Eq8.ChannelBase + b, () => SetRaw(Eq8.ChannelBase + b, ch)); Edited?.Invoke(); InvalidateVisual(); };
            chSub.Items.Add(mi);
        }
        fly.Items.Add(chSub);

        bool canSplit = EqActions.FindFreeBand(_engine, _track, _device, isDynamic: false) >= 0;
        var splitMs = new MenuItem { Header = Loc.T("device.eq.menu.split_ms"), IsEnabled = canSplit };
        if (!canSplit) ToolTip.SetTip(splitMs, Loc.T("device.eq.band_disabled_split"));
        splitMs.Click += (_, _) => { EqActions.SplitBand(_engine, _track, _device, b, Eq8.Mid, Eq8.Side, isDynamic: false); Edited?.Invoke(); InvalidateVisual(); };
        fly.Items.Add(splitMs);

        var splitLr = new MenuItem { Header = Loc.T("device.eq.menu.split_lr"), IsEnabled = canSplit };
        if (!canSplit) ToolTip.SetTip(splitLr, Loc.T("device.eq.band_disabled_split"));
        splitLr.Click += (_, _) => { EqActions.SplitBand(_engine, _track, _device, b, Eq8.Left, Eq8.Right, isDynamic: false); Edited?.Invoke(); InvalidateVisual(); };
        fly.Items.Add(splitLr);

        fly.Items.Add(new Separator());

        var toggle = new MenuItem { Header = BandOn(b) ? Loc.T("device.eq.menu.bypass_band") : Loc.T("device.eq.menu.enable_band") };
        toggle.Click += (_, _) => { Gesture(Eq8.P(b, Eq8.On), () => SetP(b, Eq8.On, BandOn(b) ? 0 : 1)); Edited?.Invoke(); InvalidateVisual(); };
        fly.Items.Add(toggle);

        if (_engine.DeviceParamCount(_track, _device) > Eq8.SoloBandP)
        {
            int curSolo = (int)Math.Round(Pd(Eq8.SoloBandP));
            var solo = new MenuItem { Header = Loc.T("device.eq.menu.solo_band"), ToggleType = MenuItemToggleType.CheckBox, IsChecked = curSolo == b + 1 };
            solo.Click += (_, _) => { Gesture(Eq8.SoloBandP, () => SetRaw(Eq8.SoloBandP, curSolo == b + 1 ? 0 : b + 1)); Edited?.Invoke(); InvalidateVisual(); };
            fly.Items.Add(solo);
        }

        var rst = new MenuItem { Header = Loc.T("device.eq.menu.reset_band") };
        rst.Click += (_, _) => { EqActions.ResetBand(_engine, _track, _device, b, isDynamic: false); Edited?.Invoke(); InvalidateVisual(); };
        fly.Items.Add(rst);

        if (BandOn(b))
        {
            var dis = new MenuItem { Header = Loc.T("device.eq.menu.delete_band") };
            dis.Click += (_, _) => { EqActions.DisableBands(_engine, _track, _device, new[] { b }, isDynamic: false); Edited?.Invoke(); InvalidateVisual(); };
            fly.Items.Add(dis);
        }

        foreach (var tv in ValueEntry.MenuItems(this, BandFields(b)[0])) fly.Items.Add(tv);
        fly.ShowAt(this, true);
    }

    private static NotaFormattedText Text(string s, IBrush ink, double size, bool bold = false, bool mono = true)
        => new NotaFormattedText(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            mono ? (bold ? NotaFonts.MeasureBold : NotaFonts.Measure) : (bold ? NotaFonts.SansSemiBold : NotaFonts.Sans), size, ink);

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, fullH = Bounds.Height - AxisH;
        if (w < 8 || fullH < 8) return;
        bool piano = PianoOn;
        double h = PlotH;
        var frame = new Rect(0, 0, w, fullH);
        var plotRect = new Rect(0, 0, w, h);

        double X(double f) => Eq8.FreqToN(f) * w;
        double Y(double d) => YOf(d);
        double sr = _engine.SampleRate > 0 ? _engine.SampleRate : 44100;
        double gRange = GraphRange;

        Point? pHover = piano ? (_drag >= 0 ? new Point(X(P(_drag, Eq8.FreqF)), h * 0.5) : _hoverPos) : null;
        double? pActive = piano && BandOn(_selected) ? P(_selected, Eq8.FreqF) : null;
        EqGraphOverlay.RenderWindow(ctx, frame, h, piano, pHover, pActive, () =>
        {
            double[] gridDb = EqGraphOverlay.DrawGrid(ctx, w, h, gRange, piano, X, Y, ZeroPen);

            // Analyzer spectra + Tilt + Sidechain Collision overlay + Peak Hold
            int ana = AnaMode;
            double anaR = AnaRange, tilt = AnaTilt;
            if (_specOk && ana != Eq8.AnaOff)
            {
                EqGraphOverlay.ApplyTilt(_pre, _tiltBuf1, tilt);
                if (ana == Eq8.AnaPre) SpectrumFill.Draw(ctx, _tiltBuf1, w, h, anaR);
                else
                {
                    EqGraphOverlay.ApplyTilt(_post, _tiltBuf2, tilt);
                    SpectrumFill.Line(ctx, _tiltBuf1, w, h, anaR, SpectrumFill.PrePen);
                    SpectrumFill.Draw(ctx, _tiltBuf2, w, h, anaR);
                }
                if (PeakOn)
                {
                    EqGraphOverlay.ApplyTilt(_peak, _tiltPeak, tilt);
                    SpectrumFill.Line(ctx, _tiltPeak, w, h, anaR, SpectrumFill.PeakPen);
                }
                if (_scOk && CollisionOn)
                {
                    EqGraphOverlay.ApplyTilt(_sc, _tiltSc, tilt);
                    float[] cmp = ana == Eq8.AnaPre ? _tiltBuf1 : _tiltBuf2;
                    EqGraphOverlay.DrawCollision(ctx, cmp, _tiltSc, w, h, anaR);
                    SpectrumFill.Line(ctx, _tiltSc, w, h, anaR, ScPen);
                }
                if (MatchOverlaySpec is { Length: >= Eq8.kSpec } mSpec)
                {
                    EqGraphOverlay.ApplyTilt(mSpec, _tiltMatch, tilt);
                    SpectrumFill.Line(ctx, _tiltMatch, w, h, anaR, MatchPen);
                }
            }

            int solo = SoloIdx;
            // Band cascades & stereo/mid/side curves
            double sc = ScaleK;
            int phase = PhaseOf();
            bool adapt = AdaptiveQOn, linBrick = phase == 2;
            double evalSr = phase == 1 ? sr * 2.0 : sr;
            int linQual = LinQuality;
            const int maxSec = EqMath.MaxSections;
            var secs = new EqMath.Bq[Eq8.Bands * maxSec];
            var nSec = new int[Eq8.Bands];
            var tyB = new int[Eq8.Bands];
            var slB = new int[Eq8.Bands];
            var ch = new int[Eq8.Bands];
            bool hasStereo = false, hasMid = false, hasSide = false, hasLeft = false, hasRight = false;
            for (int b = 0; b < Eq8.Bands; b++)
            {
                int ty = BandType(b), sl = Slope(b);
                tyB[b] = ty; slB[b] = sl;
                nSec[b] = Eq8.Cascade(secs.AsSpan(b * maxSec, maxSec), ty, sl, evalSr, P(b, Eq8.FreqF), P(b, Eq8.GainF) * sc, P(b, Eq8.QF), adapt);
                ch[b] = Chan(b);
                if (solo >= 0 ? b == solo : BandOn(b))
                {
                    switch (ch[b])
                    {
                        case Eq8.Mid: hasMid = true; break;
                        case Eq8.Side: hasSide = true; break;
                        case Eq8.Left: hasLeft = true; break;
                        case Eq8.Right: hasRight = true; break;
                        default: hasStereo = true; break;
                    }
                }
            }
            bool anyChanSplit = hasMid || hasSide || hasLeft || hasRight;
            int selBand = _selected;
            double EvalBand(int b, double fPt, double wv)
            {
                if (linBrick && slB[b] == 8 && tyB[b] is Eq8.LowCut or Eq8.HighCut)
                    return EqMath.LinearPhaseBrickwallDb(tyB[b] == Eq8.LowCut, P(b, Eq8.FreqF), sr, linQual, fPt);
                return Eq8.MagDb(secs.AsSpan(b * maxSec, maxSec), nSec[b], wv);
            }

            var gm = new StreamGeometry(); var gf = new StreamGeometry();
            var gMid = hasMid ? new StreamGeometry() : null;
            var gSide = hasSide ? new StreamGeometry() : null;
            var gLeft = hasLeft ? new StreamGeometry() : null;
            var gRight = hasRight ? new StreamGeometry() : null;
            var gx = new StreamGeometry(); var gxf = new StreamGeometry();
            double y0 = Y(0);
            using (var cm = gm.Open()) using (var cf = gf.Open())
            using (var cmid = gMid?.Open()) using (var cside = gSide?.Open())
            using (var cleft = gLeft?.Open()) using (var cright = gRight?.Open())
            using (var cx = gx.Open()) using (var cxf = gxf.Open())
            {
                for (int i = 0; i < Pts; i++)
                {
                    double n = i / (double)(Pts - 1), x = n * w, fPt = Eq8.NToFreq(n), wv = 2 * Math.PI * fPt / evalSr;
                    double st = 0, mid = 0, side = 0, left = 0, right = 0;
                    for (int b = 0; b < Eq8.Bands; b++)
                    {
                        if (solo >= 0 ? b != solo : !BandOn(b)) continue;
                        double v = EvalBand(b, fPt, wv);
                        switch (ch[b])
                        {
                            case Eq8.Mid: mid += v; break;
                            case Eq8.Side: side += v; break;
                            case Eq8.Left: left += v; break;
                            case Eq8.Right: right += v; break;
                            default: st += v; break;
                        }
                    }
                    double fillDb = hasStereo || !anyChanSplit ? st : (hasMid ? st + mid : hasLeft ? st + left : hasRight ? st + right : st + side);
                    double selV = EvalBand(selBand, fPt, wv);
                    var pm = new Point(x, Math.Clamp(Y(st), -2, h + 2));
                    var pFill = new Point(x, Math.Clamp(Y(fillDb), -2, h + 2));
                    var px = new Point(x, Math.Clamp(Y(selV), -2, h + 2));
                    if (i == 0)
                    {
                        cm.BeginFigure(pm, false); cf.BeginFigure(new Point(x, y0), true);
                        cmid?.BeginFigure(new Point(x, Math.Clamp(Y(st + mid), -2, h + 2)), false);
                        cside?.BeginFigure(new Point(x, Math.Clamp(Y(st + side), -2, h + 2)), false);
                        cleft?.BeginFigure(new Point(x, Math.Clamp(Y(st + left), -2, h + 2)), false);
                        cright?.BeginFigure(new Point(x, Math.Clamp(Y(st + right), -2, h + 2)), false);
                        cx.BeginFigure(px, false); cxf.BeginFigure(new Point(x, y0), true);
                    }
                    else
                    {
                        cm.LineTo(pm);
                        cmid?.LineTo(new Point(x, Math.Clamp(Y(st + mid), -2, h + 2)));
                        cside?.LineTo(new Point(x, Math.Clamp(Y(st + side), -2, h + 2)));
                        cleft?.LineTo(new Point(x, Math.Clamp(Y(st + left), -2, h + 2)));
                        cright?.LineTo(new Point(x, Math.Clamp(Y(st + right), -2, h + 2)));
                        cx.LineTo(px);
                    }
                    cf.LineTo(pFill); cxf.LineTo(px);
                }
                cf.LineTo(new Point(w, y0)); cf.EndFigure(true);
                cxf.LineTo(new Point(w, y0)); cxf.EndFigure(true);
            }
            ctx.DrawGeometry(FilterAxis.ResponseFill, null, gf);
            if (BandOn(selBand) && (solo < 0 || solo == selBand))
            {
                var chSel = Eq8.ChannelInk(ch[selBand], bright: true);
                var sFill = chSel is SolidColorBrush cb ? NotaPalette.Wash(cb, 0x24) : SelFill;
                var sPen = chSel is not null ? new Pen(chSel, 1.2, new DashStyle(new[] { 4.0, 3.0 }, 0)) : SelPen;
                ctx.DrawGeometry(sFill, null, gxf);
                ctx.DrawGeometry(null, sPen, gx);
            }
            if (hasStereo || !anyChanSplit) ctx.DrawGeometry(null, MainPen, gm);
            if (gMid is not null) ctx.DrawGeometry(null, EqGraphOverlay.ChannelCurvePen(Eq8.Mid), gMid);
            if (gSide is not null) ctx.DrawGeometry(null, EqGraphOverlay.ChannelCurvePen(Eq8.Side), gSide);
            if (gLeft is not null) ctx.DrawGeometry(null, EqGraphOverlay.ChannelCurvePen(Eq8.Left), gLeft);
            if (gRight is not null) ctx.DrawGeometry(null, EqGraphOverlay.ChannelCurvePen(Eq8.Right), gRight);

            bool hasMatchLegend = MatchOverlaySpec is { Length: >= Eq8.kSpec } && ana != Eq8.AnaOff;
            EqGraphOverlay.DrawChannelLegend(ctx, w - Math.Max(5, TopRightReserved), hasStereo, hasMid, hasSide, hasLeft, hasRight, hasMatchLegend);

            // Marquee rectangle
            if (_marquee)
            {
                var mr = new Rect(_marqueeStart, _marqueeNow).Normalize();
                ctx.DrawRectangle(MarqueeFill, MarqueePen, mr);
            }

            // Spectrum Grab handle when hovered near a peak
            if (_grabHot && _drag < 0)
            {
                double gy = Math.Clamp(-_grabDb / anaR, 0.04, 0.96) * h;
                string note = PianoOn ? $" · {EqMath.NoteLabel(_grabHz)}" : "";
                EqGraphOverlay.DrawSpectrumGrabHandle(ctx, X(_grabHz), gy, $"{Eq8.Hz(_grabHz)}{note}");
            }

            // Nodes
            for (int k = 1; k <= Eq8.Bands; k++)
            {
                int b = (selBand + k) % Eq8.Bands;
                bool bOn = BandOn(b), isSel = b == selBand || _multi.Contains(b), dimmed = solo >= 0 && b != solo;
                var c = NodeAt(b);
                var chInk = Eq8.ChannelInk(ch[b], isSel);
                IBrush fill = !bOn || dimmed ? NotaPalette.BorderStrong : isSel ? NotaPalette.Accent : chInk ?? NotaPalette.VizInk;
                IBrush num = bOn && !dimmed && fill is SolidColorBrush f ? NotaPalette.InkOn(f) : isSel ? NotaPalette.AccentBright : NotaPalette.TextTertiary;
                double r = NodeD / 2;
                if (isSel && _drag == b) ctx.DrawEllipse(NotaPalette.Wash(NotaPalette.Accent, 0x40), null, c, r + 5, r + 5);
                ctx.DrawEllipse(fill, RingPen, c, r + 1, r + 1);
                if ((!bOn || dimmed) && isSel) ctx.DrawEllipse(null, OffSelPen, c, r, r);
                else if (bOn && !dimmed && ch[b] != Eq8.St && chInk is { } ring)
                    ctx.DrawEllipse(null, new Pen(ring, isSel ? 1.5 : 1.0, Eq8.ChannelDash(ch[b])), c, r + 2.5, r + 2.5);
                var t = Text(NotaNum.F($"{b + 1}"), num, 8.5, bold: true);
                ctx.DrawText(t, new Point(c.X - t.Width / 2, c.Y - t.Height / 2));
            }

            FilterAxis.DbMarks(ctx, plotRect, Y, default, gridDb);
            if (LabelsOn)
                EqGraphOverlay.DrawBandLabels(ctx, w, h, NodeD, Reserved, selBand, _labelBox, BandOn, NodeAt, Label);
            else
                Array.Clear(_labelBox);
            if (_hoverPos is { } hov && hov.X >= 0 && hov.X <= w && hov.Y >= 0 && hov.Y <= fullH)
            {
                bool inPlot = hov.Y <= h;
                double hovHz = piano && !inPlot ? EqGraphOverlay.PianoHzAt(hov, w, h) : Eq8.NToFreq(hov.X / Math.Max(1, w));
                double? hovDb = inPlot ? Math.Clamp(Eq8.NToGain(hov.Y / Math.Max(1, h), gRange), -gRange, gRange) : null;
                EqGraphOverlay.DrawHoverReadout(ctx, w, h, hovHz, hovDb, piano);
            }
        });

        FilterAxis.Draw(ctx, frame, w, X, Eq8.Fmin, Eq8.Fmax);
    }
}
