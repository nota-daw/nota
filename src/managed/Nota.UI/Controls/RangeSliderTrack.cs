// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A two-ended value bar in the SliderTrack look (style guide): a 16-high groove, the soft
// orange fill between the ends and a 3px orange line at each end. Works in
// normalised 0..1 (the caller maps to its units and keeps a minimum gap). A press picks the
// nearer handle and a horizontal drag moves it by the pointer's travel — a click never jumps
// a value; Shift (or Ctrl/⌘) drags fine. Double-click resets; ⌥-click types the nearer
// handle (the owner attaches the fields, specs/035). GestureBegin / GestureEnd
// (with the handle: 0 = low, 1 = high) bracket the drag for automation writes.
//
// A Shell bar is the same control outside a device (the MIDI map, specs/154): flat and grey,
// orange only while an end is dragged. Its fill is a wedge that rises towards the end full
// travel lands on (Reversed turns it round), its ends may cross, and a vertical drag works too.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A range on one bar, with an end to drag on each side.</summary>
public sealed class RangeSliderTrack : Control, IValueHandles
{
    /// <summary>The lower end.</summary>
    public static readonly DirectProperty<RangeSliderTrack, double> LowProperty = AvaloniaProperty.RegisterDirect<RangeSliderTrack, double>(
        nameof(Low), c => c.Low, (c, v) => c.Low = v, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>The upper end.</summary>
    public static readonly DirectProperty<RangeSliderTrack, double> HighProperty = AvaloniaProperty.RegisterDirect<RangeSliderTrack, double>(
        nameof(High), c => c.High, (c, v) => c.High = v, 1, BindingMode.TwoWay);

    /// <summary>The value at the left of the bar.</summary>
    public static readonly DirectProperty<RangeSliderTrack, double> MinimumProperty = AvaloniaProperty.RegisterDirect<RangeSliderTrack, double>(
        nameof(Minimum), c => c.Minimum, (c, v) => c.Minimum = v);

    /// <summary>The value at the right of the bar.</summary>
    public static readonly DirectProperty<RangeSliderTrack, double> MaximumProperty = AvaloniaProperty.RegisterDirect<RangeSliderTrack, double>(
        nameof(Maximum), c => c.Maximum, (c, v) => c.Maximum = v, 1);

    /// <summary>The lower end that a double-click restores.</summary>
    public static readonly DirectProperty<RangeSliderTrack, double> DefaultLowProperty = AvaloniaProperty.RegisterDirect<RangeSliderTrack, double>(
        nameof(DefaultLow), c => c.DefaultLow, (c, v) => c.DefaultLow = v, double.NaN);

    /// <summary>The upper end that a double-click restores.</summary>
    public static readonly DirectProperty<RangeSliderTrack, double> DefaultHighProperty = AvaloniaProperty.RegisterDirect<RangeSliderTrack, double>(
        nameof(DefaultHigh), c => c.DefaultHigh, (c, v) => c.DefaultHigh = v, double.NaN);

    /// <summary>What the range is called.</summary>
    public static readonly DirectProperty<RangeSliderTrack, string?> LabelProperty = AvaloniaProperty.RegisterDirect<RangeSliderTrack, string?>(
        nameof(Label), c => c.Label, (c, v) => c.Label = v);

    private static readonly IBrush Fill = NotaPalette.AccentSoft;
    private static readonly IBrush Line = NotaPalette.Accent;
    private static readonly IBrush LineHot = NotaPalette.AccentBright;   // an end under the pointer or in the hand

    private static readonly IBrush ShellFill = NotaPalette.Derived(() => SliderTrack.Mix(NotaPalette.BgSunken.Color, NotaPalette.TextTertiary.Color, 0.4));

    private const double LineW = SliderTrack.LineW, WedgeThin = 2;

    private double _low, _high = 1, _min, _max = 1, _defaultLow = double.NaN, _defaultHigh = double.NaN;
    private double _askedLow, _askedHigh = 1;   // as they were given, for a range that is set after them
    private bool _loading;
    private string? _label;
    private Point _last;
    private readonly ValueGrab _grab;
    private int _drag = -1, _hover = -1;

    internal double Lo { get => Place(_low); set { value = Math.Clamp(value, 0, 1); if (value != Lo) Low = At(value); } }
    internal double Hi { get => Place(_high); set { value = Math.Clamp(value, 0, 1); if (value != Hi) High = At(value); } }

    private double Place(double value) => _max > _min ? Math.Clamp((value - _min) / (_max - _min), 0, 1) : 0;
    private double At(double place) => _min + place * (_max - _min);
    private double Limit(double value) => _loading ? value : Math.Clamp(value, _min, Math.Max(_min, _max));

    /// <summary>The lower end. Setting it does not raise <see cref="RangeChanged"/>.</summary>
    public double Low { get => _low; set { if (!double.IsNaN(value)) { _askedLow = value; PutLow(Limit(value)); } } }

    /// <summary>The upper end. Setting it does not raise <see cref="RangeChanged"/>.</summary>
    public double High { get => _high; set { if (!double.IsNaN(value)) { _askedHigh = value; PutHigh(Limit(value)); } } }

    /// <summary>The value at the left of the bar.</summary>
    public double Minimum { get => _min; set { if (SetAndRaise(MinimumProperty, ref _min, value)) Relimit(); } }

    /// <summary>The value at the right of the bar.</summary>
    public double Maximum { get => _max; set { if (SetAndRaise(MaximumProperty, ref _max, value)) Relimit(); } }

    /// <summary>The lower end that a double-click restores; NaN for none.</summary>
    public double DefaultLow { get => _defaultLow; set => SetAndRaise(DefaultLowProperty, ref _defaultLow, value); }

    /// <summary>The upper end that a double-click restores; NaN for none.</summary>
    public double DefaultHigh { get => _defaultHigh; set => SetAndRaise(DefaultHighProperty, ref _defaultHigh, value); }

    /// <summary>What the range is called: the heading of its menu and its name for a screen reader. With it, Alt-click
    /// types the nearer end.</summary>
    public string? Label
    {
        get => _label;
        set
        {
            if (!SetAndRaise(LabelProperty, ref _label, value)) return;
            AutomationProperties.SetName(this, value);
            TakeTyping();
        }
    }

    /// <summary>How an end is written when it is typed, as a .NET number format.</summary>
    public string StringFormat { get; set; } = "0.##";

    /// <summary>The user moved an end.</summary>
    public event EventHandler? RangeChanged;

    /// <summary>The user starts to move an end.</summary>
    public event EventHandler? ChangeStarted;

    /// <summary>The user has finished moving an end.</summary>
    public event EventHandler? ChangeCompleted;

    private void PutLow(double value) { if (SetAndRaise(LowProperty, ref _low, value)) InvalidateVisual(); }
    private void PutHigh(double value) { if (SetAndRaise(HighProperty, ref _high, value)) InvalidateVisual(); }
    private void Relimit() { PutLow(Limit(_askedLow)); PutHigh(Limit(_askedHigh)); InvalidateVisual(); }

    /// <inheritdoc/>
    public override void BeginInit() { base.BeginInit(); _loading = true; }

    /// <inheritdoc/>
    public override void EndInit() { _loading = false; Relimit(); base.EndInit(); }

    private void Begin(int handle) { GestureBegin?.Invoke(handle); ChangeStarted?.Invoke(this, EventArgs.Empty); }
    private void End(int handle) { GestureEnd?.Invoke(handle); ChangeCompleted?.Invoke(this, EventArgs.Empty); }

    // An owner that listens to Changed decides where the end goes; without one the ends stop at each other.
    private void Propose(int handle, double place)
    {
        if (Changed is { } owner) { owner(handle, place); return; }
        if (handle == 0) Low = At(Shell ? place : Math.Min(place, Hi)); else High = At(Shell ? place : Math.Max(place, Lo));
        RangeChanged?.Invoke(this, EventArgs.Empty);
    }

    private void TakeTyping()
    {
        if (_label is null || TopLevel.GetTopLevel(this) is null || ValueEntry.IsAttached(this)) return;
        ValueField End(int handle) => new(_label, () => handle == 0 ? Lo : Hi, n => At(n).ToString(StringFormat, NotaNum.Culture),
            n => Propose(handle, n), () => Begin(handle), () => this.End(handle))
        {
            NameNow = () => _label ?? "",
            DefaultNow = () => (handle == 0 ? _defaultLow : _defaultHigh) is var d && double.IsNaN(d) ? null : Place(d),
        };
        ValueEntry.AttachHandles(this, [End(0)], [End(1)]);
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        TakeTyping();
    }

    /// <summary>Outside a device: flat, grey at rest, with a direction (see above).</summary>
    public bool Shell { get; set; }

    /// <summary>A Shell bar's wedge rises towards Lo instead of Hi.</summary>
    public bool Reversed { get => _reversed; set { if (value == _reversed) return; _reversed = value; InvalidateVisual(); } }
    private bool _reversed;

    /// <summary>Double-click handler (restore the defaults). Null disables double-click.</summary>
    internal Action? Reset { get; init; }

    /// <summary>A handle moved: (handle 0 = low / 1 = high, its proposed 0..1 position).</summary>
    internal event Action<int, double>? Changed;
    internal event Action<int>? GestureBegin;
    internal event Action<int>? GestureEnd;

    /// <summary>Whether the user holds an end now.</summary>
    public bool Dragging => _drag >= 0;

    /// <summary>A range from 0 to 1, all of it chosen.</summary>
    public RangeSliderTrack()
    {
        _grab = new ValueGrab(this, () =>
        {
            int handle = _drag;
            _drag = -1;
            InvalidateVisual();
            End(handle);
        });
        Height = SliderTrack.Height0;
        MinWidth = 40;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
    }

    private int Nearer(double x)
    {
        double w = Math.Max(1, Bounds.Width), dl = Math.Abs(x - Lo * w), dh = Math.Abs(x - Hi * w);
        return dl < dh || (dl == dh && x < Lo * w) ? 0 : 1;
    }

    // Typed entry: handle 0 = low, 1 = high (the nearer one, as a drag picks it).
    int IValueHandles.HandleAt(Point p) => Nearer(p.X);
    Rect IValueHandles.HandleRect(int handle) => new(Math.Max(1, Bounds.Width) * (handle == 0 ? Lo : Hi) - 20, 0, 40, Bounds.Height);

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if ((e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0) && Reset is not null)
        {
            Reset();
            e.Handled = true;
            return;
        }
        var at = e.GetPosition(this);
        double lo = Lo, hi = Hi;
        int handle = Nearer(at.X);
        // Without a label no ValueEntry is there to take the double-click.
        double back = handle == 0 ? _defaultLow : _defaultHigh;
        if ((e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0) && !double.IsNaN(back))
        {
            e.Handled = true;
            if (Math.Abs(Place(back) - (handle == 0 ? lo : hi)) < 1e-9) return;
            Begin(handle);
            Propose(handle, Place(back));
            End(handle);
            return;
        }
        if (!_grab.Take(e, () => Propose(handle, handle == 0 ? lo : hi))) return;
        _last = at;
        _drag = handle;
        Begin(_drag);
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var now = e.GetPosition(this);
        if (_drag < 0)
        {
            int h = IsPointerOver ? Nearer(now.X) : -1;
            if (h != _hover) { _hover = h; InvalidateVisual(); }
            return;
        }
        var (dx, dy) = ValueDrag.Delta(_last, now);
        _last = now;
        if (!Shell) dy = 0;
        if (dx == 0 && dy == 0) return;
        double cur = _drag == 0 ? Lo : Hi;
        double v = Math.Clamp(cur + ValueDrag.Step(dx, dy, Bounds.Width, ValueDrag.IsFine(e.KeyModifiers)), 0, 1);
        if (Math.Abs(v - cur) < 1e-9) return;
        Propose(_drag, v);
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _grab.LetGo();

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover != -1) { _hover = -1; InvalidateVisual(); }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
        double bh = Math.Min(SliderTrack.Height0, h), ty = (h - bh) / 2;
        var bar = new RoundedRect(new Rect(0, ty, w, bh), NotaRadius.ValueBarValue);
        if (Shell) { RenderShell(ctx, bar); return; }
        NotaDepth.Groove(ctx, this, bar);
        double a = Lo * w, b = Hi * w;
        using (ctx.PushClip(bar))
        {
            if (b - a > 0.5) ctx.FillRectangle(Fill, new Rect(a, ty, b - a, bh));
            for (int k = 0; k < 2; k++)
            {
                double x = k == 0 ? a : b;
                double lx = Math.Clamp(x, LineW / 2, w - LineW / 2) - LineW / 2;
                bool hot = _drag == k || _hover == k;
                ctx.FillRectangle(hot ? LineHot : Line, new Rect(lx, ty, LineW, bh));
            }
        }
    }

    private void RenderShell(DrawingContext ctx, RoundedRect bar)
    {
        var r = bar.Rect;
        ctx.DrawRectangle(NotaPalette.BgSunken, null, bar);
        double from = (_reversed ? Hi : Lo) * r.Width, to = (_reversed ? Lo : Hi) * r.Width;
        using (ctx.PushClip(bar))
        {
            var wedge = new StreamGeometry();
            using (var g = wedge.Open())
            {
                g.BeginFigure(new Point(from, r.Bottom), true);
                g.LineTo(new Point(to, r.Bottom));
                g.LineTo(new Point(to, r.Top + WedgeThin));
                g.LineTo(new Point(from, r.Bottom - WedgeThin));
                g.EndFigure(true);
            }
            ctx.DrawGeometry(_drag >= 0 ? Fill : ShellFill, null, wedge);
            for (int k = 0; k < 2; k++)
            {
                double lw = _drag == k ? LineW : SliderTrack.ShellLineW;
                double x = Math.Clamp((k == 0 ? Lo : Hi) * r.Width - lw / 2, 0, Math.Max(0, r.Width - lw));
                ctx.FillRectangle(_drag == k ? Line : NotaPalette.TextSecondary, new Rect(x, r.Top, lw, r.Height));
            }
        }
    }
}
