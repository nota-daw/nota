// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// An LFO's shape in its own window (specs/170): drawn points or a frame of a wavetable, and the warps that
// bend it, in order. The node and the window show the same engine state, so each follows the other and undo.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal sealed class ModulatorShapeWindow : NotaWindow
{
    private const int Drawn = 5, Wavetable = 6;
    private const double RowH = 26;
    private static string[] Banks => AuroraInstrumentCard.Banks;
    private static readonly int[] Grids = [4, 8, 16, 32];

    private readonly Track _track;
    private readonly ModulatorEndpoint _lfo;
    private readonly EditHistory _history;
    private readonly Mixer _mixer;
    private readonly Action _changed;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly List<Action> _live = new();
    private int _columns = 16;
    private bool _snap = true;
    private string _shown = "", _note = "";
    private (int From, int To, StackPanel Rows, Border Line)? _dragged;

    public ModulatorShapeWindow(Track track, ModulatorEndpoint lfo, EditHistory history, Mixer mixer, string title, Action changed)
    {
        (_track, _lfo, _history, _mixer, _changed) = (track, lfo, history, mixer, changed);
        Title = title;
        (Width, Height, MinWidth, MinHeight) = (620, 420, 520, 320);
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _timer.Tick += (_, _) => Tick();
        Opened += (_, _) => _timer.Start();
        Closed += (_, _) => { _timer.Stop(); _live.Clear(); };
        Tick();
    }

    private ModulatorCollection Mods => _track.Modulation;
    private int Wave => (int)Mods.ReadFieldById(_lfo.Id, ModulatorFields.Choice);
    private bool IsCurrent => _track.IsAvailable && Mods.GetEndpoint(_lfo.Id) == _lfo && Mods.GetKindById(_lfo.Id) == ModulatorKind.Lfo;

    internal void Tick()
    {
        if (!IsCurrent) { Close(); return; }
        if (WindowState == WindowState.Minimized || _dragged is not null) return;
        var (bank, table) = Mods.ReadWavetable(_lfo.Id);
        string state = $"{Wave}|{bank}|{table.Name}|{table.Missing}|{string.Join(",", Mods.ReadShape(_lfo.Id)!.Warps.Select(w => w.Kind))}|{_note}";
        if (state != _shown) { _shown = state; Fill(); }
        foreach (var follow in _live.ToArray()) follow();
    }

    /// <summary>An edit here: the node draws itself again, and so does the window.</summary>
    private void Edited() { _changed(); Tick(); }

    private void Group(Action edit)
    {
        _history.BeginGroup();
        try { edit(); }
        finally { _history.EndGroup(); }
        Edited();
    }

    private MixGesture Gesture(int field) => new(_mixer, _history, MixGestureTarget.ModulatorParameter(_track.Id, _lfo.Id, field));
    // As the node's own waveform control: a move by hand takes the lane over.
    internal void SetWave(int wave)
    {
        _track.Automation.BeginWrite(AutomationTarget.ModulatorParameter, _lfo.Id, ModulatorFields.Choice, "");
        Mods.SetFieldById(_lfo.Id, ModulatorFields.Choice, wave);
        _track.Automation.EndWrite(AutomationTarget.ModulatorParameter, _lfo.Id, ModulatorFields.Choice, "");
    }

    private void Fill()
    {
        _live.Clear();
        int wave = Wave;
        var shape = Mods.ReadShape(_lfo.Id)!;
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(Tools(wave));

        var graph = new LfoShapeGraph(Mods, _lfo.Id) { Height = 170, Columns = _columns, Snap = _snap };
        graph.Edited += points => { Mods.SetShape(_lfo.Id, Mods.ReadShape(_lfo.Id)! with { Points = points }); Edited(); };
        if (wave == Drawn) ToolTip.SetTip(graph, Loc.T("modular.curve_tip"));
        _live.Add(graph.Update);
        _graph = graph;
        body.Children.Add(graph);
        if (shape.Warps.Count > 0) body.Children.Add(Quiet(Loc.T("modular.before_warps")));

        var rows = new StackPanel();
        for (int i = 0; i < shape.Warps.Count; i++) rows.Children.Add(WarpRow(shape.Warps, i));
        var line = new Border
        {
            Height = 2, Background = NotaPalette.AccentBright, IsVisible = false, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top,
        };
        rows.Tag = line;
        var list = new StackPanel { Children = { new Panel { Children = { rows, line } } } };
        if (shape.Warps.Count < ModulatorShape.MaxWarps)
        {
            var add = ModularView.CycleNodes.AddWarpButton(kind => ModularView.CycleNodes.AddWarp(Mods, _lfo.Id, kind, Edited));
            add.Margin = new Thickness(shape.Warps.Count > 0 ? 22 : 0, 4, 0, 0);
            list.Children.Add(add);
        }
        body.Children.Add(list);
        SetBody(new ScrollViewer { Content = body, Padding = new Thickness(12), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
    }

    private LfoShapeGraph? _graph;
    internal LfoShapeGraph? Graph => _graph;

    private static TextBlock Quiet(string text) => new()
    {
        Text = text, FontSize = NotaType.RowLabel, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center,
    };

    // ---- the line of tools ------------------------------------------------------

    private Control Tools(int wave)
    {
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        // A plain waveform is neither: the graph shows it, and a press on Draw or Wavetable leaves it.
        var source = DeviceCardKit.Segments([Loc.T("modular.draw"), Loc.T("modular.wavetable")], () => Wave switch { Drawn => 0, Wavetable => 1, _ => -1 },
            i => Group(() =>
            {
                if (i == 1 && Mods.ReadWavetable(_lfo.Id) is { Bank: < 0, Info.HasTable: false }) Mods.SetWavetableBank(_lfo.Id, 0);
                SetWave(i == 0 ? Drawn : Wavetable);
            }), out _, padX: 10);
        left.Children.Add(source);
        if (wave == Wavetable) AddWavetable(left);
        else if (wave == Drawn)
        {
            left.Children.Add(Quiet(Loc.T("modular.grid")));
            left.Children.Add(ModularView.CycleNodes.PickChip("1/" + _columns, 20, chip => ModularView.CycleNodes.ShowPicks(chip, Grids.Select(g => ("1/" + g, "")),
                Array.IndexOf(Grids, _columns), i => { _columns = Grids[i]; _shown = ""; Tick(); })));
            left.Children.Add(DeviceCardKit.Switch(Loc.T("modular.snap"), () => _snap, () => { _snap = !_snap; if (_graph is { } g) g.Snap = _snap; }, out _));
        }
        var from = Shapes();
        var shapes = ModularView.CycleNodes.PickChip(Loc.T("modular.shapes"), 20, chip => ModularView.CycleNodes.ShowPicks(chip, from.Select(s => (s.Name, "")), -1, i => Group(() =>
        {
            Mods.SetShape(_lfo.Id, Mods.ReadShape(_lfo.Id)! with { Points = from[i].Points });
            if (Wave != Drawn) SetWave(Drawn);
        })));
        shapes.HorizontalAlignment = HorizontalAlignment.Right;
        return new Panel { Children = { left, shapes } };
    }

    /// <summary>The shapes a drawing can start from.</summary>
    private static (string Name, ShapePoint[] Points)[] Shapes() =>
    [
        (Loc.T("modular.sine"), [.. Enumerable.Range(0, 17).Select(i => new ShapePoint(i / 16f, (float)(0.5 + 0.5 * Math.Sin(i * Math.Tau / 16))))]),
        (Loc.T("modular.shape_triangle"), [new(0, 0), new(0.5f, 1), new(1, 0)]),
        (Loc.T("modular.shape_ramp_up"), [new(0, 0), new(1, 1)]),
        (Loc.T("modular.shape_ramp_down"), [new(0, 1), new(1, 0)]),
        (Loc.T("modular.shape_square"), [new(0, 1), new(0.5f, 1), new(0.5f, 0), new(1, 0)]),
        (Loc.T("modular.shape_stairs"), [.. Enumerable.Range(0, 4).SelectMany(i => new ShapePoint[] { new(i / 4f, i / 3f), new((i + 1) / 4f, i / 3f) })]),
        (Loc.T("modular.shape_pluck"), [.. Enumerable.Range(0, 9).Select(i => new ShapePoint(i / 8f, i == 8 ? 0 : (float)Math.Exp(-i * 0.6)))]),
    ];

    private void AddWavetable(StackPanel line)
    {
        var (bank, info) = Mods.ReadWavetable(_lfo.Id);
        string name = bank >= 0 && bank < Banks.Length ? Banks[bank] : info.Missing ? Loc.F("device.aurora.missing", info.Name) : info.HasTable ? info.Name : Loc.T("modular.wavetable");
        line.Children.Add(ModularView.CycleNodes.PickChip(name, 20, chip =>
        {
            var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
            IEnumerable<Control> banks = Banks.Select((b, i) => MenuKit.Item(b, i == bank ? GlyphKind.Check : null, () => { Mods.SetWavetableBank(_lfo.Id, i); Edited(); }));
            MenuKit.AddGroups(flyout.Items, banks, [MenuKit.Item(Loc.T("device.aurora.import"), GlyphKind.Folder, Import)]);
            flyout.ShowAt(chip);
        }));
        line.Children.Add(Quiet(Loc.T("modular.position")));
        var bar = Bar(ModulatorFields.WavePosition, bipolar: false);
        bar.Width = 170;
        line.Children.Add(bar);
        if (_note.Length > 0) line.Children.Add(Quiet(_note));
    }

    private async void Import()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("modular.import_wavetable"), AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Loc.T("common.audio")) { Patterns = [.. AuroraTableImporter.Extensions.Select(e => "*" + e)] }],
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        var result = await AuroraTableImporter.ImportAsync(path, table => IsCurrent && Mods.SetWavetable(_lfo.Id, table));
        _note = result.Message;
        if (IsCurrent) Edited();
    }

    // ---- warps ------------------------------------------------------------------

    private Grid Bar(int field, bool bipolar)
    {
        var gesture = Gesture(field);
        double Value() => Mods.ReadFieldById(_lfo.Id, field);
        string At(double n) => bipolar ? ModularView.CableTargets.SignedPercent(n * 2 - 1) : NotaNum.Pct(Math.Round(n * 100) / 100);
        SliderTrack? track = null;
        double Norm() => bipolar ? (Value() + 1) / 2 : Value();
        void Set(double n) => Mods.SetFieldById(_lfo.Id, field, (float)(bipolar ? n * 2 - 1 : n));
        var row = DeviceCardKit.SliderRow("", Norm, n => gesture.Change(n, Set), () => At(Norm()), out var sync, gesture.Begin, gesture.End,
            () => gesture.Change(bipolar ? 0.5 : 0, Set), bipolar, textAt: At, withTrack: t => track = t);
        _live.Add(() =>
        {
            sync();
            bool moved = Mods.TryReadCvTarget(new(0, -1, -1, -1, -1, -1, 3, -1, _lfo.Id, -1, -1, field), out var s);
            track!.Reach = moved ? (s!.Value.Low, s.Value.High) : null;
            track.Marker = moved ? s!.Value.Live : double.NaN;
        });
        return row;
    }

    private Control WarpRow(IReadOnlyList<ModulatorWarp> warps, int at)
    {
        var grip = new Border
        {
            Width = 14, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.SizeNorthSouth),
            Child = new Glyph(GlyphKind.Grip, 10) { Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center },
        };
        ToolTip.SetTip(grip, Loc.T("modular.warp_order_tip"));
        var kind = ModularView.CycleNodes.PickChip(ModularView.CycleNodes.WarpKindName(warps[at].Kind), 20, chip => ModularView.CycleNodes.ShowWarpKinds(chip, (int)warps[at].Kind, k => ChangeKind(at, k)), stretch: true);
        var bar = Bar(ModulatorFields.WarpAmount + at, ModularView.CycleNodes.IsBipolar(warps[at].Kind));
        var bin = ModularView.HeaderGlyph(GlyphKind.Trash, NotaPalette.TextTertiary, Loc.T("modular.remove_warp"), () => ModularView.CycleNodes.RemoveWarp(Mods, _lfo.Id, at, Edited));
        var row = new Grid { Height = RowH, ColumnDefinitions = new ColumnDefinitions("14,110,*,18"), ColumnSpacing = 8, Background = Brushes.Transparent };
        Control[] cells = [grip, kind, bar, bin];
        for (int i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); row.Children.Add(cells[i]); }

        grip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed || row.Parent is not StackPanel { Tag: Border line } rows) return;
            e.Handled = true;
            e.Pointer.Capture(grip);
            _dragged = (at, at, rows, line);
            row.Background = NotaPalette.AccentSoft;
        };
        grip.PointerMoved += (_, e) =>
        {
            if (_dragged is not { } d) return;
            int to = Math.Clamp((int)Math.Round(e.GetPosition(d.Rows).Y / RowH), 0, warps.Count);   // the gap it would go to
            _dragged = d with { To = to };
            (d.Line.IsVisible, d.Line.Margin) = (true, new Thickness(0, to * RowH - 1, 0, 0));
        };
        void Drop(bool move)
        {
            if (_dragged is not { } d) return;
            _dragged = null;
            (row.Background, d.Line.IsVisible) = (Brushes.Transparent, false);
            if (move) MoveWarp(d.From, d.To > d.From ? d.To - 1 : d.To);
        }
        grip.PointerReleased += (_, e) => { bool held = _dragged is not null; Drop(true); if (held) e.Pointer.Capture(null); };
        grip.PointerCaptureLost += (_, _) => Drop(false);
        return row;
    }

    private void ChangeKind(int at, ModulatorWarpKind kind)
    {
        if (Mods.ReadShape(_lfo.Id) is not { } shape || at >= shape.Warps.Count || shape.Warps[at].Kind == kind) return;
        var warps = shape.Warps.ToArray();
        warps[at] = new(kind, ModularView.CycleNodes.IsBipolar(kind) ? warps[at].Amount : Math.Abs(warps[at].Amount));
        Mods.SetShape(_lfo.Id, shape with { Warps = warps });
        Edited();
    }

    /// <summary>Puts a warp at another place; the cables into the amounts go with their warps.</summary>
    internal void MoveWarp(int from, int to)
    {
        if (from == to || Mods.ReadShape(_lfo.Id) is not { } shape) return;
        var order = Enumerable.Range(0, shape.Warps.Count).ToList();
        order.RemoveAt(from);
        order.Insert(to, from);
        Mods.SetShape(_lfo.Id, shape with { Warps = [.. order.Select(i => shape.Warps[i])] }, [.. order]);
        _shown = "";   // two of one kind look alike from here
        Edited();
    }

    /// <summary>Show over the window that holds the node, or over the main window when that is gone.</summary>
    public void ShowOver(Window? owner)
    {
        owner ??= (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is null) { Show(); return; }
        if (owner is MainWindow main)
        {
            main.TakeKeysFrom(this);
            KeyDown += (_, e) => { if (!e.Handled) main.HandleFloatingKeyDown(e); };
            KeyUp += (_, e) => { if (!e.Handled) main.HandleKeyUp(e); };
        }
        Show(owner);
    }
}

