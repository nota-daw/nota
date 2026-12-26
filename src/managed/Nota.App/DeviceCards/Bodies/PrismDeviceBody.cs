// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — built-in Nota Prism body (device kind 21, multiband dynamics):
//   L (700 × 260) — Dynamics (mini spectrum + crossover knobs + High / Mid / Low lanes with
//                   Below/Above/Gain inline knobs, threshold range plots & Δ dB)
//                   / Band detail (transfer curve + 7 grouped rotary knobs)
//                   / Time (detector trace + 4 Attack/Release knobs + Lookahead knob)
//                   / Spectrum (full spectrum + crossover knobs + gain-change meters),
//                   over bipolar Input / Dry-wet / bipolar Output.
//   S (260)       — full spectrum over band count and Depth / Dry-wet / Output.
// Every control maps to a device parameter (PrismDynamics / Prism.h). FullBleed — the shared shell
// draws the header.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation.Devices;
using static Nota.App.DeviceCardKit;
using static Nota.Presentation.Devices.PrismDynamics;

namespace Nota.App;

internal sealed class PrismDeviceBody : IDeviceBody
{
    private const int S_Gr0 = 0, S_Boost0 = 3, S_Level0 = 6, S_OutL = 9, S_OutR = 10, S_SampleRate = 13, S_ClipDb = 16,
        S_InPeakL0 = 26, S_InPeakR0 = 29, S_WetPeakL0 = 32, S_WetPeakR0 = 35, kScope = 38, TraceLen = 256;
    private static readonly int[] DisplayOrder = { 2, 1, 0 }; // High, Mid, Low

    private static readonly IBrush Border2 = NotaPalette.BorderDefault;
    private static readonly IBrush BorderIn = PrismInk.InnerBorder;
    private static readonly IBrush Inset = NotaPalette.BgSunken;
    private static readonly IBrush TxtC = NotaPalette.TextPrimary;
    private static readonly IBrush Txt2 = NotaPalette.TextSecondary;
    private static readonly IBrush MutedC = NotaPalette.TextTertiary;
    private static readonly IBrush DimC = NotaPalette.TextDisabled;
    private static readonly IBrush OffPill = NotaPalette.SurfaceRaised;
    private static readonly IBrush TealLit = NotaPalette.TealBright;
    private static readonly IBrush RoseLit = NotaPalette.RoseBright;

    private static readonly Dictionary<(int Track, int Index, ulong Identity), (int Band, int Centre)> ViewState = new();

    public double Width => 700;
    public double WidthFor(DeviceCardContext ctx, int deviceIndex) => CardLayout.WidthFor(ctx, deviceIndex, Width);
    public Control? HeaderAccessory(DeviceCardContext ctx, int deviceIndex) => CardLayout.SizeToggle(ctx, deviceIndex);
    public bool FullBleed => true;
    public string? Subtitle => "Multiband";

    // ---- pure formatters ------------------------------------------------------------------
    internal static double Exp(double v, double lo, double hi) => lo * Math.Pow(hi / lo, Math.Clamp(v, 0, 1));
    internal static string Inv(FormattableString f) => NotaNum.F(f);
    internal static string DbF(double db) => Math.Abs(db) < 0.05 ? "0.0\u2009dB" : Inv($"{db:+0.0;−0.0}\u2009dB");
    internal static string DbShort(double db) => Math.Abs(db) < 0.05 ? "0.0" : Inv($"{db:+0.0;−0.0}");
    internal static string ThrF(double db) => Inv($"{db:0.0}\u2009dB");
    internal static string RatioAF(double v) { if (v >= 0.999) return "∞:1"; double r = 1 / (1 - v); return r < 10 ? Inv($"{r:0.0#}:1") : Inv($"{r:0.#}:1"); }
    internal static string RatioBF(double v) { double r = RatioB(v); return Math.Abs(r - 1) < 0.01 ? "1:1" : r > 1 ? Inv($"{r:0.0#}:1") : Inv($"{1 / r:0.0#}:1"); }
    internal static string BelowSignedF(double v) { double r = RatioB(v); return Math.Abs(r - 1) < 0.01 ? "1:1" : r < 1 ? Inv($"+{1 / r:0.#}:1") : Inv($"−{r:0.#}:1"); }
    internal static string Ms(double ms) => ms >= 1000 ? Inv($"{ms / 1000:0.00}\u2009s") : ms >= 10 ? Inv($"{ms:0}\u2009ms") : Inv($"{ms:0.0}\u2009ms");
    internal static string AtkF(double v) => Ms(Exp(v, 0.1, 300));
    internal static string RelF(double v) => Ms(Exp(v, 5, 3000));
    internal static string GainF(double v) => DbF((v - 0.5) * 48);
    internal static string HzF(double hz) => hz >= 1000 ? Inv($"{hz / 1000:0.0}\u2009kHz") : Inv($"{hz:0}\u2009Hz");
    internal static string Pct(double v) => Inv($"{v * 100:0}\u2009%");
    internal static string TimeF(double v) => Inv($"{Math.Pow(5, 2 * v - 1) * 100:0}\u2009%");

