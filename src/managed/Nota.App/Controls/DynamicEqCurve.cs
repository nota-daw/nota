// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Dynamic EQ-8 (device kind 13) layout constants and FabFilter Pro-Q-class response graph:
// shared 10-shape Vicanek filter bank, 6..96 dB/oct + Brickwall, Stereo/M/S/L/R curves,
// live dynamic response + static dashed curve + dynamic range halos & whiskers, threshold markers,
// Alt+wheel / Ctrl+drag Q / Shift-fine drag, Piano Ruler + Spectrum Grab + 256-pt Pre/Post/Sc Collision.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>The Dynamic EQ-8 parameter layout (mirrors DynamicEq.h) and thin facades into EqMath.</summary>
internal static class DynEq
{
    public const int Bands = 8, PerBand = 10;
    public const int On = 0, TypeF = 1, FreqF = 2, GainF = 3, QF = 4, ModeF = 5, ThrF = 6, RangeF = 7, AtkF = 8, RelF = 9;
    public const int OutputP = 80, SidechainP = 81, SoloP = 82, DynamicsP = 83, KeyBase = 84, ViewP = 92,
        SlopeBase = 93, ChannelBase = 101, AutoThreshBase = 109, KneeBase = 117,
        AnalyzerP = 125, AnaRangeP = 126, AnaPeakP = 127, AnaTiltP = 128, AnaFreezeP = 129,
        CollisionP = 130, GraphRangeP = 131, PianoRulerP = 132, LabelsP = 133, PhaseModeP = 134,
        LookaheadP = 135, AnaSpeedP = 136, ParamCount = 137;

    public const int LowCut = EqMath.LowCut, LowShelf = EqMath.LowShelf, Bell = EqMath.Bell,
        Notch = EqMath.Notch, HighShelf = EqMath.HighShelf, HighCut = EqMath.HighCut,
        BandPass = EqMath.BandPass, TiltShelf = EqMath.TiltShelf, FlatTilt = EqMath.FlatTilt, AllPass = EqMath.AllPass;
    public const int St = EqMath.St, Mid = EqMath.Mid, Side = EqMath.Side, Left = EqMath.Left, Right = EqMath.Right;
    public const int Static = 0, Duck = 1, Lift = 2;

    // Telemetry (DynamicEq::S_* / kTele / kSpec). `kScope` = 128 legacy; `kExtendedScope` = 1056 full 256-pt Pre/Post/Peak/Sc.
    public const int S_Gain = 0, S_Level = 8, S_SampleRate = 16, S_Cpu = 17, S_Analysed = 18, S_InPeak = 19,
        S_OutPeak = 20, S_KeyLive = 21, S_Bands = 22, S_Latency = 23, S_ScValid = 24,
        kTele = 32, kSpec = 96, kSpecFull = 256, kScope = kTele + kSpec,
        PreAt = kTele, PostAt = kTele + kSpecFull, PeakAt = kTele + 2 * kSpecFull, ScAt = kTele + 3 * kSpecFull,
        kExtendedScope = kTele + 4 * kSpecFull;
    public const double Fmin = EqMath.Fmin, Fmax = EqMath.Fmax;

    public static readonly string[] ModeNames = { "Static", "Duck", "Lift" };

    public static bool HasGain(int type) => EqMath.HasGain(type);
    public static int P(int band, int field) => band * PerBand + field;

    public static ValueField[] BandFields(IAudioEngine e, int track, int device, int band, int freqP, int gainP, int qP, bool hasGain, Action after)
        => EqMath.BandFields(e, track, device, band, freqP, gainP, qP, hasGain, after);

    public static double FreqToN(double f) => EqMath.FreqToN(f);
    public static double NToFreq(double n) => EqMath.NToFreq(n);
    public static double GainToN(double db, double range = 18) => EqMath.GainToN(db, range);
    public static double NToGain(double n, double range = 18) => EqMath.NToGain(n, range);
    public static string Hz(double f) => EqMath.Hz(f);
    public static string HzShort(double f) => EqMath.HzShort(f);
    public static string Db(double g) => EqMath.Db(g);
    public static string Ms(double v) => EqMath.Ms(v);
}

public sealed class DynamicEqCurve : Control, IValueEntryHost
{
    private const int Pts = 360;
    private const double NodeD = 13, HitR = 9.5, AxisH = FilterAxis.H;

