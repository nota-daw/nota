// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Built-in Nota EQ-8 body (device kind 0, 700 × 260 L, 260 S, XL panel & Popout):
// Top-left floating analyzer/overlay bar, top-right Match popover trigger, full-bleed
// Vicanek/Natural/Linear Phase response graph, Ableton EQ Eight-style 2-row bottom dock
// (8 band cards + 10 vector shape glyphs + 6..96 dB/Brick slope + St/M/S/L/R + Solo + Note),
// and a clean right-hand panel for Freq/Gain/Q, Phase Mode, Adaptive Q, Warm Character,
// Auto Gain, Scale, and Output.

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

internal sealed class EqDeviceBody : IDeviceBody
{
    public double Width => 700;
    public double WidthFor(IAudioEngine engine, int trackId, int deviceIndex) => CardLayout.WidthFor(engine, trackId, deviceIndex, Width);
    public Control? HeaderAccessory(DeviceCardContext ctx, int deviceIndex) => CardLayout.SizeToggle(ctx, deviceIndex, xl: true);
    public bool SupportsXl => true;
    public bool FullBleed => true;
    public string? Subtitle => "Equalizer";

    public Control Build(DeviceCardContext ctx, int index)
    {
        var engine = ctx.Engine;
        int track = ctx.TrackId, di = index;
        int pc = Math.Min(engine.DeviceParamCount(track, di), Eq8.ParamCount);
        var mn = new float[Eq8.ParamCount];
        var mx = new float[Eq8.ParamCount];
        for (int p = 0; p < Eq8.ParamCount; p++)
        {
            mn[p] = p < pc ? engine.DeviceParamMin(track, di, p) : 0;
            mx[p] = p < pc ? engine.DeviceParamMax(track, di, p) : 1;
            if (mx[p] <= mn[p]) mx[p] = mn[p] + 1;
        }
        float P(int p) => p < pc ? engine.DeviceGetParam(track, di, p)
            : p == Eq8.ScaleP ? 100f : p == Eq8.AnalyzerP ? Eq8.AnaPost : p == Eq8.AnaRangeP ? 1f : p == Eq8.GraphRangeP ? 3f : p == Eq8.AnaTiltP ? 3f : 0f;
        float B(int b, int f) => P(Eq8.P(b, f));
        void Begin(int p) { if (p < pc) engine.BeginAutomationWrite(track, AutomationTarget.DeviceParam, di, p, ""); }
        void End(int p) { if (p < pc) engine.EndAutomationWrite(track, AutomationTarget.DeviceParam, di, p, ""); }
        void Raw(int p, float v) { if (p < pc) engine.DeviceSetParam(track, di, p, Math.Clamp(v, mn[p], mx[p])); }
        void SetP(int p, float v) { Begin(p); Raw(p, v); End(p); }
        void Learn(Control c, int p) { if (p < pc) MidiLearn.Bind(c, MidiTarget.DeviceParam(track, di, p), engine.DeviceParamName(track, di, p)); }

        var readouts = new List<Action>();
        var bandReadouts = new List<Action>();
        var scope = new float[Eq8.kFullScope];
        int scN = 0;
        var matchState = new Eq8MatchState();

        var curve = new Eq8Curve(engine, track, di);
        EqBottomDock? dock = null;
        void RefreshAll()
        {
            for (int i = 0; i < readouts.Count; i++) readouts[i]();
            for (int i = 0; i < bandReadouts.Count; i++) bandReadouts[i]();
            dock?.Sync();
            curve.InvalidateVisual();
        }
        int Sel() => curve.SelectedBand;
        bool BandOn(int b) => B(b, Eq8.On) > 0.5f;
        int TypeOf(int b) => Math.Clamp((int)Math.Round(B(b, Eq8.TypeF)), 0, EqMath.NumTypes - 1);
        bool Capable(int b) => Eq8.HasGain(TypeOf(b));
        bool Cut(int b) => Eq8.IsCut(TypeOf(b));
        bool AutoOn() => P(Eq8.AutoGainP) >= 0.5f;
        bool AdaptQOn() => P(Eq8.AdaptiveQP) >= 0.5f;
        bool WarmOn() => P(Eq8.CharacterP) >= 0.5f;
        int PhaseOf() => Math.Clamp((int)Math.Round(P(Eq8.PhaseModeP)), 0, 2);
        int LinQualOf() => Math.Clamp((int)Math.Round(P(Eq8.LinQualityP)), 0, 3);
        bool textOk = engine is not System.Reflection.DispatchProxy || engine is CardSizeEngineProxy;
        string LabelOf(int b) => engine.EqBandText(track, di, b, 0);
        void SetLabel(int b, string label) { engine.EqSetBandText(track, di, b, label, engine.EqBandText(track, di, b, 1)); RefreshAll(); }

        static TextBlock Caps(string t, IBrush? c = null, double fs = NotaType.KnobLabel) => new()
        { Text = NotaText.Label(t), FontSize = fs, FontWeight = FontWeight.Medium, Foreground = c ?? TextTertiary, VerticalAlignment = VerticalAlignment.Center };
        static TextBlock Mono(string t, double fs, IBrush c)
        { var tb = new TextBlock { Text = t, FontSize = fs, Foreground = c, VerticalAlignment = VerticalAlignment.Center }; tb.BindResource(TextBlock.FontFamilyProperty, "Font.Measure"); return tb; }
        static T Docked<T>(T c, Dock d) where T : Control { DockPanel.SetDock(c, d); return c; }
        static T Col<T>(T c, int col) where T : Control { Grid.SetColumn(c, col); return c; }

        dock = new EqBottomDock(
            engine, track, di,
            () => Sel(), b => curve.IsMultiSelected(b), (b, multi) => curve.SelectBandWithModifier(b, multi),
            b => Eq8.P(b, Eq8.On), b => Eq8.P(b, Eq8.TypeF), b => Eq8.P(b, Eq8.FreqF),
            b => Eq8.ChannelBase + b, Eq8.SoloBandP,
            null, null, null,
            textOk, LabelOf, SetLabel, () => { curve.Focusable = true; curve.Focus(); }, RefreshAll);
        if (textOk) curve.LabelFocusRequested += _ => dock.FocusLabel();

        var (anaBar, anaSync) = EqBodyChrome.BuildTopOverlayBar(
            engine, track, di, curve, r => { if (r != curve.Reserved) { curve.Reserved = r; curve.InvalidateVisual(); } },
            Eq8.AnalyzerP, Eq8.AnaRangeP, Eq8.AnaPeakP, Eq8.AnaTiltP, Eq8.AnaSpeedP, Eq8.AnaFreezeP,
            Eq8.CollisionP, Eq8.GraphRangeP, Eq8.PianoRulerP, Eq8.LabelsP, textOk, RefreshAll,
            () => ctx.NotifyChanged());
        readouts.Add(anaSync);

        // Top-right Match popover trigger
        var matchTxt = Mono(Loc.T("device.eq.match.button"), 8, TextPrimary);
        var matchBtn = new Border
        {
            Height = 16, Padding = new Thickness(6, 0), Margin = new Thickness(5, 3), CornerRadius = NotaRadius.Cell,
            BorderThickness = new Thickness(1), Background = Sunken, BorderBrush = BorderDef,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Cursor = new Cursor(StandardCursorType.Hand), Child = matchTxt,
        };
        ToolTip.SetTip(matchBtn, Loc.T("device.eq.match.tip"));
        matchBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(matchBtn).Properties.IsLeftButtonPressed) return;
            Eq8MatchHelper.ShowMatchFlyout(matchBtn, engine, track, di, matchState,
                () => curve.PreSpectrumSnapshot, () => curve.SidechainSpectrumSnapshot,
                spec => { curve.MatchOverlaySpec = spec; curve.InvalidateVisual(); },
                () => ctx.NotifyChanged(), RefreshAll);
            e.Handled = true;
        };
        matchBtn.LayoutUpdated += (_, _) =>
        {
            double r = matchBtn.Bounds.Width > 0 ? matchBtn.Margin.Right + matchBtn.Bounds.Width + 6 : 0;
            if (Math.Abs(r - curve.TopRightReserved) > 0.5) { curve.TopRightReserved = r; curve.InvalidateVisual(); }
        };

        Control GraphPanel() => new RuleSection
        {
            Margin = new Thickness(0, 0, 5, 0),
            Child = new DockPanel
            {
                LastChildFill = true,
                Children =
                {
                    dock.Control,
                    new Border { Padding = new Thickness(4), Child = new Panel { Children = { curve, anaBar, matchBtn } } },
                },
            },
        };

        var bandHost = new ContentControl();
        bool showFullInline = ctx.Popout || DeviceView.Size(engine, track, di) == CardSize.XL;
        Control BandPanel(int b)
        {
            bandReadouts.Clear();
            int pOn = Eq8.P(b, Eq8.On), pF = Eq8.P(b, Eq8.FreqF), pG = Eq8.P(b, Eq8.GainF), pQ = Eq8.P(b, Eq8.QF);

            bool IsLog(int p) => p == pF || p == pQ;
            double ToN(int p, double v) => IsLog(p)
                ? Math.Log(Math.Clamp(v, mn[p], mx[p]) / mn[p]) / Math.Log(mx[p] / mn[p])
                : (Math.Clamp(v, mn[p], mx[p]) - mn[p]) / (mx[p] - mn[p]);
            double FromN(int p, double n) { n = Math.Clamp(n, 0, 1); return IsLog(p) ? mn[p] * Math.Pow(mx[p] / mn[p], n) : mn[p] + n * (mx[p] - mn[p]); }
            double DefOf(int p) => p == pF ? 1000 : p == pG ? 0 : p == pQ ? 0.71 : engine.DeviceParamDefault(track, di, p);

            var badgeTxt = Mono((b + 1).ToString(), 8, OnAccent); badgeTxt.FontWeight = FontWeight.Bold; badgeTxt.HorizontalAlignment = HorizontalAlignment.Center;
            var badge = new Border { Width = 13, Height = 13, CornerRadius = NotaRadius.Group, VerticalAlignment = VerticalAlignment.Center, Child = badgeTxt };
            var name = new TextBlock { FontSize = 9, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            var onSw = Switch(Loc.T("common.on"), () => BandOn(b), () => { SetP(pOn, BandOn(b) ? 0 : 1); RefreshAll(); }, out var onSync);
            Learn(onSw, pOn);
            ToolTip.SetTip(onSw, Loc.T("device.eq.band_on_off_leaves_the"));
            bandReadouts.Add(onSync);
            bandReadouts.Add(() =>
            {
                bool on = BandOn(b);
                badge.Background = on ? AccentBright : NotaPalette.TextAxis;
                badgeTxt.Foreground = on ? OnAccent : TextTertiary;
                name.Text = Loc.F("device.eq.band_heading", b + 1);
                name.Foreground = on ? TextPrimary : TextTertiary;
            });
            var head = new DockPanel { Height = 20, Margin = new Thickness(8, 0), Children = { Docked(onSw, Dock.Right), badge, name } };
            var headBorder = new Border { BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1), Child = head };

            Control K(int p, string label, Func<string> fmt, string tip, Func<string>? liveLabel = null, Func<bool>? inactive = null)
            {
                var val = Mono(fmt(), 7, TextPrimary);
                var knob = new Knob(ToN(p, P(p)), 1.0) { Accent = true, Bipolar = p == pG, Default = ToN(p, DefOf(p)), Width = 32, Height = 32 };
                knob.ValueChanged += v => { Raw(p, (float)FromN(p, v)); val.Text = fmt(); RefreshAll(); };
                knob.GestureBegin += () => Begin(p);
                knob.GestureEnd += () => End(p);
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
                    K(pF, Loc.T("common.freq"), () => Eq8.HzShort(B(b, Eq8.FreqF)) + (B(b, Eq8.FreqF) < 1000 ? "\u2009Hz" : ""), Loc.T("device.eq.frequency_or_drag_the_node")),
                    Col(K(pG, Loc.T("common.gain"), () => Capable(b) ? Eq8.Db(B(b, Eq8.GainF)) + "\u2009dB" : "—", Loc.T("device.eq.gain_or_drag_the_node"),
                        inactive: () => !Capable(b)), 1),
                    Col(K(pQ, "Q", () => NotaNum.F($"{B(b, Eq8.QF):0.00}"), Loc.T("device.eq.q_the_width_the_resonance"),
                        liveLabel: () => Cut(b) ? NotaText.Label(Loc.T("device.eq.reso")) : "Q", inactive: () => !EqMath.HasQ(TypeOf(b))), 2),
                },
            };

            // Per-band Shape + Slope dropdowns directly under Freq / Gain / Q
            var (typeSlopeRow, typeSlopeSync) = EqBodyChrome.BuildTypeAndSlopeRow(
                () => TypeOf(b),
                () => Math.Clamp((int)Math.Round(P(Eq8.SlopeBase + b)), 0, EqMath.SlopeOrder.Length - 1),
                () => BandOn(b),
                t => { SetP(Eq8.P(b, Eq8.TypeF), t); RefreshAll(); },
                s => { SetP(Eq8.SlopeBase + b, s); RefreshAll(); });
            Learn(typeSlopeRow, Eq8.P(b, Eq8.TypeF));
            bandReadouts.Add(typeSlopeSync);

            // Phase Mode Dropdown + Linear Quality + Adaptive Q + Saturation
            string[] phaseLabels = { Loc.T("device.eq.phase.zero"), Loc.T("device.eq.phase.natural"), Loc.T("device.eq.phase.linear") };
            var (phaseBtn, phaseSync) = Dropdown(phaseLabels, PhaseOf, i => { SetP(Eq8.PhaseModeP, i); RefreshAll(); }, Loc.T("device.eq.phase_tip"));
            Learn(phaseBtn, Eq8.PhaseModeP);
            bandReadouts.Add(phaseSync);

            string[] qualLabels = { Loc.T("device.eq.qual.low"), Loc.T("device.eq.qual.med"), Loc.T("device.eq.qual.high"), Loc.T("device.eq.qual.max") };
            var qualTxt = Mono("", 8, TextPrimary);
            var qualBtn = new Border
            {
                Height = 20, Padding = new Thickness(5, 0), Margin = new Thickness(4, 0, 0, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
                Background = Sunken, BorderBrush = BorderDef, Cursor = new Cursor(StandardCursorType.Hand), Child = qualTxt,
            };
            ToolTip.SetTip(qualBtn, Loc.T("device.eq.linear_quality_tip"));
            qualBtn.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(qualBtn).Properties.IsLeftButtonPressed) return;
                SetP(Eq8.LinQualityP, (LinQualOf() + 1) % 4);
                RefreshAll();
                e.Handled = true;
            };
            bandReadouts.Add(() =>
            {
                qualBtn.IsVisible = PhaseOf() == 2;
                qualTxt.Text = qualLabels[LinQualOf()];
            });
            var phaseRow = new Border
            {
                BorderBrush = NotaPalette.GraphBorder, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 4, 0, 0),
                Child = new DockPanel { Children = { Docked(qualBtn, Dock.Right), Docked(new Border { Width = 33, Margin = new Thickness(0, 0, 3, 0), Child = Caps(Loc.T("device.eq.phase_label")) }, Dock.Left), phaseBtn } },
            };

            var adaptBtn = Switch(Loc.T("device.eq.adaptive_q"), AdaptQOn, () => { SetP(Eq8.AdaptiveQP, AdaptQOn() ? 0 : 1); RefreshAll(); }, out var adaptSync, labelSpacing: 3);
            Learn(adaptBtn, Eq8.AdaptiveQP);
            ToolTip.SetTip(adaptBtn, Loc.T("device.eq.adaptive_q_tip"));
            var warmBtn = Switch(Loc.T("device.eq.warm"), WarmOn, () => { SetP(Eq8.CharacterP, WarmOn() ? 0 : 1); RefreshAll(); }, out var warmSync, labelSpacing: 3);
            Learn(warmBtn, Eq8.CharacterP);
            ToolTip.SetTip(warmBtn, Loc.T("device.eq.character_tip"));

            var autoTxt = new TextBlock
            {
                Text = Loc.T("device.eq.auto_short"), FontSize = 7.5, FontWeight = FontWeight.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            var autoBtn = new Border
            {
                Width = 14, Height = 14, CornerRadius = NotaRadius.Switch, BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center, Child = autoTxt,
            };
            Learn(autoBtn, Eq8.AutoGainP);
            ToolTip.SetTip(autoBtn, Loc.T("device.eq.auto_gain_adds_the_opposite"));
            autoBtn.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(autoBtn).Properties.IsLeftButtonPressed) return;
                SetP(Eq8.AutoGainP, AutoOn() ? 0 : 1);
                RefreshAll();
                e.Handled = true;
            };
            bandReadouts.Add(() =>
            {
                adaptSync();
                warmSync();
                bool on = AutoOn();
                autoBtn.Background = on ? NotaPalette.AccentSoft : Sunken;
                autoBtn.BorderBrush = on ? Brass : BorderDef;
                autoTxt.Foreground = on ? AccentBright : TextSecondary;
            });
            var optsRow = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 1, 0, 0), Children = { Docked(warmBtn, Dock.Right), Docked(adaptBtn, Dock.Left) } };

            Control SliderRow(string label, int p, Func<string> fmt, string tip, double def, Control? midAccessory = null)
            {
                var trk = new SliderTrack { Bipolar = true, Ink = Teal, Reset = () => { SetP(p, (float)def); RefreshAll(); } };
                trk.Changed += v => { Raw(p, (float)(mn[p] + v * (mx[p] - mn[p]))); RefreshAll(); };
                trk.GestureBegin += () => Begin(p);
                trk.GestureEnd += () => End(p);
                Learn(trk, p);
                ToolTip.SetTip(trk, tip);
                var val = Mono(fmt(), 8, TextPrimary); val.TextAlignment = TextAlignment.Right; val.HorizontalAlignment = HorizontalAlignment.Right;
                ValueEntry.Attach(val, () => (P(p) - mn[p]) / (mx[p] - mn[p]), v => Raw(p, (float)(mn[p] + v * (mx[p] - mn[p]))), fmt,
                    () => Begin(p), () => End(p), RefreshAll, control: trk);
                bandReadouts.Add(() =>
                {
                    if (!trk.Dragging) trk.Norm = (P(p) - mn[p]) / (mx[p] - mn[p]);
                    val.Text = fmt();
                    val.Foreground = Math.Abs(P(p) - def) > 0.05 ? TextPrimary : TextSecondary;
                });
                var g = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions(midAccessory is not null ? "33,*,Auto,38" : "33,*,38"),
                    ColumnSpacing = 3,
                    Height = 14,
                };
                g.Children.Add(Caps(label));
                g.Children.Add(Col(trk, 1));
                if (midAccessory is not null)
                {
                    g.Children.Add(Col(midAccessory, 2));
                    g.Children.Add(Col(val, 3));
                }
                else
                {
                    g.Children.Add(Col(val, 2));
                }
                return g;
            }
            var sliders = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    SliderRow(Loc.T("device.eq.scale"), Eq8.ScaleP, () => NotaNum.F($"{P(Eq8.ScaleP):0}\u2009%"), Loc.T("device.eq.scale_multiplies_every_shelf_and"), 100),
                    SliderRow(Loc.T("common.output"), Eq8.OutputP, () => Eq8.Db(P(Eq8.OutputP)) + "\u2009dB", Loc.T("device.eq.output_the_level_after_the"), 0, autoBtn),
                },
            };

            Control panelBody;
            if (showFullInline)
            {
                var xlStack = new StackPanel { Spacing = 6, Margin = new Thickness(8, 6, 8, 6), Children = { knobs, typeSlopeRow } };

                // Inline Sidechain source selector & live In/Out/AutoGain meter readout
                var scPickBtn = EqActions.BuildSidechainDropdown(engine, track, di, () => { ctx.NotifyChanged(); RefreshAll(); }, out var scSync);
                var meterTxt = Mono("", 8, TextSecondary);
                meterTxt.HorizontalAlignment = HorizontalAlignment.Right;
                Action? matchSync = null;
                bandReadouts.Add(() =>
                {
                    scSync();
                    matchSync?.Invoke();
                    string autoS = AutoOn() ? " · " + Loc.F("device.eq.auto_gain_live", Eq8.Db(scope[Eq8.S_AutoGain]) + "\u2009dB") : "";
                    meterTxt.Text = scN >= Eq8.kTele
                        ? NotaNum.F($"{Eq8.Db(scope[Eq8.S_InPeak])} / {Eq8.Db(scope[Eq8.S_OutPeak])}\u2009dBFS{autoS}")
                        : "";
                });

                xlStack.Children.Add(new DockPanel { Children = { Docked(new Border { Width = 54, Child = Caps(Loc.T("device.eq.sidechain_label")) }, Dock.Left), scPickBtn } });
                xlStack.Children.Add(phaseRow);
                xlStack.Children.Add(optsRow);
                xlStack.Children.Add(sliders);
                xlStack.Children.Add(new DockPanel { Children = { Docked(Caps(Loc.T("device.eq.meters")), Dock.Left), meterTxt } });
                xlStack.Children.Add(new Border
                {
                    BorderBrush = NotaPalette.GraphBorder, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 5, 0, 0),
                    Child = Eq8MatchHelper.BuildMatchPanel(engine, track, di, matchState,
                        () => curve.PreSpectrumSnapshot, () => curve.SidechainSpectrumSnapshot,
                        spec => { curve.MatchOverlaySpec = spec; curve.InvalidateVisual(); },
                        () => ctx.NotifyChanged(), RefreshAll, out matchSync, compact: true),
                });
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
                    RowDefinitions = new RowDefinitions("Auto,*,Auto,*,Auto,*,Auto,*,Auto"),
                    Margin = new Thickness(8, 5, 8, 5),
                };
                void Row(Control c, int r) { Grid.SetRow(c, r); body.Children.Add(c); }
                Row(knobs, 0); Row(typeSlopeRow, 2); Row(phaseRow, 4); Row(optsRow, 6); Row(sliders, 8);
                panelBody = body;
            }

            var panel = new DockPanel { LastChildFill = true, Children = { Docked(headBorder, Dock.Top), panelBody } };
            for (int i = 0; i < bandReadouts.Count; i++) bandReadouts[i]();
            return panel;
        }

        Control LargeBody()
        {
            var right = new RuleSection { Width = showFullInline ? 228 : 198, Child = bandHost };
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
            for (int b = 0; b < Eq8.Bands; b++)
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
                    if (e.ClickCount == 2) SetP(Eq8.P(bb, Eq8.On), BandOn(bb) ? 0 : 1);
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
                int pF = Eq8.P(b, Eq8.FreqF), pG = Eq8.P(b, Eq8.GainF), pQ = Eq8.P(b, Eq8.QF);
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
                        K(pF, Loc.T("common.freq"), true, () => Eq8.HzShort(B(b, Eq8.FreqF)) + (B(b, Eq8.FreqF) < 1000 ? "\u2009Hz" : "")),
                        K(pG, Loc.T("common.gain"), false, () => Capable(b) ? Eq8.Db(B(b, Eq8.GainF)) + "\u2009dB" : "—", () => !Capable(b), bipolar: true),
                        K(pQ, "Q", true, () => NotaNum.F($"{B(b, Eq8.QF):0.00}"), () => !EqMath.HasQ(TypeOf(b))),
                        K(Eq8.OutputP, Loc.T("common.output"), false, () => Eq8.Db(P(Eq8.OutputP)) + "\u2009dB", bipolar: true),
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
            scN = engine.DeviceScope(track, di, scope, Eq8.kFullScope);
            curve.Update(scope, scN);
            for (int i = 0; i < readouts.Count; i++) readouts[i]();
            for (int i = 0; i < bandReadouts.Count; i++) bandReadouts[i]();
            dock.Sync();
        }
        ctx.AddDeviceRefresher(Refresh);
        Refresh();
        return root;
    }
}
