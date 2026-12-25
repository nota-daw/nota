// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The clip editor's one side panel (specs/125, FR-004–FR-008): a thin rail of section icons on
// the panel's outer edge and the sections beside it. The picked section shows with as many of
// its neighbours stacked under it as fit the height, split by rules; the picked one leads the
// stack and its title takes the picked colour, as the rail marks it. When even the picked one
// is too tall, its secondary rows wait behind a "More…" button, the least important first and
// only as many as the height needs. The panel never scrolls (PanelSections does the arithmetic). A solo section
// (Generate) always shows on its own. The rail's foot hides the panel; the side comes from
// Preferences › Editing and the pick is remembered per editor kind (ClipPanelPrefs).

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>One section of the side panel: its rail icon, title and body.</summary>
internal sealed class ClipPanelSection
{
    public ClipPanelSection(string id, string title, GlyphKind glyph, Control body)
    {
        Id = id; Title = title; Glyph = glyph; Body = body;
    }

    public string Id { get; }
    public string Title { get; }
    public GlyphKind Glyph { get; }
    public Control Body { get; }

    /// <summary>A row that replaces the plain title (Warp: its title, switch and mode).</summary>
    public Control? Header { get; init; }

    /// <summary>Never stacked with the others (Generate).</summary>
    public bool Solo { get; init; }

    /// <summary>The section's least-used rows, most important first: when it alone is too tall
    /// they move to "More…" from the last one, as many as the height needs.</summary>
    public Control[] Secondary { get => SecondaryFrom?.Invoke() ?? _secondary; init => _secondary = value; }
    private readonly Control[] _secondary = Array.Empty<Control>();

    /// <summary>Secondary rows that change with the section's content (Generate: the picked
    /// tool's parameters); a new array means a new set.</summary>
    public Func<Control[]>? SecondaryFrom { get; init; }

    /// <summary>Shown only while this returns true (the audio editor's ADSR section follows its tab).</summary>
    public Func<bool>? Available { get; init; }

    /// <summary>Shown only in one mode of the editor: picking it is not remembered.</summary>
    public bool Passing { get; init; }

    internal StackPanel Wrapper = null!;
    internal Button More = null!;
    internal TextBlock? TitleBlock;
    internal IBrush? TitleRest;   // the title's own colour, while it is not the picked one
    internal double FullH;
    internal double[] RowH = Array.Empty<double>();   // each secondary row's last shown height
    internal int HiddenCount;                          // rows behind More…, counted from the last
    internal bool InFlyout;
    internal Control[]? LastRows;

    internal bool RowShown(int k) => k < Secondary.Length - HiddenCount;
}

internal sealed class ClipSidePanel : Border
{
    public const double RailW = 38, ContentW = 248;

    private readonly ClipPanelKind _kind;
    private readonly IReadOnlyList<ClipPanelSection> _sections;
    private readonly ToggleButton[] _railButtons;
    private readonly StackPanel _railItems = new() { Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _hide;
    private readonly Border _rail;
    private readonly SectionHost _host;
    private readonly DockPanel _dock;
    private int _picked;
    private string? _earlier;   // picked before a mode's own section took the lead

    /// <summary>The rail's hide button was pressed.</summary>
    public event Action? HideRequested;

    /// <summary>A section was picked, the same one again too.</summary>
    public event Action? SectionPicked;

    /// <summary>Which sections show changed (Generate starts or drops its preview).</summary>
    public event Action? SectionsShown;

    public ClipSidePanel(ClipPanelKind kind, IReadOnlyList<ClipPanelSection> sections)
    {
        _kind = kind;
        _sections = sections;
        Background = NotaPalette.Panel;
        BorderBrush = NotaPalette.Seam;

        _railButtons = new ToggleButton[sections.Count];
        for (int i = 0; i < sections.Count; i++)
        {
            int idx = i;
            var s = sections[i];
            if (s.Solo && i > 0)
                _railItems.Children.Add(new Border { Height = 1, Margin = new Thickness(8, 2), Background = NotaPalette.Rule });
            var b = new ToggleButton
            {
                Width = 28, Height = 28, Padding = new Thickness(0), Classes = { "chip", "flat" },
                HorizontalAlignment = HorizontalAlignment.Center,
                Content = new Glyph(s.Glyph, 16),
            };
            ToolTip.SetTip(b, s.Title);
            b.Click += (_, _) => Pick(idx);
            _railButtons[i] = b;
            _railItems.Children.Add(b);
        }
        _hide = new Button
        {
            Width = 28, Height = 28, Padding = new Thickness(0), Classes = { "chip", "flat" },
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8),
        };
        ToolTip.SetTip(_hide, Loc.T("clip_panel.hide_the_panel"));
        _hide.Click += (_, _) => HideRequested?.Invoke();
        var railDock = new DockPanel();
        DockPanel.SetDock(_hide, Dock.Bottom);
        railDock.Children.Add(_hide);
        railDock.Children.Add(_railItems);
        _rail = new Border { Width = RailW, BorderBrush = NotaPalette.Seam, Child = railDock };

        foreach (var s in sections) Wrap(s);
        _host = new SectionHost(this) { Width = ContentW };

        _dock = new DockPanel { Children = { _rail, _host } };
        Child = _dock;
        _picked = Math.Clamp(PanelSections.IndexOf(sections.Select(s => s.Id).ToArray(), ClipPanelPrefs.Section(kind), DefaultIndex()), 0, sections.Count - 1);
        PaintRail();
        ApplySide();
        AttachedToVisualTree += (_, _) => ClipPanelPrefs.SideChanged += ApplySide;
        DetachedFromVisualTree += (_, _) => ClipPanelPrefs.SideChanged -= ApplySide;
    }