    internal static TextBlock Caps(string t, IBrush? c = null, double fs = NotaType.KnobLabel) => new()
    { Text = NotaText.Label(t), FontSize = fs, FontWeight = FontWeight.Medium, Foreground = c ?? MutedC, VerticalAlignment = VerticalAlignment.Center };
    internal static TextBlock Mono(string t, double fs, IBrush c)
    {
        var tb = new TextBlock { Text = t, FontSize = fs, Foreground = c, VerticalAlignment = VerticalAlignment.Center };
        tb.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        return tb;
    }
    private static Control Docked(Control c, Dock d) { DockPanel.SetDock(c, d); return c; }
    private static Control Col(Control c, int col) { Grid.SetColumn(c, col); return c; }
    private static Control GRow(Control c, int row) { Grid.SetRow(c, row); return c; }

    public Control Build(DeviceCardContext ctx, int index)
    {
        var s = new Session(ctx, index);
        Control root;
        if (CardLayout.IsMini(ctx, index))
        {
            var spec = s.Spectrum(compact: false);
            root = CardLayout.Mini(spec, CardLayout.Line(5, Caps("Bands"), s.ModeSeg()),
                s.K(Amount, "DEPTH", Pct, 34, 56, tip: Loc.T("device.prism.depth_tooltip")),
                s.K(Mix, "DRY/WET", Pct, 34, 56),
                s.K(Output, "OUTPUT", GainF, 34, 56, bipolar: true));
        }
        else
        {
            int centreTab = Math.Clamp(s.CentreTab, 0, 3);
            var extras = new ContentControl { VerticalAlignment = VerticalAlignment.Center };
            var extrasBodies = new Control?[4];
            void SetExtras(int t) => extras.Content = extrasBodies[t] ??= t switch
            {
                0 => CardLayout.Line(8, s.Toggle(PeakHold, "Peak hold"), s.Toggle(Delta, Loc.T("device.prism.delta"), tip: Loc.T("device.prism.delta_tooltip"))),
                1 or 2 => s.BandBar(),
                _ => CardLayout.Line(4, Caps("Bands"), s.ModeSeg()),
            };
            SetExtras(centreTab);
            var output = CardLayout.Output(
                s.K(InputTrim, "INPUT", GainF, 34, 54, bipolar: true, tip: Loc.T("device.prism.input_tooltip")),
                s.K(Mix, "DRY/WET", Pct, 44, 58),
                s.K(Output, "OUTPUT", GainF, 34, 54, bipolar: true),
                above: s.MasterMeter());
            var panels = s.Panels;
            void OnTabPicked(int t) { s.SetTab(t); SetExtras(t); s.SyncAll(); }
            root = CardLayout.Large(
                new[] { Loc.T("device.prism.dynamics"), "Band detail", "Time", Loc.T("device.prism.spectrum") },
                centreTab,
                t => t switch { 1 => panels.DetailTab(), 2 => panels.TimeTab(), 3 => panels.SpectrumTab(), _ => s.DynamicsTab() },
                t => t switch { 1 => panels.StagePanel(), 2 => panels.DetectorPanel(), 3 => panels.GainChangePanel(), _ => panels.MacrosPanel() },
                extras, output,
                OnTabPicked,
                sel => s.ExposeTabSelect(t => { sel(t); OnTabPicked(t); }));
        }
        ctx.AddDeviceRefresher(s.Refresh);
        s.Refresh();
        return root;
    }

    internal sealed class Session
    {
        private readonly DeviceCardContext _ctx;
        private readonly EffectCardEditing _edit;
        private readonly List<Action> _readouts = new();
        private readonly List<Action> _bandListeners = new();
        private readonly float[] _scope = new float[kScope];
        private readonly (int Track, int Index, ulong Identity) _viewKey;
        private Action<int>? _selectTab;
        private int _scN, _band;
        public int CentreTab { get; private set; }
        public int SelectedBand => _band;
        public PrismDevicePanels Panels { get; }

        public Session(DeviceCardContext ctx, int index)
        {
            _ctx = ctx;
            _edit = ctx.EditEffect(index);
            _viewKey = (ctx.TrackId, _edit.IsChainEffect ? -1 : index, _edit.RackEffectIdentity);
            var vs = ViewState.TryGetValue(_viewKey, out var saved) ? saved : (Band: 1, Centre: 0);
            _band = vs.Band;
            CentreTab = vs.Centre;
            Panels = new PrismDevicePanels(this, ctx, _edit);
        }

