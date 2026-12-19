// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class FusionDeviceBody : IDeviceBody
{
    public double Width => 700;
    public bool FullBleed => true;
    public double WidthFor(DeviceCardContext ctx, int index) => CardLayout.WidthFor(ctx, index, Width);
    public Control? HeaderAccessory(DeviceCardContext ctx, int index) => CardLayout.SizeToggle(ctx, index);

    public Control Build(DeviceCardContext ctx, int index) =>
        new FusionDevicePanels(ctx, ctx.EditEffect(index), index).Build(CardLayout.IsMini(ctx, index));
}

internal sealed partial class FusionDevicePanels(DeviceCardContext context, EffectCardEditing edit, int index)
{
    // Match FusionParams.h. Mixer channel fields repeat every five slots (Morph, Input A, AUX).
    private const int GainA = 0, GainB = 1, Morph = 2, Direction = 3, Algorithm = 4, Resolution = 5,
        Detail = 6, Gamma = 7, Crest = 8, Bleed = 9, BleedRelease = 10, Ring = 11,
        TransientOn = 12, TransientMode = 13, TransientLength = 14, TransientSens = 15, TransientAmount = 16,
        FormantOn = 17, FormantShift = 18, FormantTransients = 19,
        Mix = 20, Limiter = 35, Output = 36, Wet = 37;

    private static readonly Dictionary<(int Track, long Device, ulong RackDevice), int> ActiveTabs = new();

    private readonly List<Action> _sync = [];
    private readonly float[] _scope = new float[11];

    private double Get(int parameter) => edit.Get(parameter);
    private int Select(int parameter, int count) => Math.Clamp((int)Math.Round(Get(parameter) * (count - 1)), 0, count - 1);
    private void Set(int parameter, double value) => edit.Set(parameter, (float)Math.Clamp(value, 0, 1));

    private void Commit(int parameter, double value)
    {
        edit.Begin(parameter);
        Set(parameter, value);
        edit.End(parameter);
    }

    private void Refresh()
    {
        edit.ReadScope(_scope, _scope.Length);
        for (int i = 0; i < _sync.Count; i++) _sync[i]();
    }

    public Control Build(bool mini)
    {
        var pad = Pad();
        var result = mini
            ? CardLayout.Mini(pad, AlgorithmMenu(), KnobFor(Morph), KnobFor(Direction), KnobFor(Wet, size: 44))
            : Large(pad);
        context.AddDeviceRefresher(Refresh);
        Refresh();
        return result;
    }

    private Control Large(FusionPadControl pad)
    {
        var left = Docked(LeftPanel(), Dock.Left);
        var right = Docked(RightPanel(), Dock.Right);
        var centre = CentrePanel(pad);
        var row = new DockPanel { LastChildFill = true, Margin = new Thickness(5), Children = { left, right, centre } };
        return new Border { Background = NotaPalette.SurfaceCard, Child = row };
    }