    private int DefaultIndex() => _kind == ClipPanelKind.Midi ? Math.Max(0, IndexOfId(ClipPanelSections.Notes)) : Math.Max(0, IndexOfId(ClipPanelSections.Clip));

    private int IndexOfId(string id)
    {
        for (int i = 0; i < _sections.Count; i++) if (_sections[i].Id == id) return i;
        return -1;
    }

    /// <summary>The section picked on the rail.</summary>
    public ClipPanelSection Picked => _sections[_picked];

    /// <summary>Whether <paramref name="id"/>'s section is on screen now.</summary>
    public bool IsShown(string id)
    {
        int i = IndexOfId(id);
        return i >= 0 && IsEffectivelyVisible && _sections[i].Wrapper.IsVisible;
    }

    /// <summary>Picks a section, as a click on its rail icon does.</summary>
    public void Pick(int index)
    {
        if (index < 0 || index >= _sections.Count) return;
        _picked = index;
        if (!_sections[index].Passing)
        {
            ClipPanelPrefs.SetSection(_kind, _sections[index].Id);
            _earlier = null;
        }
        PaintRail();
        _host.InvalidateMeasure();
    }

    public void Pick(string id) => Pick(IndexOfId(id));

    /// <summary>A mode of the editor came or went: its section leads while it lasts, then the one
    /// picked before comes back.</summary>
    public void Lead(string id, bool on)
    {
        if (on && !Picked.Passing) (_earlier, _picked) = (Picked.Id, IndexOfId(id));
        else if (!on && Picked.Passing && _earlier is { } earlier) (_earlier, _picked) = (null, IndexOfId(earlier));
        PaintRail();
        Relayout();
    }

    /// <summary>A section's availability changed (its <see cref="ClipPanelSection.Available"/>).</summary>
    public void Relayout()
    {
        if (_sections[_picked].Available?.Invoke() == false)
        {
            int first = 0;
            while (first < _sections.Count && _sections[first].Available?.Invoke() == false) first++;
            if (first < _sections.Count) { _picked = first; PaintRail(); }
        }
        for (int i = 0; i < _sections.Count; i++) _railButtons[i].IsVisible = _sections[i].Available?.Invoke() != false;
        _host.InvalidateMeasure();
    }

    private void PaintRail()
    {
        for (int i = 0; i < _railButtons.Length; i++) _railButtons[i].IsChecked = i == _picked;
        SectionPicked?.Invoke();
    }

