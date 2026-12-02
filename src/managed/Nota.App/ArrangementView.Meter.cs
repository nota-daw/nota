// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class ArrangementView
{
    private const double MeterTrackHeight = 30;
    private const double MeterTrackCollapsedHeight = 24;
    private readonly Canvas _meterLane = new() { ClipToBounds = true, Background = Brushes.Transparent };
    private MeterTrackGrid _meterTrackGrid = null!;
    private readonly Border _meterRow;
    private MeterMarker[] _meterMarkers = [];
    private MeterGrid? _meterGrid;
    internal MeterGrid? ProjectMeterGrid => _meterGrid;
    internal event Action? MeterGridChanged;
    private bool _showMeterTrack = true;
    private bool _meterTrackCollapsed;
    private Action? _cancelMeterDrag;

    private bool CancelMeterDrag()
    {
        if (_cancelMeterDrag is not { } cancel) return false;
        cancel();
        return true;
    }

    public bool ShowMeterTrack
    {
        get => _showMeterTrack;
        set
        {
            if (_showMeterTrack == value) return;
            _showMeterTrack = value;
            LayoutMeterRow();
        }
    }

    private Border BuildMeterRow()
    {
        var header = HeaderPanel(BuildMeterHeader());
        _meterTrackGrid = new MeterTrackGrid(this) { IsHitTestVisible = false, ClipToBounds = true };
        var grid = new Grid { Children = { header, _meterTrackGrid, _meterLane } };
        AddSideRow(grid, header, _meterTrackGrid, _meterLane);
        _meterLane.PointerPressed += (_, e) =>
        {
            if (!ReferenceEquals(e.Source, _meterLane) || e.ClickCount != 2 ||
                !e.GetCurrentPoint(_meterLane).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            EditMeterAtBeat(_meterLane, XToBeat(e.GetPosition(_meterLane).X), showAtPointer: true);
        };
        _meterLane.ContextRequested += (_, e) =>
        {
            if (!e.TryGetPosition(_meterLane, out var pointer)) return;
            EditMeterAtBeat(_meterLane, XToBeat(pointer.X), showAtPointer: true);
            e.Handled = true;
        };
        var row = new Border
        {
            Height = MeterTrackHeight, BorderThickness = new Thickness(0, 0, 0, 1), Child = grid,
        };
        row.BindResource(Border.BorderBrushProperty, "Brush.Hairline");
        return row;
    }

    private Control BuildMeterHeader()
    {
        var collapse = new ToggleButton
        {
            Content = Loc.T("arrangement.meter.track"), IsChecked = true, Classes = { "chip", "flat" },
        };
        var add = new Button { Content = "+", Classes = { "chip", "flat" } };
        ToolTip.SetTip(add, Loc.T("arrangement.meter.add"));
        Avalonia.Automation.AutomationProperties.SetName(add, Loc.T("arrangement.meter.add"));
        collapse.Click += (_, _) =>
        {
            _meterTrackCollapsed = collapse.IsChecked != true;
            add.IsVisible = !_meterTrackCollapsed;
            LayoutMeterRow();
        };
        add.Click += (_, _) => EditMeterAtBeat(add, PlayheadBeats);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = NotaSpace.Tile,
            VerticalAlignment = VerticalAlignment.Center, Children = { collapse, add },
        };
    }

    private MeterMarker InitialMeter() => new(0, Math.Max(1, _beatsPerBar), Math.Max(1, TimeSignatureDenominator));

    internal MeterMarker MeterAtPlayhead() => _meterGrid?.AtBeat(PlayheadBeats).Marker ?? InitialMeter();

    internal bool SetClickPattern(int regionBar, int count, ulong accents)
    {
        var markers = _meterMarkers.Length == 0 ? new[] { InitialMeter() } : _meterMarkers;
        if (!markers.Any(marker => marker.Bar == regionBar)) return false;
        if (_meterMarkers.Length == 0 && count == 0) return true;
        return CommitMeters(markers.Select(marker => marker.Bar == regionBar
            ? marker with { ClickCount = count, ClickAccents = accents } : marker).ToArray());
    }

    internal bool SetGridAccents(int regionBar, int count, uint accents)
    {
        var markers = _meterMarkers.Length == 0 ? new[] { InitialMeter() } : _meterMarkers;
        if (!markers.Any(marker => marker.Bar == regionBar)) return false;
        if (_meterMarkers.Length == 0 && count == 0) return true;
        return CommitMeters(markers.Select(marker => marker.Bar == regionBar
            ? marker with { GridCount = count, GridAccents = accents } : marker).ToArray());
    }

    private void EditMeterAtBeat(Control anchor, double beat, bool showAtPointer = false)
    {
        var grid = _meterGrid ?? new MeterGrid([InitialMeter()]);
        int bar = grid.BarAtBeat(beat, nearest: true);
        var marker = grid.AtBeat(grid.BeatAtBar(bar)).Marker with { Bar = bar };
        EditMeter(anchor, marker, _meterMarkers.Any(m => m.Bar == bar) ? bar : null, showAtPointer);
    }

    private void ReloadMeters()
    {
        var markers = _engine?.GetMeterMarkers() ?? [];
        if (markers.SequenceEqual(_meterMarkers)) return;
        CancelMeterDrag();
        _meterMarkers = markers;
        _meterGrid = markers.Length == 0 ? null : new MeterGrid(markers);
        _meterLane.Children.Clear();
        foreach (var marker in markers)
        {
            var button = new Button
            {
                Content = string.Create(NotaNum.Culture, $"{marker.Numerator}/{marker.Denominator}"),
                Classes = { "chip", "flat" }, MinWidth = 0,
            };
            ToolTip.SetTip(button, Loc.F("arrangement.meter.edit_at", marker.Bar + 1));
            WireMeterMarker(button, marker);
            _meterLane.Children.Add(button);
        }
        PositionMeterMarkers();
        MeterGridChanged?.Invoke();
    }

    private void WireMeterMarker(Button button, MeterMarker marker)
    {
        double? pressedX = null;
        bool dragging = false, skipClick = false;
        int targetBar = marker.Bar;
        button.Click += (_, _) =>
        {
            if (!skipClick) EditMeter(button, marker, marker.Bar);
        };
        button.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(button).Properties.IsLeftButtonPressed) return;
            CancelMeterDrag();
            skipClick = false;
            if (marker.Bar <= 0) return;
            pressedX = e.GetPosition(_meterLane).X;
            _cancelMeterDrag = () =>
            {
                pressedX = null;
                skipClick = dragging;
                dragging = false;
                targetBar = marker.Bar;
                _cancelMeterDrag = null;
                PositionMeterMarkers();
            };
        }, RoutingStrategies.Tunnel);
        button.AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (pressedX is not double start || _meterGrid is not { } grid) return;
            double delta = e.GetPosition(_meterLane).X - start;
            if (!dragging && Math.Abs(delta) < 4) return;
            dragging = true;
            int candidate = grid.BarAtBeat(XToBeat(BeatToX(grid.BeatAtBar(marker.Bar)) + delta), nearest: true);
            if (candidate != marker.Bar && _meterMarkers.Any(m => m.Bar == candidate)) return;
            targetBar = candidate;
            Canvas.SetLeft(button, BeatToX(grid.BeatAtBar(targetBar)));
        }, RoutingStrategies.Tunnel);
        button.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            if (pressedX is null) return;
            pressedX = null;
            _cancelMeterDrag = null;
            if (!dragging) return;
            dragging = false;
            skipClick = true;
            int destination = targetBar;
            targetBar = marker.Bar;
            Dispatcher.UIThread.Post(() =>
            {
                skipClick = false;
                if (destination == marker.Bar || !_meterMarkers.Contains(marker) ||
                    _meterMarkers.Any(m => m.Bar == destination))
                {
                    PositionMeterMarkers();
                    return;
                }
                CommitMeters(_meterMarkers.Select(m => m == marker ? m with { Bar = destination } : m)
                    .OrderBy(m => m.Bar).ToArray());
            });
        }, RoutingStrategies.Tunnel);
        // macOS can lose capture before the ordinary button-up reaches the marker.
        // Escape and window deactivation cancel through CancelActiveGesture instead.
    }

    private void PositionMeterMarkers()
    {
        _meterTrackGrid?.InvalidateVisual();
        if (_meterGrid is null || !_meterLane.IsVisible) return;
        for (int i = 0; i < _meterGrid.Regions.Count; i++)
            Canvas.SetLeft(_meterLane.Children[i], BeatToX(_meterGrid.Regions[i].StartBeat));
    }

    private void LayoutMeterRow()
    {
        if (!_showMeterTrack || _meterTrackCollapsed) CancelMeterDrag();
        _meterRow.IsVisible = _showMeterTrack;
        _meterRow.Height = _meterTrackCollapsed ? MeterTrackCollapsedHeight : MeterTrackHeight;
        _meterLane.IsVisible = _showMeterTrack && !_meterTrackCollapsed;
        _meterTrackGrid.IsVisible = !_meterTrackCollapsed;
        PositionMeterMarkers();
    }

    private void EditMeter(Control anchor, MeterMarker marker, int? oldBar, bool showAtPointer = false)
    {
        if (_engine is null) return;
        var bar = MeterField(Loc.T("arrangement.meter.bar"), marker.Bar + 1, int.MaxValue);
        bar.IsEnabled = oldBar != 0;
        var numerator = MeterField(Loc.T("arrangement.meter.numerator"), marker.Numerator, 32);
        var denominator = MeterField(Loc.T("arrangement.meter.denominator"), marker.Denominator, 32);
        var apply = new Button { Content = Loc.T("arrangement.meter.apply"), Classes = { "chip", "flat" } };
        var delete = new Button { Content = Loc.T("common.delete"), Classes = { "chip", "flat" }, IsVisible = oldBar > 0 };
        var validation = new TextBlock { Text = Loc.T("arrangement.meter.bar_in_use"), IsVisible = false };
        var form = new StackPanel { Spacing = NotaSpace.Tile };
        var flyout = new Flyout { Content = form, ShowMode = FlyoutShowMode.Transient };
        form.Children.Add(new TextBlock { Text = Loc.T("arrangement.meter.bar") });
        form.Children.Add(bar);
        form.Children.Add(new TextBlock { Text = Loc.T("arrangement.meter.numerator") });
        form.Children.Add(numerator);
        form.Children.Add(new TextBlock { Text = Loc.T("arrangement.meter.denominator") });
        form.Children.Add(denominator);
        form.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = NotaSpace.Tile, Children = { apply, delete } });
        form.Children.Add(validation);
        apply.Click += (_, _) =>
        {
            if (bar.Value is not decimal b || numerator.Value is not decimal n || denominator.Value is not decimal d) return;
            var next = marker with { Bar = (int)b - 1, Numerator = (int)n, Denominator = (int)d };
            if (next.Bar != oldBar && _meterMarkers.Any(m => m.Bar == next.Bar))
            {
                validation.IsVisible = true;
                return;
            }
            var remaining = _meterMarkers.Where(m => m.Bar != oldBar);
            if (_meterMarkers.Length == 0 && next.Bar != 0) remaining = remaining.Prepend(InitialMeter());
            if (CommitMeters(remaining.Append(next).OrderBy(m => m.Bar).ToArray())) flyout.Hide();
        };
        delete.Click += (_, _) =>
        {
            if (CommitMeters(_meterMarkers.Where(m => m.Bar != oldBar).ToArray())) flyout.Hide();
        };
        flyout.ShowAt(anchor, showAtPointer: showAtPointer);
    }

    private sealed class MeterTrackGrid(ArrangementView owner) : Control
    {
        public override void Render(DrawingContext context)
        {
            using var faint = context.PushOpacity(0.45);
            owner.DrawGrid(context, Bounds.Width, Bounds.Height);
        }
    }

    private static NumericUpDown MeterField(string label, int value, int maximum)
    {
        var field = new NumericUpDown
        {
            Watermark = label, Minimum = 1, Maximum = Math.Max(value, maximum), Value = value,
            Increment = 1, FormatString = "0", Width = 128,
        };
        ToolTip.SetTip(field, label);
        Avalonia.Automation.AutomationProperties.SetName(field, label);
        return field;
    }

    private bool CommitMeters(MeterMarker[] markers)
    {
        if (markers.SequenceEqual(_meterMarkers)) return true;
        if (_engine?.SetMeterMarkers(markers) != true) return false;
        ReloadMeters();
        Redraw();
        return true;
    }
}