        internal void AddReadout(Action a) => _readouts.Add(a);
        internal void AddBandListener(Action a) => _bandListeners.Add(a);
        internal float P(int p) => _edit.Get(p);
        internal void Begin(int p) => _edit.Begin(p);
        internal void End(int p) => _edit.End(p);
        internal void Raw(int p, float v) => _edit.Set(p, Math.Clamp(v, 0f, 1f));
        internal void SetP(int p, float v) { Begin(p); Raw(p, v); End(p); }
        internal bool On(int p) => P(p) >= 0.5f;
        internal int Sel(int p, int n) => Math.Clamp((int)Math.Round(P(p) * (n - 1)), 0, n - 1);
        internal float Def(int p) => _edit.Default(p);
        internal double Sc(int i) => _scN > i ? _scope[i] : 0;
        internal double PeakSc(int i) => _scN > i ? _scope[i] : -120;
        internal double DynDb(int b) { double gr = Sc(S_Gr0 + b), bo = Sc(S_Boost0 + b); return bo > gr ? bo : -gr; }
        internal int BandCount() => 3 - Sel(BandsP, 3);
        internal bool BandActive(int b) => IsActive(b, BandCount());
        internal string FloorF(int b, double v) => RatioB(P(BP(b, BelowRatio))) < 1 ? Inv($"+{v * 48:0.0}\u2009dB") : Inv($"−{v * 48:0.0}\u2009dB");
        private Control Learn(Control c, int p) { _edit.Learn(c, p, _edit.Name(p)); return c; }

        public void ExposeTabSelect(Action<int> fn) => _selectTab = fn;
        public void SetTab(int t) { CentreTab = t; ViewState[_viewKey] = (_band, CentreTab); }
        public void SyncAll() { foreach (var a in _readouts) a(); }

        private void SelectBand(int b, bool openDetail = false)
        {
            if (!BandActive(b)) return;
            _band = b;
            ViewState[_viewKey] = (_band, CentreTab);
            foreach (var a in _bandListeners) a();
            if (openDetail && _selectTab is { } go) { SetTab(1); go(1); }
            SyncAll();
        }

        public void Refresh()
        {
            _scN = _edit.ReadScope(_scope, kScope);
            if (!BandActive(_band)) { _band = 1; foreach (var a in _bandListeners) a(); }
            int solo = Sel(Solo, 4) - 1;
            if (solo >= 0 && !BandActive(solo)) SetP(Solo, 0f);
            SyncAll();
        }

        internal float ClampBandParam(int b, int field, float v)
        {
            if (field == BelowThresh)
            {
                double hiDb = ThrA(P(BP(b, AboveThresh)));
                if (ThrB(v) > hiDb) return (float)Math.Clamp((hiDb + 80.0) / 80.0, 0, 1);
            }
            else if (field == AboveThresh)
            {
                double loDb = ThrB(P(BP(b, BelowThresh)));
                if (ThrA(v) < loDb) return (float)Math.Clamp((loDb + 60.0) / 60.0, 0, 1);
            }
            return Math.Clamp(v, 0f, 1f);
        }

        internal ValueField PF(int p, string name, Func<double, string> fmt, Action<string>? commitTyped = null, Func<double, double>? clamp = null)
        {
            var baseField = _edit.Field(p, name, fmt, SyncAll);
            return new ValueField(baseField.Name, baseField.Get, baseField.TextAt,
                v => baseField.Set(clamp is null ? v : clamp(v)),
                baseField.Begin, baseField.End, baseField.Default)
            { CommitTyped = commitTyped, After = SyncAll };
        }

        internal ValueField RatioBelowField(int b)
        {
            int p = BP(b, BelowRatio);
            return PF(p, _edit.Name(p), RatioBF, typed =>
            {
                if (ValueText.Read(typed, out _, out _) is not { } n || !double.IsFinite(n) || n < 1 || n > 4) return;
                bool expand = RatioB(P(p)) > 1.0;
                SetP(BP(b, BelowOn), 1f);
                SetP(p, (float)BelowPosition(n, expand));
                SyncAll();
            });
        }

        private ValueField SplitField(bool high)
        {
            int p = high ? XoverHigh : XoverLow;
            string name = high ? Loc.T("device.prism.mid_high_crossover") : Loc.T("device.prism.low_mid_crossover");
            return PF(p, name, v => HzF(XHz(v)),
                clamp: v => LimitSplit(high, v, P(high ? XoverLow : XoverHigh), BandCount()));
        }

