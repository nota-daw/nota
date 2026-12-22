// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;
using static Nota.App.DeviceCardKit;
using static Nota.App.CardLayout;

namespace Nota.App;

internal sealed class ShifterDeviceBody : IDeviceBody
{
    public double Width => 700;
    public bool FullBleed => true;
    public string Subtitle => string.Empty;
    public double WidthFor(DeviceCardContext ctx, int deviceIndex) => CardLayout.WidthFor(ctx, deviceIndex, Width);
    public Control HeaderAccessory(DeviceCardContext ctx, int deviceIndex)
    {
        var edit = ctx.EditEffect(deviceIndex);
        var mode = new TextBlock { FontSize = NotaType.Caption, Foreground = TextSecondary };
        var midi = new TextBlock
        {
            FontSize = NotaType.DeviceTab, Foreground = AccentBright,
            MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var row = Line(6, mode, midi);
        if (CardLayout.SizeToggle(ctx, deviceIndex) is { } size) row.Children.Add(size);
        void Refresh()
        {
            mode.Text = ShifterPanel.ModeName(ShifterPanel.ModeIndex(edit));
            bool on = ShifterPanel.MidiEnabled(edit);
            midi.IsVisible = on;
            if (on)
                midi.Text = !CardLayout.IsMini(ctx, deviceIndex) && edit.SidechainSource >= 0
                    ? Loc.F("device.shifter.midi_active", edit.SidechainName(Loc.T("device.shifter.none")))
                    : Loc.T("device.shifter.midi");
        }
        ctx.AddDeviceRefresher(Refresh);
        Refresh();
        return row;
    }

    public Control Build(DeviceCardContext ctx, int deviceIndex) =>
        new ShifterPanel(ctx, ctx.EditEffect(deviceIndex), deviceIndex).Build(CardLayout.IsMini(ctx, deviceIndex));
}

// Fixed-width L (700 × 260) and compact S (260 × 260) card for Nota Shifter.
// Left: Mode, Tuning & Delay · Centre: tabbed LFO / MIDI · Right: Envelope & Output.
internal sealed class ShifterPanel(DeviceCardContext ctx, EffectCardEditing edit, int index)
{
    private const int Mode = 0, Coarse = 1, Fine = 2, Frequency = 3, FineHz = 4, Wide = 5, Window = 6,
        Delay = 7, DelaySync = 8, Time = 9, Division = 10, Feedback = 11, Tone = 12,
        Wave = 13, Sync = 14, Rate = 15, Beat = 16, Depth = 17, DepthHz = 18,
        Duty = 19, SpinMode = 20, Phase = 21, Spin = 22, Width = 23, Offset = 24,
        Envelope = 25, Attack = 26, Release = 27, EnvAmount = 28, EnvHz = 29,
        Drive = 30, Gain = 31, Wet = 32, Midi = 33, Glide = 34, Bend = 35;

    private const double LeftWidth = 196;
    private static readonly Dictionary<(int Track, long Device, ulong RackDevice), int> ActiveTabs = new();
    private static readonly string[] Beats = ["1/32", "1/16T", "1/16", "1/8T", "3/32", "1/8", "1/4", "3/8", "1/2", "5/8", "3/4", "7/8", "1/1"];

    private readonly List<Action> _sync = [];

    private bool On(int slot) => edit.Get(slot) >= .5f;
    private int Index(int slot, int last) => Math.Clamp((int)Math.Round(edit.Get(slot) * last, MidpointRounding.AwayFromZero), 0, last);
    internal static int ModeIndex(EffectCardEditing source) => (int)Math.Round(source.Get(Mode) * 2, MidpointRounding.AwayFromZero);
    internal static bool MidiEnabled(EffectCardEditing source) => source.Get(Midi) >= .5f;
    internal static string ModeName(int mode) => mode switch
    {
        0 => Loc.T("device.shifter.pitch"),
        1 => Loc.T("device.shifter.freq"),
        _ => Loc.T("device.shifter.ring"),
    };
    private static string ModeHint(int mode) => mode switch
    {
        0 => Loc.T("device.shifter.pitch_hint"),
        1 => Loc.T("device.shifter.freq_hint"),
        _ => Loc.T("device.shifter.ring_hint"),
    };
    private bool IsPitch => ModeIndex(edit) == 0;
    private bool LfoActive => edit.Get(IsPitch ? Depth : DepthHz) > 0;
    private bool EnvelopeActive => On(Envelope) && edit.Get(IsPitch ? EnvAmount : EnvHz) != .5f;
    private bool IsRing => ModeIndex(edit) == 2;
    private bool IsHold => Index(Wave, 9) == 9;
    private bool IsSpin => Index(Wave, 9) < 8 && On(SpinMode);

