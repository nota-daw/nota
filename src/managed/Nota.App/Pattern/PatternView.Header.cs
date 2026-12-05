// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Pattern tab's header and ruler (specs/123): title and summary, the notes no row plays,
// the whole-grid resolution, the row height, bar pages and Clear; and the bar / beat ruler
// above the steps, drawn on the same page as the lane.

using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Application.Midi;
using Nota.Presentation.Pattern;

namespace Nota.App.Pattern;

public sealed partial class PatternView
{
    private readonly Border _headerHost = new();
    private TextBlock? _summary;
    private StackPanel? _unmapped;

    private static readonly StepResolution[] QuickRes =
        { StepResolution.Eighth, StepResolution.Sixteenth, StepResolution.EighthT, StepResolution.ThirtySecond };
    private static readonly (int Px, Func<string> Name)[] Heights =
        { (14, () => Loc.T("pattern.height_compact")), (18, () => Loc.T("pattern.height_normal")), (34, () => Loc.T("pattern.height_tall")) };

    private Control HeaderBar()
    {
        _headerHost.Height = 32;
        _headerHost.Background = NotaPalette.SurfaceCard;
        _headerHost.BorderBrush = NotaPalette.Seam;
        _headerHost.BorderThickness = new Thickness(0, 0, 0, 1);
        if (_headerHost.Parent is Panel old) old.Children.Remove(_headerHost);
        RebuildHeaderBar();
        return _headerHost;
    }