/// <summary>The cycle an LFO plays, over the shape it has before its warps, dashed.</summary>
internal sealed class LfoShapeGraph : PointsGraph
{
    private static readonly IPen BeforePen = new Pen(NotaPalette.TextTertiary, 1.2, new DashStyle([3, 3], 0));
    private readonly ModulatorCollection _mods;
    private readonly int _id;
    private readonly float[] _played = new float[512], _before = new float[512];
    private double _cycle;
    private bool _drawn, _warped;

    public LfoShapeGraph(ModulatorCollection mods, int id) : base(ModulatorShape.MaxPoints)
    {
        (_mods, _id) = (mods, id);
        Update();
    }

    public void Update()
    {
        _drawn = (int)_mods.ReadFieldById(_id, ModulatorFields.Choice) == 5;
        Editable = _drawn;
        if (_mods.ReadShape(_id) is { } shape) (_warped, Points) = (shape.Warps.Count > 0, _drawn ? shape.Points : []);
        _mods.ReadPreview(_id, _played);
        _mods.ReadPreview(_id, _before, warps: 0);
        _cycle = _mods.ReadCycle(_id) / _mods.PreviewCycles(_id);
        InvalidateVisual();
    }

    private StreamGeometry Curve(float[] values) => Through(values.Select((v, i) => Place(i / (values.Length - 1.0), v * 0.5 + 0.5)));

    protected override void DrawCurve(DrawingContext ctx)
    {
        // A drag shows its own points at once; the warped curve follows when it is let go.
        if (_warped || Holding)
            ctx.DrawGeometry(null, Holding && !_warped ? NotaGraph.PrimaryPen : BeforePen, _drawn ? Through(Points.Select(p => Place(p.X, p.Y))) : Curve(_before));
        if (_warped || !Holding) ctx.DrawGeometry(null, NotaGraph.PrimaryPen, _drawn && !_warped ? Through(Points.Select(p => Place(p.X, p.Y))) : Curve(_played));
        ctx.FillRectangle(NotaPalette.Accent, new Rect(Math.Round(X(_cycle - Math.Floor(_cycle))), 0, 1, Bounds.Height));
    }
}
