// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The device editor's Card view (specs/127 T131, mockups/device-editor.html § Card): the card at
// its real size on an 8 px grid, drawn with the controls Nota's own cards use. Left, the controls
// and the device's parameters (search filters both): click one to add it, or drag it onto the
// card; a parameter comes as the control that suits its kind. Drag a control to move it, its
// corner to resize it; arrows nudge a grid step (Shift: a pixel), Delete removes it, and edges
// that line up with a neighbour snap to it. Right, the picked control: what it shows, its label,
// size and place. Every change is one undo step of the Patch view.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Patches;

namespace Nota.App.CustomDevices;

internal sealed class CardDesigner : DockPanel
{
    private const double Grip = 8, SnapReach = 4;

    private readonly Func<PatchDocument> _doc;
    private readonly Action<Action<PatchDocument>> _edit;
    private readonly Func<string> _deviceName;
    private readonly SearchField _find = new(Loc.T("patch.card.find")) { Margin = new Thickness(10, 10, 10, 6) };
    private TextBox _search => _find.Input;
    private readonly StackPanel _palette = new();
    private readonly CardInspector _inspector;
    private readonly Canvas _body = new() { Width = FreeCard.Width, Height = FreeCard.Height, ClipToBounds = true, Background = Brushes.Transparent };
    private readonly Canvas _guides = new() { Width = FreeCard.Width, Height = FreeCard.Height, IsHitTestVisible = false };
    private readonly TextBlock _cardName = new() { FontSize = NotaType.DeviceName, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _foot = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center };
    private readonly Dictionary<int, double> _values = new();   // the preview's knob positions, by slot
    private List<CardControl> _controls = [];
    private int _selected = -1;
    private string? _paletteDrag;   // a control type, or "param:<name>"
    private (int Index, Point Start, CardControl Origin, bool Resize, bool Moved)? _drag;

    public CardDesigner(Func<PatchDocument> doc, Action<Action<PatchDocument>> edit, Func<string> deviceName)
    {
        _doc = doc;
        _edit = edit;
        _deviceName = deviceName;
        Focusable = true;

        _search.TextChanged += (_, _) => FillPalette();
        var left = new DockPanel { Width = 232 };
        SetDock(_find, Dock.Top);
        left.Children.Add(_find);
        left.Children.Add(new ScrollViewer { Content = _palette, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        var leftBorder = new Border { BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 0, 1, 0), Child = left, Background = NotaPalette.Panel };

        _inspector = new CardInspector(() => _controls, Params, Change, Remove, Commit);
        var right = _inspector;

        var foot = new Border { Padding = new Thickness(12, 5), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0), Child = _foot };

        SetDock(foot, Dock.Bottom);
        SetDock(leftBorder, Dock.Left);
        SetDock(right, Dock.Right);
        Children.Add(foot);
        Children.Add(leftBorder);
        Children.Add(right);
        Children.Add(Stage());

        _body.PointerPressed += OnBodyPressed;
        _body.PointerMoved += OnMoved;
        _body.PointerReleased += OnReleased;
        AddHandler(PointerReleasedEvent, OnPaletteDrop, handledEventsToo: true);
        KeyDown += OnKey;
    }

    // The card as Nota draws one: the raised card, its header, and the body on a faint grid.
    private Control Stage()
    {
        var power = new Ellipse { Width = 11, Height = 11, Fill = NotaPalette.Accent, VerticalAlignment = VerticalAlignment.Center };
        var header = new Grid
        {
            Height = DeviceCardKit.HeaderH, ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(9, 0), Children = { _cardName, power },
        };
        Grid.SetColumn(power, 1);
        var headBorder = new Border
        {
            Background = NotaPalette.DeviceHeader, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 0, 0, 1),
            CornerRadius = new CornerRadius(NotaRadius.Card.TopLeft, NotaRadius.Card.TopRight, 0, 0), Child = header,
        };
        var grid = new GridLayer();
        var bodyHost = new Panel { Width = FreeCard.Width, Height = FreeCard.Height, Children = { grid, _body, _guides } };
        var card = new Border
        {
            Background = NotaPalette.SurfaceCard, CornerRadius = NotaRadius.Card, ClipToBounds = true,
            Child = new StackPanel { Children = { headBorder, bodyHost } },
        };
        card.BindResource(Border.BoxShadowProperty, "Shadow.Card");
        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Background = NotaPalette.CanvasBg,
            Content = new Border { Padding = new Thickness(24), Child = card, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
    }