    // The rail sits on the panel's outer edge; the seam faces the canvas.
    private void ApplySide()
    {
        bool left = ClipPanelPrefs.Side == ClipPanelSide.Left;
        DockPanel.SetDock(_rail, left ? Dock.Left : Dock.Right);
        _rail.BorderThickness = left ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0);
        BorderThickness = left ? new Thickness(0, 0, 1, 0) : new Thickness(1, 0, 0, 0);
        _hide.Content = new Glyph(left ? GlyphKind.ChevronLeft : GlyphKind.ChevronRight, 10);
        _dock.InvalidateMeasure();
    }

    // ---- sections ---------------------------------------------------------------------

    private static void Wrap(ClipPanelSection s)
    {
        // A full-width button that says how many rows it holds, so it reads as part of the section.
        var more = new Button
        {
            Content = Loc.F("clip_panel.more_rows", 0), Padding = new Thickness(11, 0), Height = 28,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
            IsVisible = false,
        };
        s.More = more;
        var wrapper = new StackPanel { Spacing = 8 };
        var head = s.Header ?? ClipEditorKit.TitleText(s.Title);
        s.TitleBlock = FirstText(head);
        s.TitleRest = s.TitleBlock?.Foreground;
        wrapper.Children.Add(head);
        wrapper.Children.Add(s.Body);
        wrapper.Children.Add(more);
        s.Wrapper = wrapper;
        more.Click += (_, _) => ShowMore(s, more);
    }

    // The title text of a section's head (a plain title, or the first text in a custom row).
    private static TextBlock? FirstText(Control c) => c switch
    {
        TextBlock t => t,
        Panel p => p.Children.Select(FirstText).FirstOrDefault(t => t is not null),
        Decorator d when d.Child is not null => FirstText(d.Child),
        ContentControl { Content: Control inner } => FirstText(inner),
        _ => null,
    };

    // The rows behind More… move into a flyout while it is open, and back when it closes.
    private static void ShowMore(ClipPanelSection s, Control anchor)
    {
        var list = new StackPanel { Spacing = 8, Width = ContentW - 28 };
        var homes = new List<(Panel Parent, int Index, int K, Control Row)>();
        for (int k = 0; k < s.Secondary.Length; k++)
            if (!s.RowShown(k) && s.Secondary[k].Parent is Panel p) homes.Add((p, p.Children.IndexOf(s.Secondary[k]), k, s.Secondary[k]));
        foreach (var (parent, _, _, row) in homes) { parent.Children.Remove(row); row.IsVisible = true; list.Children.Add(row); }
        s.InFlyout = true;
        var flyout = new Flyout { Content = new Border { Padding = new Thickness(12), Child = list }, Placement = PlacementMode.BottomEdgeAlignedLeft };
        flyout.Closed += (_, _) =>
        {
            list.Children.Clear();
            // A row the flyout changed away (Defaults rebuilt Generate's parameters) has been
            // replaced in its list already: it does not go back, or it would show twice.
            var current = s.Secondary;
            bool same = ReferenceEquals(current, s.LastRows);
            foreach (var (parent, index, k, row) in homes.OrderBy(h => h.Index))
            {
                if (Array.IndexOf(current, row) < 0) continue;
                row.IsVisible = !same || s.RowShown(k);
                parent.Children.Insert(Math.Min(index, parent.Children.Count), row);
            }
            s.InFlyout = false;
            s.Wrapper.InvalidateMeasure();
        };
        flyout.ShowAt(anchor);
    }

    /// <summary>Lays the sections out with <see cref="PanelSections"/>: stacked, one alone, or
    /// one with its secondary rows behind "More…". Rules split stacked sections.</summary>
    private sealed class SectionHost : Control
    {
        private const double PadX = 14, PadTop = 12, PadBottom = 12, Space = 12;
        private const double MoreRowH = 36;   // the More… button (28) and the section's spacing (8)
        private static double Gap => 2 * Space + 1;
        private readonly ClipSidePanel _o;
        private readonly List<Rect> _rules = new();
        private string _shownKey = "";

        public SectionHost(ClipSidePanel owner)
        {
            _o = owner;
            ClipToBounds = true;
            foreach (var s in owner._sections) { LogicalChildren.Add(s.Wrapper); VisualChildren.Add(s.Wrapper); }
        }

        private IEnumerable<ClipPanelSection> Sections => _o._sections;

        protected override Size MeasureOverride(Size availableSize)
        {
            double w = Math.Max(0, (double.IsInfinity(availableSize.Width) ? ContentW : availableSize.Width) - 2 * PadX);
            var list = _o._sections;
            int n = list.Count;
            // Heights at full size: a visible section is measured now, a hidden one keeps the last
            // height it showed; rows sent to More count back in at their last shown height.
            foreach (var s in list)
            {
                // A new set of rows (Generate picked another tool): all of them show again, and
                // the plan below hides what does not fit.
                var cur = s.Secondary;
                if (!ReferenceEquals(cur, s.LastRows) && !s.InFlyout)
                {
                    s.LastRows = cur;
                    s.RowH = new double[cur.Length];
                    s.HiddenCount = 0;
                    foreach (var row in cur) if (row.Parent is not null) row.IsVisible = true;
                    s.More.IsVisible = false;
                }
            }
            foreach (var s in list)
            {
                if (!s.Wrapper.IsVisible) continue;
                if (s.RowH.Length != s.Secondary.Length) s.RowH = new double[s.Secondary.Length];
                s.Wrapper.Measure(new Size(w, double.PositiveInfinity));
                double h = s.Wrapper.DesiredSize.Height;
                double away = 0;
                for (int k = 0; k < s.Secondary.Length; k++)
                {
                    var row = s.Secondary[k];
                    if (s.RowShown(k))
                        s.RowH[k] = row.IsVisible && row.Parent is Panel p ? row.DesiredSize.Height + (p is StackPanel sp ? sp.Spacing : 0) : 0;
                    else away += s.RowH[k];
                }
                s.FullH = s.HiddenCount > 0 ? h - (s.More.DesiredSize.Height + s.Wrapper.Spacing) + away : h;
            }

            var heights = new double[n];
            var rows = new double[]?[n];
            int solo = -1;
            for (int i = 0; i < n; i++)
            {
                bool available = list[i].Available?.Invoke() != false;
                heights[i] = available ? list[i].FullH : 0;
                rows[i] = list[i].Secondary.Length > 0 ? list[i].RowH : null;
                if (list[i].Solo) solo = i;
            }
            double room = double.IsInfinity(availableSize.Height) ? double.PositiveInfinity : availableSize.Height - PadTop - PadBottom;
            var plan = PanelSections.Choose(heights, _o._picked, solo, room, Gap, rows, MoreRowH);

            var key = new System.Text.StringBuilder();
            for (int i = 0; i < n; i++)
            {
                var s = list[i];
                bool available = s.Available?.Invoke() != false;
                bool show = available && plan.Shows(i, solo);
                int hidden = show && plan.Mode == PanelSections.Mode.SingleWithOverflow && i == plan.Picked ? plan.Hidden : 0;
                if (s.Wrapper.IsVisible != show) s.Wrapper.IsVisible = show;
                if (s.HiddenCount != hidden && !s.InFlyout)
                {
                    s.HiddenCount = hidden;
                    for (int k = 0; k < s.Secondary.Length; k++)
                        if (s.Secondary[k].Parent is not null) s.Secondary[k].IsVisible = s.RowShown(k);
                    s.More.IsVisible = hidden > 0;
                    s.More.Content = Loc.F("clip_panel.more_rows", hidden);
                }
                key.Append(show ? '1' : '0');
            }

            double total = 0;
            int shown = 0;
            foreach (var s in list)
            {
                if (!s.Wrapper.IsVisible) continue;
                s.Wrapper.Measure(new Size(w, double.PositiveInfinity));
                total += s.Wrapper.DesiredSize.Height + (shown > 0 ? Gap : 0);
                shown++;
            }
            string shownKey = key.ToString();
            if (shownKey != _shownKey)
            {
                _shownKey = shownKey;
                Avalonia.Threading.Dispatcher.UIThread.Post(() => _o.SectionsShown?.Invoke());
            }
            double height = total + PadTop + PadBottom;
            return new Size(w + 2 * PadX, double.IsInfinity(availableSize.Height) ? height : Math.Min(height, availableSize.Height));
        }

        // In a stack the picked section comes first and its title takes the picked colour; the
        // others follow in rail order.
        protected override Size ArrangeOverride(Size finalSize)
        {
            _rules.Clear();
            double y = PadTop, w = Math.Max(0, finalSize.Width - 2 * PadX);
            var picked = _o._sections[_o._picked];
            bool stacked = Sections.Count(s => s.Wrapper.IsVisible) > 1;
            var order = stacked && picked.Wrapper.IsVisible
                ? Sections.Where(s => s == picked).Concat(Sections.Where(s => s != picked))
                : Sections;
            foreach (var s in Sections)
                if (s.TitleBlock is { } t) t.Foreground = stacked && s == picked ? NotaPalette.AccentBright : s.TitleRest;
            int shown = 0;
            foreach (var s in order)
            {
                if (!s.Wrapper.IsVisible) { s.Wrapper.Arrange(default); continue; }
                if (shown > 0)
                {
                    _rules.Add(new Rect(PadX, y + Space, w, 1));
                    y += Gap;
                }
                s.Wrapper.Arrange(new Rect(PadX, y, w, s.Wrapper.DesiredSize.Height));
                y += s.Wrapper.DesiredSize.Height;
                shown++;
            }
            InvalidateVisual();
            return finalSize;
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            foreach (var r in _rules) context.FillRectangle(NotaPalette.Rule, r);
        }
    }
}