    private static readonly IPen ZeroPen = new Pen(NotaPalette.TrackOff, 1);
    private static readonly IPen ScPen = new Pen(NotaPalette.Wash(NotaPalette.Rose, 0xA8), 1);
    private static readonly IPen SelPen = new Pen(NotaPalette.TextSecondary, 1.2) { DashStyle = new DashStyle(new[] { 4.0, 3.0 }, 0) };
    private static readonly IBrush SelFill = NotaPalette.Wash(NotaPalette.Accent, 0x1D);
    private static readonly IPen MainPen = new Pen(NotaPalette.AccentBright, NotaGraph.PrimaryWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IPen StaticPen = new Pen(NotaPalette.TextTertiary, 1.2) { DashStyle = new DashStyle(new[] { 3.0, 3.0 }, 0) };
    private static readonly IPen OffSelPen = new Pen(NotaPalette.Accent, 1.5);
    private static readonly IPen RingPen = new Pen(NotaPalette.BgSunken, 2);
    private static readonly IPen MarqueePen = new Pen(NotaPalette.Accent, 1) { DashStyle = new DashStyle(new[] { 3.0, 3.0 }, 0) };
    private static readonly IBrush MarqueeFill = NotaPalette.Wash(NotaPalette.Accent, 0x16);

    private readonly IAudioEngine _engine;
    private readonly int _track, _device;
    private int _selected, _drag = -1;
    private readonly HashSet<int> _multi = new();
    private readonly double[] _dragStartFreq = new double[DynEq.Bands];
    private readonly double[] _dragStartGain = new double[DynEq.Bands];
    private readonly double[] _dragStartQ = new double[DynEq.Bands];
    private double _dragStartRange;
    private int _dragRange = -1, _hoverRangeHandle = -1;
    private Point _dragAnchor;
    private bool _dragFine, _dragCtrlQ, _marquee;
    private Point _marqueeStart, _marqueeNow;
    private readonly bool[] _gestFreqB = new bool[DynEq.Bands];
    private readonly bool[] _gestGainB = new bool[DynEq.Bands];
    private readonly bool[] _gestQB = new bool[DynEq.Bands];
    private bool _gestGainAny, _gestRange, _gestRangeMode, _dragUndoOpen;

    private readonly float[] _gr = new float[DynEq.Bands];
    private readonly float[] _lvl = new float[DynEq.Bands];
    private readonly float[] _pre = new float[DynEq.kSpecFull];
    private readonly float[] _post = new float[DynEq.kSpecFull];
    private readonly float[] _peak = new float[DynEq.kSpecFull];
    private readonly float[] _sc = new float[DynEq.kSpecFull];
    private readonly float[] _tilt1 = new float[DynEq.kSpecFull];
    private readonly float[] _tilt2 = new float[DynEq.kSpecFull];
    private readonly float[] _tiltPeak = new float[DynEq.kSpecFull];
    private readonly float[] _tiltSc = new float[DynEq.kSpecFull];
    private bool _specOk, _scOk;

    private Point? _hoverPos;
    private bool _grabHot;
    private double _grabHz, _grabDb;

    public event Action? SelectionChanged;
    public event Action? Edited;
    public event Action<int>? LabelFocusRequested;
    public Rect Reserved { get; set; }
    public double TopRightReserved { get; set; }
    private readonly Rect[] _labelBox = new Rect[DynEq.Bands];

    public DynamicEqCurve(IAudioEngine engine, int track, int device)
    {
        ValueEntry.AttachHost(this, menu: false);
        _engine = engine;
        _track = track;
        _device = device;
        Focusable = true;
        ClipToBounds = true;
        MinHeight = 60;
        Array.Fill(_lvl, -120f);
        _selected = -1;
        for (int b = 0; b < DynEq.Bands && _selected < 0; b++)
            if (BandOn(b) && DynEq.HasGain(BandType(b))) _selected = b;
        if (_selected < 0) _selected = 0;
    }

    public int SelectedBand
    {
        get => _selected;
        set
        {
            int v = Math.Clamp(value, 0, DynEq.Bands - 1);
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
        int v = Math.Clamp(band, 0, DynEq.Bands - 1);
        if (!toggleMulti) { SelectedBand = v; return; }
        _multi.Add(_selected);
        if (!_multi.Add(v)) _multi.Remove(v);
        _selected = v;
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    public void Update(float[] scope, int n)
    {
        if (n >= DynEq.S_Bands)
        {
            for (int b = 0; b < DynEq.Bands; b++) { _gr[b] = scope[DynEq.S_Gain + b]; _lvl[b] = scope[DynEq.S_Level + b]; }
        }
        _specOk = n >= DynEq.kScope && scope[DynEq.S_Analysed] > 0.5f;
        _scOk = n >= DynEq.kExtendedScope && scope[DynEq.S_ScValid] > 0.5f;
        if (_specOk && n >= DynEq.kExtendedScope)
        {
            Array.Copy(scope, DynEq.PreAt, _pre, 0, DynEq.kSpecFull);
            Array.Copy(scope, DynEq.PostAt, _post, 0, DynEq.kSpecFull);
            Array.Copy(scope, DynEq.PeakAt, _peak, 0, DynEq.kSpecFull);
            if (_scOk) Array.Copy(scope, DynEq.ScAt, _sc, 0, DynEq.kSpecFull);
        }
        else if (_specOk)
        {
            for (int i = 0; i < DynEq.kSpecFull; i++)
            {
                int k = Math.Clamp((i * (DynEq.kSpec - 1)) / (DynEq.kSpecFull - 1), 0, DynEq.kSpec - 1);
                _post[i] = _pre[i] = _peak[i] = scope[DynEq.kTele + k];
            }
        }
        InvalidateVisual();
    }

    public float Gr(int band) => _gr[band];
    public float Level(int band) => _lvl[band];

    private float Pd(int p) => p < _engine.DeviceParamCount(_track, _device) ? _engine.DeviceGetParam(_track, _device, p) : 0f;
    private float P(int band, int field) => _engine.DeviceGetParam(_track, _device, DynEq.P(band, field));
    private void SetP(int band, int field, double v) => SetRaw(DynEq.P(band, field), v);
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

    private bool BandOn(int b) => P(b, DynEq.On) > 0.5f;
    private int BandType(int b) => Math.Clamp((int)Math.Round(P(b, DynEq.TypeF)), 0, EqMath.NumTypes - 1);
    private int Slope(int b) => Math.Clamp((int)Math.Round(Pd(DynEq.SlopeBase + b)), 0, 8);
    private int Chan(int b) => Math.Clamp((int)Math.Round(Pd(DynEq.ChannelBase + b)), 0, EqMath.NumChannels - 1);
    private int ModeOf(int b) => Math.Clamp((int)Math.Round(P(b, DynEq.ModeF)), 0, 2);
    private int PhaseOf() => _engine.DeviceParamCount(_track, _device) > DynEq.PhaseModeP ? Math.Clamp((int)Math.Round(Pd(DynEq.PhaseModeP)), 0, 1) : 0;
    private bool DynMaster => Pd(DynEq.DynamicsP) >= 0.5f;
    private bool IsDyn(int b) => DynMaster && BandOn(b) && DynEq.HasGain(BandType(b)) && ModeOf(b) != DynEq.Static;
    private int Solo => Math.Clamp((int)Math.Round(Pd(DynEq.SoloP)), 0, DynEq.Bands) - 1;
    private int AnaMode => _engine.DeviceParamCount(_track, _device) > DynEq.AnalyzerP ? Math.Clamp((int)Math.Round(Pd(DynEq.AnalyzerP)), 0, 2) : EqMath.AnaPost;
    private double AnaRange => _engine.DeviceParamCount(_track, _device) > DynEq.AnaRangeP ? EqMath.AnalyzerFloorDb((int)Math.Round(Pd(DynEq.AnaRangeP))) : 90.0;
    private bool PeakOn => _engine.DeviceParamCount(_track, _device) > DynEq.AnaPeakP && Pd(DynEq.AnaPeakP) >= 0.5f;
    private bool LabelsOn => _engine.DeviceParamCount(_track, _device) <= DynEq.LabelsP || Pd(DynEq.LabelsP) >= 0.5f;
    private double GraphRange => _engine.DeviceParamCount(_track, _device) > DynEq.GraphRangeP ? EqMath.GraphRangeDb((int)Math.Round(Pd(DynEq.GraphRangeP))) : 18.0;
    private double AnaTilt => _engine.DeviceParamCount(_track, _device) > DynEq.AnaTiltP ? EqMath.TiltSlope((int)Math.Round(Pd(DynEq.AnaTiltP))) : 4.5;
    private bool CollisionOn => _engine.DeviceParamCount(_track, _device) <= DynEq.CollisionP || Pd(DynEq.CollisionP) >= 0.5f;
    private bool PianoOn => _engine.DeviceParamCount(_track, _device) > DynEq.PianoRulerP && Pd(DynEq.PianoRulerP) >= 0.5f;
    private string Label(int b) => _engine.EqBandText(_track, _device, b, 0);

    private readonly (bool gain, ValueField[] fields)?[] _bandFields = new (bool, ValueField[])?[DynEq.Bands];
    private ValueField[] BandFields(int b)
    {
        bool g = DynEq.HasGain(BandType(b));
        if (_bandFields[b] is { } c && c.gain == g) return c.fields;
        var fs = DynEq.BandFields(_engine, _track, _device, b, DynEq.P(b, DynEq.FreqF), DynEq.P(b, DynEq.GainF),
            DynEq.P(b, DynEq.QF), g, () => { Edited?.Invoke(); InvalidateVisual(); });
        _bandFields[b] = (g, fs);
        return fs;
    }
    IReadOnlyList<ValueField>? IValueEntryHost.FieldsAt(Point p) => Hit(p) is var b and >= 0 ? BandFields(b) : null;
    Rect IValueEntryHost.AnchorOf(ValueField field)
    {
        for (int b = 0; b < DynEq.Bands; b++)
            if (field.Name.StartsWith(Loc.F("device.eq.band_heading", b + 1) + " ", StringComparison.Ordinal)) return ValueEntry.Near(NodeAt(b), Bounds.Size);
        return default;
    }
    IReadOnlyList<ValueField> IValueEntryHost.AllFields
    {
        get
        {
            var list = new List<ValueField>();
            for (int b = 0; b < DynEq.Bands; b++) if (BandOn(b)) list.AddRange(BandFields(b));
            return list;
        }
    }

    private double PlotH => Math.Max(1, Bounds.Height - AxisH - (PianoOn ? EqGraphOverlay.PianoH : 0));
    private double YOf(double gainDb) => DynEq.GainToN(gainDb, GraphRange) * PlotH;
    private Point NodeAt(int b)
    {
        double w = Math.Max(1, Bounds.Width), g = DynEq.HasGain(BandType(b)) ? P(b, DynEq.GainF) : 0;
        return new(DynEq.FreqToN(P(b, DynEq.FreqF)) * w, YOf(g));
    }

    private int Hit(Point p)
    {
        int best = -1; double dBest = HitR * HitR;
        for (int k = 0; k < DynEq.Bands; k++)
        {
            int b = (_selected + k) % DynEq.Bands;
            var n = NodeAt(b);
            double d = (p.X - n.X) * (p.X - n.X) + (p.Y - n.Y) * (p.Y - n.Y);
            if (d <= dBest) { dBest = d; best = b; }
        }
        return best;
    }

    private int HitLabel(Point p)
    {
        if (!LabelsOn) return -1;
        for (int b = 0; b < DynEq.Bands; b++) if (_labelBox[b].Contains(p)) return b;
        return -1;
    }

    private int HitRangeHandle(Point p)
    {
        double h = PlotH, rSq = 8.0 * 8.0;
        int best = -1;
        for (int k = 0; k < DynEq.Bands; k++)
        {
            int b = (_selected + k) % DynEq.Bands;
            if (!IsDyn(b)) continue;
            var c = NodeAt(b);
            double yEnd = Math.Clamp(YOf(P(b, DynEq.GainF) + P(b, DynEq.RangeF)), 2, h - 2);
            double d = (p.X - c.X) * (p.X - c.X) + (p.Y - yEnd) * (p.Y - yEnd);
            if (d <= rSq) { rSq = d; best = b; }
        }
        return best;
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
        if (_dragRange >= 0)
        {
            bool fine = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            double sens = fine ? 0.15 : 1.0;
            double dRng = (DynEq.NToGain(p.Y / PlotH, GraphRange) - DynEq.NToGain(_dragAnchor.Y / PlotH, GraphRange)) * sens;
            double nextRng = Math.Clamp(_dragStartRange + dRng, -30, 30);
            if (ModeOf(_dragRange) == DynEq.Static && Math.Abs(p.Y - _dragAnchor.Y) > 3)
            {
                int targetMode = dRng < 0 ? DynEq.Duck : DynEq.Lift;
                if (!_gestRangeMode)
                {
                    _gestRangeMode = true;
                    _engine.BeginAutomationWrite(_track, AutomationTarget.DeviceParam, _device, DynEq.P(_dragRange, DynEq.ModeF), "");
                }
                SetRaw(DynEq.P(_dragRange, DynEq.ModeF), targetMode);
            }
            SetP(_dragRange, DynEq.RangeF, nextRng);
            _dragFine = fine;
            Edited?.Invoke();
            InvalidateVisual();
            return;
        }
        if (_drag >= 0)
        {
            double w = Math.Max(1, Bounds.Width), gR = GraphRange;
            bool fine = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            bool ctrlQ = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            double sens = fine ? 0.15 : 1.0;

            if (ctrlQ && EqMath.HasQ(BandType(_drag)))
            {
                double dy = p.Y - _dragAnchor.Y;
                double mult = Math.Exp(-dy / 45.0 * sens);
                foreach (int b in ActiveDragGroup())
                {
                    if (EqMath.HasQ(BandType(b))) SetP(b, DynEq.QF, Math.Clamp(_dragStartQ[b] * mult, 0.025, 40));
                }
            }
            else
            {
                double dxNorm = (p.X - _dragAnchor.X) / w * sens;
                double newF = DynEq.NToFreq(Math.Clamp(DynEq.FreqToN(_dragStartFreq[_drag]) + dxNorm, 0, 1));
                if (PianoOn && !fine) newF = EqMath.SnapToSemitone(newF);
                double appliedDx = DynEq.FreqToN(newF) - DynEq.FreqToN(_dragStartFreq[_drag]);
                foreach (int b in ActiveDragGroup())
                {
                    double nextF = b == _drag
                        ? newF
                        : DynEq.NToFreq(Math.Clamp(DynEq.FreqToN(_dragStartFreq[b]) + appliedDx, 0, 1));
                    SetP(b, DynEq.FreqF, nextF);
                }

                if (_gestGainAny)
                {
                    double dGain = (DynEq.NToGain(p.Y / PlotH, gR) - DynEq.NToGain(_dragAnchor.Y / PlotH, gR)) * sens;
                    foreach (int b in ActiveDragGroup())
                    {
                        if (_gestGainB[b] && DynEq.HasGain(BandType(b))) SetP(b, DynEq.GainF, Math.Clamp(_dragStartGain[b] + dGain, -30, 30));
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
            for (int b = 0; b < DynEq.Bands; b++)
                if (BandOn(b) && rect.Contains(NodeAt(b))) _multi.Add(b);
            if (_multi.Count > 0) foreach (int first in _multi) { _selected = first; break; }
            SelectionChanged?.Invoke();
            InvalidateVisual();
            return;
        }

        int h = Hit(p), rh = h < 0 ? HitRangeHandle(p) : -1, lb = (h < 0 && rh < 0) ? HitLabel(p) : -1;
        _hoverRangeHandle = rh;
        _grabHot = false;
        if (h < 0 && rh < 0 && lb < 0 && _specOk && AnaMode != EqMath.AnaOff && p.Y <= PlotH && FirstFreeBand() >= 0)
        {
            float[] raw = AnaMode == EqMath.AnaPre ? _pre : _post;
            EqGraphOverlay.ApplyTilt(raw, _tilt1, AnaTilt);
            var pk = EqGraphOverlay.FindPeak(_tilt1, p.X / Math.Max(1, Bounds.Width), AnaRange);
            if (pk.Found) { _grabHot = true; _grabHz = pk.Hz; _grabDb = pk.Db; }
        }
        bool onPiano = h < 0 && rh < 0 && lb < 0 && PianoOn && p.Y >= PlotH && p.Y <= PlotH + EqGraphOverlay.PianoH;
        Cursor = rh >= 0 ? new Cursor(StandardCursorType.SizeNorthSouth)
            : (h >= 0 || lb >= 0 || _grabHot || onPiano ? new Cursor(StandardCursorType.Hand) : Cursor.Default);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverPos = null;
        _hoverRangeHandle = -1;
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
            EqActions.DisableBands(_engine, _track, _device, targets, isDynamic: true);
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
        int rangeHit = hit < 0 ? HitRangeHandle(p) : -1;
        if (props.IsRightButtonPressed)
        {
            int menuBand = hit >= 0 ? hit : rangeHit;
            if (menuBand >= 0) { SelectedBand = menuBand; ShowBandMenu(menuBand); e.Handled = true; }
            return;
        }
        if (!props.IsLeftButtonPressed) return;
        if (hit < 0 && rangeHit < 0 && HitLabel(p) is var lb and >= 0)
        {
            if (e.ClickCount == 1) { SelectedBand = lb; LabelFocusRequested?.Invoke(lb); }
            e.Handled = true;
            return;
        }
        if (PianoOn && p.Y >= PlotH && p.Y <= PlotH + EqGraphOverlay.PianoH)
        {
            double clickedF = EqGraphOverlay.PianoHzAt(p, Math.Max(1, Bounds.Width), PlotH);
            Gesture(DynEq.P(_selected, DynEq.FreqF), () => SetP(_selected, DynEq.FreqF, clickedF));
            Edited?.Invoke();
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (e.ClickCount == 2)
        {
            if (hit >= 0) Gesture(DynEq.P(hit, DynEq.On), () => SetP(hit, DynEq.On, BandOn(hit) ? 0 : 1));
            else if (rangeHit < 0) AddBandAt(p);
            Edited?.Invoke(); InvalidateVisual(); e.Handled = true;
            return;
        }
        bool altRange = hit >= 0 && (e.KeyModifiers & KeyModifiers.Alt) != 0 && DynEq.HasGain(BandType(hit));
        if (rangeHit >= 0 || altRange)
        {
            int rb = rangeHit >= 0 ? rangeHit : hit;
            SelectedBand = rb;
            _dragRange = rb;
            _dragAnchor = p;
            _dragStartRange = P(rb, DynEq.RangeF);
            _engine.BeginUndoGroup();
            _dragUndoOpen = true;
            _gestRange = true;
            _engine.BeginAutomationWrite(_track, AutomationTarget.DeviceParam, _device, DynEq.P(rb, DynEq.RangeF), "");
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        if (hit < 0)
        {
            if (_grabHot && FirstFreeBand() is var target and >= 0)
            {
                _engine.BeginUndoGroup();
                try
                {
                    Gesture(DynEq.P(target, DynEq.TypeF), () => SetP(target, DynEq.TypeF, DynEq.Bell));
                    Gesture(DynEq.P(target, DynEq.FreqF), () => SetP(target, DynEq.FreqF, _grabHz));
                    Gesture(DynEq.P(target, DynEq.GainF), () => SetP(target, DynEq.GainF, 0));
                    Gesture(DynEq.P(target, DynEq.QF), () => SetP(target, DynEq.QF, 3.5));
                    Gesture(DynEq.P(target, DynEq.ModeF), () => SetP(target, DynEq.ModeF, DynEq.Static));
                    Gesture(DynEq.SlopeBase + target, () => SetRaw(DynEq.SlopeBase + target, 0));
                    Gesture(DynEq.ChannelBase + target, () => SetRaw(DynEq.ChannelBase + target, DynEq.St));
                    Gesture(DynEq.P(target, DynEq.On), () => SetP(target, DynEq.On, 1));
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
            bool multiKey = (e.KeyModifiers & KeyModifiers.Shift) != 0 && _drag < 0;
            if (multiKey) SelectBandWithModifier(hit, toggleMulti: true);
            else if (!_multi.Contains(hit)) SelectedBand = hit;
        }

        _drag = hit;
        _dragAnchor = p;
        for (int b = 0; b < DynEq.Bands; b++)
        {
            _dragStartFreq[b] = P(b, DynEq.FreqF);
            _dragStartGain[b] = P(b, DynEq.GainF);
            _dragStartQ[b] = P(b, DynEq.QF);
        }
        e.Pointer.Capture(this);
        _engine.BeginUndoGroup();
        _dragUndoOpen = true;
        _gestGainAny = false;
        foreach (int b in ActiveDragGroup())
        {
            _gestFreqB[b] = true;
            _engine.BeginAutomationWrite(_track, AutomationTarget.DeviceParam, _device, DynEq.P(b, DynEq.FreqF), "");
            if (DynEq.HasGain(BandType(b)))
            {
                _gestGainB[b] = true;
                _gestGainAny = true;
                _engine.BeginAutomationWrite(_track, AutomationTarget.DeviceParam, _device, DynEq.P(b, DynEq.GainF), "");
            }
            if (EqMath.HasQ(BandType(b)))
            {
                _gestQB[b] = true;
                _engine.BeginAutomationWrite(_track, AutomationTarget.DeviceParam, _device, DynEq.P(b, DynEq.QF), "");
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
        if (_dragRange >= 0)
        {
            if (_gestRange) _engine.EndAutomationWrite(_track, AutomationTarget.DeviceParam, _device, DynEq.P(_dragRange, DynEq.RangeF), "");
            if (_gestRangeMode) _engine.EndAutomationWrite(_track, AutomationTarget.DeviceParam, _device, DynEq.P(_dragRange, DynEq.ModeF), "");
        }
        for (int b = 0; b < DynEq.Bands; b++)
        {
            if (_gestFreqB[b]) { _engine.EndAutomationWrite(_track, AutomationTarget.DeviceParam, _device, DynEq.P(b, DynEq.FreqF), ""); _gestFreqB[b] = false; }
            if (_gestGainB[b]) { _engine.EndAutomationWrite(_track, AutomationTarget.DeviceParam, _device, DynEq.P(b, DynEq.GainF), ""); _gestGainB[b] = false; }
            if (_gestQB[b]) { _engine.EndAutomationWrite(_track, AutomationTarget.DeviceParam, _device, DynEq.P(b, DynEq.QF), ""); _gestQB[b] = false; }
        }
        if (_dragUndoOpen) { _dragUndoOpen = false; _engine.EndUndoGroup(); }
        _drag = -1; _dragRange = -1;
        _gestGainAny = _gestRange = _gestRangeMode = _dragFine = _dragCtrlQ = false;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        int b = Hit(e.GetPosition(this));
        if (b < 0 || !WheelInput.IsVertical(e)) return;
        if (!_multi.Contains(b)) SelectedBand = b;

        if ((e.KeyModifiers & KeyModifiers.Alt) != 0 && DynEq.HasGain(BandType(b)))
        {
            double step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 0.25 : 1.0;
            double delta = Math.Sign(e.Delta.Y) * step;
            _engine.BeginUndoGroup();
            try
            {
                if (ModeOf(b) == DynEq.Static) SetMode(_engine, _track, _device, b, delta < 0 ? DynEq.Duck : DynEq.Lift);
                Gesture(DynEq.P(b, DynEq.RangeF), () => SetP(b, DynEq.RangeF, Math.Clamp(P(b, DynEq.RangeF) + delta, -30, 30)));
            }
            finally { _engine.EndUndoGroup(); }
        }
        else
        {
            bool fine = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            double mult = WheelInput.ZoomFactor(e.Delta.Y, fine ? 1.03 : 1.15);
            var targets = _multi.Contains(b) ? (IEnumerable<int>)_multi : new[] { b };
            _engine.BeginUndoGroup();
            try
            {
                foreach (int t in targets)
                {
                    if (!EqMath.HasQ(BandType(t))) continue;
                    Gesture(DynEq.P(t, DynEq.QF), () => SetP(t, DynEq.QF, Math.Clamp(P(t, DynEq.QF) * mult, 0.025, 40)));
                }
            }
            finally { _engine.EndUndoGroup(); }
        }
        Edited?.Invoke(); InvalidateVisual();
        e.Handled = true;
    }

    private int FirstFreeBand()
    {
        for (int b = 0; b < DynEq.Bands; b++) if (!BandOn(b)) return b;
        return -1;
    }

    private void AddBandAt(Point p)
    {
        int free = FirstFreeBand();
        if (free < 0) return;
        double xN = Math.Clamp(p.X / Math.Max(1, Bounds.Width), 0, 1);
        double f = DynEq.NToFreq(xN);
        if (PianoOn) f = EqMath.SnapToSemitone(f);
        double g = DynEq.NToGain(p.Y / PlotH, GraphRange);
        int ty = EqGraphOverlay.SmartTypeAt(xN, g);
        _engine.BeginUndoGroup();
        try
        {
            Gesture(DynEq.P(free, DynEq.TypeF), () => SetP(free, DynEq.TypeF, ty));
            Gesture(DynEq.P(free, DynEq.FreqF), () => SetP(free, DynEq.FreqF, f));
            Gesture(DynEq.P(free, DynEq.GainF), () => SetP(free, DynEq.GainF, DynEq.HasGain(ty) ? g : 0));
            Gesture(DynEq.P(free, DynEq.QF), () => SetP(free, DynEq.QF, 1.0));
            Gesture(DynEq.P(free, DynEq.ModeF), () => SetP(free, DynEq.ModeF, DynEq.Static));
            Gesture(DynEq.SlopeBase + free, () => SetRaw(DynEq.SlopeBase + free, 0));
            Gesture(DynEq.ChannelBase + free, () => SetRaw(DynEq.ChannelBase + free, DynEq.St));
            Gesture(DynEq.P(free, DynEq.On), () => SetP(free, DynEq.On, 1));
        }
        finally { _engine.EndUndoGroup(); }
        SelectedBand = free;
    }

    public static void SetMode(IAudioEngine e, int track, int device, int b, int mode)
    {
        int pM = DynEq.P(b, DynEq.ModeF), pR = DynEq.P(b, DynEq.RangeF);
        e.BeginUndoGroup();
        try
        {
            e.BeginAutomationWrite(track, AutomationTarget.DeviceParam, device, pM, "");
            e.DeviceSetParam(track, device, pM, mode);
            e.EndAutomationWrite(track, AutomationTarget.DeviceParam, device, pM, "");
            if (mode == DynEq.Static) return;
            float r = e.DeviceGetParam(track, device, pR);
            bool wrongSign = (mode == DynEq.Duck && r > 0) || (mode == DynEq.Lift && r < 0);
            if (Math.Abs(r) < 0.05f || wrongSign)
            {
                float nr = Math.Abs(r) < 0.05f ? (mode == DynEq.Lift ? 6f : -6f) : -r;
                e.BeginAutomationWrite(track, AutomationTarget.DeviceParam, device, pR, "");
                e.DeviceSetParam(track, device, pR, nr);
                e.EndAutomationWrite(track, AutomationTarget.DeviceParam, device, pR, "");
            }
        }
        finally { e.EndUndoGroup(); }
    }

    private void ShowBandMenu(int b)
    {
        var fly = new MenuFlyout();
        int curT = BandType(b), curM = ModeOf(b), curS = Slope(b), curC = Chan(b);
        var typeSub = new MenuItem { Header = Loc.T("device.eq.menu.type") };
        for (int i = 0; i < EqMath.NumTypes; i++)
        {
            int t = i;
            var mi = new MenuItem { Header = EqMath.TypeName(t), ToggleType = MenuItemToggleType.Radio, IsChecked = t == curT };
            mi.Click += (_, _) =>
            {
                _engine.BeginUndoGroup();
                try
                {
                    Gesture(DynEq.P(b, DynEq.TypeF), () => SetP(b, DynEq.TypeF, t));
                    if (!DynEq.HasGain(t) && curM != DynEq.Static) SetMode(_engine, _track, _device, b, DynEq.Static);
                }
                finally { _engine.EndUndoGroup(); }
                Edited?.Invoke(); InvalidateVisual();
            };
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
                mi.Click += (_, _) => { Gesture(DynEq.SlopeBase + b, () => SetRaw(DynEq.SlopeBase + b, s)); Edited?.Invoke(); InvalidateVisual(); };
                slSub.Items.Add(mi);
            }
            fly.Items.Add(slSub);
        }

        var chSub = new MenuItem { Header = Loc.T("device.eq.menu.channel") };
        for (int i = 0; i < EqMath.NumChannels; i++)
        {
            int ch = i;
            var mi = new MenuItem { Header = EqMath.ChannelName(ch), ToggleType = MenuItemToggleType.Radio, IsChecked = ch == curC };
            mi.Click += (_, _) => { Gesture(DynEq.ChannelBase + b, () => SetRaw(DynEq.ChannelBase + b, ch)); Edited?.Invoke(); InvalidateVisual(); };
            chSub.Items.Add(mi);
        }
        fly.Items.Add(chSub);

        bool canSplit = EqActions.FindFreeBand(_engine, _track, _device, isDynamic: true) >= 0;
        var splitMs = new MenuItem { Header = Loc.T("device.eq.menu.split_ms"), IsEnabled = canSplit };
        if (!canSplit) ToolTip.SetTip(splitMs, Loc.T("device.eq.band_disabled_split"));
        splitMs.Click += (_, _) => { EqActions.SplitBand(_engine, _track, _device, b, DynEq.Mid, DynEq.Side, isDynamic: true); Edited?.Invoke(); InvalidateVisual(); };
        fly.Items.Add(splitMs);

        var splitLr = new MenuItem { Header = Loc.T("device.eq.menu.split_lr"), IsEnabled = canSplit };
        if (!canSplit) ToolTip.SetTip(splitLr, Loc.T("device.eq.band_disabled_split"));
        splitLr.Click += (_, _) => { EqActions.SplitBand(_engine, _track, _device, b, DynEq.Left, DynEq.Right, isDynamic: true); Edited?.Invoke(); InvalidateVisual(); };
        fly.Items.Add(splitLr);

        if (DynEq.HasGain(curT))
        {
            var modeSub = new MenuItem { Header = Loc.T("device.dynamic_eq.menu.dynamics") };
            for (int i = 0; i < 3; i++)
            {
                int m = i;
                var mi = new MenuItem { Header = DynEq.ModeNames[m], ToggleType = MenuItemToggleType.Radio, IsChecked = m == curM };
                mi.Click += (_, _) => { SetMode(_engine, _track, _device, b, m); Edited?.Invoke(); InvalidateVisual(); };
                modeSub.Items.Add(mi);
            }
            fly.Items.Add(modeSub);
        }
        fly.Items.Add(new Separator());

        var toggle = new MenuItem { Header = BandOn(b) ? Loc.T("device.eq.menu.bypass_band") : Loc.T("device.eq.menu.enable_band") };
        toggle.Click += (_, _) => { Gesture(DynEq.P(b, DynEq.On), () => SetP(b, DynEq.On, BandOn(b) ? 0 : 1)); Edited?.Invoke(); InvalidateVisual(); };
        fly.Items.Add(toggle);
        var solo = new MenuItem { Header = Loc.T("device.eq.menu.solo_band"), ToggleType = MenuItemToggleType.CheckBox, IsChecked = Solo == b };
        solo.Click += (_, _) => { Gesture(DynEq.SoloP, () => SetRaw(DynEq.SoloP, Solo == b ? 0 : b + 1)); Edited?.Invoke(); InvalidateVisual(); };
        fly.Items.Add(solo);

        var rst = new MenuItem { Header = Loc.T("device.eq.menu.reset_band") };
        rst.Click += (_, _) => { EqActions.ResetBand(_engine, _track, _device, b, isDynamic: true); Edited?.Invoke(); InvalidateVisual(); };
        fly.Items.Add(rst);

        if (BandOn(b))
        {
            var dis = new MenuItem { Header = Loc.T("device.eq.menu.delete_band") };
            dis.Click += (_, _) => { EqActions.DisableBands(_engine, _track, _device, new[] { b }, isDynamic: true); Edited?.Invoke(); InvalidateVisual(); };
            fly.Items.Add(dis);
        }

        foreach (var tv in ValueEntry.MenuItems(this, BandFields(b)[0])) fly.Items.Add(tv);
        fly.ShowAt(this, true);
    }

    private static NotaFormattedText Text(string s, IBrush ink, double size, bool bold = false)
        => new NotaFormattedText(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            bold ? NotaFonts.MeasureBold : NotaFonts.Measure, size, ink);

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, fullH = Bounds.Height - AxisH;
        if (w < 8 || fullH < 8) return;
        bool piano = PianoOn;
        double h = PlotH;
        var frame = new Rect(0, 0, w, fullH);
        var plotRect = new Rect(0, 0, w, h);

        double X(double f) => DynEq.FreqToN(f) * w;
        double Y(double d) => YOf(d);
        double sr = _engine.SampleRate > 0 ? _engine.SampleRate : 44100;
        double gRange = GraphRange;

        Point? pHover = piano ? (_drag >= 0 ? new Point(X(P(_drag, DynEq.FreqF)), h * 0.5) : _hoverPos) : null;
        double? pActive = piano && BandOn(_selected) ? P(_selected, DynEq.FreqF) : null;
        EqGraphOverlay.RenderWindow(ctx, frame, h, piano, pHover, pActive, () =>
        {
            double[] gridDb = EqGraphOverlay.DrawGrid(ctx, w, h, gRange, piano, X, Y, ZeroPen);

            int ana = AnaMode;
            double anaR = AnaRange, tilt = AnaTilt;
            if (_specOk && ana != EqMath.AnaOff)
            {
                EqGraphOverlay.ApplyTilt(_pre, _tilt1, tilt);
                if (ana == EqMath.AnaPre) SpectrumFill.Draw(ctx, _tilt1, w, h, anaR);
                else
                {
                    EqGraphOverlay.ApplyTilt(_post, _tilt2, tilt);
                    SpectrumFill.Line(ctx, _tilt1, w, h, anaR, SpectrumFill.PrePen);
                    SpectrumFill.Draw(ctx, _tilt2, w, h, anaR);
                }
                if (PeakOn)
                {
                    EqGraphOverlay.ApplyTilt(_peak, _tiltPeak, tilt);
                    SpectrumFill.Line(ctx, _tiltPeak, w, h, anaR, SpectrumFill.PeakPen);
                }
                if (_scOk && CollisionOn)
                {
                    EqGraphOverlay.ApplyTilt(_sc, _tiltSc, tilt);
                    float[] cmp = ana == EqMath.AnaPre ? _tilt1 : _tilt2;
                    EqGraphOverlay.DrawCollision(ctx, cmp, _tiltSc, w, h, anaR);
                    SpectrumFill.Line(ctx, _tiltSc, w, h, anaR, ScPen);
                }
            }

            int solo = Solo;
            double evalSr = PhaseOf() == 1 ? sr * 2.0 : sr;
            const int maxSec = EqMath.MaxSections;
            var stSecs = new EqMath.Bq[DynEq.Bands * maxSec];
            var lvSecs = new EqMath.Bq[DynEq.Bands * maxSec];
            var nStSec = new int[DynEq.Bands];
            var nLvSec = new int[DynEq.Bands];
            var ch = new int[DynEq.Bands];
            bool hasStereo = false, hasMid = false, hasSide = false, hasLeft = false, hasRight = false;
            for (int b = 0; b < DynEq.Bands; b++)
            {
                int ty = BandType(b), sl = Slope(b);
                double f0 = P(b, DynEq.FreqF), q = P(b, DynEq.QF);
                double gStatic = DynEq.HasGain(ty) ? P(b, DynEq.GainF) : 0;
                double gLive = DynEq.HasGain(ty) ? gStatic + (IsDyn(b) ? _gr[b] : 0) : 0;
                nStSec[b] = EqMath.Cascade(stSecs.AsSpan(b * maxSec, maxSec), ty, sl, evalSr, f0, gStatic, q);
                nLvSec[b] = EqMath.Cascade(lvSecs.AsSpan(b * maxSec, maxSec), ty, sl, evalSr, f0, gLive, q);
                ch[b] = Chan(b);
                if (solo >= 0 ? b == solo : BandOn(b))
                {
                    switch (ch[b])
                    {
                        case DynEq.Mid: hasMid = true; break;
                        case DynEq.Side: hasSide = true; break;
                        case DynEq.Left: hasLeft = true; break;
                        case DynEq.Right: hasRight = true; break;
                        default: hasStereo = true; break;
                    }
                }
            }
            bool anyChanSplit = hasMid || hasSide || hasLeft || hasRight;
            int selBand = _selected;
            bool anyMoving = false;
            for (int b = 0; b < DynEq.Bands; b++) if (BandOn(b) && IsDyn(b) && Math.Abs(_gr[b]) > 0.05f) anyMoving = true;

            var gm = new StreamGeometry(); var gf = new StreamGeometry(); var gst = new StreamGeometry();
            var gMid = hasMid ? new StreamGeometry() : null;
            var gSide = hasSide ? new StreamGeometry() : null;
            var gLeft = hasLeft ? new StreamGeometry() : null;
            var gRight = hasRight ? new StreamGeometry() : null;
            var gx = new StreamGeometry(); var gxf = new StreamGeometry();
            double y0 = Y(0);
            using (var cm = gm.Open()) using (var cf = gf.Open()) using (var ct = gst.Open())
            using (var cmid = gMid?.Open()) using (var cside = gSide?.Open())
            using (var cleft = gLeft?.Open()) using (var cright = gRight?.Open())
            using (var cx = gx.Open()) using (var cxf = gxf.Open())
            {
                for (int i = 0; i < Pts; i++)
                {
                    double n = i / (double)(Pts - 1), x = n * w, wv = 2 * Math.PI * DynEq.NToFreq(n) / evalSr;
                    double lSt = 0, lMid = 0, lSide = 0, lLeft = 0, lRight = 0, stSum = 0;
                    for (int b = 0; b < DynEq.Bands; b++)
                    {
                        if (solo >= 0 ? b != solo : !BandOn(b)) continue;
                        double lv = EqMath.BandMagDb(lvSecs.AsSpan(b * maxSec, maxSec), nLvSec[b], wv);
                        double st = EqMath.BandMagDb(stSecs.AsSpan(b * maxSec, maxSec), nStSec[b], wv);
                        stSum += st;
                        switch (ch[b])
                        {
                            case DynEq.Mid: lMid += lv; break;
                            case DynEq.Side: lSide += lv; break;
                            case DynEq.Left: lLeft += lv; break;
                            case DynEq.Right: lRight += lv; break;
                            default: lSt += lv; break;
                        }
                    }
                    double fillDb = hasStereo || !anyChanSplit ? lSt : (hasMid ? lSt + lMid : hasLeft ? lSt + lLeft : hasRight ? lSt + lRight : lSt + lSide);
                    double selV = EqMath.BandMagDb(lvSecs.AsSpan(selBand * maxSec, maxSec), nLvSec[selBand], wv);
                    var pm = new Point(x, Math.Clamp(Y(lSt), -2, h + 2));
                    var pFill = new Point(x, Math.Clamp(Y(fillDb), -2, h + 2));
                    var pt = new Point(x, Math.Clamp(Y(stSum), -2, h + 2));
                    var px = new Point(x, Math.Clamp(Y(selV), -2, h + 2));
                    if (i == 0)
                    {
                        cm.BeginFigure(pm, false); cf.BeginFigure(new Point(x, y0), true); ct.BeginFigure(pt, false);
                        cmid?.BeginFigure(new Point(x, Math.Clamp(Y(lSt + lMid), -2, h + 2)), false);
                        cside?.BeginFigure(new Point(x, Math.Clamp(Y(lSt + lSide), -2, h + 2)), false);
                        cleft?.BeginFigure(new Point(x, Math.Clamp(Y(lSt + lLeft), -2, h + 2)), false);
                        cright?.BeginFigure(new Point(x, Math.Clamp(Y(lSt + lRight), -2, h + 2)), false);
                        cx.BeginFigure(px, false); cxf.BeginFigure(new Point(x, y0), true);
                    }
                    else
                    {
                        cm.LineTo(pm); ct.LineTo(pt);
                        cmid?.LineTo(new Point(x, Math.Clamp(Y(lSt + lMid), -2, h + 2)));
                        cside?.LineTo(new Point(x, Math.Clamp(Y(lSt + lSide), -2, h + 2)));
                        cleft?.LineTo(new Point(x, Math.Clamp(Y(lSt + lLeft), -2, h + 2)));
                        cright?.LineTo(new Point(x, Math.Clamp(Y(lSt + lRight), -2, h + 2)));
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
                var chSel = EqMath.ChannelInk(ch[selBand], bright: true);
                var sFill = chSel is SolidColorBrush cb ? NotaPalette.Wash(cb, 0x24) : SelFill;
                var sPen = chSel is not null ? new Pen(chSel, 1.2, new DashStyle(new[] { 4.0, 3.0 }, 0)) : SelPen;
                ctx.DrawGeometry(sFill, null, gxf);
                ctx.DrawGeometry(null, sPen, gx);
            }
            if (anyMoving) ctx.DrawGeometry(null, StaticPen, gst);
            if (hasStereo || !anyChanSplit) ctx.DrawGeometry(null, MainPen, gm);
            if (gMid is not null) ctx.DrawGeometry(null, EqGraphOverlay.ChannelCurvePen(DynEq.Mid), gMid);
            if (gSide is not null) ctx.DrawGeometry(null, EqGraphOverlay.ChannelCurvePen(DynEq.Side), gSide);
            if (gLeft is not null) ctx.DrawGeometry(null, EqGraphOverlay.ChannelCurvePen(DynEq.Left), gLeft);
            if (gRight is not null) ctx.DrawGeometry(null, EqGraphOverlay.ChannelCurvePen(DynEq.Right), gRight);

            EqGraphOverlay.DrawChannelLegend(ctx, w - Math.Max(5, TopRightReserved), hasStereo, hasMid, hasSide, hasLeft, hasRight);

            // Dynamic range whiskers, outer dynamic engagement halos, & live gain dots
            for (int b = 0; b < DynEq.Bands; b++)
            {
                if (!IsDyn(b)) continue;
                var c = NodeAt(b);
                double range = P(b, DynEq.RangeF);
                bool isSel = b == selBand || _multi.Contains(b);
                bool hotCap = _dragRange == b || _hoverRangeHandle == b;
                IBrush ink = range >= 0
                    ? (isSel ? NotaPalette.TextPrimary : DeviceCardKit.ModInkBright)
                    : (isSel ? DeviceCardKit.ModInkBright : DeviceCardKit.ModInk);
                var pen = new Pen(ink, isSel ? 2.0 : 1.5, range < 0 ? new DashStyle(new[] { 2.0, 2.0 }, 0) : null);
                double yEnd = Math.Clamp(Y(P(b, DynEq.GainF) + range), 2, h - 2);
                double yNow = Math.Clamp(Y(P(b, DynEq.GainF) + _gr[b]), 2, h - 2);
                ctx.DrawLine(pen, c, new Point(c.X, yEnd));
                ctx.DrawLine(pen, new Point(c.X - 3, yEnd), new Point(c.X + 3, yEnd));
                if (hotCap) ctx.DrawEllipse(NotaPalette.AccentSubtle, new Pen(ink, 1.5), new Point(c.X, yEnd), 3.8, 3.8);
                ctx.DrawEllipse(NotaPalette.BgSunken, new Pen(ink, 1.5), new Point(c.X, yNow), 3, 3);
            }

            if (_marquee) ctx.DrawRectangle(MarqueeFill, MarqueePen, new Rect(_marqueeStart, _marqueeNow).Normalize());

            if (_grabHot && _drag < 0)
            {
                double gy = Math.Clamp(-_grabDb / anaR, 0.04, 0.96) * h;
                string note = PianoOn ? $" · {EqMath.NoteLabel(_grabHz)}" : "";
                EqGraphOverlay.DrawSpectrumGrabHandle(ctx, X(_grabHz), gy, $"{DynEq.Hz(_grabHz)}{note}");
            }

            for (int k = 1; k <= DynEq.Bands; k++)
            {
                int b = (selBand + k) % DynEq.Bands;
                bool bOn = BandOn(b), isSel = b == selBand || _multi.Contains(b), dimmed = solo >= 0 && b != solo;
                var c = NodeAt(b);
                var chInk = EqMath.ChannelInk(ch[b], isSel);
                IBrush fill = !bOn || dimmed ? NotaPalette.BorderStrong : isSel ? NotaPalette.Accent : chInk ?? NotaPalette.VizInk;
                IBrush num = bOn && !dimmed && fill is SolidColorBrush f ? NotaPalette.InkOn(f) : isSel ? NotaPalette.AccentBright : NotaPalette.TextTertiary;
                double r = NodeD / 2;
                if (isSel && _drag == b) ctx.DrawEllipse(NotaPalette.Wash(NotaPalette.Accent, 0x40), null, c, r + 5, r + 5);
                ctx.DrawEllipse(fill, RingPen, c, r + 1, r + 1);
                if ((!bOn || dimmed) && isSel) ctx.DrawEllipse(null, OffSelPen, c, r, r);
                else if (bOn && !dimmed && ch[b] != DynEq.St && chInk is { } ring)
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
                double hovHz = piano && !inPlot ? EqGraphOverlay.PianoHzAt(hov, w, h) : DynEq.NToFreq(hov.X / Math.Max(1, w));
                double? hovDb = inPlot ? Math.Clamp(DynEq.NToGain(hov.Y / Math.Max(1, h), gRange), -gRange, gRange) : null;
                EqGraphOverlay.DrawHoverReadout(ctx, w, h, hovHz, hovDb, piano);
            }
        });

        FilterAxis.Draw(ctx, frame, w, X, DynEq.Fmin, DynEq.Fmax);
    }
}