    /// <summary>Show the patch's card again (after any edit, undo or redo).</summary>
    public void Refresh()
    {
        _cardName.Text = _deviceName();
        _controls = FreeCard.Read(_doc().Card, Params().Select(p => (p.Name, p.Kind, p.Choices?.Count ?? 0)).ToList());
        if (_selected >= _controls.Count) _selected = -1;
        Draw();
        FillPalette();
        _inspector.Show(_selected);
    }

    // The patch's parameters as the card shows them (slot = their order).
    private List<CustomParamView> Params() => _doc().Params.Select((p, i) => new CustomParamView(i, p.Id,
        p.Name, p.Min, p.Max, v => Shown(p, v),
        p.Choices.Count > 0 ? "choice" : p.Unit == "toggle" ? "toggle" : "number", p.Choices, Exponential: p.Unit == "Hz")).ToList();   // hz() is exponential

    private static string Shown(PatchParam p, double v)
    {
        if (p.Choices.Count > 0) return p.Choices[Math.Clamp((int)Math.Round(v), 0, p.Choices.Count - 1)];
        if (p.Unit == "toggle") return v >= 0.5 ? Loc.T("patch.card.on") : Loc.T("patch.card.off");
        if (p.Unit == "%") return (v * 100).ToString("0", NotaNum.Culture) + " %";
        string n = Math.Abs(v) >= 100 ? v.ToString("0", NotaNum.Culture) : v.ToString("0.00", NotaNum.Culture);
        return p.Unit is { Length: > 0 } u && u != "int" ? n + " " + u : n;
    }

    // ---- drawing ---------------------------------------------------------------------------------

    private void Draw()
    {
        _body.Children.Clear();
        var ps = Params();
        var binding = new CardBinding(n => ps.FirstOrDefault(p => p.Name == n), PreviewAccess(ps),
            slot => slot < ps.Count ? ps[slot].FromNorm(Value(ps, slot)) : 0, null, []);
        var order = _controls.Select((c, i) => (c, i)).OrderBy(t => t.c.Type == CardControlTypes.Section ? 0 : 1);
        foreach (var (c, i) in order)
        {
            var control = CardControls.Build(c, binding);
            control.IsHitTestVisible = false;   // the card view moves controls; it does not turn them
            Canvas.SetLeft(control, c.X);
            Canvas.SetTop(control, c.Y);
            _body.Children.Add(control);
            if (i == _selected) _body.Children.Add(Selection(c));
        }
        int placed = _controls.Count(c => c.Param is not null);
        var missing = ps.Where(p => _controls.All(c => c.Param != p.Name)).Select(p => p.Name).ToList();
        _foot.Text = Loc.F("patch.card.foot", _controls.Count, _controls.Count(c => c.Type == CardControlTypes.Section))
            + (missing.Count > 0 ? " · " + Loc.F("patch.card.not_placed", string.Join(", ", missing)) : "")
            + " · " + Loc.T("patch.card.keys");
    }

    private double Value(List<CustomParamView> ps, int slot) =>
        _values.TryGetValue(slot, out var v) ? v : DefaultNorm(ps[slot]);

    private double DefaultNorm(CustomParamView p)
    {
        var src = _doc().Params.FirstOrDefault(x => x.Id == p.Name);
        return src is null ? 0 : p.ToNorm(src.Default);
    }

