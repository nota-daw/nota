// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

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
using MeterMarker = Nota.Engine.MeterMarker;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class ArrangementView
{
    private const double MeterTrackHeight = 30;
    private readonly Canvas _meterLane = new() { ClipToBounds = true, Background = Brushes.Transparent };
    private MeterTrackGrid _meterTrackGrid = null!;
    private readonly Border _meterRow;
    private MeterMarker[] _meterMarkers = [];
    private MeterGrid? _meterGrid;
    internal MeterGrid? ProjectMeterGrid => _meterGrid;
    internal event Action? MeterGridChanged;
    private bool _showMeterTrack;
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
        _meterLane.PointerWheelChanged += (_, e) => HandleLaneWheel(e, e.GetPosition(_meterLane).X, strip: true);
        _meterLane.ContextRequested += (_, e) =>
        {
            if (!e.TryGetPosition(_meterLane, out var pointer)) return;
            EditMeterAtBeat(_meterLane, XToBeat(pointer.X), showAtPointer: true);
            e.Handled = true;
        };
        var row = new Border
        {
            Height = MeterTrackHeight, BorderThickness = new Thickness(0, 0, 0, 1), Child = grid,
            IsVisible = _showMeterTrack,
        };
        _meterLane.IsVisible = _showMeterTrack;
        row.BindResource(Border.BorderBrushProperty, "Brush.Hairline");
        return row;
    }

    // Header: a plain label like "Sections", and an explicit "+ Add" pinned to the right edge.
    // Showing / hiding the whole track lives in View ▸ Toggle time signature track.
    private Control BuildMeterHeader()
    {
        var label = new TextBlock
        {
            Text = Loc.T("arrangement.meter.track"), Classes = { "SectionLabel" },
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(NameGap, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var add = new Button
        {
            Content = Loc.T("arrangement.meter.add_button"), Classes = { "chip", "flat" },
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, HeaderRightPad, 0),
        };
        ToolTip.SetTip(add, Loc.T("arrangement.meter.add"));
        Avalonia.Automation.AutomationProperties.SetName(add, Loc.T("arrangement.meter.add"));
        add.Click += (_, _) => EditMeterAtBeat(add, PlayheadBeats);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(add, 1);
        header.Children.Add(label);
        header.Children.Add(add);
        return header;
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
        var markers = _engine?.Transport.GetMeterMarkers() ?? [];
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
        if (!_showMeterTrack) CancelMeterDrag();
        _meterRow.IsVisible = _showMeterTrack;
        _meterLane.IsVisible = _showMeterTrack;
        PositionMeterMarkers();
    }

    // The time signature popover (DESIGN.md § Fields, § Menus, popovers, dialogs): a title, the
    // bar and the meter typed as "3 / 4" the way the transport shows it, then Delete on the
    // left and the primary Apply on the right. Enter applies; Escape closes.
    private void EditMeter(Control anchor, MeterMarker marker, int? oldBar, bool showAtPointer = false)
    {
        if (_engine is null) return;
        var bar = MeterField(Loc.T("arrangement.meter.bar"), marker.Bar + 1, int.MaxValue);
        bar.IsEnabled = oldBar != 0;
        bar.Width = double.NaN;
        bar.HorizontalAlignment = HorizontalAlignment.Stretch;
        var numerator = MeterField(Loc.T("arrangement.meter.numerator"), marker.Numerator, 32);
        var denominator = MeterField(Loc.T("arrangement.meter.denominator"), marker.Denominator, 32);
        SnapToPowerOfTwo(denominator);
        var apply = new Button { Content = Loc.T("arrangement.meter.apply"), Classes = { "primary" } };
        var delete = new Button
        {
            Content = Loc.T("common.delete"), Classes = { "ghost" }, IsVisible = oldBar > 0,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var validation = new TextBlock
        {
            Text = Loc.T("arrangement.meter.bar_in_use"), Classes = { "Caption", "alert" },
            IsVisible = false, TextWrapping = TextWrapping.Wrap,
        };

        var slash = new TextBlock { Text = "/", Classes = { "CellLabel" }, VerticalAlignment = VerticalAlignment.Center };
        var meter = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = NotaSpace.Tile, Children = { numerator, slash, denominator },
        };
        var fields = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 12, RowSpacing = NotaSpace.Tile,
        };
        AddMeterRow(fields, 0, Loc.T("arrangement.meter.bar"), bar);
        AddMeterRow(fields, 1, Loc.T("arrangement.meter.meter"), meter);

        Grid.SetColumn(apply, 1);
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { delete, apply } };
        var form = new StackPanel
        {
            Spacing = 10, Width = 184,
            Children =
            {
                new TextBlock { Text = Loc.T("arrangement.meter.track"), Classes = { "Title" } },
                fields, validation, footer,
            },
        };
        var flyout = new Flyout { Content = form, ShowMode = FlyoutShowMode.Transient };
        flyout.FlyoutPresenterClasses.Add("form");

        void Apply()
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
        }
        apply.Click += (_, _) => Apply();
        bar.ValueChanged += (_, _) => validation.IsVisible = false;
        form.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Apply();
        }, RoutingStrategies.Tunnel);
        delete.Click += (_, _) =>
        {
            if (CommitMeters(_meterMarkers.Where(m => m.Bar != oldBar).ToArray())) flyout.Hide();
        };
        flyout.ShowAt(anchor, showAtPointer: showAtPointer);
    }

    private static void AddMeterRow(Grid grid, int row, string label, Control field)
    {
        var caption = new TextBlock { Text = label, Classes = { "CellLabel" }, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(caption, row);
        Grid.SetRow(field, row);
        Grid.SetColumn(field, 1);
        grid.Children.Add(caption);
        grid.Children.Add(field);
    }

    // A denominator steps through powers of two (Up from 4 lands on 8, a typed 6 on 8), as
    // the transport's denominator does.
    private static void SnapToPowerOfTwo(NumericUpDown field)
    {
        bool snapping = false;
        field.ValueChanged += (_, e) =>
        {
            if (snapping || e.NewValue is not decimal v || v < 1) return;
            int value = (int)v;
            if ((value & (value - 1)) == 0) return;
            int below = 1;
            while (below * 2 <= value) below *= 2;
            int snapped = e.OldValue is decimal old && v < old ? below : Math.Min(32, below * 2);
            snapping = true;
            field.Value = snapped;
            snapping = false;
        };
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
            Minimum = 1, Maximum = Math.Max(value, maximum), Value = value, Increment = 1, FormatString = "0",
            Width = 52, ShowButtonSpinner = false, HorizontalAlignment = HorizontalAlignment.Left,
            Classes = { "field" },
        };
        ToolTip.SetTip(field, label);
        Avalonia.Automation.AutomationProperties.SetName(field, label);
        return field;
    }

    private bool CommitMeters(MeterMarker[] markers)
    {
        if (markers.SequenceEqual(_meterMarkers)) return true;
        if (_engine?.Transport.TrySetMeterMarkers(markers) != true) return false;
        ReloadMeters();
        Redraw();
        return true;
    }
}