        internal ValueField BandThreshField(int b, bool above)
        {
            int field = above ? AboveThresh : BelowThresh;
            int p = BP(b, field);
            return PF(p, _edit.Name(p), v => ThrF(above ? ThrA(v) : ThrB(v)),
                clamp: v => ClampBandParam(b, field, (float)v));
        }

        // ---- shared builders --------------------------------------------------------------
        public Control K(int p, string name, Func<double, string> fmt, double size = 34, double cellW = 52,
            string? tip = null, bool bipolar = false, bool inverted = false, bool inline = false,
            Func<bool>? dim = null, Func<double, double>? clamp = null, Action? beforeDrag = null, Func<string>? liveLabel = null)
        {
            double ToKnob(double pv) => inverted ? 1.0 - pv : pv;
            double FromKnob(double kv) => inverted ? 1.0 - kv : kv;
            var val = Mono(fmt(P(p)), 8, TxtC);
            var knob = new Knob(ToKnob(P(p)), 1.0)
            {
                Accent = true, Bipolar = bipolar, Inline = inline,
                Default = ToKnob(Def(p)), Width = size, Height = size,
            };
            knob.Format = kv => fmt(FromKnob(kv));
            knob.ValueChanged += kv =>
            {
                double next = FromKnob(kv);
                if (clamp != null) next = clamp(next);
                Raw(p, (float)next);
                double actual = ToKnob(P(p));
                if (Math.Abs(actual - knob.Value) > 1e-4) knob.Value = actual;
                val.Text = fmt(P(p));
                SyncAll();
            };
            knob.GestureBegin += () => { beforeDrag?.Invoke(); Begin(p); };
            knob.GestureEnd += () => End(p);
            if (tip != null) ToolTip.SetTip(knob, tip);
            Learn(knob, p);

            var cell = (StackPanel)KnobCell(name, knob, val, cellW);
            var lbl = (TextBlock)cell.Children[2];
            _readouts.Add(() =>
            {
                if (!knob.IsEffectivelyVisible) return;
                bool d = dim?.Invoke() ?? false;
                knob.IsDim = d;
                if (liveLabel != null) lbl.Text = NotaText.Label(liveLabel());
                if (knob.Dragging) return;
                double target = ToKnob(P(p));
                if (Math.Abs(target - knob.Value) > 1e-4) knob.Value = target;
                val.Text = fmt(P(p));
            });
            return cell;
        }

