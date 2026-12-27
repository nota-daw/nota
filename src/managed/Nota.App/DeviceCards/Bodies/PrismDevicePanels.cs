// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — Nota Prism secondary tabs (Band detail, Time, Spectrum) and right-hand
// companion panels (Macros, Stage, Detector, Gain change), extracted from PrismDeviceBody to
// keep each UI type focused and below architecture size/flow limits.

using System;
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

internal sealed class PrismDevicePanels
{
    private const int S_Gr0 = 0, S_Boost0 = 3, S_Level0 = 6, S_ClipDb = 16, TraceLen = 256;
    private static readonly int[] DisplayOrder = { 2, 1, 0 }; // High, Mid, Low

    private static readonly IBrush Border2 = NotaPalette.BorderDefault;
    private static readonly IBrush BorderIn = PrismInk.InnerBorder;
    private static readonly IBrush Inset = NotaPalette.BgSunken;
    private static readonly IBrush TxtC = NotaPalette.TextPrimary;
    private static readonly IBrush Txt2 = NotaPalette.TextSecondary;
    private static readonly IBrush MutedC = NotaPalette.TextTertiary;
    private static readonly IBrush DimC = NotaPalette.TextDisabled;
    private static readonly IBrush TealLit = NotaPalette.TealBright;
    private static readonly IBrush RoseLit = NotaPalette.RoseBright;

    private readonly PrismDeviceBody.Session _s;
    private readonly DeviceCardContext _ctx;
    private readonly EffectCardEditing _edit;

    public PrismDevicePanels(PrismDeviceBody.Session session, DeviceCardContext ctx, EffectCardEditing edit)
    {
        _s = session;
        _ctx = ctx;
        _edit = edit;
    }

    private static string Inv(FormattableString f) => NotaNum.F(f);
    private static Control Docked(Control c, Dock d) { DockPanel.SetDock(c, d); return c; }
    private static Control Col(Control c, int col) { Grid.SetColumn(c, col); return c; }
    private static Control GRow(Control c, int row) { Grid.SetRow(c, row); return c; }

    // ---- Tab 1: Band detail -----------------------------------------------------------
    public Control DetailTab()
    {
        var host = new Avalonia.Controls.Panel();
        var panels = new Control[3];
        for (int b = 0; b < 3; b++) { panels[b] = DetailPanel(b); host.Children.Add(panels[b]); }
        void Show() { for (int b = 0; b < 3; b++) panels[b].IsVisible = b == _s.SelectedBand; }
        _s.AddBandListener(Show); Show();
        return host;
    }