    private static double Signed(double v) => 2 * v - 1;
    private static double SignedFreq(double v) => 10000 * Signed(v) * Math.Abs(Signed(v));
    private static string Percent(double v) => NotaNum.F($"{100 * v:0}\u2009%");
    private static string SignedPercent(double v) => NotaNum.F($"{100 * Signed(v):+0;−0;0}\u2009%");
    private static string Degrees(double v) => NotaNum.F($"{360 * v:0}°");
    private static string DivisionText(double v) => Beats[Math.Clamp((int)Math.Round(v * 12, MidpointRounding.AwayFromZero), 0, 12)];
    private static string Cents(double v) => NotaNum.F($"{100 * Signed(v):+0;−0;0}\u2009ct");
    private static string SignedSt(double st) => NotaNum.F($"{st:+0.#;−0.#;0}\u2009st");
    private static string St(double st) => NotaNum.F($"{st:0.#}\u2009st");
    private static string Db(double db) => NotaNum.F($"{db:0.0}\u2009dB");

    private static string Ms(double ms) => ms >= 1000
        ? NotaNum.F($"{ms / 1000:0.0}\u2009s")
        : ms >= 100 ? NotaNum.F($"{ms:0}\u2009ms")
        : ms >= 10 ? NotaNum.F($"{ms:0.0}\u2009ms")
        : NotaNum.F($"{ms:0.0#}\u2009ms");

    private static string Hz(double hz, bool signed = false)
    {
        double abs = Math.Abs(hz);
        string sign = signed && hz > 0.005 ? "+" : hz < -0.005 ? NotaNum.Minus : "";
        if (abs >= 1000) return sign + NotaNum.F($"{abs / 1000:0.#}\u2009kHz");
        if (abs >= 100) return sign + NotaNum.F($"{abs:0}\u2009Hz");
        if (abs >= 10) return sign + NotaNum.F($"{abs:0.0}\u2009Hz");
        return sign + NotaNum.F($"{abs:0.##}\u2009Hz");
    }

    private static string RateHz(double v)
    {
        double hz = .01 * Math.Pow(4000, v);
        return hz >= 10 ? NotaNum.F($"{hz:0.0}\u2009Hz") : NotaNum.F($"{hz:0.00}\u2009Hz");
    }

    private static T Docked<T>(T control, Dock dock) where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }

    public Control Build(bool mini)
    {
        Control root = mini ? BuildMini() : BuildLarge();
        void Refresh()
        {
            for (int i = 0; i < _sync.Count; i++) _sync[i]();
        }
        ctx.AddDeviceRefresher(Refresh);
        Refresh();
        return root;
    }

    // ── S (260 × 260) ────────────────────────────────────────────────────────
    private Control BuildMini()
    {
        var graph = WaveControl();
        var modes = ModeSegments(fill: false, padX: 7);
        var coarse = Either(() => IsPitch,
            Dial(Coarse, Loc.T("device.shifter.coarse"), v => SignedSt(Math.Round(24 * Signed(v))), 34, 56, bipolar: true, dim: () => On(Midi)),
            Dial(Frequency, Loc.T("device.shifter.coarse"), v => Hz(SignedFreq(v), signed: true), 34, 56, bipolar: true, dim: () => On(Midi)));
        var fine = Either(() => IsPitch,
            Dial(Fine, Loc.T("device.shifter.fine"), Cents, 34, 56, bipolar: true, dim: () => On(Midi), liveLabel: FineLabel),
            Dial(FineHz, Loc.T("device.shifter.fine"), v => Hz(10 * Signed(v), signed: true), 34, 56, bipolar: true, dim: () => On(Midi), liveLabel: FineLabel));
        var lfo = Either(() => IsPitch,
            Dial(Depth, Loc.T("device.shifter.lfo"), v => St(24 * v), 34, 56),
            Dial(DepthHz, Loc.T("device.shifter.lfo"), v => Hz(10000 * v * v), 34, 56));
        var wet = Dial(Wet, edit.Name(Wet), Percent, 34, 56);
        var glide = Dial(Glide, edit.Name(Glide), v => Ms(2000 * v * v), 34, 56);
        var bend = Dial(Bend, Loc.T("device.shifter.bend"), v => St(Math.Round(24 * v)), 34, 56);
        return Mini(graph, modes, Either(() => On(Midi), glide, coarse), Either(() => On(Midi), bend, fine), lfo, wet);
    }

