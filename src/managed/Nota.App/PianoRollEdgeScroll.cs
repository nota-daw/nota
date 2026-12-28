// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Nota.App;

/// <summary>
/// Vertical auto-scroll while a Piano Roll drag runs past the top or bottom of the view. It
/// scrolls only toward an edge the pointer has moved to, faster the deeper into the margin, and
/// reports each step's scroll so the drag can follow the same screen point.
/// </summary>
internal sealed class PianoRollEdgeScroll(Func<ScrollViewer> viewer, Action<double> scrolled)
{
    private const double Margin = 28, Speed = 14, Intent = 6;
    private DispatcherTimer? _timer;
    private double _velocity;
    // The drag's lowest / highest view-y so far: an edge scrolls once the pointer moved toward it (#445).
    private double _minViewY = double.NaN, _maxViewY = double.NaN;

    /// <summary>Starts, steers or stops the scroll for the pointer at a grid-space y.</summary>
    public void Evaluate(double gridY)
    {
        var sv = viewer();
        double top = sv.Offset.Y, vh = sv.Viewport.Height;
        if (vh <= 0) { Stop(); return; }
        double yInView = gridY - top;
        // Scroll only toward an edge the pointer has moved to: a drag that merely starts
        // near the top or bottom row (a selection there) must not pull the view (#445).
        // Measured in the view, from the point farthest from that edge so far — not from
        // the press's grid row, which a scroll moves away: after scrolling down, a move
        // back up to the top edge must scroll up again.
        if (double.IsNaN(_minViewY)) _minViewY = _maxViewY = yInView;
        _minViewY = Math.Min(_minViewY, yInView);
        _maxViewY = Math.Max(_maxViewY, yInView);
        double vel = 0;
        if (yInView < Margin && yInView < _maxViewY - Intent) vel = -Speed * (1 - Math.Clamp(yInView, 0, Margin) / Margin);
        else if (yInView > vh - Margin && yInView > _minViewY + Intent) vel = Speed * (1 - Math.Clamp(vh - yInView, 0, Margin) / Margin);
        _velocity = vel;
        if (Math.Abs(vel) < 0.01) Stop(); else Start();
    }

    public void Stop() { _timer?.Stop(); _timer = null; _velocity = 0; }

    /// <summary>The drag is over: stop, and let the next drag measure its edges afresh.</summary>
    public void End()
    {
        Stop();
        _minViewY = _maxViewY = double.NaN;
    }

    private void Start()
    {
        if (_timer != null) return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) =>
        {
            var sv = viewer();
            double maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
            double newY = Math.Clamp(sv.Offset.Y + _velocity, 0, maxY);
            double dy = newY - sv.Offset.Y;
            if (Math.Abs(dy) < 0.01) { Stop(); return; }
            sv.Offset = new Vector(sv.Offset.X, newY);
            scrolled(dy);
        };
        _timer.Start();
    }
}
