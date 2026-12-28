// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The active clip's start, length and loop as the clip editor's Clip section edits them
// (specs/125, US10), and the field that edits one of them. The host (MainWindow) supplies the
// getters and the setters; a setter returns false when the arrangement refused the change
// (an overlap, a start before bar 1), and the field then shows the clip's value again.

using System;
using Avalonia.Controls;
using Avalonia.Input;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

public sealed class ClipGeometry
{
    /// <summary>The clip's start in timeline beats; null for a clip without one (a Session slot).</summary>
    public Func<double>? Start { get; init; }
    public Func<double, bool>? MoveTo { get; init; }
    public required Func<double> Length { get; init; }
    public Func<double, bool>? Resize { get; init; }
    /// <summary>The loop's length while the clip loops, null while it plays once. Left null when
    /// the clip always loops (a Session slot).</summary>
    public Func<double?>? Loop { get; init; }
    /// <summary>Null turns the loop off; a length turns it on (or changes it).</summary>
    public Func<double?, bool>? SetLoop { get; init; }
}

/// <summary>A bars.beats.16ths value on the well: drag up or down to change it by a beat (Shift:
/// a 16th), the change landing as one edit when the drag ends; double-click (or Alt-click) to
/// type it. Without a setter it is a plain read-out.</summary>
internal sealed class ClipBeatField
{
    private const double PixelsPerStep = 6;
    private readonly TextBlock _text = ClipEditorKit.Mono("");
    private readonly Func<double> _get;
    private readonly Func<double, string> _format;
    private readonly Func<double, bool>? _set;
    private readonly double _min;
    private readonly Func<object> _clip;
    private object? _held;       // the clip a drag started on
    private IPointer? _pointer;
    private bool _dragging;
    private double _startY, _startValue, _value;

    public Border Control { get; }

    public ClipBeatField(Func<double> get, Func<double, string> format, Func<string, double?> parse,
        Func<double, bool>? set, double min, string name, PianoRollView? roll = null)
    {
        _get = get; _format = format; _set = set; _min = min; _clip = () => roll is null ? this : (roll.ActiveClip.TrackId, roll.ActiveClip.ClipIndex);
        Control = ClipEditorKit.Field(_text);
        Avalonia.Automation.AutomationProperties.SetName(Control, name);
        if (set is not null)
        {
            Control.Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
            ToolTip.SetTip(Control, Loc.T("clip_props.drag_or_type"));
            ValueEntry.AttachPlainReadout(_text, typed =>
            {
                if (parse(typed) is double v && v >= _min) Commit(v);
                else Refresh();
            });
            Control.PointerPressed += OnPressed;
            Control.PointerMoved += OnMoved;
            Control.PointerReleased += OnReleased;
            Control.PointerCaptureLost += (_, _) => { if (_dragging) { _dragging = false; Refresh(); } };
        }
        Refresh();
    }

    /// <summary>Shows the clip's current value (it changed elsewhere, or an edit was refused). A drag
    /// goes on while its clip is the active one and has the value the drag started from.</summary>
    public void Refresh()
    {
        if (_dragging)
        {
            if (Equals(_held, _clip()) && Math.Abs(_get() - _startValue) < 1e-9) return;
            _dragging = false;
            _pointer?.Capture(null);
        }
        _value = _get();
        _text.Text = _format(_value);
    }

    private void Commit(double v)
    {
        if (_set is not null && Math.Abs(v - _get()) > 1e-9) _set(v);   // refused: Refresh shows the clip's value
        Refresh();
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(Control);
        if (!point.Properties.IsLeftButtonPressed || e.ClickCount > 1 || (e.KeyModifiers & KeyModifiers.Alt) != 0) return;
        _dragging = true;
        _startY = point.Position.Y;
        _startValue = _value = _get();
        (_held, _pointer) = (_clip(), e.Pointer);
        e.Pointer.Capture(Control);
        e.Handled = true;
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging) return;
        double step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 0.25 : 1;
        int steps = (int)Math.Round((_startY - e.GetPosition(Control).Y) / PixelsPerStep);   // up = more
        double v = Math.Max(_min, Math.Round((_startValue + steps * step) / step) * step);
        if (Math.Abs(v - _value) < 1e-9) return;
        _value = v;
        _text.Text = _format(v);
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        Commit(_value);
    }
}

/// <summary>What a drag of the active clip's edges on the piano roll ruler does: <see cref="Commit"/>
/// gets the clip and its new start and length. A Session slot has no start to move
/// (<see cref="StartMovable"/> false, specs/144): the ruler then offers only the end.</summary>
public sealed record ClipEdgeTrim(Action<OpenClip, double, double> Commit, bool StartMovable = true);
