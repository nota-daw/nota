// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.App.Controllers;
using Nota.Application.Controllers;
using Nota.Application.Localization;

namespace Nota.App.OnScreenController;

/// <summary>The eight knobs of the shown page (specs/151 R7), 4 × 2 or in a row, under its pages. The
/// device's stepper joins them when the display is not beside.</summary>
internal sealed class KnobSection : Border
{
    private const double RowBelow = 150, RowFrom = 520, HeaderAndInsets = 40, InlineBelow = 60;

    private readonly ControllerSession _session;
    private readonly Stepper _device;
    private readonly PageBar _pages;
    private readonly Grid _header;
    private readonly UniformGrid _grid = new();
    private readonly PageKnob[] _knobs = new PageKnob[DevicePage.Knobs];

    public KnobSection(ControllerSession session)
    {
        _session = session;
        _device = FocusSteppers.Device(session);
        _pages = new(session);
        _header = new Grid { Height = 24, ColumnSpacing = 6, Children = { _device, _pages } };
        DockPanel.SetDock(_header, Dock.Top);
        Child = new DockPanel { VerticalSpacing = 5, Children = { _header, _grid } };
        Build(inline: false);
    }

    internal PageKnob Knob(int index) => _knobs[index];

    private void Build(bool inline)
    {
        _grid.Children.Clear();
        for (int i = 0; i < _knobs.Length; i++) _grid.Children.Add(_knobs[i] = new PageKnob(_session, i, inline));
    }

    public void Fit(double width, double height, bool withDisplay)
    {
        _device.IsVisible = !withDisplay;
        _header.ColumnDefinitions = withDisplay ? new("0,*") : new("*,*");
        _header.ColumnSpacing = withDisplay ? 0 : 6;
        Grid.SetColumn(_pages, 1);
        bool row = height < RowBelow && width >= RowFrom;
        _grid.Columns = row ? 8 : 4;
        _grid.Rows = row ? 1 : 2;
        double cell = (height - HeaderAndInsets) / _grid.Rows;
        bool inline = cell < InlineBelow;
        if (inline != _knobs[0].Inline) Build(inline);
        foreach (var knob in _knobs) knob.Fit((width - 12) / _grid.Columns, cell);
        Sync(all: true);
    }

    /// <param name="all">Read the values' texts again even where the value stayed.</param>
    public void Sync(bool all)
    {
        FocusSteppers.ShowDevice(_device, _session);
        if (all) _pages.Sync();
        foreach (var knob in _knobs) knob.Sync(all);
    }
}

/// <summary>One knob of the page: its value and name always in view. A place the page leaves empty
/// shows a knob that does not turn.</summary>
internal sealed class PageKnob : StackPanel
{
    private readonly ControllerSession _session;
    private readonly int _index;
    private readonly Knob _knob, _empty;
    private readonly TextBlock _value, _name;
    private ControlParam? _param;
    private ControllerDevices.KnobGesture? _gesture;
    private bool _held;

