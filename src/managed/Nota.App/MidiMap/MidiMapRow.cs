// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// One mapping in the MIDI Map tab (specs/154): source, target and delete on the first line, the
// output range and Invert under them. An on/off target has only the first line. The row places
// its parts itself, because their order changes with the browser's width:
//   wide    source > target · device            x
//           20 % [=====bar=====] 85 %  [] Invert
//   narrow  source                              x
//           target · device
//           [================bar===============]
//           20 % - 85 %                 [] Invert
//   tight   source
//           target                              x
//           device
//           [bar]
//           20 % - 85 %, and Invert under it when it does not fit beside

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App;

internal enum MidiMapLayout { Wide, Narrow, Tight }

internal sealed class MidiMapRow : Panel
{
    private const double LineH = 22, ChipW = 106, ChipH = 20, NumberW = 36, IconW = 12, CaretW = 10, CloseD = 20, MinBar = 36;

    private readonly MidiMapping _mapping;
    private readonly Border _chip;
    private readonly Glyph _icon, _caret;
    private readonly Button _close;
    private readonly TextBlock _source = Line(NotaType.Value, NotaPalette.TextSecondary);
    private readonly TextBlock _channel = Line(NotaType.Caption, NotaPalette.TextTertiary);
    private readonly TextBlock _target = Line(NotaType.TrackName, NotaPalette.TextPrimary, FontWeight.SemiBold);
    private readonly TextBlock _device = Line(NotaType.Caption, NotaPalette.TextTertiary);
    private readonly RangeSliderTrack? _bar;
    private readonly PercentValue? _min, _max;
    private readonly TextBlock? _dash;
    private readonly ToggleSwitch? _switch;
    private readonly Border? _invert;
    private MidiMapLayout _layout;
    private int _setting = -1;
    private readonly Dictionary<Control, Size> _natural = [];

    /// <summary>A value was let go; a refresh that waited for it can run.</summary>
    public event Action? Released;

    public MidiMapRow(MidiMapping mapping, Action<MidiMapping> remove)
    {
        _mapping = mapping;
        Background = Brushes.Transparent;

        _icon = new Glyph(GlyphKind.CardKnob, IconW) { VerticalAlignment = VerticalAlignment.Center };
        _icon.BindResource(Glyph.ForegroundProperty, "Brush.TextSecondary");
        var words = new DockPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        DockPanel.SetDock(_icon, Dock.Left);
        DockPanel.SetDock(_channel, Dock.Right);
        _icon.Margin = new Thickness(0, 0, 6, 0);
        words.Children.Add(_icon);
        words.Children.Add(_channel);
        words.Children.Add(_source);
        _chip = new Border { CornerRadius = NotaRadius.Field, Child = words };

        _caret = new Glyph(GlyphKind.CaretRight, CaretW);
        _caret.BindResource(Glyph.ForegroundProperty, "Brush.TextTertiary");

        _close = new Button
        {
            Classes = { "ghost" }, Width = CloseD, Height = CloseD, MinWidth = 0, MinHeight = 0, Padding = default, CornerRadius = NotaRadius.Group,
            Foreground = NotaPalette.TextTertiary, Content = new Glyph(GlyphKind.Close, 12),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(_close, Loc.T("midi_map.delete"));
        AutomationProperties.SetName(_close, Loc.T("midi_map.delete"));
        _close.Click += (_, _) => remove(_mapping);
        Children.AddRange([_chip, _caret, _target, _device, _close]);

        if (!mapping.Target.IsButton)
        {
            var lo = Field(0, Loc.T("midi_map.minimum"), () => _mapping.RangeMin, v => _mapping.RangeMin = v);
            var hi = Field(1, Loc.T("midi_map.maximum"), () => _mapping.RangeMax, v => _mapping.RangeMax = v);
            _min = new PercentValue(lo, Loc.T("midi_map.minimum_tip"));
            _max = new PercentValue(hi, Loc.T("midi_map.maximum_tip"));
            _dash = Line(NotaType.Value, NotaPalette.TextTertiary);
            _dash.Text = "–";
            _bar = new RangeSliderTrack { Shell = true, MinWidth = 0 };
            ToolTip.SetTip(_bar, Loc.T("midi_map.range_tip"));
            _bar.GestureBegin += Begin;
            _bar.GestureEnd += _ => End();
            _bar.Changed += (end, v) => (end == 0 ? lo : hi).Set(v);
            ValueEntry.AttachHandles(_bar, [lo], [hi]);

            _switch = new ToggleSwitch(mapping.Invert, shell: true) { VerticalAlignment = VerticalAlignment.Center };
            _switch.TakeKeyboard();
            AutomationProperties.SetName(_switch, Loc.T("midi_map.invert"));
            _switch.Changed += on => { _mapping.Invert = on; ShowRange(); };
            var word = Line(NotaType.Body, NotaPalette.TextSecondary);
            word.Text = Loc.T("midi_map.invert");
            _invert = new Border
            {
                Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { _switch, word } },
            };
            ToolTip.SetTip(_invert, Loc.T("midi_map.invert_tip"));
            _invert.PointerPressed += (_, e) =>
            {
                if (e.Handled || !e.GetCurrentPoint(_invert).Properties.IsLeftButtonPressed) return;
                _switch.Toggle();
                e.Handled = true;
            };
            Children.AddRange([_min, _bar, _max, _dash, _invert]);
        }
        SetLayout(MidiMapLayout.Wide, force: true);
        ShowRange();
    }