    private CustomParamAccess PreviewAccess(List<CustomParamView> ps) => new(
        slot => slot < ps.Count ? Value(ps, slot) : 0,
        slot => slot < ps.Count ? DefaultNorm(ps[slot]) : 0,
        (slot, v) => _values[slot] = v,
        _ => { }, _ => { }, (_, _, _) => { });

    private static Control Selection(CardControl c)
    {
        var (w, h) = c.Extent;
        var ring = new Border
        {
            Width = w + 6, Height = h + 6, BorderBrush = NotaPalette.Accent, BorderThickness = new Thickness(1.5),
            CornerRadius = NotaRadius.Cell, IsHitTestVisible = false,
        };
        Canvas.SetLeft(ring, c.X - 3);
        Canvas.SetTop(ring, c.Y - 3);
        var grip = new Border { Width = Grip, Height = Grip, Background = NotaPalette.Accent, CornerRadius = NotaRadius.Fine, IsHitTestVisible = false };
        Canvas.SetLeft(grip, c.X + w - Grip / 2 + 3);
        Canvas.SetTop(grip, c.Y + h - Grip / 2 + 3);
        return new Canvas { IsHitTestVisible = false, Children = { ring, grip } };
    }

    // ---- the palette -----------------------------------------------------------------------------

    private void FillPalette()
    {
        _palette.Children.Clear();
        string q = (_search.Text ?? "").Trim();
        bool Match(string s) => q.Length == 0 || s.Contains(q, StringComparison.OrdinalIgnoreCase);

        var controls = CardControlTypes.All.Where(t => !CardControlTypes.ShowsTap(t) && Match(CardInspector.TypeName(t))).ToList();
        if (controls.Count > 0) Group(Loc.T("patch.card.controls"), controls.Count);
        foreach (var t in controls) _palette.Children.Add(PaletteRow(t, CardInspector.TypeName(t), TypeNote(t), false, Icon(t), false));

        var taps = CardControlTypes.All.Where(t => CardControlTypes.ShowsTap(t) && Match(CardInspector.TypeName(t))).ToList();
        if (taps.Count > 0) Group(Loc.T("patch.card.taps"), taps.Count);
        foreach (var t in taps) _palette.Children.Add(PaletteRow(t, CardInspector.TypeName(t), TypeNote(t), false, Icon(t), false));

        var ps = Params().Where(p => Match(p.Name)).ToList();
        if (ps.Count > 0) Group(Loc.T("patch.card.params"), ps.Count);
        foreach (var p in ps)
        {
            bool on = _controls.Any(c => c.Param == p.Name);
            _palette.Children.Add(PaletteRow("param:" + p.Name, p.Name, on ? Loc.T("patch.card.on_card") : Loc.T("patch.card.not_on_card"), !on,
                Icon(_controls.FirstOrDefault(c => c.Param == p.Name)?.Type ?? CardControlTypes.For(p.Kind, p.Choices?.Count ?? 0)), on));
        }
    }

    private void Group(string title, int count) => _palette.Children.Add(new TextBlock
    {
        Text = $"{title} · {count}", FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(10, 10, 8, 3),
    });

    /// <summary>A control type's icon in the palette.</summary>
    internal static GlyphKind Icon(string type) => type switch
    {
        CardControlTypes.Knob => GlyphKind.CardKnob,
        CardControlTypes.ValueBar => GlyphKind.CardBar,
        CardControlTypes.Switch => GlyphKind.CardSwitch,
        CardControlTypes.Segments => GlyphKind.CardSegments,
        CardControlTypes.Menu => GlyphKind.CardMenu,
        CardControlTypes.Number => GlyphKind.CardNumber,
        CardControlTypes.Label => GlyphKind.CardLabel,
        CardControlTypes.Section => GlyphKind.CardSection,
        CardControlTypes.Meter => GlyphKind.CardMeter,
        _ => GlyphKind.CardScope,
    };

