// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Nota.Application.Localization;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal sealed class FusionDeviceBody : IDeviceBody
{
    public double Width => 700;
    public bool FullBleed => true;
    public double WidthFor(DeviceCardContext ctx, int index) => CardLayout.WidthFor(ctx, index, Width);
    public Control? HeaderAccessory(DeviceCardContext ctx, int index) => CardLayout.SizeToggle(ctx, index);

    public Control Build(DeviceCardContext ctx, int index) => new FusionDevicePanels(ctx, ctx.EditEffect(index), index).Build(CardLayout.IsMini(ctx, index));
}

internal sealed partial class FusionDevicePanels(DeviceCardContext context, EffectCardEditing edit, int index)
{
    // Match FusionParams.h. Zone fields repeat every six slots, mixer fields every five.
    private const int Source = 0, GainA = 1, GainB = 2, Morph = 3, Direction = 4, Algorithm = 5, Resolution = 6,
        Detail = 7, Gamma = 8, Crest = 9, Bleed = 10, BleedRelease = 11, Ring = 12,
        Transient = 13, TransientMode = 14, Length = 15, Sensitivity = 16, Amount = 17,
        Formant = 18, Shift = 19, ShiftTransients = 20,
        Bank = 21, Mode = 22, SliceSize = 23, MinSlice = 24, MaxSlice = 25, Inertia = 26, Fade = 27,
        SkipSilence = 28, Threshold = 29, Range = 30, Tempo = 31, ZoneInput = 32, ZoneSort = 33, Zones = 34,
        Mix = 52, Reverb = 72, Size = 73, Damping = 74, Limiter = 75, Output = 76, Wet = 77;

    private static readonly Dictionary<(int Track, long Device, ulong RackDevice), int> ActiveTabs = new();

    private readonly List<Action> _sync = [];
    private readonly float[] _scope = new float[16];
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
        var result = mini ? CardLayout.Mini(pad, AlgorithmMenu(),
            KnobFor(Morph), KnobFor(Direction), KnobFor(Wet, size: 44)) : Large(pad);
        AttachDrop(result);
        context.AddDeviceRefresher(Refresh);
        Refresh();
        return result;
    }

    private Control Large(FusionPadControl pad)
    {
        var key = (context.TrackId, context.Devices?.GetAudioEffectId(index) ?? 0L, edit.RackEffectIdentity);
        var extra = CardLayout.Title("");
        _sync.Add(() => extra.Text = InputStatus(Select(Source, 3), _scope) ??
            Loc.F("device.fusion.levels", Db(_scope[0], _scope[1]), Db(_scope[2], _scope[3]), _scope[15]));
        var root = CardLayout.Large(
            [Loc.T("device.fusion.morph"), Loc.T("device.fusion.transients_formant"), Loc.T("device.fusion.file_source"), Loc.T("device.fusion.mixer")],
            ActiveTabs.GetValueOrDefault(key),
            tab => tab switch { 0 => MorphView(pad), 1 => TransientView(), 2 => FileView(), _ => MixerView() },
            tab => tab switch { 0 => InputsPanel(), 1 => TransientPanel(), 2 => FilePanel(), _ => MixerPanel() },
            extra, OutputStrip(), tab => { ActiveTabs[key] = tab; Refresh(); });
        return root;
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

    private Control KnobFor(int parameter, string? name = null, Func<double, string>? format = null, double size = 34, double width = 52)
    {
        format ??= Percent;
        name ??= edit.Name(parameter);
        var knob = new Knob(Get(parameter), 1) { Width = size, Height = size, Accent = true, Default = edit.Default(parameter), Format = format };
        var value = CardLayout.Title(format(Get(parameter)));
        knob.ValueChanged += v => Set(parameter, v);
        knob.GestureBegin += () => edit.Begin(parameter);
        knob.GestureEnd += () => edit.End(parameter);
        edit.Learn(knob, parameter, name);
        _sync.Add(() =>
        {
            double current = Get(parameter);
            if (!knob.Dragging && Math.Abs(knob.Value - current) > 1e-6) knob.Value = current;
            value.Text = format(current);
        });
        return KnobCell(name, knob, value, width);
    }

    private Control Bar(int parameter, string? name = null, Func<double, string>? format = null, bool bipolar = false, double labelWidth = 68, double valueWidth = 42)
    {
        name ??= edit.Name(parameter);
        format ??= Percent;
        var row = SliderRow(name, () => Get(parameter), value => Set(parameter, value), () => format(Get(parameter)),
            out var sync, () => edit.Begin(parameter), () => edit.End(parameter),
            () => Commit(parameter, edit.Default(parameter)), bipolar: bipolar, labelWidth: labelWidth, valueWidth: valueWidth, textAt: format);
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

    private Control Options(int parameter, string[] labels)
    {
        var segments = Segments(labels, () => Select(parameter, labels.Length),
            i => Commit(parameter, i / (labels.Length - 1.0)), out var sync, fill: true, padX: 3);
        _sync.Add(sync);
        edit.Learn(segments, parameter, edit.Name(parameter));
        return segments;
    }

    private static string Percent(double v) => NotaNum.F($"{v * 100:0} %");
    private static string Gain(double v) => NotaNum.F($"{(v - 0.5) * 48:+0.0;−0.0;0.0} dB");
    private static string Db(float l, float r) => NotaNum.F($"{20 * Math.Log10(Math.Max(0.00001f, Math.Max(l, r))):0}");
    private static string Time(double v, double lo, double hi) => NotaNum.F($"{lo * Math.Pow(hi / lo, v):0.0} ms");
    private static string Semitones(double v) => NotaNum.F($"{(v - 0.5) * 48:+0.0;−0.0;0.0} st");
}
