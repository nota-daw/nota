// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

// The preview uses the same phase, duty and stereo law as the rendered LFO.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Presentation.Devices;

namespace Nota.App;

internal sealed class ShifterWave(EffectCardEditing edit, Func<(int Slot, bool Duty)> gesture, Func<string> rateText) : Control
{
    private readonly StereoLfoTrace _trace = new(edit.BindStereoLfo());
    private readonly LastInputs _last = new();
    private string _rate = "";
    private Point _origin;
    private double _duty, _stereo;
    private int _slot = -1;
    private ValueGrab? _grab;
    private ValueGrab Grab => _grab ??= new ValueGrab(this, Ended);
    private bool _editDuty;

    /// <summary>Reads the shape and the rate, and draws them when they changed.</summary>
    public void Refresh()
    {
        _rate = rateText();
        if (_trace.AddTo(_last.Start(), this).Add(_rate).Changed) InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 10 || h < 10) return;
        var rect = new Rect(0, 0, w, h);
        NotaGraph.Window(context, rect, () =>
        {
            double top = 14, bot = h - 14, mid = (top + bot) * .5, amp = (bot - top) * .5;
            double X(double cycle) => 6 + cycle * (w - 12) / 2;
            double Y(double level) => mid - level * amp;
            context.DrawLine(NotaGraph.GridPen, new Point(X(0), Y(0)), new Point(X(2), Y(0)));
            for (int i = 1; i < 4; i++)
                context.DrawLine(NotaGraph.GridPen, new Point(X(i * .5), top - 2), new Point(X(i * .5), bot + 2));
            _trace.Draw(context, true, NotaGraph.SecondaryPen(NotaPalette.VizInk, 1.4), X, Y);
            _trace.Draw(context, false, NotaGraph.SecondaryPen(NotaPalette.Accent, 1.7), X, Y);
            if (_trace.Phase >= 0)
            {
                double px = X(_trace.Phase);
                context.DrawLine(new Pen(NotaPalette.TextSecondary, 1), new Point(px, top - 2), new Point(px, bot + 2));
            }
            NotaGraph.Axis(context, rect, NotaGraph.Corner.TopLeft, "L", NotaPalette.Accent);
            NotaGraph.Axis(context, rect, NotaGraph.Corner.TopRight, "R", NotaPalette.VizInk);
            NotaGraph.Axis(context, rect, NotaGraph.Corner.BottomRight, _rate, NotaGraph.AxisInk);
        });
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!Grab.Take(e, () => { })) return;   // EffectCardEditing puts the values back
        _origin = e.GetPosition(this);
        (_slot, _editDuty) = gesture();
        _duty = edit.Get(19);
        _stereo = edit.Get(_slot);
        edit.BeginUndoGroup();
        if (_editDuty) edit.Begin(19);
        edit.Begin(_slot);
        if (e.ClickCount != 2) return;
        if (_editDuty) edit.Set(19, edit.Default(19));
        edit.Set(_slot, edit.Default(_slot));
        Grab.LetGo();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_slot < 0) return;
        if (gesture().Slot != _slot)
        {
            Grab.LetGo();
            return;
        }
        var delta = e.GetPosition(this) - _origin;
        double scale = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0 ? .1 : 1;
        if (_editDuty) edit.Set(19, (float)Math.Clamp(_duty + delta.X * scale / Bounds.Width, 0, 1));
        edit.Set(_slot, (float)Math.Clamp(_stereo - delta.Y * scale / Bounds.Height, 0, 1));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => Grab.LetGo();

    private void Ended()
    {
        edit.End(_slot);
        if (_editDuty) edit.End(19);
        edit.EndUndoGroup();
        _slot = -1;
    }
}