    // A palette row: the icon in a 22-px tile (tinted when the parameter is on the card), name, note.
    private Control PaletteRow(string what, string title, string note, bool picked, GlyphKind icon, bool placed)
    {
        var tile = new Border
        {
            Width = 22, Height = 22, CornerRadius = NotaRadius.Cell, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = placed ? NotaPalette.AccentSoft : NotaPalette.SurfaceHover,
            Child = new Glyph(icon, 14) { Foreground = placed ? NotaPalette.AccentBright : NotaPalette.TextSecondary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var name = new TextBlock { Text = title, FontSize = NotaType.Body, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var side = new TextBlock
        {
            Text = note, FontSize = NotaType.Caption, VerticalAlignment = VerticalAlignment.Center,
            Foreground = picked ? NotaPalette.AccentBright : NotaPalette.TextTertiary,
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { tile, name, side } };
        Grid.SetColumn(name, 1);
        Grid.SetColumn(side, 2);
        var row = new Border { Padding = new Thickness(8, 3), Margin = new Thickness(4, 0), CornerRadius = NotaRadius.Cell, Background = Brushes.Transparent, Child = grid, Cursor = new Cursor(StandardCursorType.Hand) };
        ToolTip.SetTip(row, what.StartsWith("param:", StringComparison.Ordinal) ? Loc.T("patch.card.param_tip") : CardInspector.TypeTip(what));
        row.PointerEntered += (_, _) => row.Background = NotaPalette.Well;
        row.PointerExited += (_, _) => row.Background = Brushes.Transparent;
        row.PointerPressed += (_, e) => { if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) _paletteDrag = what; };
        row.PointerReleased += (_, _) =>
        {
            if (_paletteDrag != what || !row.IsPointerOver) return;
            _paletteDrag = null;
            Add(what, FreeSpot(New(what, 0, 0)));
        };
        return row;
    }

    private void OnPaletteDrop(object? sender, PointerReleasedEventArgs e)
    {
        if (_paletteDrag is not { } what) return;
        _paletteDrag = null;
        var p = e.GetPosition(_body);
        if (p.X < 0 || p.Y < 0 || p.X > FreeCard.Width || p.Y > FreeCard.Height) return;
        Add(what, new Point(FreeCard.Snap(p.X), FreeCard.Snap(p.Y)));
    }

    // A new control of a type, or the control that suits a parameter.
    private CardControl New(string what, double x, double y)
    {
        if (what.StartsWith("param:", StringComparison.Ordinal))
        {
            var p = Params().First(q => q.Name == what[6..]);
            return new CardControl(CardControlTypes.For(p.Kind, p.Choices?.Count ?? 0), x, y, Param: p.Name);
        }
        var first = Params().FirstOrDefault();
        return what switch
        {
            CardControlTypes.Section => new CardControl(what, x, y, 200, 160, Text: Loc.T("patch.card.section_title")),
            CardControlTypes.Label => new CardControl(what, x, y, 120, 16, Text: Loc.T("patch.card.label_text")),
            CardControlTypes.Scope => new CardControl(what, x, y, 200, 88),
            CardControlTypes.Meter => new CardControl(what, x, y, 10, 96),
            CardControlTypes.ValueBar => new CardControl(what, x, y, 168, 18, Param: first?.Name),
            _ => new CardControl(what, x, y, Param: Suiting(what)?.Name ?? first?.Name),
        };
    }

    // The first parameter a control of this type suits and that is not on the card yet.
    private CustomParamView? Suiting(string type)
    {
        var ps = Params();
        bool Fits(CustomParamView p) => type switch
        {
            CardControlTypes.Switch => p.Kind == "toggle",
            CardControlTypes.Segments or CardControlTypes.Menu => p.Kind == "choice",
            _ => p.Kind == "number",
        };
        return ps.FirstOrDefault(p => Fits(p) && _controls.All(c => c.Param != p.Name)) ?? ps.FirstOrDefault(Fits);
    }

    // Somewhere the new control does not cover another (scanning the grid), else the top left.
    private Point FreeSpot(CardControl c)
    {
        var (w, h) = c.Extent;
        for (double y = FreeCard.Grid * 3; y + h <= FreeCard.Height; y += FreeCard.Grid * 2)
            for (double x = FreeCard.Grid * 2; x + w <= FreeCard.Width; x += FreeCard.Grid * 2)
            {
                var r = new Rect(x, y, w, h);
                if (_controls.Where(o => o.Type != CardControlTypes.Section).All(o => !r.Intersects(BoxOf(o).Inflate(4)))) return new Point(x, y);
            }
        return new Point(FreeCard.Grid, FreeCard.Grid);
    }

    private static Rect BoxOf(CardControl c)
    {
        var (w, h) = c.Extent;
        return new Rect(c.X, c.Y, w, h);
    }

    private void Add(string what, Point at)
    {
        var c = New(what, at.X, at.Y);
        Commit([.. _controls, c], _controls.Count);
    }

    // ---- editing ---------------------------------------------------------------------------------

    private void Commit(List<CardControl> controls, int select)
    {
        _selected = select;
        _edit(d => d.Card = FreeCard.Card(controls, d.Card));
    }

    private void Change(Func<CardControl, CardControl> f)
    {
        if (_selected < 0) return;
        var list = _controls.ToList();
        list[_selected] = f(list[_selected]);
        Commit(list, _selected);
    }

    private int HitTest(Point p)
    {
        // The topmost: controls over sections, later over earlier.
        for (int pass = 0; pass < 2; pass++)
            for (int i = _controls.Count - 1; i >= 0; i--)
            {
                bool section = _controls[i].Type == CardControlTypes.Section;
                if (section != (pass == 1)) continue;
                var b = BoxOf(_controls[i]).Inflate(3);
                if (b.Contains(p)) return i;
            }
        return -1;
    }

    private bool OnGrip(int i, Point p)
    {
        var b = BoxOf(_controls[i]);
        return Math.Abs(p.X - b.Right - 3) <= Grip && Math.Abs(p.Y - b.Bottom - 3) <= Grip;
    }

    private void OnBodyPressed(object? sender, PointerPressedEventArgs e)
    {
        Focus();
        var p = e.GetPosition(_body);
        int hit = _selected >= 0 && OnGrip(_selected, p) ? _selected : HitTest(p);
        bool resize = hit >= 0 && hit == _selected && OnGrip(hit, p);
        if (hit != _selected)
        {
            _selected = hit;
            Draw();
            _inspector.Show(_selected);
        }
        if (hit < 0) return;
        _drag = (hit, p, _controls[hit], resize, false);
        e.Pointer.Capture(_body);
        e.Handled = true;
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(_body);
        if (_drag is not { } d)
        {
            _body.Cursor = _selected >= 0 && OnGrip(_selected, p) ? new Cursor(StandardCursorType.BottomRightCorner) : null;
            return;
        }
        var delta = p - d.Start;
        if (!d.Moved && Math.Abs(delta.X) + Math.Abs(delta.Y) < 3) return;
        _drag = d with { Moved = true };
        var o = d.Origin;
        CardControl next;
        if (d.Resize) next = Resized(o, delta);
        else
        {
            next = Aligned(d.Index, FreeCard.At(o, FreeCard.Snap(o.X + delta.X), FreeCard.Snap(o.Y + delta.Y)));
        }
        _controls[d.Index] = next;
        Draw();
    }

    private static CardControl Resized(CardControl o, Vector delta)
    {
        if (o.Type == CardControlTypes.Knob)
        {
            // A knob steps through Nota's knob sizes as its corner is dragged.
            int[] sizes = [24, 34, 36, 44];
            double want = o.Size + Math.Max(delta.X, delta.Y);
            int size = sizes.OrderBy(s => Math.Abs(s - want)).First();
            return o with { Size = size };
        }
        var (w, h) = o.Extent;
        double nw = Math.Max(FreeCard.Grid * 2, FreeCard.Snap(w + delta.X));
        double nh = CardControlTypes.Resizable(o.Type) ? Math.Max(FreeCard.Grid, FreeCard.Snap(h + delta.Y)) : o.H;
        return o with { W = Math.Min(nw, FreeCard.Width - o.X), H = Math.Min(nh, FreeCard.Height - o.Y) };
    }

    // Edges and centres within reach of another control's snap to it; the line shows while it does.
    private CardControl Aligned(int index, CardControl c)
    {
        _guides.Children.Clear();
        var (w, h) = c.Extent;
        double x = c.X, y = c.Y;
        foreach (var (o, i) in _controls.Select((o, i) => (o, i)))
        {
            if (i == index) continue;
            var b = BoxOf(o);
            foreach (var (mine, theirs) in new[] { (x, b.Left), (x + w / 2, b.Center.X), (x + w, b.Right) })
                if (Math.Abs(mine - theirs) <= SnapReach) { x += theirs - mine; Guide(theirs, true); break; }
            foreach (var (mine, theirs) in new[] { (y, b.Top), (y + h / 2, b.Center.Y), (y + h, b.Bottom) })
                if (Math.Abs(mine - theirs) <= SnapReach) { y += theirs - mine; Guide(theirs, false); break; }
        }
        return c with { X = x, Y = y };
    }

    private void Guide(double at, bool vertical)
    {
        var line = new Border { Background = NotaPalette.Accent };
        if (vertical) { line.Width = 1; line.Height = FreeCard.Height; Canvas.SetLeft(line, at); }
        else { line.Height = 1; line.Width = FreeCard.Width; Canvas.SetTop(line, at); }
        _guides.Children.Add(line);
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        _guides.Children.Clear();
        if (_drag is { Moved: true } d) Commit(_controls.ToList(), d.Index);
        _drag = null;
        e.Pointer.Capture(null);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (_selected < 0 || e.Source is TextBox) return;
        double step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 1 : FreeCard.Grid;
        Vector? by = e.Key switch
        {
            Key.Left => new Vector(-step, 0),
            Key.Right => new Vector(step, 0),
            Key.Up => new Vector(0, -step),
            Key.Down => new Vector(0, step),
            _ => null,
        };
        if (by is { } v)
        {
            Change(c => FreeCard.At(c, c.X + v.X, c.Y + v.Y));
            e.Handled = true;
        }
        else if (e.Key is Key.Delete or Key.Back) { Remove(); e.Handled = true; }
    }

    private void Remove()
    {
        if (_selected < 0) return;
        var list = _controls.ToList();
        list.RemoveAt(_selected);
        Commit(list, -1);
    }

    private static string TypeNote(string type) => type switch
    {
        CardControlTypes.Knob => "24 · 34 · 36 · 44",
        CardControlTypes.Meter or CardControlTypes.Scope => Loc.T("patch.card.tap_note"),
        _ => "",
    };

    /// <summary>The body's 8 px grid, faint.</summary>
    private sealed class GridLayer : Control
    {
        public GridLayer() { Width = FreeCard.Width; Height = FreeCard.Height; IsHitTestVisible = false; }

        public override void Render(DrawingContext ctx)
        {
            var pen = new Pen(NotaPalette.GridSubBeat, 1);
            for (double x = FreeCard.Grid; x < FreeCard.Width; x += FreeCard.Grid) ctx.DrawLine(pen, new Point(x + 0.5, 0), new Point(x + 0.5, FreeCard.Height));
            for (double y = FreeCard.Grid; y < FreeCard.Height; y += FreeCard.Grid) ctx.DrawLine(pen, new Point(0, y + 0.5), new Point(FreeCard.Width, y + 0.5));
        }
    }
}