    private Control CentrePanel(FusionPadControl pad)
    {
        var key = (context.TrackId, context.Devices?.GetAudioEffectId(index) ?? 0L, edit.RackEffectIdentity);
        string[] tabs =
        [
            Loc.T("device.fusion.morph"),
            Loc.T("device.fusion.transients"),
            Loc.T("device.fusion.filters"),
        ];
        int selected = Math.Clamp(ActiveTabs.GetValueOrDefault(key), 0, tabs.Length - 1);
        var contentHost = new ContentControl();
        var views = new Control?[tabs.Length];
        Control ViewFor(int tab) => tab switch
        {
            0 => new Border { Padding = new Thickness(6), Child = pad },
            1 => TransientsView(),
            _ => FiltersView(),
        };
        void Show(int tab) => contentHost.Content = views[tab] ??= ViewFor(tab);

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
                Padding = new Thickness(8, 0),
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
                Show(iv);
                Refresh();
                e.Handled = true;
            };
            buttons[i] = btn;
            strip.Children.Add(btn);
        }

        var status = CardLayout.Title("");
        _sync.Add(() =>
        {
            bool hasAux = edit.SidechainSource >= 0 || _scope[6] > 0.5f;
            status.Text = hasAux
                ? Loc.F("device.fusion.levels", Db(_scope[0], _scope[1]), Db(_scope[2], _scope[3]), _scope[10])
                : Loc.T("device.fusion.pick_aux");
        });

        var tabRow = new DockPanel { Height = 20, LastChildFill = false };
        tabRow.Children.Add(Docked(new Border { Padding = new Thickness(0, 0, 7, 0), Child = status }, Dock.Right));
        tabRow.Children.Add(Docked(strip, Dock.Left));
        var header = Docked(new Border { BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1), Child = tabRow }, Dock.Top);

        PaintTabs();
        Show(selected);

        var frame = new DockPanel { LastChildFill = true, Children = { header, contentHost } };
        return new RuleSection { Margin = new Thickness(5, 0), Child = frame };
    }

    private FusionPadControl Pad()
    {
        var pad = new FusionPadControl();
        void Begin() { edit.BeginUndoGroup(); edit.Begin(Direction); edit.Begin(Morph); }
        void End() { edit.End(Morph); edit.End(Direction); edit.EndUndoGroup(); }
        pad.Begin += Begin;
        pad.End += End;
        pad.Changed += (x, y) => { Set(Direction, x); Set(Morph, y); };
        pad.Reset += () => { Begin(); Set(Direction, edit.Default(Direction)); Set(Morph, edit.Default(Morph)); End(); };
        _sync.Add(() => { if (!pad.Dragging) pad.Set(Get(Direction), Get(Morph)); });
        ToolTip.SetTip(pad, Loc.T("device.fusion.pad_tip"));
        ValueEntry.AttachAll(pad,
            edit.Field(Direction, edit.Name(Direction), Percent) with { ResetOnDoubleClick = false },
            edit.Field(Morph, edit.Name(Morph), Percent) with { ResetOnDoubleClick = false });
        edit.Learn(pad, Morph, edit.Name(Morph));
        return pad;
    }

    private Control KnobFor(int parameter, string? name = null, Func<double, string>? format = null,
        double size = 34, double width = 56, bool bipolar = false, Func<bool>? dim = null)
    {
        format ??= Percent;
        name ??= edit.Name(parameter);
        var knob = new Knob(Get(parameter), 1)
        {
            Width = size, Height = size, Accent = true, Bipolar = bipolar,
            Default = edit.Default(parameter), Format = format,
        };
        var value = CardLayout.Title(format(Get(parameter)));
        knob.ValueChanged += v => Set(parameter, v);
        knob.GestureBegin += () => edit.Begin(parameter);
        knob.GestureEnd += () => edit.End(parameter);
        edit.Learn(knob, parameter, name);
        _sync.Add(() =>
        {
            double current = Get(parameter);
            if (!knob.Dragging && Math.Abs(knob.Value - current) > 1e-6) knob.Value = current;
            knob.IsDim = dim?.Invoke() ?? false;
            value.Text = format(current);
        });
        return KnobCell(name, knob, value, width);
    }

    private Control Bar(int parameter, string? name = null, Func<double, string>? format = null,
        bool bipolar = false, double labelWidth = 68, double valueWidth = 42)
    {
        name ??= edit.Name(parameter);
        format ??= Percent;
        var row = SliderRow(name, () => Get(parameter), value => Set(parameter, value), () => format(Get(parameter)),
            out var sync, () => edit.Begin(parameter), () => edit.End(parameter),
            () => Commit(parameter, edit.Default(parameter)), bipolar: bipolar, labelWidth: labelWidth,
            valueWidth: valueWidth, textAt: format);
        _sync.Add(sync);
        edit.Learn(row, parameter, name);
        return row;
    }

    private Control Toggle(int parameter, string? name = null)
    {
        name ??= edit.Name(parameter);
        var toggle = Switch(name, () => Get(parameter) >= 0.5, () => Commit(parameter, Get(parameter) >= 0.5 ? 0 : 1), out var sync);
        _sync.Add(sync);
        edit.Learn(toggle, parameter, name);
        return toggle;
    }

    private Control Options(int parameter, string[] labels, Func<bool>? dim = null)
    {
        var segments = Segments(labels, () => Select(parameter, labels.Length),
            i => Commit(parameter, i / (labels.Length - 1.0)), out var sync, fill: true, padX: 3, dim: dim);
        _sync.Add(sync);
        edit.Learn(segments, parameter, edit.Name(parameter));
        return segments;
    }

    private static T Docked<T>(T control, Dock dock) where T : Control { DockPanel.SetDock(control, dock); return control; }
    private static string Percent(double v) => NotaNum.F($"{v * 100:0} %");
    private static string Gain(double v) => NotaNum.F($"{(v - 0.5) * 48:+0.0;−0.0;0.0} dB");
    private static string Db(float l, float r) => NotaNum.F($"{20 * Math.Log10(Math.Max(0.00001f, Math.Max(l, r))):0}");
    private static string Time(double v, double lo, double hi) => NotaNum.F($"{lo * Math.Pow(hi / lo, v):0.0} ms");
    private static string Semitones(double v) => NotaNum.F($"{(v - 0.5) * 48:+0.0;−0.0;0.0} st");
}