    private static TextBlock Line(double size, IBrush ink, FontWeight weight = FontWeight.Normal) => new()
    {
        FontSize = size, Foreground = ink, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A value of this row is being dragged.</summary>
    public bool Setting => _setting >= 0;

    public MidiMapRowText? Shown { get; private set; }

    public void Show(MidiMapRowText text)
    {
        ShowRange();
        if (text == Shown) return;
        Shown = text;
        _icon.Kind = text.Icon;
        _source.Text = text.Source;
        _channel.Text = text.Channel;
        _channel.Margin = new Thickness(text.Channel.Length > 0 ? 4 : 0, 0, 0, 0);
        ToolTip.SetTip(_chip, text.SourceTip);
        _target.Text = text.Target;
        _device.Text = text.Device;
        string tip = text.Device.Length > 0 ? $"{text.Target} · {text.Device}" : text.Target;
        ToolTip.SetTip(_target, tip);
        ToolTip.SetTip(_device, tip);
        InvalidateMeasure();
    }

    public void SetLayout(MidiMapLayout layout, bool force = false)
    {
        if (_layout == layout && !force) return;
        _layout = layout;
        bool wide = layout == MidiMapLayout.Wide, tight = layout == MidiMapLayout.Tight;
        _caret.IsVisible = wide;
        if (_dash is not null) _dash.IsVisible = !wide;
        _chip.Background = tight ? Brushes.Transparent : NotaPalette.Well;
        _chip.Padding = tight ? default : new Thickness(7, 0);
        InvalidateMeasure();
    }

    protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); Background = NotaPalette.Well; }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); Background = Brushes.Transparent; }

    // ---- the range ------------------------------------------------------------------------

    private ValueField Field(int end, string name, Func<double> get, Action<double> set)
        => new(name, get, PercentValue.Text, v => { set(v); ShowRange(); }, () => Begin(end), End, end);

    private void Begin(int end) { _setting = end; ShowRange(); }

    private void End()
    {
        if (_setting < 0) return;
        _setting = -1;
        ShowRange();
        Released?.Invoke();
    }

    private void ShowRange()
    {
        if (_bar is null) return;
        _bar.Lo = _mapping.RangeMin;
        _bar.Hi = _mapping.RangeMax;
        _bar.Reversed = _mapping.Invert;
        _switch!.IsOn = _mapping.Invert;
        _min!.Show();
        _max!.Show();
        _min.Live = _setting == 0;
        _max.Live = _setting == 1;
    }

    // ---- layout ---------------------------------------------------------------------------

    protected override Size MeasureOverride(Size available)
    {
        double w = double.IsInfinity(available.Width) ? 0 : available.Width;
        _natural.Clear();
        foreach (var c in Children)
        {
            c.Measure(Size.Infinity);
            _natural[c] = c.DesiredSize;
        }
        return new Size(w, Place(w, arrange: false));
    }

    protected override Size ArrangeOverride(Size final)
    {
        Place(final.Width, arrange: true);
        return final;
    }

    // What a part would take unconstrained: placing it in less room changes its DesiredSize.
    private Size Natural(Control c) => _natural.GetValueOrDefault(c);

    // The larger Text sizes widen the columns that hold text.
    private double Scaled(double width) => width * Math.Max(1, _source.FontSize / NotaType.Value);

    // Walks the lines top to bottom; returns the height. Measuring and arranging share it so
    // they cannot disagree.
    private double Place(double w, bool arrange)
    {
        double left = _layout == MidiMapLayout.Tight ? 8 : 12, right = Math.Max(left, w - 6);
        double y = _layout switch
        {
            MidiMapLayout.Wide => PlaceNamesWide(left, right, arrange),
            MidiMapLayout.Narrow => PlaceNamesNarrow(left, right, arrange),
            _ => PlaceNamesTight(left, right, arrange),
        };
        if (_bar is null || _min is null || _max is null || _dash is null || _invert is null) return y + 6;
        var range = new RangeParts(_bar, _min, _max, _dash, _invert);
        return 6 + (_layout == MidiMapLayout.Wide
            ? PlaceRangeWide(range, left, right - 4, y, arrange)
            : PlaceRangeStacked(range, left, right - 4, y + 3, arrange));
    }

    private readonly record struct RangeParts(Control Bar, Control Min, Control Max, Control Dash, Control Invert);

    // One part, centred on its line.
    private static void Put(Control c, double x, double y, double width, double lineH, bool arrange, double? height = null)
    {
        width = Math.Max(0, width);
        c.Measure(new Size(width, double.PositiveInfinity));
        double h = height ?? c.DesiredSize.Height;
        if (arrange) c.Arrange(new Rect(x, y + (lineH - h) / 2, width, h));
    }

    // Source, caret, target and delete on one line.
    private double PlaceNamesWide(double left, double right, bool arrange)
    {
        const double y = 5;
        double closeX = right - CloseD, x = left, chip = Scaled(ChipW), chipH = Natural(_source).Height + 4;
        double h = Math.Max(LineH, Math.Max(Natural(_target).Height, chipH));
        Put(_chip, x, y, chip, h, arrange, Math.Max(ChipH, chipH));
        x += chip + 7;
        Put(_caret, x, y, CaretW, h, arrange);
        x += CaretW + 7;
        PutTarget(x, y, closeX - 7 - x, h, arrange);
        Put(_close, closeX, y, CloseD, h, arrange);
        return y + h;
    }

    // The source with delete, then the target.
    private double PlaceNamesNarrow(double left, double right, bool arrange)
    {
        double y = 6, closeX = right - CloseD, source = Natural(_source).Height, h = Math.Max(LineH, source);
        Put(_chip, left, y, Math.Min(closeX - 4 - left, Natural(_chip).Width), h, arrange, Math.Max(ChipH, source + 4));
        Put(_close, closeX, y, CloseD, h, arrange);
        y += h + 2;
        double line = Math.Max(16, Natural(_target).Height);
        PutTarget(left, y, right - 4 - left, line, arrange);
        return y + line;
    }

    // The source, the target with delete, then the device on a line of its own.
    private double PlaceNamesTight(double left, double right, bool arrange)
    {
        double y = 6, closeX = right - CloseD, h = Math.Max(16, Natural(_source).Height);
        Put(_chip, left, y, right - left, h, arrange, h);
        y += h + 2;
        double line = Math.Max(CloseD, Natural(_target).Height);
        Put(_target, left, y, closeX - 4 - left, line, arrange);
        Put(_close, closeX, y, CloseD, line, arrange);
        y += line;
        double device = HasDevice ? Natural(_device).Height : 0;
        Put(_device, left, y, HasDevice ? right - left : 0, device, arrange, device);
        return y + device;
    }

    private bool HasDevice => _device.Text is { Length: > 0 };

    private double PlaceRangeWide(RangeParts p, double left, double end, double y, bool arrange)
    {
        double h = Math.Max(LineH, Natural(p.Min).Height), invert = Natural(p.Invert).Width, number = Scaled(NumberW);
        double minW = Natural(p.Min).Width, barX = left + number + 6, barEnd = end - invert - 10 - number - 6;
        Put(p.Min, left + Math.Max(0, number - minW), y, minW, h, arrange);
        Put(p.Bar, barX, y, Math.Max(MinBar, barEnd - barX), h, arrange);
        Put(p.Max, barEnd + 6, y, Natural(p.Max).Width, h, arrange);
        Put(p.Invert, end - invert, y, invert, h, arrange);
        return y + h;
    }

    // The bar over its numbers; Invert drops to its own line when it does not fit beside them.
    private double PlaceRangeStacked(RangeParts p, double left, double end, double y, bool arrange)
    {
        double h = Math.Max(LineH, Natural(p.Min).Height), invert = Natural(p.Invert).Width, at = left;
        Put(p.Bar, left, y, end - left, SliderTrack.Height0, arrange);
        y += SliderTrack.Height0 + 3;
        foreach (var part in new[] { p.Min, p.Dash, p.Max })
        {
            double width = Natural(part).Width;
            Put(part, at, y, width, h, arrange);
            at += width + 4;
        }
        bool fits = at + 2 <= end - invert;
        if (!fits) y += h;
        Put(p.Invert, fits ? end - invert : left, y, invert, h, arrange);
        return y + h;
    }

    // Name and device on one line; the device gives way first, down to a few letters.
    private void PutTarget(double x, double y, double room, double lineH, bool arrange)
    {
        const double gap = 6, few = 28;
        double name = Natural(_target).Width, device = HasDevice ? Natural(_device).Width : 0;
        if (device > 0)
        {
            double over = name + gap + device - room;
            if (over > 0) device = Math.Max(Math.Min(device, few), device - over);
            name = Math.Min(name, room - gap - device);
        }
        Put(_target, x, y, Math.Min(name, room), lineH, arrange);
        Put(_device, x + Math.Max(0, name) + gap, y, device, lineH, arrange);
    }
}