    // ── L (700 × 260) ────────────────────────────────────────────────────────
    private Control BuildLarge()
    {
        var left = Docked(LeftPanel(), Dock.Left);
        var right = Docked(RightPanel(), Dock.Right);
        var centre = CentrePanel();
        var row = new DockPanel { LastChildFill = true, Margin = new Thickness(5), Children = { left, right, centre } };
        return new Border { Background = NotaPalette.SurfaceCard, Child = row };
    }

    private Control LeftPanel()
    {
        var headBar = HeaderBar(Head(ModeSegments(fill: false, padX: 4, fontSize: 8), Toggle(Wide, dim: () => On(Midi))));

        var coarse = Either(() => IsPitch,
            Dial(Coarse, Loc.T("device.shifter.coarse"), v => SignedSt(Math.Round(24 * Signed(v))), 44, 86, bipolar: true, dim: () => On(Midi)),
            Dial(Frequency, Loc.T("device.shifter.coarse"), v => Hz(SignedFreq(v), signed: true), 44, 86, bipolar: true, dim: () => On(Midi)));
        var fine = Either(() => IsPitch,
            Dial(Fine, Loc.T("device.shifter.fine"), Cents, 34, 86, bipolar: true, dim: () => On(Midi), liveLabel: FineLabel),
            Dial(FineHz, Loc.T("device.shifter.fine"), v => Hz(10 * Signed(v), signed: true), 34, 86, bipolar: true, dim: () => On(Midi), liveLabel: FineLabel));

        var knobs = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Margin = new Thickness(0, 1, 0, 0) };
        coarse.HorizontalAlignment = fine.HorizontalAlignment = HorizontalAlignment.Center;
        coarse.VerticalAlignment = fine.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetColumn(fine, 1);
        knobs.Children.Add(coarse);
        knobs.Children.Add(fine);

        var windowRow = Bar(Window, edit.Name(Window), v => Ms(10 + 100 * v), labelWidth: 46, valueWidth: 42, dim: () => !IsPitch);
        var delayHead = Ends(Toggle(Delay),
            Select(DelaySync, Loc.T("device.shifter.ms"), Loc.T("device.shifter.sync"), padX: 5, fontSize: 8, dim: () => !On(Delay)));
        var timeRow = Either(() => On(DelaySync),
            Bar(Division, edit.Name(Time), DivisionText, labelWidth: 46, valueWidth: 42, dim: () => !On(Delay)),
            Bar(Time, edit.Name(Time), v => Ms(Math.Pow(2000, v)), labelWidth: 46, valueWidth: 42, dim: () => !On(Delay)));
        var fbRow = Bar(Feedback, edit.Name(Feedback), v => Percent(.98 * v), labelWidth: 46, valueWidth: 42, dim: () => !On(Delay));
        var toneRow = Bar(Tone, edit.Name(Tone), v => Hz(100 * Math.Pow(220, v)), labelWidth: 46, valueWidth: 42, dim: () => !On(Delay));

        var body = new StackPanel
        {
            Spacing = 5, Margin = new Thickness(7, 5, 7, 5),
            Children = { knobs, windowRow, Rule(), delayHead, timeRow, fbRow, toneRow },
        };