    private void RebuildHeaderBar()
    {
        _summary = Text("", NotaType.Caption, NotaPalette.TextTertiary);
        _unmapped = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var left = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                Text(Loc.T("common.pattern"), NotaType.Body, NotaPalette.TextPrimary, FontWeight.SemiBold),
                Text(_title, NotaType.Caption, NotaPalette.TextSecondary),
                _summary,
                _unmapped,
            },
        };

        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, [DockPanel.DockProperty] = Dock.Right };
        if (!_isRack) right.Children.Add(ScaleControls());
        if (_rows.Count > 0)
        {
            right.Children.Add(Text(Loc.T("pattern.all_rows"), NotaType.Caption, NotaPalette.TextTertiary));
            var shared = _lane.Count > 0 && _lane.All(r => r.Res == _lane[0].Res) ? _lane[0].Res : null;
            var quick = QuickRes.Select(r => r.Id).Append(Loc.T("pattern.more")).ToArray();
            int sel = shared is null ? -1 : Array.IndexOf(QuickRes, shared);
            if (shared is not null && sel < 0) sel = quick.Length - 1;   // a less common one lives in More
            right.Children.Add(Seg(quick, sel, (i, anchor) =>
            {
                if (i < QuickRes.Length) SetAllResolutions(QuickRes[i]);
                else ResolutionMenu(anchor, shared, SetAllResolutions, detect: null, applyAll: null);
            }));
        }
        right.Children.Add(Text(Loc.T("pattern.rows_label"), NotaType.Caption, NotaPalette.TextTertiary));
        int hp = (int)StepHeight;
        right.Children.Add(Seg(Heights.Select(h => h.Name()).ToArray(),
                               Array.FindIndex(Heights, h => h.Px == hp), (i, _) => SetRowHeight(Heights[i].Px)));
        if (PageCount > 1)
        {
            var names = new string[PageCount];
            for (int p = 0; p < PageCount; p++)
            {
                names[p] = PageName(p);
            }
            right.Children.Add(Text(Loc.T("pattern.page_bars"), NotaType.Caption, NotaPalette.TextTertiary));
            right.Children.Add(Seg(names, _page, (p, _) => SetPage(p)));
        }
        right.Children.Add(Button(Loc.T("common.clear"), _ => ClearPattern()));

        _headerHost.Child = new DockPanel { LastChildFill = false, Margin = new Thickness(12, 0), Children = { left, right } };
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        if (_summary is null || _unmapped is null) return;
        int onRows = 0;
        foreach (var l in _lane) foreach (var c in l.Cells) onRows += c.Notes.Length;
        _summary.Text = _foldedRows > 0
            ? Loc.F("pattern.summary_folded", Loc.Plural("pattern.rows", _rows.Count), Loc.Plural("pattern.folded_rows", _foldedRows),
                    Loc.Plural("pattern.notes", onRows), Loc.Plural("pattern.bars", TotalBars))
            : Loc.F("pattern.summary", Loc.Plural("pattern.rows", _rows.Count), Loc.Plural("pattern.notes", onRows),
                    Loc.Plural("pattern.bars", TotalBars));
        var (count, _) = PatternNoteEdits.Unmapped(_notes, AllRowPitches());
        _unmapped.Children.Clear();
        if (count == 0) return;
        _unmapped.Children.Add(Text(Loc.Plural("pattern.other_pitches", count), NotaType.Caption, NotaPalette.TextSecondary));
        if (!_isRack) _unmapped.Children.Add(Button(Loc.T("pattern.add_rows"), _ => AddUnmappedRows()));
    }

    // A page of whole bars reads "1–2" (or "3"); a page of beats inside one bar reads "1.1–1.2".
    private string PageName(int p)
    {
        int b0 = p * _pageBeats, b1 = Math.Min((int)Math.Ceiling(_len - 1e-9), (p + 1) * _pageBeats) - 1;
        if (_pageBeats % BeatsPerBar == 0)
        {
            int first = b0 / BeatsPerBar + 1, last = b1 / BeatsPerBar + 1;
            return first == last ? NotaNum.Str(first, "0") : NotaNum.F($"{first}–{last}");
        }
        string Pos(int beat) => NotaNum.F($"{beat / BeatsPerBar + 1}.{beat % BeatsPerBar + 1}");
        return b0 == b1 ? Pos(b0) : NotaNum.F($"{Pos(b0)}–{Pos(b1)}");
    }

    // ---- the resolution menu (row chip, header More) ----------------------------------------

    internal void ResolutionMenu(Control anchor, StepResolution? current, Action<StepResolution> pick, Action? detect, Action? applyAll)
    {
        var flyout = new MenuFlyout();
        MenuItem Item(StepResolution r)
        {
            var mi = MenuKit.Item(r.Id, r == current ? GlyphKind.Check : null, () => pick(r));
            MenuKit.SetTrailing(mi, NotaNum.Str(r.StepCount(_len), "0"));   // its step count in this clip
            return mi;
        }
        var straight = StepResolution.Straight.Select(Item).ToArray<Control>();
        var triplet = StepResolution.Triplets.Select(Item).ToArray<Control>();
        var extra = new System.Collections.Generic.List<Control>();
        if (detect is not null) extra.Add(MenuKit.Item(Loc.T("pattern.detect_from_notes"), null, detect));
        if (applyAll is not null) extra.Add(MenuKit.Item(Loc.T("pattern.apply_to_all_rows"), null, applyAll));
        MenuKit.AddGroups(flyout.Items, straight, triplet, extra.Count > 0 ? extra : null);
        flyout.ShowAt(anchor);
    }

    // ---- ruler ------------------------------------------------------------------------------

    private Control RulerRow()
    {
        var label = Text(Loc.T("pattern.hint"), NotaType.Caption, NotaPalette.TextDisabled);
        label.Margin = new Thickness(12, 0, 8, 0);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        _ruler.Margin = new Thickness(0, 0, LaneMarginRight, 0);
        if (_ruler.Parent is Panel old) old.Children.Remove(_ruler);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{HeaderW},*"), Height = 20, Children = { label, _ruler } };
        Grid.SetColumn(_ruler, 1);
        return new Border { BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 0, 0, 1), Child = grid };
    }

    private Control AddRowButton()
    {
        var b = new Border
        {
            Height = 26, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Padding = new Thickness(10, 0),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center,
                Children = { new Glyph(GlyphKind.Plus, 12) { Foreground = NotaPalette.TextTertiary }, Text(Loc.T("pattern.add_row"), NotaType.Caption, NotaPalette.TextTertiary) },
            },
        };
        b.PointerEntered += (_, _) => b.Background = NotaPalette.Well;
        b.PointerExited += (_, _) => b.Background = Brushes.Transparent;
        b.PointerPressed += (_, e) => { if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) return; e.Handled = true; AddRow(); };
        return b;
    }

    // ---- small shared bits --------------------------------------------------------------------

    internal static TextBlock Text(string text, double size, IBrush ink, FontWeight? weight = null)
        => new() { Text = text, FontSize = size, Foreground = ink, FontWeight = weight ?? FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center };

    // A shell segment group: cells on the Well, the picked one on the soft tint with orange ink.
    private static Control Seg(string[] names, int sel, Action<int, Control> onSelect)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 1 };
        for (int i = 0; i < names.Length; i++)
        {
            int iv = i;
            bool on = i == sel;
            var cell = new Border
            {
                CornerRadius = NotaRadius.Cell, Padding = new Thickness(7, 0), Height = 18, Cursor = new Cursor(StandardCursorType.Hand),
                Background = on ? NotaPalette.AccentSoft : Brushes.Transparent,
                Child = Text(names[i], NotaType.Caption, on ? NotaPalette.AccentBright : NotaPalette.TextTertiary, on ? FontWeight.SemiBold : null),
            };
            cell.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                onSelect(iv, cell);
            };
            row.Children.Add(cell);
        }
        return new Border { Background = NotaPalette.Well, CornerRadius = NotaRadius.Group, Padding = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, Child = row };
    }

    // Scale: a chip that folds the rows to a key and mode, then the key and the mode when it is on.
    // Off (the default) every row shows, chromatic.
    private Control ScaleControls()
    {
        var scale = Scale;
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Seg(new[] { Loc.T("clip_editor.scale") }, scale is null ? -1 : 0,
                               (_, _) => SetScale(scale is null ? new PatternScale(_store.LastScale?.Root ?? 0, _store.LastScale?.Mode ?? 0) : null)));
        if (scale is not null)
        {
            panel.Children.Add(Dropdown(MidiScales.KeyNames[scale.Root], a => Pick(a, MidiScales.KeyNames, scale.Root, i => SetScale(scale with { Root = i }))));
            panel.Children.Add(Dropdown(MidiScales.Names[scale.Mode], a => Pick(a, MidiScales.Names, scale.Mode, i => SetScale(scale with { Mode = i }))));
        }
        ToolTip.SetTip(panel, Loc.T("pattern.scale_tip"));
        return panel;
    }

    private static void Pick(Control anchor, string[] names, int current, Action<int> pick)
    {
        var flyout = new MenuFlyout();
        var items = names.Select((n, i) => (Control)MenuKit.Item(n, i == current ? GlyphKind.Check : null, () => pick(i))).ToArray();
        MenuKit.AddGroups(flyout.Items, items);
        flyout.ShowAt(anchor);
    }

    // A field-like button with a caret that opens a menu.
    private static Control Dropdown(string text, Action<Control> open)
    {
        var b = new Border
        {
            CornerRadius = NotaRadius.Cell, Padding = new Thickness(7, 0), Height = 18, Background = NotaPalette.Well,
            Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 4,
                Children = { Text(text, NotaType.Caption, NotaPalette.TextSecondary), new Glyph(GlyphKind.CaretDown, 8) { Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        b.PointerEntered += (_, _) => b.Background = NotaPalette.SurfaceHover;
        b.PointerExited += (_, _) => b.Background = NotaPalette.Well;
        b.PointerPressed += (_, e) => { if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) return; e.Handled = true; open(b); };
        return b;
    }

    private static Control Button(string text, Action<Control> onClick)
    {
        var b = new Border
        {
            CornerRadius = NotaRadius.Group, Padding = new Thickness(9, 0), Height = 20, Background = NotaPalette.Well,
            Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
            Child = Text(text, NotaType.Caption, NotaPalette.TextSecondary),
        };
        b.PointerEntered += (_, _) => b.Background = NotaPalette.SurfaceHover;
        b.PointerExited += (_, _) => b.Background = NotaPalette.Well;
        b.PointerPressed += (_, e) => { if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) return; e.Handled = true; onClick(b); };
        return b;
    }
}