    public PageKnob(ControllerSession session, int index, bool inline)
    {
        (_session, _index, Inline) = (session, index, inline);
        Orientation = inline ? Orientation.Horizontal : Orientation.Vertical;
        Spacing = inline ? 5 : 1;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        var side = inline ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        _value = new TextBlock { FontSize = NotaType.Value, HorizontalAlignment = side, TextTrimming = TextTrimming.CharacterEllipsis };
        _name = new TextBlock { FontSize = NotaType.Eyebrow, Foreground = NotaPalette.TextTertiary, HorizontalAlignment = side, TextTrimming = TextTrimming.CharacterEllipsis };
        _knob = new Knob { Accent = true, Inline = inline, HorizontalAlignment = HorizontalAlignment.Center };
        _empty = new Knob(0) { Inline = inline, IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Center };
        Children.AddRange([_knob, _empty, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _value, _name } }]);

        _knob.GestureBegin += Begin;
        _knob.ValueChanged += Turn;
        _knob.GestureEnd += End;
        var field = _knob.ProbingField("", () => _value.Text ?? "") with { NameNow = () => _param?.Name ?? "" };
        ValueEntry.Attach(_knob, field, _value);
        ValueKeys.Attach(_knob, field);
        DetachedFromVisualTree += (_, _) => End();   // a knob taken away in the hand says nothing itself
    }

    public bool Inline { get; }
    internal Knob Dial => _knob;
    internal string ValueText => _value.Text ?? "";
    internal string NameText => _name.Text ?? "";

    public void Fit(double width, double height)
    {
        if (!Inline) _knob.Width = _knob.Height = _empty.Width = _empty.Height = height >= 84 ? NotaSize.KnobMain : height >= 66 ? NotaSize.KnobRegular : NotaSize.KnobSecondary;
        _value.MaxWidth = _name.MaxWidth = Math.Max(20, Inline ? width - NotaSize.KnobInline - Spacing - 2 : width - 4);
    }

    public void Sync(bool all)
    {
        if (_held) { if (_gesture is { } g) ShowText(g.Param); return; }
        var device = _session.Device;
        var page = device is null ? null : device.Pages[Math.Clamp(_session.Focus.Page, 0, device.Pages.Count - 1)];
        var param = page is not null && _index < page.Knobs.Count ? page.Knobs[_index] : null;
        if (param != _param || all && param is null) Take(param);
        if (param is null) return;
        double value = _session.Devices.Read(param);
        if (!all && Math.Abs(value - _knob.Value) < 1e-4) return;
        _knob.Value = value;
        ShowText(param);
    }

    private void Take(ControlParam? param)
    {
        _param = param;
        _knob.IsVisible = _value.IsVisible = param is not null;
        _empty.IsVisible = param is null;
        _name.Foreground = param is null ? NotaPalette.TextDisabled : NotaPalette.TextTertiary;
        _name.Text = param is null ? Loc.T("controller.empty_knob") : param.Name;
        ToolTip.SetTip(_name, param?.Name);
        if (param is null) return;
        _knob.Default = _session.Devices.Default(param);
        _knob.Value = _session.Devices.Read(param);
        AutomationProperties.SetName(_knob, param.Name);
        if (Target(param) is { } target) MidiLearn.Bind(_knob, target, param.Name);
        else MidiLearn.SetBinding(_knob, null);
        ShowText(param);
    }

    // A pad's pan, tune and decay cannot be mapped, as on its card.
    private static MidiTarget? Target(ControlParam p) => p.Kind switch
    {
        ControlParamKind.DeviceParam => MidiTarget.DeviceParam(p.TrackId, p.DeviceIndex, p.ParamIndex),
        ControlParamKind.MidiParam => MidiTarget.MidiDeviceParam(p.TrackId, p.DeviceIndex, p.ParamIndex),
        ControlParamKind.TrackVolume => MidiTarget.TrackVolume(p.TrackId),
        ControlParamKind.TrackPan => MidiTarget.TrackPan(p.TrackId),
        ControlParamKind.TrackSend => MidiTarget.TrackSend(p.TrackId, p.ParamIndex),
        ControlParamKind.PadVolume => MidiTarget.RackChainGain(p.TrackId, -1, p.DeviceIndex),
        ControlParamKind.PadInstrument => MidiTarget.RackChainInstrumentParam(p.TrackId, -1, p.DeviceIndex, p.ParamIndex),
        ControlParamKind.PadPan or ControlParamKind.PadTune or ControlParamKind.PadDecay => null,
        _ => MidiTarget.PluginParam(p.TrackId, p.DeviceIndex, p.ParamIndex),
    };

    private void ShowText(ControlParam param) => _value.Text = _session.Devices.Text(param, _held ? _knob.Value : _session.Devices.Read(param));

    private void Begin()
    {
        End();
        _held = true;
        if (_param is { } param && _session.Device is { } device) _gesture = _session.Devices.Grab(device, _session.Focus.Page, _index, param);
    }

    private void Turn(double value)
    {
        if (!_held) { if (_param is { } p) _value.Text = _session.Devices.Probe(p, value); return; }
        if (_gesture is not { } gesture) return;
        if (gesture.Turn(value)) ShowText(gesture.Param);
        else Finish();
    }

    private void End()
    {
        _held = false;
        Finish();
    }

    private void Finish()
    {
        _gesture?.End();
        _gesture = null;
    }
}