        private Control InlineKnob(int p, string name, Func<double, string> fmt, double cellW,
            bool bipolar = false, bool inverted = false, Func<bool>? dim = null, Func<IBrush>? valueInk = null,
            string? tip = null, Action? beforeDrag = null, Func<string>? liveText = null)
        {
            double ToKnob(double pv) => inverted ? 1.0 - pv : pv;
            double FromKnob(double kv) => inverted ? 1.0 - kv : kv;
            var val = Mono(liveText?.Invoke() ?? fmt(P(p)), 8, TxtC);
            val.LineHeight = 9;
            val.HorizontalAlignment = HorizontalAlignment.Center;
            val.TextAlignment = TextAlignment.Center;
            var knob = new Knob(ToKnob(P(p)), 1.0)
            {
                Accent = true, Bipolar = bipolar, Inline = true,
                Default = ToKnob(Def(p)), Width = 24, Height = 24,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            knob.Format = kv => fmt(FromKnob(kv));
            knob.ValueChanged += kv =>
            {
                Raw(p, (float)FromKnob(kv));
                val.Text = liveText?.Invoke() ?? fmt(P(p));
                SyncAll();
            };
            knob.GestureBegin += () => { beforeDrag?.Invoke(); Begin(p); };
            knob.GestureEnd += () => End(p);
            if (tip != null) ToolTip.SetTip(knob, tip);
            Learn(knob, p);
            ValueEntry.Attach(knob, name, val);
            _readouts.Add(() =>
            {
                if (!knob.IsEffectivelyVisible) return;
                bool d = dim?.Invoke() ?? false;
                knob.IsDim = d;
                if (!knob.Dragging)
                {
                    double target = ToKnob(P(p));
                    if (Math.Abs(target - knob.Value) > 1e-4) knob.Value = target;
                }
                val.Text = liveText?.Invoke() ?? fmt(P(p));
                val.Foreground = d ? DimC : valueInk?.Invoke() ?? TxtC;
            });
            return new StackPanel { Width = cellW, Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { knob, val } };
        }

        internal Control SplitKnob(bool high, bool inline, double cellW)
        {
            int p = high ? XoverHigh : XoverLow;
            string label = high ? Loc.T("device.prism.mid_high_short") : Loc.T("device.prism.low_mid_short");
            return K(p, label, v => HzF(XHz(v)), size: inline ? 24 : 34, cellW: cellW, inline: inline,
                dim: () => BandCount() < (high ? 3 : 2),
                clamp: v => LimitSplit(high, v, P(high ? XoverLow : XoverHigh), BandCount()));
        }

        public Control Toggle(int p, string label, Func<string>? dynLabel = null, string? tip = null, Func<bool>? dim = null)
        {
            var wrap = Switch(label, () => On(p), () => SetP(p, On(p) ? 0f : 1f), out var sync, liveLabel: dynLabel);
            if (tip != null) ToolTip.SetTip(wrap, tip);
            _readouts.Add(() => { sync(); if (dim != null) Inactive.Set(wrap, dim()); });
            Learn(wrap, p);
            return wrap;
        }

        public Control MasterMeter()
        {
            var meter = new MeterBar(horizontal: true) { MinWidth = 40, VerticalAlignment = VerticalAlignment.Center };
            var db = Mono("", 7.5, Txt2);
            db.HorizontalAlignment = HorizontalAlignment.Right;
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,34"), ColumnSpacing = 4, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(meter);
            g.Children.Add(Col(db, 1));
            _readouts.Add(() =>
            {
                double ol = Sc(S_OutL), or = Sc(S_OutR), pk = Math.Max(ol, or), cl = Sc(S_ClipDb);
                meter.Push((float)ol, (float)or);
                db.Text = pk <= 1e-5 ? "−∞" : Inv($"{PrismInk.Db(pk):0.0}");
                db.Foreground = pk >= 0.999 ? NotaPalette.MeterOver : (On(SoftClip) && cl > 0.05) ? NotaPalette.Warning : Txt2;
            });
            return g;
        }

        public Control ModeSeg()
        {
            var seg = DeviceCardKit.Segments(new[] { "3", "2", "1" }, () => Sel(BandsP, 3), iv =>
            {
                SetP(BandsP, iv / 2f);
                if (!BandActive(_band)) _band = 1;
                int s = Sel(Solo, 4) - 1;
                if (s >= 0 && !BandActive(s)) SetP(Solo, 0f);
                foreach (var a in _bandListeners) a();
                SyncAll();
            }, out var sync);
            _readouts.Add(sync);
            Learn(seg, BandsP);
            ToolTip.SetTip(seg, Loc.T("device.prism.bands_3_low_mid_high"));
            return seg;
        }

        internal Control Seg(int p, string[] names)
        {
            int n = names.Length;
            var seg = DeviceCardKit.Segments(names, () => Sel(p, n), iv => SetP(p, n > 1 ? iv / (float)(n - 1) : 0f), out var sync);
            _readouts.Add(sync);
            Learn(seg, p);
            return seg;
        }

        private Control DragVal(int p, Func<double, string> fmt, Func<IBrush>? color = null, ValueField? field = null,
            double width = double.NaN, TextAlignment align = TextAlignment.Center, Func<double, double>? map = null, Action? beforeDrag = null)
        {
            var tb = Mono("", 8, TxtC);
            tb.TextAlignment = align;
            tb.HorizontalAlignment = HorizontalAlignment.Stretch;
            var host = new Border { Background = Brushes.Transparent, CornerRadius = NotaRadius.Cell, Padding = new Thickness(2, 0), Cursor = new Cursor(StandardCursorType.SizeNorthSouth), Child = tb };
            if (!double.IsNaN(width)) host.Width = width;
            bool drag = false; double y0 = 0, v0 = 0;
            host.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(host).Properties.IsLeftButtonPressed) return;
                if (e.ClickCount == 2) { SetP(p, Def(p)); SyncAll(); e.Handled = true; return; }
                beforeDrag?.Invoke();
                drag = true; y0 = e.GetPosition(host).Y; v0 = P(p); Begin(p); e.Pointer.Capture(host); e.Handled = true;
            };
            host.PointerMoved += (_, e) =>
            {
                if (!drag) return;
                double fine = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0 ? 0.1 : 1.0;
                double next = Math.Clamp(v0 + (y0 - e.GetPosition(host).Y) * fine / 140.0, 0, 1);
                Raw(p, (float)(map is null ? next : map(next)));
                tb.Text = fmt(P(p));
                SyncAll();
            };
            host.PointerReleased += (_, e) => { if (drag) { drag = false; End(p); e.Pointer.Capture(null); } };
            host.PointerCaptureLost += (_, _) => { if (drag) { drag = false; End(p); } };
            _readouts.Add(() => { tb.Text = fmt(P(p)); tb.Foreground = color is null ? TxtC : color(); });
            Learn(host, p);
            ValueEntry.Attach(host, field ?? PF(p, _edit.Name(p), fmt), tb);
            return host;
        }

