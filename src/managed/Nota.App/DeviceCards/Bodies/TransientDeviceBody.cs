// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Detail · Devices — built-in Nota Transient body (device kind 31), a build of the specs/151
// mockup on the #531 card frame (CardLayout): a centre tabbed graph — Shape (the input with
// the gain change over it, Attack · Sustain beside it) and Key (the key's spectrum under its
// high-pass) — and a right panel with no tabs of its own that follows them (Detector / Key)
// over Clip · Dry/wet · Gain. S is the Shape graph over Attack, Sustain, Gain, Dry/wet. Every
// control is a device param (raw units), so automation / MIDI learn / presets / A-B /
// persistence come for free; the key source is the device's sidechain routing, not a param.
// FullBleed — the shared shell draws the header (name · preset · tag · size · power).

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class TransientDeviceBody : IDeviceBody
{
    // ── Parameter indices (TransientParams.h, contracts/parameters.md) ──────────
    private const int Attack = 0, Sustain = 1, Speed = 2, Release = 3, Focus = 4, Split = 5, KeyHp = 6, KeySlope = 7,
        Listen = 8, Gain = 9, Clip = 10, DryWet = 11, Rise = 13, Lookahead = 14;
    // Scope telemetry (contracts/telemetry.md): the scalars, then four 1 ms rings and the key.
    private const int S_AtkGain = 0, S_SusGain = 1, S_KeyPk = 5, S_SampleRate = 6, S_ExtKey = 7, S_Clipping = 9, kScope = 10;
    private const int EnvN = 2048, KeyN = 2048, ScopeLen = kScope + 4 * EnvN + KeyN;
    private const int RecentPoints = 1000;   // most boost / most cut look back one second
    // The open L tab (Shape / Key) per device, so a size switch or a rebuild keeps it (data-model.md).
    private static readonly Dictionary<(int Track, long Device, ulong RackDevice), int> OpenTabs = new();

    public double Width => 700;
    public double WidthFor(DeviceCardContext ctx, int deviceIndex) => CardLayout.WidthFor(ctx, deviceIndex, Width);
    public Control? HeaderAccessory(DeviceCardContext ctx, int deviceIndex) => CardLayout.SizeToggle(ctx, deviceIndex);
    public bool FullBleed => true;
    public string? Subtitle => Loc.T("device.transient.subtitle");

    public Control Build(DeviceCardContext ctx, int index)
    {
        var edit = ctx.EditEffect(index);
        float P(int p) => edit.Get(p);
        float Mn(int p) => edit.Minimum(p);
        float Mx(int p) => edit.Maximum(p);
        float Def(int p) => edit.Default(p);
        void Begin(int p) => edit.Begin(p);
        void End(int p) => edit.End(p);
        void Raw(int p, double v) => edit.Set(p, (float)Math.Clamp(v, Mn(p), Mx(p)));
        // A discrete edit (a click) is one automation gesture, so it records while the transport does.
        void SetP(int p, double v) { Begin(p); Raw(p, v); End(p); }
        void Reset(int p) => SetP(p, Def(p));
        bool On(int p) => P(p) >= 0.5f;
        // The label on the card, in sentence case (the engine names "Dry/Wet" and "Key Slope").
        string Label(int p) => p == DryWet ? Loc.T("device.transient.dry_wet") : p == KeySlope ? Loc.T("device.transient.slope") : edit.Name(p);
        int Sel(int p, int n) => Math.Clamp((int)Math.Round(P(p)), 0, n - 1);

        var readouts = new List<Action>();
        var scope = new float[ScopeLen];
        int scN = 0;
        double Sc(int i) => scN > i ? scope[i] : 0;
        bool HasRings() => scN >= kScope + 4 * EnvN;
        var envMax = new float[EnvN];
        var envMin = new float[EnvN];
        var envAtk = new float[EnvN];
        var envSus = new float[EnvN];

        // ---- value maps (raw ↔ 0..1 for knobs and sliders) ------------------------------
        (Func<double, double> N, Func<double, double> V) Lin(int p)
        { double a = Mn(p), b = Mx(p); return (v => (v - a) / (b - a), n => a + Math.Clamp(n, 0, 1) * (b - a)); }
        (Func<double, double> N, Func<double, double> V) Log(int p)
        { double a = Mn(p), b = Mx(p); return (v => Math.Log(Math.Clamp(v, a, b) / a) / Math.Log(b / a), n => a * Math.Pow(b / a, Math.Clamp(n, 0, 1))); }

        // ---- formatters -------------------------------------------------------------------
        static string SPct(double v) => NotaNum.F($"{v:+0;−0;0}\u2009%");
        static string Pct(double v) => NotaNum.F($"{v:0}\u2009%");
        static string Ms(double ms) => ms >= 100 ? NotaNum.F($"{ms:0}\u2009ms") : NotaNum.F($"{ms:0.0}\u2009ms");
        static string Hz(double hz) => hz >= 1000 ? NotaNum.F($"{hz / 1000:0.0#}\u2009kHz") : NotaNum.F($"{hz:0}\u2009Hz");
        static string SDb(double db) => NotaNum.F($"{db:+0.0;−0.0;0.0}\u2009dB");
        static string HpF(double v) => v <= 20.5 ? Loc.T("device.transient.off") : Hz(v);

        // A typeable value over a raw-unit parameter through its 0..1 map (⌥-click, specs/035).
        ValueField F(int p, Func<int, (Func<double, double> N, Func<double, double> V)> map, Func<double, string> fmt)
            => new(edit.Name(p), () => map(p).N(P(p)), n => fmt(map(p).V(n)), n => Raw(p, map(p).V(n)),
                () => Begin(p), () => End(p), map(p).N(Def(p))) { After = () => { foreach (var a in readouts) a(); } };

        // ---- small builders ---------------------------------------------------------------
        static TextBlock Value(string t, double fs, IBrush c)
        {
            var tb = new TextBlock { Text = t, FontSize = fs, Foreground = c, VerticalAlignment = VerticalAlignment.Center };
            tb.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
            return tb;
        }

        // Gauge knob over a raw param through its 0..1 map (automation gesture, MIDI learn, live follow).
        Control Knob(int p, Func<double, string> fmt, (Func<double, double> N, Func<double, double> V) map, double cellW = 52, double size = 34, bool bipolar = false)
        {
            var val = Value(fmt(P(p)), 7, TextPrimary);
            var knob = new Knob(map.N(P(p)), 1.0) { Accent = true, Bipolar = bipolar, Default = map.N(Def(p)), Width = size, Height = size };
            knob.Format = n => fmt(map.V(n));
            knob.ValueChanged += n => { Raw(p, map.V(n)); val.Text = fmt(P(p)); };
            knob.GestureBegin += () => Begin(p);
            knob.GestureEnd += () => End(p);
            edit.Learn(knob, p, edit.Name(p));
            readouts.Add(() => { if (!knob.Dragging) { double c = map.N(P(p)); if (Math.Abs(c - knob.Value) > 1e-4) knob.Value = c; } val.Text = fmt(P(p)); });
            return KnobCell(Label(p), knob, val, cellW);
        }

        // A label + value bar over a raw param.
        Control Row(int p, Func<double, string> fmt, (Func<double, double> N, Func<double, double> V) map, Func<bool>? dim = null)
        {
            var row = SliderRow(Label(p), () => map.N(P(p)), n => Raw(p, map.V(n)), () => fmt(P(p)), out var sync,
                begin: () => Begin(p), end: () => End(p), reset: () => Reset(p), dim: dim, labelWidth: 46, valueWidth: 44,
                textAt: n => fmt(map.V(n)));
            readouts.Add(sync);
            edit.Learn(row, p, edit.Name(p));
            return row;
        }

        // On/off switch bound to a param (≥ 0.5 = on).
        Control Toggle(int p, string tip)
        {
            var wrap = Switch(Label(p), () => On(p), () => SetP(p, On(p) ? 0 : 1), out var sync);
            readouts.Add(sync);
            ToolTip.SetTip(wrap, tip);
            // A setup switch (Lookahead) changes the latency: no MIDI Learn, like the Dynamic EQ's.
            if ((edit.Flags(p) & DeviceParamFlags.Config) == 0) edit.Learn(wrap, p, edit.Name(p));
            return wrap;
        }

        // Segmented cells over a discrete raw param (0 … n−1).
        Control Seg(int p, string[] names, string tip, Func<bool>? dim = null)
        {
            var seg = Segments(names, () => Sel(p, names.Length), iv => SetP(p, iv), out var sync, padX: 7, dim: dim);
            readouts.Add(sync);
            ToolTip.SetTip(seg, tip);
            edit.Learn(seg, p, edit.Name(p));
            return seg;
        }

        // ======================================================================
        // CENTRE — Shape
        // ======================================================================
        TransientShapeView ShapeGraph(bool compact)
        {
            var view = new TransientShapeView { Compact = compact };
            ToolTip.SetTip(view, MenuKit.Keys(Loc.T("device.transient.shape_tip")));
            int Param(int h) => h == TransientShapeView.Attack ? Attack : Sustain;
            view.GestureBegin += h => Begin(Param(h));
            view.GestureEnd += h => End(Param(h));
            view.Changed += (h, v) => Raw(Param(h), v);
            view.Reset += h => Reset(Param(h));
            ValueEntry.AttachHandles(view, [F(Attack, Lin, SPct)], [F(Sustain, Lin, SPct)]);
            edit.Learn(view, Attack, edit.Name(Attack));
            readouts.Add(() =>
            {
                view.SetParams(P(Attack), P(Sustain));
                view.SetRings(envMax, envMin, envAtk, envSus, HasRings() ? EnvN : 0);
            });
            return view;
        }
        Control ShapeView() => CardLayout.View(ShapeGraph(false),
            CardLayout.KnobColumn(Knob(Attack, SPct, Lin(Attack), bipolar: true), Knob(Sustain, SPct, Lin(Sustain), bipolar: true)));

        // ======================================================================
        // CENTRE — Key
        // ======================================================================
        Control KeyView()
        {
            var key = new TransientKeyView();
            ToolTip.SetTip(key, MenuKit.Keys(Loc.T("device.transient.key_tip")));
            key.GestureBegin += () => Begin(KeyHp);
            key.GestureEnd += () => End(KeyHp);
            key.Changed += hz => Raw(KeyHp, hz);
            key.Reset += () => Reset(KeyHp);
            ValueEntry.AttachHandles(key, [F(KeyHp, Log, HpF)]);
            edit.Learn(key, KeyHp, edit.Name(KeyHp));
            readouts.Add(() =>
            {
                key.SetFilter(P(KeyHp), On(KeySlope), On(Listen));
                if (scN >= ScopeLen) key.SetKey(scope, kScope + 4 * EnvN, KeyN, Sc(S_SampleRate));
            });
            return CardLayout.View(key);
        }

        // ======================================================================
        // RIGHT — the controls of the centre tab (Shape · Key)
        // ======================================================================
        // Most boost / most cut over the last second (the gain rings), on one line.
        Border Extremes()
        {
            double boost = 0, cut = 0;
            readouts.Add(() =>
            {
                boost = cut = 0;
                if (!HasRings()) return;
                for (int k = EnvN - RecentPoints; k < EnvN; k++)
                {
                    double g = envAtk[k] + envSus[k];
                    boost = Math.Max(boost, g);
                    cut = Math.Min(cut, g);
                }
            });
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,*") };
            void Cell(int col, string name, Func<string> v)
            {
                var lbl = new TextBlock { Text = name, FontSize = 8, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center };
                var val = Value("", 8, TextPrimary);
                val.HorizontalAlignment = HorizontalAlignment.Right;
                val.Margin = new Thickness(0, 0, col == 0 ? 8 : 0, 0);
                readouts.Add(() => val.Text = v());
                Grid.SetColumn(lbl, col);
                Grid.SetColumn(val, col + 1);
                row.Children.Add(lbl);
                row.Children.Add(val);
            }
            Cell(0, Loc.T("device.transient.most_boost"), () => SDb(boost));
            Cell(2, Loc.T("device.transient.most_cut"), () => SDb(cut));
            var box = CardLayout.ReadoutBox(row);
            box.Padding = new Thickness(6, 2); // a slider row tall, so it fits under Rise (specs/151 R10)
            ToolTip.SetTip(box, Loc.T("device.transient.extremes_tip"));
            return box;
        }

        bool FocusFull() => Sel(Focus, 3) == 0;

        (Control, Control) DetectorPanel() => (CardLayout.Head(CardLayout.Title(Loc.T("device.transient.detector")),
            Toggle(Lookahead, Loc.T("device.transient.lookahead_tip"))), CardLayout.Rows(
            Row(Speed, Ms, Log(Speed)),
            Row(Rise, Ms, Lin(Rise)),
            Row(Release, Ms, Log(Release)),
            CardLayout.LabelRow(edit.Name(Focus), Seg(Focus,
                [Loc.T("device.transient.full"), Loc.T("device.transient.low"), Loc.T("device.transient.high")],
                Loc.T("device.transient.focus_tip")), 46),
            Row(Split, Hz, Log(Split), FocusFull),
            Extremes()));

        // The key source: this track, another track, or one pad / chain / voice of it (specs/050).
        (Control, Control) KeyPanel()
        {
            var picker = new SidechainSourcePicker(ctx.Tracks!, ctx.TrackId, () => edit.CurrentSidechainKey,
                (src, part) => edit.SetSidechainKey(src, part));
            var combo = picker.Combo;
            combo.HorizontalAlignment = HorizontalAlignment.Stretch;
            readouts.Add(picker.Sync); // the source can change elsewhere (MCP, undo)
            picker.Picked += _ => ctx.NotifyChanged();
            ToolTip.SetTip(combo, Loc.T("device.transient.source_tip"));
            return (CardLayout.Head(CardLayout.Title(Loc.T("device.transient.key")), Toggle(Listen, Loc.T("device.transient.listen_tip"))),
                CardLayout.Rows(
                    CardLayout.LabelRow(Loc.T("device.transient.source"), combo, 46, stretch: true),
                    CardLayout.Rule(),
                    Row(KeyHp, HpF, Log(KeyHp)),
                    CardLayout.LabelRow(Label(KeySlope), Seg(KeySlope, [NotaNum.F($"12\u2009dB"), NotaNum.F($"24\u2009dB")],
                        Loc.T("device.transient.slope_tip"), () => P(KeyHp) <= 20.5f), 46)));
        }

        // ======================================================================
        // Tab frame + the panel that follows it
        // ======================================================================
        var live = Value("", 7, TextTertiary);
        readouts.Add(() =>
        {
            live.Text = On(Listen) ? Loc.T("device.transient.listening")
                : Loc.F("device.transient.live", SDb(Sc(S_AtkGain)), SDb(Sc(S_SusGain)));
            live.Foreground = On(Listen) ? AccentBright : TextTertiary;
        });
        var tabKey = (ctx.TrackId, ctx.Devices?.GetAudioEffectId(index) ?? 0L, edit.RackEffectIdentity);
        Control root = CardLayout.IsMini(ctx, index)
            ? CardLayout.Mini(ShapeGraph(true), null,
                Knob(Attack, SPct, Lin(Attack), 56, bipolar: true), Knob(Sustain, SPct, Lin(Sustain), 56, bipolar: true),
                Knob(Gain, SDb, Lin(Gain), 56, bipolar: true), Knob(DryWet, Pct, Lin(DryWet), 56))
            : CardLayout.Large([Loc.T("device.transient.shape"), Loc.T("device.transient.key")], Math.Clamp(OpenTabs.GetValueOrDefault(tabKey), 0, 1),
                t => t == 1 ? KeyView() : ShapeView(),
                t => t == 1 ? KeyPanel() : DetectorPanel(),
                live,
                CardLayout.Output(Toggle(Clip, Loc.T("device.transient.clip_tip")), Knob(DryWet, Pct, Lin(DryWet), 58, 44),
                    Knob(Gain, SDb, Lin(Gain), 54, bipolar: true)),
                t => { OpenTabs[tabKey] = t; Refresh(); });

        void Refresh()
        {
            scN = edit.ReadScope(scope, ScopeLen);
            if (HasRings())
            {
                Array.Copy(scope, kScope, envMax, 0, EnvN);
                Array.Copy(scope, kScope + EnvN, envMin, 0, EnvN);
                Array.Copy(scope, kScope + 2 * EnvN, envAtk, 0, EnvN);
                Array.Copy(scope, kScope + 3 * EnvN, envSus, 0, EnvN);
            }
            foreach (var a in readouts) a();
        }
        ctx.AddDeviceRefresher(Refresh);
        Refresh();
        return root;
    }
}