    private Control DetailPanel(int b)
    {
        var tr = BuildTransferGraph(b);

        bool BandOff() => !_s.On(BandOn(b));
        bool BelowOff() => BandOff() || !_s.On(BP(b, BelowOn));
        void EnableBelow() { if (!_s.On(BP(b, BelowOn))) _edit.SetAlong(BP(b, BelowOn), 1f); }
        var bCap = new TextBlock { FontSize = 8.5, Foreground = Txt2, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        _s.AddReadout(() =>
        {
            bool up = RatioB(_s.P(BP(b, BelowRatio))) < 0.99;
            bCap.Text = up ? Loc.T("device.prism.below_upward_compression") : Loc.T("device.prism.below_expansion");
            bCap.Foreground = BelowOff() ? DimC : up ? TealLit : Txt2;
        });

        static Border DetailGroup(Control head, Control body) => new()
        {
            Background = Card2, BorderBrush = BorderIn, BorderThickness = new Thickness(1), CornerRadius = NotaRadius.Field,
            Padding = new Thickness(7, 5, 7, 5),
            Child = new StackPanel { Spacing = 4, Children = { head, body } },
        };
        static TextBlock GroupTitle(string t, IBrush ink) => new()
        { Text = NotaText.Label(t), FontSize = 9, FontWeight = FontWeight.SemiBold, Foreground = ink, VerticalAlignment = VerticalAlignment.Center };

        var belowKnobs = new UniformGrid { Rows = 1, Columns = 3 };
        belowKnobs.Children.Add(_s.K(BP(b, BelowThresh), "THRESH", v => PrismDeviceBody.ThrF(ThrB(v)), 36, 78, dim: BelowOff,
            clamp: v => _s.ClampBandParam(b, BelowThresh, (float)v), beforeDrag: EnableBelow));
        belowKnobs.Children.Add(_s.K(BP(b, BelowRatio), "RATIO", PrismDeviceBody.BelowSignedF, 36, 78, bipolar: true, inverted: true, dim: BelowOff,
            tip: Loc.T("device.prism.below_ratio_tooltip"), beforeDrag: EnableBelow));
        belowKnobs.Children.Add(_s.K(BP(b, Floor), Loc.T("device.prism.floor"), v => _s.FloorF(b, v), 36, 78, dim: BelowOff,
            liveLabel: () => RatioB(_s.P(BP(b, BelowRatio))) < 0.99 ? Loc.T("device.prism.max_boost") : Loc.T("device.prism.floor")));
        var belowCard = DetailGroup(
            new DockPanel { Children = { Docked(_s.Toggle(BP(b, BelowOn), Loc.T("device.prism.below")), Dock.Left), bCap } },
            belowKnobs);

        var aboveKnobs = new UniformGrid { Rows = 1, Columns = 2 };
        aboveKnobs.Children.Add(_s.K(BP(b, AboveThresh), "THRESH", v => PrismDeviceBody.ThrF(ThrA(v)), 36, 66, dim: BandOff,
            clamp: v => _s.ClampBandParam(b, AboveThresh, (float)v)));
        aboveKnobs.Children.Add(_s.K(BP(b, AboveRatio), "RATIO", PrismDeviceBody.RatioAF, 36, 66, dim: BandOff, tip: Loc.T("device.prism.above_ratio_tooltip")));
        var aboveCard = DetailGroup(GroupTitle(Loc.T("device.prism.above"), RoseLit), aboveKnobs);

        var shapeKnobs = new UniformGrid { Rows = 1, Columns = 2 };
        shapeKnobs.Children.Add(_s.K(BP(b, Knee), "KNEE", v => Inv($"{v * 24:0.0}\u2009dB"), 36, 66, dim: BandOff));
        shapeKnobs.Children.Add(_s.K(BP(b, Gain), "GAIN", PrismDeviceBody.GainF, 36, 66, bipolar: true, dim: BandOff));
        var shapeCard = DetailGroup(GroupTitle(Loc.T("device.prism.shape_and_gain"), Txt2), shapeKnobs);

        var bottomCards = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 6 };
        bottomCards.Children.Add(aboveCard);
        bottomCards.Children.Add(Col(shapeCard, 1));

        var paramsCol = new Grid { RowDefinitions = new RowDefinitions("*,*"), RowSpacing = 6, Margin = new Thickness(7, 0, 0, 0) };
        paramsCol.Children.Add(belowCard);
        paramsCol.Children.Add(GRow(bottomCards, 1));

        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("176,*"), Margin = new Thickness(6) };
        g.Children.Add(tr);
        g.Children.Add(Col(paramsCol, 1));
        return g;
    }

    private PrismTransfer BuildTransferGraph(int b)
    {
        var tr = new PrismTransfer();
        int dragRat = 0; float lo0 = 0, hi0 = 0, rat0 = 0;
        tr.DragStarted += h =>
        {
            dragRat = BP(b, h == 1 ? AboveRatio : BelowRatio);
            lo0 = _s.P(BP(b, BelowThresh)); hi0 = _s.P(BP(b, AboveThresh)); rat0 = _s.P(dragRat);
            _s.Begin(BP(b, BelowThresh)); _s.Begin(BP(b, AboveThresh)); _s.Begin(dragRat);
            if (h == 2 && !_s.On(BP(b, BelowOn))) _edit.SetAlong(BP(b, BelowOn), 1f);
        };
        tr.Dragged += (h, dx, dy) =>
        {
            double spanDb = h == 1 ? 60 : 80;
            int thrF = h == 1 ? AboveThresh : BelowThresh;
            double rawNext = (h == 1 ? hi0 : lo0) + dx * 80 / spanDb;
            var (lo, hi) = PushThreshold(thrF, rawNext, h == 1 ? lo0 : hi0);
            _s.Raw(BP(b, BelowThresh), (float)lo);
            _s.Raw(BP(b, AboveThresh), (float)hi);
            _s.Raw(dragRat, (float)(rat0 + dy / 140.0));
            _s.SyncAll();
        };
        tr.DragEnded += _ => { _s.End(BP(b, BelowThresh)); _s.End(BP(b, AboveThresh)); _s.End(dragRat); };
        tr.ResetRequested += h =>
        {
            int t = BP(b, h == 1 ? AboveThresh : BelowThresh), r = BP(b, h == 1 ? AboveRatio : BelowRatio);
            _s.SetP(t, _s.Def(t)); _s.SetP(r, _s.Def(r)); _s.SyncAll();
        };
        ValueEntry.AttachHandles(tr,
            [_s.BandThreshField(b, true), _s.PF(BP(b, AboveRatio), Loc.T("device.prism.above_ratio"), PrismDeviceBody.RatioAF)],
            [_s.BandThreshField(b, false), _s.RatioBelowField(b)]);
        ToolTip.SetTip(tr, MenuKit.Keys(Loc.T("device.prism.drag_a_dot_threshold_ratio")));
        _s.AddReadout(() =>
        {
            if (!tr.IsEffectivelyVisible) return;
            bool bOn = _s.On(BandOn(b));
            double amt = _s.P(Amount), up = _s.P(Upward), down = _s.P(Downward);
            tr.Set(b, ThrA(_s.P(BP(b, AboveThresh))), bOn ? _s.P(BP(b, AboveRatio)) * amt * down : 0, bOn && _s.On(BP(b, BelowOn)),
                ThrB(_s.P(BP(b, BelowThresh))), bOn ? BelowSlope(_s.P(BP(b, BelowRatio)), amt, up) : 0,
                _s.P(BP(b, Floor)) * 48, _s.P(BP(b, Knee)) * 24, _s.Sc(S_Level0 + b));
        });
        return tr;
    }

    // ---- Tab 2: Time ------------------------------------------------------------------
    public Control TimeTab()
    {
        var trace = new PrismEnvTrace();
        var tIn = new float[TraceLen]; var tDet = new float[TraceLen];
        _s.AddReadout(() =>
        {
            if (!trace.IsEffectivelyVisible) return;
            int b = _s.SelectedBand;
            int n = _edit.ReadLayerWave(2 + b * 2, tIn, TraceLen);
            int m = _edit.ReadLayerWave(3 + b * 2, tDet, TraceLen);
            trace.Set(tIn, tDet, Math.Min(n, m), b, ThrA(_s.P(BP(b, AboveThresh))), _s.On(BP(b, BelowOn)), ThrB(_s.P(BP(b, BelowThresh))));
        });
        ToolTip.SetTip(trace, Loc.T("device.prism.the_selected_bands_input_peaks"));

        var host = new Avalonia.Controls.Panel();
        var strips = new Control[3];
        for (int b = 0; b < 3; b++) { strips[b] = TimeStrip(b); host.Children.Add(strips[b]); }
        void Show() { for (int b = 0; b < 3; b++) strips[b].IsVisible = b == _s.SelectedBand; }
        _s.AddBandListener(Show); Show();

        return new DockPanel
        {
            LastChildFill = true, Margin = new Thickness(6),
            Children = { Docked(host, Dock.Bottom), new Border { Margin = new Thickness(0, 0, 0, 6), Child = trace } },
        };
    }

    private Control TimeStrip(int b)
    {
        bool BandOff() => !_s.On(BandOn(b));
        bool BelowOff() => BandOff() || !_s.On(BP(b, BelowOn));
        var belowKnobs = new UniformGrid { Rows = 1, Columns = 2 };
        belowKnobs.Children.Add(_s.K(BP(b, BelowAttack), "ATTACK", PrismDeviceBody.AtkF, 34, 72, dim: BelowOff));
        belowKnobs.Children.Add(_s.K(BP(b, BelowRelease), "RELEASE", PrismDeviceBody.RelF, 34, 72, dim: BelowOff));
        var belowBox = new StackPanel { Spacing = 3, Children = { PrismDeviceBody.Caps(Loc.T("device.prism.below"), TealLit), belowKnobs } };

        var auto = _s.Toggle(BP(b, AutoRelease), Loc.T("device.prism.auto_release"), tip: Loc.T("device.prism.auto_release_short_peaks_recover"));
        var aboveKnobs = new UniformGrid { Rows = 1, Columns = 2 };
        aboveKnobs.Children.Add(_s.K(BP(b, Attack), "ATTACK", PrismDeviceBody.AtkF, 34, 72, dim: BandOff));
        aboveKnobs.Children.Add(_s.K(BP(b, Release), "RELEASE", PrismDeviceBody.RelF, 34, 72, dim: BandOff));
        var aboveHead = new DockPanel { LastChildFill = false, Children = { Docked(PrismDeviceBody.Caps(Loc.T("device.prism.above"), RoseLit), Dock.Left), Docked(auto, Dock.Right) } };
        var aboveBox = new StackPanel { Spacing = 3, Children = { aboveHead, aboveKnobs } };

        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,1,*"), ColumnSpacing = 10 };
        g.Children.Add(belowBox);
        g.Children.Add(Col(new Border { Width = 1, Background = BorderIn, Margin = new Thickness(0, 2) }, 1));
        g.Children.Add(Col(aboveBox, 2));
        return g;
    }

    // ---- Tab 3: Spectrum --------------------------------------------------------------
    public Control SpectrumTab()
        => CardLayout.View(_s.Spectrum(compact: false), CardLayout.KnobColumn(
            _s.SplitKnob(false, inline: false, cellW: 52),
            _s.SplitKnob(true, inline: false, cellW: 52)));

    // ---- Right panels -----------------------------------------------------------------
    public (Control, Control) MacrosPanel()
    {
        var grid = new UniformGrid { Rows = 2, Columns = 2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 4) };
        grid.Children.Add(_s.K(Amount, "DEPTH", PrismDeviceBody.Pct, 34, 72, Loc.T("device.prism.depth_tooltip")));
        grid.Children.Add(_s.K(TimeScale, "TIME", PrismDeviceBody.TimeF, 34, 72, Loc.T("device.prism.time_tooltip")));
        grid.Children.Add(_s.K(Upward, "UPWARD", PrismDeviceBody.Pct, 34, 72, Loc.T("device.prism.upward_tooltip")));
        grid.Children.Add(_s.K(Downward, "DOWNWARD", PrismDeviceBody.Pct, 34, 72, Loc.T("device.prism.downward_tooltip")));
        var clipToggle = _s.Toggle(SoftClip, Loc.T("device.prism.soft_clip"), tip: Loc.T("device.prism.soft_clip_a_smooth_ceiling"));
        return (CardLayout.Head(CardLayout.Title(Loc.T("device.prism.macros")), clipToggle), grid);
    }

    public (Control, Control) StagePanel()
    {
        var mk = _s.Toggle(AutoMakeup, Loc.T("device.prism.auto_makeup"), tip: Loc.T("device.prism.auto_makeup_each_band_gets"));
        TextBlock Val() { var t = PrismDeviceBody.Mono("", 8, TxtC); t.HorizontalAlignment = HorizontalAlignment.Right; return t; }
        Control Line(string k, TextBlock v)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            g.Children.Add(new TextBlock { Text = k, FontSize = 8, Foreground = Txt2, VerticalAlignment = VerticalAlignment.Center });
            g.Children.Add(Col(v, 1));
            return g;
        }
        var cap = PrismDeviceBody.Caps(""); var gr = Val(); var boost = Val(); var lvl = Val();
        var clipTxt = PrismDeviceBody.Mono("", 8, TxtC); clipTxt.HorizontalAlignment = HorizontalAlignment.Right;
        _s.AddReadout(() =>
        {
            int b = _s.SelectedBand;
            cap.Text = NotaText.Label(PrismInk.Names[b]);
            cap.Foreground = TxtC;
            gr.Text = _s.Sc(S_Gr0 + b) > 0.05 ? Inv($"−{_s.Sc(S_Gr0 + b):0.0}\u2009dB") : "0.0\u2009dB";
            boost.Text = _s.Sc(S_Boost0 + b) > 0.05 ? Inv($"+{_s.Sc(S_Boost0 + b):0.0}\u2009dB") : "0.0\u2009dB";
            lvl.Text = _s.Sc(S_Level0 + b) <= -119 ? "−∞\u2009dB" : Inv($"{_s.Sc(S_Level0 + b):0.0}\u2009dB");
            double c = _s.Sc(S_ClipDb);
            clipTxt.Text = _s.On(SoftClip) ? (c > 0.05 ? string.Concat("−0.3\u2009dBFS · ", Inv($"{c:0.0}")) : "−0.3\u2009dBFS") : Loc.T("device.prism.below_off");
            clipTxt.Foreground = _s.On(SoftClip) ? (c > 0.05 ? NotaPalette.Warning : TxtC) : MutedC;
        });
        var box = CardLayout.ReadoutBox(new StackPanel { Spacing = 2, Children = { cap, Line("GR", gr), Line(Loc.T("device.prism.boost"), boost), Line(Loc.T("device.prism.level"), lvl) } });
        var depthScale = _s.Toggle(DepthScale, Loc.T("device.prism.depth_scale"), tip: Loc.T("device.prism.depth_scale_tooltip"));
        return (CardLayout.Head(mk), CardLayout.Rows(box, depthScale, CardLayout.Rule(), Line(Loc.T("device.prism.soft_clip"), clipTxt)));
    }

    public (Control, Control) DetectorPanel()
    {
        var scRow = BuildSidechainRow();
        var knobs = new UniformGrid { Rows = 1, Columns = 2 };
        knobs.Children.Add(_s.K(Lookahead, "LOOKAHEAD", v => Inv($"{v * 10:0.0}\u2009ms"), 30, 74));
        knobs.Children.Add(_s.K(StereoLink, Loc.T("device.prism.link"), PrismDeviceBody.Pct, 30, 74, tip: Loc.T("device.prism.link_tooltip")));
        var rowA = CardLayout.Pair(
            _s.Toggle(MidSide, Loc.T("device.prism.mid_side"), tip: Loc.T("device.prism.mid_side_tooltip")),
            _s.Toggle(Feedback, Loc.T("device.prism.feedback"), tip: Loc.T("device.prism.feedback_tooltip"), dim: () => _s.P(Lookahead) > 0.001f));
        var rowB = CardLayout.Pair(
            _s.Toggle(ScListen, Loc.T("device.prism.listen"), tip: Loc.T("device.prism.listen_hear_the_detectors_key")),
            _s.Toggle(LowSideSuppress, Loc.T("device.prism.low_side"), tip: Loc.T("device.prism.low_side_tooltip"), dim: () => !_s.On(MidSide)));
        var seg = _s.Seg(Detect, new[] { Loc.T("device.prism.peak"), "OTT", "RMS" });
        ToolTip.SetTip(seg, Loc.T("device.prism.detector_peak_follows_every_transient"));
        return (CardLayout.Head(CardLayout.Title(Loc.T("device.prism.detector")), seg),
            CardLayout.Rows(knobs, rowA, rowB, scRow));
    }

    private Control BuildSidechainRow()
    {
        var scName = new TextBlock { FontSize = 8, Foreground = TxtC, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        bool scOk = _edit.AcceptsSidechain;
        _s.AddReadout(() =>
        {
            int src = scOk ? _edit.SidechainSource : -1;
            scName.Text = !scOk ? Loc.T("device.prism.n_a_in_a_rack") : src < 0 ? Loc.T("device.prism.none_own_input") : SidechainSourcePicker.Name(_ctx.Tracks, _edit.CurrentSidechainKey);
            scName.Foreground = src >= 0 ? TxtC : Txt2;
        });
        var scBox = new Border
        {
            Height = 16, Background = Inset, BorderBrush = Border2, BorderThickness = new Thickness(1), CornerRadius = NotaRadius.Cell, Padding = new Thickness(6, 0),
            Cursor = new Cursor(StandardCursorType.Hand), IsEnabled = scOk,
            Child = new DockPanel { Children = { Docked(new Glyph(GlyphKind.ChevronDown, 8) { Foreground = MutedC, Margin = new Thickness(5, 0, 0, 0) }, Dock.Right), scName } },
        };
        ToolTip.SetTip(scBox, Loc.T("device.prism.sidechain_key_every_bands_detector"));
        scBox.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(scBox).Properties.IsLeftButtonPressed || !scOk) return;
            var fly = new MenuFlyout();
            void Changed() { _ctx.NotifyChanged(); _s.SyncAll(); }
            var none = new MenuItem { Header = Loc.T("device.prism.none_own_input"), ToggleType = MenuItemToggleType.Radio, IsChecked = _edit.SidechainSource < 0 };
            none.Click += (_, _) => { _edit.SetSidechainSource(-1); Changed(); };
            fly.Items.Add(none);
            fly.Items.Add(new Separator());
            foreach (var row in SidechainSourcePicker.MenuRows(_ctx, _edit, Changed)) fly.Items.Add(SidechainSourcePicker.MenuItemFor(row));
            fly.ShowAt(scBox);
            e.Handled = true;
        };
        var scRow = new Grid { ColumnDefinitions = new ColumnDefinitions("50,*"), VerticalAlignment = VerticalAlignment.Center };
        scRow.Children.Add(PrismDeviceBody.Caps(Loc.T("device.prism.sidechain"))); scRow.Children.Add(Col(scBox, 1));
        return scRow;
    }

    public (Control, Control) GainChangePanel()
    {
        var stack = new StackPanel { Spacing = 7 };
        foreach (int b in DisplayOrder)
        {
            int bb = b;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("65,*,30"), ColumnSpacing = 4 };
            var bar = new PrismGainChangeBar { Height = 9, VerticalAlignment = VerticalAlignment.Center };
            var val = PrismDeviceBody.Mono("", 8, Txt2); val.HorizontalAlignment = HorizontalAlignment.Right;
            row.Children.Add(_s.BandHeader(bb, false));
            row.Children.Add(Col(bar, 1));
            row.Children.Add(Col(val, 2));
            _s.AddReadout(() =>
            {
                bool act = _s.BandActive(bb), bOn = _s.On(BandOn(bb));
                double dyn = bOn ? _s.DynDb(bb) : 0;
                bar.Set(dyn, _s.On(PeakHold), act && bOn);
                val.Text = !act ? "—" : PrismDeviceBody.DbShort(dyn);
                val.Foreground = !act || !bOn ? DimC : dyn > 0.05 ? TealLit : dyn < -0.05 ? RoseLit : Txt2;
                Inactive.Set(row, !act);
            });
            stack.Children.Add(row);
        }
        var range = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children = {
                new TextBlock { Text = Loc.T("device.prism.gain_change"), FontSize = 8, Foreground = Txt2 },
                Col(PrismDeviceBody.Mono(Loc.T("device.prism.change_range"), 8, TxtC), 1) }
        };
        return (CardLayout.Head(CardLayout.Title(Loc.T("device.prism.gain_change")), PrismDeviceBody.Mono(Loc.T("device.prism.unit_db"), 8, MutedC)),
            CardLayout.Rows(stack, CardLayout.Rule(), range));
    }
}