        private Control BandNameBtn(int b, bool openDetail)
        {
            var txt = new TextBlock { Text = PrismInk.Names[b], FontSize = 9, VerticalAlignment = VerticalAlignment.Center };
            var host = new Border { Background = Brushes.Transparent, Padding = new Thickness(1, 2), Cursor = new Cursor(StandardCursorType.Hand), Child = txt, MinWidth = 26 };
            host.PointerPressed += (_, e) => { if (e.GetCurrentPoint(host).Properties.IsLeftButtonPressed) { SelectBand(b, openDetail); e.Handled = true; } };
            _readouts.Add(() => { bool s = _band == b && BandActive(b); txt.Foreground = s ? NotaPalette.AccentBright : BandActive(b) ? TxtC : DimC; txt.FontWeight = s ? FontWeight.SemiBold : FontWeight.Medium; });
            return host;
        }

        private Control BandOnBtn(Func<int> band, int learnParam = -1)
        {
            var track = new SwitchTrack();
            var host = new Border { Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center, Child = track };
            host.PointerPressed += (_, e) =>
            {
                int b = band();
                if (!e.GetCurrentPoint(host).Properties.IsLeftButtonPressed || !BandActive(b)) return;
                SetP(BandOn(b), On(BandOn(b)) ? 0f : 1f);
                SyncAll();
                e.Handled = true;
            };
            ToolTip.SetTip(host, Loc.T("device.prism.band_bypass_tooltip"));
            if (learnParam >= 0) Learn(host, learnParam);
            _readouts.Add(() =>
            {
                int b = band();
                bool act = BandActive(b);
                track.IsOn = act && On(BandOn(b));
                track.IsDim = !act;
            });
            return host;
        }

        private Control SoloBtn(Func<int> band)
        {
            var txt = new TextBlock { Text = "S", FontSize = 8, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var btn = new Border { Width = 15, Height = 15, CornerRadius = NotaRadius.Cell, Background = OffPill, Cursor = new Cursor(StandardCursorType.Hand), Child = txt };
            btn.PointerPressed += (_, e) =>
            {
                int b = band();
                if (!e.GetCurrentPoint(btn).Properties.IsLeftButtonPressed || !BandActive(b)) return;
                SetP(Solo, Sel(Solo, 4) == b + 1 ? 0f : (b + 1) / 3f);
                SelectBand(b);
                e.Handled = true;
            };
            ToolTip.SetTip(btn, Loc.T("device.prism.solo_a_band_hear_only"));
            _readouts.Add(() =>
            {
                int b = band();
                bool act = BandActive(b), on = act && Sel(Solo, 4) == b + 1;
                btn.Background = on ? NotaPalette.Solo : OffPill;
                txt.Foreground = on ? NotaPalette.TextOnAccent : act ? Txt2 : DimC;
            });
            return btn;
        }

        internal Control BandHeader(int b, bool openDetail)
            => new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
                Children = { BandOnBtn(() => b, BandOn(b)), BandNameBtn(b, openDetail), SoloBtn(() => b) } };

        public Control BandBar()
            => CardLayout.Line(6, BandChips(), CardLayout.Line(3, BandOnBtn(() => _band), SoloBtn(() => _band)));

        public Control BandChips()
        {
            var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            foreach (int b in DisplayOrder)
            {
                int bb = b;
                var txt = new TextBlock { Text = PrismInk.Names[bb], FontSize = 8, VerticalAlignment = VerticalAlignment.Center };
                var c = new Border { Height = 15, Padding = new Thickness(6, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1), Cursor = new Cursor(StandardCursorType.Hand), Child = txt };
                c.PointerPressed += (_, e) => { SelectBand(bb); e.Handled = true; };
                _readouts.Add(() =>
                {
                    bool on = bb == _band && BandActive(bb), act = BandActive(bb);
                    c.BorderBrush = on ? NotaPalette.Accent : NotaPalette.BorderStrong;
                    c.Background = on ? NotaPalette.AccentSubtle : Brushes.Transparent;
                    txt.Foreground = on ? NotaPalette.AccentBright : act ? Txt2 : DimC;
                    txt.FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal;
                });
                chips.Children.Add(c);
            }
            return chips;
        }

