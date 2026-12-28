// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A curve amount, −100 … +100 %, as a small shell field (specs/145): drag up or down (Shift,
// Ctrl or ⌘ is fine), double-click for straight, ⌥-click or the menu to type. The drag shows a
// preview and is written once on release, so it is one undo step. Grey at rest, orange while
// it is being set.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal sealed class CurveCell : Control
{
    private const double FullDragPx = 140;
    private readonly Func<double> _get;
    private readonly Action<double> _preview, _commit;
    private readonly Func<bool> _bendable;
    private double _value, _start, _lastY;
    private bool _drag;

    /// <param name="bendable">False while the stage has no length, so there is nothing to bend.</param>
    public CurveCell(string name, Func<double> get, Action<double> preview, Action<double> commit, Func<bool> bendable)
    {
        (_get, _preview, _commit, _bendable) = (get, preview, commit, bendable);
        (Width, Height) = (44, 20);
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
        ValueEntry.Attach(this, new ValueField(name, () => (_get() + 1) / 2, n => Text(n * 2 - 1), n => Commit(n * 2 - 1), Default: 0.5)
        {
            After = Sync,
        });
        Sync();
    }

    /// <summary>"+35 %", "−20 %", "0 %".</summary>
    public static string Text(double curve) => NotaNum.Str(Math.Round(curve * 100), "+0;\u22120;0") + "\u2009%";

    public void Sync()
    {
        if (_drag) return;
        _value = _get();
        InvalidateVisual();
    }

    /// <summary>Drops a drag: the preview goes back. False when nothing was held.</summary>
    public bool Cancel()
    {
        if (!_drag) return false;
        _drag = false;
        _preview(_start);
        Sync();
        return true;
    }

    private void Commit(double curve)
    {
        if (_bendable()) _commit(Math.Round(Math.Clamp(curve, -1, 1), 4));
        Sync();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.Handled || !_bendable() || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        (_drag, _start, _lastY) = (true, _get(), e.GetPosition(this).Y);
        _value = _start;
        e.Pointer.Capture(this);
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_drag) return;
        double y = e.GetPosition(this).Y;
        _value = Math.Clamp(_value + (_lastY - y) * 2 / FullDragPx / (ValueDrag.IsFine(e.KeyModifiers) ? ValueDrag.FineFactor : 1), -1, 1);
        _lastY = y;
        _preview(_value);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_drag)
        {
            _drag = false;
            e.Pointer.Capture(null);
            if (Math.Abs(_value - _start) > 1e-6) Commit(_value);
            Sync();
        }
        base.OnPointerReleased(e);
    }

    // On macOS this can come before the button-up: the release gets its turn first.
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_drag) Avalonia.Threading.Dispatcher.UIThread.Post(() => Cancel());
    }

    protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); InvalidateVisual(); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); InvalidateVisual(); }

    public override void Render(DrawingContext ctx)
    {
        var box = new Rect(Bounds.Size);
        bool on = _bendable();
        ctx.DrawRectangle(_drag ? NotaPalette.AccentSoft : NotaPalette.BgSunken, null, box, NotaRadius.ValueBarValue, NotaRadius.ValueBarValue);
        var ink = !on ? NotaPalette.TextDisabled : _drag || IsPointerOver ? NotaPalette.AccentBright : NotaPalette.TextPrimary;
        var ft = new NotaFormattedText(Text(_value), NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Sans, NotaType.Caption, ink);
        ctx.DrawText(ft, new Point((box.Width - ft.Width) / 2, (box.Height - ft.Height) / 2));
    }
}

/// <summary>The Curve column of an ADSR panel: a cell beside each stage that has a line to bend,
/// so none beside the sustain.</summary>
internal sealed class CurveColumn(Func<ClipAdsrSettings> get, Action<ClipAdsrSettings> preview, Action<ClipAdsrSettings> commit)
{
    private const double CellW = 44;
    private readonly List<CurveCell> _cells = [];

    public StackPanel Panel(Control attack, Control decay, Control sustain, Control release, Control reset) => new()
    {
        Spacing = 10,
        Children =
        {
            Header(), Row(attack, AdsrStage.Attack), Row(decay, AdsrStage.Decay), Row(sustain, null), Row(release, AdsrStage.Release), reset,
        },
    };

    public void Sync() { foreach (var cell in _cells) cell.Sync(); }

    /// <summary>Drops a drag on a cell. False when none is held.</summary>
    public bool Cancel() => _cells.Exists(cell => cell.Cancel());

    private static TextBlock Header() => new()
    {
        Text = Loc.T("clip_adsr.curve"), Width = CellW, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary,
        TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right,
    };

    private Grid Row(Control slider, AdsrStage? stage)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions($"*,{CellW}"), ColumnSpacing = 8, Children = { slider } };
        if (stage is not { } s) return row;
        var cell = new CurveCell(Loc.T("clip_adsr.curve"), () => get().Curve(s), v => preview(get().WithCurve(s, v)),
            v => commit(get().WithCurve(s, v)), () => get().Beats(s) > 0);
        _cells.Add(cell);
        Grid.SetColumn(cell, 1);
        row.Children.Add(cell);
        return row;
    }
}
