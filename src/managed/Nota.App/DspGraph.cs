// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class DspGraph : Control
{
    private DspPoint[] _points = [];
    private int _seconds;
    private double? _cursor;
    private readonly TextBlock _readout;

    internal DspGraph(TextBlock readout)
    {
        _readout = readout;
        Height = 116;
        Focusable = true;
        IsTabStop = true;
        Avalonia.Automation.AutomationProperties.SetName(this, Loc.T("monitor.inspect"));
        PointerMoved += (_, e) => Inspect(e.GetPosition(this).X);
        PointerExited += (_, _) => Inspect(null);
        LostFocus += (_, _) => Inspect(null);
    }

    public void Update(DspPoint[] points, int seconds)
    {
        _points = points;
        _seconds = seconds;
        Inspect(_cursor);
    }

    private double X(DspPoint p) => Bounds.Width * (1 - (_points[^1].Time - p.Time) / _seconds);
    private int Nearest(double x)
    {
        int best = 0;
        for (int i = 1; i < _points.Length; ++i)
            if (Math.Abs(X(_points[i]) - x) < Math.Abs(X(_points[best]) - x)) best = i;
        return best;
    }

    private void Inspect(double? x)
    {
        _cursor = x;
        if (x is double at && _points.Length != 0)
        {
            var sample = _points[Nearest(at)];
            _readout.Text = Loc.F("monitor.sample", (_points[^1].Time - sample.Time).ToString("0.0"),
                DspMonitor.Percent(sample.Load), sample.Dropouts);
        }
        else _readout.Text = Loc.T("monitor.inspect");
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_points.Length == 0 || e.Key is not (Key.Left or Key.Right)) return;
        int i = Nearest(_cursor ?? Bounds.Width);
        Inspect(X(_points[Math.Clamp(i + (e.Key == Key.Left ? -1 : 1), 0, _points.Length - 1)]));
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        double bottom = Bounds.Height - 5;
        double Y(double pct) => bottom - (bottom - 10) * Math.Clamp(pct, 0, 100) / 100;
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var grid = new Pen(NotaPalette.Rule);
        foreach (int level in new[] { 0, 50, 100 })
            context.DrawLine(grid, new(0, Y(level)), new(Bounds.Width, Y(level)));
        if (_points.Length == 0) return;
        var line = new Pen(NotaPalette.Warning, 1.7);
        int cursor = _cursor is double x ? Nearest(x) : -1;
        Point? last = null;
        for (int i = 0; i < _points.Length; ++i)
        {
            var sample = _points[i];
            var pos = new Point(X(sample), Y(sample.Load ?? 0));
            if (sample.Load.HasValue && last is Point start)
                context.DrawLine(line, start, pos);
            last = sample.Load.HasValue ? pos : null;
            if (sample.Dropouts > 0 || cursor == i)
            {
                var ink = sample.Dropouts > 0 ? NotaPalette.Danger : NotaPalette.TextPrimary;
                context.DrawLine(new Pen(ink), new(pos.X, 5), new(pos.X, bottom));
                context.DrawEllipse(ink, null, pos, 4, 4);
            }
            else if (last.HasValue && i == _points.Length - 1)
                context.DrawEllipse(NotaPalette.Warning, null, pos, 3, 3);
        }
    }
}