        public PrismSpectrum Spectrum(bool compact)
        {
            var spec = new PrismSpectrum(_edit) { Compact = compact, DefaultLow = Def(XoverLow), DefaultHigh = Def(XoverHigh) };
            spec.CrossoverChanged += (h, v) => Raw(h == 0 ? XoverLow : XoverHigh, (float)v);
            spec.DragStarted += h => Begin(h == 0 ? XoverLow : XoverHigh);
            spec.DragEnded += h => End(h == 0 ? XoverLow : XoverHigh);
            spec.BandClicked += b => SelectBand(b);
            ValueEntry.AttachHandles(spec, [SplitField(false)], [SplitField(true)]);
            ToolTip.SetTip(spec, MenuKit.Keys(Loc.T("device.prism.input_spectrum_fill_and_output")));
            _readouts.Add(() => { spec.Set(P(XoverLow), P(XoverHigh), BandCount(), _band, Sc(S_SampleRate), DynDb(0), DynDb(1), DynDb(2)); spec.Tick(); });
            return spec;
        }

        // ---- Tab 0: Dynamics --------------------------------------------------------------
        private const string DynamicsCols = "65,56,*,38,40,44";

        public Control DynamicsTab()
        {
            var overview = new Grid { ColumnDefinitions = new ColumnDefinitions("*,108"), ColumnSpacing = 6, Margin = new Thickness(4, 0) };
            overview.Children.Add(Spectrum(compact: true));
            var cuts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                Children = { SplitKnob(false, inline: true, cellW: 52), SplitKnob(true, inline: true, cellW: 52) } };
            overview.Children.Add(Col(cuts, 1));

            var legend = new Grid { ColumnDefinitions = new ColumnDefinitions(DynamicsCols), ColumnSpacing = 4, Margin = new Thickness(4, 0) };
            TextBlock CenterLbl(string t, IBrush c) { var tb = Mono(t, 7, c); tb.HorizontalAlignment = HorizontalAlignment.Center; return tb; }
            legend.Children.Add(Col(CenterLbl(Loc.T("device.prism.below"), TealLit), 1));
            legend.Children.Add(Col(CenterLbl(Loc.T("device.prism.above"), RoseLit), 3));
            legend.Children.Add(Col(CenterLbl(Loc.T("device.prism.gain_db"), MutedC), 4));
            legend.Children.Add(Col(CenterLbl(Loc.T("device.prism.change"), MutedC), 5));

