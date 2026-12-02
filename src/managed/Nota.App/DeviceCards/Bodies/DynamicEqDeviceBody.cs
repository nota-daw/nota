// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Built-in Nota Dynamic EQ-8 body (device kind 13, 700 × 260 L, 260 S, XL panel & Popout):
// Shares the EqBottomDock (8 band cards + dynamic GR bar, 10 shape glyphs, 6..96/Brick slope,
// St/M/S/L/R channel, Solo headphones, Note) & floating top overlay bar; L right panel fits
// Freq/Gain/Q, Static/Duck/Lift + Auto Thresh, Thresh + live meter, Range + flip, Timing/Knee/
// Key/Phase/Lookahead popover (all inline in XL / Popout), and Output.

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
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class DynamicEqDeviceBody : IDeviceBody
{
    public double Width => 700;
    public double WidthFor(IAudioEngine engine, int trackId, int deviceIndex) => CardLayout.WidthFor(engine, trackId, deviceIndex, Width);
    public Control? HeaderAccessory(DeviceCardContext ctx, int deviceIndex) => CardLayout.SizeToggle(ctx, deviceIndex, xl: true);
    public bool SupportsXl => true;
    public bool FullBleed => true;
    public string? Subtitle => "Dynamic EQ";

    public Control Build(DeviceCardContext ctx, int index)
    {
        var engine = ctx.Engine;
        int track = ctx.TrackId, di = index;
        int pc = Math.Min(engine.DeviceParamCount(track, di), DynEq.ParamCount);
        var mn = new float[DynEq.ParamCount];
        var mx = new float[DynEq.ParamCount];
        for (int p = 0; p < DynEq.ParamCount; p++)
        {
            mn[p] = p < pc ? engine.DeviceParamMin(track, di, p) : 0;
            mx[p] = p < pc ? engine.DeviceParamMax(track, di, p) : 1;
            if (mx[p] <= mn[p]) mx[p] = mn[p] + 1;
        }
        float P(int p) => p < pc ? engine.DeviceGetParam(track, di, p)
            : p == DynEq.AnalyzerP ? EqMath.AnaPost : p == DynEq.AnaRangeP ? 1f : p == DynEq.GraphRangeP ? 3f : p == DynEq.AnaTiltP ? 3f : 0f;
        float B(int b, int f) => P(DynEq.P(b, f));
        void Begin(int p) { if (p < pc) engine.BeginAutomationWrite(track, AutomationTarget.DeviceParam, di, p, ""); }
        void End(int p) { if (p < pc) engine.EndAutomationWrite(track, AutomationTarget.DeviceParam, di, p, ""); }
        void Raw(int p, float v) { if (p < pc) engine.DeviceSetParam(track, di, p, Math.Clamp(v, mn[p], mx[p])); }
        void SetP(int p, float v) { Begin(p); Raw(p, v); End(p); }
        void Learn(Control c, int p) { if (p < pc) MidiLearn.Bind(c, MidiTarget.DeviceParam(track, di, p), engine.DeviceParamName(track, di, p)); }

        var readouts = new List<Action>();
        var bandReadouts = new List<Action>();
        var scope = new float[DynEq.kExtendedScope];
        int scN = 0;
        var curve = new DynamicEqCurve(engine, track, di);
        EqBottomDock? dock = null;

        void RefreshAll()
        {
            for (int i = 0; i < readouts.Count; i++) readouts[i]();
            for (int i = 0; i < bandReadouts.Count; i++) bandReadouts[i]();
            dock?.Sync();
            curve.InvalidateVisual();
        }

        int Sel() => curve.SelectedBand;
        bool BandOn(int b) => B(b, DynEq.On) > 0.5f;
        int TypeOf(int b) => Math.Clamp((int)Math.Round(B(b, DynEq.TypeF)), 0, EqMath.NumTypes - 1);
        int ModeOf(int b) => Math.Clamp((int)Math.Round(B(b, DynEq.ModeF)), 0, 2);
        bool DynMaster() => P(DynEq.DynamicsP) >= 0.5f;
        bool Capable(int b) => DynEq.HasGain(TypeOf(b));
        bool IsDyn(int b) => DynMaster() && BandOn(b) && Capable(b) && ModeOf(b) != DynEq.Static;
        bool KeyExt(int b) => P(DynEq.SidechainP) >= 0.5f || P(DynEq.KeyBase + b) >= 0.5f;
        bool AutoThr(int b) => P(DynEq.AutoThreshBase + b) >= 0.5f;
        bool LookaheadOn() => P(DynEq.LookaheadP) >= 0.5f;
        int PhaseOf() => Math.Clamp((int)Math.Round(P(DynEq.PhaseModeP)), 0, 1);
        bool textOk = engine is not System.Reflection.DispatchProxy || engine is CardSizeEngineProxy;

        IBrush DirInk(int b, bool bright = false) => B(b, DynEq.RangeF) >= 0
            ? (bright ? NotaPalette.TextPrimary : ModInkBright)
            : (bright ? ModInkBright : ModInk);

        static TextBlock Caps(string t, IBrush? c = null, double fs = NotaType.KnobLabel) => new()
        { Text = NotaText.Label(t), FontSize = fs, FontWeight = FontWeight.Medium, Foreground = c ?? TextTertiary, VerticalAlignment = VerticalAlignment.Center };
        static TextBlock Mono(string t, double fs, IBrush c)
        { var tb = new TextBlock { Text = t, FontSize = fs, Foreground = c, VerticalAlignment = VerticalAlignment.Center }; tb.BindResource(TextBlock.FontFamilyProperty, "Font.Measure"); return tb; }
        static T Docked<T>(T c, Dock d) where T : Control { DockPanel.SetDock(c, d); return c; }
        static T Col<T>(T c, int col) where T : Control { Grid.SetColumn(c, col); return c; }

        int Src() => engine.DeviceSidechainSource(track, di);
        void ShowKeyMenu(Control at) => EqActions.ShowSidechainMenu(at, engine, track, di, () => { ctx.NotifyChanged(); RefreshAll(); });

        void OpenNote(int b, Control anchor, bool atPointer)
            => EqBodyChrome.OpenNoteFlyout(engine, track, di, b, TypeOf(b), anchor, atPointer, RefreshAll);
        if (textOk) curve.NoteRequested += b => OpenNote(b, curve, atPointer: true);

        dock = new EqBottomDock(
            engine, track, di,
            () => Sel(), b => curve.IsMultiSelected(b), (b, multi) => curve.SelectBandWithModifier(b, multi),
            b => DynEq.P(b, DynEq.On), b => DynEq.P(b, DynEq.TypeF), b => DynEq.P(b, DynEq.FreqF),
            b => DynEq.P(b, DynEq.GainF), b => DynEq.P(b, DynEq.QF),
            b => DynEq.SlopeBase + b, b => DynEq.ChannelBase + b, DynEq.SoloP,
            () => DynMaster(),
            b =>
            {
                double r = Math.Abs(B(b, DynEq.RangeF));
                return IsDyn(b) && r > 0.05 ? (float)Math.Clamp(Math.Abs(curve.Gr(b)) / r, 0, 1) : 0f;
            },
            b => DirInk(b),
            textOk, b => engine.EqBandText(track, di, b, 1), (b, anchor) => OpenNote(b, anchor, atPointer: false), RefreshAll,
            onTypeApplied: (b, ty) =>
            {
                if (!DynEq.HasGain(ty) && ModeOf(b) != DynEq.Static) DynamicEqCurve.SetMode(engine, track, di, b, DynEq.Static);
                SetP(DynEq.P(b, DynEq.TypeF), ty);
            });

        curve.DefaultTip = Loc.T("device.dynamic_eq.drag_a_node_frequency_and") + Loc.T("device.dynamic_eq.double_click_empty_space_a");
        ToolTip.SetTip(curve, curve.DefaultTip);

        var (anaBar, anaSync) = EqBodyChrome.BuildTopOverlayBar(
            engine, track, di, curve, r => { if (r != curve.Reserved) { curve.Reserved = r; curve.InvalidateVisual(); } },
            DynEq.AnalyzerP, DynEq.AnaRangeP, DynEq.AnaPeakP, DynEq.AnaTiltP, DynEq.AnaSpeedP, DynEq.AnaFreezeP,
            DynEq.CollisionP, DynEq.GraphRangeP, DynEq.PianoRulerP, DynEq.LabelsP, textOk, RefreshAll,
            () => ctx.NotifyChanged());
        readouts.Add(anaSync);

        // Top-right Master Dynamic switch inside the graph corner
        var dynSw = Switch("Dynamic", DynMaster, () => { SetP(DynEq.DynamicsP, DynMaster() ? 0 : 1); RefreshAll(); }, out var dynSync);
        dynSw.HorizontalAlignment = HorizontalAlignment.Right;
        dynSw.VerticalAlignment = VerticalAlignment.Top;
        dynSw.Margin = new Thickness(5, 3);
        Learn(dynSw, DynEq.DynamicsP);
        ToolTip.SetTip(dynSw, Loc.T("device.dynamic_eq.dynamic_off_parks_every_band"));
        readouts.Add(dynSync);

        Control GraphPanel() => new RuleSection
        {
            Margin = new Thickness(0, 0, 5, 0),
            Child = new DockPanel
            {
                LastChildFill = true,
                Children =
                {
                    dock.Control,
                    new Border { Padding = new Thickness(4), Child = new Panel { Children = { curve, anaBar, dynSw } } },
                },
            },
        };

        var bandHost = new ContentControl();
        bool showFullInline = ctx.Popout || DeviceView.Size(engine, track, di) == CardSize.XL;

        Control BandPanel(int b)
        {
            bandReadouts.Clear();
            int pOn = DynEq.P(b, DynEq.On), pF = DynEq.P(b, DynEq.FreqF), pG = DynEq.P(b, DynEq.GainF),
                pQ = DynEq.P(b, DynEq.QF), pMode = DynEq.P(b, DynEq.ModeF), pThr = DynEq.P(b, DynEq.ThrF),
                pRange = DynEq.P(b, DynEq.RangeF), pAtk = DynEq.P(b, DynEq.AtkF), pRel = DynEq.P(b, DynEq.RelF),
                pKey = DynEq.KeyBase + b, pAutoThr = DynEq.AutoThreshBase + b, pKnee = DynEq.KneeBase + b;

            bool IsLog(int p) => p == pF || p == pQ || p == pAtk || p == pRel;
            double ToN(int p, double v) => IsLog(p)
                ? Math.Log(Math.Clamp(v, mn[p], mx[p]) / mn[p]) / Math.Log(mx[p] / mn[p])
                : (Math.Clamp(v, mn[p], mx[p]) - mn[p]) / (mx[p] - mn[p]);
            double FromN(int p, double n) { n = Math.Clamp(n, 0, 1); return IsLog(p) ? mn[p] * Math.Pow(mx[p] / mn[p], n) : mn[p] + n * (mx[p] - mn[p]); }
            double DefOf(int p) => p == pF ? 1000 : p == pQ ? 0.71 : p == pKnee ? 6.0 : engine.DeviceParamDefault(track, di, p);

            var badgeTxt = Mono((b + 1).ToString(), 8, OnAccent); badgeTxt.FontWeight = FontWeight.Bold; badgeTxt.HorizontalAlignment = HorizontalAlignment.Center;
            var badge = new Border { Width = 13, Height = 13, CornerRadius = NotaRadius.Group, VerticalAlignment = VerticalAlignment.Center, Child = badgeTxt };
            var name = new TextBlock { FontSize = 9, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            var onSw = Switch(Loc.T("common.on"), () => BandOn(b), () => { SetP(pOn, BandOn(b) ? 0 : 1); RefreshAll(); }, out var onSync);
            Learn(onSw, pOn);
            ToolTip.SetTip(onSw, Loc.T("device.dynamic_eq.band_on_off_leaves_the"));
            bandReadouts.Add(onSync);
            bandReadouts.Add(() =>
            {
                bool on = BandOn(b);
                badge.Background = on ? AccentBright : NotaPalette.TextAxis;
                badgeTxt.Foreground = on ? OnAccent : TextTertiary;
                name.Text = EqMath.TypeName(TypeOf(b));
                name.Foreground = on ? TextPrimary : TextTertiary;
            });
            var head = new DockPanel { Height = 20, Margin = new Thickness(8, 0), Children = { Docked(onSw, Dock.Right), badge, name } };
            var headBorder = new Border { BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1), Child = head };

            Control K(int p, string label, Func<string> fmt, string tip, Func<string>? liveLabel = null, Func<bool>? inactive = null)
            {
                var val = Mono(fmt(), 7, TextPrimary);
                var knob = new Knob(ToN(p, P(p)), 1.0) { Accent = true, Bipolar = p == pG, Default = ToN(p, DefOf(p)), Width = 32, Height = 32 };
                knob.ValueChanged += v => { Raw(p, (float)FromN(p, v)); val.Text = fmt(); RefreshAll(); };
                knob.GestureBegin += () => Begin(p); knob.GestureEnd += () => End(p);
                Learn(knob, p);
                ToolTip.SetTip(knob, tip);
                var cell = KnobCell(label, knob, val, 54);
                TextBlock? lbl = null;
                if (cell is Panel pl) foreach (var c in pl.Children) if (c is TextBlock tb && tb != val) { lbl = tb; break; }
                bool? wasInactive = null;
                bandReadouts.Add(() =>
                {
                    if (!knob.Dragging) { double c = ToN(p, P(p)); if (Math.Abs(c - knob.Value) > 1e-4) knob.Value = c; }
                    val.Text = fmt();
                    if (lbl is not null && liveLabel is not null) lbl.Text = liveLabel();
                    bool ina = inactive?.Invoke() ?? false;
                    if (wasInactive != ina) { Inactive.Set(cell, ina); wasInactive = ina; }
                });
                return cell;
            }
            var knobs = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,*,*"),
                Children =
                {
                    K(pF, Loc.T("common.freq"), () => DynEq.HzShort(B(b, DynEq.FreqF)) + (B(b, DynEq.FreqF) < 1000 ? "\u2009Hz" : ""), Loc.T("device.dynamic_eq.frequency_or_drag_the_node")),
                    Col(K(pG, Loc.T("common.gain"), () => Capable(b) ? DynEq.Db(B(b, DynEq.GainF)) + "\u2009dB" : "—", Loc.T("device.dynamic_eq.gain_the_static_gain_or"),
                        inactive: () => !Capable(b)), 1),
                    Col(K(pQ, "Q", () => NotaNum.F($"{B(b, DynEq.QF):0.00}"), Loc.T("device.dynamic_eq.q_the_width_the_resonance"),
                        liveLabel: () => TypeOf(b) is DynEq.LowCut or DynEq.HighCut ? NotaText.Label(Loc.T("device.eq.reso")) : "Q", inactive: () => !EqMath.HasQ(TypeOf(b))), 2),
                },
            };

            // Dynamics mode + Auto Thresh pill
            var modeSeg = Segments(DynEq.ModeNames, () => ModeOf(b), i =>
            {
                if (i != DynEq.Static && !Capable(b)) return;
                DynamicEqCurve.SetMode(engine, track, di, b, i);
                RefreshAll();
            }, out var modeSync, padX: 5, dim: () => !Capable(b));
            Learn(modeSeg, pMode);
            ToolTip.SetTip(modeSeg, Loc.T("device.dynamic_eq.static_a_plain_eq_band") + Loc.T("device.dynamic_eq.lift_acts_as_it_falls"));

            var autoTxt = Mono(Loc.T("device.dynamic_eq.auto"), 8, TextSecondary);
            var autoBtn = new Border
            {
                Height = 16, Padding = new Thickness(5, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand), Child = autoTxt,
            };
            ToolTip.SetTip(autoBtn, Loc.T("device.dynamic_eq.auto_thresh_tip"));
            autoBtn.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(autoBtn).Properties.IsLeftButtonPressed) return;
                SetP(pAutoThr, AutoThr(b) ? 0 : 1);
                RefreshAll();
                e.Handled = true;
            };
            bandReadouts.Add(() =>
            {
                modeSync();
                bool on = AutoThr(b);
                autoBtn.Background = on ? NotaPalette.AccentSubtle : Sunken;
                autoBtn.BorderBrush = on ? Brass : BorderDef;
                autoTxt.Foreground = on ? AccentBright : TextSecondary;
                Inactive.Set(autoBtn, !IsDyn(b));
            });
            var modeRow = new Border
            {
                BorderBrush = NotaPalette.GraphBorder, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 4, 0, 0),
                Child = new DockPanel { Children = { Docked(autoBtn, Dock.Right), Docked(modeSeg, Dock.Left) } },
            };

            bool DynOp() => IsDyn(b);
            Control DynSlider(string label, int p, Func<string> fmt, string tip, Func<double>? getN = null, Action<double>? setN = null,
                Func<double>? marker = null, Func<IBrush?>? ink = null, Action? reset = null, Control? valueCtl = null, Func<bool>? forceDim = null)
            {
                getN ??= () => ToN(p, P(p));
                setN ??= n => Raw(p, (float)FromN(p, n));
                reset ??= () => SetP(p, (float)DefOf(p));
                var trk = new SliderTrack { Reset = () => { reset(); RefreshAll(); } };
                trk.Changed += v => { setN(v); RefreshAll(); };
                trk.GestureBegin += () => Begin(p); trk.GestureEnd += () => End(p);
                Learn(trk, p);
                ToolTip.SetTip(trk, tip);
                var val = Mono(fmt(), 8, TextPrimary); val.TextAlignment = TextAlignment.Right; val.HorizontalAlignment = HorizontalAlignment.Right;
                if (valueCtl is null) ValueEntry.Attach(val, getN, setN, fmt, () => Begin(p), () => End(p), RefreshAll, control: trk);
                var lbl = Caps(label);
                bandReadouts.Add(() =>
                {
                    bool op = DynOp() && !(forceDim?.Invoke() ?? false);
                    if (!trk.Dragging) trk.Norm = getN();
                    trk.IsDim = !op;
                    trk.Ink = ink?.Invoke();
                    trk.Marker = marker is not null && op ? marker() : double.NaN;
                    val.Text = fmt();
                    val.Foreground = op ? TextPrimary : TextDisabled;
                    lbl.Foreground = op ? TextTertiary : TextDisabled;
                });
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("42,*,42"), ColumnSpacing = 4, Height = 12 };
                g.Children.Add(lbl);
                g.Children.Add(Col(trk, 1));
                g.Children.Add(Col(valueCtl ?? val, 2));
                if (valueCtl is Border { Child: Panel vp }) vp.Children.Add(val);
                return g;
            }

            float Rng() => B(b, DynEq.RangeF);
            var flip = new Border { Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), HorizontalAlignment = HorizontalAlignment.Right, Child = new Panel() };
            ToolTip.SetTip(flip, Loc.T("device.dynamic_eq.flip_cut_boost_a_duck"));
            flip.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(flip).Properties.IsLeftButtonPressed) return;
                float r = Rng(); if (Math.Abs(r) < 0.05f) r = ModeOf(b) == DynEq.Lift ? -6 : 6;
                SetP(pRange, -r); RefreshAll(); e.Handled = true;
            };

            var threshRow = DynSlider(Loc.T("device.dynamic_eq.thresh"), pThr, () => AutoThr(b) ? Loc.T("device.dynamic_eq.auto") : NotaNum.F($"{B(b, DynEq.ThrF):0}\u2009dB"),
                Loc.T("device.dynamic_eq.threshold_where_the_band_starts"),
                marker: () => ToN(pThr, Math.Max(mn[pThr], curve.Level(b))),
                forceDim: () => AutoThr(b));
            var rangeRow = DynSlider(Loc.T("common.range"), pRange, () => (Rng() >= 0 ? "↑ " : "↓ ") + NotaNum.F($"{Math.Abs(Rng()):0.0}"),
                Loc.T("device.dynamic_eq.range_how_far_the_gain"),
                getN: () => Math.Abs(Rng()) / 30.0,
                setN: n => { float sgn = Rng() > 0 || (Math.Abs(Rng()) < 0.05f && ModeOf(b) == DynEq.Lift) ? 1 : -1; Raw(pRange, sgn * (float)(Math.Clamp(n, 0, 1) * 30.0)); },
                ink: () => DirInk(b), reset: () => SetP(pRange, ModeOf(b) == DynEq.Lift ? 6 : -6), valueCtl: flip);

            Control KeySegControl()
            {
                var ks = Segments(new[] { "Self", "Ext" }, () => KeyExt(b) ? 1 : 0, i =>
                {
                    if (i == 0)
                    {
                        if (P(DynEq.SidechainP) >= 0.5f)
                        {
                            for (int o = 0; o < DynEq.Bands; o++) if (o != b) SetP(DynEq.KeyBase + o, 1);
                            SetP(DynEq.SidechainP, 0);
                        }
                        SetP(pKey, 0);
                    }
                    else { bool was = KeyExt(b); SetP(pKey, 1); if (was || Src() < 0) ShowKeyMenu(bandHost); }
                    RefreshAll();
                }, out var keySync);
                Learn(ks, pKey);
                ToolTip.SetTip(ks, Loc.T("device.dynamic_eq.key_self_the_band_listens"));
                bandReadouts.Add(keySync);
                return ks;
            }

            Control BuildTimingAndEngineControls()
            {
                var atkRow = DynSlider(Loc.T("common.attack"), pAtk, () => DynEq.Ms(B(b, DynEq.AtkF)), Loc.T("device.dynamic_eq.attack_how_fast_the_band"));
                var relRow = DynSlider(Loc.T("common.release"), pRel, () => DynEq.Ms(B(b, DynEq.RelF)), Loc.T("device.dynamic_eq.release_how_fast_it_returns"));
                var kneeRow = DynSlider(Loc.T("device.dynamic_eq.knee"), pKnee, () => NotaNum.F($"{P(pKnee):0}\u2009dB"), Loc.T("device.dynamic_eq.knee_tip"));
                var phSeg = Segments(new[] { Loc.T("device.eq.phase.zero"), Loc.T("device.eq.phase.natural") }, PhaseOf,
                    i => { SetP(DynEq.PhaseModeP, i); RefreshAll(); }, out var phSync, padX: 4);
                var lookSw = Switch(Loc.T("device.dynamic_eq.lookahead"), LookaheadOn,
                    () => { SetP(DynEq.LookaheadP, LookaheadOn() ? 0 : 1); RefreshAll(); }, out var lookSync);
                ToolTip.SetTip(lookSw, Loc.T("device.dynamic_eq.lookahead_tip"));
                bandReadouts.Add(() => { phSync(); lookSync(); });
                var keyRow = new DockPanel { Children = { Docked(Caps(Loc.T("device.dynamic_eq.key")), Dock.Left), new Border { HorizontalAlignment = HorizontalAlignment.Right, Child = KeySegControl() } } };
                var engRow = new DockPanel { Children = { Docked(lookSw, Dock.Right), phSeg } };
                return new StackPanel { Spacing = 5, Children = { atkRow, relRow, kneeRow, keyRow, engRow } };
            }

            Control timingSlot;
            if (showFullInline)
            {
                timingSlot = BuildTimingAndEngineControls();
            }
            else
            {
                var timingVal = Mono("", 8, TextSecondary);
                var timingChev = new Glyph(GlyphKind.ChevronDown, 7) { Foreground = TextSecondary };
                var timingBtn = new Border
                {
                    Height = 18, Padding = new Thickness(6, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
                    Background = Sunken, BorderBrush = BorderDef, Cursor = new Cursor(StandardCursorType.Hand),
                    Child = new DockPanel
                    {
                        Children =
                        {
                            Docked(Caps(Loc.T("device.dynamic_eq.timing")), Dock.Left),
                            Docked(timingChev, Dock.Right),
                            new Border { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 4, 0), Child = timingVal },
                        },
                    },
                };
                ToolTip.SetTip(timingBtn, Loc.T("device.dynamic_eq.timing_tip"));
                timingBtn.PointerPressed += (_, e) =>
                {
                    if (!e.GetCurrentPoint(timingBtn).Properties.IsLeftButtonPressed) return;
                    var fly = new Flyout
                    {
                        Placement = PlacementMode.LeftEdgeAlignedTop,
                        Content = new Border { Width = 210, Padding = new Thickness(6), Child = BuildTimingAndEngineControls() },
                    };
                    fly.ShowAt(timingBtn);
                    for (int i = 0; i < bandReadouts.Count; i++) bandReadouts[i]();
                    e.Handled = true;
                };
                bandReadouts.Add(() =>
                {
                    string la = LookaheadOn() ? "\u2009·\u2009" + Loc.T("device.dynamic_eq.lookahead") : "";
                    string ky = KeyExt(b) ? "\u2009·\u2009" + Loc.T("arrangement.ext") : "";
                    timingVal.Text = $"{DynEq.Ms(B(b, DynEq.AtkF))}/{DynEq.Ms(B(b, DynEq.RelF))}{ky}{la}";
                });
                timingSlot = timingBtn;
            }

            // Global Output slider at bottom of Right panel
            var outTrk = new SliderTrack { Bipolar = true, Ink = Teal, Reset = () => { SetP(DynEq.OutputP, 0); RefreshAll(); } };
            outTrk.Changed += v => { Raw(DynEq.OutputP, (float)(mn[DynEq.OutputP] + v * (mx[DynEq.OutputP] - mn[DynEq.OutputP]))); RefreshAll(); };
            outTrk.GestureBegin += () => Begin(DynEq.OutputP); outTrk.GestureEnd += () => End(DynEq.OutputP);
            Learn(outTrk, DynEq.OutputP);
            var outVal = Mono("", 8, TextPrimary); outVal.TextAlignment = TextAlignment.Right; outVal.HorizontalAlignment = HorizontalAlignment.Right;
            ValueEntry.Attach(outVal, () => (P(DynEq.OutputP) - mn[DynEq.OutputP]) / (mx[DynEq.OutputP] - mn[DynEq.OutputP]),
                v => Raw(DynEq.OutputP, (float)(mn[DynEq.OutputP] + v * (mx[DynEq.OutputP] - mn[DynEq.OutputP]))),
                () => DynEq.Db(P(DynEq.OutputP)) + "\u2009dB", () => Begin(DynEq.OutputP), () => End(DynEq.OutputP), RefreshAll, control: outTrk);
            bandReadouts.Add(() =>
            {
                if (!outTrk.Dragging) outTrk.Norm = (P(DynEq.OutputP) - mn[DynEq.OutputP]) / (mx[DynEq.OutputP] - mn[DynEq.OutputP]);
                outVal.Text = DynEq.Db(P(DynEq.OutputP)) + "\u2009dB";
                outVal.Foreground = Math.Abs(P(DynEq.OutputP)) > 0.05 ? TextPrimary : TextSecondary;
            });
            var outRow = new Border
            {
                BorderBrush = NotaPalette.GraphBorder, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 4, 0, 0),
                Child = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("42,*,42"), ColumnSpacing = 4, Height = 12,
                    Children = { Caps(Loc.T("common.output")), Col(outTrk, 1), Col(outVal, 2) },
                },
            };

            Control panelBody;
            if (showFullInline)
            {
                var xlStack = new StackPanel { Spacing = 5, Margin = new Thickness(8, 5, 8, 5), Children = { knobs, modeRow, threshRow, rangeRow, timingSlot } };
                if (textOk)
                {
                    string LabelOf(int k) => engine.EqBandText(track, di, k, 0);
                    string NoteOf(int k) => engine.EqBandText(track, di, k, 1);
                    void SetText(int k, string lb, string nt) { engine.EqSetBandText(track, di, k, lb, nt); RefreshAll(); }
                    var labBox = new TextBox
                    {
                        Text = LabelOf(b), MaxLength = 24, AcceptsReturn = true, FontSize = 9, MinHeight = 18, Height = 18,
                        Padding = new Thickness(4, 1), VerticalContentAlignment = VerticalAlignment.Center, PlaceholderText = Loc.T("device.eq.name_this_band"),
                    };
                    EqBodyChrome.FlattenLabel(labBox);
                    labBox.LostFocus += (_, _) => { if ((labBox.Text ?? "") != LabelOf(b)) SetText(b, labBox.Text ?? "", NoteOf(b)); };
                    var noteBox = new TextBox
                    {
                        Text = NoteOf(b), MaxLength = 2000, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                        FontSize = 9, Height = 36, Padding = new Thickness(4, 2),
                        PlaceholderText = Loc.T("device.eq.what_this_band_is_for"),
                    };
                    noteBox.LostFocus += (_, _) => { if ((noteBox.Text ?? "") != NoteOf(b)) SetText(b, LabelOf(b), noteBox.Text ?? ""); };
                    bandReadouts.Add(() =>
                    {
                        if (!labBox.IsFocused && (labBox.Text ?? "") != LabelOf(b)) labBox.Text = LabelOf(b);
                        if (!noteBox.IsFocused && (noteBox.Text ?? "") != NoteOf(b)) noteBox.Text = NoteOf(b);
                    });
                    xlStack.Children.Add(new DockPanel { Children = { Docked(new Border { Width = 42, Child = Caps(Loc.T("device.eq.label_watermark")) }, Dock.Left), labBox } });
                    xlStack.Children.Add(noteBox);
                }

                // Inline Sidechain Key track selector + live telemetry readout
                var scBtn = EqActions.BuildSidechainDropdown(engine, track, di, () => { ctx.NotifyChanged(); RefreshAll(); }, out var scSync);
                var meterTxt = Mono("", 8, TextSecondary);
                meterTxt.HorizontalAlignment = HorizontalAlignment.Right;
                bandReadouts.Add(() =>
                {
                    scSync();
                    meterTxt.Text = NotaNum.F($"{DynEq.Db(curve.Level(b))}\u2009dBFS · {DynEq.Db(curve.Gr(b))}\u2009dB");
                });
                xlStack.Children.Add(new DockPanel { Children = { Docked(new Border { Width = 42, Child = Caps(Loc.T("device.eq.sidechain_label")) }, Dock.Left), scBtn } });
                xlStack.Children.Add(new DockPanel { Children = { Docked(Caps(Loc.T("device.eq.meters")), Dock.Left), meterTxt } });
                xlStack.Children.Add(outRow);
                panelBody = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = xlStack,
                };
            }
            else
            {
                var body = new Grid
                {
                    RowDefinitions = new RowDefinitions("Auto,*,Auto,*,Auto,2,Auto,*,Auto,*,Auto"),
                    Margin = new Thickness(8, 5, 8, 5),
                };
                void Row(Control c, int r) { Grid.SetRow(c, r); body.Children.Add(c); }
                Row(knobs, 0); Row(modeRow, 2); Row(threshRow, 4); Row(rangeRow, 6); Row(timingSlot, 8); Row(outRow, 10);
                panelBody = body;
            }

            var panel = new DockPanel { LastChildFill = true, Children = { Docked(headBorder, Dock.Top), panelBody } };
            for (int i = 0; i < bandReadouts.Count; i++) bandReadouts[i]();
            return panel;
        }

        Control LargeBody()
        {
            var right = new RuleSection { Width = showFullInline ? 228 : 186, Child = bandHost };
            DockPanel.SetDock(right, Dock.Right);
            bandHost.Content = BandPanel(Sel());
            curve.SelectionChanged += () => { bandHost.Content = BandPanel(Sel()); RefreshAll(); };
            var bodyRow = new DockPanel { LastChildFill = true, Margin = new Thickness(5), Children = { right, GraphPanel() } };
            return new Border { Background = NotaPalette.SurfaceCard, Child = bodyRow };
        }

        Control MiniBody()
        {
            var host = new ContentControl();
            var miniRow = new UniformGrid { Rows = 1, Height = 18, Margin = new Thickness(2, 0) };
            for (int b = 0; b < DynEq.Bands; b++)
            {
                int bb = b;
                var txt = Mono((b + 1).ToString(), 8, TextSecondary);
                txt.HorizontalAlignment = HorizontalAlignment.Center;
                var ch = new Border
                {
                    Margin = new Thickness(1, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
                    Cursor = new Cursor(StandardCursorType.Hand), Child = txt,
                };
                ch.PointerPressed += (_, e) =>
                {
                    if (!e.GetCurrentPoint(ch).Properties.IsLeftButtonPressed) return;
                    if (e.ClickCount == 2) SetP(DynEq.P(bb, DynEq.On), BandOn(bb) ? 0 : 1);
                    curve.SelectedBand = bb; RefreshAll(); e.Handled = true;
                };
                readouts.Add(() =>
                {
                    bool on = BandOn(bb), sel = bb == Sel();
                    txt.Foreground = !on ? TextDisabled : sel ? AccentBright : TextPrimary;
                    ch.Background = sel ? Raised : Sunken;
                    ch.BorderBrush = sel ? Brass : Brushes.Transparent;
                });
                miniRow.Children.Add(ch);
            }
            Control Knobs(int b)
            {
                bandReadouts.Clear();
                int pF = DynEq.P(b, DynEq.FreqF), pG = DynEq.P(b, DynEq.GainF), pQ = DynEq.P(b, DynEq.QF);
                Control K(int p, string label, bool log, Func<string> fmt, Func<bool>? inactive = null, bool bipolar = false)
                {
                    double ToN(double v) => log ? Math.Log(Math.Clamp(v, mn[p], mx[p]) / mn[p]) / Math.Log(mx[p] / mn[p]) : (Math.Clamp(v, mn[p], mx[p]) - mn[p]) / (mx[p] - mn[p]);
                    double FromN(double n) { n = Math.Clamp(n, 0, 1); return log ? mn[p] * Math.Pow(mx[p] / mn[p], n) : mn[p] + n * (mx[p] - mn[p]); }
                    var val = Mono(fmt(), 7, TextPrimary);
                    var knob = new Knob(ToN(P(p)), 1.0) { Accent = true, Bipolar = bipolar, Default = ToN(engine.DeviceParamDefault(track, di, p)), Width = 34, Height = 34 };
                    knob.ValueChanged += v => { Raw(p, (float)FromN(v)); val.Text = fmt(); curve.InvalidateVisual(); RefreshAll(); };
                    knob.GestureBegin += () => Begin(p); knob.GestureEnd += () => End(p);
                    Learn(knob, p);
                    bandReadouts.Add(() =>
                    {
                        if (!knob.Dragging) { double c = ToN(P(p)); if (Math.Abs(c - knob.Value) > 1e-4) knob.Value = c; }
                        val.Text = fmt();
                        if (inactive is not null) knob.IsDim = inactive();
                    });
                    return KnobCell(label, knob, val, 56);
                }
                return new UniformGrid
                {
                    Rows = 1, Margin = new Thickness(0, 6, 0, 0),
                    Children =
                    {
                        K(pF, Loc.T("common.freq"), true, () => DynEq.HzShort(B(b, DynEq.FreqF)) + (B(b, DynEq.FreqF) < 1000 ? "\u2009Hz" : "")),
                        K(pG, Loc.T("common.gain"), false, () => Capable(b) ? DynEq.Db(B(b, DynEq.GainF)) + "\u2009dB" : "—", () => !Capable(b), bipolar: true),
                        K(pQ, "Q", true, () => NotaNum.F($"{B(b, DynEq.QF):0.00}"), () => !EqMath.HasQ(TypeOf(b))),
                        K(DynEq.OutputP, Loc.T("common.output"), false, () => DynEq.Db(P(DynEq.OutputP)) + "\u2009dB", bipolar: true),
                    },
                };
            }
            host.Content = Knobs(Sel());
            curve.SelectionChanged += () => { host.Content = Knobs(Sel()); RefreshAll(); };
            var body = new DockPanel
            {
                LastChildFill = true, Margin = new Thickness(6),
                Children = { Docked(miniRow, Dock.Top), Docked(host, Dock.Bottom), new Border { Margin = new Thickness(0, 4, 0, 0), Child = curve } },
            };
            return new Border { Background = NotaPalette.SurfaceCard, Child = new RuleSection { Margin = new Thickness(5), Child = body } };
        }

        curve.Edited += RefreshAll;
        Control root = CardLayout.IsMini(ctx, di) ? MiniBody() : LargeBody();

        void Refresh()
        {
            scN = engine.DeviceScope(track, di, scope, DynEq.kExtendedScope);
            curve.Update(scope, scN);
            RefreshAll();
        }
        ctx.AddDeviceRefresher(Refresh);
        Refresh();
        return root;
    }
}