/// <summary>Bar and beat numbers over the lane, on the lane's page, with the playhead's head.</summary>
internal sealed class PatternRuler : Control
{
    public double PageStart { get; set; }
    public double PageBeats { get; set; } = 4;
    public double ClipLength { get; set; } = 4;
    public int BeatsPerBar { get; set; } = 4;
    private double _playhead = -1;

    public void SetPlayhead(double beat)
    {
        if (Math.Abs(beat - _playhead) < 1e-9) return;
        _playhead = beat;
        InvalidateVisual();
    }

    private double XOf(double beat) => (beat - PageStart) / Math.Max(1e-9, PageBeats) * Bounds.Width;

    public override void Render(DrawingContext ctx)
    {
        double h = Bounds.Height;
        var tick = new Pen(NotaPalette.GraphBorder, 1);
        int first = (int)Math.Ceiling(PageStart - 1e-9), last = (int)Math.Floor(Math.Min(ClipLength, PageStart + PageBeats) - 1e-9);
        for (int beat = first; beat <= last; beat++)
        {
            double x = Math.Round(XOf(beat)) + 0.5;
            bool bar = beat % BeatsPerBar == 0;
            ctx.DrawLine(tick, new Point(x, h - (bar ? 7 : 4)), new Point(x, h));
            string label = bar ? NotaNum.Str(beat / BeatsPerBar + 1, "0")
                               : NotaNum.F($"{beat / BeatsPerBar + 1}.{beat % BeatsPerBar + 1}");
            var ft = new NotaFormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                                           bar ? NotaFonts.SansSemiBold : NotaFonts.Sans, NotaType.Eyebrow,
                                           bar ? NotaPalette.TextSecondary : NotaPalette.TextDisabled, this);
            ctx.DrawText(ft, new Point(x + 3, Math.Max(0, (h - ft.Height) / 2 - 1)));
        }
        if (_playhead >= PageStart && _playhead < PageStart + PageBeats)
        {
            double x = Math.Round(XOf(_playhead)) + 0.5;
            var head = new StreamGeometry();
            using (var g = head.Open())
            {
                g.BeginFigure(new Point(x - 4.5, h - 7), true);
                g.LineTo(new Point(x + 4.5, h - 7));
                g.LineTo(new Point(x, h - 1));
                g.EndFigure(true);
            }
            ctx.DrawGeometry(NotaPalette.Accent, null, head);
            ctx.DrawLine(new Pen(NotaPalette.Accent, 1), new Point(x, h - 2), new Point(x, h));
        }
    }
}
