// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia.Input;

namespace Nota.App;

/// <summary>A filter graph whose handle is the cutoff (across) and the resonance (up), pressed anywhere. The
/// instrument draws its own response over it.</summary>
internal abstract class CutoffGraph : FilterGraphBase
{
    private readonly ValueGrab _grab;

    protected double Cut { get; private set; } = 0.5;
    protected double Reso { get; private set; }

    /// <summary>The cutoff and the resonance moved by hand, each 0..1.</summary>
    public Action<double, double>? Changed;
    public event Action? DragStarted;
    public event Action? DragEnded;

    protected CutoffGraph()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        _grab = new ValueGrab(this, () => { Dragging = false; InvalidateVisual(); DragEnded?.Invoke(); });
    }

    protected void Put(double cut, double reso)
    {
        if ((cut, reso) == (Cut, Reso)) return;
        (Cut, Reso) = (cut, reso);
        InvalidateVisual();
    }

    private void Tell(double cut, double reso)
    {
        Put(cut, reso);
        Changed?.Invoke(cut, reso);
    }

    private void Apply(PointerEventArgs e)
    {
        var r = PlotRect;
        if (r.Width <= 0 || r.Height <= 0) return;
        var p = e.GetPosition(this);
        Tell(Math.Clamp((p.X - r.X) / r.Width, 0, 1), Math.Clamp(1 - (p.Y - r.Y) / r.Height, 0, 1));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var (cut, reso) = (Cut, Reso);
        if (!_grab.Take(e, () => Tell(cut, reso))) return;
        Dragging = true;
        DragStarted?.Invoke();
        Apply(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_grab.Held) Apply(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _grab.LetGo();
    }
}