            var grid = new Grid { RowDefinitions = new RowDefinitions("44,13,*,*,*"), Margin = new Thickness(5, 3, 5, 2) };
            grid.Children.Add(overview);
            grid.Children.Add(GRow(new Border { BorderBrush = BorderIn, BorderThickness = new Thickness(0, 0, 0, 1), Child = legend }, 1));
            for (int r = 0; r < 3; r++)
                grid.Children.Add(GRow(DynamicsRow(DisplayOrder[r], r == 2), r + 2));
            return grid;
        }

        private Control DynamicsRow(int b, bool last)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions(DynamicsCols), ColumnSpacing = 4, Margin = new Thickness(4, 1) };
            g.Children.Add(BandHeader(b, true));
            void EnableBelow() { if (!On(BP(b, BelowOn))) SetP(BP(b, BelowOn), 1f); }
            g.Children.Add(Col(BuildBelowColumn(b, EnableBelow), 1));
            var (lane, plot) = BuildDynamicsPlotLane(b, EnableBelow);
            g.Children.Add(Col(lane, 2));
            g.Children.Add(Col(InlineKnob(BP(b, AboveRatio), _edit.Name(BP(b, AboveRatio)), RatioAF, 36,
                dim: () => !On(BandOn(b)), valueInk: () => P(BP(b, AboveRatio)) > 0.005f ? RoseLit : Txt2,
                tip: Loc.T("device.prism.above_ratio_tooltip")), 3));
            g.Children.Add(Col(InlineKnob(BP(b, Gain), _edit.Name(BP(b, Gain)), v => DbShort((v - 0.5) * 48), 38, bipolar: true,
                dim: () => !On(BandOn(b)), valueInk: () => Math.Abs(P(BP(b, Gain)) - 0.5f) < 0.001f ? Txt2 : TxtC,
                tip: Loc.T("device.prism.band_gain_24_db_drag")), 4));

            var dTxt = Mono("", 8, Txt2); dTxt.HorizontalAlignment = HorizontalAlignment.Center;
            var dBar = new PrismGainChangeBar { Width = 40, Height = 7, HorizontalAlignment = HorizontalAlignment.Center };
            g.Children.Add(Col(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 3, Children = { dTxt, dBar } }, 5));

            var row = new Border { BorderBrush = BorderIn, BorderThickness = new Thickness(0, 0, 0, last ? 0 : 1), Child = g };
            AttachDynamicsRowReadout(b, row, plot, dTxt, dBar);
            return row;
        }

        private Control BuildBelowColumn(int b, Action enableBelow) => new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Children = {
                Toggle(BP(b, BelowOn), ""),
                InlineKnob(BP(b, BelowRatio), _edit.Name(BP(b, BelowRatio)), BelowSignedF, 36, bipolar: true, inverted: true,
                    dim: () => !On(BandOn(b)) || !On(BP(b, BelowOn)),
                    valueInk: () => RatioB(P(BP(b, BelowRatio))) < 0.99 ? TealLit : TxtC,
                    tip: Loc.T("device.prism.below_ratio_tooltip"), beforeDrag: enableBelow,
                    liveText: () => !On(BP(b, BelowOn)) ? Loc.T("device.prism.below_off") : BelowSignedF(P(BP(b, BelowRatio)))),
            }
        };

        private (Grid Lane, PrismDynamicsPlot Plot) BuildDynamicsPlotLane(int b, Action enableBelow)
        {
            var bThr = DragVal(BP(b, BelowThresh), v => ThrF(ThrB(v)), () => On(BandOn(b)) && On(BP(b, BelowOn)) ? TealLit : DimC, BandThreshField(b, false), 44,
                TextAlignment.Left, map: v => ClampBandParam(b, BelowThresh, (float)v), beforeDrag: enableBelow);
            var aThr = DragVal(BP(b, AboveThresh), v => ThrF(ThrA(v)), () => On(BandOn(b)) ? RoseLit : DimC, BandThreshField(b, true), 44,
                TextAlignment.Right, map: v => ClampBandParam(b, AboveThresh, (float)v));
            var thRow = new DockPanel { LastChildFill = false, Height = 12, Children = { Docked(bThr, Dock.Left), Docked(aThr, Dock.Right) } };

            int FieldParam(int field) => BP(b, field);
            var plot = new PrismDynamicsPlot { Height = 32, ReadParam = f => P(FieldParam(f)) };
            plot.DragStarted += f => { if (f == BelowRatio) enableBelow(); Begin(FieldParam(f)); };
            plot.Dragged += (f, v) => { Raw(FieldParam(f), ClampBandParam(b, f, (float)v)); SyncAll(); };
            plot.BothThresholdsDragged += (lo, hi) =>
            {
                if (Math.Abs(lo - P(BP(b, BelowThresh))) > 1e-4 && Math.Abs(hi - P(BP(b, AboveThresh))) < 1e-4) enableBelow();
                Raw(BP(b, BelowThresh), (float)lo); Raw(BP(b, AboveThresh), (float)hi); SyncAll();
            };
            plot.DragEnded += f => End(FieldParam(f));
            plot.ResetRequested += f => { int p = FieldParam(f); SetP(p, Def(p)); SyncAll(); };
            ValueEntry.AttachHandles(plot, [BandThreshField(b, false)], [RatioBelowField(b)], [BandThreshField(b, true)], [PF(BP(b, AboveRatio), _edit.Name(BP(b, AboveRatio)), RatioAF)]);
            ToolTip.SetTip(plot, MenuKit.Keys(Loc.T("device.prism.drag_edge_or_spring")));

            var lane = new Grid { RowDefinitions = new RowDefinitions("12,32"), VerticalAlignment = VerticalAlignment.Center };
            lane.Children.Add(thRow); lane.Children.Add(GRow(plot, 1));
            return (lane, plot);
        }

        private void AttachDynamicsRowReadout(int b, Border row, PrismDynamicsPlot plot, TextBlock dTxt, PrismGainChangeBar dBar)
        {
            _readouts.Add(() =>
            {
                bool act = BandActive(b), bOn = On(BandOn(b)), belOn = bOn && On(BP(b, BelowOn));
                double depth = P(Amount), up = P(Upward), down = P(Downward);
                double loPos = Position(BelowThresh, P(BP(b, BelowThresh)));
                double hiPos = Position(AboveThresh, P(BP(b, AboveThresh)));
                double loSlope = bOn ? BelowSlope(P(BP(b, BelowRatio)), depth, up) : 0;
                double hiSlope = bOn ? P(BP(b, AboveRatio)) * depth * down : 0;
                int s = Sel(Solo, 4) - 1;
                plot.Set(loPos, hiPos, belOn, loSlope, hiSlope,
                    PeakSc(S_InPeakL0 + b), PeakSc(S_InPeakR0 + b), PeakSc(S_WetPeakL0 + b), PeakSc(S_WetPeakR0 + b),
                    act, s < 0 || s == b, bypassed: !bOn);
                double dyn = bOn ? DynDb(b) : 0;
                dTxt.Text = !act ? "—" : DbShort(dyn);
                dTxt.Foreground = !act || !bOn ? DimC : dyn > 0.05 ? TealLit : dyn < -0.05 ? RoseLit : Txt2;
                dBar.Set(dyn, On(PeakHold), act && bOn);
                Inactive.Set(row, !act);
            });
        }
    }
}