        var frame = new DockPanel { LastChildFill = true, Children = { Docked(headBar, Dock.Top), body } };
        return new RuleSection { Width = LeftWidth, Child = frame };
    }

    private Control CentrePanel()
    {
        var key = (ctx.TrackId, ctx.Devices?.GetAudioEffectId(index) ?? 0L, edit.RackEffectIdentity);
        string[] tabs = [Loc.T("device.shifter.lfo"), Loc.T("device.shifter.midi")];
        int selected = Math.Clamp(ActiveTabs.GetValueOrDefault(key), 0, tabs.Length - 1);

        var host = new ContentControl();
        var views = new Control?[tabs.Length];
        Control ViewFor(int tab) => tab == 0 ? LfoTab() : MidiTab();
        void ShowTab(int tab) => host.Content = views[tab] ??= ViewFor(tab);

        var buttons = new Border[tabs.Length];
        void PaintTabs()
        {
            for (int i = 0; i < tabs.Length; i++)
            {
                bool on = i == selected;
                buttons[i].Background = on ? Card2 : Brushes.Transparent;
                buttons[i].BorderBrush = on ? Brass : Brushes.Transparent;
                var tb = (TextBlock)buttons[i].Child!;
                tb.Foreground = on ? NotaPalette.TextPrimary : TextTertiary;
                tb.FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal;
            }
        }

        var strip = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < tabs.Length; i++)
        {
            int iv = i;
            var btn = new Border
            {
                Padding = new Thickness(9, 0),
                BorderThickness = new Thickness(0, 0, 0, 2),
                BorderBrush = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new TextBlock
                {
                    Text = tabs[i], FontSize = 9, Foreground = TextTertiary,
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                },
            };
            btn.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(btn).Properties.IsLeftButtonPressed) return;
                selected = iv;
                ActiveTabs[key] = iv;
                PaintTabs();
                ShowTab(iv);
                for (int r = 0; r < _sync.Count; r++) _sync[r]();
                e.Handled = true;
            };
            buttons[i] = btn;
            strip.Children.Add(btn);
        }

        var barDock = new DockPanel { Height = 20, LastChildFill = false };
        barDock.Children.Add(Docked(strip, Dock.Left));
        var tabBar = Docked(new Border { BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1), Child = barDock }, Dock.Top);

        PaintTabs();
        ShowTab(selected);

        var frame = new DockPanel { LastChildFill = true, Children = { tabBar, host } };
        return new RuleSection { Margin = new Thickness(5, 0), Child = frame };
    }

    private Control LfoTab()
    {
        var graph = WaveControl();
        graph.Height = 78;

        string phaseLabel = Loc.T("device.shifter.phase");
        var stereo = Either(() => IsHold,
            Bar(Width, edit.Name(Width), Percent, labelWidth: 36, valueWidth: 38),
            Either(() => IsSpin,
                Bar(Spin, edit.Name(Spin), v => Percent(v * .5), labelWidth: 36, valueWidth: 38),
                Bar(Phase, phaseLabel, Degrees, labelWidth: 36, valueWidth: 38)));

        var dutyRow = Bar(Duty, edit.Name(Duty), SignedPercent, bipolar: true, labelWidth: 36, valueWidth: 38, dim: () => IsHold);
        var offsetRow = Bar(Offset, edit.Name(Offset), Degrees, labelWidth: 36, valueWidth: 38, dim: () => !On(Sync));
        var stereoMode = Select(SpinMode, phaseLabel, Loc.T("device.shifter.spin"), fill: true, padX: 4, fontSize: 8, dim: () => Index(Wave, 9) >= 8);

        var shape = ShapeMenu();
        shape.HorizontalAlignment = HorizontalAlignment.Stretch;
        var leftCol = new StackPanel
        {
            Spacing = 5, VerticalAlignment = VerticalAlignment.Center,
            Children = { shape, Select(Sync, Loc.T("device.shifter.hz"), Loc.T("device.shifter.sync"), fill: true, padX: 4) },
        };

        string rateLabel = Loc.T("device.shifter.rate"), amountLabel = Loc.T("device.shifter.amount");
        var rateKnob = Either(() => On(Sync),
            Dial(Beat, rateLabel, DivisionText, 34, 62),
            Dial(Rate, rateLabel, RateHz, 34, 62));
        var amountKnob = Either(() => IsPitch,
            Dial(Depth, amountLabel, v => St(24 * v), 34, 62),
            Dial(DepthHz, amountLabel, v => Hz(10000 * v * v), 34, 62));

        var bottom = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(rateKnob, 1);
        Grid.SetColumn(amountKnob, 2);
        bottom.Children.Add(leftCol);
        bottom.Children.Add(rateKnob);
        bottom.Children.Add(amountKnob);

        return new StackPanel
        {
            Spacing = 5, Margin = new Thickness(7, 6, 7, 5),
            Children = { graph, Pair(dutyRow, stereo), Pair(offsetRow, stereoMode), Rule(), bottom },
        };
    }

    private Control MidiTab()
    {
        Control? menuRef = null;
        var (menu, sync) = Dropdown(() => edit.SidechainName(Loc.T("device.shifter.none")), fly =>
        {
            void Add(int id, string name, bool enabled, string? tip)
            {
                var item = new MenuItem { Header = name, IsChecked = edit.SidechainSource == id, ToggleType = MenuItemToggleType.Radio, IsEnabled = enabled };
                if (tip != null) ToolTip.SetTip(item, tip);
                if (enabled)
                    item.Click += (_, _) =>
                    {
                        int result = edit.SetSidechainKey(id, Nota.Engine.SidechainKey.WholeTrack);
                        if (result == 0) ctx.NotifyChanged();
                        else if (result == -2 && menuRef is not null) ToolTip.SetTip(menuRef, Loc.T("device.sidechain.no_free_routes_every_sidechain"));
                    };
                fly.Items.Add(item);
            }
            Add(-1, Loc.T("device.shifter.none"), enabled: true, tip: null);
            if (ctx.Tracks is not { } tracks) return;
            var instrumentIds = new HashSet<int>();
            for (int i = 0; i < tracks.Count; i++)
                if (tracks.TryGetSnapshot(i, out var info) && info.Kind == Nota.Engine.TrackKind.Instrument)
                    instrumentIds.Add(info.Id);
            foreach (var entry in SidechainSourcePicker.Entries(tracks, ctx.TrackId, edit.CurrentSidechainKey, parts: false))
                if (instrumentIds.Contains(entry.Key.SourceTrackId))
                    Add(entry.Key.SourceTrackId, entry.Label, entry.Enabled, entry.Tip);
        }, Loc.T("device.shifter.source_tip"), disabled: () => !On(Midi) || !edit.AcceptsSidechain);
        menuRef = menu;
        menu.HorizontalAlignment = HorizontalAlignment.Stretch;
        _sync.Add(sync);

        var controlSeg = Select(Midi, Loc.T("device.shifter.internal"), Loc.T("device.shifter.midi"), fill: true, padX: 4);
        var glideRow = Bar(Glide, edit.Name(Glide), v => Ms(2000 * v * v), labelWidth: 62, valueWidth: 46, dim: () => !On(Midi));
        var bendRow = Bar(Bend, Loc.T("device.shifter.bend"), v => St(Math.Round(24 * v)), labelWidth: 62, valueWidth: 46, dim: () => !On(Midi));
        ToolTip.SetTip(glideRow, Loc.T("device.shifter.glide_tip"));
        ToolTip.SetTip(bendRow, Loc.T("device.shifter.bend_tip"));

        var controlRow = LabelRow(Loc.T("device.shifter.control"), controlSeg, 62, stretch: true);
        var sourceRow = LabelRow(Loc.T("device.shifter.source"), menu, 62, stretch: true);
        ToolTip.SetTip(sourceRow, Loc.T("device.shifter.source_tip"));
        if (controlSeg is Border segBorder && segBorder.Child is Panel segRow && segRow.Children.Count >= 2)
            ToolTip.SetTip(segRow.Children[0], Loc.T("device.shifter.internal_hint"));
        int? tipMode = null;
        _sync.Add(() =>
        {
            int mode = ModeIndex(edit);
            if (tipMode == mode) return;
            tipMode = mode;
            string midiTip = mode switch
            {
                0 => Loc.T("device.shifter.pitch_midi_hint"),
                1 => Loc.T("device.shifter.freq_midi_hint"),
                _ => Loc.T("device.shifter.ring_midi_hint"),
            };
            ToolTip.SetTip(controlRow, midiTip);
            if (controlSeg is Border b && b.Child is Panel r && r.Children.Count >= 2)
                ToolTip.SetTip(r.Children[1], midiTip);
        });

        return new StackPanel
        {
            Spacing = 10, Margin = new Thickness(10, 12, 10, 10), VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                controlRow,
                sourceRow,
                Rule(),
                glideRow,
                bendRow,
            },
        };
    }

    private Control RightPanel()
    {
        var headBar = HeaderBar(Toggle(Envelope, Loc.T("device.shifter.follower")));

        var attackKnob = Dial(Attack, edit.Name(Attack), v => Ms(.1 * Math.Pow(10000, v)), 34, 56, dim: () => !On(Envelope));
        var releaseKnob = Dial(Release, edit.Name(Release), v => Ms(Math.Pow(10000, v)), 34, 56, dim: () => !On(Envelope));
        var envKnob = Either(() => IsPitch,
            Dial(EnvAmount, Loc.T("device.shifter.amount"), v => SignedSt(24 * Signed(v)), 34, 58, bipolar: true, dim: () => !On(Envelope)),
            Dial(EnvHz, Loc.T("device.shifter.amount"), v => Hz(SignedFreq(v), signed: true), 34, 58, bipolar: true, dim: () => !On(Envelope)));

        var envBody = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*"),
            Margin = new Thickness(6, 4), VerticalAlignment = VerticalAlignment.Center,
        };
        attackKnob.HorizontalAlignment = releaseKnob.HorizontalAlignment = envKnob.HorizontalAlignment = HorizontalAlignment.Center;
        attackKnob.VerticalAlignment = releaseKnob.VerticalAlignment = envKnob.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(releaseKnob, 1);
        Grid.SetColumn(envKnob, 2);
        envBody.Children.Add(attackKnob);
        envBody.Children.Add(releaseKnob);
        envBody.Children.Add(envKnob);

        var driveSwitch = Toggle(Drive, dim: () => !IsRing);
        var driveKnob = Dial(Gain, edit.Name(Gain), v => Db(30 * v), 34, 72, dim: () => !IsRing || !On(Drive));
        var wetKnob = Dial(Wet, edit.Name(Wet), Percent, 44, 76);

        var outputKnobs = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Margin = new Thickness(0, 4, 0, 4) };
        driveKnob.HorizontalAlignment = wetKnob.HorizontalAlignment = HorizontalAlignment.Center;
        driveKnob.VerticalAlignment = wetKnob.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetColumn(wetKnob, 1);
        outputKnobs.Children.Add(driveKnob);
        outputKnobs.Children.Add(wetKnob);

        var outputStack = new StackPanel
        {
            Children = { new Border { Margin = new Thickness(0, 5, 0, 0), Child = driveSwitch }, outputKnobs },
        };
        var outputFooter = new Border
        {
            BorderBrush = NotaPalette.GraphBorder, BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(8, 0), Child = outputStack,
        };

        var frame = new DockPanel
        {
            LastChildFill = true,
            Children = { Docked(headBar, Dock.Top), Docked(outputFooter, Dock.Bottom), envBody },
        };
        return new RuleSection { Width = RightWidth, Child = frame };
    }

    // ── Shared controls ──────────────────────────────────────────────────────
    private string FineLabel() => On(Wide) ? Loc.T("device.shifter.spread") : Loc.T("device.shifter.fine");

    private ShifterWave WaveControl()
    {
        var graph = new ShifterWave(edit, () => (IsHold ? Width : IsSpin ? Spin : Phase, !IsHold),
            () => On(Sync) ? DivisionText(edit.Get(Beat)) : RateHz(edit.Get(Rate)));
        bool? hold = null;
        _sync.Add(() =>
        {
            if (hold == IsHold) return;
            hold = IsHold;
            graph.Cursor = new Cursor(IsHold ? StandardCursorType.SizeNorthSouth : StandardCursorType.SizeAll);
            ToolTip.SetTip(graph, IsHold ? Loc.T("device.shifter.width_drag") : Loc.T("device.shifter.drag"));
        });
        _sync.Add(graph.InvalidateVisual);
        return graph;
    }

    private Control ModeSegments(bool fill, double padX, double fontSize = NotaType.RowLabel)
    {
        string[] names = [ModeName(0), ModeName(1), ModeName(2)];
        var seg = Segments(names, () => ModeIndex(edit), i => Commit(Mode, i / 2.0), out var sync, fill: fill, padX: padX, fontSize: fontSize);
        if (seg.Child is Panel row)
            for (int i = 0; i < row.Children.Count; i++) ToolTip.SetTip(row.Children[i], ModeHint(i));
        return Bind(seg, Mode, sync);
    }

    private Control ShapeMenu()
    {
        string[] labels = [Loc.T("device.shifter.sine"), Loc.T("device.shifter.triangle"), Loc.T("device.shifter.analog"),
            Loc.T("device.shifter.tri8"), Loc.T("device.shifter.tri16"), Loc.T("device.shifter.up"),
            Loc.T("device.shifter.down"), Loc.T("device.shifter.rectangle"), Loc.T("device.shifter.random"), Loc.T("device.shifter.hold")];
        var (menu, sync) = Dropdown(labels, () => Index(Wave, 9), i => Commit(Wave, i / 9.0), edit.Name(Wave));
        return Bind(menu, Wave, sync);
    }

    private static Border HeaderBar(Control child) => new()
    {
        Height = 20, Padding = new Thickness(7, 0),
        BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1),
        Child = child,
    };

    private Control Show(Control control, Func<bool> visible)
    {
        _sync.Add(() => control.IsVisible = visible());
        return control;
    }

    private Control Either(Func<bool> test, Control a, Control b) =>
        new Grid { Children = { Show(a, test), Show(b, () => !test()) } };

    private void Commit(int slot, double value)
    {
        edit.Begin(slot);
        edit.Set(slot, (float)value);
        edit.End(slot);
    }

    private Control Bind(Control control, int slot, Action sync, Func<bool>? dim = null)
    {
        edit.Learn(control, slot, edit.Name(slot));
        _sync.Add(sync);
        if (dim != null) _sync.Add(() => control.IsEnabled = !dim());
        return control;
    }

    private Control Toggle(int slot, string? label = null, Func<bool>? dim = null)
    {
        var toggle = Switch(label ?? edit.Name(slot), () => On(slot), () => Commit(slot, On(slot) ? 0 : 1), out var sync, dim: dim);
        return Bind(toggle, slot, sync, dim);
    }

    private Control Select(int slot, string a, string b, bool fill = false, double padX = 4, double fontSize = NotaType.RowLabel, Func<bool>? dim = null)
    {
        var result = Segments([a, b], () => Index(slot, 1), i => Commit(slot, i), out var sync, fill: fill, padX: padX, fontSize: fontSize, dim: dim);
        return Bind(result, slot, sync, dim);
    }

    private Control Bar(int slot, string label, Func<double, string> format, bool bipolar = false, bool modulation = false,
        double labelWidth = 44, double valueWidth = 42, Func<bool>? dim = null)
    {
        var bar = SliderRow(label, () => edit.Get(slot), v => edit.Set(slot, (float)v), () => format(edit.Get(slot)),
            out var sync, () => edit.Begin(slot), () => edit.End(slot), () => Commit(slot, edit.Default(slot)),
            bipolar: bipolar, dim: dim, labelWidth: labelWidth, valueWidth: valueWidth, modulation: modulation, textAt: format);
        if (bar.Children[^1] is TextBlock value)
        {
            value.FontSize = NotaType.Caption;
            value.Width = Math.Max(valueWidth, 46);
            if (modulation)
            {
                var paint = sync;
                sync = () =>
                {
                    paint();
                    if (EnvelopeActive) value.Foreground = AccentBright;
                };
            }
        }
        return Bind(bar, slot, sync, dim);
    }

    private Control Dial(int slot, string label, Func<double, string> format, double size = 34, double cellW = 58,
        bool bipolar = false, Func<bool>? dim = null, Func<string>? liveLabel = null)
    {
        var knob = new Knob(edit.Get(slot), 1)
        {
            Width = size, Height = size, Default = edit.Default(slot),
            Accent = true, Format = format, Bipolar = bipolar,
        };
        var value = Title(format(knob.Value));
        knob.GestureBegin += () => edit.Begin(slot);
        knob.GestureEnd += () => edit.End(slot);
        knob.ValueChanged += v => edit.Set(slot, (float)v);
        var cell = KnobCell(label, knob, value, cellW);
        value.FontSize = NotaType.DeviceBody;
        value.LineHeight = 11;
        var labelText = liveLabel is not null && cell is StackPanel sp && sp.Children.Count >= 3 ? sp.Children[2] as TextBlock : null;
        Bind(knob, slot, () =>
        {
            bool d = dim?.Invoke() ?? false;
            cell.IsEnabled = !d;
            knob.IsDim = d;
            bool marked = slot switch
            {
                Coarse or Frequency => !d && (LfoActive || EnvelopeActive),
                Depth or DepthHz => LfoActive,
                EnvAmount or EnvHz => !d && EnvelopeActive,
                _ => false,
            };
            knob.ArcColor = marked ? ModInk : null;
            if (!knob.Dragging && Math.Abs(knob.Value - edit.Get(slot)) > 1e-6) knob.Value = edit.Get(slot);
            value.Text = format(knob.Value);
            value.Foreground = d ? TextDisabled : marked ? AccentBright : TextPrimary;
            if (labelText is not null && liveLabel is not null) labelText.Text = NotaText.Label(liveLabel());
        });
        return cell;
    }
}
